using Zezame.Api.Exceptions;
using Zezame.Api.Models.DTOs;
using Zezame.Api.Security;
using Zezame.Domain.Entities;
using Zezame.Domain.Interfaces;

namespace Zezame.Api.Services {
    /// <summary>
    /// Gestión de las personas de la organización (Fase 5): listado, cambio de rol,
    /// desactivación/reactivación y transferencia de propiedad.
    ///
    /// Reglas (RolePolicy): solo se actúa sobre roles estrictamente inferiores al
    /// propio y nunca sobre uno mismo. El Owner no puede ser modificado ni desactivado
    /// por nadie; solo cede la propiedad mediante transferencia. Los cambios se aplican
    /// en la siguiente petición del afectado, porque TenantResolutionMiddleware relee
    /// rol y estado desde la base de datos en cada petición.
    /// </summary>
    public class MemberService(
        IUserRepository users,
        IOrganizationRepository orgs,
        IRefreshTokenRepository refreshTokens,
        IUnitOfWork unitOfWork,
        SeatService seats,
        ITenantContext tenant,
        NotificationService notifications,
        AccountRemovalService removal) {

        public async Task<IEnumerable<MemberDto>> ListAsync(Guid actorId) {
            var orgId = RequireOrganization();
            await RequireActorAsync(orgId, actorId);
            var members = await users.GetAllByOrganization(orgId);
            return members
                .Where(u => u.RemovedAt is null)
                .OrderByDescending(u => u.IsActive)
                .ThenByDescending(u => u.Role)
                .ThenBy(u => u.FullName)
                .Select(u => ToDto(u, actorId))
                .ToList();
        }

        public async Task<SeatUsageDto> GetSeatsAsync(Guid actorId) {
            var orgId = RequireOrganization();
            await RequireActorAsync(orgId, actorId);
            return await seats.GetUsageAsync(orgId);
        }

        public async Task<MemberDto> ChangeRoleAsync(Guid actorId, Guid targetId, ChangeRoleDto dto) {
            var orgId = RequireOrganization();
            var actor = await RequireActorAsync(orgId, actorId);
            var target = await RequireManageableTargetAsync(orgId, actor, targetId);

            if (!RolePolicy.TryParseAssignable(dto.Role, out var newRole))
                throw new InvalidOperationException("Rol no válido (usa Employee, Manager o Admin).");
            if (!RolePolicy.CanAssign(actor.Role, newRole))
                throw new ForbiddenException("No puedes asignar un rol igual o superior al tuyo.");

            if (target.Role != newRole) {
                target.Role = newRole;
                await users.UpdateAsync(target);
                await notifications.NotifyAsync(target.Id, "Tu rol ha cambiado",
                    $"Ahora tu rol en la organización es {Email.EmailTemplates.RoleLabel(newRole)}.",
                    NotificationType.Info, NotificationCategory.Team);
            }
            return ToDto(target, actorId);
        }

        /// <summary>BL-32: misma jerarquía que para cambiar el rol (nunca al propietario).</summary>
        public async Task<MemberDto> ResetTwoFactorAsync(Guid actorId, Guid targetId) {
            var orgId = RequireOrganization();
            var actor = await RequireActorAsync(orgId, actorId);
            var target = await RequireManageableTargetAsync(orgId, actor, targetId);
            if (target.TwoFactorEnabledAt is not null || target.TwoFactorPendingSecret is not null) {
                TwoFactorService.Clear(target);
                await users.UpdateAsync(target);
                await notifications.NotifyAsync(target.Id, "Verificación en dos pasos desactivada",
                    $"{actor.FullName} ha quitado tu verificación en dos pasos. Vuelve a activarla en Ajustes › Seguridad.",
                    NotificationType.Info, NotificationCategory.Security);
            }
            return ToDto(target, actorId);
        }

        public async Task<MemberDto> DeactivateAsync(Guid actorId, Guid targetId) {
            var orgId = RequireOrganization();
            var actor = await RequireActorAsync(orgId, actorId);
            var target = await RequireManageableTargetAsync(orgId, actor, targetId);

            if (target.IsActive) {
                target.IsActive = false;
                await users.UpdateAsync(target);
                // Cierra todas sus sesiones; el access token vigente deja de servir en
                // su siguiente petición (el middleware comprueba IsActive).
                await refreshTokens.RevokeAllActiveForUserAsync(target.Id, DateTime.UtcNow);
            }
            return ToDto(target, actorId);
        }

        public async Task<MemberDto> ReactivateAsync(Guid actorId, Guid targetId) {
            var orgId = RequireOrganization();
            var actor = await RequireActorAsync(orgId, actorId);

            return await unitOfWork.ExecuteInTransactionAsync(async () => {
                await orgs.LockAsync(orgId);
                var target = await RequireManageableTargetAsync(orgId, actor, targetId);
                if (!target.IsActive) {
                    await seats.EnsureFreeSeatAsync(orgId);
                    target.IsActive = true;
                    await users.UpdateAsync(target);
                }
                return ToDto(target, actorId);
            });
        }

        /// <summary>
        /// Baja definitiva (RGPD). Mismas reglas de jerarquía que desactivar. Con registros horarios,
        /// el nombre se conserva 4 años salvo que se pida anonimizar ya (anonymizeNow).
        /// </summary>
        public async Task<AccountRemovalDto> RemoveAsync(Guid actorId, Guid targetId, bool anonymizeNow) {
            var orgId = RequireOrganization();
            var actor = await RequireActorAsync(orgId, actorId);
            var target = await RequireManageableTargetAsync(orgId, actor, targetId);
            return await removal.RemoveAsync(target, anonymizeNow);
        }

        public async Task TransferOwnershipAsync(Guid actorId, Guid newOwnerId) {
            var orgId = RequireOrganization();
            var actor = await RequireActorAsync(orgId, actorId);
            if (actor.Role != OrganizationRole.Owner)
                throw new ForbiddenException("Solo el propietario puede transferir la propiedad.");
            if (newOwnerId == actorId)
                throw new InvalidOperationException("Ya eres el propietario.");

            await unitOfWork.ExecuteInTransactionAsync(async () => {
                await orgs.LockAsync(orgId);
                var target = await users.GetInOrganizationAsync(orgId, newOwnerId)
                    ?? throw new NotFoundException("Usuario no encontrado");
                if (!target.IsActive)
                    throw new ConflictException("No puedes transferir la propiedad a un usuario desactivado.");

                target.Role = OrganizationRole.Owner;
                actor.Role = OrganizationRole.Admin;
                await users.UpdateAsync(target);
                await users.UpdateAsync(actor);
            });

            await notifications.NotifyAsync(newOwnerId, "Ahora eres el propietario 👑",
                $"{actor.FullName} te ha transferido la propiedad de la organización.", NotificationType.Info, NotificationCategory.Team,
                link: "/dashboard/team");
        }

        // ===================== Helpers =====================

        private Guid RequireOrganization()
            => tenant.CurrentOrganizationId
               ?? throw new ForbiddenException("Tu cuenta no pertenece a ninguna organización.");

        private async Task<User> RequireActorAsync(Guid orgId, Guid actorId)
            => await users.GetInOrganizationAsync(orgId, actorId) ?? throw new UnauthorizedException();

        private async Task<User> RequireManageableTargetAsync(Guid orgId, User actor, Guid targetId) {
            if (targetId == actor.Id)
                throw new InvalidOperationException("No puedes modificar tu propia cuenta desde la gestión de miembros.");

            // 404 también para usuarios de otra organización (no se confirma su existencia).
            var target = await users.GetInOrganizationAsync(orgId, targetId)
                ?? throw new NotFoundException("Usuario no encontrado");
            if (target.RemovedAt is not null)
                throw new NotFoundException("Usuario no encontrado");

            if (target.Role == OrganizationRole.Owner)
                throw new ForbiddenException("El propietario de la organización no puede ser modificado.");
            if (!RolePolicy.CanManage(actor.Role, target.Role))
                throw new ForbiddenException("No puedes gestionar a un usuario con un rol igual o superior al tuyo.");
            return target;
        }

        private static MemberDto ToDto(User u, Guid actorId) =>
            new(u.Id, u.Email, u.FullName, u.Role.ToString(), u.IsActive, u.EmailConfirmed, u.CreatedAt, u.Id == actorId,
                u.TwoFactorEnabledAt is not null, u.AvatarKey);
    }
}

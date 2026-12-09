using Zezame.Api.Exceptions;
using Zezame.Api.Models.DTOs;
using Zezame.Domain.Interfaces;

namespace Zezame.Api.Services {
    /// <summary>
    /// Control de plazas de una organización.
    ///
    /// Decisión (ver docs/ARCHITECTURE.md §Plazas): una plaza la ocupa cada usuario
    /// activo y cada invitación pendiente y vigente (reserva). El límite sale del plan
    /// en vigor (SubscriptionService). Las operaciones que consumen plazas se ejecutan
    /// en transacción tras bloquear la fila de la organización, de modo que dos
    /// peticiones simultáneas no pueden quedarse con la última plaza.
    /// </summary>
    public class SeatService(IUserRepository users, IInvitationRepository invitations, SubscriptionService subscriptions) {
        public async Task<SeatUsageDto> GetUsageAsync(Guid organizationId) {
            var entitlement = await subscriptions.GetEntitlementAsync(organizationId);
            var limit = entitlement.SeatLimit;
            var active = await users.CountActiveByOrganizationAsync(organizationId);
            var pending = await invitations.CountUsablePendingAsync(organizationId, DateTime.UtcNow);
            int? available = limit is int l ? Math.Max(0, l - active - pending) : null;
            return new SeatUsageDto(limit, active, pending, available,
                OverLimit: limit is int max && active > max,
                entitlement.Plan.Code, entitlement.Plan.Name);
        }

        /// <summary>
        /// Exige una plaza libre para una NUEVA reserva o activación (invitar, reenviar
        /// una invitación caducada, reactivar un usuario). Llamar con la organización bloqueada.
        /// </summary>
        public async Task EnsureFreeSeatAsync(Guid organizationId) {
            var usage = await GetUsageAsync(organizationId);
            if (usage.Available is not int available || available > 0) return;

            if (usage.OverLimit)
                throw new ConflictException(
                    $"Tu organización tiene {usage.ActiveUsers} usuarios activos y el plan {usage.PlanName} " +
                    $"incluye {usage.Limit} plazas. Mejora el plan o desactiva usuarios para continuar.");
            throw new ConflictException(
                $"Has alcanzado el límite de {usage.Limit} plazas del plan {usage.PlanName} " +
                "(usuarios activos más invitaciones pendientes). Revoca una invitación, desactiva un usuario o mejora el plan.");
        }

        /// <summary>
        /// Aceptar una invitación vigente consume la plaza que ella misma reservaba, así
        /// que solo se exige que los usuarios activos no hayan alcanzado ya el límite
        /// (p. ej. si el límite se redujo después de invitar). Llamar con la organización bloqueada.
        /// </summary>
        public async Task EnsureSeatForAcceptanceAsync(Guid organizationId) {
            var usage = await GetUsageAsync(organizationId);
            if (usage.Limit is int limit && usage.ActiveUsers >= limit)
                throw new ConflictException(
                    "La organización ha alcanzado su límite de usuarios. Pide a un administrador que libere una plaza.");
        }
    }
}

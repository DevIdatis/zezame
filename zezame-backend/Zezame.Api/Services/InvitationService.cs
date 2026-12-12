using Zezame.Api.Email;
using Zezame.Api.Exceptions;
using Zezame.Api.Models.DTOs;
using Zezame.Api.Security;
using Zezame.Api.Services.Interfaces;
using Zezame.Domain.Entities;
using Zezame.Domain.Interfaces;
using static Zezame.Api.Models.AuthDtos;

namespace Zezame.Api.Services {
    /// <summary>
    /// Invitaciones de usuarios a la organización (Fase 6).
    ///
    /// Seguridad:
    /// - Token de 256 bits aleatorio; solo se persiste su hash SHA-256.
    /// - Uso único: al aceptar pasa a Accepted dentro de una transacción con la
    ///   organización bloqueada, así dos aceptaciones simultáneas no pueden prosperar.
    /// - Caducidad de 7 días; reenviar genera un token nuevo e invalida el anterior.
    /// - Quien invita solo concede roles estrictamente inferiores al suyo (RolePolicy).
    /// - La organización sale siempre del tenant de la petición, nunca del cliente.
    /// - Cada invitación pendiente y vigente reserva una plaza (SeatService).
    /// - BL-37: un email con cuenta en otra organización sí puede ser invitado; al aceptar,
    ///   escribe su contraseña actual y la nueva cuenta queda enlazada (LinkedAccountService).
    /// </summary>
    public class InvitationService(
        IUserRepository users,
        IInvitationRepository invitations,
        IOrganizationRepository orgs,
        IUnitOfWork unitOfWork,
        SeatService seats,
        IEmailSender email,
        ITokenIssuer tokenIssuer,
        ITenantContext tenant,
        NotificationService notifications,
        LinkedAccountService links,
        IConfiguration cfg,
        ILogger<InvitationService> logger) {

        public static readonly TimeSpan InvitationTtl = TimeSpan.FromDays(7);
        private static readonly TimeSpan ResendCooldown = TimeSpan.FromSeconds(60);

        private string FrontendUrl => (cfg["FrontendUrl"] ?? "http://localhost:4200").TrimEnd('/');

        // ===================== Gestión (Owner/Admin) =====================

        public async Task<InvitationSendResultDto> CreateAsync(Guid actorId, CreateInvitationDto dto) {
            var (orgId, actor) = await GetActorAsync(actorId);

            if (!RolePolicy.TryParseAssignable(dto.Role, out var role))
                throw new InvalidOperationException("Rol de invitación no válido (usa Employee, Manager o Admin).");
            if (!RolePolicy.CanAssign(actor.Role, role))
                throw new ForbiddenException("No puedes invitar con un rol igual o superior al tuyo.");

            var normalizedEmail = NormalizeEmail(dto.Email);
            var raw = TokenUtils.GenerateUrlToken();
            var now = DateTime.UtcNow;

            var invitation = await unitOfWork.ExecuteInTransactionAsync(async () => {
                await orgs.LockAsync(orgId);

                EnsureCanJoin(await links.FindAsync(normalizedEmail), orgId);

                if (await invitations.HasUsablePendingAsync(orgId, normalizedEmail, now))
                    throw new ConflictException("Ya hay una invitación pendiente para ese email. Puedes reenviarla.");

                await seats.EnsureFreeSeatAsync(orgId);

                var created = new Invitation {
                    OrganizationId = orgId,
                    Email = normalizedEmail,
                    Role = role,
                    TokenHash = TokenUtils.Hash(raw),
                    ExpiresAt = now.Add(InvitationTtl),
                    Status = InvitationStatus.Pending,
                    InvitedByUserId = actor.Id,
                    LastSentAt = now,
                    CreatedAt = now
                };
                await invitations.AddAsync(created);
                return created;
            });

            var sent = await TrySendAsync(invitation, raw, actor.FullName);
            return new InvitationSendResultDto(ToDto(invitation, actor.FullName, DateTime.UtcNow), sent);
        }

        public async Task<IEnumerable<InvitationDto>> ListAsync(Guid actorId) {
            var (orgId, _) = await GetActorAsync(actorId);
            var items = await invitations.GetByOrganizationAsync(orgId);
            var names = (await users.GetAllByOrganization(orgId)).ToDictionary(u => u.Id, u => u.FullName);
            var now = DateTime.UtcNow;
            return items.Select(i => ToDto(i, names.GetValueOrDefault(i.InvitedByUserId), now)).ToList();
        }

        public async Task RevokeAsync(Guid actorId, Guid invitationId) {
            var (orgId, actor) = await GetActorAsync(actorId);

            // Con la organización bloqueada para no pisar una aceptación simultánea.
            await unitOfWork.ExecuteInTransactionAsync(async () => {
                await orgs.LockAsync(orgId);
                var invitation = await invitations.GetInOrganizationAsync(orgId, invitationId)
                    ?? throw new NotFoundException("Invitación no encontrada");

                if (!RolePolicy.CanAssign(actor.Role, invitation.Role))
                    throw new ForbiddenException("No puedes gestionar invitaciones con un rol igual o superior al tuyo.");
                if (invitation.Status != InvitationStatus.Pending)
                    throw new ConflictException("Solo se pueden revocar invitaciones pendientes.");

                invitation.Status = InvitationStatus.Revoked;
                invitation.RevokedAt = DateTime.UtcNow;
                await invitations.UpdateAsync(invitation);
            });
        }

        public async Task<InvitationSendResultDto> ResendAsync(Guid actorId, Guid invitationId) {
            var (orgId, actor) = await GetActorAsync(actorId);
            var raw = TokenUtils.GenerateUrlToken();

            var invitation = await unitOfWork.ExecuteInTransactionAsync(async () => {
                await orgs.LockAsync(orgId);

                var inv = await invitations.GetInOrganizationAsync(orgId, invitationId)
                    ?? throw new NotFoundException("Invitación no encontrada");
                if (!RolePolicy.CanAssign(actor.Role, inv.Role))
                    throw new ForbiddenException("No puedes gestionar invitaciones con un rol igual o superior al tuyo.");
                if (inv.Status != InvitationStatus.Pending)
                    throw new ConflictException("Solo se pueden reenviar invitaciones pendientes o caducadas.");

                var now = DateTime.UtcNow;
                if (inv.LastSentAt is DateTime last && now - last < ResendCooldown)
                    throw new ConflictException("Acabas de enviar esta invitación. Espera un minuto antes de reenviarla.");

                // Una invitación caducada ya no reservaba plaza: renovarla exige una libre.
                if (!inv.IsUsableAt(now))
                    await seats.EnsureFreeSeatAsync(orgId);

                inv.TokenHash = TokenUtils.Hash(raw); // el enlace anterior deja de funcionar
                inv.ExpiresAt = now.Add(InvitationTtl);
                inv.LastSentAt = now;
                await invitations.UpdateAsync(inv);
                return inv;
            });

            var sent = await TrySendAsync(invitation, raw, actor.FullName);
            var inviterName = invitation.InvitedByUserId == actor.Id
                ? actor.FullName
                : (await users.GetByIdAsync(invitation.InvitedByUserId))?.FullName;
            return new InvitationSendResultDto(ToDto(invitation, inviterName, DateTime.UtcNow), sent);
        }

        // ===================== Persona invitada (anónimo) =====================

        public async Task<InvitationPreviewDto> PreviewAsync(string rawToken) {
            var invitation = await invitations.GetByTokenHashAsync(TokenUtils.Hash(rawToken ?? string.Empty))
                ?? throw new NotFoundException("La invitación no existe o el enlace no es válido.");

            return new InvitationPreviewDto(
                invitation.Organization.Name,
                invitation.Email,
                invitation.Role.ToString(),
                invitation.GetEffectiveStatus(DateTime.UtcNow).ToString(),
                invitation.ExpiresAt,
                (await links.FindAsync(invitation.Email)).Count > 0);
        }

        public async Task<TokenDto> AcceptAsync(AcceptInvitationDto dto) {
            var hash = TokenUtils.Hash(dto.Token);
            var orgId = await invitations.GetOrganizationIdByTokenHashAsync(hash)
                ?? throw new NotFoundException("La invitación no existe o el enlace no es válido.");

            // BL-37: si el email ya tiene cuenta en otra organización, la persona demuestra que es
            // suya con la contraseña actual (con el bloqueo por intentos) y la nueva la comparte.
            // Se comprueba antes de bloquear la organización: bcrypt es lento a propósito.
            var preview = await invitations.GetByTokenHashAsync(hash)
                ?? throw new NotFoundException("La invitación no existe o el enlace no es válido.");
            EnsureAcceptable(preview, DateTime.UtcNow);
            var linked = await links.FindAsync(preview.Email);
            User? existing = null;
            if (linked.Count > 0) {
                EnsureCanJoin(linked, orgId, acceptance: true);
                existing = (await links.VerifyPasswordAsync(linked, dto.Password,
                    "La contraseña no coincide con la de tu cuenta de Zezame."))[0];
                await links.ClearFailuresAsync(existing);
            } else {
                if (string.IsNullOrWhiteSpace(dto.FullName))
                    throw new InvalidOperationException("El nombre es obligatorio.");
                if (Validation.PasswordRules.FirstError(dto.Password) is string error)
                    throw new InvalidOperationException(error);
            }

            var (user, invitedBy) = await unitOfWork.ExecuteInTransactionAsync(async () => {
                // Bloqueo y relectura: si otra petición aceptó la misma invitación, aquí
                // se ve ya como Accepted (uso único garantizado).
                await orgs.LockAsync(orgId);
                var invitation = await invitations.GetByTokenHashAsync(hash)
                    ?? throw new NotFoundException("La invitación no existe o el enlace no es válido.");

                EnsureAcceptable(invitation, DateTime.UtcNow);

                if (!invitation.Organization.IsActive)
                    throw new ConflictException("La organización que te invitó no está activa.");

                // Relectura dentro del bloqueo: otra cuenta pudo crearse mientras tanto.
                var now = await links.FindAsync(invitation.Email);
                if (existing is null && now.Count > 0)
                    throw new ConflictException("Ya existe una cuenta con este email. Vuelve a abrir el enlace de la invitación.");
                EnsureCanJoin(now, orgId, acceptance: true);

                await seats.EnsureSeatForAcceptanceAsync(orgId);

                var fullName = string.IsNullOrWhiteSpace(dto.FullName) ? existing!.FullName : dto.FullName.Trim();
                var newUser = new User {
                    Email = invitation.Email,
                    PasswordHash = existing?.PasswordHash ?? BCrypt.Net.BCrypt.HashPassword(dto.Password),
                    FullName = fullName,
                    // Preferencias personales de la cuenta que ya tenía; lo de la organización, no.
                    Timezone = existing?.Timezone,
                    Language = existing?.Language,
                    Role = invitation.Role,
                    OrganizationId = invitation.OrganizationId,
                    Organization = invitation.Organization,
                    EmailConfirmed = true, // ha demostrado acceso al buzón con el token
                    CreatedAt = DateTime.UtcNow
                };
                await users.AddAsync(newUser);

                invitation.Status = InvitationStatus.Accepted;
                invitation.AcceptedAt = DateTime.UtcNow;
                await invitations.UpdateAsync(invitation);

                return (newUser, invitation.InvitedByUserId);
            });

            await notifications.NotifyAsync(invitedBy,
                "Invitación aceptada ✅",
                $"{user.FullName} ({user.Email}) se ha unido a tu organización.",
                NotificationType.Info, NotificationCategory.Team, link: "/dashboard/team");
            await notifications.NotifyAsync(user.Id,
                "¡Bienvenid@ a Zezame! 🎉",
                $"Ya formas parte de {user.Organization?.Name}. Empieza a fichar tu tiempo.",
                NotificationType.Welcome, NotificationCategory.General);

            return await tokenIssuer.IssueTokensAsync(user);
        }

        // ===================== Helpers =====================

        /// <summary>
        /// BL-37: se puede invitar a un email con cuenta en otra organización, pero no a quien ya
        /// es miembro de esta (aunque esté desactivado) ni a un administrador de la plataforma.
        /// </summary>
        private static void EnsureCanJoin(IReadOnlyList<User> linked, Guid orgId, bool acceptance = false) {
            if (linked.Any(u => u.OrganizationId is null))
                throw new ConflictException("Ese email pertenece a una cuenta de administración de la plataforma y no puede unirse a una organización.");
            if (linked.Any(u => u.OrganizationId == orgId))
                throw new ConflictException(acceptance
                    ? "Ya formas parte de esta organización. Inicia sesión con tu cuenta."
                    : "Esa persona ya es miembro de tu organización.");
        }

        private static void EnsureAcceptable(Invitation invitation, DateTime now) {
            switch (invitation.GetEffectiveStatus(now)) {
                case InvitationEffectiveStatus.Accepted:
                    throw new ConflictException("Esta invitación ya se ha utilizado.");
                case InvitationEffectiveStatus.Revoked:
                    throw new ConflictException("Esta invitación ha sido revocada.");
                case InvitationEffectiveStatus.Expired:
                    throw new ConflictException("Esta invitación ha caducado. Pide que te la reenvíen.");
            }
        }

        private async Task<(Guid OrgId, User Actor)> GetActorAsync(Guid actorId) {
            var orgId = tenant.CurrentOrganizationId
                ?? throw new ForbiddenException("Tu cuenta no pertenece a ninguna organización.");
            var actor = await users.GetInOrganizationAsync(orgId, actorId)
                ?? throw new UnauthorizedException();
            if (!RolePolicy.CanAdministerPeople(actor.Role))
                throw new ForbiddenException("Solo Owner y Admin pueden gestionar invitaciones.");
            return (orgId, actor);
        }

        private async Task<bool> TrySendAsync(Invitation invitation, string rawToken, string inviterName) {
            try {
                var orgName = invitation.Organization?.Name
                    ?? (await orgs.GetByIdAsync(invitation.OrganizationId))?.Name
                    ?? "tu organización";
                var url = $"{FrontendUrl}/accept-invitation?token={Uri.EscapeDataString(rawToken)}";
                await email.SendAsync(EmailTemplates.Invitation(
                    invitation.Email, orgName, inviterName, invitation.Role, url, invitation.ExpiresAt));
                return true;
            } catch (Exception ex) {
                // La invitación queda guardada: el admin puede reenviarla desde el panel.
                logger.LogError(ex, "No se pudo enviar el email de la invitación {InvitationId}", invitation.Id);
                return false;
            }
        }

        private static string NormalizeEmail(string email) => email.Trim().ToLowerInvariant();

        private static InvitationDto ToDto(Invitation i, string? invitedByName, DateTime now) =>
            new(i.Id, i.Email, i.Role.ToString(), i.GetEffectiveStatus(now).ToString(), i.ExpiresAt,
                i.CreatedAt, invitedByName, i.AcceptedAt, i.RevokedAt, i.LastSentAt);
    }
}

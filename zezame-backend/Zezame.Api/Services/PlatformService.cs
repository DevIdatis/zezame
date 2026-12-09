using Zezame.Api.Exceptions;
using Zezame.Api.Models.DTOs;
using Zezame.Domain.Entities;
using Zezame.Domain.Interfaces;

namespace Zezame.Api.Services {
    /// <summary>
    /// Administración de plataforma (Fase 9): ver todas las organizaciones, suspenderlas
    /// o reactivarlas y asignar planes a mano. Cada cambio queda en PlatformAuditLog,
    /// en la misma transacción que el propio cambio.
    ///
    /// Solo se expone tras la política RequirePlatformAdmin; además, cada escritura
    /// comprueba de nuevo en BD que el actor es administrador de plataforma.
    /// Nunca muestra el contenido de las organizaciones (proyectos, tiempos): solo agregados.
    /// </summary>
    public class PlatformService(
        IPlatformRepository platform,
        IOrganizationRepository orgs,
        IUserRepository users,
        ISubscriptionRepository subscriptionRepo,
        SubscriptionService subscriptions,
        SeatService seats,
        IUnitOfWork unitOfWork) {

        private const int MaxPageSize = 100;

        public async Task<PlatformStatsDto> GetStatsAsync() {
            var s = await platform.GetStatsAsync();
            return new PlatformStatsDto(s.Organizations, s.ActiveOrganizations, s.SuspendedOrganizations,
                s.Users, s.ActiveUsers, s.ByPlan, s.BilledMonthlyRevenue, s.BilledSubscriptions,
                s.ManualSubscriptions, s.Currency);
        }

        public async Task<PagedDto<PlatformOrganizationDto>> ListOrganizationsAsync(
            string? search, string? status, string? plan, int page, int pageSize) {
            bool? isActive = status?.Trim().ToLowerInvariant() switch {
                null or "" or "all" => null,
                "active" => true,
                "suspended" => false,
                _ => throw new InvalidOperationException("Estado no válido: usa active, suspended o all."),
            };
            var (p, size) = Paging(page, pageSize);
            var result = await platform.SearchOrganizationsAsync(new OrganizationQuery(
                search?.Length > 100 ? search[..100] : search, isActive, plan, p, size));
            return new PagedDto<PlatformOrganizationDto>(result.Items.Select(ToDto).ToList(), result.Total, result.Page, result.PageSize);
        }

        public async Task<PlatformOrganizationDetailDto> GetOrganizationAsync(Guid organizationId) {
            var summary = await platform.GetOrganizationSummaryAsync(organizationId)
                ?? throw new NotFoundException("Organización no encontrada");
            var usage = await seats.GetUsageAsync(organizationId);
            var subscription = await subscriptions.GetForOrganizationAsync(organizationId, usage,
                canManageBilling: false, paymentsEnabled: false);
            var members = (await platform.GetMembersAsync(organizationId))
                .Select(m => new PlatformMemberDto(m.Id, m.FullName, m.Email, m.Role.ToString(), m.IsActive, m.EmailConfirmed, m.CreatedAt))
                .ToList();
            var activity = await platform.GetActivityAsync(organizationId);
            var audit = await platform.GetAuditAsync(organizationId, 1, 20);
            var recent = audit.Items.Select(a => ToDto(a, summary.Name)).ToList();
            return new PlatformOrganizationDetailDto(ToDto(summary), subscription, members, activity, recent);
        }

        public async Task<PagedDto<AuditEntryDto>> GetAuditAsync(Guid? organizationId, int page, int pageSize) {
            var (p, size) = Paging(page, pageSize);
            var result = await platform.GetAuditAsync(organizationId, p, size);
            var ids = result.Items.Where(a => a.OrganizationId != null).Select(a => a.OrganizationId!.Value).Distinct().ToList();
            var names = (await orgs.GetAllAsync(o => ids.Contains(o.Id))).ToDictionary(o => o.Id, o => o.Name);
            var items = result.Items
                .Select(a => ToDto(a, a.OrganizationId is Guid id && names.TryGetValue(id, out var n) ? n : null))
                .ToList();
            return new PagedDto<AuditEntryDto>(items, result.Total, result.Page, result.PageSize);
        }

        public async Task<PlatformOrganizationDetailDto> SuspendAsync(Guid actorId, Guid organizationId, string reason) {
            var actor = await RequireActorAsync(actorId);
            await unitOfWork.ExecuteInTransactionAsync(async () => {
                await orgs.LockAsync(organizationId);
                var org = await orgs.GetByIdAsync(organizationId) ?? throw new NotFoundException("Organización no encontrada");
                if (!org.IsActive) throw new ConflictException("La organización ya está suspendida.");
                org.IsActive = false;
                await orgs.UpdateAsync(org);
                await AuditAsync(actor, PlatformAuditLog.SuspendOrganization, organizationId, "Organización suspendida", reason);
            });
            return await GetOrganizationAsync(organizationId);
        }

        public async Task<PlatformOrganizationDetailDto> ReactivateAsync(Guid actorId, Guid organizationId, string? reason) {
            var actor = await RequireActorAsync(actorId);
            await unitOfWork.ExecuteInTransactionAsync(async () => {
                await orgs.LockAsync(organizationId);
                var org = await orgs.GetByIdAsync(organizationId) ?? throw new NotFoundException("Organización no encontrada");
                if (org.IsActive) throw new ConflictException("La organización ya está activa.");
                org.IsActive = true;
                await orgs.UpdateAsync(org);
                await AuditAsync(actor, PlatformAuditLog.ReactivateOrganization, organizationId, "Organización reactivada", reason);
            });
            return await GetOrganizationAsync(organizationId);
        }

        /// <summary>
        /// Asigna un plan sin cobro (cortesías, acuerdos fuera de Stripe, volver a Gratis).
        /// Si la organización paga con Stripe, se rechaza: el cambio se haría en Stripe y
        /// llegaría por webhook; cambiarlo aquí desincronizaría lo cobrado y lo concedido.
        /// </summary>
        public async Task<PlatformOrganizationDetailDto> AssignPlanAsync(
            Guid actorId, Guid organizationId, string planCode, int? seatCount, string reason) {
            var actor = await RequireActorAsync(actorId);
            await unitOfWork.ExecuteInTransactionAsync(async () => {
                await orgs.LockAsync(organizationId);
                if (!await orgs.ExistsAsync(organizationId)) throw new NotFoundException("Organización no encontrada");

                var current = await subscriptionRepo.GetByOrganizationAsync(organizationId);
                if (current is { ExternalSubscriptionId: not null, GrantsPlan: true })
                    throw new ConflictException(
                        "Esta organización paga su plan con Stripe. Cambia el plan o cancélalo en Stripe; " +
                        "el cambio llegará aquí automáticamente.");

                var before = current is null ? "sin suscripción" : Describe(current.Plan, current.Seats, current.Status);
                var code = planCode.Trim().ToLowerInvariant();
                if (current is { GrantsPlan: true } && current.Plan.Code == code && (!current.Plan.IsPerSeat || current.Seats == seatCount))
                    throw new ConflictException("La organización ya tiene ese plan con esas plazas.");

                var updated = await subscriptions.ChangePlanAsync(organizationId, new ChangePlanCommand(
                    code, BillingPeriod.Monthly, seatCount, SubscriptionStatus.Active));
                var plan = await subscriptionRepo.GetByOrganizationAsync(organizationId);
                var after = Describe(plan!.Plan, updated.Seats, updated.Status);
                await AuditAsync(actor, PlatformAuditLog.ChangePlan, organizationId, $"{before} → {after} (asignación manual)", reason);
            });
            return await GetOrganizationAsync(organizationId);
        }

        private async Task<User> RequireActorAsync(Guid actorId) {
            var actor = await users.GetByIdAsync(actorId);
            if (actor is not { IsPlatformAdmin: true, IsActive: true })
                throw new ForbiddenException("Solo un administrador de plataforma puede hacer esto.");
            return actor;
        }

        private Task AuditAsync(User actor, string action, Guid organizationId, string summary, string? reason)
            => platform.AddAuditAsync(new PlatformAuditLog {
                ActorUserId = actor.Id,
                ActorEmail = actor.Email,
                Action = action,
                OrganizationId = organizationId,
                Summary = summary,
                Reason = string.IsNullOrWhiteSpace(reason) ? null : reason.Trim(),
            });

        private static string Describe(Plan plan, int? seatCount, SubscriptionStatus status) {
            var text = plan.IsPerSeat && seatCount is int n ? $"{plan.Name} ({n} plazas)" : plan.Name;
            return status is SubscriptionStatus.Active ? text : $"{text}, {status}";
        }

        private static (int Page, int Size) Paging(int page, int pageSize)
            => (Math.Max(1, page), pageSize < 1 ? 20 : Math.Min(pageSize, MaxPageSize));

        private static PlatformOrganizationDto ToDto(OrganizationSummary o) => new(
            o.Id, o.Name, o.IsActive, o.CreatedAt, o.OwnerName, o.OwnerEmail,
            o.PlanCode, o.PlanName, o.Status.ToString(), o.Seats, o.Billed, o.ActiveUsers);

        private static AuditEntryDto ToDto(PlatformAuditLog a, string? organizationName) => new(
            a.Id, a.CreatedAt, a.ActorEmail, a.Action, a.OrganizationId, organizationName, a.Summary, a.Reason);
    }
}

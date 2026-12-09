using Zezame.Api.Exceptions;
using Zezame.Api.Models.DTOs;
using Zezame.Domain.Entities;
using Zezame.Domain.Interfaces;

namespace Zezame.Api.Services {
    /// <summary>Derechos efectivos de una organización según su suscripción.</summary>
    public record Entitlement(Plan Plan, int? SeatLimit, Subscription? Subscription);

    /// <summary>Cambio de plan. Lo usarán los webhooks de pagos (Fase 8) y la administración de plataforma (Fase 9).</summary>
    public record ChangePlanCommand(
        string PlanCode,
        BillingPeriod Period,
        int? Seats,
        SubscriptionStatus Status = SubscriptionStatus.Active,
        DateTime? CurrentPeriodEnd = null,
        DateTime? TrialEndsAt = null,
        bool CancelAtPeriodEnd = false,
        string? ExternalCustomerId = null,
        string? ExternalSubscriptionId = null,
        /// <summary>
        /// false cuando el cambio viene del proveedor de pagos: lo cobrado manda aunque
        /// supere el máximo del catálogo (p. ej. plazas cambiadas desde el portal).
        /// </summary>
        bool EnforceSeatMaximum = true);

    /// <summary>
    /// Planes y suscripciones (Fase 7).
    ///
    /// Cada organización tiene exactamente una suscripción. Si el plan contratado no
    /// está en vigor (cancelada o pago incompleto) se aplican los derechos del plan
    /// gratuito. Bajar de plan nunca desactiva usuarios: solo bloquea invitar y
    /// reactivar mientras haya más usuarios activos que plazas.
    /// </summary>
    public class SubscriptionService(
        ISubscriptionRepository subscriptions,
        IPlanRepository plans,
        IOrganizationRepository orgs,
        IUnitOfWork unitOfWork) {

        public async Task<IReadOnlyList<PlanDto>> ListPlansAsync()
            => (await plans.GetActiveAsync()).Select(ToDto).ToList();

        public async Task<Entitlement> GetEntitlementAsync(Guid organizationId) {
            var sub = await subscriptions.GetByOrganizationAsync(organizationId);
            if (sub is { GrantsPlan: true })
                return new Entitlement(sub.Plan, sub.Seats ?? sub.Plan.MaxSeats, sub);

            // Sin suscripción o sin plan en vigor: derechos del plan gratuito (fail-safe).
            var free = await RequireFreePlanAsync();
            return new Entitlement(free, free.MaxSeats, sub);
        }

        /// <summary>Alta en el plan gratuito. Llamar al crear la organización, en su misma transacción.</summary>
        public async Task<Subscription> StartFreeAsync(Guid organizationId) {
            var free = await RequireFreePlanAsync();
            return await subscriptions.AddAsync(new Subscription {
                OrganizationId = organizationId,
                PlanId = free.Id,
                Status = SubscriptionStatus.Active,
                BillingPeriod = BillingPeriod.Monthly,
                CurrentPeriodStart = DateTime.UtcNow,
            });
        }

        public async Task<Subscription> ChangePlanAsync(Guid organizationId, ChangePlanCommand cmd) {
            var plan = await plans.GetByCodeAsync(cmd.PlanCode?.Trim().ToLowerInvariant() ?? "")
                ?? throw new NotFoundException("Plan no encontrado");

            int? seats = null;
            if (plan.IsPerSeat) {
                if (cmd.Seats is not int n || n < 1)
                    throw new InvalidOperationException("Indica cuántas plazas quieres contratar (mínimo 1).");
                if (cmd.EnforceSeatMaximum && plan.MaxSeats is int max && n > max)
                    throw new InvalidOperationException($"El plan {plan.Name} admite como máximo {max} plazas.");
                seats = n;
            }

            // Bloqueo de la organización: serializa el cambio con invitaciones y aceptaciones.
            return await unitOfWork.ExecuteInTransactionAsync(async () => {
                await orgs.LockAsync(organizationId);
                var sub = await subscriptions.GetByOrganizationAsync(organizationId);
                var isNew = sub is null;
                sub ??= new Subscription { OrganizationId = organizationId };

                if (sub.PlanId != plan.Id || sub.BillingPeriod != cmd.Period)
                    sub.CurrentPeriodStart = DateTime.UtcNow;

                // Solo la FK: el plan leído sin tracking no debe adjuntarse al contexto.
                sub.PlanId = plan.Id;
                sub.BillingPeriod = cmd.Period;
                sub.Seats = seats;
                sub.Status = cmd.Status;
                sub.CurrentPeriodEnd = plan.IsFree ? null : cmd.CurrentPeriodEnd;
                sub.TrialEndsAt = cmd.TrialEndsAt;
                sub.CancelAtPeriodEnd = cmd.CancelAtPeriodEnd;
                sub.CanceledAt = cmd.Status == SubscriptionStatus.Canceled ? DateTime.UtcNow : null;
                if (cmd.ExternalCustomerId is not null) sub.ExternalCustomerId = cmd.ExternalCustomerId;
                // Volver a un plan sin pago desvincula la suscripción externa (el cliente se conserva).
                sub.ExternalSubscriptionId = plan.IsFree ? null : cmd.ExternalSubscriptionId ?? sub.ExternalSubscriptionId;

                if (isNew) await subscriptions.AddAsync(sub);
                else await subscriptions.UpdateAsync(sub);
                return sub;
            });
        }

        public async Task<SubscriptionDto> GetForOrganizationAsync(
            Guid organizationId, SeatUsageDto usage, bool canManageBilling, bool paymentsEnabled) {
            var entitlement = await GetEntitlementAsync(organizationId);
            var sub = entitlement.Subscription;
            var effective = ToDto(entitlement.Plan);
            if (sub is null) {
                return new SubscriptionDto(effective, effective, nameof(SubscriptionStatus.Active),
                    nameof(BillingPeriod.Monthly), null, DateTime.UtcNow, null, null, false, usage, canManageBilling,
                    paymentsEnabled);
            }
            return new SubscriptionDto(
                ToDto(sub.Plan), effective, sub.Status.ToString(), sub.BillingPeriod.ToString(), sub.Seats,
                sub.CurrentPeriodStart, sub.CurrentPeriodEnd, sub.TrialEndsAt, sub.CancelAtPeriodEnd,
                usage, canManageBilling, paymentsEnabled);
        }

        private async Task<Plan> RequireFreePlanAsync()
            => await plans.GetByCodeAsync(Plan.FreeCode)
               ?? throw new InvalidOperationException("Falta el plan gratuito en el catálogo (migración 'Subscriptions').");

        public static PlanDto ToDto(Plan p) => new(
            p.Code, p.Name, p.Description, p.IsPerSeat, p.MaxSeats,
            p.MonthlyPrice, p.YearlyPrice, p.Currency, p.IsFree);
    }
}

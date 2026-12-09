using Microsoft.Extensions.Options;
using Zezame.Api.Billing;
using Zezame.Api.Exceptions;
using Zezame.Domain.Entities;
using Zezame.Domain.Interfaces;

namespace Zezame.Api.Services {
    /// <summary>
    /// Cobro de suscripciones con el proveedor de pagos (Fase 8).
    ///
    /// - Contratar: el Owner elige plan y plazas; se le redirige a la página de pago
    ///   del proveedor. La aplicación no recibe datos de tarjeta.
    /// - Gestionar (cambiar plazas, tarjeta, cancelar): portal de cliente del proveedor.
    /// - El estado local SOLO cambia por webhook verificado. Cada evento relee la
    ///   suscripción del proveedor, así que procesar eventos repetidos o desordenados
    ///   deja siempre el mismo resultado.
    /// </summary>
    public class PaymentService(
        IPaymentGateway gateway,
        IOptions<StripeOptions> options,
        SubscriptionService subscriptions,
        SeatService seats,
        ISubscriptionRepository subscriptionRepo,
        IPlanRepository plans,
        IUserRepository users,
        ITenantContext tenant,
        IConfiguration cfg,
        ILogger<PaymentService> logger) {

        private readonly StripeOptions _options = options.Value;
        private string FrontendUrl => (cfg["FrontendUrl"] ?? "http://localhost:4200").TrimEnd('/');
        private string BillingUrl => $"{FrontendUrl}/dashboard/billing";

        public bool PaymentsEnabled => _options.IsConfigured;

        public async Task<string> StartCheckoutAsync(Guid ownerId, string planCode, int seatsRequested) {
            EnsureConfigured();
            var orgId = RequireOrganization();
            var plan = await plans.GetByCodeAsync(planCode.Trim().ToLowerInvariant());
            if (plan is null || !plan.IsActive || plan.IsFree)
                throw new InvalidOperationException("Elige un plan de pago válido.");
            if (!_options.Products.TryGetValue(plan.Code, out var productId))
                throw new ServiceUnavailableException($"El plan {plan.Name} no está disponible para contratar en este entorno.");

            var seatsNeeded = plan.IsPerSeat ? seatsRequested : 1;
            if (plan.IsPerSeat) {
                if (seatsRequested < 1)
                    throw new InvalidOperationException("Indica cuántas plazas quieres contratar (mínimo 1).");
                if (plan.MaxSeats is int max && seatsRequested > max)
                    throw new InvalidOperationException($"El plan {plan.Name} admite como máximo {max} plazas.");
                var usage = await seats.GetUsageAsync(orgId);
                if (seatsRequested < usage.ActiveUsers)
                    throw new InvalidOperationException(
                        $"Tu organización tiene {usage.ActiveUsers} usuarios activos: contrata al menos {usage.ActiveUsers} plazas.");
            }

            var current = await subscriptionRepo.GetByOrganizationAsync(orgId);
            if (current is { ExternalSubscriptionId: not null, GrantsPlan: true })
                throw new ConflictException(
                    "Ya tienes una suscripción de pago. Cambia de plan o de plazas desde «Gestionar suscripción».");

            var owner = await users.GetInOrganizationAsync(orgId, ownerId)
                ?? throw new NotFoundException("Usuario no encontrado");

            return await gateway.CreateCheckoutUrlAsync(new CheckoutRequest(
                orgId, current?.ExternalCustomerId, owner.Email, productId, seatsNeeded,
                SuccessUrl: $"{BillingUrl}?checkout=success",
                CancelUrl: $"{BillingUrl}?checkout=cancel"));
        }

        public async Task<string> OpenPortalAsync() {
            EnsureConfigured();
            var orgId = RequireOrganization();
            var current = await subscriptionRepo.GetByOrganizationAsync(orgId);
            if (current?.ExternalCustomerId is not string customerId)
                throw new ConflictException("Tu organización todavía no tiene datos de facturación. Contrata un plan primero.");
            return await gateway.CreatePortalUrlAsync(customerId, BillingUrl);
        }

        /// <summary>Procesa un webhook. Firma inválida → InvalidOperationException (400).</summary>
        public async Task HandleWebhookAsync(string json, string? signature) {
            var evt = gateway.ParseWebhook(json, signature);
            switch (evt.Type) {
                case "checkout.session.completed":
                case "customer.subscription.created":
                case "customer.subscription.updated":
                case "customer.subscription.deleted":
                case "customer.subscription.paused":
                case "customer.subscription.resumed":
                    break;
                default:
                    logger.LogDebug("Webhook {Type} ({EventId}) ignorado", evt.Type, evt.Id);
                    return;
            }
            if (evt.SubscriptionId is null) {
                logger.LogWarning("Webhook {Type} ({EventId}) sin suscripción asociada", evt.Type, evt.Id);
                return;
            }

            var external = await gateway.GetSubscriptionAsync(evt.SubscriptionId);
            if (external is null) {
                logger.LogWarning("Suscripción {SubscriptionId} no encontrada en el proveedor", evt.SubscriptionId);
                return;
            }
            await SyncAsync(external, evt.OrganizationId);
        }

        /// <summary>Lleva la suscripción local al estado que tiene en el proveedor.</summary>
        public async Task SyncAsync(ExternalSubscription external, Guid? organizationHint = null) {
            var orgId = external.OrganizationId ?? organizationHint;
            if (orgId is null) {
                logger.LogWarning("Suscripción {SubscriptionId} sin organización en metadata: no se sincroniza", external.Id);
                return;
            }

            var local = await subscriptionRepo.GetByOrganizationAsync(orgId.Value);
            if (local is null) {
                logger.LogWarning("Organización {OrganizationId} de la suscripción {SubscriptionId} no tiene suscripción local",
                    orgId, external.Id);
                return;
            }
            // Un evento de otra suscripción anterior (p. ej. una cancelada) no debe pisar la vigente.
            if (local.ExternalSubscriptionId is not null && local.ExternalSubscriptionId != external.Id && local.GrantsPlan) {
                logger.LogInformation("Evento de la suscripción {Old} ignorado: la vigente es {Current}",
                    external.Id, local.ExternalSubscriptionId);
                return;
            }

            var status = MapStatus(external.Status);
            if (status == SubscriptionStatus.Canceled) {
                await subscriptions.ChangePlanAsync(orgId.Value, new ChangePlanCommand(
                    Plan.FreeCode, BillingPeriod.Monthly, null, SubscriptionStatus.Active,
                    ExternalCustomerId: external.CustomerId));
                logger.LogInformation("Organización {OrganizationId}: suscripción {SubscriptionId} cancelada, vuelve al plan gratuito",
                    orgId, external.Id);
                return;
            }

            var planCode = _options.PlanCodeForProduct(external.ProductId);
            if (planCode is null) {
                logger.LogError("Producto {ProductId} sin plan configurado (Stripe:Products); suscripción {SubscriptionId} no sincronizada",
                    external.ProductId, external.Id);
                return;
            }

            await subscriptions.ChangePlanAsync(orgId.Value, new ChangePlanCommand(
                planCode, BillingPeriod.Monthly, Math.Max(1, external.Quantity), status,
                external.CurrentPeriodEnd, external.TrialEnd, external.CancelAtPeriodEnd,
                external.CustomerId, external.Id, EnforceSeatMaximum: false));
            logger.LogInformation("Organización {OrganizationId}: plan {Plan} ({Status}, {Seats} plazas)",
                orgId, planCode, status, external.Quantity);
        }

        internal static SubscriptionStatus MapStatus(string status) => status switch {
            "active" => SubscriptionStatus.Active,
            "trialing" => SubscriptionStatus.Trialing,
            "past_due" => SubscriptionStatus.PastDue,
            "canceled" or "incomplete_expired" => SubscriptionStatus.Canceled,
            // incomplete, unpaid, paused: sin plan de pago en vigor.
            _ => SubscriptionStatus.Incomplete,
        };

        private void EnsureConfigured() {
            if (!_options.IsConfigured)
                throw new ServiceUnavailableException("Los pagos no están configurados en este entorno.");
        }

        private Guid RequireOrganization()
            => tenant.CurrentOrganizationId ?? throw new ForbiddenException("Sin organización");
    }
}

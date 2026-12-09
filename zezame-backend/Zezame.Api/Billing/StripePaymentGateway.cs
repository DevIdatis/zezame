using System.Collections.Concurrent;
using Microsoft.Extensions.Options;
using Stripe;
using Stripe.Checkout;
using Zezame.Api.Exceptions;

namespace Zezame.Api.Billing {
    public class StripePaymentGateway(IOptions<StripeOptions> options, ILogger<StripePaymentGateway> logger) : IPaymentGateway {
        public const string OrganizationMetadataKey = "organization_id";

        private readonly StripeOptions _options = options.Value;
        private readonly Lazy<StripeClient> _client = new(() => new StripeClient(options.Value.SecretKey));
        // Precio por defecto de cada producto: cambia raramente, se cachea en memoria.
        private static readonly ConcurrentDictionary<string, string> PriceByProduct = new();

        public Task<string> CreateCheckoutUrlAsync(CheckoutRequest r, CancellationToken ct = default)
            => UserFacingAsync(() => CheckoutAsync(r, ct));

        public Task<string> CreatePortalUrlAsync(string customerId, string returnUrl, CancellationToken ct = default)
            => UserFacingAsync(() => PortalAsync(customerId, returnUrl, ct));

        /// <summary>
        /// Errores del proveedor en acciones del usuario: se registran con detalle y se
        /// devuelve un mensaje comprensible (503) sin exponer información interna.
        /// </summary>
        private async Task<string> UserFacingAsync(Func<Task<string>> action) {
            try {
                return await action();
            } catch (StripeException e) {
                logger.LogError(e, "Error de Stripe ({Type}/{Code}): {Message}",
                    e.StripeError?.Type, e.StripeError?.Code, e.StripeError?.Message ?? e.Message);
                throw new ServiceUnavailableException(
                    "No se pudo conectar con el sistema de pagos. Inténtalo de nuevo en unos minutos.");
            }
        }

        private async Task<string> CheckoutAsync(CheckoutRequest r, CancellationToken ct) {
            var priceId = await DefaultPriceAsync(r.ProductId, ct);
            var metadata = new Dictionary<string, string> { [OrganizationMetadataKey] = r.OrganizationId.ToString() };
            var session = await new SessionService(_client.Value).CreateAsync(new SessionCreateOptions {
                Mode = "subscription",
                Customer = r.CustomerId,
                CustomerEmail = r.CustomerId is null ? r.CustomerEmail : null,
                ClientReferenceId = r.OrganizationId.ToString(),
                LineItems = [new SessionLineItemOptions { Price = priceId, Quantity = r.Seats }],
                SubscriptionData = new SessionSubscriptionDataOptions { Metadata = metadata },
                Metadata = metadata,
                AutomaticTax = new SessionAutomaticTaxOptions { Enabled = _options.AutomaticTax },
                // Con impuestos automáticos, la dirección determina el IVA y se guarda en el cliente.
                BillingAddressCollection = _options.AutomaticTax ? "required" : "auto",
                TaxIdCollection = _options.AutomaticTax ? new SessionTaxIdCollectionOptions { Enabled = true } : null,
                CustomerUpdate = _options.AutomaticTax && r.CustomerId is not null
                    ? new SessionCustomerUpdateOptions { Address = "auto", Name = "auto" }
                    : null,
                SuccessUrl = r.SuccessUrl,
                CancelUrl = r.CancelUrl,
                Locale = "es",
            }, cancellationToken: ct);
            return session.Url;
        }

        private async Task<string> PortalAsync(string customerId, string returnUrl, CancellationToken ct) {
            var session = await new Stripe.BillingPortal.SessionService(_client.Value).CreateAsync(
                new Stripe.BillingPortal.SessionCreateOptions { Customer = customerId, ReturnUrl = returnUrl, Locale = "es" },
                cancellationToken: ct);
            return session.Url;
        }

        public async Task<ExternalSubscription?> GetSubscriptionAsync(string subscriptionId, CancellationToken ct = default) {
            try {
                var s = await new SubscriptionService(_client.Value).GetAsync(subscriptionId, cancellationToken: ct);
                return FromStripe(s);
            } catch (StripeException e) when (e.StripeError?.Code == "resource_missing") {
                return null;
            }
        }

        /// <summary>
        /// Traduce la suscripción de Stripe. Una cancelación programada puede venir como
        /// cancel_at_period_end = true o, en versiones recientes de la API (y desde el
        /// portal), como una fecha en cancel_at: ambas cuentan como «termina el ...».
        /// </summary>
        public static ExternalSubscription FromStripe(Subscription s) {
            var item = s.Items?.Data?.FirstOrDefault();
            DateTime? periodEnd = item?.CurrentPeriodEnd;
            if (s.CancelAt is DateTime cancelAt && (periodEnd is null || cancelAt < periodEnd))
                periodEnd = cancelAt;
            return new ExternalSubscription(
                s.Id,
                s.CustomerId,
                item?.Price?.ProductId,
                (int)(item?.Quantity ?? 0),
                s.Status,
                item?.CurrentPeriodStart,
                periodEnd,
                s.TrialEnd,
                s.CancelAtPeriodEnd || s.CancelAt is not null,
                OrganizationIdFrom(s.Metadata));
        }

        public PaymentEvent ParseWebhook(string json, string? signatureHeader)
            => Parse(json, signatureHeader, _options.WebhookSecret);

        /// <summary>Verificación de firma y extracción, compartida con los tests.</summary>
        public static PaymentEvent Parse(string json, string? signatureHeader, string? webhookSecret) {
            if (string.IsNullOrWhiteSpace(webhookSecret))
                throw new InvalidOperationException("Webhook de pagos no configurado.");
            Event evt;
            try {
                evt = EventUtility.ConstructEvent(json, signatureHeader, webhookSecret, throwOnApiVersionMismatch: false);
            } catch (StripeException) {
                throw new InvalidOperationException("Firma del webhook no válida.");
            }

            return evt.Data.Object switch {
                Session s => new PaymentEvent(evt.Id, evt.Type, s.SubscriptionId, s.CustomerId,
                    Guid.TryParse(s.ClientReferenceId, out var org) ? org : OrganizationIdFrom(s.Metadata)),
                Subscription sub => new PaymentEvent(evt.Id, evt.Type, sub.Id, sub.CustomerId, OrganizationIdFrom(sub.Metadata)),
                _ => new PaymentEvent(evt.Id, evt.Type, null, null, null),
            };
        }

        private async Task<string> DefaultPriceAsync(string productId, CancellationToken ct) {
            if (PriceByProduct.TryGetValue(productId, out var cached)) return cached;
            var product = await new ProductService(_client.Value).GetAsync(productId, cancellationToken: ct);
            var priceId = product.DefaultPriceId
                ?? throw new InvalidOperationException($"El producto {productId} no tiene precio por defecto en Stripe.");
            PriceByProduct[productId] = priceId;
            return priceId;
        }

        private static Guid? OrganizationIdFrom(IDictionary<string, string>? metadata)
            => metadata is not null && metadata.TryGetValue(OrganizationMetadataKey, out var v) && Guid.TryParse(v, out var id)
                ? id : null;
    }
}

using System.Collections.Concurrent;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Zezame.Api.Billing;

namespace Zezame.Tests.Infrastructure {
    /// <summary>
    /// Proveedor de pagos simulado: guarda las suscripciones "en Stripe" y las peticiones
    /// de checkout/portal. La verificación de webhooks usa el código real (firma HMAC de Stripe).
    /// </summary>
    public sealed class FakePaymentGateway(string webhookSecret) : IPaymentGateway {
        public const string StarterProduct = "prod_test_starter";
        public const string BusinessProduct = "prod_test_business";

        public ConcurrentDictionary<string, ExternalSubscription> Subscriptions { get; } = new();
        public ConcurrentBag<CheckoutRequest> Checkouts { get; } = new();

        public Task<string> CreateCheckoutUrlAsync(CheckoutRequest request, CancellationToken ct = default) {
            Checkouts.Add(request);
            return Task.FromResult($"https://checkout.stripe.test/c/{Guid.NewGuid():N}");
        }

        public Task<string> CreatePortalUrlAsync(string customerId, string returnUrl, CancellationToken ct = default)
            => Task.FromResult($"https://billing.stripe.test/p/{customerId}");

        public Task<ExternalSubscription?> GetSubscriptionAsync(string subscriptionId, CancellationToken ct = default)
            => Task.FromResult(Subscriptions.TryGetValue(subscriptionId, out var s) ? s : null);

        public PaymentEvent ParseWebhook(string json, string? signatureHeader)
            => StripePaymentGateway.Parse(json, signatureHeader, webhookSecret);

        /// <summary>Registra (o actualiza) una suscripción en el "proveedor".</summary>
        public ExternalSubscription Put(Guid organizationId, string id, string product, int quantity, string status = "active",
            bool cancelAtPeriodEnd = false, string? customerId = null) {
            var sub = new ExternalSubscription(id, customerId ?? $"cus_{organizationId:N}", product, quantity, status,
                DateTime.UtcNow, DateTime.UtcNow.AddMonths(1), null, cancelAtPeriodEnd, organizationId);
            Subscriptions[id] = sub;
            return sub;
        }

        // ===== Construcción de webhooks firmados como los envía Stripe =====

        public static string EventJson(string type, object dataObject) => JsonSerializer.Serialize(new Dictionary<string, object> {
            ["id"] = $"evt_{Guid.NewGuid():N}",
            ["object"] = "event",
            ["type"] = type,
            ["api_version"] = "2025-01-27.acacia",
            ["created"] = DateTimeOffset.UtcNow.ToUnixTimeSeconds(),
            ["livemode"] = false,
            ["data"] = new Dictionary<string, object> { ["object"] = dataObject },
        });

        public static object SessionObject(Guid organizationId, string subscriptionId, string customerId) => new Dictionary<string, object> {
            ["id"] = $"cs_{Guid.NewGuid():N}",
            ["object"] = "checkout.session",
            ["mode"] = "subscription",
            ["subscription"] = subscriptionId,
            ["customer"] = customerId,
            ["client_reference_id"] = organizationId.ToString(),
            ["metadata"] = new Dictionary<string, string> { ["organization_id"] = organizationId.ToString() },
        };

        public static object SubscriptionObject(Guid organizationId, string subscriptionId, string customerId) => new Dictionary<string, object> {
            ["id"] = subscriptionId,
            ["object"] = "subscription",
            ["customer"] = customerId,
            ["metadata"] = new Dictionary<string, string> { ["organization_id"] = organizationId.ToString() },
        };

        public static string Sign(string json, string secret) {
            var t = DateTimeOffset.UtcNow.ToUnixTimeSeconds();
            using var hmac = new HMACSHA256(Encoding.UTF8.GetBytes(secret));
            var hash = Convert.ToHexString(hmac.ComputeHash(Encoding.UTF8.GetBytes($"{t}.{json}"))).ToLowerInvariant();
            return $"t={t},v1={hash}";
        }
    }
}

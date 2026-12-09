namespace Zezame.Api.Billing {
    /// <summary>Configuración de Stripe. Las claves van en user-secrets o variables de entorno, nunca en el repositorio.</summary>
    public class StripeOptions {
        public string? SecretKey { get; set; }
        public string? WebhookSecret { get; set; }
        /// <summary>Código de plan → id de producto de Stripe (prod_...). Distinto en pruebas y producción.</summary>
        public Dictionary<string, string> Products { get; set; } = new(StringComparer.OrdinalIgnoreCase);
        /// <summary>
        /// Impuestos automáticos (Stripe Tax): Stripe añade el IVA según la dirección de
        /// facturación y permite indicar el NIF. Requiere Stripe Tax activo en la cuenta.
        /// </summary>
        public bool AutomaticTax { get; set; }

        public bool IsConfigured => !string.IsNullOrWhiteSpace(SecretKey);

        public string? PlanCodeForProduct(string? productId)
            => productId is null ? null : Products.FirstOrDefault(p => p.Value == productId).Key;
    }

    public record CheckoutRequest(
        Guid OrganizationId,
        string? CustomerId,
        string CustomerEmail,
        string ProductId,
        int Seats,
        string SuccessUrl,
        string CancelUrl);

    /// <summary>Estado de una suscripción en el proveedor, leído en el momento.</summary>
    public record ExternalSubscription(
        string Id,
        string CustomerId,
        string? ProductId,
        int Quantity,
        string Status,
        DateTime? CurrentPeriodStart,
        DateTime? CurrentPeriodEnd,
        DateTime? TrialEnd,
        bool CancelAtPeriodEnd,
        Guid? OrganizationId);

    /// <summary>Evento de webhook ya verificado (firma válida).</summary>
    public record PaymentEvent(string Id, string Type, string? SubscriptionId, string? CustomerId, Guid? OrganizationId);

    /// <summary>
    /// Proveedor de pagos. La tarjeta se introduce siempre en la página alojada del
    /// proveedor: la aplicación nunca recibe ni guarda datos de pago.
    /// </summary>
    public interface IPaymentGateway {
        Task<string> CreateCheckoutUrlAsync(CheckoutRequest request, CancellationToken ct = default);
        Task<string> CreatePortalUrlAsync(string customerId, string returnUrl, CancellationToken ct = default);
        Task<ExternalSubscription?> GetSubscriptionAsync(string subscriptionId, CancellationToken ct = default);
        /// <summary>Verifica la firma y extrae el evento. Lanza <see cref="InvalidOperationException"/> si no es válido.</summary>
        PaymentEvent ParseWebhook(string json, string? signatureHeader);
    }
}

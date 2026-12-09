using Zezame.Domain.Base;

namespace Zezame.Domain.Entities {
    public enum SubscriptionStatus {
        Trialing = 0,
        Active = 1,
        /// <summary>Pago fallido; se mantiene el plan durante el periodo de gracia del proveedor.</summary>
        PastDue = 2,
        Canceled = 3,
        /// <summary>Alta iniciada sin pago confirmado.</summary>
        Incomplete = 4
    }

    public enum BillingPeriod {
        Monthly = 0,
        Yearly = 1
    }

    /// <summary>
    /// Suscripción vigente de una organización (exactamente una por organización).
    /// </summary>
    public class Subscription : BaseEntity {
        public Guid OrganizationId { get; set; }
        public Organization Organization { get; set; } = null!;

        public Guid PlanId { get; set; }
        public Plan Plan { get; set; } = null!;

        public SubscriptionStatus Status { get; set; } = SubscriptionStatus.Active;
        public BillingPeriod BillingPeriod { get; set; } = BillingPeriod.Monthly;

        /// <summary>
        /// Plazas contratadas (planes por plaza) o asignadas manualmente.
        /// null = las del plan (<see cref="Plan.MaxSeats"/>).
        /// </summary>
        public int? Seats { get; set; }

        public DateTime CurrentPeriodStart { get; set; } = DateTime.UtcNow;
        /// <summary>Fin del periodo pagado; null en el plan gratuito.</summary>
        public DateTime? CurrentPeriodEnd { get; set; }
        public DateTime? TrialEndsAt { get; set; }
        public bool CancelAtPeriodEnd { get; set; }
        public DateTime? CanceledAt { get; set; }

        // Identificadores en el proveedor de pagos (Fase 8).
        public string? ExternalCustomerId { get; set; }
        public string? ExternalSubscriptionId { get; set; }

        /// <summary>
        /// El plan contratado está en vigor. Si no (cancelada o pago no completado),
        /// la organización tiene los derechos del plan gratuito.
        /// </summary>
        public bool GrantsPlan =>
            Status is SubscriptionStatus.Active or SubscriptionStatus.Trialing or SubscriptionStatus.PastDue;
    }
}

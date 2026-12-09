using Zezame.Domain.Base;

namespace Zezame.Domain.Entities {
    /// <summary>
    /// Plan comercial del catálogo. Los precios viven en BD (semilla en la migración
    /// <c>Subscriptions</c>) para poder cambiarlos sin desplegar.
    /// </summary>
    public class Plan : BaseEntity {
        public const string FreeCode = "free";
        public const string ProCode = "pro";
        public const string BusinessCode = "business";

        /// <summary>Identificador estable (free, pro, business). Único.</summary>
        public string Code { get; set; } = null!;
        public string Name { get; set; } = null!;
        public string Description { get; set; } = string.Empty;

        /// <summary>
        /// true: se paga por plaza y la suscripción indica cuántas se contratan.
        /// false: precio fijo con <see cref="MaxSeats"/> plazas.
        /// </summary>
        public bool IsPerSeat { get; set; }

        /// <summary>
        /// Plazas del plan (si no es por plaza) o máximo contratable (si lo es).
        /// null = ilimitadas.
        /// </summary>
        public int? MaxSeats { get; set; }

        /// <summary>Precio mensual (por plaza si <see cref="IsPerSeat"/>).</summary>
        public decimal MonthlyPrice { get; set; }
        /// <summary>Precio anual (por plaza si <see cref="IsPerSeat"/>).</summary>
        public decimal YearlyPrice { get; set; }
        public string Currency { get; set; } = "EUR";

        /// <summary>Visible y contratable. Los planes retirados se conservan para las suscripciones existentes.</summary>
        public bool IsActive { get; set; } = true;
        public int SortOrder { get; set; }

        // Identificadores de precio en el proveedor de pagos (Fase 8).
        public string? ExternalMonthlyPriceId { get; set; }
        public string? ExternalYearlyPriceId { get; set; }

        public bool IsFree => MonthlyPrice == 0 && YearlyPrice == 0;
    }
}

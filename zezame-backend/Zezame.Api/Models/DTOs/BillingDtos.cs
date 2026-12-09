namespace Zezame.Api.Models.DTOs {
    public record PlanDto(
        string Code, string Name, string Description, bool IsPerSeat, int? MaxSeats,
        decimal MonthlyPrice, decimal? YearlyPrice, string Currency, bool IsFree);

    /// <summary>
    /// Suscripción de la organización. <c>Plan</c> es el contratado; <c>EffectivePlan</c>
    /// el que se aplica ahora (el gratuito si la suscripción está cancelada o incompleta).
    /// </summary>
    public record SubscriptionDto(
        PlanDto Plan,
        PlanDto EffectivePlan,
        string Status,
        string BillingPeriod,
        int? Seats,
        DateTime CurrentPeriodStart,
        DateTime? CurrentPeriodEnd,
        DateTime? TrialEndsAt,
        bool CancelAtPeriodEnd,
        SeatUsageDto Usage,
        bool CanManageBilling,
        bool PaymentsEnabled);

    public record CheckoutDto(string PlanCode, int Seats);
    public record RedirectDto(string Url);
}

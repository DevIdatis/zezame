using Zezame.Domain.Entities;

namespace Zezame.Domain.Interfaces {
    public record PlanCount(string Code, string Name, int Organizations, int Seats);

    /// <summary>Métricas globales. El MRR solo cuenta suscripciones cobradas por el proveedor de pagos.</summary>
    public record PlatformStats(
        int Organizations, int ActiveOrganizations, int SuspendedOrganizations,
        int Users, int ActiveUsers, IReadOnlyList<PlanCount> ByPlan,
        decimal BilledMonthlyRevenue, int BilledSubscriptions, int ManualSubscriptions, string Currency);

    public record OrganizationQuery(string? Search, bool? IsActive, string? PlanCode, int Page, int PageSize);

    public record OrganizationSummary(
        Guid Id, string Name, bool IsActive, DateTime CreatedAt,
        string? OwnerName, string? OwnerEmail,
        string PlanCode, string PlanName, SubscriptionStatus Status, int? Seats, bool Billed,
        int ActiveUsers);

    public record PagedResult<T>(IReadOnlyList<T> Items, int Total, int Page, int PageSize);

    public record OrganizationMemberInfo(
        Guid Id, string FullName, string Email, OrganizationRole Role, bool IsActive, bool EmailConfirmed, DateTime CreatedAt);

    /// <summary>Indicadores de uso agregados: nunca el contenido (proyectos, tiempos) de la organización.</summary>
    public record OrganizationActivity(int Projects, int TimeEntriesLast30Days, DateTime? LastTimeEntryAt, int PendingInvitations);

    /// <summary>Consultas de la administración de plataforma: cruzan organizaciones a propósito.</summary>
    public interface IPlatformRepository {
        Task<PlatformStats> GetStatsAsync();
        Task<PagedResult<OrganizationSummary>> SearchOrganizationsAsync(OrganizationQuery query);
        Task<OrganizationSummary?> GetOrganizationSummaryAsync(Guid organizationId);
        Task<IReadOnlyList<OrganizationMemberInfo>> GetMembersAsync(Guid organizationId);
        Task<OrganizationActivity> GetActivityAsync(Guid organizationId);
        Task<PagedResult<PlatformAuditLog>> GetAuditAsync(Guid? organizationId, int page, int pageSize);
        Task AddAuditAsync(PlatformAuditLog entry);
    }
}

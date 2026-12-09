using Zezame.Domain.Interfaces;

namespace Zezame.Api.Models.DTOs {
    public record PagedDto<T>(IReadOnlyList<T> Items, int Total, int Page, int PageSize);

    public record PlatformStatsDto(
        int Organizations, int ActiveOrganizations, int SuspendedOrganizations,
        int Users, int ActiveUsers, IReadOnlyList<PlanCount> ByPlan,
        decimal BilledMonthlyRevenue, int BilledSubscriptions, int ManualSubscriptions, string Currency);

    public record PlatformOrganizationDto(
        Guid Id, string Name, bool IsActive, DateTime CreatedAt,
        string? OwnerName, string? OwnerEmail,
        string PlanCode, string PlanName, string Status, int? Seats, bool Billed, int ActiveUsers);

    public record PlatformMemberDto(
        Guid Id, string FullName, string Email, string Role, bool IsActive, bool EmailConfirmed, DateTime CreatedAt);

    public record AuditEntryDto(
        Guid Id, DateTime CreatedAt, string ActorEmail, string Action,
        Guid? OrganizationId, string? OrganizationName, string? Summary, string? Reason);

    public record PlatformOrganizationDetailDto(
        PlatformOrganizationDto Organization,
        SubscriptionDto Subscription,
        IReadOnlyList<PlatformMemberDto> Members,
        OrganizationActivity Activity,
        IReadOnlyList<AuditEntryDto> RecentAudit);

    public record SuspendOrganizationDto(string Reason);
    public record ReactivateOrganizationDto(string? Reason);
    public record AssignPlanDto(string PlanCode, int? Seats, string Reason);
}

namespace Zezame.Api.Models.DTOs {
    public record MemberDto(
        Guid Id,
        string Email,
        string FullName,
        string Role,
        bool IsActive,
        bool EmailConfirmed,
        DateTime CreatedAt,
        bool IsCurrentUser
    );

    public record ChangeRoleDto(string Role);
    public record TransferOwnershipDto(Guid NewOwnerId);

    public record SeatUsageDto(int Limit, int ActiveUsers, int PendingInvitations, int Available);
}

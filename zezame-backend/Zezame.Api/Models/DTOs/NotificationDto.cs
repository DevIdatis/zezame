namespace Zezame.Api.Models.DTOs {
    public record NotificationDto(
        Guid Id,
        string Title,
        string Message,
        string Type,
        bool IsRead,
        DateTime CreatedAt,
        // Timer, Corrections, Tasks, Team, Security o General (para filtrar) y adónde lleva.
        string Category = "General",
        string? Link = null
    );

    public record NotificationPageDto(IReadOnlyList<NotificationDto> Items, int Total, int Page, int PageSize, int Unread);

    /// <summary>Acción sobre varias notificaciones: read, unread o delete.</summary>
    public record NotificationBulkDto(string Action, IReadOnlyList<Guid>? Ids);
}

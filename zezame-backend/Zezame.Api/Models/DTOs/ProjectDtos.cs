namespace Zezame.Api.Models.DTOs {
    public record CreateProjectDto(
        string Name,
        string? Description,
        string? Color,
        string? Emoji = null,
        DateTime? Deadline = null
    );

    public record UpdateProjectDto(
        string? Name,
        string? Description,
        string? Color,
        string? Emoji,
        DateTime? Deadline,
        string? Status,
        // Deadline null significa «no cambiar»; para quitar la fecha de finalización, true.
        bool ClearDeadline = false
    );

    public record ProjectDto(
        Guid Id,
        string Name,
        string? Description,
        string Color,
        string? Emoji,
        string Status,
        DateTime? Deadline,
        double Hours,
        int Progress,
        int MemberCount,
        int TasksCompleted,
        int TasksTotal,
        Guid OwnerId,
        string OwnerName,
        DateTime CreatedAt,
        // Si quien lo pide puede editarlo, gestionar miembros y borrarlo (misma regla que la API).
        bool CanManage = false
    );
}

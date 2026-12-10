namespace Zezame.Api.Models.DTOs {
    public record CreateActivityDto(
        string Name,
        string? Description,
        Guid ProjectId,
        string? Emoji = null,
        Guid? AssignedToId = null,
        int? EstimatedMinutes = null
    );
    public record ActivityDto(
        Guid Id,
        string Name,
        string? Description,
        string? Emoji,
        string Status,
        Guid ProjectId,
        string ProjectName,
        string? AssignedToName,
        int? EstimatedMinutes,
        int? ActualMinutes,
        DateTime CreatedAt,
        Guid? AssignedToId = null
    );

    /// <summary>Edición de una tarea (sin el estado, que va aparte). AssignedToId null = sin asignar.</summary>
    public record UpdateActivityDto(
        string Name,
        string? Description,
        string? Emoji = null,
        Guid? AssignedToId = null,
        int? EstimatedMinutes = null
    );

    /// <summary>Status: Todo, InProgress, Done o Cancelled.</summary>
    public record UpdateActivityStatusDto(string Status);
}

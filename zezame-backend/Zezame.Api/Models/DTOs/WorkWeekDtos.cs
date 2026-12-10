namespace Zezame.Api.Models.DTOs {
    /// <summary>
    /// Jornada de una persona: minutos previstos de lunes (0) a domingo (6). <c>Custom</c> indica
    /// si tiene jornada propia o hereda la de la organización (<c>OrganizationDays</c>).
    /// </summary>
    public record WorkWeekDto(Guid UserId, int[] Days, bool Custom, int[] OrganizationDays, int WeeklyMinutes);

    public record OrganizationWorkWeekDto(int[] Days, int WeeklyMinutes);

    public record UpdateWorkWeekDto(int[]? Days);
}

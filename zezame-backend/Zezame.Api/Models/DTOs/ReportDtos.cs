namespace Zezame.Api.Models.DTOs {
    public record CalendarDayDto(int Day, double Hours, int Events);

    public record DayEntryDto(
        Guid Id,
        string? Description,
        string? ProjectName,
        string? ActivityName,
        DateTime StartTime,
        DateTime? EndTime,
        int? DurationMin,
        string Type,
        Guid? ProjectId = null,
        Guid? ActivityId = null
    );

    public record DaySummaryDto(
        DateTime Date,
        int TotalMinutes,
        int TaskCount,
        IReadOnlyList<DayEntryDto> Entries
    );

    // Resumen del mes (4 stats con variación vs mes anterior).
    // TotalHours = solo trabajo; las pausas van aparte en BreakHours.
    public record SummaryDto(
        double TotalHours,
        double TotalChange,
        double AvgDailyHours,
        double AvgChange,
        double BreakHours,
        double BreakChange,
        int DaysWorked,
        double DaysChange
    );

    public record ProjectBreakdownDto(string Name, double Hours, int Percentage);

    /// <summary>Horas de la semana y objetivo según la jornada de la persona (días de la semana dentro del mes).</summary>
    public record WeeklyPointDto(string Week, double Hours, double Target);

    public record TeamMemberDto(string Name, string Avatar, double Hours, double BreakHours, string? AvatarKey = null);
}

namespace Zezame.Api.Models.DTOs {
    // ===== Informe por persona y rango de fechas (BL-12). Duraciones en minutos enteros. =====
    public record ReportPersonDto(Guid Id, string FullName, string Email, string Role, bool IsActive, bool Removed = false);

    /// <summary>TargetMinutes: jornada prevista ese día según la jornada de la persona.</summary>
    public record RangeDayDto(DateOnly Date, int WorkMinutes, int BreakMinutes, DateTime? FirstStart, DateTime? LastEnd, int TargetMinutes = 0);

    public record RangeProjectDto(string Name, int Minutes, int Percentage);

    public record RangeEntryDto(
        Guid Id,
        DateOnly Date,
        DateTime StartTime,
        DateTime? EndTime,
        int Minutes,
        string Type,
        Guid? ProjectId,
        string? ProjectName,
        Guid? ActivityId,
        string? ActivityName,
        string? Description
    );

    public record RangeReportDto(
        Guid UserId,
        string FullName,
        DateOnly From,
        DateOnly To,
        string TimeZone,
        int WorkMinutes,
        int BreakMinutes,
        int DaysWorked,
        int AvgDailyMinutes,
        IReadOnlyList<RangeDayDto> Days,
        IReadOnlyList<RangeProjectDto> Projects,
        IReadOnlyList<RangeEntryDto> Entries,
        // Objetivo según la jornada (BL-17), contado hasta TargetUntil: el final del rango o
        // hoy si el rango llega al futuro. Balance = trabajado − objetivo (horas extra si > 0).
        // TargetUntil es null si el rango empieza en el futuro (todavía no hay objetivo).
        int TargetMinutes = 0,
        int BalanceMinutes = 0,
        DateOnly? TargetUntil = null,
        int WeeklyTargetMinutes = 0
    );
}

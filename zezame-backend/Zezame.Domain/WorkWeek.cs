namespace Zezame.Domain {
    /// <summary>
    /// Jornada semanal: minutos de trabajo previstos para cada día, de lunes (índice 0) a
    /// domingo (índice 6). La organización tiene una y cada persona puede tener la suya
    /// (media jornada, turnos...); si no la tiene, hereda la de la organización.
    /// </summary>
    public static class WorkWeek {
        public const int Days = 7;
        public const int MaxDailyMinutes = 24 * 60;

        /// <summary>8 h de lunes a viernes (40 h semanales).</summary>
        public static int[] Default => [480, 480, 480, 480, 480, 0, 0];

        /// <summary>Índice 0..6 (lunes..domingo) de un día.</summary>
        public static int Index(DayOfWeek day) => ((int)day + 6) % 7;

        public static int MinutesOn(IReadOnlyList<int> week, DateOnly date) => week[Index(date.DayOfWeek)];

        /// <summary>Minutos previstos entre dos fechas, ambas incluidas (0 si to &lt; from).</summary>
        public static int MinutesBetween(IReadOnlyList<int> week, DateOnly from, DateOnly to) {
            var total = 0;
            for (var d = from; d <= to; d = d.AddDays(1)) total += MinutesOn(week, d);
            return total;
        }

        /// <summary>Null si es válida; si no, el motivo.</summary>
        public static string? Validate(IReadOnlyList<int>? week) {
            if (week is null || week.Count != Days) return "La jornada debe tener un valor para cada día de la semana (7).";
            if (week.Any(m => m is < 0 or > MaxDailyMinutes)) return "Cada día debe estar entre 0 y 24 horas.";
            return null;
        }
    }
}

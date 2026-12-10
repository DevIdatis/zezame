using Zezame.Domain.Entities;

namespace Zezame.Api.Services {
    /// <summary>
    /// Cálculo de duraciones a partir de las marcas de tiempo, no de <c>DurationMin</c>.
    /// <c>DurationMin</c> es un entero de minutos y se guardaba truncado: cada tramo perdía
    /// sus segundos (40 s → 0 min). Los informes suman segundos exactos y redondean al final.
    /// </summary>
    public static class Durations {
        /// <summary>Segundos de una entrada cerrada (0 si sigue en curso).</summary>
        public static double Seconds(TimeEntry e)
            => e.EndTime is { } end ? Math.Max(0, (end - e.StartTime).TotalSeconds) : 0;

        /// <summary>Minutos redondeados al más cercano, para el campo <c>DurationMin</c>.</summary>
        public static int RoundedMinutes(DateTime start, DateTime end)
            => (int)Math.Round((end - start).TotalMinutes, MidpointRounding.AwayFromZero);

        /// <summary>Minutos redondeados al más cercano a partir de segundos acumulados.</summary>
        public static int ToMinutes(double seconds)
            => (int)Math.Round(seconds / 60.0, MidpointRounding.AwayFromZero);

        /// <summary>
        /// Horas con dos decimales y redondeo «hacia arriba en el medio» (no el bancario de
        /// <c>Math.Round</c>, que convertía 11,25 h en 11,2 h). Se calcula sobre minutos
        /// redondeados para que la cifra coincida al minuto con el formato HH:mm.
        /// </summary>
        public static double ToHours(double seconds)
            => Math.Round(ToMinutes(seconds) / 60.0, 2, MidpointRounding.AwayFromZero);
    }
}

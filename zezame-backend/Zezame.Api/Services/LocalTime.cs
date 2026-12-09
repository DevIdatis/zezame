using Zezame.Api.Exceptions;
using Zezame.Domain.Entities;
using Zezame.Domain.Interfaces;

namespace Zezame.Api.Services {
    public static class TimeZones {
        /// <summary>Cabecera con la zona IANA del navegador (la añade el frontend a cada petición).</summary>
        public const string Header = "X-Time-Zone";

        /// <summary>Zona IANA (p. ej. «Europe/Madrid»); UTC si no se indica.</summary>
        public static TimeZoneInfo Resolve(string? id) {
            if (string.IsNullOrWhiteSpace(id)) return TimeZoneInfo.Utc;
            return TryResolve(id) ?? throw new InvalidOperationException("Zona horaria no válida.");
        }

        public static TimeZoneInfo? TryResolve(string? id) {
            if (string.IsNullOrWhiteSpace(id) || id.Length > 64) return null;
            try {
                return TimeZoneInfo.FindSystemTimeZoneById(id.Trim());
            } catch (Exception ex) when (ex is TimeZoneNotFoundException or InvalidTimeZoneException) {
                return null;
            }
        }

        /// <summary>Instante UTC en que empieza el día local indicado.</summary>
        public static DateTime LocalMidnightToUtc(DateOnly day, TimeZoneInfo tz) {
            var local = DateTime.SpecifyKind(day.ToDateTime(TimeOnly.MinValue), DateTimeKind.Unspecified);
            // Si la medianoche no existe (cambio de hora), se avanza una hora.
            if (tz.IsInvalidTime(local)) local = local.AddHours(1);
            return TimeZoneInfo.ConvertTimeToUtc(local, tz);
        }

        public static DateOnly LocalDay(DateTime utc, TimeZoneInfo tz)
            => DateOnly.FromDateTime(TimeZoneInfo.ConvertTimeFromUtc(DateTime.SpecifyKind(utc, DateTimeKind.Utc), tz));
    }

    /// <summary>
    /// Reparto de una entrada cerrada entre días locales: una entrada de 22:00 a 02:00 aporta
    /// 2 h a cada día. Opcionalmente se recorta a un intervalo [fromUtc, toUtc).
    /// </summary>
    public static class LocalSlices {
        public static IEnumerable<(DateOnly Day, double Seconds)> Of(
            TimeEntry e, TimeZoneInfo tz, DateTime? fromUtc = null, DateTime? toUtc = null)
            => Segments(e, tz, fromUtc, toUtc).Select(x => (x.Day, (x.EndUtc - x.StartUtc).TotalSeconds));

        /// <summary>Tramos de la entrada por día local, con su inicio y fin en UTC.</summary>
        public static IEnumerable<(DateOnly Day, DateTime StartUtc, DateTime EndUtc)> Segments(
            TimeEntry e, TimeZoneInfo tz, DateTime? fromUtc = null, DateTime? toUtc = null) {
            if (e.EndTime is not { } end) yield break;
            var start = e.StartTime;
            if (fromUtc is { } f && start < f) start = f;
            if (toUtc is { } t && end > t) end = t;
            while (start < end) {
                var day = TimeZones.LocalDay(start, tz);
                var nextMidnight = TimeZones.LocalMidnightToUtc(day.AddDays(1), tz);
                var sliceEnd = nextMidnight < end ? nextMidnight : end;
                yield return (day, start, sliceEnd);
                start = sliceEnd;
            }
        }

        /// <summary>Segundos de la entrada dentro de [fromUtc, toUtc).</summary>
        public static double SecondsWithin(TimeEntry e, DateTime fromUtc, DateTime toUtc) {
            if (e.EndTime is not { } end) return 0;
            var s = e.StartTime > fromUtc ? e.StartTime : fromUtc;
            var x = end < toUtc ? end : toUtc;
            return x > s ? (x - s).TotalSeconds : 0;
        }
    }

    /// <summary>
    /// Zona horaria con la que se agrupan los informes de la petición actual:
    /// parámetro explícito → la del perfil del usuario → la del navegador (cabecera) → UTC.
    /// </summary>
    public class RequestTimeZone(IHttpContextAccessor http, IUserRepository users) {
        public async Task<TimeZoneInfo> ResolveAsync(Guid userId, string? explicitTz = null) {
            if (!string.IsNullOrWhiteSpace(explicitTz)) return TimeZones.Resolve(explicitTz);
            var user = await users.GetByIdAsync(userId) ?? throw new UnauthorizedException();
            return TimeZones.TryResolve(user.Timezone)
                ?? TimeZones.TryResolve(http.HttpContext?.Request.Headers[TimeZones.Header].ToString())
                ?? TimeZoneInfo.Utc;
        }
    }
}

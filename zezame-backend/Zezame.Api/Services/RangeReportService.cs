using Zezame.Api.Models.DTOs;
using Zezame.Domain.Entities;
using Zezame.Domain.Interfaces;

namespace Zezame.Api.Services {
    /// <summary>
    /// Informe de una persona entre dos fechas (incluidas), calculado en la zona horaria
    /// indicada: así una entrada de las 00:30 en Madrid cuenta en su día y no en el anterior.
    /// Cada entrada se asigna al día local de su inicio.
    /// </summary>
    public class RangeReportService(ITimeEntryRepository entries, TimeAccessService access) {
        public const int MaxDays = 366;

        public async Task<IReadOnlyList<ReportPersonDto>> PeopleAsync(Guid viewerId)
            => (await access.VisiblePeopleAsync(viewerId))
                .Select(u => new ReportPersonDto(u.Id, u.FullName, u.Email, u.Role.ToString(), u.IsActive))
                .ToList();

        public async Task<RangeReportDto> GetAsync(Guid viewerId, Guid? userId, DateOnly from, DateOnly to, string? timeZone) {
            if (to < from) throw new InvalidOperationException("La fecha final debe ser igual o posterior a la inicial.");
            if (to.DayNumber - from.DayNumber + 1 > MaxDays)
                throw new InvalidOperationException($"El rango no puede superar {MaxDays} días.");

            var (_, target) = await access.EnsureCanViewAsync(viewerId, userId ?? viewerId);
            var tz = TimeZones.Resolve(timeZone);

            var startUtc = TimeZones.LocalMidnightToUtc(from, tz);
            var endUtc = TimeZones.LocalMidnightToUtc(to.AddDays(1), tz);
            var list = (await entries.GetByUserAsync(target.Id, startUtc, endUtc.AddTicks(-1)))
                .OrderBy(e => e.StartTime)
                .ToList();

            DateOnly LocalDay(DateTime utc) => DateOnly.FromDateTime(TimeZoneInfo.ConvertTimeFromUtc(utc, tz));
            int Minutes(IEnumerable<TimeEntry> es) => Durations.ToMinutes(es.Sum(Durations.Seconds));

            var work = list.Where(e => e.Type == EntryType.Work && e.EndTime.HasValue).ToList();
            var breaks = list.Where(e => e.Type == EntryType.Break && e.EndTime.HasValue).ToList();

            var days = list.Where(e => e.EndTime.HasValue)
                .GroupBy(e => LocalDay(e.StartTime))
                .OrderBy(g => g.Key)
                .Select(g => {
                    var w = g.Where(e => e.Type == EntryType.Work).ToList();
                    return new RangeDayDto(
                        g.Key,
                        Minutes(w),
                        Minutes(g.Where(e => e.Type == EntryType.Break)),
                        w.Count > 0 ? w.Min(e => e.StartTime) : null,
                        w.Count > 0 ? w.Max(e => e.EndTime) : null);
                })
                .ToList();

            var workMinutes = Minutes(work);
            var daysWorked = days.Count(d => d.WorkMinutes > 0);
            var totalSeconds = work.Sum(Durations.Seconds);

            var projects = work
                .GroupBy(e => e.Project?.Name ?? "Sin proyecto")
                .Select(g => {
                    var sec = g.Sum(Durations.Seconds);
                    return new RangeProjectDto(g.Key, Durations.ToMinutes(sec),
                        totalSeconds > 0 ? (int)Math.Round(sec / totalSeconds * 100, MidpointRounding.AwayFromZero) : 0);
                })
                .OrderByDescending(p => p.Minutes)
                .ToList();

            var entryDtos = list.Select(e => new RangeEntryDto(
                e.Id, LocalDay(e.StartTime), e.StartTime, e.EndTime,
                Durations.ToMinutes(Durations.Seconds(e)), e.Type.ToString(),
                e.ProjectId, e.Project?.Name, e.ActivityId, e.Activity?.Name, e.Description)).ToList();

            return new RangeReportDto(
                target.Id, target.FullName, from, to, tz.Id,
                workMinutes, Minutes(breaks), daysWorked,
                daysWorked > 0 ? (int)Math.Round((double)workMinutes / daysWorked, MidpointRounding.AwayFromZero) : 0,
                days, projects, entryDtos);
        }
    }

    public static class TimeZones {
        /// <summary>Zona IANA (p. ej. «Europe/Madrid»); UTC si no se indica.</summary>
        public static TimeZoneInfo Resolve(string? id) {
            if (string.IsNullOrWhiteSpace(id)) return TimeZoneInfo.Utc;
            try {
                return TimeZoneInfo.FindSystemTimeZoneById(id);
            } catch (Exception ex) when (ex is TimeZoneNotFoundException or InvalidTimeZoneException) {
                throw new InvalidOperationException("Zona horaria no válida.");
            }
        }

        public static DateTime LocalMidnightToUtc(DateOnly day, TimeZoneInfo tz) {
            var local = DateTime.SpecifyKind(day.ToDateTime(TimeOnly.MinValue), DateTimeKind.Unspecified);
            // Si la medianoche no existe (cambio de hora), se avanza una hora.
            if (tz.IsInvalidTime(local)) local = local.AddHours(1);
            return TimeZoneInfo.ConvertTimeToUtc(local, tz);
        }
    }
}

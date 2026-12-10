using Zezame.Api.Models.DTOs;
using Zezame.Domain;
using Zezame.Domain.Entities;
using Zezame.Domain.Interfaces;

namespace Zezame.Api.Services {
    /// <summary>
    /// Informe de una persona entre dos fechas (incluidas), calculado en la zona horaria
    /// indicada: así una entrada de las 00:30 en Madrid cuenta en su día y no en el anterior.
    /// Cada entrada se asigna al día local de su inicio.
    /// </summary>
    public class RangeReportService(ITimeEntryRepository entries, TimeAccessService access, RequestTimeZone zone, WorkWeekService workWeek) {
        public const int MaxDays = 366;

        public async Task<IReadOnlyList<ReportPersonDto>> PeopleAsync(Guid viewerId)
            => (await access.VisiblePeopleAsync(viewerId))
                // Las bajas siguen visibles para consultar y exportar su registro de jornada
                // (se conserva 4 años), marcadas y sin el email de sustitución.
                .Select(u => u.RemovedAt is null
                    ? new ReportPersonDto(u.Id, u.FullName, u.Email, u.Role.ToString(), u.IsActive)
                    : new ReportPersonDto(u.Id, u.AnonymizedAt is null ? $"{u.FullName} (baja)" : u.FullName, "", u.Role.ToString(), false, true))
                .ToList();

        public async Task<RangeReportDto> GetAsync(Guid viewerId, Guid? userId, DateOnly from, DateOnly to, string? timeZone) {
            if (to < from) throw new InvalidOperationException("La fecha final debe ser igual o posterior a la inicial.");
            if (to.DayNumber - from.DayNumber + 1 > MaxDays)
                throw new InvalidOperationException($"El rango no puede superar {MaxDays} días.");

            var (_, target) = await access.EnsureCanViewAsync(viewerId, userId ?? viewerId);
            var tz = await zone.ResolveAsync(viewerId, timeZone);
            var week = await workWeek.EffectiveAsync(target);

            var startUtc = TimeZones.LocalMidnightToUtc(from, tz);
            var endUtc = TimeZones.LocalMidnightToUtc(to.AddDays(1), tz);
            // Entradas que tocan el rango (también las que empiezan el día anterior y lo cruzan).
            var list = await entries.GetOverlappingAsync(target.Id, startUtc, endUtc);

            // Cada entrada se reparte entre los días locales que toca, recortada al rango.
            var segments = list.SelectMany(e => LocalSlices.Segments(e, tz, startUtc, endUtc)
                    .Select(s => (Entry: e, s.Day, s.StartUtc, s.EndUtc, Seconds: (s.EndUtc - s.StartUtc).TotalSeconds)))
                .ToList();
            int Minutes(IEnumerable<double> seconds) => Durations.ToMinutes(seconds.Sum());

            var days = segments
                .GroupBy(s => s.Day)
                .OrderBy(g => g.Key)
                .Select(g => {
                    var w = g.Where(s => s.Entry.Type == EntryType.Work).ToList();
                    return new RangeDayDto(
                        g.Key,
                        Minutes(w.Select(s => s.Seconds)),
                        Minutes(g.Where(s => s.Entry.Type == EntryType.Break).Select(s => s.Seconds)),
                        w.Count > 0 ? w.Min(s => s.StartUtc) : null,
                        w.Count > 0 ? w.Max(s => s.EndUtc) : null,
                        WorkWeek.MinutesOn(week, g.Key));
                })
                .ToList();

            var work = segments.Where(s => s.Entry.Type == EntryType.Work).ToList();
            var workMinutes = Minutes(work.Select(s => s.Seconds));
            var daysWorked = days.Count(d => d.WorkMinutes > 0);
            var totalSeconds = work.Sum(s => s.Seconds);

            var projects = work
                .GroupBy(s => s.Entry.Project?.Name ?? "Sin proyecto")
                .Select(g => {
                    var sec = g.Sum(s => s.Seconds);
                    return new RangeProjectDto(g.Key, Durations.ToMinutes(sec),
                        totalSeconds > 0 ? (int)Math.Round(sec / totalSeconds * 100, MidpointRounding.AwayFromZero) : 0);
                })
                .OrderByDescending(p => p.Minutes)
                .ToList();
            var breakMinutes = Minutes(segments.Where(s => s.Entry.Type == EntryType.Break).Select(s => s.Seconds));

            var entryDtos = list.Select(e => new RangeEntryDto(
                e.Id, TimeZones.LocalDay(e.StartTime, tz), e.StartTime, e.EndTime,
                Durations.ToMinutes(Durations.Seconds(e)), e.Type.ToString(),
                e.ProjectId, e.Project?.Name, e.ActivityId, e.Activity?.Name, e.Description)).ToList();

            // Objetivo hasta hoy (o hasta el final del rango si ya pasó): no se cuenta como
            // déficit lo que todavía no ha llegado.
            var today = TimeZones.LocalDay(DateTime.UtcNow, tz);
            DateOnly? targetUntil = to <= today ? to : today >= from ? today : null;
            var targetMinutes = targetUntil is { } until ? WorkWeek.MinutesBetween(week, from, until) : 0;

            return new RangeReportDto(
                target.Id, target.FullName, from, to, tz.Id,
                workMinutes, breakMinutes, daysWorked,
                daysWorked > 0 ? (int)Math.Round((double)workMinutes / daysWorked, MidpointRounding.AwayFromZero) : 0,
                days, projects, entryDtos,
                targetMinutes, workMinutes - targetMinutes, targetUntil, week.Sum());
        }
    }
}

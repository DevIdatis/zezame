using Zezame.Api.Models.DTOs;
using Zezame.Domain.Entities;
using Zezame.Domain.Interfaces;
using static Zezame.Domain.Entities.User;

namespace Zezame.Api.Services {
    /// <summary>
    /// Informes mensuales y diarios del usuario. Todo se agrupa en la zona horaria local
    /// (<see cref="RequestTimeZone"/>): el mes y el día son los del usuario, no los de UTC, y
    /// una entrada que cruza la medianoche reparte sus horas entre los dos días.
    /// Las pausas se informan aparte y NO cuentan como tiempo trabajado.
    /// </summary>
    public class ReportService {
        private readonly ITimeEntryRepository _entries;
        private readonly IUserRepository _users;
        private readonly IProjectRepository _projects;
        private readonly RequestTimeZone _zone;
        private readonly WorkWeekService _workWeek;

        public ReportService(ITimeEntryRepository entries, IUserRepository users, IProjectRepository projects, RequestTimeZone zone, WorkWeekService workWeek)
            => (_entries, _users, _projects, _zone, _workWeek) = (entries, users, projects, zone, workWeek);

        private record Month(DateOnly First, DateOnly NextFirst, DateTime FromUtc, DateTime ToUtc);

        private static Month MonthOf(int year, int month, TimeZoneInfo tz) {
            var first = new DateOnly(year, month, 1);
            var next = first.AddMonths(1);
            return new Month(first, next, TimeZones.LocalMidnightToUtc(first, tz), TimeZones.LocalMidnightToUtc(next, tz));
        }

        /// <summary>Segundos de trabajo y pausa por día local dentro del intervalo.</summary>
        private static Dictionary<DateOnly, (double Work, double Break)> ByDay(
            IEnumerable<TimeEntry> entries, TimeZoneInfo tz, DateTime fromUtc, DateTime toUtc) {
            var result = new Dictionary<DateOnly, (double Work, double Break)>();
            foreach (var e in entries) {
                foreach (var (day, sec) in LocalSlices.Of(e, tz, fromUtc, toUtc)) {
                    var cur = result.GetValueOrDefault(day);
                    result[day] = e.Type == EntryType.Work ? (cur.Work + sec, cur.Break) : (cur.Work, cur.Break + sec);
                }
            }
            return result;
        }

        // ===== Mapa de calor del calendario =====
        public async Task<IEnumerable<CalendarDayDto>> GetCalendarAsync(Guid userId, int year, int month) {
            var tz = await _zone.ResolveAsync(userId);
            var m = MonthOf(year, month, tz);
            var entries = await _entries.GetOverlappingAsync(userId, m.FromUtc, m.ToUtc);
            var days = ByDay(entries, tz, m.FromUtc, m.ToUtc);

            // Tareas del día: entradas de trabajo que tienen tiempo ese día.
            var counts = entries.Where(e => e.Type == EntryType.Work)
                .SelectMany(e => LocalSlices.Of(e, tz, m.FromUtc, m.ToUtc).Select(s => s.Day).Distinct())
                .GroupBy(d => d).ToDictionary(g => g.Key, g => g.Count());

            var result = new List<CalendarDayDto>();
            for (var d = m.First; d < m.NextFirst; d = d.AddDays(1)) {
                var work = days.GetValueOrDefault(d).Work;
                result.Add(new CalendarDayDto(d.Day, Durations.ToHours(work), counts.GetValueOrDefault(d)));
            }
            return result;
        }

        // ===== Resumen del mes (4 indicadores con variación respecto al mes anterior) =====
        public async Task<SummaryDto> GetSummaryAsync(Guid userId, int year, int month) {
            var tz = await _zone.ResolveAsync(userId);
            var cur = await AggregateAsync(userId, MonthOf(year, month, tz), tz);
            var prevFirst = new DateOnly(year, month, 1).AddMonths(-1);
            var prev = await AggregateAsync(userId, MonthOf(prevFirst.Year, prevFirst.Month, tz), tz);

            return new SummaryDto(
                cur.WorkHours, Change(cur.WorkHours, prev.WorkHours),
                cur.AvgDaily, Change(cur.AvgDaily, prev.AvgDaily),
                cur.BreakHours, Change(cur.BreakHours, prev.BreakHours),
                cur.DaysWorked, Change(cur.DaysWorked, prev.DaysWorked)
            );
        }

        private async Task<(double WorkHours, double BreakHours, double AvgDaily, int DaysWorked)>
            AggregateAsync(Guid userId, Month m, TimeZoneInfo tz) {
            var entries = await _entries.GetOverlappingAsync(userId, m.FromUtc, m.ToUtc);
            var days = ByDay(entries, tz, m.FromUtc, m.ToUtc);
            var workSec = days.Values.Sum(v => v.Work);
            var breakSec = days.Values.Sum(v => v.Break);
            var daysWorked = days.Values.Count(v => v.Work > 0);

            var avgDaily = daysWorked > 0 ? Durations.ToHours(workSec / daysWorked) : 0;
            return (Durations.ToHours(workSec), Durations.ToHours(breakSec), avgDaily, daysWorked);
        }

        private static double Change(double cur, double prev) {
            if (prev <= 0) return cur > 0 ? 100 : 0;
            return Math.Round((cur - prev) / prev * 100, 1);
        }

        // ===== Horas por proyecto (tarta) =====
        public async Task<IEnumerable<ProjectBreakdownDto>> GetByProjectAsync(Guid userId, int year, int month) {
            var tz = await _zone.ResolveAsync(userId);
            var m = MonthOf(year, month, tz);
            var work = (await _entries.GetOverlappingAsync(userId, m.FromUtc, m.ToUtc))
                .Where(e => e.Type == EntryType.Work).ToList();
            double Sec(TimeEntry e) => LocalSlices.SecondsWithin(e, m.FromUtc, m.ToUtc);
            var totalSec = work.Sum(Sec);

            return work
                .GroupBy(e => e.Project?.Name ?? "Sin proyecto")
                .Select(g => {
                    var sec = g.Sum(Sec);
                    return new ProjectBreakdownDto(
                        g.Key,
                        Durations.ToHours(sec),
                        totalSec > 0 ? (int)Math.Round(sec / totalSec * 100, MidpointRounding.AwayFromZero) : 0);
                })
                .Where(p => p.Hours > 0)
                .OrderByDescending(x => x.Hours)
                .ToList();
        }

        // ===== Horas por semana del mes (barras) =====
        // Semanas de calendario (lunes a domingo) recortadas al mes: «1–7 dic», «8–14 dic»...
        // El objetivo de cada barra es la jornada de la persona en los días de esa semana dentro del mes.
        public async Task<IEnumerable<WeeklyPointDto>> GetWeeklyAsync(Guid userId, int year, int month) {
            var tz = await _zone.ResolveAsync(userId);
            var m = MonthOf(year, month, tz);
            var entries = await _entries.GetOverlappingAsync(userId, m.FromUtc, m.ToUtc);
            var days = ByDay(entries.Where(e => e.Type == EntryType.Work), tz, m.FromUtc, m.ToUtc);
            var monthName = Spanish.MonthShort(month);
            var week = await _workWeek.EffectiveAsync(userId);

            var result = new List<WeeklyPointDto>();
            var weekStart = m.First;
            while (weekStart < m.NextFirst) {
                // Fin de semana: el domingo siguiente o el último día del mes.
                var daysToSunday = (7 - (int)weekStart.DayOfWeek) % 7;
                var weekEnd = weekStart.AddDays(daysToSunday);
                if (weekEnd >= m.NextFirst) weekEnd = m.NextFirst.AddDays(-1);

                var sec = 0.0;
                for (var d = weekStart; d <= weekEnd; d = d.AddDays(1)) sec += days.GetValueOrDefault(d).Work;
                var label = weekStart == weekEnd ? $"{weekStart.Day} {monthName}" : $"{weekStart.Day}–{weekEnd.Day} {monthName}";
                var target = Zezame.Domain.WorkWeek.MinutesBetween(week, weekStart, weekEnd);
                result.Add(new WeeklyPointDto(label, Durations.ToHours(sec), Math.Round(target / 60.0, 2)));
                weekStart = weekEnd.AddDays(1);
            }
            return result;
        }

        // ===== Horas del equipo en el mes =====
        // Owner/Admin: toda la organización; Manager: las personas con las que comparte proyecto.
        public async Task<IEnumerable<TeamMemberDto>> GetTeamAsync(Guid userId, int year, int month) {
            var tz = await _zone.ResolveAsync(userId);
            var m = MonthOf(year, month, tz);
            IEnumerable<TimeEntry> entries = await _entries.GetOverlappingAsync(null, m.FromUtc, m.ToUtc);

            var user = await _users.GetByIdAsync(userId);
            if (user?.Role is not (OrganizationRole.Admin or OrganizationRole.Owner)) {
                var team = (await _projects.GetTeammateUserIdsAsync(userId)).ToHashSet();
                entries = entries.Where(e => team.Contains(e.UserId));
            }
            double Sec(TimeEntry e) => LocalSlices.SecondsWithin(e, m.FromUtc, m.ToUtc);

            return entries
                .Where(e => e.User != null)
                .GroupBy(e => new { e.UserId, e.User.FullName, e.User.AvatarKey })
                .Select(g => {
                    var workSec = g.Where(e => e.Type == EntryType.Work).Sum(Sec);
                    var breakSec = g.Where(e => e.Type == EntryType.Break).Sum(Sec);
                    var firstName = g.Key.FullName.Split(' ')[0];
                    return new TeamMemberDto(g.Key.FullName, firstName, Durations.ToHours(workSec), Durations.ToHours(breakSec), g.Key.AvatarKey);
                })
                .OrderByDescending(m => m.Hours)
                .ToList();
        }

        // ===== Detalle de un día local =====
        // Lista las entradas que tocan el día (también la que está en curso); el total solo
        // cuenta la parte de cada entrada que cae dentro del día.
        public async Task<DaySummaryDto> GetDayAsync(Guid userId, DateTime date) {
            var tz = await _zone.ResolveAsync(userId);
            var day = DateOnly.FromDateTime(date);
            var fromUtc = TimeZones.LocalMidnightToUtc(day, tz);
            var toUtc = TimeZones.LocalMidnightToUtc(day.AddDays(1), tz);

            var entries = (await _entries.GetOverlappingAsync(userId, fromUtc, toUtc)).ToList();
            var running = await _entries.GetActiveByUserAsync(userId);
            if (running != null && running.StartTime < toUtc) entries.Add(running);
            entries = entries.OrderBy(e => e.StartTime).ToList();

            var work = entries.Where(e => e.Type == EntryType.Work).ToList();
            var totalMinutes = Durations.ToMinutes(work.Sum(e => LocalSlices.SecondsWithin(e, fromUtc, toUtc)));

            var dtos = entries
                .Select(e => new DayEntryDto(
                    e.Id,
                    e.Description,
                    e.Project?.Name,
                    e.Activity?.Name,
                    e.StartTime,
                    e.EndTime,
                    e.EndTime.HasValue ? Durations.ToMinutes(Durations.Seconds(e)) : null,
                    e.Type.ToString(),
                    e.ProjectId,
                    e.ActivityId))
                .ToList();

            return new DaySummaryDto(day.ToDateTime(TimeOnly.MinValue), totalMinutes, work.Count, dtos);
        }
    }

    internal static class Spanish {
        private static readonly string[] Months = ["ene", "feb", "mar", "abr", "may", "jun", "jul", "ago", "sep", "oct", "nov", "dic"];
        public static string MonthShort(int month) => Months[month - 1];
    }
}

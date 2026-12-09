using Zezame.Api.Models.DTOs;
using Zezame.Domain.Entities;
using Zezame.Domain.Interfaces;
using static Zezame.Domain.Entities.User;

namespace Zezame.Api.Services {
    public class ReportService {
        private readonly ITimeEntryRepository _entries;
        private readonly IUserRepository _users;
        private readonly IProjectRepository _projects;

        public ReportService(ITimeEntryRepository entries, IUserRepository users, IProjectRepository projects)
            => (_entries, _users, _projects) = (entries, users, projects);

        // Agregación por día de un mes (para el heatmap del calendario)
        public async Task<IEnumerable<CalendarDayDto>> GetCalendarAsync(Guid userId, int year, int month) {
            var start = new DateTime(year, month, 1, 0, 0, 0, DateTimeKind.Utc);
            var end = start.AddMonths(1).AddSeconds(-1);

            var entries = await _entries.GetByUserAsync(userId, start, end);
            var work = entries.Where(e => e.Type == EntryType.Work);

            var byDay = work
                .GroupBy(e => e.StartTime.Day)
                .ToDictionary(
                    g => g.Key,
                    g => (Seconds: g.Sum(Durations.Seconds), Count: g.Count())
                );

            var daysInMonth = DateTime.DaysInMonth(year, month);
            var result = new List<CalendarDayDto>(daysInMonth);
            for (var d = 1; d <= daysInMonth; d++) {
                if (byDay.TryGetValue(d, out var v))
                    result.Add(new CalendarDayDto(d, Durations.ToHours(v.Seconds), v.Count));
                else
                    result.Add(new CalendarDayDto(d, 0, 0));
            }

            return result;
        }

        // ===== Resumen del mes (4 stats con variación vs mes anterior) =====
        public async Task<SummaryDto> GetSummaryAsync(Guid userId, int year, int month) {
            var start = new DateTime(year, month, 1, 0, 0, 0, DateTimeKind.Utc);
            var cur = await AggregateAsync(userId, start, start.AddMonths(1));
            var prev = await AggregateAsync(userId, start.AddMonths(-1), start);

            return new SummaryDto(
                cur.WorkHours, Change(cur.WorkHours, prev.WorkHours),
                cur.AvgDaily, Change(cur.AvgDaily, prev.AvgDaily),
                cur.BreakHours, Change(cur.BreakHours, prev.BreakHours),
                cur.DaysWorked, Change(cur.DaysWorked, prev.DaysWorked)
            );
        }

        // Las pausas se informan aparte y NO cuentan como tiempo trabajado.
        private async Task<(double WorkHours, double BreakHours, double AvgDaily, int DaysWorked)>
            AggregateAsync(Guid userId, DateTime start, DateTime endExclusive) {
            var entries = await _entries.GetByUserAsync(userId, start, endExclusive.AddSeconds(-1));
            var workSec = entries.Where(e => e.Type == EntryType.Work).Sum(Durations.Seconds);
            var breakSec = entries.Where(e => e.Type == EntryType.Break).Sum(Durations.Seconds);
            var daysWorked = entries.Where(e => e.Type == EntryType.Work && e.EndTime.HasValue)
                .Select(e => e.StartTime.Date).Distinct().Count();

            var avgDaily = daysWorked > 0 ? Durations.ToHours(workSec / daysWorked) : 0;
            return (Durations.ToHours(workSec), Durations.ToHours(breakSec), avgDaily, daysWorked);
        }

        private static double Change(double cur, double prev) {
            if (prev <= 0) return cur > 0 ? 100 : 0;
            return Math.Round((cur - prev) / prev * 100, 1);
        }

        // ===== Horas por proyecto (tarta) =====
        public async Task<IEnumerable<ProjectBreakdownDto>> GetByProjectAsync(Guid userId, int year, int month) {
            var start = new DateTime(year, month, 1, 0, 0, 0, DateTimeKind.Utc);
            var entries = await _entries.GetByUserAsync(userId, start, start.AddMonths(1).AddSeconds(-1));
            var work = entries.Where(e => e.Type == EntryType.Work).ToList();
            var totalSec = work.Sum(Durations.Seconds);

            var groups = work
                .GroupBy(e => e.Project?.Name ?? "Sin proyecto")
                .Select(g => {
                    var sec = g.Sum(Durations.Seconds);
                    return new ProjectBreakdownDto(
                        g.Key,
                        Durations.ToHours(sec),
                        totalSec > 0 ? (int)Math.Round(sec / totalSec * 100, MidpointRounding.AwayFromZero) : 0);
                })
                .OrderByDescending(x => x.Hours)
                .ToList();

            return groups;
        }

        // ===== Horas por semana del mes (barras) =====
        public async Task<IEnumerable<WeeklyPointDto>> GetWeeklyAsync(Guid userId, int year, int month) {
            var start = new DateTime(year, month, 1, 0, 0, 0, DateTimeKind.Utc);
            var entries = await _entries.GetByUserAsync(userId, start, start.AddMonths(1).AddSeconds(-1));
            var work = entries.Where(e => e.Type == EntryType.Work);

            var buckets = new Dictionary<int, double>();
            foreach (var e in work) {
                var week = (e.StartTime.Day - 1) / 7 + 1; // 1..5
                buckets[week] = buckets.GetValueOrDefault(week) + Durations.Seconds(e);
            }

            var daysInMonth = DateTime.DaysInMonth(year, month);
            var weekCount = (daysInMonth - 1) / 7 + 1;
            var result = new List<WeeklyPointDto>();
            for (var w = 1; w <= weekCount; w++) {
                var sec = buckets.GetValueOrDefault(w);
                result.Add(new WeeklyPointDto($"Sem {w}", Durations.ToHours(sec), 40));
            }
            return result;
        }

        // ===== Ranking del equipo (todos los usuarios) =====
        // Acotado a los usuarios con los que el solicitante comparte proyecto
        public async Task<IEnumerable<TeamMemberDto>> GetTeamAsync(Guid userId, int year, int month) {
            var start = new DateTime(year, month, 1, 0, 0, 0, DateTimeKind.Utc);
            var entries = await _entries.GetAllInRangeAsync(start, start.AddMonths(1).AddSeconds(-1));

            var user = await _users.GetByIdAsync(userId);
            if (user?.Role is not (OrganizationRole.Admin or OrganizationRole.Owner)) {
                var team = (await _projects.GetTeammateUserIdsAsync(userId)).ToHashSet();
                entries = entries.Where(e => team.Contains(e.UserId)).ToList();
            }

            return entries
                .Where(e => e.User != null)
                .GroupBy(e => new { e.UserId, e.User.FullName })
                .Select(g => {
                    var workSec = g.Where(e => e.Type == EntryType.Work).Sum(Durations.Seconds);
                    var breakSec = g.Where(e => e.Type == EntryType.Break).Sum(Durations.Seconds);
                    var firstName = g.Key.FullName.Split(' ')[0];
                    return new TeamMemberDto(g.Key.FullName, firstName, Durations.ToHours(workSec), Durations.ToHours(breakSec));
                })
                .OrderByDescending(m => m.Hours)
                .ToList();
        }

        // Detalle de un día concreto
        public async Task<DaySummaryDto> GetDayAsync(Guid userId, DateTime date) {
            var start = DateTime.SpecifyKind(date.Date, DateTimeKind.Utc);
            var end = start.AddDays(1).AddSeconds(-1);

            var entries = (await _entries.GetByUserAsync(userId, start, end))
                .OrderBy(e => e.StartTime)
                .ToList();

            var work = entries.Where(e => e.Type == EntryType.Work).ToList();
            var totalMinutes = Durations.ToMinutes(work.Sum(Durations.Seconds));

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

            return new DaySummaryDto(start, totalMinutes, work.Count, dtos);
        }
    }
}

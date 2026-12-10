using System.Net.Http.Json;
using System.Text.Json;
using Zezame.Domain.Entities;
using Zezame.Tests.Infrastructure;
using static Zezame.Tests.Infrastructure.TestApi;

namespace Zezame.Tests {
    /// <summary>
    /// Cálculos de tiempo e informes (auditoría de diciembre de 2026, P0):
    /// las pausas no cuentan como trabajo, no se pierden segundos, reanudar conserva
    /// proyecto y tarea, y Owner/Admin ven todos los proyectos de su organización.
    /// </summary>
    [Collection(ApiCollection.Name)]
    public class TimeAndReportTests(ZezameApiFactory factory) {
        private readonly TestApi _api = new(factory);

        private Task InsertAsync(Session who, params (string Start, string End, EntryType Type)[] entries)
            => factory.WithDbAsync(async db => {
                foreach (var (start, end, type) in entries) {
                    var s = DateTime.SpecifyKind(DateTime.Parse(start), DateTimeKind.Utc);
                    var e = DateTime.SpecifyKind(DateTime.Parse(end), DateTimeKind.Utc);
                    db.TimeEntries.Add(new TimeEntry {
                        UserId = who.UserId, OrganizationId = who.OrganizationId,
                        StartTime = s, EndTime = e, DurationMin = (int)(e - s).TotalMinutes,
                        Type = type, Description = "QA", CreatedAt = DateTime.UtcNow, UpdatedAt = DateTime.UtcNow,
                    });
                }
                await db.SaveChangesAsync();
            });

        [Fact]
        public async Task Monthly_summary_counts_only_work_and_reports_breaks_separately() {
            var owner = await _api.RegisterOwnerAsync();
            // Escenario de la auditoría, en hora de Madrid (la última entrada es del día 11 a las 00:30).
            owner.Client.DefaultRequestHeaders.Add("X-Time-Zone", "Europe/Madrid");
            // 675 min de trabajo y 45 min de pausa en noviembre de 2026.
            await InsertAsync(owner,
                ("2026-11-02T08:00:00", "2026-11-02T12:00:00", EntryType.Work),
                ("2026-11-02T12:00:00", "2026-11-02T12:30:00", EntryType.Break),
                ("2026-11-02T12:30:00", "2026-11-02T14:30:00", EntryType.Work),
                ("2026-11-03T07:00:00", "2026-11-03T10:15:00", EntryType.Work),
                ("2026-11-03T10:15:00", "2026-11-03T10:30:00", EntryType.Break),
                ("2026-11-10T23:30:00", "2026-11-11T01:30:00", EntryType.Work));

            var summary = await Body(await owner.Client.GetAsync("/api/reports/summary?month=2026-11"));
            Assert.Equal(11.25, summary.GetProperty("totalHours").GetDouble());   // antes: 12 (sumaba pausas)
            Assert.Equal(0.75, summary.GetProperty("breakHours").GetDouble());
            Assert.Equal(3, summary.GetProperty("daysWorked").GetInt32());
            Assert.Equal(3.75, summary.GetProperty("avgDailyHours").GetDouble());

            var calendar = await Body(await owner.Client.GetAsync("/api/reports/calendar?month=2026-11"));
            Assert.Equal(3.25, calendar[2].GetProperty("hours").GetDouble());     // antes: 3,2 (redondeo bancario)

            var weekly = await Body(await owner.Client.GetAsync("/api/reports/weekly?month=2026-11"));
            Assert.Equal("2–8 nov", weekly[1].GetProperty("week").GetString()); // el 1 es domingo
            Assert.Equal(9.25, weekly[1].GetProperty("hours").GetDouble());

            var byProject = await Body(await owner.Client.GetAsync("/api/reports/by-project?month=2026-11"));
            Assert.Equal(11.25, byProject[0].GetProperty("hours").GetDouble());
        }

        [Fact]
        public async Task Seconds_are_not_lost_between_segments() {
            var owner = await _api.RegisterOwnerAsync();
            // Dos tramos de 40 s: con truncado eran 0 + 0 min.
            await InsertAsync(owner,
                ("2026-10-05T09:00:00", "2026-10-05T09:00:40", EntryType.Work),
                ("2026-10-05T09:01:00", "2026-10-05T09:01:40", EntryType.Work));

            var day = await Body(await owner.Client.GetAsync("/api/reports/day?date=2026-10-05"));
            Assert.Equal(1, day.GetProperty("totalMinutes").GetInt32()); // 80 s ≈ 1 min
        }

        [Fact]
        public async Task Manual_entry_rounds_duration_instead_of_truncating() {
            var owner = await _api.RegisterOwnerAsync();
            var res = await owner.Client.PostAsJsonAsync("/api/timeEntries/createManual", new {
                startTime = "2026-10-06T09:00:00Z", endTime = "2026-10-06T09:00:50Z", description = "50 s",
            });
            await EnsureOk(res);
            Assert.Equal(1, (await Body(res)).GetProperty("durationMin").GetInt32());
        }

        [Fact]
        public async Task Resuming_after_a_pause_keeps_project_and_task() {
            var owner = await _api.RegisterOwnerAsync();
            var project = await Body(await owner.Client.PostAsJsonAsync("/api/projects", new { name = "Proyecto QA" }));
            var projectId = project.GetProperty("id").GetGuid();

            await EnsureOk(await owner.Client.PostAsJsonAsync("/api/timeEntries/start",
                new { description = "Redactar informe", projectId }));
            await EnsureOk(await owner.Client.PostAsync("/api/timeEntries/pause", null));
            var resumed = await Body(await owner.Client.PostAsync("/api/timeEntries/resume", null));

            Assert.Equal(projectId, resumed.GetProperty("projectId").GetGuid());
            Assert.Equal("Redactar informe", resumed.GetProperty("description").GetString());
        }

        [Fact]
        public async Task Owner_and_admin_see_every_project_of_their_organization() {
            var owner = await _api.RegisterOwnerAsync(seatLimit: 10);
            var admin = await _api.AddMemberAsync(owner, "Admin");
            var manager = await _api.AddMemberAsync(owner, "Manager");
            var employee = await _api.AddMemberAsync(owner, "Employee");
            await EnsureOk(await manager.Client.PostAsJsonAsync("/api/projects", new { name = "Del coordinador" }));

            static async Task<List<string>> Names(Session s) {
                var list = await Body(await s.Client.GetAsync("/api/projects"));
                return list.EnumerateArray().Select(p => p.GetProperty("name").GetString()!).ToList();
            }

            Assert.Contains("Del coordinador", await Names(owner));
            Assert.Contains("Del coordinador", await Names(admin));
            Assert.Contains("Del coordinador", await Names(manager));
            Assert.DoesNotContain("Del coordinador", await Names(employee)); // no es miembro

            // Y nunca los de otra organización.
            var otherOwner = await _api.RegisterOwnerAsync();
            Assert.DoesNotContain("Del coordinador", await Names(otherOwner));
        }
    }
}

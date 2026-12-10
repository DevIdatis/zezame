using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Zezame.Domain;
using Zezame.Domain.Entities;
using Zezame.Tests.Infrastructure;
using static Zezame.Tests.Infrastructure.TestApi;

namespace Zezame.Tests {
    /// <summary>BL-17: jornada (objetivos de horas) por organización y por persona.</summary>
    [Collection(ApiCollection.Name)]
    public class WorkWeekTests(ZezameApiFactory factory) {
        private readonly TestApi _api = new(factory);
        private static readonly int[] HalfTime = [240, 240, 240, 240, 240, 0, 0];

        private static int[] Days(JsonElement body) => body.GetProperty("days").EnumerateArray().Select(d => d.GetInt32()).ToArray();

        private async Task InsertWorkAsync(Session who, string start, string end) {
            var e = new TimeEntry {
                UserId = who.UserId, OrganizationId = who.OrganizationId, Type = EntryType.Work,
                StartTime = DateTime.SpecifyKind(DateTime.Parse(start), DateTimeKind.Utc),
                EndTime = DateTime.SpecifyKind(DateTime.Parse(end), DateTimeKind.Utc),
            };
            e.DurationMin = (int)(e.EndTime!.Value - e.StartTime).TotalMinutes;
            await factory.WithDbAsync(async db => { db.TimeEntries.Add(e); await db.SaveChangesAsync(); });
        }

        [Fact]
        public async Task New_organizations_default_to_40_hours_from_monday_to_friday() {
            var owner = await _api.RegisterOwnerAsync(seatLimit: 10);
            var employee = await _api.AddMemberAsync(owner, "Employee");

            var mine = await Body(await employee.Client.GetAsync("/api/work-week/me"));
            Assert.Equal(WorkWeek.Default, Days(mine));
            Assert.False(mine.GetProperty("custom").GetBoolean());
            Assert.Equal(2400, mine.GetProperty("weeklyMinutes").GetInt32());
            Assert.Equal(WorkWeek.Default, Days(await Body(await employee.Client.GetAsync("/api/work-week/organization"))));
        }

        [Fact]
        public async Task A_half_time_person_sees_20_hours_and_the_report_shows_the_difference() {
            var owner = await _api.RegisterOwnerAsync(seatLimit: 10);
            var employee = await _api.AddMemberAsync(owner, "Employee");
            await EnsureOk(await owner.Client.PutAsJsonAsync($"/api/work-week/users/{employee.UserId}", new { days = HalfTime }));

            var mine = await Body(await employee.Client.GetAsync("/api/work-week/me"));
            Assert.Equal(HalfTime, Days(mine));
            Assert.True(mine.GetProperty("custom").GetBoolean());
            Assert.Equal(1200, mine.GetProperty("weeklyMinutes").GetInt32());

            // Semana del lunes 2 al domingo 8 de noviembre de 2026: objetivo 20 h.
            await InsertWorkAsync(employee, "2026-11-03T08:00:00", "2026-11-03T12:30:00");
            var weekly = await Body(await employee.Client.GetAsync("/api/reports/weekly?month=2026-11"));
            Assert.Equal("2–8 nov", weekly[1].GetProperty("week").GetString());
            Assert.Equal(20, weekly[1].GetProperty("target").GetDouble());
            Assert.Equal(0, weekly[0].GetProperty("target").GetDouble()); // domingo 1: no se trabaja

            var range = await Body(await owner.Client.GetAsync(
                $"/api/reports/range?from=2026-11-02&to=2026-11-08&userId={employee.UserId}&tz=UTC"));
            Assert.Equal(270, range.GetProperty("workMinutes").GetInt32());
            Assert.Equal(1200, range.GetProperty("targetMinutes").GetInt32());
            Assert.Equal(-930, range.GetProperty("balanceMinutes").GetInt32());
            Assert.Equal("2026-11-08", range.GetProperty("targetUntil").GetString());
            Assert.Equal(1200, range.GetProperty("weeklyTargetMinutes").GetInt32());
            Assert.Equal(240, range.GetProperty("days")[0].GetProperty("targetMinutes").GetInt32());

            // Volver a heredar la jornada de la organización.
            var reset = await Body(await owner.Client.PutAsJsonAsync($"/api/work-week/users/{employee.UserId}", new { days = (int[]?)null }));
            Assert.False(reset.GetProperty("custom").GetBoolean());
            Assert.Equal(2400, reset.GetProperty("weeklyMinutes").GetInt32());
        }

        [Fact]
        public async Task Changing_the_organization_schedule_applies_to_people_without_their_own() {
            var owner = await _api.RegisterOwnerAsync(seatLimit: 10);
            var employee = await _api.AddMemberAsync(owner, "Employee");
            var partTime = await _api.AddMemberAsync(owner, "Employee");
            await EnsureOk(await owner.Client.PutAsJsonAsync($"/api/work-week/users/{partTime.UserId}", new { days = HalfTime }));

            int[] summer = [420, 420, 420, 420, 420, 0, 0]; // 7 h × 5 = 35 h
            var org = await Body(await owner.Client.PutAsJsonAsync("/api/work-week/organization", new { days = summer }));
            Assert.Equal(2100, org.GetProperty("weeklyMinutes").GetInt32());

            Assert.Equal(summer, Days(await Body(await employee.Client.GetAsync("/api/work-week/me"))));
            Assert.Equal(HalfTime, Days(await Body(await partTime.Client.GetAsync("/api/work-week/me"))));
            var weekly = await Body(await employee.Client.GetAsync("/api/reports/weekly?month=2026-11"));
            Assert.Equal(35, weekly[1].GetProperty("target").GetDouble());
        }

        [Fact]
        public async Task Only_owner_and_admin_change_schedules_and_values_are_validated() {
            var owner = await _api.RegisterOwnerAsync(seatLimit: 10);
            var admin = await _api.AddMemberAsync(owner, "Admin");
            var manager = await _api.AddMemberAsync(owner, "Manager");
            var employee = await _api.AddMemberAsync(owner, "Employee");
            var body = new { days = HalfTime };

            AssertStatus(HttpStatusCode.Forbidden, await employee.Client.PutAsJsonAsync($"/api/work-week/users/{employee.UserId}", body));
            AssertStatus(HttpStatusCode.Forbidden, await employee.Client.PutAsJsonAsync("/api/work-week/organization", body));
            AssertStatus(HttpStatusCode.Forbidden, await manager.Client.PutAsJsonAsync("/api/work-week/organization", body));
            AssertStatus(HttpStatusCode.Forbidden, await manager.Client.PutAsJsonAsync($"/api/work-week/users/{employee.UserId}", body));
            AssertStatus(HttpStatusCode.OK, await admin.Client.PutAsJsonAsync($"/api/work-week/users/{employee.UserId}", body));

            // Otra persona sin relación no ve la jornada ajena; otra organización, 404.
            var colleague = await _api.AddMemberAsync(owner, "Employee");
            AssertStatus(HttpStatusCode.Forbidden, await colleague.Client.GetAsync($"/api/work-week/users/{employee.UserId}"));
            var stranger = await _api.RegisterOwnerAsync();
            AssertStatus(HttpStatusCode.NotFound, await stranger.Client.GetAsync($"/api/work-week/users/{employee.UserId}"));
            AssertStatus(HttpStatusCode.NotFound, await stranger.Client.PutAsJsonAsync($"/api/work-week/users/{employee.UserId}", body));

            AssertStatus(HttpStatusCode.BadRequest, await owner.Client.PutAsJsonAsync("/api/work-week/organization", new { days = new[] { 480, 480 } }));
            AssertStatus(HttpStatusCode.BadRequest, await owner.Client.PutAsJsonAsync("/api/work-week/organization", new { days = new[] { 1500, 0, 0, 0, 0, 0, 0 } }));
            AssertStatus(HttpStatusCode.BadRequest, await owner.Client.PutAsJsonAsync("/api/work-week/organization", new { days = new[] { -60, 0, 0, 0, 0, 0, 0 } }));
            AssertStatus(HttpStatusCode.BadRequest, await owner.Client.PutAsJsonAsync("/api/work-week/organization", new { days = (int[]?)null }));
        }

        [Fact]
        public async Task The_target_only_counts_up_to_today() {
            var owner = await _api.RegisterOwnerAsync(seatLimit: 10);
            var today = DateOnly.FromDateTime(DateTime.UtcNow);

            var future = await Body(await owner.Client.GetAsync(
                $"/api/reports/range?from={today.AddDays(1):yyyy-MM-dd}&to={today.AddDays(30):yyyy-MM-dd}&tz=UTC"));
            Assert.Equal(0, future.GetProperty("targetMinutes").GetInt32());
            Assert.Equal(JsonValueKind.Null, future.GetProperty("targetUntil").ValueKind);

            var from = today.AddDays(-6);
            var current = await Body(await owner.Client.GetAsync(
                $"/api/reports/range?from={from:yyyy-MM-dd}&to={today.AddDays(20):yyyy-MM-dd}&tz=UTC"));
            Assert.Equal(today.ToString("yyyy-MM-dd"), current.GetProperty("targetUntil").GetString());
            Assert.Equal(WorkWeek.MinutesBetween(WorkWeek.Default, from, today), current.GetProperty("targetMinutes").GetInt32());
            Assert.Equal(2400, current.GetProperty("targetMinutes").GetInt32()); // 7 días seguidos = una semana completa
        }

        [Fact]
        public void Week_helpers_count_minutes_by_weekday() {
            Assert.Equal(0, WorkWeek.Index(DayOfWeek.Monday));
            Assert.Equal(6, WorkWeek.Index(DayOfWeek.Sunday));
            // Del lunes 2 al domingo 15 de noviembre de 2026: dos semanas.
            Assert.Equal(4800, WorkWeek.MinutesBetween(WorkWeek.Default, new DateOnly(2026, 11, 2), new DateOnly(2026, 11, 15)));
            Assert.Equal(0, WorkWeek.MinutesBetween(WorkWeek.Default, new DateOnly(2026, 11, 7), new DateOnly(2026, 11, 8)));
            Assert.Null(WorkWeek.Validate(WorkWeek.Default));
            Assert.NotNull(WorkWeek.Validate([480]));
        }
    }
}

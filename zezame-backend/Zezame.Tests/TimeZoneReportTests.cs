using System.Net;
using System.Net.Http.Json;
using Zezame.Domain.Entities;
using Zezame.Tests.Infrastructure;
using static Zezame.Tests.Infrastructure.TestApi;

namespace Zezame.Tests {
    /// <summary>
    /// BL-13: los informes se agrupan en la hora local del usuario (perfil → navegador → UTC)
    /// y las entradas que cruzan la medianoche reparten sus horas entre los dos días.
    /// </summary>
    [Collection(ApiCollection.Name)]
    public class TimeZoneReportTests(ZezameApiFactory factory) {
        private readonly TestApi _api = new(factory);

        private async Task InsertAsync(Session who, string startUtc, string endUtc, EntryType type = EntryType.Work) {
            var e = new TimeEntry {
                UserId = who.UserId, OrganizationId = who.OrganizationId, Type = type, Description = "QA",
                StartTime = DateTime.SpecifyKind(DateTime.Parse(startUtc), DateTimeKind.Utc),
                EndTime = DateTime.SpecifyKind(DateTime.Parse(endUtc), DateTimeKind.Utc),
            };
            e.DurationMin = (int)(e.EndTime!.Value - e.StartTime).TotalMinutes;
            await factory.WithDbAsync(async db => { db.TimeEntries.Add(e); await db.SaveChangesAsync(); });
        }

        private static async Task<double> CalendarHours(Session s, string month, int day, string? browserTz = null) {
            var req = new HttpRequestMessage(HttpMethod.Get, $"/api/reports/calendar?month={month}");
            if (browserTz != null) req.Headers.Add("X-Time-Zone", browserTz);
            var days = await Body(await s.Client.SendAsync(req));
            return days.EnumerateArray().Single(d => d.GetProperty("day").GetInt32() == day).GetProperty("hours").GetDouble();
        }

        [Fact]
        public async Task Days_follow_the_browser_time_zone() {
            var owner = await _api.RegisterOwnerAsync();
            // 23:30–01:30 UTC del 10 = 00:30–02:30 del 11 en Madrid.
            await InsertAsync(owner, "2026-11-10T23:30:00", "2026-11-11T01:30:00");

            Assert.Equal(2, await CalendarHours(owner, "2026-11", 11, "Europe/Madrid"));
            Assert.Equal(0, await CalendarHours(owner, "2026-11", 10, "Europe/Madrid"));

            var req = new HttpRequestMessage(HttpMethod.Get, "/api/reports/day?date=2026-11-11");
            req.Headers.Add("X-Time-Zone", "Europe/Madrid");
            var day = await Body(await owner.Client.SendAsync(req));
            Assert.Equal(120, day.GetProperty("totalMinutes").GetInt32());
        }

        [Fact]
        public async Task An_entry_across_midnight_is_split_between_both_days() {
            var owner = await _api.RegisterOwnerAsync();
            await InsertAsync(owner, "2026-11-05T22:00:00", "2026-11-06T02:00:00"); // sin zona: UTC

            Assert.Equal(2, await CalendarHours(owner, "2026-11", 5));
            Assert.Equal(2, await CalendarHours(owner, "2026-11", 6));

            var summary = await Body(await owner.Client.GetAsync("/api/reports/summary?month=2026-11"));
            Assert.Equal(4, summary.GetProperty("totalHours").GetDouble());
            Assert.Equal(2, summary.GetProperty("daysWorked").GetInt32());

            var day = await Body(await owner.Client.GetAsync("/api/reports/day?date=2026-11-06"));
            Assert.Equal(120, day.GetProperty("totalMinutes").GetInt32());
            Assert.Single(day.GetProperty("entries").EnumerateArray());
        }

        [Fact]
        public async Task Month_boundaries_split_entries_between_months() {
            var owner = await _api.RegisterOwnerAsync();
            await InsertAsync(owner, "2026-10-31T23:00:00", "2026-11-01T01:00:00");

            var oct = await Body(await owner.Client.GetAsync("/api/reports/summary?month=2026-10"));
            var nov = await Body(await owner.Client.GetAsync("/api/reports/summary?month=2026-11"));
            Assert.Equal(1, oct.GetProperty("totalHours").GetDouble());
            Assert.Equal(1, nov.GetProperty("totalHours").GetDouble());
        }

        [Fact]
        public async Task Profile_time_zone_wins_over_the_browser_and_is_validated() {
            var owner = await _api.RegisterOwnerAsync();
            // 03:00 UTC del 10 = 22:00 del 9 en Nueva York.
            await InsertAsync(owner, "2026-11-10T03:00:00", "2026-11-10T04:00:00");

            AssertStatus(HttpStatusCode.BadRequest,
                await owner.Client.PutAsJsonAsync("/api/users/me", new { timezone = "Marte/Olympus" }));
            await EnsureOk(await owner.Client.PutAsJsonAsync("/api/users/me", new { timezone = "America/New_York" }));

            Assert.Equal(1, await CalendarHours(owner, "2026-11", 9, browserTz: "Europe/Madrid"));

            // Vacía = automática: vuelve a mandar el navegador.
            await EnsureOk(await owner.Client.PutAsJsonAsync("/api/users/me", new { timezone = "" }));
            var me = await Body(await owner.Client.GetAsync("/api/users/me"));
            Assert.Equal(System.Text.Json.JsonValueKind.Null, me.GetProperty("timezone").ValueKind);
            Assert.Equal(1, await CalendarHours(owner, "2026-11", 10, browserTz: "Europe/Madrid"));
        }

        [Fact]
        public async Task Weekly_report_uses_calendar_weeks_clipped_to_the_month() {
            var owner = await _api.RegisterOwnerAsync();
            await InsertAsync(owner, "2026-12-07T08:00:00", "2026-12-07T12:00:00"); // lunes 7
            await InsertAsync(owner, "2026-12-06T08:00:00", "2026-12-06T09:00:00"); // domingo 6

            var weeks = (await Body(await owner.Client.GetAsync("/api/reports/weekly?month=2026-12"))).EnumerateArray().ToList();
            // El 1 de diciembre de 2026 es martes.
            Assert.Equal(["1–6 dic", "7–13 dic", "14–20 dic", "21–27 dic", "28–31 dic"],
                weeks.Select(w => w.GetProperty("week").GetString()));
            Assert.Equal(1, weeks[0].GetProperty("hours").GetDouble());
            Assert.Equal(4, weeks[1].GetProperty("hours").GetDouble());
        }
    }
}

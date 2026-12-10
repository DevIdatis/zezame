using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Zezame.Domain.Entities;
using Zezame.Tests.Infrastructure;
using static Zezame.Tests.Infrastructure.TestApi;

namespace Zezame.Tests {
    /// <summary>
    /// BL-25: escenario de cálculo de la auditoría (docs/QA/AUDITORIA_FUNCIONAL_Y_PLAN_DE_PRUEBAS.md §6,
    /// evidencias/calculo-escenario-noviembre-2026.sql) con su resultado conocido, comprobado en
    /// todos los informes a la vez. Si un cambio altera una cifra, este test lo detecta en CI.
    ///
    /// Persona empleada, noviembre de 2026, horas UTC:
    ///   2 nov   08:00–12:00 trabajo 240 · 12:00–12:30 pausa 30 · 12:30–14:30 trabajo 120
    ///   3 nov   07:00–10:15 trabajo 195 · 10:15–10:30 pausa 15
    ///   10→11   23:30–01:30 trabajo 120  (en Madrid, UTC+1: 00:30–02:30 del día 11)
    /// Trabajo = 675 min (11:15) · pausas = 45 min · 3 días con trabajo · media 225 min (3:45).
    /// </summary>
    [Collection(ApiCollection.Name)]
    public class CalculationScenarioTests(ZezameApiFactory factory) {
        private const string Madrid = "Europe/Madrid";
        private readonly TestApi _api = new(factory);

        private static readonly (string Start, string End, EntryType Type)[] Scenario = [
            ("2026-11-02T08:00:00", "2026-11-02T12:00:00", EntryType.Work),
            ("2026-11-02T12:00:00", "2026-11-02T12:30:00", EntryType.Break),
            ("2026-11-02T12:30:00", "2026-11-02T14:30:00", EntryType.Work),
            ("2026-11-03T07:00:00", "2026-11-03T10:15:00", EntryType.Work),
            ("2026-11-03T10:15:00", "2026-11-03T10:30:00", EntryType.Break),
            ("2026-11-10T23:30:00", "2026-11-11T01:30:00", EntryType.Work),
        ];

        private Task LoadScenarioAsync(Session who)
            => factory.WithDbAsync(async db => {
                foreach (var (start, end, type) in Scenario) {
                    var s = DateTime.SpecifyKind(DateTime.Parse(start), DateTimeKind.Utc);
                    var e = DateTime.SpecifyKind(DateTime.Parse(end), DateTimeKind.Utc);
                    db.TimeEntries.Add(new TimeEntry {
                        UserId = who.UserId, OrganizationId = who.OrganizationId, Type = type, Description = "Escenario QA",
                        StartTime = s, EndTime = e, DurationMin = (int)(e - s).TotalMinutes,
                    });
                }
                await db.SaveChangesAsync();
            });

        private static async Task<JsonElement> Get(Session s, string url, string? tz = Madrid) {
            var req = new HttpRequestMessage(HttpMethod.Get, url);
            if (tz != null) req.Headers.Add("X-Time-Zone", tz);
            return await Body(await s.Client.SendAsync(req));
        }

        private static double CalendarDay(JsonElement days, int day)
            => days.EnumerateArray().Single(d => d.GetProperty("day").GetInt32() == day).GetProperty("hours").GetDouble();

        [Fact]
        public async Task November_2026_scenario_gives_the_known_result_in_every_report() {
            var owner = await _api.RegisterOwnerAsync(seatLimit: 10);
            var employee = await _api.AddMemberAsync(owner, "Employee");
            await LoadScenarioAsync(employee);

            // Resumen mensual (lo que ve la persona en Reportes).
            var summary = await Get(employee, "/api/reports/summary?month=2026-11");
            Assert.Equal(11.25, summary.GetProperty("totalHours").GetDouble());   // auditoría: 12 (sumaba pausas)
            Assert.Equal(0.75, summary.GetProperty("breakHours").GetDouble());
            Assert.Equal(3, summary.GetProperty("daysWorked").GetInt32());
            Assert.Equal(3.75, summary.GetProperty("avgDailyHours").GetDouble()); // auditoría: 3,8

            // Calendario en hora de Madrid: la entrada nocturna es del día 11.
            var calendar = await Get(employee, "/api/reports/calendar?month=2026-11");
            Assert.Equal(6, CalendarDay(calendar, 2));
            Assert.Equal(3.25, CalendarDay(calendar, 3));                        // auditoría: 3,2 (redondeo bancario)
            Assert.Equal(0, CalendarDay(calendar, 10));
            Assert.Equal(2, CalendarDay(calendar, 11));
            // En UTC la misma entrada se reparte: 30 min el 10 y 90 min el 11.
            var calendarUtc = await Get(employee, "/api/reports/calendar?month=2026-11", tz: "UTC");
            Assert.Equal(0.5, CalendarDay(calendarUtc, 10));
            Assert.Equal(1.5, CalendarDay(calendarUtc, 11));

            // Semanas naturales recortadas al mes (el 1 de noviembre de 2026 es domingo).
            var weekly = (await Get(employee, "/api/reports/weekly?month=2026-11")).EnumerateArray().ToList();
            Assert.Equal("1 nov", weekly[0].GetProperty("week").GetString());
            Assert.Equal("2–8 nov", weekly[1].GetProperty("week").GetString());
            Assert.Equal(9.25, weekly[1].GetProperty("hours").GetDouble());       // auditoría: 9,2
            Assert.Equal("9–15 nov", weekly[2].GetProperty("week").GetString());
            Assert.Equal(2, weekly[2].GetProperty("hours").GetDouble());

            // Por proyecto: todo sin proyecto.
            var byProject = await Get(employee, "/api/reports/by-project?month=2026-11");
            Assert.Equal(11.25, byProject[0].GetProperty("hours").GetDouble());

            // Informe por persona y fechas, consultado por la propietaria (minutos enteros, sin redondeos).
            var range = await Get(owner, $"/api/reports/range?from=2026-11-01&to=2026-11-30&userId={employee.UserId}");
            Assert.Equal(675, range.GetProperty("workMinutes").GetInt32());
            Assert.Equal(45, range.GetProperty("breakMinutes").GetInt32());
            Assert.Equal(3, range.GetProperty("daysWorked").GetInt32());
            Assert.Equal(225, range.GetProperty("avgDailyMinutes").GetInt32());
            Assert.Equal(Madrid, range.GetProperty("timeZone").GetString());
            var days = range.GetProperty("days").EnumerateArray()
                .Where(d => d.GetProperty("workMinutes").GetInt32() > 0 || d.GetProperty("breakMinutes").GetInt32() > 0)
                .ToDictionary(d => d.GetProperty("date").GetString()!, d => (Work: d.GetProperty("workMinutes").GetInt32(), Break: d.GetProperty("breakMinutes").GetInt32()));
            Assert.Equal(new Dictionary<string, (int, int)> {
                ["2026-11-02"] = (360, 30),
                ["2026-11-03"] = (195, 15),
                ["2026-11-11"] = (120, 0),
            }, days);
            Assert.Equal(6, range.GetProperty("entries").GetArrayLength());
            var project = Assert.Single(range.GetProperty("projects").EnumerateArray());
            Assert.Equal(675, project.GetProperty("minutes").GetInt32());
            Assert.Equal(100, project.GetProperty("percentage").GetInt32());

            // Objetivo y saldo (BL-17): 21 días laborables × 8 h = 168 h; saldo 11:15 − 168:00.
            Assert.Equal(168 * 60, range.GetProperty("targetMinutes").GetInt32());
            Assert.Equal(675 - 168 * 60, range.GetProperty("balanceMinutes").GetInt32());
            Assert.Equal(40 * 60, range.GetProperty("weeklyTargetMinutes").GetInt32());

            // El Excel del mismo informe se genera (sus cifras las comprueba RangeExportTests).
            var xlsx = await owner.Client.GetAsync($"/api/reports/range/export?from=2026-11-01&to=2026-11-30&userId={employee.UserId}&tz={Madrid}");
            await EnsureOk(xlsx);
        }

        [Fact]
        public async Task An_overlapping_entry_is_rejected_so_the_day_total_stays_right() {
            // TEST-037 de la auditoría: un solape sumaba 150 min en lugar de 90.
            var owner = await _api.RegisterOwnerAsync();
            await EnsureOk(await owner.Client.PostAsJsonAsync("/api/timeEntries/createManual",
                new { startTime = "2026-12-01T09:00:00Z", endTime = "2026-12-01T10:30:00Z" }));
            AssertStatus(HttpStatusCode.Conflict, await owner.Client.PostAsJsonAsync("/api/timeEntries/createManual",
                new { startTime = "2026-12-01T10:00:00Z", endTime = "2026-12-01T11:00:00Z" }));

            var day = await Get(owner, "/api/reports/day?date=2026-12-01", tz: "UTC");
            Assert.Equal(90, day.GetProperty("totalMinutes").GetInt32());
        }
    }
}

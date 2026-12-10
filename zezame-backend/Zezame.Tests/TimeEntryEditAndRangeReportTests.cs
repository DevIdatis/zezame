using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Zezame.Domain.Entities;
using Zezame.Tests.Infrastructure;
using static Zezame.Tests.Infrastructure.TestApi;

namespace Zezame.Tests {
    /// <summary>
    /// BL-12: informe por persona y rango (permisos por rol, zona horaria).
    /// BL-11: validación de entradas manuales y corrección/borrado auditados.
    /// </summary>
    [Collection(ApiCollection.Name)]
    public class TimeEntryEditAndRangeReportTests(ZezameApiFactory factory) {
        private readonly TestApi _api = new(factory);

        private async Task<Guid> InsertAsync(Session who, string start, string end, EntryType type = EntryType.Work) {
            var entry = new TimeEntry {
                UserId = who.UserId, OrganizationId = who.OrganizationId,
                StartTime = DateTime.SpecifyKind(DateTime.Parse(start), DateTimeKind.Utc),
                EndTime = DateTime.SpecifyKind(DateTime.Parse(end), DateTimeKind.Utc),
                Type = type, Description = "QA",
            };
            entry.DurationMin = (int)(entry.EndTime!.Value - entry.StartTime).TotalMinutes;
            await factory.WithDbAsync(async db => { db.TimeEntries.Add(entry); await db.SaveChangesAsync(); });
            return entry.Id;
        }

        private static string Range(Guid? userId, string from = "2026-11-01", string to = "2026-11-30", string? tz = null)
            => $"/api/reports/range?from={from}&to={to}" + (userId is { } id ? $"&userId={id}" : "") + (tz is null ? "" : $"&tz={Uri.EscapeDataString(tz)}");

        // ===================== BL-12 =====================

        [Fact]
        public async Task Range_report_permissions_follow_the_role() {
            var owner = await _api.RegisterOwnerAsync(seatLimit: 10);
            var admin = await _api.AddMemberAsync(owner, "Admin");
            var manager = await _api.AddMemberAsync(owner, "Manager");
            var otherManager = await _api.AddMemberAsync(owner, "Manager");
            var employee = await _api.AddMemberAsync(owner, "Employee");
            var colleague = await _api.AddMemberAsync(owner, "Employee");
            await InsertAsync(employee, "2026-11-03T08:00:00", "2026-11-03T12:30:00");

            // El Manager comparte proyecto con la empleada; el otro Manager no.
            var project = await Body(await manager.Client.PostAsJsonAsync("/api/projects", new { name = "Equipo" }));
            await EnsureOk(await manager.Client.PostAsync($"/api/projects/{project.GetProperty("id").GetGuid()}/members/{employee.UserId}", null));

            var asAdmin = await Body(await admin.Client.GetAsync(Range(employee.UserId)));
            Assert.Equal(270, asAdmin.GetProperty("workMinutes").GetInt32());
            await EnsureOk(await owner.Client.GetAsync(Range(employee.UserId)));
            await EnsureOk(await manager.Client.GetAsync(Range(employee.UserId)));
            await EnsureOk(await employee.Client.GetAsync(Range(null)));

            AssertStatus(HttpStatusCode.Forbidden, await otherManager.Client.GetAsync(Range(employee.UserId)));
            AssertStatus(HttpStatusCode.Forbidden, await colleague.Client.GetAsync(Range(employee.UserId)));

            var stranger = await _api.RegisterOwnerAsync();
            AssertStatus(HttpStatusCode.NotFound, await stranger.Client.GetAsync(Range(employee.UserId)));

            var people = await Body(await employee.Client.GetAsync("/api/reports/people"));
            Assert.Equal(employee.UserId, Assert.Single(people.EnumerateArray()).GetProperty("id").GetGuid());
            Assert.Equal(6, (await Body(await owner.Client.GetAsync("/api/reports/people"))).GetArrayLength());
        }

        [Fact]
        public async Task Range_report_uses_the_requested_time_zone_and_daily_detail() {
            var owner = await _api.RegisterOwnerAsync();
            // 23:30–01:30 UTC = 00:30–02:30 en Madrid (UTC+1 en noviembre): es del día 11.
            await InsertAsync(owner, "2026-11-10T23:30:00", "2026-11-11T01:30:00");
            await InsertAsync(owner, "2026-11-12T08:00:00", "2026-11-12T12:00:00");
            await InsertAsync(owner, "2026-11-12T12:00:00", "2026-11-12T12:30:00", EntryType.Break);

            var r = await Body(await owner.Client.GetAsync(Range(null, "2026-11-10", "2026-11-12", "Europe/Madrid")));
            var days = r.GetProperty("days").EnumerateArray().ToList();
            Assert.Equal(["2026-11-11", "2026-11-12"], days.Select(d => d.GetProperty("date").GetString()));
            Assert.Equal(120, days[0].GetProperty("workMinutes").GetInt32());
            Assert.Equal(30, days[1].GetProperty("breakMinutes").GetInt32());
            Assert.Equal(360, r.GetProperty("workMinutes").GetInt32());
            Assert.Equal(2, r.GetProperty("daysWorked").GetInt32());

            AssertStatus(HttpStatusCode.BadRequest, await owner.Client.GetAsync(Range(null, "2026-11-12", "2026-11-10")));
            AssertStatus(HttpStatusCode.BadRequest, await owner.Client.GetAsync(Range(null, tz: "Marte/Olympus")));
        }

        // ===================== BL-11 =====================

        [Fact]
        public async Task Manual_entries_reject_overlaps_future_and_excessive_duration() {
            var owner = await _api.RegisterOwnerAsync();
            async Task<HttpResponseMessage> Manual(string s, string e)
                => await owner.Client.PostAsJsonAsync("/api/timeEntries/createManual", new { startTime = s, endTime = e });

            await EnsureOk(await Manual("2026-11-02T09:00:00Z", "2026-11-02T10:30:00Z"));
            AssertStatus(HttpStatusCode.Conflict, await Manual("2026-11-02T10:00:00Z", "2026-11-02T11:00:00Z"));
            await EnsureOk(await Manual("2026-11-02T10:30:00Z", "2026-11-02T11:00:00Z")); // contiguo: válido
            AssertStatus(HttpStatusCode.BadRequest, await Manual("2027-06-01T09:00:00Z", "2027-06-01T10:00:00Z"));
            AssertStatus(HttpStatusCode.BadRequest, await Manual("2026-10-01T00:00:00Z", "2026-10-20T00:00:00Z"));
        }

        [Fact]
        public async Task Owner_of_the_entry_corrects_it_with_a_reason_and_it_is_audited() {
            var owner = await _api.RegisterOwnerAsync(seatLimit: 10);
            var employee = await _api.AddMemberAsync(owner, "Employee");
            var created = await Body(await employee.Client.PostAsJsonAsync("/api/timeEntries/createManual",
                new { startTime = "2026-11-04T08:00:00Z", endTime = "2026-11-04T18:00:00Z", description = "Olvidé parar" }));
            var id = created.GetProperty("id").GetGuid();

            var body = new { startTime = "2026-11-04T08:00:00Z", endTime = "2026-11-04T14:00:00Z", description = "Jornada", reason = "" };
            AssertStatus(HttpStatusCode.BadRequest, await employee.Client.PutAsJsonAsync($"/api/timeEntries/{id}", body));

            var updated = await Body(await employee.Client.PutAsJsonAsync($"/api/timeEntries/{id}", body with { reason = "Me olvidé de parar el temporizador" }));
            Assert.Equal(360, updated.GetProperty("durationMin").GetInt32());

            var history = await Body(await employee.Client.GetAsync($"/api/timeEntries/{id}/history"));
            Assert.Equal(["created_manual", "updated"], history.EnumerateArray().Select(h => h.GetProperty("action").GetString()));
            Assert.Equal("Me olvidé de parar el temporizador", history[1].GetProperty("reason").GetString());

            var day = await Body(await employee.Client.GetAsync("/api/reports/day?date=2026-11-04"));
            Assert.Equal(360, day.GetProperty("totalMinutes").GetInt32());
        }

        [Fact]
        public async Task Only_the_person_or_an_admin_can_correct_or_delete_and_never_across_organizations() {
            var owner = await _api.RegisterOwnerAsync(seatLimit: 10);
            var admin = await _api.AddMemberAsync(owner, "Admin");
            var manager = await _api.AddMemberAsync(owner, "Manager");
            var employee = await _api.AddMemberAsync(owner, "Employee");
            var colleague = await _api.AddMemberAsync(owner, "Employee");
            var id = await InsertAsync(employee, "2026-11-05T08:00:00", "2026-11-05T12:00:00");
            var edit = new { startTime = "2026-11-05T08:00:00Z", endTime = "2026-11-05T11:00:00Z", description = "x", reason = "Ajuste" };

            AssertStatus(HttpStatusCode.Forbidden, await colleague.Client.PutAsJsonAsync($"/api/timeEntries/{id}", edit));
            AssertStatus(HttpStatusCode.Forbidden, await manager.Client.PutAsJsonAsync($"/api/timeEntries/{id}", edit));
            var stranger = await _api.RegisterOwnerAsync();
            AssertStatus(HttpStatusCode.NotFound, await stranger.Client.PutAsJsonAsync($"/api/timeEntries/{id}", edit));
            AssertStatus(HttpStatusCode.NotFound, await stranger.Client.GetAsync($"/api/timeEntries/{id}/history"));

            await EnsureOk(await admin.Client.PutAsJsonAsync($"/api/timeEntries/{id}", edit));

            // Borrado: motivo obligatorio, desaparece de los informes y queda en el historial.
            var noReason = new HttpRequestMessage(HttpMethod.Delete, $"/api/timeEntries/{id}") { Content = JsonContent.Create(new { reason = "" }) };
            AssertStatus(HttpStatusCode.BadRequest, await admin.Client.SendAsync(noReason));
            var del = new HttpRequestMessage(HttpMethod.Delete, $"/api/timeEntries/{id}") { Content = JsonContent.Create(new { reason = "Duplicado" }) };
            AssertStatus(HttpStatusCode.NoContent, await admin.Client.SendAsync(del));

            var day = await Body(await employee.Client.GetAsync("/api/reports/day?date=2026-11-05"));
            Assert.Equal(0, day.GetProperty("totalMinutes").GetInt32());
            var history = await Body(await employee.Client.GetAsync($"/api/timeEntries/{id}/history"));
            Assert.Equal(["updated", "deleted"], history.EnumerateArray().Select(h => h.GetProperty("action").GetString()));
        }

        [Fact]
        public async Task Corrections_cannot_overlap_and_running_entries_cannot_be_edited() {
            var owner = await _api.RegisterOwnerAsync();
            var first = await InsertAsync(owner, "2026-11-06T08:00:00", "2026-11-06T10:00:00");
            await InsertAsync(owner, "2026-11-06T11:00:00", "2026-11-06T13:00:00");

            AssertStatus(HttpStatusCode.Conflict, await owner.Client.PutAsJsonAsync($"/api/timeEntries/{first}",
                new { startTime = "2026-11-06T08:00:00Z", endTime = "2026-11-06T11:30:00Z", reason = "Ampliar" }));

            var running = await Body(await owner.Client.PostAsJsonAsync("/api/timeEntries/start", new { description = "en curso" }));
            AssertStatus(HttpStatusCode.Conflict, await owner.Client.PutAsJsonAsync($"/api/timeEntries/{running.GetProperty("id").GetGuid()}",
                new { startTime = "2026-11-06T14:00:00Z", endTime = "2026-11-06T15:00:00Z", reason = "Ajuste" }));
        }
    }
}

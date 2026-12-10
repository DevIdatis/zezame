using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Zezame.Tests.Infrastructure;
using static Zezame.Tests.Infrastructure.TestApi;

namespace Zezame.Tests {
    /// <summary>
    /// BL-30 (FB-14): con la aprobación activada, las correcciones de Employee y Manager quedan
    /// pendientes; el informe refleja el valor aprobado; nadie aprueba lo suyo; aprueban Owner,
    /// Admin y el Manager que comparte proyecto; otra organización no ve nada.
    /// </summary>
    [Collection(ApiCollection.Name)]
    public class CorrectionApprovalTests(ZezameApiFactory factory) {
        private readonly TestApi _api = new(factory);

        private sealed record Org(Session Owner, Session Manager, Session Employee, Session Outsider, Guid ProjectId);

        /// <summary>Owner, Manager y Employee que comparten proyecto, y un Manager que no.</summary>
        private async Task<Org> SetupAsync(bool approval = true) {
            var owner = await _api.RegisterOwnerAsync();
            var manager = await _api.AddMemberAsync(owner, "Manager");
            var employee = await _api.AddMemberAsync(owner, "Employee");
            var outsider = await _api.AddMemberAsync(owner, "Manager");
            var projectId = (await Body(await owner.Client.PostAsJsonAsync("/api/projects", new { name = "Ñandú" }))).GetProperty("id").GetGuid();
            foreach (var m in new[] { manager, employee })
                await EnsureOk(await owner.Client.PostAsync($"/api/projects/{projectId}/members/{m.UserId}", null));
            if (approval)
                await EnsureOk(await owner.Client.PutAsJsonAsync("/api/corrections/settings", new { requireApproval = true }));
            return new Org(owner, manager, employee, outsider, projectId);
        }

        private static readonly DateTime Day = DateTime.UtcNow.Date.AddDays(-3);
        private static object Manual(int fromHour, int toHour, Guid? projectId = null, string? reason = null)
            => new { startTime = Day.AddHours(fromHour), endTime = Day.AddHours(toHour), description = "Atención", projectId, reason };

        /// <summary>Crea una entrada sin aprobación (con el ajuste apagado) y lo vuelve a encender.</summary>
        private async Task<Guid> ExistingEntryAsync(Org org, Session who, int fromHour, int toHour) {
            await EnsureOk(await org.Owner.Client.PutAsJsonAsync("/api/corrections/settings", new { requireApproval = false }));
            var id = (await Body(await who.Client.PostAsJsonAsync("/api/timeEntries/createManual", Manual(fromHour, toHour, org.ProjectId))))
                .GetProperty("id").GetGuid();
            await EnsureOk(await org.Owner.Client.PutAsJsonAsync("/api/corrections/settings", new { requireApproval = true }));
            return id;
        }

        private static async Task<int> WorkedMinutes(Session viewer, Guid userId) {
            var d = Day.ToString("yyyy-MM-dd");
            var report = await Body(await viewer.Client.GetAsync($"/api/reports/range?from={d}&to={d}&userId={userId}&tz=UTC"));
            return report.GetProperty("workMinutes").GetInt32();
        }

        private static async Task<Guid> PendingId(HttpResponseMessage res) {
            AssertStatus(HttpStatusCode.Accepted, res);
            var body = await Body(res);
            Assert.True(body.GetProperty("pending").GetBoolean());
            Assert.Equal("pending", body.GetProperty("request").GetProperty("status").GetString());
            return body.GetProperty("request").GetProperty("id").GetGuid();
        }

        [Fact]
        public async Task Only_owner_or_admin_change_the_setting_and_it_is_off_by_default() {
            var org = await SetupAsync(approval: false);
            Assert.False((await Body(await org.Employee.Client.GetAsync("/api/corrections/settings"))).GetProperty("requireApproval").GetBoolean());
            AssertStatus(HttpStatusCode.Forbidden, await org.Manager.Client.PutAsJsonAsync("/api/corrections/settings", new { requireApproval = true }));
            AssertStatus(HttpStatusCode.Forbidden, await org.Employee.Client.PutAsJsonAsync("/api/corrections/settings", new { requireApproval = true }));
            // Apagado: la entrada manual se aplica al momento.
            AssertStatus(HttpStatusCode.OK, await org.Employee.Client.PostAsJsonAsync("/api/timeEntries/createManual", Manual(9, 10)));
        }

        [Fact]
        public async Task Edit_stays_pending_until_a_teammate_manager_approves_and_report_shows_approved_value() {
            var org = await SetupAsync();
            var entryId = await ExistingEntryAsync(org, org.Employee, 9, 10);
            Assert.Equal(60, await WorkedMinutes(org.Owner, org.Employee.UserId));

            var requestId = await PendingId(await org.Employee.Client.PutAsJsonAsync($"/api/timeEntries/{entryId}",
                new { startTime = Day.AddHours(9), endTime = Day.AddHours(12), description = "Atención", projectId = org.ProjectId, reason = "Olvidé parar a tiempo" }));
            // Pendiente: el informe sigue con el valor aprobado.
            Assert.Equal(60, await WorkedMinutes(org.Owner, org.Employee.UserId));
            // Una segunda corrección del mismo registro mientras hay otra pendiente: 409.
            AssertStatus(HttpStatusCode.Conflict, await org.Employee.Client.PutAsJsonAsync($"/api/timeEntries/{entryId}",
                new { startTime = Day.AddHours(9), endTime = Day.AddHours(11), reason = "Otra vez" }));

            // Ni la propia persona ni un Manager sin proyecto común pueden aprobar.
            AssertStatus(HttpStatusCode.Forbidden, await org.Employee.Client.PostAsJsonAsync($"/api/corrections/{requestId}/approve", new { }));
            AssertStatus(HttpStatusCode.Forbidden, await org.Outsider.Client.PostAsJsonAsync($"/api/corrections/{requestId}/approve", new { }));
            Assert.Empty((await Body(await org.Outsider.Client.GetAsync("/api/corrections/pending"))).EnumerateArray());

            var pending = await Body(await org.Manager.Client.GetAsync("/api/corrections/pending"));
            Assert.Contains(pending.EnumerateArray(), r => r.GetProperty("id").GetGuid() == requestId);
            var approved = await Body(await org.Manager.Client.PostAsJsonAsync($"/api/corrections/{requestId}/approve", new { comment = "OK" }));
            Assert.Equal("approved", approved.GetProperty("status").GetString());

            Assert.Equal(180, await WorkedMinutes(org.Owner, org.Employee.UserId));
            var history = await Body(await org.Owner.Client.GetAsync($"/api/timeEntries/{entryId}/history"));
            var last = history.EnumerateArray().Last();
            Assert.Equal("updated", last.GetProperty("action").GetString());
            Assert.Equal("Olvidé parar a tiempo", last.GetProperty("reason").GetString());
            Assert.False(string.IsNullOrEmpty(last.GetProperty("approvedByName").GetString()));
            // Ya decidida: no se puede volver a aprobar.
            AssertStatus(HttpStatusCode.Conflict, await org.Owner.Client.PostAsJsonAsync($"/api/corrections/{requestId}/approve", new { }));
        }

        [Fact]
        public async Task A_manager_cannot_approve_their_own_correction_but_the_owner_can() {
            var org = await SetupAsync();
            var requestId = await PendingId(await org.Manager.Client.PostAsJsonAsync("/api/timeEntries/createManual", Manual(8, 9, org.ProjectId, "Reunión fuera")));
            var res = await org.Manager.Client.PostAsJsonAsync($"/api/corrections/{requestId}/approve", new { });
            AssertStatus(HttpStatusCode.Forbidden, res);
            Assert.Contains("propias", await MessageOf(res));
            Assert.DoesNotContain((await Body(await org.Manager.Client.GetAsync("/api/corrections/pending"))).EnumerateArray(),
                r => r.GetProperty("id").GetGuid() == requestId);

            Assert.Equal(0, await WorkedMinutes(org.Owner, org.Manager.UserId));
            await EnsureOk(await org.Owner.Client.PostAsJsonAsync($"/api/corrections/{requestId}/approve", new { }));
            Assert.Equal(60, await WorkedMinutes(org.Owner, org.Manager.UserId));
        }

        [Fact]
        public async Task Rejection_needs_a_reason_keeps_the_entry_and_notifies() {
            var org = await SetupAsync();
            var entryId = await ExistingEntryAsync(org, org.Employee, 14, 16);
            var requestId = await PendingId(await org.Employee.Client.SendAsync(new HttpRequestMessage(HttpMethod.Delete, $"/api/timeEntries/{entryId}") {
                Content = JsonContent.Create(new { reason = "Duplicada" }),
            }));

            AssertStatus(HttpStatusCode.BadRequest, await org.Owner.Client.PostAsJsonAsync($"/api/corrections/{requestId}/reject", new { comment = "" }));
            var rejected = await Body(await org.Owner.Client.PostAsJsonAsync($"/api/corrections/{requestId}/reject", new { comment = "No está duplicada" }));
            Assert.Equal("rejected", rejected.GetProperty("status").GetString());
            Assert.Equal(120, await WorkedMinutes(org.Owner, org.Employee.UserId));

            var mine = await Body(await org.Employee.Client.GetAsync("/api/corrections/mine"));
            Assert.Equal("No está duplicada", mine.EnumerateArray().Single().GetProperty("reviewComment").GetString());
            var notes = (await Body(await org.Employee.Client.GetAsync("/api/notifications"))).GetRawText();
            Assert.Contains("Corrección rechazada", notes);
        }

        [Fact]
        public async Task Approval_revalidates_overlaps_and_the_requester_can_cancel() {
            var org = await SetupAsync();
            var first = await PendingId(await org.Employee.Client.PostAsJsonAsync("/api/timeEntries/createManual", Manual(10, 12)));
            var second = await PendingId(await org.Employee.Client.PostAsJsonAsync("/api/timeEntries/createManual", Manual(11, 13)));
            var third = await PendingId(await org.Employee.Client.PostAsJsonAsync("/api/timeEntries/createManual", Manual(18, 19)));

            await EnsureOk(await org.Owner.Client.PostAsJsonAsync($"/api/corrections/{first}/approve", new { }));
            // Se solapa con la que se acaba de aprobar: no se aplica y sigue pendiente.
            AssertStatus(HttpStatusCode.Conflict, await org.Owner.Client.PostAsJsonAsync($"/api/corrections/{second}/approve", new { }));
            Assert.Contains((await Body(await org.Owner.Client.GetAsync("/api/corrections/pending"))).EnumerateArray(),
                r => r.GetProperty("id").GetGuid() == second);

            // Solo quien la pidió puede cancelarla.
            AssertStatus(HttpStatusCode.NotFound, await org.Manager.Client.PostAsync($"/api/corrections/{third}/cancel", null));
            var cancelled = await Body(await org.Employee.Client.PostAsync($"/api/corrections/{third}/cancel", null));
            Assert.Equal("cancelled", cancelled.GetProperty("status").GetString());
            AssertStatus(HttpStatusCode.Conflict, await org.Owner.Client.PostAsJsonAsync($"/api/corrections/{third}/approve", new { }));
            Assert.Equal(120, await WorkedMinutes(org.Owner, org.Employee.UserId));
        }

        [Fact]
        public async Task Owner_and_admin_apply_directly_and_other_organizations_see_nothing() {
            var org = await SetupAsync();
            AssertStatus(HttpStatusCode.OK, await org.Owner.Client.PostAsJsonAsync("/api/timeEntries/createManual", Manual(7, 8)));
            var admin = await _api.AddMemberAsync(org.Owner, "Admin");
            AssertStatus(HttpStatusCode.OK, await admin.Client.PostAsJsonAsync("/api/timeEntries/createManual", Manual(7, 8)));

            var requestId = await PendingId(await org.Employee.Client.PostAsJsonAsync("/api/timeEntries/createManual", Manual(9, 10)));
            var other = await _api.RegisterOwnerAsync();
            Assert.Empty((await Body(await other.Client.GetAsync("/api/corrections/pending"))).EnumerateArray());
            AssertStatus(HttpStatusCode.NotFound, await other.Client.PostAsJsonAsync($"/api/corrections/{requestId}/approve", new { }));
            // Y el Admin de la organización sí puede revisarla.
            await EnsureOk(await admin.Client.PostAsJsonAsync($"/api/corrections/{requestId}/approve", new { }));
        }

        [Fact]
        public async Task Removing_a_person_cancels_their_pending_corrections() {
            var org = await SetupAsync();
            var requestId = await PendingId(await org.Employee.Client.PostAsJsonAsync("/api/timeEntries/createManual", Manual(9, 10)));
            await EnsureOk(await org.Owner.Client.DeleteAsync($"/api/members/{org.Employee.UserId}"));
            Assert.DoesNotContain((await Body(await org.Owner.Client.GetAsync("/api/corrections/pending"))).EnumerateArray(),
                r => r.GetProperty("id").GetGuid() == requestId);
            await factory.WithDbAsync(async db => {
                var r = await db.TimeCorrectionRequests.IgnoreQueryFilters().SingleAsync(x => x.Id == requestId);
                Assert.Equal("cancelled", r.Status);
            });
        }
    }
}

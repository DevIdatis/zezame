using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Zezame.Api.Services;
using Zezame.Domain.Entities;
using Zezame.Tests.Infrastructure;
using static Zezame.Tests.Infrastructure.TestApi;

namespace Zezame.Tests {
    /// <summary>BL-23 (TEST-019): baja de miembros y de la propia cuenta, conservación y exportación.</summary>
    [Collection(ApiCollection.Name)]
    public class AccountRemovalTests(ZezameApiFactory factory) {
        private readonly TestApi _api = new(factory);

        private static Task<HttpResponseMessage> DeleteWithBody(HttpClient client, string url, object body)
            => client.SendAsync(new HttpRequestMessage(HttpMethod.Delete, url) { Content = JsonContent.Create(body) });

        private Task AddEntryAsync(Session who, DateTime start, int minutes = 60)
            => factory.WithDbAsync(async db => {
                db.TimeEntries.Add(new TimeEntry {
                    UserId = who.UserId, OrganizationId = who.OrganizationId, Type = EntryType.Work,
                    StartTime = start, EndTime = start.AddMinutes(minutes), DurationMin = minutes, Description = "Atención",
                });
                await db.SaveChangesAsync();
            });

        private Task<User> UserAsync(Guid id) {
            User? user = null;
            return factory.WithDbAsync(async db => user = await db.Users.IgnoreQueryFilters().SingleAsync(u => u.Id == id))
                .ContinueWith(_ => user!);
        }

        [Fact]
        public async Task Removing_a_member_with_records_keeps_only_the_name_with_the_record_for_four_years() {
            var owner = await _api.RegisterOwnerAsync(seatLimit: 10);
            var employee = await _api.AddMemberAsync(owner, "Employee");
            await AddEntryAsync(employee, DateTime.UtcNow.AddDays(-3));

            var project = await Body(await owner.Client.PostAsJsonAsync("/api/projects", new { name = "Ñandú" }));
            var projectId = project.GetProperty("id").GetGuid();
            await EnsureOk(await owner.Client.PostAsync($"/api/projects/{projectId}/members/{employee.UserId}", null));
            var open = (await Body(await owner.Client.PostAsJsonAsync("/api/activities", new { name = "Abierta", projectId, assignedToId = employee.UserId }))).GetProperty("id").GetGuid();
            var done = (await Body(await owner.Client.PostAsJsonAsync("/api/activities", new { name = "Hecha", projectId, assignedToId = employee.UserId }))).GetProperty("id").GetGuid();
            await EnsureOk(await owner.Client.PatchAsJsonAsync($"/api/activities/{done}/status", new { status = "Done" }));

            var seatsBefore = (await Body(await owner.Client.GetAsync("/api/members/seats"))).GetRawText();
            var res = await Body(await owner.Client.DeleteAsync($"/api/members/{employee.UserId}"));
            Assert.False(res.GetProperty("anonymized").GetBoolean());
            var retainUntil = res.GetProperty("retainUntil").GetDateTime();
            Assert.InRange(retainUntil, DateTime.UtcNow.AddYears(4).AddDays(-1), DateTime.UtcNow.AddYears(4).AddDays(1));

            // Sin acceso: ni su sesión ni su email/contraseña sirven.
            AssertStatus(HttpStatusCode.Unauthorized, await employee.Client.GetAsync("/api/users/me"));
            AssertStatus(HttpStatusCode.Unauthorized, await _api.Anonymous().PostAsJsonAsync("/api/auth/login", new { email = employee.Email, password = Password }));

            // Datos: nombre y registros se conservan; email, contacto y vínculos, no.
            var user = await UserAsync(employee.UserId);
            Assert.Equal("Employee Person", user.FullName);
            Assert.EndsWith("@eliminado.invalid", user.Email);
            Assert.NotNull(user.RemovedAt);
            Assert.Null(user.AnonymizedAt);
            await factory.WithDbAsync(async db => {
                Assert.Equal(1, await db.TimeEntries.IgnoreQueryFilters().CountAsync(t => t.UserId == employee.UserId));
                Assert.Equal(0, await db.Notifications.IgnoreQueryFilters().CountAsync(n => n.UserId == employee.UserId));
                Assert.Equal(0, await db.RefreshTokens.IgnoreQueryFilters().CountAsync(t => t.UserId == employee.UserId));
                Assert.False(await db.ProjectMembers.AnyAsync(m => m.UserId == employee.UserId));
                Assert.False(await db.Invitations.IgnoreQueryFilters().AnyAsync(i => i.Email == employee.Email));
                var tasks = await db.Activities.IgnoreQueryFilters().Where(a => a.Id == open || a.Id == done).ToDictionaryAsync(a => a.Id);
                Assert.Null(tasks[open].AssignedToId);              // abierta: vuelve a estar libre
                Assert.Equal(employee.UserId, tasks[done].AssignedToId); // hecha: histórico intacto
            });

            // Fuera del equipo y de las plazas, pero su registro sigue consultable en informes.
            var team = await Body(await owner.Client.GetAsync("/api/members"));
            Assert.DoesNotContain(team.EnumerateArray(), m => m.GetProperty("id").GetGuid() == employee.UserId);
            Assert.NotEqual(seatsBefore, (await Body(await owner.Client.GetAsync("/api/members/seats"))).GetRawText());
            var people = await Body(await owner.Client.GetAsync("/api/reports/people"));
            var removed = people.EnumerateArray().Single(p => p.GetProperty("id").GetGuid() == employee.UserId);
            Assert.Equal("Employee Person (baja)", removed.GetProperty("fullName").GetString());
            Assert.Equal("", removed.GetProperty("email").GetString());
            Assert.True(removed.GetProperty("removed").GetBoolean());

            // El email queda libre: se puede volver a invitar.
            await EnsureOk(await owner.Client.PostAsJsonAsync("/api/invitations", new { email = employee.Email, role = "Employee" }));
            // Y no se puede dar de baja dos veces.
            AssertStatus(HttpStatusCode.NotFound, await owner.Client.DeleteAsync($"/api/members/{employee.UserId}"));
        }

        [Fact]
        public async Task Without_records_or_when_requested_the_person_is_anonymized_at_once() {
            var owner = await _api.RegisterOwnerAsync(seatLimit: 10);
            var noRecords = await _api.AddMemberAsync(owner, "Employee");
            var withRecords = await _api.AddMemberAsync(owner, "Employee");
            await AddEntryAsync(withRecords, DateTime.UtcNow.AddDays(-1));
            await factory.WithDbAsync(async db => {
                db.TimeEntryAudits.Add(new TimeEntryAudit {
                    OrganizationId = owner.OrganizationId, TimeEntryId = Guid.NewGuid(), UserId = withRecords.UserId,
                    ActorUserId = withRecords.UserId, ActorName = "Employee Person", Action = TimeEntryAudit.Updated,
                });
                await db.SaveChangesAsync();
            });

            var a = await Body(await owner.Client.DeleteAsync($"/api/members/{noRecords.UserId}"));
            Assert.True(a.GetProperty("anonymized").GetBoolean());
            Assert.Equal(AccountRemovalService.AnonymizedName, (await UserAsync(noRecords.UserId)).FullName);

            var b = await Body(await owner.Client.DeleteAsync($"/api/members/{withRecords.UserId}?anonymizeNow=true"));
            Assert.True(b.GetProperty("anonymized").GetBoolean());
            Assert.Equal(JsonValueKind.Null, b.GetProperty("retainUntil").ValueKind);
            await factory.WithDbAsync(async db => {
                Assert.Equal(1, await db.TimeEntries.IgnoreQueryFilters().CountAsync(t => t.UserId == withRecords.UserId));
                Assert.Equal(AccountRemovalService.AnonymizedName,
                    (await db.TimeEntryAudits.IgnoreQueryFilters().SingleAsync(x => x.ActorUserId == withRecords.UserId)).ActorName);
            });
        }

        [Fact]
        public async Task The_daily_job_anonymizes_once_the_retention_period_ends() {
            var owner = await _api.RegisterOwnerAsync(seatLimit: 10);
            var employee = await _api.AddMemberAsync(owner, "Employee");
            await AddEntryAsync(employee, DateTime.UtcNow.AddDays(-1));
            await EnsureOk(await owner.Client.DeleteAsync($"/api/members/{employee.UserId}"));

            await factory.WithDbAsync(async db => {
                var u = await db.Users.IgnoreQueryFilters().SingleAsync(x => x.Id == employee.UserId);
                u.RetainUntil = DateTime.UtcNow.AddMinutes(-1); // plazo cumplido
                await db.SaveChangesAsync();
            });
            using (var scope = factory.Services.CreateScope())
                Assert.True(await scope.ServiceProvider.GetRequiredService<AccountRemovalService>().AnonymizeDueAsync() >= 1);

            var user = await UserAsync(employee.UserId);
            Assert.Equal(AccountRemovalService.AnonymizedName, user.FullName);
            Assert.NotNull(user.AnonymizedAt);
            Assert.Null(user.RetainUntil);
        }

        [Fact]
        public async Task Only_admins_remove_members_and_never_the_owner_or_people_of_other_organizations() {
            var owner = await _api.RegisterOwnerAsync(seatLimit: 10);
            var admin = await _api.AddMemberAsync(owner, "Admin");
            var manager = await _api.AddMemberAsync(owner, "Manager");
            var employee = await _api.AddMemberAsync(owner, "Employee");
            var stranger = await _api.RegisterOwnerAsync();

            AssertStatus(HttpStatusCode.Forbidden, await manager.Client.DeleteAsync($"/api/members/{employee.UserId}"));
            AssertStatus(HttpStatusCode.Forbidden, await admin.Client.DeleteAsync($"/api/members/{owner.UserId}"));
            AssertStatus(HttpStatusCode.NotFound, await stranger.Client.DeleteAsync($"/api/members/{employee.UserId}"));
            AssertStatus(HttpStatusCode.BadRequest, await admin.Client.DeleteAsync($"/api/members/{admin.UserId}"));
            await EnsureOk(await admin.Client.DeleteAsync($"/api/members/{employee.UserId}"));
        }

        [Fact]
        public async Task A_member_can_leave_with_their_password_but_the_owner_cannot() {
            var owner = await _api.RegisterOwnerAsync(seatLimit: 10);
            var employee = await _api.AddMemberAsync(owner, "Employee");

            AssertStatus(HttpStatusCode.BadRequest, await DeleteWithBody(employee.Client, "/api/users/me", new { password = "otra-cosa" }));
            var ownerTry = await DeleteWithBody(owner.Client, "/api/users/me", new { password = Password });
            AssertStatus(HttpStatusCode.Conflict, ownerTry);
            Assert.Contains("transfiere la propiedad", await MessageOf(ownerTry));

            var ok = await DeleteWithBody(employee.Client, "/api/users/me", new { password = Password });
            await EnsureOk(ok);
            Assert.Contains(ok.Headers.GetValues("Set-Cookie"), c => c.Contains("expires=Thu, 01 Jan 1970", StringComparison.OrdinalIgnoreCase));
            AssertStatus(HttpStatusCode.Unauthorized, await _api.Anonymous().PostAsJsonAsync("/api/auth/login", new { email = employee.Email, password = Password }));
        }

        [Fact]
        public async Task Everyone_can_download_their_own_data() {
            var owner = await _api.RegisterOwnerAsync();
            var employee = await _api.AddMemberAsync(owner, "Employee");
            await AddEntryAsync(employee, DateTime.UtcNow.AddDays(-2), 90);

            var res = await employee.Client.GetAsync("/api/users/me/export");
            await EnsureOk(res);
            Assert.Equal("application/json", res.Content.Headers.ContentType?.MediaType);
            Assert.StartsWith("zezame-mis-datos-", res.Content.Headers.ContentDisposition?.FileNameStar ?? res.Content.Headers.ContentDisposition?.FileName?.Trim('"'));
            var data = JsonDocument.Parse(await res.Content.ReadAsStringAsync()).RootElement;
            Assert.Equal(employee.Email, data.GetProperty("profile").GetProperty("email").GetString());
            var entries = data.GetProperty("timeEntries");
            Assert.Equal(1, entries.GetArrayLength());
            Assert.Equal(90, entries[0].GetProperty("durationMin").GetInt32());
            Assert.Equal("Trabajo", entries[0].GetProperty("type").GetString());
            // Solo sus datos: nada de la propietaria.
            Assert.DoesNotContain(owner.Email, data.GetRawText());
        }
    }
}

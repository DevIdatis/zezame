using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Zezame.Api.Services;
using Zezame.Domain.Entities;
using Zezame.Tests.Infrastructure;
using static Zezame.Tests.Infrastructure.TestApi;

namespace Zezame.Tests {
    /// <summary>Fase 9: administración de plataforma.</summary>
    [Collection(ApiCollection.Name)]
    public class PlatformAdminTests(ZezameApiFactory factory) {
        private readonly TestApi _api = new(factory);

        private static readonly string[] ReadEndpoints = [
            "/api/platform/stats", "/api/platform/organizations", "/api/platform/audit",
        ];

        private static Task<HttpResponseMessage> Suspend(HttpClient c, Guid orgId, string reason = "Impago reiterado")
            => c.PostAsJsonAsync($"/api/platform/organizations/{orgId}/suspend", new { reason });

        private static Task<HttpResponseMessage> AssignPlan(HttpClient c, Guid orgId, string planCode, int? seats, string reason = "Acuerdo comercial")
            => c.PutAsJsonAsync($"/api/platform/organizations/{orgId}/plan", new { planCode, seats, reason });

        [Fact]
        public async Task Organization_members_cannot_use_the_platform_api() {
            var owner = await _api.RegisterOwnerAsync();
            foreach (var url in ReadEndpoints) {
                AssertStatus(HttpStatusCode.Forbidden, await owner.Client.GetAsync(url));
                AssertStatus(HttpStatusCode.Unauthorized, await _api.Anonymous().GetAsync(url));
            }
            AssertStatus(HttpStatusCode.Forbidden, await owner.Client.GetAsync($"/api/platform/organizations/{owner.OrganizationId}"));
            AssertStatus(HttpStatusCode.Forbidden, await Suspend(owner.Client, owner.OrganizationId));
            AssertStatus(HttpStatusCode.Forbidden, await AssignPlan(owner.Client, owner.OrganizationId, "business", 50));
        }

        [Fact]
        public async Task Platform_admin_flag_is_read_from_the_database_on_every_request() {
            var admin = await _api.CreatePlatformAdminAsync();
            await EnsureOk(await admin.Client.GetAsync("/api/platform/stats"));

            // Retirar el permiso corta el acceso al instante, con el mismo token.
            await factory.WithDbAsync(db => db.Users.Where(u => u.Id == admin.UserId)
                .ExecuteUpdateAsync(x => x.SetProperty(u => u.IsPlatformAdmin, false)));
            AssertStatus(HttpStatusCode.Forbidden, await admin.Client.GetAsync("/api/platform/stats"));

            // Y concederlo en BD da acceso sin token nuevo: el claim del JWT no cuenta.
            var owner = await _api.RegisterOwnerAsync();
            await factory.WithDbAsync(db => db.Users.Where(u => u.Id == owner.UserId)
                .ExecuteUpdateAsync(x => x.SetProperty(u => u.IsPlatformAdmin, true)));
            await EnsureOk(await owner.Client.GetAsync("/api/platform/stats"));
        }

        [Fact]
        public async Task Stats_count_organizations_and_only_billed_revenue() {
            var admin = await _api.CreatePlatformAdminAsync();
            var before = await Body(await admin.Client.GetAsync("/api/platform/stats"));

            var billed = await _api.RegisterOwnerAsync();
            await _api.ChangePlanAsync(billed.OrganizationId, new ChangePlanCommand(
                Plan.StarterCode, BillingPeriod.Monthly, 4, SubscriptionStatus.Active, DateTime.UtcNow.AddMonths(1),
                ExternalCustomerId: "cus_t", ExternalSubscriptionId: "sub_t_" + Guid.NewGuid().ToString("N")));
            var manual = await _api.RegisterOwnerAsync();
            await EnsureOk(await AssignPlan(admin.Client, manual.OrganizationId, "business", 10));

            var after = await Body(await admin.Client.GetAsync("/api/platform/stats"));
            Assert.Equal(before.GetProperty("organizations").GetInt32() + 2, after.GetProperty("organizations").GetInt32());
            // Solo lo cobrado por Stripe: 4 plazas × 1,23 €. La asignación manual no suma ingresos.
            Assert.Equal(before.GetProperty("billedMonthlyRevenue").GetDecimal() + 4.92m,
                after.GetProperty("billedMonthlyRevenue").GetDecimal());
            Assert.Equal(before.GetProperty("billedSubscriptions").GetInt32() + 1, after.GetProperty("billedSubscriptions").GetInt32());
            Assert.Equal(before.GetProperty("manualSubscriptions").GetInt32() + 1, after.GetProperty("manualSubscriptions").GetInt32());
        }

        [Fact]
        public async Task Organizations_can_be_searched_by_name_or_owner_email_and_filtered() {
            var admin = await _api.CreatePlatformAdminAsync();
            var owner = await _api.RegisterOwnerAsync();
            string orgName = "";
            await factory.WithDbAsync(async db => orgName = (await db.Organizations.FirstAsync(o => o.Id == owner.OrganizationId)).Name);

            var byName = await Body(await admin.Client.GetAsync($"/api/platform/organizations?search={Uri.EscapeDataString(orgName)}"));
            var item = Assert.Single(byName.GetProperty("items").EnumerateArray());
            Assert.Equal(owner.OrganizationId, item.GetProperty("id").GetGuid());
            Assert.Equal(owner.Email, item.GetProperty("ownerEmail").GetString());
            Assert.Equal("free", item.GetProperty("planCode").GetString());
            Assert.Equal(1, item.GetProperty("activeUsers").GetInt32());

            var byEmail = await Body(await admin.Client.GetAsync($"/api/platform/organizations?search={Uri.EscapeDataString(owner.Email)}"));
            Assert.Equal(owner.OrganizationId, Assert.Single(byEmail.GetProperty("items").EnumerateArray()).GetProperty("id").GetGuid());

            // Los comodines de LIKE se tratan como texto.
            var wildcard = await Body(await admin.Client.GetAsync("/api/platform/organizations?search=%25%25%25zz"));
            Assert.Equal(0, wildcard.GetProperty("total").GetInt32());

            await EnsureOk(await Suspend(admin.Client, owner.OrganizationId));
            var suspended = await Body(await admin.Client.GetAsync($"/api/platform/organizations?status=suspended&search={Uri.EscapeDataString(orgName)}"));
            Assert.Single(suspended.GetProperty("items").EnumerateArray());
            var active = await Body(await admin.Client.GetAsync($"/api/platform/organizations?status=active&search={Uri.EscapeDataString(orgName)}"));
            Assert.Empty(active.GetProperty("items").EnumerateArray());

            var page = await Body(await admin.Client.GetAsync("/api/platform/organizations?pageSize=1000"));
            Assert.Equal(100, page.GetProperty("pageSize").GetInt32());
            AssertStatus(HttpStatusCode.BadRequest, await admin.Client.GetAsync("/api/platform/organizations?status=raro"));
        }

        [Fact]
        public async Task Organization_detail_shows_members_plan_and_aggregates_only() {
            var admin = await _api.CreatePlatformAdminAsync();
            var owner = await _api.RegisterOwnerAsync();
            await _api.AddMemberAsync(owner, "Manager");

            var res = await admin.Client.GetAsync($"/api/platform/organizations/{owner.OrganizationId}");
            await EnsureOk(res);
            var detail = await Body(res);
            var members = detail.GetProperty("members").EnumerateArray().ToList();
            Assert.Equal(2, members.Count);
            Assert.Equal("Owner", members[0].GetProperty("role").GetString());
            Assert.Equal("free", detail.GetProperty("subscription").GetProperty("plan").GetProperty("code").GetString());
            Assert.Equal(2, detail.GetProperty("subscription").GetProperty("usage").GetProperty("activeUsers").GetInt32());
            Assert.Equal(0, detail.GetProperty("activity").GetProperty("projects").GetInt32());
            Assert.False(detail.TryGetProperty("projects", out _));

            AssertStatus(HttpStatusCode.NotFound, await admin.Client.GetAsync($"/api/platform/organizations/{Guid.NewGuid()}"));
        }

        [Fact]
        public async Task Suspending_an_organization_cuts_access_and_is_audited() {
            var admin = await _api.CreatePlatformAdminAsync();
            var owner = await _api.RegisterOwnerAsync();
            var employee = await _api.AddMemberAsync(owner, "Employee");

            AssertStatus(HttpStatusCode.BadRequest, await Suspend(admin.Client, owner.OrganizationId, reason: ""));
            var res = await Suspend(admin.Client, owner.OrganizationId, "Uso fraudulento detectado");
            await EnsureOk(res);
            var detail = await Body(res);
            Assert.False(detail.GetProperty("organization").GetProperty("isActive").GetBoolean());

            // Las sesiones abiertas dejan de funcionar y no se puede iniciar sesión ni renovar.
            AssertStatus(HttpStatusCode.Unauthorized, await owner.Client.GetAsync("/api/members"));
            AssertStatus(HttpStatusCode.Unauthorized, await employee.Client.GetAsync("/api/projects"));
            AssertStatus(HttpStatusCode.Unauthorized, await _api.Anonymous().PostAsJsonAsync("/api/auth/login", new { email = owner.Email, password = Password }));
            AssertStatus(HttpStatusCode.Unauthorized, await _api.Anonymous().PostAsJsonAsync("/api/auth/refresh", new { refreshToken = owner.RefreshToken }));

            AssertStatus(HttpStatusCode.Conflict, await Suspend(admin.Client, owner.OrganizationId));

            var audit = detail.GetProperty("recentAudit").EnumerateArray().First();
            Assert.Equal(PlatformAuditLog.SuspendOrganization, audit.GetProperty("action").GetString());
            Assert.Equal(admin.Email, audit.GetProperty("actorEmail").GetString());
            Assert.Equal("Uso fraudulento detectado", audit.GetProperty("reason").GetString());

            // Reactivar devuelve el acceso (el refresh token sigue siendo válido).
            await EnsureOk(await admin.Client.PostAsJsonAsync($"/api/platform/organizations/{owner.OrganizationId}/reactivate", new { reason = "Resuelto" }));
            await EnsureOk(await owner.Client.GetAsync("/api/members"));
            await _api.LoginAsync(owner.Email);
            AssertStatus(HttpStatusCode.Conflict,
                await admin.Client.PostAsJsonAsync($"/api/platform/organizations/{owner.OrganizationId}/reactivate", new { reason = (string?)null }));

            var global = await Body(await admin.Client.GetAsync($"/api/platform/audit?organizationId={owner.OrganizationId}"));
            Assert.Equal(2, global.GetProperty("total").GetInt32());
            Assert.All(global.GetProperty("items").EnumerateArray(),
                a => Assert.False(string.IsNullOrEmpty(a.GetProperty("organizationName").GetString())));
        }

        [Fact]
        public async Task Manual_plan_assignment_changes_seats_and_is_audited() {
            var admin = await _api.CreatePlatformAdminAsync();
            var owner = await _api.RegisterOwnerAsync();

            AssertStatus(HttpStatusCode.BadRequest, await AssignPlan(admin.Client, owner.OrganizationId, "starter", 26));
            AssertStatus(HttpStatusCode.BadRequest, await AssignPlan(admin.Client, owner.OrganizationId, "starter", null));
            AssertStatus(HttpStatusCode.BadRequest, await AssignPlan(admin.Client, owner.OrganizationId, "starter", 10, reason: ""));
            AssertStatus(HttpStatusCode.NotFound, await AssignPlan(admin.Client, owner.OrganizationId, "platino", 10));
            AssertStatus(HttpStatusCode.NotFound, await AssignPlan(admin.Client, Guid.NewGuid(), "starter", 10));

            var res = await AssignPlan(admin.Client, owner.OrganizationId, "starter", 10, "Cortesía por migración");
            await EnsureOk(res);
            var audit = (await Body(res)).GetProperty("recentAudit").EnumerateArray().First();
            Assert.Equal(PlatformAuditLog.ChangePlan, audit.GetProperty("action").GetString());
            Assert.Contains("Gratis", audit.GetProperty("summary").GetString());
            Assert.Contains("Starter (10 plazas)", audit.GetProperty("summary").GetString());

            var seats = await Body(await owner.Client.GetAsync("/api/members/seats"));
            Assert.Equal(10, seats.GetProperty("limit").GetInt32());
            Assert.Equal("starter", seats.GetProperty("planCode").GetString());

            AssertStatus(HttpStatusCode.Conflict, await AssignPlan(admin.Client, owner.OrganizationId, "starter", 10));
            await EnsureOk(await AssignPlan(admin.Client, owner.OrganizationId, "free", null, "Fin de la cortesía"));
            Assert.Equal(5, (await Body(await owner.Client.GetAsync("/api/members/seats"))).GetProperty("limit").GetInt32());
        }

        [Fact]
        public async Task Plans_paid_through_stripe_cannot_be_changed_manually() {
            var admin = await _api.CreatePlatformAdminAsync();
            var owner = await _api.RegisterOwnerAsync();
            await _api.ChangePlanAsync(owner.OrganizationId, new ChangePlanCommand(
                Plan.BusinessCode, BillingPeriod.Monthly, 8, SubscriptionStatus.Active, DateTime.UtcNow.AddMonths(1),
                ExternalCustomerId: "cus_x", ExternalSubscriptionId: "sub_x_" + Guid.NewGuid().ToString("N")));

            var res = await AssignPlan(admin.Client, owner.OrganizationId, "free", null);
            AssertStatus(HttpStatusCode.Conflict, res);
            Assert.Contains("Stripe", await MessageOf(res));

            var audit = await Body(await admin.Client.GetAsync($"/api/platform/audit?organizationId={owner.OrganizationId}"));
            Assert.Equal(0, audit.GetProperty("total").GetInt32());
        }
    }
}

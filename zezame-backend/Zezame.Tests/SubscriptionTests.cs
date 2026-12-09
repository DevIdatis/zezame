using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Zezame.Api.Exceptions;
using Zezame.Api.Services;
using Zezame.Domain.Entities;
using Zezame.Tests.Infrastructure;
using static Zezame.Tests.Infrastructure.TestApi;

namespace Zezame.Tests {
    /// <summary>Fase 7: planes, suscripción y límite de plazas según el plan.</summary>
    [Collection(ApiCollection.Name)]
    public class SubscriptionTests(ZezameApiFactory factory) {
        private readonly TestApi _api = new(factory);

        private static ChangePlanCommand Pro(int? seats, SubscriptionStatus status = SubscriptionStatus.Active)
            => new(Plan.ProCode, BillingPeriod.Monthly, seats, status, DateTime.UtcNow.AddMonths(1));

        private static async Task<JsonElement> Seats(Session s) => await Body(await s.Client.GetAsync("/api/members/seats"));

        private static Task<HttpResponseMessage> Invite(Session s, string role = "Employee")
            => s.Client.PostAsJsonAsync("/api/invitations", new { email = UniqueEmail(), role });

        [Fact]
        public async Task New_organization_starts_on_free_plan_with_five_seats() {
            var owner = await _api.RegisterOwnerAsync();

            var res = await owner.Client.GetAsync("/api/billing/subscription");
            await EnsureOk(res);
            var sub = await Body(res);
            Assert.Equal("free", sub.GetProperty("plan").GetProperty("code").GetString());
            Assert.Equal("free", sub.GetProperty("effectivePlan").GetProperty("code").GetString());
            Assert.Equal("Active", sub.GetProperty("status").GetString());
            Assert.Equal(5, sub.GetProperty("usage").GetProperty("limit").GetInt32());
            Assert.Equal(1, sub.GetProperty("usage").GetProperty("activeUsers").GetInt32());
            Assert.True(sub.GetProperty("canManageBilling").GetBoolean());
        }

        [Fact]
        public async Task Plan_catalog_is_public_and_ordered() {
            var res = await _api.Anonymous().GetAsync("/api/billing/plans");
            await EnsureOk(res);
            var plans = (await Body(res)).EnumerateArray().ToList();
            Assert.Equal(new[] { "free", "pro", "business" }, plans.Select(p => p.GetProperty("code").GetString()));
            Assert.True(plans[0].GetProperty("isFree").GetBoolean());
            Assert.True(plans[1].GetProperty("isPerSeat").GetBoolean());
            Assert.Equal(JsonValueKind.Null, plans[2].GetProperty("maxSeats").ValueKind);
        }

        [Fact]
        public async Task Only_admins_and_owner_can_read_the_subscription() {
            var owner = await _api.RegisterOwnerAsync();
            var admin = await _api.AddMemberAsync(owner, "Admin");
            var manager = await _api.AddMemberAsync(owner, "Manager");
            var employee = await _api.AddMemberAsync(owner, "Employee");

            AssertStatus(HttpStatusCode.Forbidden, await manager.Client.GetAsync("/api/billing/subscription"));
            AssertStatus(HttpStatusCode.Forbidden, await employee.Client.GetAsync("/api/billing/subscription"));
            AssertStatus(HttpStatusCode.Unauthorized, await _api.Anonymous().GetAsync("/api/billing/subscription"));

            var res = await admin.Client.GetAsync("/api/billing/subscription");
            await EnsureOk(res);
            Assert.False((await Body(res)).GetProperty("canManageBilling").GetBoolean());
        }

        [Fact]
        public async Task Pro_plan_limit_is_the_number_of_contracted_seats() {
            var owner = await _api.RegisterOwnerAsync();
            await _api.ChangePlanAsync(owner.OrganizationId, Pro(seats: 7));

            for (var i = 0; i < 6; i++) await EnsureOk(await Invite(owner));
            var full = await Invite(owner);
            AssertStatus(HttpStatusCode.Conflict, full);
            Assert.Contains("Pro", await MessageOf(full));

            var seats = await Seats(owner);
            Assert.Equal(7, seats.GetProperty("limit").GetInt32());
            Assert.Equal("pro", seats.GetProperty("planCode").GetString());
            Assert.Equal(0, seats.GetProperty("available").GetInt32());
        }

        [Fact]
        public async Task Business_plan_has_unlimited_seats() {
            var owner = await _api.RegisterOwnerAsync();
            await _api.ChangePlanAsync(owner.OrganizationId,
                new ChangePlanCommand(Plan.BusinessCode, BillingPeriod.Yearly, Seats: 3, CurrentPeriodEnd: DateTime.UtcNow.AddYears(1)));

            for (var i = 0; i < 8; i++) await EnsureOk(await Invite(owner));

            var seats = await Seats(owner);
            Assert.Equal(JsonValueKind.Null, seats.GetProperty("limit").ValueKind);
            Assert.Equal(JsonValueKind.Null, seats.GetProperty("available").ValueKind);
            Assert.Equal(8, seats.GetProperty("pendingInvitations").GetInt32());
        }

        [Fact]
        public async Task Downgrade_keeps_every_user_active_but_blocks_new_seats() {
            var owner = await _api.RegisterOwnerAsync();
            await _api.ChangePlanAsync(owner.OrganizationId, Pro(seats: 10));
            var members = new List<Session>();
            for (var i = 0; i < 6; i++) members.Add(await _api.AddMemberAsync(owner, "Employee"));
            await EnsureOk(await owner.Client.PostAsync($"/api/members/{members[0].UserId}/deactivate", null));

            await _api.ChangePlanAsync(owner.OrganizationId,
                new ChangePlanCommand(Plan.FreeCode, BillingPeriod.Monthly, null));

            var seats = await Seats(owner);
            Assert.Equal(5, seats.GetProperty("limit").GetInt32());
            Assert.Equal(6, seats.GetProperty("activeUsers").GetInt32());
            Assert.True(seats.GetProperty("overLimit").GetBoolean());

            // Nadie pierde el acceso...
            foreach (var m in members.Skip(1)) await EnsureOk(await m.Client.GetAsync("/api/projects"));
            // ...pero no se puede crecer.
            var invite = await Invite(owner);
            AssertStatus(HttpStatusCode.Conflict, invite);
            Assert.Contains("Mejora el plan", await MessageOf(invite));
            AssertStatus(HttpStatusCode.Conflict,
                await owner.Client.PostAsync($"/api/members/{members[0].UserId}/reactivate", null));
        }

        [Fact]
        public async Task Canceled_or_incomplete_paid_plan_falls_back_to_free_rights() {
            var owner = await _api.RegisterOwnerAsync();
            await _api.ChangePlanAsync(owner.OrganizationId, Pro(seats: 20, SubscriptionStatus.Incomplete));

            var sub = await Body(await owner.Client.GetAsync("/api/billing/subscription"));
            Assert.Equal("pro", sub.GetProperty("plan").GetProperty("code").GetString());
            Assert.Equal("free", sub.GetProperty("effectivePlan").GetProperty("code").GetString());
            Assert.Equal(5, sub.GetProperty("usage").GetProperty("limit").GetInt32());

            await _api.ChangePlanAsync(owner.OrganizationId, Pro(seats: 20, SubscriptionStatus.PastDue));
            Assert.Equal(20, (await Seats(owner)).GetProperty("limit").GetInt32());

            await _api.ChangePlanAsync(owner.OrganizationId, Pro(seats: 20, SubscriptionStatus.Canceled));
            Assert.Equal(5, (await Seats(owner)).GetProperty("limit").GetInt32());
        }

        [Fact]
        public async Task Change_plan_validates_plan_and_seats() {
            var owner = await _api.RegisterOwnerAsync();
            await Assert.ThrowsAsync<InvalidOperationException>(() => _api.ChangePlanAsync(owner.OrganizationId, Pro(seats: null)));
            await Assert.ThrowsAsync<InvalidOperationException>(() => _api.ChangePlanAsync(owner.OrganizationId, Pro(seats: 0)));
            await Assert.ThrowsAsync<InvalidOperationException>(() => _api.ChangePlanAsync(owner.OrganizationId, Pro(seats: 101)));
            await Assert.ThrowsAsync<NotFoundException>(() => _api.ChangePlanAsync(owner.OrganizationId,
                new ChangePlanCommand("enterprise-gratis", BillingPeriod.Monthly, 1000)));

            // Ningún intento fallido cambió la suscripción.
            Assert.Equal("free", (await Seats(owner)).GetProperty("planCode").GetString());
        }

        [Fact]
        public async Task Each_organization_only_sees_its_own_plan() {
            var a = await _api.RegisterOwnerAsync();
            var b = await _api.RegisterOwnerAsync();
            await _api.ChangePlanAsync(a.OrganizationId,
                new ChangePlanCommand(Plan.BusinessCode, BillingPeriod.Monthly, null, CurrentPeriodEnd: DateTime.UtcNow.AddMonths(1)));

            Assert.Equal("business", (await Seats(a)).GetProperty("planCode").GetString());
            var subB = await Body(await b.Client.GetAsync("/api/billing/subscription"));
            Assert.Equal("free", subB.GetProperty("plan").GetProperty("code").GetString());
            Assert.Equal(5, subB.GetProperty("usage").GetProperty("limit").GetInt32());
        }

        [Fact]
        public async Task Organization_without_subscription_gets_free_rights() {
            var owner = await _api.RegisterOwnerAsync();
            await factory.WithDbAsync(db => db.Subscriptions.Where(s => s.OrganizationId == owner.OrganizationId)
                .ExecuteUpdateAsync(s => s.SetProperty(x => x.IsDeleted, true)));

            var seats = await Seats(owner);
            Assert.Equal(5, seats.GetProperty("limit").GetInt32());
            Assert.Equal("free", seats.GetProperty("planCode").GetString());
        }
    }
}

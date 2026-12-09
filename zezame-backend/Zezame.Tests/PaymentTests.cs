using System.Net;
using System.Net.Http.Json;
using System.Text;
using Microsoft.EntityFrameworkCore;
using Zezame.Api.Billing;
using Zezame.Domain.Entities;
using Zezame.Tests.Infrastructure;
using static Zezame.Tests.Infrastructure.FakePaymentGateway;
using static Zezame.Tests.Infrastructure.TestApi;

namespace Zezame.Tests {
    /// <summary>Fase 8: contratación con Stripe, portal y sincronización por webhook.</summary>
    [Collection(ApiCollection.Name)]
    public class PaymentTests(ZezameApiFactory factory) {
        private readonly TestApi _api = new(factory);
        private FakePaymentGateway Stripe => factory.Payments;

        private Task<HttpResponseMessage> Webhook(string json, string? signature = null) {
            var req = new HttpRequestMessage(HttpMethod.Post, "/api/billing/webhook") {
                Content = new StringContent(json, Encoding.UTF8, "application/json")
            };
            req.Headers.Add("Stripe-Signature", signature ?? Sign(json, ZezameApiFactory.WebhookSecret));
            return _api.Anonymous().SendAsync(req);
        }

        private async Task SendSubscriptionEvent(Session owner, string type, ExternalSubscription sub)
            => await EnsureOk(await Webhook(EventJson(type, SubscriptionObject(owner.OrganizationId, sub.Id, sub.CustomerId))));

        private async Task<ExternalSubscription> ActivateAsync(Session owner, string product, int seats) {
            var sub = Stripe.Put(owner.OrganizationId, $"sub_{Guid.NewGuid():N}", product, seats);
            await EnsureOk(await Webhook(EventJson("checkout.session.completed",
                SessionObject(owner.OrganizationId, sub.Id, sub.CustomerId))));
            return sub;
        }

        private static async Task<(string plan, int? limit)> PlanOf(Session s) {
            var seats = await Body(await s.Client.GetAsync("/api/members/seats"));
            var limit = seats.GetProperty("limit");
            return (seats.GetProperty("planCode").GetString()!,
                limit.ValueKind == System.Text.Json.JsonValueKind.Null ? null : limit.GetInt32());
        }

        private Task<Subscription> LocalAsync(Guid orgId) {
            Subscription? sub = null;
            return factory.WithDbAsync(async db => sub = await db.Subscriptions.AsNoTracking()
                .FirstAsync(s => s.OrganizationId == orgId)).ContinueWith(_ => sub!);
        }

        [Fact]
        public async Task Checkout_sends_the_owner_to_the_payment_page_without_changing_the_plan() {
            var owner = await _api.RegisterOwnerAsync();

            var res = await owner.Client.PostAsJsonAsync("/api/billing/checkout", new { planCode = "starter", seats = 3 });
            await EnsureOk(res);
            Assert.StartsWith("https://checkout.stripe.test/", (await Body(res)).GetProperty("url").GetString());

            var request = Stripe.Checkouts.Single(c => c.OrganizationId == owner.OrganizationId);
            Assert.Equal(StarterProduct, request.ProductId);
            Assert.Equal(3, request.Seats);
            Assert.Equal(owner.Email, request.CustomerEmail);
            Assert.Contains("/dashboard/billing?checkout=success", request.SuccessUrl);
            // Hasta que el proveedor confirme el pago (webhook), nada cambia.
            Assert.Equal(("free", 5), await PlanOf(owner));
        }

        [Fact]
        public async Task Only_the_owner_can_pay_or_open_the_portal() {
            var owner = await _api.RegisterOwnerAsync();
            var admin = await _api.AddMemberAsync(owner, "Admin");
            var employee = await _api.AddMemberAsync(owner, "Employee");

            foreach (var s in new[] { admin, employee }) {
                AssertStatus(HttpStatusCode.Forbidden,
                    await s.Client.PostAsJsonAsync("/api/billing/checkout", new { planCode = "starter", seats = 5 }));
                AssertStatus(HttpStatusCode.Forbidden, await s.Client.PostAsync("/api/billing/portal", null));
            }
        }

        [Fact]
        public async Task Checkout_validates_plan_and_seats() {
            var owner = await _api.RegisterOwnerAsync();
            await _api.AddMemberAsync(owner, "Employee");

            async Task Rejected(object body, string message) {
                var res = await owner.Client.PostAsJsonAsync("/api/billing/checkout", body);
                AssertStatus(HttpStatusCode.BadRequest, res);
                Assert.Contains(message, await MessageOf(res));
            }
            await Rejected(new { planCode = "free", seats = 1 }, "plan de pago");
            await Rejected(new { planCode = "enterprise", seats = 1 }, "plan de pago");
            await Rejected(new { planCode = "starter", seats = 26 }, "como máximo 25");
            await Rejected(new { planCode = "starter", seats = 1 }, "al menos 2");
            Assert.DoesNotContain(Stripe.Checkouts, c => c.OrganizationId == owner.OrganizationId);
        }

        [Fact]
        public async Task Webhook_with_invalid_signature_changes_nothing() {
            var owner = await _api.RegisterOwnerAsync();
            var sub = Stripe.Put(owner.OrganizationId, $"sub_{Guid.NewGuid():N}", BusinessProduct, 50);
            var json = EventJson("checkout.session.completed", SessionObject(owner.OrganizationId, sub.Id, sub.CustomerId));

            AssertStatus(HttpStatusCode.BadRequest, await Webhook(json, Sign(json, "whsec_otro_secreto")));
            AssertStatus(HttpStatusCode.BadRequest, await Webhook(json, "t=1,v1=deadbeef"));
            // Contenido alterado tras firmar.
            AssertStatus(HttpStatusCode.BadRequest, await Webhook(json.Replace("checkout", "checkoux"), Sign(json, ZezameApiFactory.WebhookSecret)));

            Assert.Equal(("free", 5), await PlanOf(owner));
        }

        [Fact]
        public async Task Completed_checkout_activates_the_plan_read_from_the_provider() {
            var owner = await _api.RegisterOwnerAsync();
            var sub = await ActivateAsync(owner, StarterProduct, 8);

            Assert.Equal(("starter", 8), await PlanOf(owner));
            var local = await LocalAsync(owner.OrganizationId);
            Assert.Equal(SubscriptionStatus.Active, local.Status);
            Assert.Equal(sub.Id, local.ExternalSubscriptionId);
            Assert.Equal(sub.CustomerId, local.ExternalCustomerId);
            Assert.NotNull(local.CurrentPeriodEnd);

            // Ya hay una suscripción de pago: no se puede abrir otro checkout, sí el portal.
            AssertStatus(HttpStatusCode.Conflict,
                await owner.Client.PostAsJsonAsync("/api/billing/checkout", new { planCode = "business", seats = 10 }));
            var portal = await owner.Client.PostAsync("/api/billing/portal", null);
            await EnsureOk(portal);
            Assert.Contains(sub.CustomerId, (await Body(portal)).GetProperty("url").GetString());
        }

        [Fact]
        public async Task Portal_requires_a_billing_customer() {
            var owner = await _api.RegisterOwnerAsync();
            AssertStatus(HttpStatusCode.Conflict, await owner.Client.PostAsync("/api/billing/portal", null));
        }

        [Fact]
        public async Task Changes_made_in_the_portal_are_synced() {
            var owner = await _api.RegisterOwnerAsync();
            var sub = await ActivateAsync(owner, StarterProduct, 5);

            // Más plazas (por encima del máximo del catálogo: lo cobrado manda).
            sub = Stripe.Put(owner.OrganizationId, sub.Id, StarterProduct, 30, customerId: sub.CustomerId);
            await SendSubscriptionEvent(owner, "customer.subscription.updated", sub);
            Assert.Equal(("starter", 30), await PlanOf(owner));

            // Cambio a Business.
            sub = Stripe.Put(owner.OrganizationId, sub.Id, BusinessProduct, 40, customerId: sub.CustomerId);
            await SendSubscriptionEvent(owner, "customer.subscription.updated", sub);
            Assert.Equal(("business", 40), await PlanOf(owner));

            // Cancelación programada: sigue en vigor hasta fin de periodo.
            sub = Stripe.Put(owner.OrganizationId, sub.Id, BusinessProduct, 40, cancelAtPeriodEnd: true, customerId: sub.CustomerId);
            await SendSubscriptionEvent(owner, "customer.subscription.updated", sub);
            Assert.True((await LocalAsync(owner.OrganizationId)).CancelAtPeriodEnd);
            Assert.Equal(("business", 40), await PlanOf(owner));

            // Cancelada: vuelve a Gratis, conserva el cliente para volver a contratar.
            sub = Stripe.Put(owner.OrganizationId, sub.Id, BusinessProduct, 40, "canceled", customerId: sub.CustomerId);
            await SendSubscriptionEvent(owner, "customer.subscription.deleted", sub);
            Assert.Equal(("free", 5), await PlanOf(owner));
            var local = await LocalAsync(owner.OrganizationId);
            Assert.Null(local.ExternalSubscriptionId);
            Assert.Equal(sub.CustomerId, local.ExternalCustomerId);
        }

        [Fact]
        public async Task Payment_problems_follow_the_provider_status() {
            var owner = await _api.RegisterOwnerAsync();
            var sub = await ActivateAsync(owner, StarterProduct, 10);

            sub = Stripe.Put(owner.OrganizationId, sub.Id, StarterProduct, 10, "past_due", customerId: sub.CustomerId);
            await SendSubscriptionEvent(owner, "customer.subscription.updated", sub);
            Assert.Equal(("starter", 10), await PlanOf(owner)); // periodo de gracia

            sub = Stripe.Put(owner.OrganizationId, sub.Id, StarterProduct, 10, "unpaid", customerId: sub.CustomerId);
            await SendSubscriptionEvent(owner, "customer.subscription.updated", sub);
            Assert.Equal(("free", 5), await PlanOf(owner)); // impagada: derechos de Gratis
            Assert.Equal(SubscriptionStatus.Incomplete, (await LocalAsync(owner.OrganizationId)).Status);
        }

        [Fact]
        public async Task Repeated_and_stale_events_do_not_corrupt_the_subscription() {
            var owner = await _api.RegisterOwnerAsync();
            var old = await ActivateAsync(owner, StarterProduct, 5);
            old = Stripe.Put(owner.OrganizationId, old.Id, StarterProduct, 5, "canceled", customerId: old.CustomerId);
            await SendSubscriptionEvent(owner, "customer.subscription.deleted", old);

            var current = await ActivateAsync(owner, BusinessProduct, 12);
            // El mismo evento dos veces deja el mismo estado.
            await SendSubscriptionEvent(owner, "customer.subscription.updated", current);
            await SendSubscriptionEvent(owner, "customer.subscription.updated", current);
            // Un evento tardío de la suscripción antigua (cancelada) no pisa la vigente.
            await SendSubscriptionEvent(owner, "customer.subscription.deleted", old);

            Assert.Equal(("business", 12), await PlanOf(owner));
            Assert.Equal(current.Id, (await LocalAsync(owner.OrganizationId)).ExternalSubscriptionId);
        }

        [Fact]
        public async Task Webhook_only_affects_the_organization_of_the_subscription() {
            var a = await _api.RegisterOwnerAsync();
            var b = await _api.RegisterOwnerAsync();
            await ActivateAsync(a, BusinessProduct, 20);

            Assert.Equal(("business", 20), await PlanOf(a));
            Assert.Equal(("free", 5), await PlanOf(b));
        }

        [Fact]
        public async Task Unknown_events_and_subscriptions_are_acknowledged_without_changes() {
            var owner = await _api.RegisterOwnerAsync();
            await EnsureOk(await Webhook(EventJson("invoice.created", new Dictionary<string, object> { ["id"] = "in_1", ["object"] = "invoice" })));
            await EnsureOk(await Webhook(EventJson("customer.subscription.updated",
                SubscriptionObject(owner.OrganizationId, "sub_que_no_existe", "cus_x"))));
            Assert.Equal(("free", 5), await PlanOf(owner));
        }
    }
}

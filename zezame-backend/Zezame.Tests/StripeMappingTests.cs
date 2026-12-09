using Stripe;
using Zezame.Api.Billing;

namespace Zezame.Tests {
    /// <summary>Traducción del modelo de Stripe (sin red ni base de datos).</summary>
    public class StripeMappingTests {
        private static readonly DateTime PeriodEnd = new(2027, 1, 9, 12, 0, 0, DateTimeKind.Utc);

        private static Subscription Sub(bool cancelAtPeriodEnd = false, DateTime? cancelAt = null) => new() {
            Id = "sub_1",
            CustomerId = "cus_1",
            Status = "active",
            CancelAtPeriodEnd = cancelAtPeriodEnd,
            CancelAt = cancelAt,
            Metadata = new Dictionary<string, string> { ["organization_id"] = "3f2504e0-4f89-11d3-9a0c-0305e82c3301" },
            Items = new StripeList<SubscriptionItem> {
                Data = [new SubscriptionItem {
                    Quantity = 3,
                    Price = new Price { ProductId = "prod_x" },
                    CurrentPeriodStart = PeriodEnd.AddMonths(-1),
                    CurrentPeriodEnd = PeriodEnd,
                }]
            },
        };

        [Fact]
        public void Maps_product_quantity_period_and_organization() {
            var s = StripePaymentGateway.FromStripe(Sub());
            Assert.Equal("prod_x", s.ProductId);
            Assert.Equal(3, s.Quantity);
            Assert.Equal(PeriodEnd, s.CurrentPeriodEnd);
            Assert.Equal(Guid.Parse("3f2504e0-4f89-11d3-9a0c-0305e82c3301"), s.OrganizationId);
            Assert.False(s.CancelAtPeriodEnd);
        }

        [Fact]
        public void Cancellation_from_the_portal_with_cancel_at_counts_as_scheduled() {
            // Versiones recientes de la API: el portal fija cancel_at y deja cancel_at_period_end = false.
            var s = StripePaymentGateway.FromStripe(Sub(cancelAt: PeriodEnd));
            Assert.True(s.CancelAtPeriodEnd);
            Assert.Equal(PeriodEnd, s.CurrentPeriodEnd);
        }

        [Fact]
        public void Earlier_cancel_at_is_the_end_of_access() {
            var early = PeriodEnd.AddDays(-10);
            var s = StripePaymentGateway.FromStripe(Sub(cancelAt: early));
            Assert.Equal(early, s.CurrentPeriodEnd);
        }

        [Fact]
        public void Legacy_cancel_at_period_end_flag_is_still_honoured() {
            Assert.True(StripePaymentGateway.FromStripe(Sub(cancelAtPeriodEnd: true)).CancelAtPeriodEnd);
        }
    }
}

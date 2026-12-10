using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.Extensions.DependencyInjection;
using Zezame.Api.Services;
using Zezame.Tests.Infrastructure;
using static Zezame.Tests.Infrastructure.TestApi;

namespace Zezame.Tests {
    /// <summary>
    /// BL-38 (FB-02): cumpleaños opcional (día y mes, sin año) con consentimiento; solo lo ve
    /// la propia organización y el día se avisa en la campana (nunca por email).
    /// </summary>
    [Collection(ApiCollection.Name)]
    public class BirthdayTests(ZezameApiFactory factory) {
        private readonly TestApi _api = new(factory);

        private static Task<HttpResponseMessage> SetAsync(Session who, int month, int day, bool consent = true)
            => who.Client.PutAsJsonAsync("/api/users/me/birthday", new { month, day, consent });

        private static async Task<List<JsonElement>> UpcomingAsync(Session who)
            => (await Body(await who.Client.GetAsync("/api/birthdays/upcoming"))).EnumerateArray().ToList();

        private async Task GreetAsync(DateTime nowUtc) {
            using var scope = factory.Services.CreateScope();
            await scope.ServiceProvider.GetRequiredService<BirthdayGreetingService>().GreetAsync(nowUtc);
        }

        private static async Task<List<string>> TitlesAsync(Session who)
            => (await Body(await who.Client.GetAsync("/api/notifications"))).EnumerateArray()
                .Select(n => n.GetProperty("title").GetString()!).ToList();

        [Fact]
        public async Task Is_optional_needs_consent_and_can_be_removed() {
            var owner = await _api.RegisterOwnerAsync();
            var empty = await Body(await owner.Client.GetAsync("/api/users/me/birthday"));
            Assert.Equal(JsonValueKind.Null, empty.GetProperty("month").ValueKind);

            AssertStatus(HttpStatusCode.BadRequest, await SetAsync(owner, 3, 7, consent: false));
            AssertStatus(HttpStatusCode.BadRequest, await SetAsync(owner, 4, 31));
            AssertStatus(HttpStatusCode.BadRequest, await SetAsync(owner, 13, 1));
            await EnsureOk(await SetAsync(owner, 2, 29));

            var saved = await Body(await owner.Client.GetAsync("/api/users/me/birthday"));
            Assert.Equal(2, saved.GetProperty("month").GetInt32());
            Assert.Equal(29, saved.GetProperty("day").GetInt32());
            Assert.NotEqual(JsonValueKind.Null, saved.GetProperty("consentAt").ValueKind);

            AssertStatus(HttpStatusCode.NoContent, await owner.Client.DeleteAsync("/api/users/me/birthday"));
            var removed = await Body(await owner.Client.GetAsync("/api/users/me/birthday"));
            Assert.Equal(JsonValueKind.Null, removed.GetProperty("day").ValueKind);
            Assert.Equal(JsonValueKind.Null, removed.GetProperty("consentAt").ValueKind);
        }

        [Fact]
        public async Task Upcoming_lists_only_my_organization() {
            var owner = await _api.RegisterOwnerAsync();
            var employee = await _api.AddMemberAsync(owner, "Employee");
            var stranger = await _api.RegisterOwnerAsync();
            var today = DateTime.UtcNow.Date;
            var inThree = today.AddDays(3);

            await EnsureOk(await SetAsync(employee, today.Month, today.Day));
            await EnsureOk(await SetAsync(owner, inThree.Month, inThree.Day));
            await EnsureOk(await SetAsync(stranger, today.Month, today.Day));

            var list = await UpcomingAsync(employee);
            Assert.Equal(2, list.Count);
            Assert.Equal(employee.UserId, list[0].GetProperty("userId").GetGuid());
            Assert.Equal(0, list[0].GetProperty("daysUntil").GetInt32());
            Assert.True(list[0].GetProperty("isMe").GetBoolean());
            Assert.Equal(3, list[1].GetProperty("daysUntil").GetInt32());
            Assert.DoesNotContain(list, b => b.GetProperty("userId").GetGuid() == stranger.UserId);

            var strangerList = await UpcomingAsync(stranger);
            Assert.Equal(stranger.UserId, Assert.Single(strangerList).GetProperty("userId").GetGuid());
        }

        [Fact]
        public async Task Greets_the_person_and_their_team_once_from_eight_in_the_bell_only() {
            var owner = await _api.RegisterOwnerAsync();
            var employee = await _api.AddMemberAsync(owner, "Employee");
            var stranger = await _api.RegisterOwnerAsync();
            await EnsureOk(await SetAsync(owner, 2, 29));
            var mailsBefore = factory.Emails.To(employee.Email).Count();

            // 28/02 de un año no bisiesto (UTC): antes de las 8 no; después, sí, una sola vez.
            await GreetAsync(new DateTime(2026, 2, 28, 7, 30, 0, DateTimeKind.Utc));
            Assert.DoesNotContain(await TitlesAsync(owner), t => t.StartsWith("¡Feliz cumpleaños"));

            await GreetAsync(new DateTime(2026, 2, 28, 9, 0, 0, DateTimeKind.Utc));
            await GreetAsync(new DateTime(2026, 2, 28, 10, 0, 0, DateTimeKind.Utc));

            Assert.Single(await TitlesAsync(owner), BirthdayGreetingService.SelfTitle("Olivia"));
            Assert.Single(await TitlesAsync(employee), BirthdayGreetingService.TeamTitle("Olivia Owner"));
            Assert.DoesNotContain(await TitlesAsync(stranger), t => t.Contains("cumpleaños"));
            Assert.Equal(mailsBefore, factory.Emails.To(employee.Email).Count());
        }

        [Theory]
        [InlineData(2026, 2, 28, 2, 29, 0)]   // 29/02 se celebra el 28 en años no bisiestos
        [InlineData(2028, 2, 28, 2, 29, 1)]   // y el 29 en los bisiestos
        [InlineData(2026, 12, 30, 1, 2, 3)]   // cambio de año
        [InlineData(2026, 3, 8, 3, 7, 364)]   // ya pasó: el año que viene
        public void Days_until_handles_leap_years_and_year_end(int y, int m, int d, int bm, int bd, int expected)
            => Assert.Equal(expected, BirthdayService.DaysUntil(new DateOnly(y, m, d), bm, bd));
    }
}

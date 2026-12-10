using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Zezame.Api.Services;
using Zezame.Tests.Infrastructure;
using static Zezame.Tests.Infrastructure.TestApi;

namespace Zezame.Tests {
    /// <summary>
    /// BL-31 (MA-14): tras 10 h con el mismo registro abierto se avisa una sola vez (notificación
    /// y email); no se avisa antes, ni con el temporizador parado, ni a personas dadas de baja.
    /// </summary>
    [Collection(ApiCollection.Name)]
    public class ForgottenTimerTests(ZezameApiFactory factory) {
        private readonly TestApi _api = new(factory);

        private async Task<int> RemindAsync() {
            using var scope = factory.Services.CreateScope();
            return await scope.ServiceProvider.GetRequiredService<ForgottenTimerService>().RemindAsync(DateTime.UtcNow);
        }

        /// <summary>Retrasa el inicio del registro abierto de la persona.</summary>
        private Task BackdateOpenEntryAsync(Guid userId, TimeSpan ago)
            => factory.WithDbAsync(async db => {
                var entry = await db.TimeEntries.IgnoreQueryFilters().SingleAsync(e => e.UserId == userId && e.EndTime == null);
                entry.StartTime = DateTime.UtcNow - ago;
                await db.SaveChangesAsync();
            });

        private static async Task<List<JsonElement>> Reminders(Session who) {
            var list = await Body(await who.Client.GetAsync("/api/notifications"));
            return list.EnumerateArray().Where(n => n.GetProperty("title").GetString() == ForgottenTimerService.Title).ToList();
        }

        private List<Zezame.Api.Email.OutgoingEmail> Mails(Session who)
            => factory.Emails.To(who.Email).Where(m => m.Subject.StartsWith("¿Sigues trabajando?")).ToList();

        private static async Task StartAsync(Session who)
            => await EnsureOk(await who.Client.PostAsJsonAsync("/api/timeEntries/start", new { description = "Atención" }));

        [Fact]
        public async Task Warns_once_after_ten_hours_with_notification_and_email() {
            var owner = await _api.RegisterOwnerAsync();
            var employee = await _api.AddMemberAsync(owner, "Employee");
            await StartAsync(employee);

            // A las 9 h todavía no.
            await BackdateOpenEntryAsync(employee.UserId, TimeSpan.FromHours(9));
            await RemindAsync();
            Assert.Empty(await Reminders(employee));

            await BackdateOpenEntryAsync(employee.UserId, TimeSpan.FromHours(10).Add(TimeSpan.FromMinutes(5)));
            await RemindAsync();
            var note = Assert.Single(await Reminders(employee));
            Assert.Contains("Llevas 10 h 05 min con el temporizador en marcha", note.GetProperty("message").GetString());
            var mail = Assert.Single(Mails(employee));
            Assert.Contains("Llevas 10 h 05 min", mail.Subject);
            Assert.Contains("/dashboard", mail.TextBody);

            // Las siguientes pasadas no repiten el aviso del mismo registro.
            await RemindAsync();
            Assert.Single(await Reminders(employee));
            Assert.Single(Mails(employee));
            // Tampoco si la persona borró la notificación.
            await EnsureOk(await employee.Client.DeleteAsync($"/api/notifications/{note.GetProperty("id").GetGuid()}"));
            await RemindAsync();
            Assert.Single(Mails(employee));
        }

        [Fact]
        public async Task A_forgotten_pause_is_also_reported_and_a_new_session_can_warn_again() {
            var owner = await _api.RegisterOwnerAsync();
            await StartAsync(owner);
            await EnsureOk(await owner.Client.PostAsync("/api/timeEntries/pause", null));
            await BackdateOpenEntryAsync(owner.UserId, TimeSpan.FromHours(12));
            await RemindAsync();
            Assert.Contains("en pausa", Assert.Single(await Reminders(owner)).GetProperty("message").GetString());

            // Reanuda (registro nuevo) y vuelve a olvidarlo: nuevo aviso.
            await EnsureOk(await owner.Client.PostAsync("/api/timeEntries/resume", null));
            await BackdateOpenEntryAsync(owner.UserId, TimeSpan.FromHours(11));
            // El aviso anterior se creó «después» del nuevo inicio retrasado: se mueve atrás para simularlo.
            await factory.WithDbAsync(async db => {
                foreach (var n in db.Notifications.IgnoreQueryFilters().Where(n => n.UserId == owner.UserId && n.Title == ForgottenTimerService.Title))
                    n.CreatedAt = DateTime.UtcNow.AddHours(-12);
                await db.SaveChangesAsync();
            });
            await RemindAsync();
            Assert.Equal(2, (await Reminders(owner)).Count);
        }

        [Fact]
        public async Task No_warning_when_stopped_or_for_removed_people() {
            var owner = await _api.RegisterOwnerAsync();
            var stopped = await _api.AddMemberAsync(owner, "Employee");
            var removed = await _api.AddMemberAsync(owner, "Employee");
            await StartAsync(stopped);
            await StartAsync(removed);
            await BackdateOpenEntryAsync(stopped.UserId, TimeSpan.FromHours(11));
            await BackdateOpenEntryAsync(removed.UserId, TimeSpan.FromHours(11));

            var openId = Guid.Empty;
            await factory.WithDbAsync(async db => openId = (await db.TimeEntries.IgnoreQueryFilters()
                .SingleAsync(e => e.UserId == stopped.UserId && e.EndTime == null)).Id);
            await EnsureOk(await stopped.Client.PatchAsJsonAsync("/api/timeEntries/stop", new { id = openId }));
            await EnsureOk(await owner.Client.DeleteAsync($"/api/members/{removed.UserId}"));

            await RemindAsync();
            Assert.Empty(await Reminders(stopped));
            Assert.Empty(Mails(stopped));
            Assert.Empty(Mails(removed));
        }

        [Fact]
        public async Task The_threshold_is_exposed_to_the_app() {
            var owner = await _api.RegisterOwnerAsync();
            var settings = await Body(await owner.Client.GetAsync("/api/timeEntries/reminders"));
            Assert.Equal(10, settings.GetProperty("forgottenTimerHours").GetDouble());
        }

        [Theory]
        [InlineData(605, "10 h 05 min")]
        [InlineData(59, "0 h 59 min")]
        [InlineData(3 * 24 * 60 + 125, "3 días y 2 h")]
        public void Duration_is_readable(int minutes, string expected)
            => Assert.Equal(expected, ForgottenTimerService.Duration(TimeSpan.FromMinutes(minutes)));
    }
}

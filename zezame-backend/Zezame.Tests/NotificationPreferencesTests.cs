using System.Net;
using System.Net.Http.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Zezame.Api.Security;
using Zezame.Api.Services;
using Zezame.Tests.Infrastructure;
using static Zezame.Tests.Infrastructure.TestApi;

namespace Zezame.Tests {
    /// <summary>
    /// BL-35 (MA-18): qué avisos llegan también por email, guardado en la cuenta (no en el
    /// navegador). En la campana se ven siempre todos; los de seguridad van siempre por email.
    /// </summary>
    [Collection(ApiCollection.Name)]
    public class NotificationPreferencesTests(ZezameApiFactory factory) {
        private readonly TestApi _api = new(factory);
        private const string Path = "/api/users/me/notification-preferences";

        private List<Zezame.Api.Email.OutgoingEmail> Mails(Session who, string subject)
            => factory.Emails.To(who.Email).Where(m => m.Subject == subject).ToList();

        private static async Task<List<string>> BellTitles(Session who)
            => (await Body(await who.Client.GetAsync("/api/notifications"))).EnumerateArray()
                .Select(n => n.GetProperty("title").GetString()!).ToList();

        [Fact]
        public async Task Defaults_are_timer_and_corrections_and_changes_are_saved_in_the_account() {
            var owner = await _api.RegisterOwnerAsync();
            var prefs = await Body(await owner.Client.GetAsync(Path));
            Assert.True(prefs.GetProperty("timer").GetBoolean());
            Assert.True(prefs.GetProperty("corrections").GetBoolean());
            Assert.False(prefs.GetProperty("tasks").GetBoolean());
            Assert.False(prefs.GetProperty("team").GetBoolean());

            await EnsureOk(await owner.Client.PutAsJsonAsync(Path, new { timer = false, corrections = true, tasks = true, team = false }));
            // Desde otro dispositivo (otra sesión) se ve lo mismo.
            var again = await Body(await (await _api.LoginAsync(owner.Email)).Client.GetAsync(Path));
            Assert.False(again.GetProperty("timer").GetBoolean());
            Assert.True(again.GetProperty("tasks").GetBoolean());

            AssertStatus(HttpStatusCode.Unauthorized, await _api.Anonymous().GetAsync(Path));
        }

        [Fact]
        public async Task A_category_is_emailed_only_when_the_person_turned_it_on_but_always_shows_in_the_bell() {
            var owner = await _api.RegisterOwnerAsync();
            var employee = await _api.AddMemberAsync(owner, "Employee");
            const string subject = "Tu rol ha cambiado";

            // «Equipo» viene desactivado: aviso en la campana, sin email.
            await EnsureOk(await owner.Client.PutAsJsonAsync($"/api/members/{employee.UserId}/role", new { role = "Manager" }));
            Assert.Contains(subject, await BellTitles(employee));
            Assert.Empty(Mails(employee, subject));

            await EnsureOk(await employee.Client.PutAsJsonAsync(Path, new { timer = true, corrections = true, tasks = false, team = true }));
            await EnsureOk(await owner.Client.PutAsJsonAsync($"/api/members/{employee.UserId}/role", new { role = "Employee" }));
            var mail = Assert.Single(Mails(employee, subject));
            Assert.Contains("Empleado", mail.TextBody);
            Assert.Contains("Ajustes › Notificaciones", mail.HtmlBody);
        }

        [Fact]
        public async Task Security_notices_are_always_emailed() {
            var owner = await _api.RegisterOwnerAsync();
            await EnsureOk(await owner.Client.PutAsJsonAsync(Path, new { timer = false, corrections = false, tasks = false, team = false }));

            var setup = await Body(await owner.Client.PostAsJsonAsync("/api/users/me/two-factor/setup", new { password = Password }));
            var secret = Base32.Decode(setup.GetProperty("manualKey").GetString()!);
            await EnsureOk(await owner.Client.PostAsJsonAsync("/api/users/me/two-factor/enable",
                new { code = Totp.Code(secret, Totp.StepAt(DateTime.UtcNow)) }));

            var mail = Assert.Single(Mails(owner, "Verificación en dos pasos activada"));
            Assert.Contains("aviso de seguridad", mail.TextBody);
            Assert.DoesNotContain("Ajustes › Notificaciones", mail.HtmlBody);
        }

        [Fact]
        public async Task The_forgotten_timer_email_follows_the_preference_and_the_bell_still_warns() {
            var owner = await _api.RegisterOwnerAsync();
            await EnsureOk(await owner.Client.PutAsJsonAsync(Path, new { timer = false, corrections = true, tasks = false, team = false }));
            await EnsureOk(await owner.Client.PostAsJsonAsync("/api/timeEntries/start", new { description = "Guardia" }));
            await factory.WithDbAsync(async db => {
                var entry = await db.TimeEntries.IgnoreQueryFilters().SingleAsync(e => e.UserId == owner.UserId && e.EndTime == null);
                entry.StartTime = DateTime.UtcNow.AddHours(-11);
                await db.SaveChangesAsync();
            });

            using (var scope = factory.Services.CreateScope())
                Assert.Equal(1, await scope.ServiceProvider.GetRequiredService<ForgottenTimerService>().RemindAsync(DateTime.UtcNow));

            Assert.Contains(ForgottenTimerService.Title, await BellTitles(owner));
            Assert.DoesNotContain(factory.Emails.To(owner.Email), m => m.Subject.StartsWith("¿Sigues trabajando?"));
        }
    }
}

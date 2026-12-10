using System.Net;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Zezame.Api.Security;
using Zezame.Tests.Infrastructure;
using static Zezame.Tests.Infrastructure.TestApi;

namespace Zezame.Tests {
    /// <summary>
    /// BL-32 (MA-10): verificación en dos pasos con TOTP. Activación en dos pasos con contraseña
    /// y primer código; login con reto; códigos de recuperación de un solo uso; bloqueo por
    /// intentos; sin reutilizar códigos; desactivación; reseteo por un administrador.
    /// </summary>
    [Collection(ApiCollection.Name)]
    public class TwoFactorTests(ZezameApiFactory factory) {
        private readonly TestApi _api = new(factory);

        private sealed record Enabled(byte[] Secret, long Step, List<string> RecoveryCodes);

        private static string CodeAt(byte[] secret, int offset = 0) => Totp.Code(secret, Totp.StepAt(DateTime.UtcNow) + offset);

        /// <summary>Activa la verificación para la sesión; el código usado es el del paso actual.</summary>
        private static async Task<Enabled> EnableAsync(Session who) {
            var setup = await Body(await who.Client.PostAsJsonAsync("/api/users/me/two-factor/setup", new { password = Password }));
            var secret = Base32.Decode(setup.GetProperty("manualKey").GetString()!);
            var step = Totp.StepAt(DateTime.UtcNow);
            var codes = await Body(await who.Client.PostAsJsonAsync("/api/users/me/two-factor/enable", new { code = Totp.Code(secret, step) }));
            return new Enabled(secret, step, codes.GetProperty("codes").EnumerateArray().Select(c => c.GetString()!).ToList());
        }

        private async Task<HttpResponseMessage> PasswordStepAsync(string email)
            => await _api.Anonymous().PostAsJsonAsync("/api/auth/login", new { email, password = Password });

        private async Task<string> ChallengeAsync(string email) {
            var res = await PasswordStepAsync(email);
            AssertStatus(HttpStatusCode.OK, res);
            var body = await Body(res);
            Assert.True(body.GetProperty("twoFactorRequired").GetBoolean());
            Assert.False(body.TryGetProperty("token", out _));
            Assert.Null(RefreshCookie(res)); // sin sesión hasta el segundo paso
            return body.GetProperty("challenge").GetString()!;
        }

        private Task<HttpResponseMessage> CodeStepAsync(string challenge, string code)
            => _api.Anonymous().PostAsJsonAsync("/api/auth/login/2fa", new { challenge, code });

        [Fact]
        public void Totp_matches_the_rfc_6238_vectors_and_base32_round_trips() {
            var secret = Encoding.ASCII.GetBytes("12345678901234567890");
            Assert.Equal("287082", Totp.Code(secret, Totp.StepAt(DateTimeOffset.FromUnixTimeSeconds(59).UtcDateTime)));
            Assert.Equal("081804", Totp.Code(secret, Totp.StepAt(DateTimeOffset.FromUnixTimeSeconds(1111111109).UtcDateTime)));
            Assert.Equal("GEZDGNBVGY3TQOJQGEZDGNBVGY3TQOJQ", Base32.Encode(secret));
            Assert.Equal(secret, Base32.Decode("gezd gnbv gy3t qojq gezd gnbv gy3t qojq"));
        }

        [Fact]
        public async Task Activation_needs_password_and_a_valid_first_code_and_the_secret_is_encrypted() {
            var owner = await _api.RegisterOwnerAsync();
            Assert.False((await Body(await owner.Client.GetAsync("/api/users/me/two-factor"))).GetProperty("enabled").GetBoolean());

            AssertStatus(HttpStatusCode.BadRequest,
                await owner.Client.PostAsJsonAsync("/api/users/me/two-factor/setup", new { password = "otra" }));
            var setup = await Body(await owner.Client.PostAsJsonAsync("/api/users/me/two-factor/setup", new { password = Password }));
            var key = setup.GetProperty("manualKey").GetString()!;
            Assert.Matches(@"^([A-Z2-7]{4} ){7}[A-Z2-7]{4}$", key);
            Assert.StartsWith("otpauth://totp/Zezame:", setup.GetProperty("otpAuthUri").GetString());
            Assert.Contains("issuer=Zezame", setup.GetProperty("otpAuthUri").GetString());

            var res = await owner.Client.PostAsJsonAsync("/api/users/me/two-factor/enable", new { code = "000000" });
            AssertStatus(HttpStatusCode.BadRequest, res);
            Assert.Contains("código no es correcto", await MessageOf(res));
            var secret = Base32.Decode(key);
            var codes = await Body(await owner.Client.PostAsJsonAsync("/api/users/me/two-factor/enable", new { code = CodeAt(secret) }));
            Assert.Equal(10, codes.GetProperty("codes").GetArrayLength());

            var status = await Body(await owner.Client.GetAsync("/api/users/me/two-factor"));
            Assert.True(status.GetProperty("enabled").GetBoolean());
            Assert.Equal(10, status.GetProperty("recoveryCodesLeft").GetInt32());

            await factory.WithDbAsync(async db => {
                var user = await db.Users.IgnoreQueryFilters().SingleAsync(u => u.Id == owner.UserId);
                Assert.StartsWith("v1:", user.TwoFactorSecret);
                Assert.DoesNotContain(key.Replace(" ", ""), user.TwoFactorSecret);
                Assert.Null(user.TwoFactorPendingSecret);
                Assert.DoesNotContain(codes.GetProperty("codes")[0].GetString(), user.TwoFactorRecoveryCodes);
            });
            var notes = (await Body(await owner.Client.GetAsync("/api/notifications"))).GetRawText();
            Assert.Contains("Verificación en dos pasos activada", notes);
        }

        [Fact]
        public async Task Login_asks_for_the_code_rejects_reuse_and_the_challenge_is_single_use() {
            var owner = await _api.RegisterOwnerAsync();
            var enabled = await EnableAsync(owner);

            var challenge = await ChallengeAsync(owner.Email);
            AssertStatus(HttpStatusCode.Unauthorized, await CodeStepAsync(challenge, "123456"));
            // El código con el que se activó ya no sirve (no se reutilizan).
            AssertStatus(HttpStatusCode.Unauthorized, await CodeStepAsync(challenge, Totp.Code(enabled.Secret, enabled.Step)));

            var ok = await CodeStepAsync(challenge, Totp.Code(enabled.Secret, enabled.Step + 1));
            AssertStatus(HttpStatusCode.OK, ok);
            Assert.False(string.IsNullOrEmpty((await Body(ok)).GetProperty("token").GetString()));
            Assert.NotNull(RefreshCookie(ok));
            // El reto ya está usado.
            AssertStatus(HttpStatusCode.Unauthorized, await CodeStepAsync(challenge, Totp.Code(enabled.Secret, enabled.Step + 1)));
            AssertStatus(HttpStatusCode.Unauthorized, await CodeStepAsync("no-existe", "123456"));
        }

        [Fact]
        public async Task Recovery_codes_work_once_and_warn() {
            var owner = await _api.RegisterOwnerAsync();
            var enabled = await EnableAsync(owner);
            var code = enabled.RecoveryCodes[3];

            AssertStatus(HttpStatusCode.OK, await CodeStepAsync(await ChallengeAsync(owner.Email), code.ToUpperInvariant()));
            AssertStatus(HttpStatusCode.Unauthorized, await CodeStepAsync(await ChallengeAsync(owner.Email), code));
            Assert.Equal(9, (await Body(await owner.Client.GetAsync("/api/users/me/two-factor"))).GetProperty("recoveryCodesLeft").GetInt32());
            Assert.Contains("Te quedan 9", (await Body(await owner.Client.GetAsync("/api/notifications"))).GetRawText());
        }

        [Fact]
        public async Task Wrong_codes_lock_the_account_even_with_a_new_password_step() {
            var owner = await _api.RegisterOwnerAsync();
            var enabled = await EnableAsync(owner);

            // Alternar con el paso de la contraseña no pone el contador a cero.
            for (var i = 0; i < 4; i++)
                AssertStatus(HttpStatusCode.Unauthorized, await CodeStepAsync(await ChallengeAsync(owner.Email), "000000"));
            var challenge = await ChallengeAsync(owner.Email);
            AssertStatus(HttpStatusCode.Unauthorized, await CodeStepAsync(challenge, "000000"));

            AssertStatus(HttpStatusCode.TooManyRequests, await PasswordStepAsync(owner.Email));
            AssertStatus(HttpStatusCode.Unauthorized, await CodeStepAsync(challenge, Totp.Code(enabled.Secret, enabled.Step + 1)));
        }

        [Fact]
        public async Task Disabling_needs_password_and_code_then_login_is_direct() {
            var owner = await _api.RegisterOwnerAsync();
            var enabled = await EnableAsync(owner);

            AssertStatus(HttpStatusCode.BadRequest, await owner.Client.PostAsJsonAsync("/api/users/me/two-factor/disable",
                new { password = "otra", code = Totp.Code(enabled.Secret, enabled.Step + 1) }));
            AssertStatus(HttpStatusCode.BadRequest, await owner.Client.PostAsJsonAsync("/api/users/me/two-factor/disable",
                new { password = Password, code = "000000" }));
            AssertStatus(HttpStatusCode.NoContent, await owner.Client.PostAsJsonAsync("/api/users/me/two-factor/disable",
                new { password = Password, code = enabled.RecoveryCodes[0] }));

            var res = await PasswordStepAsync(owner.Email);
            AssertStatus(HttpStatusCode.OK, res);
            Assert.False(string.IsNullOrEmpty((await Body(res)).GetProperty("token").GetString()));
            Assert.Contains("desactivada", (await Body(await owner.Client.GetAsync("/api/notifications"))).GetRawText());
        }

        [Fact]
        public async Task An_admin_can_reset_a_lower_role_but_not_the_owner_and_members_show_the_state() {
            var owner = await _api.RegisterOwnerAsync();
            var admin = await _api.AddMemberAsync(owner, "Admin");
            var employee = await _api.AddMemberAsync(owner, "Employee");
            await EnableAsync(employee);
            await EnableAsync(owner);

            var members = await Body(await admin.Client.GetAsync("/api/members"));
            Assert.True(members.EnumerateArray().Single(m => m.GetProperty("id").GetGuid() == employee.UserId)
                .GetProperty("twoFactorEnabled").GetBoolean());

            AssertStatus(HttpStatusCode.Forbidden, await employee.Client.DeleteAsync($"/api/members/{owner.UserId}/two-factor"));
            AssertStatus(HttpStatusCode.Forbidden, await admin.Client.DeleteAsync($"/api/members/{owner.UserId}/two-factor"));
            var reset = await Body(await admin.Client.DeleteAsync($"/api/members/{employee.UserId}/two-factor"));
            Assert.False(reset.GetProperty("twoFactorEnabled").GetBoolean());

            var res = await PasswordStepAsync(employee.Email);
            Assert.False(string.IsNullOrEmpty((await Body(res)).GetProperty("token").GetString()));
            Assert.Contains("ha quitado tu verificación", (await Body(await employee.Client.GetAsync("/api/notifications"))).GetRawText());
        }
    }
}

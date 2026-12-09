using System.Net;
using System.Net.Http.Json;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Zezame.Api.Security;
using Zezame.Tests.Infrastructure;
using static Zezame.Tests.Infrastructure.TestApi;

namespace Zezame.Tests {
    /// <summary>Fase 10: sesión en cookie HttpOnly, bloqueo por fuerza bruta, cabeceras y límites.</summary>
    [Collection(ApiCollection.Name)]
    public class SecurityTests(ZezameApiFactory factory) {
        private readonly TestApi _api = new(factory);

        private HttpRequestMessage CookieRequest(string path, string refreshToken, bool csrfHeader = true) {
            var req = new HttpRequestMessage(HttpMethod.Post, path);
            req.Headers.Add("Cookie", $"{RefreshTokenCookie.Name}={refreshToken}");
            if (csrfHeader) req.Headers.Add(RefreshTokenCookie.CsrfHeader, RefreshTokenCookie.CsrfHeaderValue);
            return req;
        }

        [Fact]
        public async Task Refresh_token_travels_only_in_an_httponly_cookie() {
            var owner = await _api.RegisterOwnerAsync();
            var res = await _api.Anonymous().PostAsJsonAsync("/api/auth/login", new { email = owner.Email, password = Password });
            await EnsureOk(res);

            var body = await Body(res);
            Assert.Equal(System.Text.Json.JsonValueKind.Null, body.GetProperty("refreshToken").ValueKind);

            var cookie = SetCookieHeader(res)!.ToLowerInvariant();
            Assert.Contains("httponly", cookie);
            Assert.Contains("secure", cookie);
            Assert.Contains("samesite=strict", cookie);
            Assert.Contains("path=/api/auth", cookie);
            Assert.Contains("expires=", cookie);
        }

        [Fact]
        public async Task Cookie_refresh_rotates_and_requires_the_csrf_header() {
            var owner = await _api.RegisterOwnerAsync();

            // Sin la cabecera anti-CSRF (p. ej. un formulario de otro sitio) se rechaza.
            AssertStatus(HttpStatusCode.Forbidden,
                await _api.Anonymous().SendAsync(CookieRequest("/api/auth/refresh", owner.RefreshToken, csrfHeader: false)));

            var res = await _api.Anonymous().SendAsync(CookieRequest("/api/auth/refresh", owner.RefreshToken));
            await EnsureOk(res);
            var rotated = RefreshCookie(res);
            Assert.NotNull(rotated);
            Assert.NotEqual(owner.RefreshToken, rotated);

            // Reutilizar el token ya rotado: 401, se borra la cookie y se revoca la familia.
            var reuse = await _api.Anonymous().SendAsync(CookieRequest("/api/auth/refresh", owner.RefreshToken));
            AssertStatus(HttpStatusCode.Unauthorized, reuse);
            Assert.Null(RefreshCookie(reuse));
            Assert.NotNull(SetCookieHeader(reuse));
            AssertStatus(HttpStatusCode.Unauthorized,
                await _api.Anonymous().SendAsync(CookieRequest("/api/auth/refresh", rotated!)));
        }

        [Fact]
        public async Task Logout_revokes_the_token_and_clears_the_cookie() {
            var owner = await _api.RegisterOwnerAsync();
            var res = await _api.Anonymous().SendAsync(CookieRequest("/api/auth/logout", owner.RefreshToken));
            AssertStatus(HttpStatusCode.NoContent, res);
            Assert.Null(RefreshCookie(res));
            Assert.NotNull(SetCookieHeader(res));
            AssertStatus(HttpStatusCode.Unauthorized,
                await _api.Anonymous().PostAsJsonAsync("/api/auth/refresh", new { refreshToken = owner.RefreshToken }));
        }

        [Fact]
        public async Task Non_browser_clients_can_still_refresh_with_the_body() {
            var owner = await _api.RegisterOwnerAsync();
            var res = await _api.Anonymous().PostAsJsonAsync("/api/auth/refresh", new { refreshToken = owner.RefreshToken });
            await EnsureOk(res);
            Assert.NotNull(RefreshCookie(res));
        }

        [Fact]
        public async Task Repeated_failed_logins_lock_the_account_until_a_password_reset() {
            var owner = await _api.RegisterOwnerAsync();
            Task<HttpResponseMessage> Login(string password)
                => _api.Anonymous().PostAsJsonAsync("/api/auth/login", new { email = owner.Email, password });

            // Un acierto reinicia el contador.
            for (var i = 0; i < 4; i++) AssertStatus(HttpStatusCode.Unauthorized, await Login("Incorrecta1"));
            await EnsureOk(await Login(Password));
            for (var i = 0; i < 4; i++) AssertStatus(HttpStatusCode.Unauthorized, await Login("Incorrecta1"));
            await EnsureOk(await Login(Password));

            for (var i = 0; i < 5; i++) AssertStatus(HttpStatusCode.Unauthorized, await Login("Incorrecta1"));
            var locked = await Login(Password);
            AssertStatus(HttpStatusCode.TooManyRequests, locked);
            Assert.Contains("restablece tu contraseña", await MessageOf(locked));

            // Restablecer la contraseña demuestra el control del email y desbloquea.
            await EnsureOk(await _api.Anonymous().PostAsJsonAsync("/api/auth/forgot-password", new { email = owner.Email }));
            var mail = factory.Emails.To(owner.Email).Last();
            var token = Uri.UnescapeDataString(System.Text.RegularExpressions.Regex.Match(mail.TextBody, @"token=([A-Za-z0-9_\-%]+)").Groups[1].Value);
            AssertStatus(HttpStatusCode.NoContent, await _api.Anonymous().PostAsJsonAsync("/api/auth/reset-password",
                new { token, newPassword = "NuevaClave9x" }));
            await EnsureOk(await Login("NuevaClave9x"));
        }

        [Fact]
        public async Task Unknown_emails_get_the_same_answer_as_wrong_passwords() {
            var res = await _api.Anonymous().PostAsJsonAsync("/api/auth/login", new { email = UniqueEmail(), password = "Incorrecta1" });
            AssertStatus(HttpStatusCode.Unauthorized, res);
            Assert.Equal("Credenciales inválidas", await MessageOf(res));
        }

        [Fact]
        public async Task Api_responses_carry_security_headers_and_are_not_cached() {
            var owner = await _api.RegisterOwnerAsync();
            foreach (var res in new[] {
                await owner.Client.GetAsync("/api/members/seats"),
                await _api.Anonymous().GetAsync("/api/members/seats"),
            }) {
                Assert.Equal("nosniff", res.Headers.GetValues("X-Content-Type-Options").Single());
                Assert.Equal("DENY", res.Headers.GetValues("X-Frame-Options").Single());
                Assert.Equal("no-referrer", res.Headers.GetValues("Referrer-Policy").Single());
                Assert.Contains("default-src 'none'", res.Headers.GetValues("Content-Security-Policy").Single());
                Assert.True(res.Headers.CacheControl?.NoStore);
            }
        }

        [Fact]
        public async Task Global_rate_limit_applies_per_user_and_skips_stripe_webhooks() {
            using var limited = factory.WithWebHostBuilder(b => b.UseSetting("RateLimiting:ApiPermitLimit", "3"));
            var api = new TestApi(factory);
            var owner = await api.RegisterOwnerAsync();
            var client = limited.CreateClient();
            client.DefaultRequestHeaders.Authorization = new("Bearer", owner.AccessToken);

            for (var i = 0; i < 3; i++) await EnsureOk(await client.GetAsync("/api/members/seats"));
            var blocked = await client.GetAsync("/api/members/seats");
            AssertStatus(HttpStatusCode.TooManyRequests, blocked);
            Assert.Contains("Demasiadas peticiones", await MessageOf(blocked));

            // Los webhooks no consumen cupo: una firma no válida da 400, nunca 429.
            for (var i = 0; i < 5; i++) {
                var hook = new HttpRequestMessage(HttpMethod.Post, "/api/billing/webhook") { Content = new StringContent("{}") };
                hook.Headers.Add("Stripe-Signature", "t=1,v1=00");
                Assert.NotEqual(HttpStatusCode.TooManyRequests, (await limited.CreateClient().SendAsync(hook)).StatusCode);
            }
        }
    }
}

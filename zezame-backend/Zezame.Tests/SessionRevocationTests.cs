using System.IdentityModel.Tokens.Jwt;
using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using Zezame.Tests.Infrastructure;
using static Zezame.Tests.Infrastructure.TestApi;

namespace Zezame.Tests {
    /// <summary>
    /// BL-36 (MA-16 / INC-25): el access token pertenece a una sesión (dispositivo) y deja de
    /// valer en cuanto esa sesión se cierra, sin esperar a sus 15 minutos de vida.
    /// </summary>
    [Collection(ApiCollection.Name)]
    public class SessionRevocationTests(ZezameApiFactory factory) {
        private readonly TestApi _api = new(factory);

        private Task<HttpResponseMessage> RefreshAsync(string refreshToken)
            => _api.Anonymous().PostAsJsonAsync("/api/auth/refresh", new { refreshToken });

        private HttpClient WithToken(string accessToken) {
            var client = _api.Anonymous();
            client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", accessToken);
            return client;
        }

        private static string SessionOf(string accessToken)
            => new JwtSecurityTokenHandler().ReadJwtToken(accessToken).Claims.Single(c => c.Type == "sid").Value;

        [Fact]
        public async Task Logout_invalidates_the_access_token_at_once_and_only_on_that_device() {
            var owner = await _api.RegisterOwnerAsync();
            var laptop = await _api.LoginAsync(owner.Email);
            Assert.NotEqual(SessionOf(owner.AccessToken), SessionOf(laptop.AccessToken));

            // TEST-007: logout → refresh 401 → el access token anterior, 401 (antes daba 200).
            var logout = await owner.Client.PostAsJsonAsync("/api/auth/logout", new { refreshToken = owner.RefreshToken });
            AssertStatus(HttpStatusCode.NoContent, logout);
            AssertStatus(HttpStatusCode.Unauthorized, await RefreshAsync(owner.RefreshToken));
            var me = await owner.Client.GetAsync("/api/users/me");
            AssertStatus(HttpStatusCode.Unauthorized, me);
            Assert.Contains("sesión se ha cerrado", await MessageOf(me));

            // El otro dispositivo sigue dentro.
            AssertStatus(HttpStatusCode.OK, await laptop.Client.GetAsync("/api/users/me"));

            // Cerrar sesión otra vez con el token ya revocado no falla.
            AssertStatus(HttpStatusCode.NoContent, await owner.Client.PostAsync("/api/auth/logout", null));
        }

        [Fact]
        public async Task Logout_with_only_the_access_token_also_closes_the_session() {
            var owner = await _api.RegisterOwnerAsync();
            AssertStatus(HttpStatusCode.NoContent, await owner.Client.PostAsync("/api/auth/logout", null));
            AssertStatus(HttpStatusCode.Unauthorized, await owner.Client.GetAsync("/api/users/me"));
            AssertStatus(HttpStatusCode.Unauthorized, await RefreshAsync(owner.RefreshToken));
        }

        [Fact]
        public async Task Refreshing_keeps_the_same_session_so_it_is_not_logged_out() {
            var owner = await _api.RegisterOwnerAsync();
            var res = await RefreshAsync(owner.RefreshToken);
            AssertStatus(HttpStatusCode.OK, res);
            var newToken = (await Body(res)).GetProperty("token").GetString()!;
            Assert.Equal(SessionOf(owner.AccessToken), SessionOf(newToken));
            AssertStatus(HttpStatusCode.OK, await WithToken(newToken).GetAsync("/api/users/me"));
            AssertStatus(HttpStatusCode.OK, await owner.Client.GetAsync("/api/users/me"));
        }

        [Fact]
        public async Task Logout_others_closes_every_other_device_and_keeps_this_one() {
            var owner = await _api.RegisterOwnerAsync();
            var phone = await _api.LoginAsync(owner.Email);
            var tablet = await _api.LoginAsync(owner.Email);

            AssertStatus(HttpStatusCode.NoContent, await owner.Client.PostAsync("/api/auth/logout-others", null));

            foreach (var other in new[] { phone, tablet }) {
                AssertStatus(HttpStatusCode.Unauthorized, await other.Client.GetAsync("/api/users/me"));
                AssertStatus(HttpStatusCode.Unauthorized, await RefreshAsync(other.RefreshToken));
            }
            AssertStatus(HttpStatusCode.OK, await owner.Client.GetAsync("/api/users/me"));
            AssertStatus(HttpStatusCode.OK, await RefreshAsync(owner.RefreshToken));
            AssertStatus(HttpStatusCode.Unauthorized, await _api.Anonymous().PostAsync("/api/auth/logout-others", null));
        }

        [Fact]
        public async Task Changing_the_password_closes_the_other_devices_at_once_but_not_this_one() {
            var owner = await _api.RegisterOwnerAsync();
            var other = await _api.LoginAsync(owner.Email);

            await EnsureOk(await owner.Client.PostAsJsonAsync("/api/auth/change-password",
                new { currentPassword = Password, newPassword = Password + "Nueva1" }));

            AssertStatus(HttpStatusCode.Unauthorized, await other.Client.GetAsync("/api/users/me"));
            AssertStatus(HttpStatusCode.OK, await owner.Client.GetAsync("/api/users/me"));
            // Esta sesión sigue pudiendo renovarse (antes se revocaba también y caía a los 15 min).
            AssertStatus(HttpStatusCode.OK, await RefreshAsync(owner.RefreshToken));
        }

        [Fact]
        public async Task Deactivating_a_member_cuts_their_access_token_at_once() {
            var owner = await _api.RegisterOwnerAsync();
            var employee = await _api.AddMemberAsync(owner, "Employee");
            await EnsureOk(await owner.Client.PostAsync($"/api/members/{employee.UserId}/deactivate", null));
            AssertStatus(HttpStatusCode.Unauthorized, await employee.Client.GetAsync("/api/users/me"));
        }
    }
}

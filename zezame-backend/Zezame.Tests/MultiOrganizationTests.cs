using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Zezame.Api.Security;
using Zezame.Tests.Infrastructure;
using static Zezame.Tests.Infrastructure.TestApi;

namespace Zezame.Tests {
    /// <summary>
    /// BL-37 (MA-15 / TEST-020): un mismo email puede tener cuenta en varias organizaciones
    /// (cuentas enlazadas). Se enlazan solo demostrando la contraseña; comparten contraseña,
    /// bloqueo y verificación del email; cada cuenta sigue siendo de su organización.
    /// </summary>
    [Collection(ApiCollection.Name)]
    public class MultiOrganizationTests(ZezameApiFactory factory) {
        private readonly TestApi _api = new(factory);

        private Task<HttpResponseMessage> LoginRawAsync(string email, string password = Password, Guid? organizationId = null)
            => _api.Anonymous().PostAsJsonAsync("/api/auth/login", new { email, password, organizationId });

        /// <summary>La organización de <paramref name="inviter"/> invita al email de <paramref name="person"/> y lo acepta con su contraseña.</summary>
        private async Task<Session> LinkAsync(Session person, Session inviter, string role = "Employee") {
            await EnsureOk(await inviter.Client.PostAsJsonAsync("/api/invitations", new { email = person.Email, role }));
            var res = await _api.AcceptAsync(_api.LastInvitationToken(person.Email), fullName: null);
            await EnsureOk(res);
            return await _api.ToSessionAsync(res, person.Email);
        }

        private static Guid OrgOf(string accessToken) => Guid.Parse(
            new System.IdentityModel.Tokens.Jwt.JwtSecurityTokenHandler().ReadJwtToken(accessToken).Claims.Single(c => c.Type == "org_id").Value);

        [Fact]
        public async Task An_email_from_another_organization_joins_with_its_current_password() {
            var consultant = await _api.RegisterOwnerAsync();
            var client = await _api.RegisterOwnerAsync();

            // TEST-020: antes, 409 «no puede unirse a otra organización».
            await EnsureOk(await client.Client.PostAsJsonAsync("/api/invitations", new { email = consultant.Email, role = "Employee" }));
            var token = _api.LastInvitationToken(consultant.Email);

            var preview = await Body(await _api.Anonymous().PostAsJsonAsync("/api/auth/invitation-preview", new { token }));
            Assert.True(preview.GetProperty("hasAccount").GetBoolean());

            // Con otra contraseña no se enlaza (ni se crea una cuenta nueva con ella).
            var wrong = await _api.AcceptAsync(token, fullName: "Intruso", password: "OtraClave123");
            AssertStatus(HttpStatusCode.Unauthorized, wrong);
            Assert.Contains("no coincide", await MessageOf(wrong));

            var res = await _api.AcceptAsync(token, fullName: null);
            AssertStatus(HttpStatusCode.OK, res);
            var linked = await _api.ToSessionAsync(res, consultant.Email);
            Assert.Equal(client.OrganizationId, linked.OrganizationId);
            Assert.NotEqual(consultant.UserId, linked.UserId);

            await factory.WithDbAsync(async db => {
                var accounts = await db.Users.IgnoreQueryFilters().Where(u => u.Email == consultant.Email).ToListAsync();
                Assert.Equal(2, accounts.Count);
                Assert.Single(accounts.Select(a => a.PasswordHash).Distinct());
                var joined = accounts.Single(a => a.Id == linked.UserId);
                Assert.Equal("Olivia Owner", joined.FullName); // sin nombre, el de la cuenta que ya tenía
                Assert.Equal(Zezame.Domain.Entities.OrganizationRole.Employee, joined.Role);
            });

            // La invitación ya está usada.
            AssertStatus(HttpStatusCode.Conflict, await _api.AcceptAsync(token, fullName: null));
        }

        [Fact]
        public async Task Login_asks_which_organization_and_then_opens_the_chosen_one() {
            var consultant = await _api.RegisterOwnerAsync();
            var client = await _api.RegisterOwnerAsync();
            await LinkAsync(consultant, client);

            var res = await LoginRawAsync(consultant.Email);
            AssertStatus(HttpStatusCode.OK, res);
            var body = await Body(res);
            Assert.True(body.GetProperty("organizationRequired").GetBoolean());
            Assert.False(body.TryGetProperty("token", out _));
            Assert.Null(RefreshCookie(res)); // sin sesión hasta elegir
            var orgs = body.GetProperty("organizations").EnumerateArray().ToList();
            Assert.Equal(2, orgs.Count);
            Assert.Contains(orgs, o => o.GetProperty("organizationId").GetGuid() == client.OrganizationId
                                       && o.GetProperty("role").GetString() == "Employee");

            var chosen = await LoginRawAsync(consultant.Email, organizationId: client.OrganizationId);
            AssertStatus(HttpStatusCode.OK, chosen);
            Assert.Equal(client.OrganizationId, OrgOf((await Body(chosen)).GetProperty("token").GetString()!));

            // Una organización en la que no tiene cuenta, o la contraseña mal, no abre nada.
            AssertStatus(HttpStatusCode.Unauthorized, await LoginRawAsync(consultant.Email, organizationId: Guid.NewGuid()));
            AssertStatus(HttpStatusCode.Unauthorized, await LoginRawAsync(consultant.Email, "OtraClave123", client.OrganizationId));
        }

        [Fact]
        public async Task Switching_organization_opens_the_linked_account_and_closes_the_previous_session() {
            var consultant = await _api.RegisterOwnerAsync();
            var client = await _api.RegisterOwnerAsync();
            await LinkAsync(consultant, client);

            var list = (await Body(await consultant.Client.GetAsync("/api/users/me/organizations"))).EnumerateArray().ToList();
            Assert.Equal(2, list.Count);
            Assert.True(list.Single(o => o.GetProperty("organizationId").GetGuid() == consultant.OrganizationId).GetProperty("current").GetBoolean());

            var res = await consultant.Client.PostAsJsonAsync("/api/auth/switch-organization", new { organizationId = client.OrganizationId });
            AssertStatus(HttpStatusCode.OK, res);
            var switched = await _api.ToSessionAsync(res, consultant.Email);
            Assert.Equal(client.OrganizationId, switched.OrganizationId);
            Assert.Equal("Employee", (await Body(await switched.Client.GetAsync("/api/users/me"))).GetProperty("role").GetString());

            // La sesión anterior de este dispositivo queda cerrada.
            AssertStatus(HttpStatusCode.Unauthorized, await consultant.Client.GetAsync("/api/users/me"));

            // Ni a una organización ajena ni a la misma.
            AssertStatus(HttpStatusCode.NotFound,
                await switched.Client.PostAsJsonAsync("/api/auth/switch-organization", new { organizationId = Guid.NewGuid() }));
            AssertStatus(HttpStatusCode.BadRequest,
                await switched.Client.PostAsJsonAsync("/api/auth/switch-organization", new { organizationId = client.OrganizationId }));

            // Quien no tiene cuentas enlazadas solo ve la suya y no puede saltar a otra.
            var other = await _api.RegisterOwnerAsync();
            Assert.Single((await Body(await other.Client.GetAsync("/api/users/me/organizations"))).EnumerateArray());
            AssertStatus(HttpStatusCode.NotFound,
                await other.Client.PostAsJsonAsync("/api/auth/switch-organization", new { organizationId = client.OrganizationId }));
        }

        [Fact]
        public async Task Switching_to_an_account_with_two_factor_asks_for_its_code() {
            var consultant = await _api.RegisterOwnerAsync();
            var client = await _api.RegisterOwnerAsync();
            var linked = await LinkAsync(consultant, client);

            // Activa la verificación en dos pasos solo en la cuenta de la organización cliente.
            var setup = await Body(await linked.Client.PostAsJsonAsync("/api/users/me/two-factor/setup", new { password = Password }));
            var secret = Base32.Decode(setup.GetProperty("manualKey").GetString()!);
            var step = Totp.StepAt(DateTime.UtcNow);
            await EnsureOk(await linked.Client.PostAsJsonAsync("/api/users/me/two-factor/enable", new { code = Totp.Code(secret, step) }));

            // Cambiar sin contraseña no se salta el segundo paso de esa cuenta.
            var res = await consultant.Client.PostAsJsonAsync("/api/auth/switch-organization", new { organizationId = client.OrganizationId });
            AssertStatus(HttpStatusCode.OK, res);
            var body = await Body(res);
            Assert.True(body.GetProperty("twoFactorRequired").GetBoolean());
            Assert.Null(RefreshCookie(res));

            var done = await _api.Anonymous().PostAsJsonAsync("/api/auth/login/2fa",
                new { challenge = body.GetProperty("challenge").GetString(), code = Totp.Code(secret, step + 1) });
            AssertStatus(HttpStatusCode.OK, done);
            Assert.Equal(client.OrganizationId, OrgOf((await Body(done)).GetProperty("token").GetString()!));

            // La otra cuenta (sin dos pasos) entra solo con la contraseña.
            AssertStatus(HttpStatusCode.OK, await LoginRawAsync(consultant.Email, organizationId: consultant.OrganizationId));
        }

        [Fact]
        public async Task The_password_is_shared_and_changing_it_closes_the_sessions_of_every_organization() {
            var consultant = await _api.RegisterOwnerAsync();
            var client = await _api.RegisterOwnerAsync();
            var linked = await LinkAsync(consultant, client);

            const string newPassword = "NuevaClave2026";
            await EnsureOk(await linked.Client.PostAsJsonAsync("/api/auth/change-password",
                new { currentPassword = Password, newPassword }));

            // La sesión de la otra organización se cierra; la de este dispositivo sigue.
            AssertStatus(HttpStatusCode.Unauthorized, await consultant.Client.GetAsync("/api/users/me"));
            AssertStatus(HttpStatusCode.OK, await linked.Client.GetAsync("/api/users/me"));

            AssertStatus(HttpStatusCode.Unauthorized, await LoginRawAsync(consultant.Email, Password, consultant.OrganizationId));
            AssertStatus(HttpStatusCode.OK, await LoginRawAsync(consultant.Email, newPassword, consultant.OrganizationId));
            AssertStatus(HttpStatusCode.OK, await LoginRawAsync(consultant.Email, newPassword, client.OrganizationId));
        }

        [Fact]
        public async Task Failed_attempts_lock_every_linked_account_at_once() {
            var consultant = await _api.RegisterOwnerAsync();
            var client = await _api.RegisterOwnerAsync();
            await LinkAsync(consultant, client);

            for (var i = 0; i < 5; i++)
                await LoginRawAsync(consultant.Email, "OtraClave123", consultant.OrganizationId);

            // Es la misma contraseña: el bloqueo vale para las dos organizaciones.
            AssertStatus(HttpStatusCode.TooManyRequests, await LoginRawAsync(consultant.Email, Password, client.OrganizationId));
            await factory.WithDbAsync(async db => {
                var locks = await db.Users.IgnoreQueryFilters().Where(u => u.Email == consultant.Email)
                    .Select(u => u.LockoutEndsAt).ToListAsync();
                Assert.All(locks, l => Assert.NotNull(l));
            });
        }

        [Fact]
        public async Task Registering_another_organization_with_an_existing_email_needs_its_password() {
            var consultant = await _api.RegisterOwnerAsync();
            object Register(string password) => new {
                email = consultant.Email, password, fullName = "Olivia Consultora", organizationName = "Gestoría " + Guid.NewGuid().ToString("N")[..6]
            };

            var wrong = await _api.Anonymous().PostAsJsonAsync("/api/auth/register", Register("OtraClave123"));
            AssertStatus(HttpStatusCode.Unauthorized, wrong);
            Assert.Contains("contraseña que ya usas", await MessageOf(wrong));

            var res = await _api.Anonymous().PostAsJsonAsync("/api/auth/register", Register(Password));
            AssertStatus(HttpStatusCode.OK, res);
            var second = await _api.ToSessionAsync(res, consultant.Email);
            Assert.NotEqual(consultant.OrganizationId, second.OrganizationId);
            Assert.Equal(2, (await Body(await second.Client.GetAsync("/api/users/me/organizations"))).GetArrayLength());
        }

        [Fact]
        public async Task Cannot_invite_a_current_member_or_a_platform_admin() {
            var owner = await _api.RegisterOwnerAsync();
            var member = await _api.AddMemberAsync(owner, "Employee");

            var again = await owner.Client.PostAsJsonAsync("/api/invitations", new { email = member.Email, role = "Employee" });
            AssertStatus(HttpStatusCode.Conflict, again);
            Assert.Contains("ya es miembro", await MessageOf(again));

            // Desactivado sigue siendo miembro: se reactiva, no se vuelve a invitar.
            await EnsureOk(await owner.Client.PostAsync($"/api/members/{member.UserId}/deactivate", null));
            AssertStatus(HttpStatusCode.Conflict,
                await owner.Client.PostAsJsonAsync("/api/invitations", new { email = member.Email, role = "Employee" }));

            var (_, _, adminEmail) = await _api.CreatePlatformAdminAsync();
            AssertStatus(HttpStatusCode.Conflict,
                await owner.Client.PostAsJsonAsync("/api/invitations", new { email = adminEmail, role = "Employee" }));
        }

        [Fact]
        public async Task A_deactivated_linked_account_is_not_offered() {
            var consultant = await _api.RegisterOwnerAsync();
            var client = await _api.RegisterOwnerAsync();
            var linked = await LinkAsync(consultant, client);

            await EnsureOk(await client.Client.PostAsync($"/api/members/{linked.UserId}/deactivate", null));

            // Solo le queda una organización: entra directamente, sin elegir.
            var res = await LoginRawAsync(consultant.Email);
            AssertStatus(HttpStatusCode.OK, res);
            Assert.Equal(consultant.OrganizationId, OrgOf((await Body(res)).GetProperty("token").GetString()!));
            Assert.Single((await Body(await consultant.Client.GetAsync("/api/users/me/organizations"))).EnumerateArray());
            AssertStatus(HttpStatusCode.Unauthorized, await LoginRawAsync(consultant.Email, organizationId: client.OrganizationId));
        }
    }
}

using System.Net;
using System.Net.Http.Json;
using Microsoft.EntityFrameworkCore;
using Zezame.Domain.Entities;
using Zezame.Tests.Infrastructure;
using static Zezame.Tests.Infrastructure.TestApi;

namespace Zezame.Tests {
    /// <summary>Fase 6: escenarios de invitaciones exigidos en el roadmap.</summary>
    [Collection(ApiCollection.Name)]
    public class InvitationTests(ZezameApiFactory factory) {
        private readonly TestApi _api = new(factory);

        [Fact]
        public async Task Valid_invitation_creates_user_with_role_in_inviter_organization() {
            var owner = await _api.RegisterOwnerAsync();
            var email = UniqueEmail();

            var create = await owner.Client.PostAsJsonAsync("/api/invitations", new { email, role = "Manager" });
            await EnsureOk(create);
            var created = await Body(create);
            Assert.True(created.GetProperty("emailSent").GetBoolean());
            Assert.Equal("Pending", created.GetProperty("invitation").GetProperty("status").GetString());

            var token = _api.LastInvitationToken(email);
            var preview = await _api.Anonymous().PostAsJsonAsync("/api/auth/invitation-preview", new { token });
            await EnsureOk(preview);
            Assert.Equal(email, (await Body(preview)).GetProperty("email").GetString());

            var accept = await _api.AcceptAsync(token);
            await EnsureOk(accept);
            var member = await _api.ToSessionAsync(accept, email);

            Assert.Equal(owner.OrganizationId, member.OrganizationId);
            var me = await Body(await member.Client.GetAsync("/api/users/me"));
            Assert.Equal("Manager", me.GetProperty("role").GetString());

            var inv = await _api.GetInvitationAsync(email);
            Assert.Equal(InvitationStatus.Accepted, inv.Status);
            Assert.NotNull(inv.AcceptedAt);
            // Solo se guarda el hash del token, nunca el valor en claro.
            Assert.NotEqual(token, inv.TokenHash);
        }

        [Fact]
        public async Task Duplicate_pending_invitation_is_rejected() {
            var owner = await _api.RegisterOwnerAsync();
            var email = UniqueEmail();
            await EnsureOk(await owner.Client.PostAsJsonAsync("/api/invitations", new { email, role = "Employee" }));

            var second = await owner.Client.PostAsJsonAsync("/api/invitations", new { email = email.ToUpperInvariant(), role = "Employee" });
            AssertStatus(HttpStatusCode.Conflict, second);
        }

        [Fact]
        public async Task Expired_invitation_cannot_be_accepted_until_resent() {
            var owner = await _api.RegisterOwnerAsync();
            var email = UniqueEmail();
            var created = await Body(await owner.Client.PostAsJsonAsync("/api/invitations", new { email, role = "Employee" }));
            var id = created.GetProperty("invitation").GetProperty("id").GetGuid();
            var oldToken = _api.LastInvitationToken(email);

            await factory.WithDbAsync(db => db.Invitations.Where(i => i.Id == id).ExecuteUpdateAsync(s => s
                .SetProperty(i => i.ExpiresAt, DateTime.UtcNow.AddMinutes(-1))
                .SetProperty(i => i.LastSentAt, DateTime.UtcNow.AddHours(-1))));

            var accept = await _api.AcceptAsync(oldToken);
            AssertStatus(HttpStatusCode.Conflict, accept);
            Assert.Contains("caducado", await MessageOf(accept));

            var list = await Body(await owner.Client.GetAsync("/api/invitations"));
            Assert.Equal("Expired", list.EnumerateArray().Single(i => i.GetProperty("id").GetGuid() == id).GetProperty("status").GetString());

            await EnsureOk(await owner.Client.PostAsync($"/api/invitations/{id}/resend", null));
            // El enlace antiguo queda invalidado; el nuevo funciona.
            AssertStatus(HttpStatusCode.NotFound, await _api.AcceptAsync(oldToken));
            await EnsureOk(await _api.AcceptAsync(_api.LastInvitationToken(email)));
        }

        [Fact]
        public async Task Revoked_invitation_cannot_be_accepted() {
            var owner = await _api.RegisterOwnerAsync();
            var email = UniqueEmail();
            var created = await Body(await owner.Client.PostAsJsonAsync("/api/invitations", new { email, role = "Employee" }));
            var id = created.GetProperty("invitation").GetProperty("id").GetGuid();

            await EnsureOk(await owner.Client.PostAsync($"/api/invitations/{id}/revoke", null));

            var accept = await _api.AcceptAsync(_api.LastInvitationToken(email));
            AssertStatus(HttpStatusCode.Conflict, accept);
            Assert.Contains("revocada", await MessageOf(accept));
            // Una revocada no se puede reenviar.
            AssertStatus(HttpStatusCode.Conflict, await owner.Client.PostAsync($"/api/invitations/{id}/resend", null));
        }

        [Fact]
        public async Task Wrong_token_is_rejected_without_details() {
            var bogus = "no-existe-" + Guid.NewGuid().ToString("N");
            AssertStatus(HttpStatusCode.NotFound, await _api.AcceptAsync(bogus));
            AssertStatus(HttpStatusCode.NotFound,
                await _api.Anonymous().PostAsJsonAsync("/api/auth/invitation-preview", new { token = bogus }));
        }

        [Fact]
        public async Task Token_cannot_be_reused() {
            var owner = await _api.RegisterOwnerAsync();
            var email = UniqueEmail();
            await EnsureOk(await owner.Client.PostAsJsonAsync("/api/invitations", new { email, role = "Employee" }));
            var token = _api.LastInvitationToken(email);

            await EnsureOk(await _api.AcceptAsync(token));
            var again = await _api.AcceptAsync(token, "Otra Persona");
            AssertStatus(HttpStatusCode.Conflict, again);
            Assert.Contains("ya se ha utilizado", await MessageOf(again));
        }

        [Fact]
        public async Task Only_a_current_member_cannot_be_invited_again() {
            var ownerA = await _api.RegisterOwnerAsync();
            var ownerB = await _api.RegisterOwnerAsync();

            // BL-37: una cuenta de OTRA organización sí puede ser invitada (cuentas enlazadas;
            // antes, modelo de organización única D1, daba 409).
            var res = await ownerA.Client.PostAsJsonAsync("/api/invitations", new { email = ownerB.Email, role = "Employee" });
            AssertStatus(HttpStatusCode.OK, res);
            // Alguien de la propia, no.
            AssertStatus(HttpStatusCode.Conflict,
                await ownerA.Client.PostAsJsonAsync("/api/invitations", new { email = ownerA.Email, role = "Employee" }));
        }

        [Fact]
        public async Task Account_created_after_invitation_is_linked_only_with_its_password() {
            var owner = await _api.RegisterOwnerAsync();
            var email = UniqueEmail();
            await EnsureOk(await owner.Client.PostAsJsonAsync("/api/invitations", new { email, role = "Employee" }));
            var token = _api.LastInvitationToken(email);

            // La persona se registra por su cuenta antes de aceptar.
            await EnsureOk(await _api.Anonymous().PostAsJsonAsync("/api/auth/register",
                new { email, password = Password, fullName = "Ya Registrada", organizationName = "Suya" }));

            // BL-37: al aceptar se pide la contraseña de esa cuenta y quedan enlazadas.
            AssertStatus(HttpStatusCode.Unauthorized, await _api.AcceptAsync(token, password: "OtraClave123"));
            var accepted = await _api.AcceptAsync(token);
            AssertStatus(HttpStatusCode.OK, accepted);
            Assert.Equal(owner.OrganizationId, (await _api.ToSessionAsync(accepted, email)).OrganizationId);
        }

        [Fact]
        public async Task Admin_of_another_organization_cannot_see_or_manage_invitations() {
            var ownerA = await _api.RegisterOwnerAsync();
            var ownerB = await _api.RegisterOwnerAsync();
            var email = UniqueEmail();
            var created = await Body(await ownerA.Client.PostAsJsonAsync("/api/invitations", new { email, role = "Employee" }));
            var id = created.GetProperty("invitation").GetProperty("id").GetGuid();

            var listB = await Body(await ownerB.Client.GetAsync("/api/invitations"));
            Assert.DoesNotContain(listB.EnumerateArray(), i => i.GetProperty("id").GetGuid() == id);
            AssertStatus(HttpStatusCode.NotFound, await ownerB.Client.PostAsync($"/api/invitations/{id}/revoke", null));
            AssertStatus(HttpStatusCode.NotFound, await ownerB.Client.PostAsync($"/api/invitations/{id}/resend", null));

            var inv = await _api.GetInvitationAsync(email);
            Assert.Equal(InvitationStatus.Pending, inv.Status);
        }

        [Fact]
        public async Task Accepted_invitation_always_joins_the_inviting_organization() {
            // Aunque la persona invitada envíe campos extra, la organización y el rol salen de la invitación.
            var owner = await _api.RegisterOwnerAsync();
            var other = await _api.RegisterOwnerAsync();
            var email = UniqueEmail();
            await EnsureOk(await owner.Client.PostAsJsonAsync("/api/invitations", new { email, role = "Employee" }));

            var res = await _api.Anonymous().PostAsJsonAsync("/api/auth/accept-invitation", new {
                token = _api.LastInvitationToken(email), fullName = "X", password = Password,
                organizationId = other.OrganizationId, role = "Owner"
            });
            await EnsureOk(res);
            var member = await _api.ToSessionAsync(res, email);
            Assert.Equal(owner.OrganizationId, member.OrganizationId);
            Assert.Equal("Employee", (await Body(await member.Client.GetAsync("/api/users/me"))).GetProperty("role").GetString());
        }

        [Theory]
        [InlineData("Owner")]
        [InlineData("3")]
        [InlineData("SuperAdmin")]
        public async Task Invalid_or_owner_role_is_rejected(string role) {
            var owner = await _api.RegisterOwnerAsync();
            AssertStatus(HttpStatusCode.BadRequest,
                await owner.Client.PostAsJsonAsync("/api/invitations", new { email = UniqueEmail(), role }));
        }

        [Fact]
        public async Task Inviter_cannot_grant_role_equal_or_higher_than_own() {
            var owner = await _api.RegisterOwnerAsync(seatLimit: 10);
            var admin = await _api.AddMemberAsync(owner, "Admin"); // el Owner sí puede invitar Admin
            var manager = await _api.AddMemberAsync(owner, "Manager");
            var employee = await _api.AddMemberAsync(owner, "Employee");

            AssertStatus(HttpStatusCode.Forbidden,
                await admin.Client.PostAsJsonAsync("/api/invitations", new { email = UniqueEmail(), role = "Admin" }));
            await EnsureOk(await admin.Client.PostAsJsonAsync("/api/invitations", new { email = UniqueEmail(), role = "Manager" }));

            AssertStatus(HttpStatusCode.Forbidden,
                await manager.Client.PostAsJsonAsync("/api/invitations", new { email = UniqueEmail(), role = "Employee" }));
            AssertStatus(HttpStatusCode.Forbidden,
                await employee.Client.PostAsJsonAsync("/api/invitations", new { email = UniqueEmail(), role = "Employee" }));
            AssertStatus(HttpStatusCode.Forbidden, await employee.Client.GetAsync("/api/invitations"));
        }

        [Fact]
        public async Task Admin_cannot_revoke_invitation_with_admin_role() {
            var owner = await _api.RegisterOwnerAsync(seatLimit: 10);
            var admin = await _api.AddMemberAsync(owner, "Admin");
            var created = await Body(await owner.Client.PostAsJsonAsync("/api/invitations", new { email = UniqueEmail(), role = "Admin" }));
            var id = created.GetProperty("invitation").GetProperty("id").GetGuid();

            AssertStatus(HttpStatusCode.Forbidden, await admin.Client.PostAsync($"/api/invitations/{id}/revoke", null));
        }

        [Fact]
        public async Task Seat_limit_counts_active_users_and_pending_invitations() {
            var owner = await _api.RegisterOwnerAsync(seatLimit: 2); // owner + 1 plaza
            await EnsureOk(await owner.Client.PostAsJsonAsync("/api/invitations", new { email = UniqueEmail(), role = "Employee" }));

            var full = await owner.Client.PostAsJsonAsync("/api/invitations", new { email = UniqueEmail(), role = "Employee" });
            AssertStatus(HttpStatusCode.Conflict, full);
            Assert.Contains("límite", await MessageOf(full));

            var seats = await Body(await owner.Client.GetAsync("/api/members/seats"));
            Assert.Equal(2, seats.GetProperty("limit").GetInt32());
            Assert.Equal(1, seats.GetProperty("activeUsers").GetInt32());
            Assert.Equal(1, seats.GetProperty("pendingInvitations").GetInt32());
            Assert.Equal(0, seats.GetProperty("available").GetInt32());
        }

        [Fact]
        public async Task Revoking_an_invitation_frees_its_seat() {
            var owner = await _api.RegisterOwnerAsync(seatLimit: 2);
            var created = await Body(await owner.Client.PostAsJsonAsync("/api/invitations", new { email = UniqueEmail(), role = "Employee" }));
            await EnsureOk(await owner.Client.PostAsync($"/api/invitations/{created.GetProperty("invitation").GetProperty("id").GetGuid()}/revoke", null));

            await EnsureOk(await owner.Client.PostAsJsonAsync("/api/invitations", new { email = UniqueEmail(), role = "Employee" }));
        }

        [Fact]
        public async Task Concurrent_invitations_cannot_both_take_the_last_seat() {
            var owner = await _api.RegisterOwnerAsync(seatLimit: 2);

            var attempts = Enumerable.Range(0, 6).Select(_ =>
                owner.Client.PostAsJsonAsync("/api/invitations", new { email = UniqueEmail(), role = "Employee" }));
            var results = await Task.WhenAll(attempts);

            Assert.Equal(1, results.Count(r => r.StatusCode == HttpStatusCode.OK));
            Assert.All(results.Where(r => r.StatusCode != HttpStatusCode.OK),
                r => Assert.Equal(HttpStatusCode.Conflict, r.StatusCode));

            var pending = 0;
            await factory.WithDbAsync(async db => pending = await db.Invitations
                .CountAsync(i => i.OrganizationId == owner.OrganizationId && i.Status == InvitationStatus.Pending));
            Assert.Equal(1, pending);
        }

        [Fact]
        public async Task Concurrent_acceptances_of_the_same_token_create_a_single_user() {
            var owner = await _api.RegisterOwnerAsync();
            var email = UniqueEmail();
            await EnsureOk(await owner.Client.PostAsJsonAsync("/api/invitations", new { email, role = "Employee" }));
            var token = _api.LastInvitationToken(email);

            var results = await Task.WhenAll(Enumerable.Range(0, 5).Select(_ => _api.AcceptAsync(token)));

            Assert.Equal(1, results.Count(r => r.StatusCode == HttpStatusCode.OK));
            var users = 0;
            await factory.WithDbAsync(async db => users = await db.Users.CountAsync(u => u.Email == email));
            Assert.Equal(1, users);
        }

        [Fact]
        public async Task Acceptance_is_blocked_when_active_users_already_fill_the_limit() {
            var owner = await _api.RegisterOwnerAsync(seatLimit: 3);
            var email = UniqueEmail();
            await EnsureOk(await owner.Client.PostAsJsonAsync("/api/invitations", new { email, role = "Employee" }));
            // El límite se reduce después de invitar (p. ej. cambio de plan).
            await _api.SetSeatsAsync(owner.OrganizationId, 1);

            AssertStatus(HttpStatusCode.Conflict, await _api.AcceptAsync(_api.LastInvitationToken(email)));
        }

        [Fact]
        public async Task Deactivated_admin_loses_access_immediately() {
            var owner = await _api.RegisterOwnerAsync(seatLimit: 10);
            var admin = await _api.AddMemberAsync(owner, "Admin");
            await EnsureOk(await admin.Client.GetAsync("/api/invitations"));

            await EnsureOk(await owner.Client.PostAsync($"/api/members/{admin.UserId}/deactivate", null));

            // Mismo access token, todavía no caducado: rechazado.
            AssertStatus(HttpStatusCode.Unauthorized,
                await admin.Client.PostAsJsonAsync("/api/invitations", new { email = UniqueEmail(), role = "Employee" }));
            // Y no puede renovar ni volver a entrar.
            AssertStatus(HttpStatusCode.Unauthorized,
                await _api.Anonymous().PostAsJsonAsync("/api/auth/refresh", new { refreshToken = admin.RefreshToken }));
            AssertStatus(HttpStatusCode.Unauthorized,
                await _api.Anonymous().PostAsJsonAsync("/api/auth/login", new { email = admin.Email, password = Password }));
        }

        [Fact]
        public async Task Invitation_to_suspended_organization_cannot_be_accepted() {
            var owner = await _api.RegisterOwnerAsync();
            var email = UniqueEmail();
            await EnsureOk(await owner.Client.PostAsJsonAsync("/api/invitations", new { email, role = "Employee" }));
            await factory.WithDbAsync(db => db.Organizations.Where(o => o.Id == owner.OrganizationId)
                .ExecuteUpdateAsync(s => s.SetProperty(o => o.IsActive, false)));

            AssertStatus(HttpStatusCode.Conflict, await _api.AcceptAsync(_api.LastInvitationToken(email)));
        }

        [Fact]
        public async Task Email_failure_keeps_invitation_and_reports_it() {
            var owner = await _api.RegisterOwnerAsync();
            factory.Emails.Fail = true;
            try {
                var res = await owner.Client.PostAsJsonAsync("/api/invitations", new { email = UniqueEmail(), role = "Employee" });
                await EnsureOk(res);
                Assert.False((await Body(res)).GetProperty("emailSent").GetBoolean());
            } finally {
                factory.Emails.Fail = false;
            }
        }

        [Fact]
        public async Task Invitation_email_escapes_organization_name() {
            var email = UniqueEmail("owner");
            var reg = await _api.Anonymous().PostAsJsonAsync("/api/auth/register", new {
                email, password = Password, fullName = "Eve", organizationName = "<script>alert(1)</script>"
            });
            await EnsureOk(reg);
            var owner = await _api.ToSessionAsync(reg, email);
            var invitee = UniqueEmail();
            await EnsureOk(await owner.Client.PostAsJsonAsync("/api/invitations", new { email = invitee, role = "Employee" }));

            var html = factory.Emails.To(invitee).Last().HtmlBody;
            Assert.DoesNotContain("<script>", html);
            Assert.Contains("&lt;script&gt;", html);
        }

        [Fact]
        public async Task Resend_is_throttled() {
            var owner = await _api.RegisterOwnerAsync();
            var created = await Body(await owner.Client.PostAsJsonAsync("/api/invitations", new { email = UniqueEmail(), role = "Employee" }));
            var id = created.GetProperty("invitation").GetProperty("id").GetGuid();
            AssertStatus(HttpStatusCode.Conflict, await owner.Client.PostAsync($"/api/invitations/{id}/resend", null));
        }
    }
}

using System.IdentityModel.Tokens.Jwt;
using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Security.Claims;
using System.Text;
using Microsoft.EntityFrameworkCore;
using Microsoft.IdentityModel.Tokens;
using Zezame.Tests.Infrastructure;
using static Zezame.Tests.Infrastructure.TestApi;

namespace Zezame.Tests {
    /// <summary>Fase 5 (roles y gestión de miembros) y bloqueos de seguridad de la Fase 4.</summary>
    [Collection(ApiCollection.Name)]
    public class MemberAndAuthorizationTests(ZezameApiFactory factory) {
        private readonly TestApi _api = new(factory);

        [Fact]
        public async Task Owner_changes_role_and_it_applies_on_the_next_request_with_the_same_token() {
            var owner = await _api.RegisterOwnerAsync(seatLimit: 10);
            var employee = await _api.AddMemberAsync(owner, "Employee");

            AssertStatus(HttpStatusCode.Forbidden,
                await employee.Client.PostAsJsonAsync("/api/projects", new { name = "P1" }));

            await EnsureOk(await owner.Client.PutAsJsonAsync($"/api/members/{employee.UserId}/role", new { role = "Manager" }));

            // Mismo JWT (con rol Employee dentro): el backend usa el rol real.
            await EnsureOk(await employee.Client.PostAsJsonAsync("/api/projects", new { name = "P1" }));
        }

        [Fact]
        public async Task Manipulated_role_claim_in_token_grants_nothing() {
            var owner = await _api.RegisterOwnerAsync(seatLimit: 10);
            var employee = await _api.AddMemberAsync(owner, "Employee");

            // Token firmado correctamente pero con rol Owner inventado.
            var forged = CreateToken(employee.UserId, employee.OrganizationId, "Owner", TimeSpan.FromMinutes(5));
            var client = factory.CreateClient();
            client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", forged);

            AssertStatus(HttpStatusCode.Forbidden, await client.GetAsync("/api/invitations"));
        }

        [Fact]
        public async Task Expired_access_token_is_rejected() {
            var owner = await _api.RegisterOwnerAsync();
            var expired = CreateToken(owner.UserId, owner.OrganizationId, "Owner", TimeSpan.FromMinutes(-5));
            var client = factory.CreateClient();
            client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", expired);

            AssertStatus(HttpStatusCode.Unauthorized, await client.GetAsync("/api/users/me"));
        }

        [Fact]
        public async Task Admin_cannot_escalate_privileges() {
            var owner = await _api.RegisterOwnerAsync(seatLimit: 10);
            var admin = await _api.AddMemberAsync(owner, "Admin");
            var otherAdmin = await _api.AddMemberAsync(owner, "Admin");
            var employee = await _api.AddMemberAsync(owner, "Employee");

            // A sí mismo, a otro Admin, al Owner, o conceder Admin/Owner: prohibido.
            AssertStatus(HttpStatusCode.BadRequest, await admin.Client.PutAsJsonAsync($"/api/members/{admin.UserId}/role", new { role = "Manager" }));
            AssertStatus(HttpStatusCode.Forbidden, await admin.Client.PutAsJsonAsync($"/api/members/{otherAdmin.UserId}/role", new { role = "Employee" }));
            AssertStatus(HttpStatusCode.Forbidden, await admin.Client.PutAsJsonAsync($"/api/members/{owner.UserId}/role", new { role = "Employee" }));
            AssertStatus(HttpStatusCode.Forbidden, await admin.Client.PostAsync($"/api/members/{owner.UserId}/deactivate", null));
            AssertStatus(HttpStatusCode.Forbidden, await admin.Client.PutAsJsonAsync($"/api/members/{employee.UserId}/role", new { role = "Admin" }));
            AssertStatus(HttpStatusCode.BadRequest, await admin.Client.PutAsJsonAsync($"/api/members/{employee.UserId}/role", new { role = "Owner" }));
            AssertStatus(HttpStatusCode.Forbidden, await admin.Client.PostAsJsonAsync("/api/members/transfer-ownership", new { newOwnerId = admin.UserId }));

            // Lo que sí puede: gestionar roles inferiores.
            await EnsureOk(await admin.Client.PutAsJsonAsync($"/api/members/{employee.UserId}/role", new { role = "Manager" }));
        }

        [Fact]
        public async Task Owner_is_protected_and_can_transfer_ownership() {
            var owner = await _api.RegisterOwnerAsync(seatLimit: 10);
            var admin = await _api.AddMemberAsync(owner, "Admin");

            AssertStatus(HttpStatusCode.BadRequest, await owner.Client.PostAsync($"/api/members/{owner.UserId}/deactivate", null));

            await EnsureOk(await owner.Client.PostAsJsonAsync("/api/members/transfer-ownership", new { newOwnerId = admin.UserId }));

            var members = await Body(await admin.Client.GetAsync("/api/members"));
            string RoleOf(Guid id) => members.EnumerateArray().Single(m => m.GetProperty("id").GetGuid() == id).GetProperty("role").GetString()!;
            Assert.Equal("Owner", RoleOf(admin.UserId));
            Assert.Equal("Admin", RoleOf(owner.UserId));

            // El antiguo Owner (ahora Admin) ya no puede tocar al nuevo Owner.
            AssertStatus(HttpStatusCode.Forbidden, await owner.Client.PostAsync($"/api/members/{admin.UserId}/deactivate", null));
        }

        [Fact]
        public async Task Members_of_another_organization_are_invisible() {
            var ownerA = await _api.RegisterOwnerAsync(seatLimit: 10);
            var ownerB = await _api.RegisterOwnerAsync(seatLimit: 10);
            var employeeB = await _api.AddMemberAsync(ownerB, "Employee");

            var listA = await Body(await ownerA.Client.GetAsync("/api/members"));
            Assert.DoesNotContain(listA.EnumerateArray(), m => m.GetProperty("id").GetGuid() == employeeB.UserId);
            AssertStatus(HttpStatusCode.NotFound, await ownerA.Client.PutAsJsonAsync($"/api/members/{employeeB.UserId}/role", new { role = "Manager" }));
            AssertStatus(HttpStatusCode.NotFound, await ownerA.Client.PostAsync($"/api/members/{employeeB.UserId}/deactivate", null));
        }

        [Fact]
        public async Task Reactivation_requires_a_free_seat() {
            var owner = await _api.RegisterOwnerAsync(seatLimit: 2);
            var employee = await _api.AddMemberAsync(owner, "Employee");
            await EnsureOk(await owner.Client.PostAsync($"/api/members/{employee.UserId}/deactivate", null));

            // La plaza liberada se ocupa con una invitación.
            await EnsureOk(await owner.Client.PostAsJsonAsync("/api/invitations", new { email = UniqueEmail(), role = "Employee" }));

            AssertStatus(HttpStatusCode.Conflict, await owner.Client.PostAsync($"/api/members/{employee.UserId}/reactivate", null));
        }

        [Fact]
        public async Task Employee_cannot_list_or_manage_members() {
            var owner = await _api.RegisterOwnerAsync(seatLimit: 10);
            var employee = await _api.AddMemberAsync(owner, "Employee");
            var manager = await _api.AddMemberAsync(owner, "Manager");

            AssertStatus(HttpStatusCode.Forbidden, await employee.Client.GetAsync("/api/members"));
            await EnsureOk(await manager.Client.GetAsync("/api/members"));
            AssertStatus(HttpStatusCode.Forbidden, await manager.Client.PostAsync($"/api/members/{employee.UserId}/deactivate", null));
        }

        [Fact]
        public async Task Suspended_organization_blocks_existing_sessions() {
            var owner = await _api.RegisterOwnerAsync();
            await factory.WithDbAsync(db => db.Organizations.Where(o => o.Id == owner.OrganizationId)
                .ExecuteUpdateAsync(s => s.SetProperty(o => o.IsActive, false)));

            AssertStatus(HttpStatusCode.Unauthorized, await owner.Client.GetAsync("/api/users/me"));
        }

        [Fact]
        public async Task Manual_time_entry_cannot_reference_another_organizations_project() {
            var ownerA = await _api.RegisterOwnerAsync();
            var ownerB = await _api.RegisterOwnerAsync();
            var projectB = await Body(await ownerB.Client.PostAsJsonAsync("/api/projects", new { name = "Secreto B" }));

            var res = await ownerA.Client.PostAsJsonAsync("/api/timeEntries/createManual", new {
                startTime = DateTime.UtcNow.AddHours(-2), endTime = DateTime.UtcNow.AddHours(-1),
                projectId = projectB.GetProperty("id").GetGuid()
            });
            AssertStatus(HttpStatusCode.NotFound, res);
        }

        [Fact]
        public async Task Password_reset_email_contains_a_working_link() {
            var owner = await _api.RegisterOwnerAsync();
            await EnsureOk(await _api.Anonymous().PostAsJsonAsync("/api/auth/forgot-password", new { email = owner.Email }));

            var mail = factory.Emails.To(owner.Email).Last();
            Assert.Contains("contraseña", mail.Subject);
            var token = Uri.UnescapeDataString(System.Text.RegularExpressions.Regex
                .Match(mail.TextBody, @"reset-password\?token=([A-Za-z0-9_\-%]+)").Groups[1].Value);

            await EnsureOk(await _api.Anonymous().PostAsJsonAsync("/api/auth/reset-password", new { token, newPassword = "NuevaPass1" }));
            await _api.LoginAsync(owner.Email, "NuevaPass1");
        }

        [Fact]
        public async Task Validation_errors_return_a_readable_message() {
            var owner = await _api.RegisterOwnerAsync();
            var res = await owner.Client.PostAsJsonAsync("/api/invitations", new { email = "no-es-email", role = "Employee" });
            AssertStatus(HttpStatusCode.BadRequest, res);
            Assert.Equal("El email no es válido.", await MessageOf(res));
        }

        private static string CreateToken(Guid userId, Guid orgId, string role, TimeSpan lifetime) {
            var key = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(ZezameApiFactory.JwtKey));
            var now = DateTime.UtcNow;
            var token = new JwtSecurityToken(
                issuer: "zezame-api", audience: "zezame-spa",
                claims: [
                    new Claim(JwtRegisteredClaimNames.Sub, userId.ToString()),
                    new Claim(ClaimTypes.Role, role),
                    new Claim("org_id", orgId.ToString())
                ],
                notBefore: now.Add(lifetime) < now ? now.Add(lifetime).AddMinutes(-10) : now,
                expires: now.Add(lifetime),
                signingCredentials: new SigningCredentials(key, SecurityAlgorithms.HmacSha256));
            return new JwtSecurityTokenHandler().WriteToken(token);
        }
    }
}

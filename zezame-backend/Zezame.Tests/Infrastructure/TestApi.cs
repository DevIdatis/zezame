using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.RegularExpressions;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Zezame.Domain.Entities;

namespace Zezame.Tests.Infrastructure {
    public sealed record Session(HttpClient Client, Guid UserId, Guid OrganizationId, string Email, string AccessToken, string RefreshToken);

    /// <summary>Atajos de alto nivel sobre la API para escribir escenarios legibles.</summary>
    public sealed partial class TestApi(ZezameApiFactory factory) {
        public const string Password = "Passw0rd!x";
        public static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

        public ZezameApiFactory Factory => factory;

        public HttpClient Anonymous() => factory.CreateClient();

        public static string UniqueEmail(string prefix = "u") => $"{prefix}-{Guid.NewGuid():N}@test.local";

        public async Task<Session> RegisterOwnerAsync(int? seatLimit = null) {
            var email = UniqueEmail("owner");
            var res = await Anonymous().PostAsJsonAsync("/api/auth/register", new {
                email, password = Password, fullName = "Olivia Owner", organizationName = "Org " + Guid.NewGuid().ToString("N")[..6]
            });
            await EnsureOk(res);
            var session = await ToSessionAsync(res, email);
            if (seatLimit is int limit)
                await SetSeatsAsync(session.OrganizationId, limit);
            return session;
        }

        /// <summary>Fija las plazas de la suscripción directamente en BD (asignación manual).</summary>
        public Task SetSeatsAsync(Guid organizationId, int seats)
            => factory.WithDbAsync(db => db.Subscriptions.Where(x => x.OrganizationId == organizationId)
                .ExecuteUpdateAsync(x => x.SetProperty(v => v.Seats, seats)));

        /// <summary>Cambia de plan con el servicio de dominio (lo que harán los webhooks de pago).</summary>
        public async Task ChangePlanAsync(Guid organizationId, Zezame.Api.Services.ChangePlanCommand cmd) {
            using var scope = factory.Services.CreateScope();
            var service = scope.ServiceProvider.GetRequiredService<Zezame.Api.Services.SubscriptionService>();
            await service.ChangePlanAsync(organizationId, cmd);
        }

        /// <summary>Invita y acepta: devuelve la sesión del nuevo miembro con ese rol.</summary>
        public async Task<Session> AddMemberAsync(Session inviter, string role) {
            var email = UniqueEmail(role.ToLowerInvariant());
            await EnsureOk(await inviter.Client.PostAsJsonAsync("/api/invitations", new { email, role }));
            var res = await Anonymous().PostAsJsonAsync("/api/auth/accept-invitation",
                new { token = LastInvitationToken(email), fullName = $"{role} Person", password = Password });
            await EnsureOk(res);
            return await ToSessionAsync(res, email);
        }

        public async Task<Session> LoginAsync(string email, string password = Password) {
            var res = await Anonymous().PostAsJsonAsync("/api/auth/login", new { email, password });
            await EnsureOk(res);
            return await ToSessionAsync(res, email);
        }

        /// <summary>
        /// Crea un administrador de plataforma (sin organización) directamente en BD, como hace
        /// el comando del Migrator, e inicia sesión. Devuelve un cliente autenticado.
        /// </summary>
        public async Task<(HttpClient Client, Guid UserId, string Email)> CreatePlatformAdminAsync() {
            var email = UniqueEmail("platform");
            var user = new User {
                Email = email, FullName = "Paula Plataforma", PasswordHash = BCrypt.Net.BCrypt.HashPassword(Password),
                IsPlatformAdmin = true, IsActive = true, EmailConfirmed = true, OrganizationId = null,
            };
            await factory.WithDbAsync(async db => { db.Users.Add(user); await db.SaveChangesAsync(); });
            var res = await Anonymous().PostAsJsonAsync("/api/auth/login", new { email, password = Password });
            await EnsureOk(res);
            var token = (await Body(res)).GetProperty("token").GetString()!;
            var client = factory.CreateClient();
            client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);
            return (client, user.Id, email);
        }

        public string LastInvitationToken(string email) {
            var mail = factory.Emails.To(email).LastOrDefault()
                ?? throw new InvalidOperationException($"No hay email para {email}");
            var match = TokenRegex().Match(mail.TextBody);
            if (!match.Success) throw new InvalidOperationException("El email no contiene enlace con token");
            return Uri.UnescapeDataString(match.Groups[1].Value);
        }

        public Task<HttpResponseMessage> AcceptAsync(string token, string? fullName = "Nueva Persona", string password = Password)
            => Anonymous().PostAsJsonAsync("/api/auth/accept-invitation", new { token, fullName, password });

        public async Task<Session> ToSessionAsync(HttpResponseMessage res, string email) {
            var body = await res.Content.ReadFromJsonAsync<JsonElement>(Json);
            var token = body.GetProperty("token").GetString()!;
            var refresh = RefreshCookie(res) ?? throw new InvalidOperationException("La respuesta no trae la cookie del refresh token");
            var claims = new System.IdentityModel.Tokens.Jwt.JwtSecurityTokenHandler().ReadJwtToken(token).Claims.ToList();
            var client = factory.CreateClient();
            client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);
            return new Session(client,
                Guid.Parse(claims.First(c => c.Type == "sub").Value),
                Guid.Parse(claims.First(c => c.Type == "org_id").Value),
                email, token, refresh);
        }

        /// <summary>Valor de la cookie del refresh token en la respuesta (null si no viene o se borra).</summary>
        public static string? RefreshCookie(HttpResponseMessage res) {
            var header = SetCookieHeader(res);
            if (header is null) return null;
            var value = header.Split(';')[0][(Zezame.Api.Security.RefreshTokenCookie.Name.Length + 1)..];
            return string.IsNullOrEmpty(value) ? null : Uri.UnescapeDataString(value);
        }

        public static string? SetCookieHeader(HttpResponseMessage res)
            => res.Headers.TryGetValues("Set-Cookie", out var values)
                ? values.FirstOrDefault(v => v.StartsWith(Zezame.Api.Security.RefreshTokenCookie.Name + "="))
                : null;

        public static async Task EnsureOk(HttpResponseMessage res) {
            if (!res.IsSuccessStatusCode)
                throw new Xunit.Sdk.XunitException(
                    $"{(int)res.StatusCode} {res.RequestMessage?.Method} {res.RequestMessage?.RequestUri}: {await res.Content.ReadAsStringAsync()}");
        }

        public static async Task<string> MessageOf(HttpResponseMessage res)
            => (await res.Content.ReadFromJsonAsync<JsonElement>(Json)).GetProperty("message").GetString() ?? "";

        public static async Task<JsonElement> Body(HttpResponseMessage res)
            => await res.Content.ReadFromJsonAsync<JsonElement>(Json);

        public static void AssertStatus(HttpStatusCode expected, HttpResponseMessage res)
            => Assert.True(res.StatusCode == expected,
                $"Esperado {(int)expected}, obtenido {(int)res.StatusCode}: {res.Content.ReadAsStringAsync().Result}");

        public async Task<Invitation> GetInvitationAsync(string email) {
            Invitation? inv = null;
            await factory.WithDbAsync(async db => inv = await db.Invitations.AsNoTracking()
                .Where(i => i.Email == email).OrderByDescending(i => i.CreatedAt).FirstAsync());
            return inv!;
        }

        [GeneratedRegex(@"token=([A-Za-z0-9_\-%]+)")]
        private static partial Regex TokenRegex();
    }
}

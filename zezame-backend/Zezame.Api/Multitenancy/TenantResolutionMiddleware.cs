using System.Security.Claims;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Zezame.Api.Security;
using Zezame.Domain.Interfaces;
using Zezame.Infrastructure.Persistence;

namespace Zezame.Api.Multitenancy {
    /// <summary>
    /// Valida la sesión y resuelve la organización (tenant) de cada petición
    /// autenticada. Se ejecuta DESPUÉS de la autenticación y ANTES de la autorización.
    ///
    /// El JWT solo identifica al usuario (sub). Rol, organización y estado se leen de
    /// la base de datos en cada petición (una consulta por clave primaria), de forma que:
    /// - desactivar un usuario o suspender su organización corta el acceso al instante;
    /// - un cambio de rol se aplica en la siguiente petición (las policies usan el rol real);
    /// - manipular claims del token no sirve de nada aunque se conociera la clave.
    /// </summary>
    public class TenantResolutionMiddleware(RequestDelegate next) {
        private const string RoleNumericClaim = "role";
        // Claim de confianza para la política RequirePlatformAdmin: solo lo emite este middleware.
        public const string PlatformAdminClaim = "platform_admin";
        private const string TokenPlatformAdminClaim = "is_platform_admin";

        public async Task InvokeAsync(HttpContext context, ITenantContext tenant, ZezameDbContext db) {
            var principal = context.User;
            if (principal.Identity?.IsAuthenticated != true || principal.Identity is not ClaimsIdentity identity) {
                await next(context);
                return;
            }

            if (!Guid.TryParse(principal.FindFirst(ClaimTypes.NameIdentifier)?.Value, out var userId)) {
                await RejectAsync(context, "Sesión no válida.");
                return;
            }

            // BL-36: el token pertenece a una sesión; si se cerró (logout, cambio de contraseña,
            // «cerrar las demás sesiones», desactivación) el token deja de valer al momento.
            // Los tokens sin sesión son anteriores a BL-36 y caducan solos en 15 minutos.
            var sessionId = SessionClaims.Of(principal);
            var now = DateTime.UtcNow;
            var state = await db.Users
                .AsNoTracking()
                .Where(u => u.Id == userId)
                .Select(u => new {
                    SessionOpen = sessionId == null || db.RefreshTokens.Any(t =>
                        t.UserId == userId && t.SessionId == sessionId && t.RevokedAt == null && t.ExpiresAt > now),
                    u.IsActive,
                    u.Role,
                    u.OrganizationId,
                    u.IsPlatformAdmin,
                    OrganizationActive = u.Organization != null && u.Organization.IsActive && !u.Organization.IsDeleted
                })
                .FirstOrDefaultAsync(context.RequestAborted);

            if (state is null || !state.IsActive) {
                await RejectAsync(context, "La cuenta está desactivada o no existe.");
                return;
            }
            if (!state.SessionOpen) {
                // Cerrar sesión con un token ya revocado no es un error: se deja pasar sin usuario
                // para que la API borre la cookie igualmente.
                if (context.Request.Path.StartsWithSegments("/api/auth/logout")) {
                    context.User = new ClaimsPrincipal(new ClaimsIdentity());
                    await next(context);
                    return;
                }
                await RejectAsync(context, "La sesión se ha cerrado. Vuelve a iniciar sesión.");
                return;
            }
            if (state.OrganizationId is not null && !state.OrganizationActive) {
                await RejectAsync(context, "La organización está desactivada.");
                return;
            }

            // Sustituye los claims de rol del token por el rol vigente.
            foreach (var claim in identity.FindAll(c => c.Type is ClaimTypes.Role or RoleNumericClaim
                         or PlatformAdminClaim or TokenPlatformAdminClaim).ToList())
                identity.RemoveClaim(claim);
            if (state.OrganizationId is not null) {
                identity.AddClaim(new Claim(ClaimTypes.Role, state.Role.ToString()));
                identity.AddClaim(new Claim(RoleNumericClaim, ((int)state.Role).ToString()));
            }

            if (state.IsPlatformAdmin)
                identity.AddClaim(new Claim(PlatformAdminClaim, "true"));

            tenant.SetTenant(state.OrganizationId, state.IsPlatformAdmin);
            await next(context);
        }

        private static async Task RejectAsync(HttpContext context, string message) {
            context.Response.StatusCode = StatusCodes.Status401Unauthorized;
            context.Response.ContentType = "application/json";
            await context.Response.WriteAsync(JsonSerializer.Serialize(new {
                statusCode = 401,
                message,
                traceId = context.TraceIdentifier
            }));
        }
    }
}

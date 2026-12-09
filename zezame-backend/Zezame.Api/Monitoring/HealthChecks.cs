using System.Text.Json;
using Microsoft.AspNetCore.Diagnostics.HealthChecks;
using Microsoft.Extensions.Diagnostics.HealthChecks;
using Zezame.Infrastructure.Persistence;

namespace Zezame.Api.Monitoring {
    /// <summary>La base de datos responde (si no, la API no puede atender peticiones).</summary>
    public sealed class DatabaseHealthCheck(ZezameDbContext db) : IHealthCheck {
        public async Task<HealthCheckResult> CheckHealthAsync(HealthCheckContext context, CancellationToken ct = default) {
            try {
                return await db.Database.CanConnectAsync(ct)
                    ? HealthCheckResult.Healthy("Base de datos accesible")
                    : HealthCheckResult.Unhealthy("No se puede conectar con la base de datos");
            } catch (Exception ex) {
                return HealthCheckResult.Unhealthy("Error al conectar con la base de datos", ex);
            }
        }
    }

    /// <summary>
    /// Envío de emails: «Degraded» si el último envío falló (recuperar contraseña, invitaciones y
    /// verificación dejan de llegar). No marca la API como caída: sigue funcionando sin email.
    /// </summary>
    public sealed class EmailHealthCheck(EmailDeliveryMonitor monitor) : IHealthCheck {
        public Task<HealthCheckResult> CheckHealthAsync(HealthCheckContext context, CancellationToken ct = default) {
            var data = new Dictionary<string, object> {
                ["sent"] = monitor.Sent,
                ["failed"] = monitor.Failed,
                ["lastSuccessAt"] = monitor.LastSuccessAt?.ToString("O") ?? "",
                ["lastFailureAt"] = monitor.LastFailureAt?.ToString("O") ?? "",
            };
            return Task.FromResult(monitor.IsFailing
                ? HealthCheckResult.Degraded($"El último envío de email falló ({monitor.LastErrorType})", data: data)
                : HealthCheckResult.Healthy("Sin fallos de envío recientes", data));
        }
    }

    public static class HealthEndpoints {
        public const string ReadyTag = "ready";

        /// <summary>
        /// /health/live: el proceso responde (sin dependencias), para reinicios automáticos.
        /// /health/ready: base de datos y email, para balanceadores y monitorización externa.
        /// Degraded responde 200 (sigue atendiendo); Unhealthy, 503.
        /// </summary>
        public static void MapZezameHealth(this WebApplication app) {
            app.MapHealthChecks("/health/live", new HealthCheckOptions {
                Predicate = _ => false,
                ResponseWriter = WriteJson,
            }).DisableRateLimiting();
            app.MapHealthChecks("/health/ready", new HealthCheckOptions {
                Predicate = c => c.Tags.Contains(ReadyTag),
                ResponseWriter = WriteJson,
            }).DisableRateLimiting();
        }

        private static Task WriteJson(HttpContext ctx, HealthReport report) {
            ctx.Response.ContentType = "application/json; charset=utf-8";
            ctx.Response.Headers.CacheControl = "no-store";
            var body = new {
                status = report.Status.ToString(),
                durationMs = (int)report.TotalDuration.TotalMilliseconds,
                checks = report.Entries.ToDictionary(
                    e => e.Key,
                    e => new { status = e.Value.Status.ToString(), description = e.Value.Description, data = e.Value.Data }),
            };
            return ctx.Response.WriteAsync(JsonSerializer.Serialize(body, new JsonSerializerOptions(JsonSerializerDefaults.Web)));
        }
    }
}

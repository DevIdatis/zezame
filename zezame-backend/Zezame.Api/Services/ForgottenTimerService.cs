using Zezame.Api.Email;
using Zezame.Domain.Entities;
using Zezame.Domain.Interfaces;

namespace Zezame.Api.Services {
    public sealed class ReminderOptions {
        public const string Section = "Reminders";
        /// <summary>Horas con el mismo registro abierto a partir de las que se avisa (por defecto 10).</summary>
        public double ForgottenTimerHours { get; set; } = 10;
    }

    public sealed record ReminderSettingsDto(double ForgottenTimerHours);

    /// <summary>
    /// BL-31 (MA-14): avisa a quien lleva demasiadas horas con el temporizador en marcha (o en
    /// pausa) por si se le olvidó pararlo, para que no queden horas falsas. Un solo aviso por
    /// registro abierto: notificación en la aplicación y email (best-effort).
    /// </summary>
    public class ForgottenTimerService(
        ITimeEntryRepository entries,
        INotificationRepository notificationRepo,
        NotificationService notifications,
        IEmailSender email,
        IConfiguration cfg,
        ILogger<ForgottenTimerService> logger) {

        public const string Title = "¿Se te olvidó el temporizador?";

        public double ThresholdHours {
            get {
                var hours = cfg.GetSection(ReminderOptions.Section).Get<ReminderOptions>()?.ForgottenTimerHours ?? 10;
                return hours > 0 ? hours : 10;
            }
        }

        private string FrontendUrl => (cfg["FrontendUrl"] ?? "http://localhost:4200").TrimEnd('/');

        /// <summary>Envía los avisos pendientes. Devuelve cuántas personas se avisaron.</summary>
        public async Task<int> RemindAsync(DateTime nowUtc) {
            var cutoff = nowUtc.AddHours(-ThresholdHours);
            var sent = 0;
            // Si una persona tuviera más de un registro abierto, basta con el más antiguo.
            foreach (var entry in (await entries.GetOpenStartedBeforeAsync(cutoff))
                         .GroupBy(e => e.UserId).Select(g => g.OrderBy(e => e.StartTime).First())) {
                var user = entry.User;
                if (user is null || !user.IsActive || user.RemovedAt is not null) continue;
                // Un aviso por registro abierto: si ya se envió desde que empezó, no se repite.
                if (await notificationRepo.ExistsSinceAsync(user.Id, Title, entry.StartTime)) continue;

                var elapsed = Duration(nowUtc - entry.StartTime);
                var paused = entry.Type == EntryType.Break;
                var message = paused
                    ? $"Llevas {elapsed} en pausa. Si ya terminaste, detén el temporizador y corrige la hora de fin desde el calendario."
                    : $"Llevas {elapsed} con el temporizador en marcha. Si se te olvidó pararlo, detenlo y corrige la hora de fin desde el calendario.";
                // Categoría Timer (para filtrar); el email lo envía este servicio con su propia plantilla.
                await notifications.NotifyAsync(user.Id, Title, message, NotificationType.Activity,
                    NotificationCategory.Timer, sendEmail: false);

                // BL-35: el email solo si la persona lo quiere (por defecto, sí).
                if (NotificationPreferences.WantsEmail(user, NotificationCategory.Timer)) try {
                    await email.SendAsync(EmailTemplates.ForgottenTimer(user.Email, user.FullName, elapsed, paused, $"{FrontendUrl}/dashboard"));
                } catch (Exception ex) {
                    // El aviso en la aplicación ya está guardado; el email es un extra.
                    logger.LogWarning(ex, "No se pudo enviar el email de temporizador olvidado a {UserId}", user.Id);
                }
                sent++;
            }
            if (sent > 0) logger.LogInformation("Avisos de temporizador olvidado enviados: {Count}", sent);
            return sent;
        }

        /// <summary>«10 h 05 min» (o «2 días y 3 h» si pasa de un día).</summary>
        public static string Duration(TimeSpan span) {
            var totalMinutes = (int)Math.Floor(span.TotalMinutes);
            var hours = totalMinutes / 60;
            if (hours >= 48) return $"{hours / 24} días y {hours % 24} h";
            return $"{hours} h {totalMinutes % 60:00} min";
        }
    }

    /// <summary>Revisa cada 10 minutos si hay temporizadores olvidados.</summary>
    public sealed class ForgottenTimerJob(IServiceScopeFactory scopes, ILogger<ForgottenTimerJob> logger) : BackgroundService {
        protected override async Task ExecuteAsync(CancellationToken stoppingToken) {
            await Task.Delay(TimeSpan.FromMinutes(1), stoppingToken);
            using var timer = new PeriodicTimer(TimeSpan.FromMinutes(10));
            do {
                try {
                    using var scope = scopes.CreateScope();
                    await scope.ServiceProvider.GetRequiredService<ForgottenTimerService>().RemindAsync(DateTime.UtcNow);
                } catch (Exception ex) when (ex is not OperationCanceledException) {
                    logger.LogError(ex, "Fallo al revisar temporizadores olvidados");
                }
            } while (await timer.WaitForNextTickAsync(stoppingToken));
        }
    }
}

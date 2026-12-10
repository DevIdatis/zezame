using Zezame.Api.Email;
using Zezame.Api.Models.DTOs;
using Zezame.Domain.Entities;
using Zezame.Domain.Interfaces;

namespace Zezame.Api.Services {
    /// <summary>
    /// BL-35: de qué trata un aviso, para decidir si además se envía por email.
    /// En la campana se ven siempre todos; el email es lo que cada persona elige.
    /// </summary>
    public enum NotificationCategory {
        /// <summary>Bienvenida y similares: nunca por email.</summary>
        General,
        /// <summary>Temporizador olvidado (BL-31). Por defecto, sí.</summary>
        Timer,
        /// <summary>Correcciones de tiempo: por aprobar, resueltas o hechas por un responsable. Por defecto, sí.</summary>
        Corrections,
        /// <summary>Tareas asignadas y altas o bajas en proyectos. Por defecto, no.</summary>
        Tasks,
        /// <summary>Equipo: invitaciones aceptadas, cambios de rol, propiedad. Por defecto, no.</summary>
        Team,
        /// <summary>Seguridad de la cuenta: siempre por email, no se puede desactivar.</summary>
        Security,
    }

    /// <summary>Emails que quiere recibir la persona (BL-35). Seguridad no se puede desactivar.</summary>
    public record NotificationPreferencesDto(bool Timer, bool Corrections, bool Tasks, bool Team);

    public static class NotificationPreferences {
        private static readonly string[] Defaults = [nameof(NotificationCategory.Timer), nameof(NotificationCategory.Corrections)];

        /// <summary>¿Se envía también por email este tipo de aviso a esta persona?</summary>
        public static bool WantsEmail(User user, NotificationCategory category) => category switch {
            NotificationCategory.Security => true,
            NotificationCategory.General => false,
            _ => (user.EmailNotifications ?? Defaults).Contains(category.ToString()),
        };

        public static NotificationPreferencesDto Of(User user) => new(
            WantsEmail(user, NotificationCategory.Timer),
            WantsEmail(user, NotificationCategory.Corrections),
            WantsEmail(user, NotificationCategory.Tasks),
            WantsEmail(user, NotificationCategory.Team));

        public static void Apply(User user, NotificationPreferencesDto dto) {
            var on = new List<string>();
            if (dto.Timer) on.Add(nameof(NotificationCategory.Timer));
            if (dto.Corrections) on.Add(nameof(NotificationCategory.Corrections));
            if (dto.Tasks) on.Add(nameof(NotificationCategory.Tasks));
            if (dto.Team) on.Add(nameof(NotificationCategory.Team));
            user.EmailNotifications = [.. on];
        }
    }

    public class NotificationService(
        INotificationRepository repo,
        IUserRepository users,
        IEmailSender email,
        IConfiguration cfg,
        ILogger<NotificationService> logger) {

        public async Task<IEnumerable<NotificationDto>> GetMineAsync(Guid userId)
            => (await repo.GetByUserAsync(userId)).Select(MapToDto);

        public Task<int> UnreadCountAsync(Guid userId) => repo.GetUnreadCountAsync(userId);

        public Task<bool> MarkReadAsync(Guid id, Guid userId) => repo.MarkReadAsync(id, userId);

        public Task<int> MarkAllReadAsync(Guid userId) => repo.MarkAllReadAsync(userId);

        public Task<bool> DeleteAsync(Guid id, Guid userId) => repo.DeleteForUserAsync(id, userId);

        private string FrontendUrl => (cfg["FrontendUrl"] ?? "http://localhost:4200").TrimEnd('/');

        // Helper usado por otros servicios para generar notificaciones: siempre en la campana
        // y, si la persona lo quiere para esa categoría, también por email (BL-35).
        // No debe romper la operación principal si algo falla al notificar.
        public async Task NotifyAsync(Guid userId, string title, string message, NotificationType type,
            NotificationCategory category = NotificationCategory.General) {
            try {
                await repo.AddAsync(new Notification {
                    UserId = userId,
                    Title = title,
                    Message = message,
                    Type = type
                });
            } catch (Exception ex) {
                // Notificar es best-effort; nunca debe tumbar el flujo que la origina.
                logger.LogWarning(ex, "No se pudo guardar el aviso para {UserId}", userId);
            }

            if (category == NotificationCategory.General) return;
            try {
                var user = await users.GetByIdAsync(userId);
                if (user is null || !user.IsActive || user.RemovedAt is not null) return;
                if (!NotificationPreferences.WantsEmail(user, category)) return;
                var link = category == NotificationCategory.Security ? $"{FrontendUrl}/dashboard/settings?tab=security" : $"{FrontendUrl}/dashboard";
                await email.SendAsync(EmailTemplates.Notification(user.Email, user.FullName, title, message, link,
                    canTurnOff: category != NotificationCategory.Security, settingsUrl: $"{FrontendUrl}/dashboard/settings?tab=notifications"));
            } catch (Exception ex) {
                logger.LogWarning(ex, "No se pudo enviar por email el aviso a {UserId}", userId);
            }
        }

        private static NotificationDto MapToDto(Notification n)
            => new(n.Id, n.Title, n.Message, n.Type.ToString(), n.IsRead, n.CreatedAt);
    }
}

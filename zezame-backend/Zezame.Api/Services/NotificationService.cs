using Zezame.Api.Email;
using Zezame.Api.Models.DTOs;
using Zezame.Domain.Entities;
using Zezame.Domain.Interfaces;

namespace Zezame.Api.Services {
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

        public const int MaxPageSize = 50;

        /// <summary>Página de notificaciones, de la más reciente a la más antigua, con filtros.</summary>
        public async Task<NotificationPageDto> GetPageAsync(Guid userId, int page, int pageSize, bool unreadOnly, NotificationCategory? category) {
            page = Math.Max(1, page);
            pageSize = Math.Clamp(pageSize, 1, MaxPageSize);
            var (items, total) = await repo.GetPageAsync(userId, unreadOnly, category, (page - 1) * pageSize, pageSize);
            return new NotificationPageDto(items.Select(MapToDto).ToList(), total, page, pageSize, await repo.GetUnreadCountAsync(userId));
        }

        public Task<bool> MarkUnreadAsync(Guid id, Guid userId) => repo.MarkUnreadAsync(id, userId);

        /// <summary>Marca como leídas, no leídas o borra varias a la vez. Devuelve cuántas cambiaron.</summary>
        public Task<int> BulkAsync(Guid userId, NotificationBulkDto dto) {
            var ids = (dto.Ids ?? []).Distinct().Take(200).ToList();
            return dto.Action switch {
                "read" => repo.SetReadAsync(ids, userId, true),
                "unread" => repo.SetReadAsync(ids, userId, false),
                "delete" => repo.DeleteManyForUserAsync(ids, userId),
                _ => throw new ArgumentException("Acción no válida (usa read, unread o delete)."),
            };
        }

        /// <summary>Adónde lleva un aviso si quien lo crea no dice otra cosa.</summary>
        public static string? DefaultLink(NotificationCategory category) => category switch {
            NotificationCategory.Security => "/dashboard/settings?tab=security",
            NotificationCategory.Timer => "/dashboard",
            NotificationCategory.Corrections => "/dashboard/calendar",
            NotificationCategory.Tasks => "/dashboard/projects",
            // Equipo: solo quien gestiona ve esa página; el enlace se da al crear el aviso.
            _ => null,
        };

        public Task<int> UnreadCountAsync(Guid userId) => repo.GetUnreadCountAsync(userId);

        public Task<bool> MarkReadAsync(Guid id, Guid userId) => repo.MarkReadAsync(id, userId);

        public Task<int> MarkAllReadAsync(Guid userId) => repo.MarkAllReadAsync(userId);

        public Task<bool> DeleteAsync(Guid id, Guid userId) => repo.DeleteForUserAsync(id, userId);

        private string FrontendUrl => (cfg["FrontendUrl"] ?? "http://localhost:4200").TrimEnd('/');

        // Helper usado por otros servicios para generar notificaciones: siempre en la campana
        // y, si la persona lo quiere para esa categoría, también por email (BL-35).
        // No debe romper la operación principal si algo falla al notificar.
        // link: ruta de la aplicación (por defecto, la de su categoría). sendEmail: false si quien
        // avisa envía su propio email (temporizador olvidado).
        public async Task NotifyAsync(Guid userId, string title, string message, NotificationType type,
            NotificationCategory category = NotificationCategory.General, string? link = null, bool sendEmail = true) {
            link ??= DefaultLink(category);
            try {
                await repo.AddAsync(new Notification {
                    UserId = userId,
                    Title = title,
                    Message = message,
                    Type = type,
                    Category = category,
                    Link = link,
                });
            } catch (Exception ex) {
                // Notificar es best-effort; nunca debe tumbar el flujo que la origina.
                logger.LogWarning(ex, "No se pudo guardar el aviso para {UserId}", userId);
            }

            if (category == NotificationCategory.General || !sendEmail) return;
            try {
                var user = await users.GetByIdAsync(userId);
                if (user is null || !user.IsActive || user.RemovedAt is not null) return;
                if (!NotificationPreferences.WantsEmail(user, category)) return;
                var url = $"{FrontendUrl}{link ?? "/dashboard"}";
                await email.SendAsync(EmailTemplates.Notification(user.Email, user.FullName, title, message, url,
                    canTurnOff: category != NotificationCategory.Security, settingsUrl: $"{FrontendUrl}/dashboard/settings?tab=notifications"));
            } catch (Exception ex) {
                logger.LogWarning(ex, "No se pudo enviar por email el aviso a {UserId}", userId);
            }
        }

        private static NotificationDto MapToDto(Notification n)
            => new(n.Id, n.Title, n.Message, n.Type.ToString(), n.IsRead, n.CreatedAt, n.Category.ToString(), n.Link);
    }
}

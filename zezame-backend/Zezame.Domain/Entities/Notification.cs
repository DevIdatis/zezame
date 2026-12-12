using Zezame.Domain.Base;

namespace Zezame.Domain.Entities {
    public enum NotificationType {
        Info,
        Welcome,
        Activity,
        Project
    }

    /// <summary>
    /// BL-35: de qué trata un aviso. Decide si además se envía por email y sirve para filtrar
    /// en la página de notificaciones. En la campana se ven siempre todos.
    /// </summary>
    public enum NotificationCategory {
        /// <summary>Bienvenida, cumpleaños y similares: nunca por email.</summary>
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

    public class Notification : BaseEntity {
        public Guid UserId { get; set; }
        public User User { get; set; } = null!;
        public string Title { get; set; } = null!;
        public string Message { get; set; } = null!;
        public NotificationType Type { get; set; } = NotificationType.Info;
        public bool IsRead { get; set; } = false;
        public NotificationCategory Category { get; set; } = NotificationCategory.General;
        /// <summary>Ruta de la aplicación a la que lleva el aviso (p. ej. /dashboard/calendar).</summary>
        public string? Link { get; set; }
    }
}

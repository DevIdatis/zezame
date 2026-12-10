using Zezame.Domain.Base;

namespace Zezame.Domain.Entities {
    /// <summary>
    /// Tenant raíz del SaaS. Cada usuario y cada recurso de negocio pertenece a una
    /// organización; el aislamiento se aplica con el Global Query Filter de EF Core.
    /// </summary>
    public class Organization : BaseEntity {
        public string Name { get; set; } = null!;
        // Una organización desactivada/suspendida bloquea el acceso de sus usuarios.
        public bool IsActive { get; set; } = true;

        // Jornada semanal de la organización en minutos por día (lunes..domingo). Ver WorkWeek.
        public int[] WorkWeekMinutes { get; set; } = WorkWeek.Default;

        // BL-30: si está activo, las correcciones de Employee y Manager (entradas manuales,
        // ediciones y borrados de sus registros) quedan pendientes hasta que se aprueban.
        public bool RequireCorrectionApproval { get; set; }

        // Plan contratado (1:1). El límite de plazas sale de aquí (ver SubscriptionService).
        public Subscription? Subscription { get; set; }

        // Relaciones
        public ICollection<User> Users { get; set; } = new List<User>();
        public ICollection<Project> Projects { get; set; } = new List<Project>();
    }
}

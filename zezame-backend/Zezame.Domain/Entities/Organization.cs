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

        // Plazas (usuarios activos + invitaciones pendientes vigentes) que admite la
        // organización. Hasta que existan planes (Fase 7) se fija al registrarse con
        // el valor por defecto configurado (Saas:DefaultSeatLimit).
        public int SeatLimit { get; set; } = 5;

        // Relaciones
        public ICollection<User> Users { get; set; } = new List<User>();
        public ICollection<Project> Projects { get; set; } = new List<Project>();
    }
}

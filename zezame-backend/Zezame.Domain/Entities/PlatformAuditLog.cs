using Zezame.Domain.Base;

namespace Zezame.Domain.Entities {
    /// <summary>
    /// Registro inmutable de las acciones de los administradores de plataforma
    /// (suspender, reactivar, cambiar plan...). Solo se inserta; nunca se edita ni se borra.
    /// </summary>
    public class PlatformAuditLog : BaseEntity {
        public const string SuspendOrganization = "organization.suspend";
        public const string ReactivateOrganization = "organization.reactivate";
        public const string ChangePlan = "subscription.change_plan";

        public Guid ActorUserId { get; set; }
        // Copia del email del actor en el momento de la acción (el usuario puede cambiar después).
        public string ActorEmail { get; set; } = null!;
        public string Action { get; set; } = null!;
        public Guid? OrganizationId { get; set; }
        // Resumen legible del cambio (p. ej. "free → starter (10 plazas)").
        public string? Summary { get; set; }
        // Motivo indicado por el administrador.
        public string? Reason { get; set; }
    }
}

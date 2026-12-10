using Zezame.Domain.Base;

namespace Zezame.Domain.Entities {
    /// <summary>
    /// Historial inmutable de los cambios hechos a mano en los registros de tiempo
    /// (entradas manuales, correcciones y borrados): quién, a quién, cuándo, por qué y
    /// qué valores había antes y después. Solo se inserta; nunca se edita ni se borra.
    /// </summary>
    public class TimeEntryAudit : BaseEntity {
        public const string Created = "created_manual";
        public const string Updated = "updated";
        public const string Deleted = "deleted";

        public Guid OrganizationId { get; set; }
        public Guid TimeEntryId { get; set; }
        // Dueño del registro (la persona cuyo tiempo cambia).
        public Guid UserId { get; set; }
        public Guid ActorUserId { get; set; }
        // Copia del nombre del actor en el momento del cambio.
        public string ActorName { get; set; } = null!;
        public string Action { get; set; } = null!;
        public string? Reason { get; set; }
        // Instantánea JSON del registro antes y después del cambio.
        public string? Before { get; set; }
        // BL-30: si la corrección pasó por aprobación, quién la aprobó (copia del nombre).
        public Guid? ApprovedByUserId { get; set; }
        public string? ApprovedByName { get; set; }
        public string? After { get; set; }
    }
}

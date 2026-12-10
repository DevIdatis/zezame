using Zezame.Domain.Base;

namespace Zezame.Domain.Entities {
    /// <summary>
    /// BL-30: corrección de un registro de tiempo pendiente de aprobación. Guarda lo que se
    /// pide (crear, corregir o borrar) y, mientras no se aprueba, los informes siguen con el
    /// valor anterior. Al aprobarla se aplica con su rastro en el historial (TimeEntryAudit).
    /// </summary>
    public class TimeCorrectionRequest : BaseEntity {
        public const string KindCreate = "create", KindUpdate = "update", KindDelete = "delete";
        public const string Pending = "pending", Approved = "approved", Rejected = "rejected", Cancelled = "cancelled";

        public Guid OrganizationId { get; set; }
        // Persona cuyo tiempo cambia (y que lo pide).
        public Guid UserId { get; set; }
        public string Kind { get; set; } = null!;
        // Registro afectado (null al crear).
        public Guid? TimeEntryId { get; set; }

        // Valores propuestos (crear o corregir).
        public DateTime? StartTime { get; set; }
        public DateTime? EndTime { get; set; }
        public string? Description { get; set; }
        public Guid? ProjectId { get; set; }
        public Guid? ActivityId { get; set; }
        // Instantánea JSON del registro al pedir la corrección (corregir o borrar).
        public string? Before { get; set; }

        public string? Reason { get; set; }
        public string Status { get; set; } = Pending;
        public Guid? ReviewedById { get; set; }
        public DateTime? ReviewedAt { get; set; }
        public string? ReviewComment { get; set; }
    }
}

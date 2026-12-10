using Zezame.Domain.Entities;

namespace Zezame.Api.Models {
    public class TimeEntryDtos {
        public record StartEntryDto(
            string? Description,
            Guid? ProjectId = null,
            Guid? ActivityId = null,
            EntryType Type = EntryType.Work
        );
        public record StopEntryDto(Guid Id);
        public record CreateManualEntryDto(
            DateTime StartTime,
            DateTime EndTime,
            string? Description,
            Guid? ProjectId = null,
            Guid? ActivityId = null,
            // Motivo (opcional; lo ve quien aprueba si la organización exige aprobación).
            string? Reason = null
        );
        // Corrección de un registro cerrado. El motivo es obligatorio y queda en el historial.
        public record UpdateEntryDto(
            DateTime StartTime,
            DateTime EndTime,
            string? Description,
            Guid? ProjectId,
            Guid? ActivityId,
            string Reason
        );
        public record DeleteEntryDto(string Reason);
        public record EntryAuditVm(
            Guid Id,
            string Action,
            Guid ActorUserId,
            string ActorName,
            string? Reason,
            string? Before,
            string? After,
            DateTime CreatedAt,
            // BL-30: quién aprobó la corrección (null si se aplicó sin aprobación).
            string? ApprovedByName = null
        );
        public record EntryVm(
            Guid Id,
            DateTime StartTime,
            DateTime? EndTime,
            int? DurationMin,
            string? Description,
            EntryType Type,
            Guid? ProjectId = null,
            Guid? ActivityId = null
        );
    }
}

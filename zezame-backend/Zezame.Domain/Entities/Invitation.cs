using Zezame.Domain.Base;

namespace Zezame.Domain.Entities {
    /// <summary>
    /// Estado persistido de una invitación. "Expirada" no se persiste: es una
    /// invitación Pending cuya fecha de caducidad ya pasó (ver <see cref="Invitation.GetEffectiveStatus"/>).
    /// </summary>
    public enum InvitationStatus {
        Pending = 0,
        Accepted = 1,
        Revoked = 2
    }

    /// <summary>Estado visible (incluye Expired, derivado de la fecha).</summary>
    public enum InvitationEffectiveStatus {
        Pending,
        Accepted,
        Revoked,
        Expired
    }

    /// <summary>
    /// Invitación para que una persona se una a una organización con un rol. El token
    /// es de un solo uso, con caducidad, y se guarda solo su hash (SHA-256).
    /// Una invitación pendiente y vigente reserva una plaza de la organización.
    /// </summary>
    public class Invitation : BaseEntity {
        public Guid OrganizationId { get; set; }
        public Organization Organization { get; set; } = null!;

        public string Email { get; set; } = null!; // en minúsculas
        public OrganizationRole Role { get; set; }  // siempre inferior al rol de quien invita

        public string TokenHash { get; set; } = null!;
        public DateTime ExpiresAt { get; set; }
        public InvitationStatus Status { get; set; } = InvitationStatus.Pending;

        public Guid InvitedByUserId { get; set; }
        public DateTime? AcceptedAt { get; set; }
        public DateTime? RevokedAt { get; set; }
        // Último envío del email (creación o reenvío); limita reenvíos seguidos.
        public DateTime? LastSentAt { get; set; }

        /// <summary>Pendiente y sin caducar: se puede aceptar y ocupa plaza.</summary>
        public bool IsUsableAt(DateTime nowUtc)
            => Status == InvitationStatus.Pending && nowUtc < ExpiresAt;

        public InvitationEffectiveStatus GetEffectiveStatus(DateTime nowUtc) => Status switch {
            InvitationStatus.Accepted => InvitationEffectiveStatus.Accepted,
            InvitationStatus.Revoked => InvitationEffectiveStatus.Revoked,
            _ => nowUtc < ExpiresAt ? InvitationEffectiveStatus.Pending : InvitationEffectiveStatus.Expired
        };
    }
}

namespace Zezame.Api.Models.DTOs {
    public record CreateInvitationDto(string Email, string Role);
    // BL-37: si el email ya tiene cuenta, Password es la actual y FullName puede ir vacío.
    public record AcceptInvitationDto(string Token, string? FullName, string Password);
    public record InvitationTokenRequest(string Token);

    /// <summary>Status: Pending | Accepted | Revoked | Expired (Expired se deriva de la fecha).</summary>
    public record InvitationDto(
        Guid Id,
        string Email,
        string Role,
        string Status,
        DateTime ExpiresAt,
        DateTime CreatedAt,
        string? InvitedByName,
        DateTime? AcceptedAt,
        DateTime? RevokedAt,
        DateTime? LastSentAt
    );

    /// <summary>Resultado de crear/reenviar: la invitación se guarda aunque falle el email.</summary>
    public record InvitationSendResultDto(InvitationDto Invitation, bool EmailSent);

    /// <summary>Datos que ve la persona invitada antes de aceptar (sin autenticar).</summary>
    public record InvitationPreviewDto(
        string OrganizationName,
        string Email,
        string Role,
        string Status,
        DateTime ExpiresAt,
        // BL-37: el email ya tiene cuenta en otra organización; se acepta con la contraseña actual.
        bool HasAccount = false
    );
}

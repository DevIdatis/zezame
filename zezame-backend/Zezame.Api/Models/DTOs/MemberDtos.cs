namespace Zezame.Api.Models.DTOs {
    public record MemberDto(
        Guid Id,
        string Email,
        string FullName,
        string Role,
        bool IsActive,
        bool EmailConfirmed,
        DateTime CreatedAt,
        bool IsCurrentUser,
        // BL-32: verificación en dos pasos activada.
        bool TwoFactorEnabled = false,
        // BL-34: clave de la foto de perfil (null = iniciales).
        string? AvatarKey = null
    );

    public record ChangeRoleDto(string Role);
    public record TransferOwnershipDto(Guid NewOwnerId);

    /// <summary>
    /// Uso de plazas. Limit/Available null = ilimitadas. OverLimit: hay más usuarios
    /// activos que plazas (p. ej. tras bajar de plan); no se puede invitar ni reactivar.
    /// </summary>
    public record SeatUsageDto(
        int? Limit, int ActiveUsers, int PendingInvitations, int? Available,
        bool OverLimit, string PlanCode, string PlanName);

    /// <summary>Resultado de una baja: anonimizada ya, o nombre conservado hasta RetainUntil.</summary>
    public record AccountRemovalDto(bool Anonymized, DateTime? RetainUntil);

    /// <summary>Baja de la propia cuenta: se confirma con la contraseña.</summary>
    public record DeleteMyAccountDto(string Password);
}

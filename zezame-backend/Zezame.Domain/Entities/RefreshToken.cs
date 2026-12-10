using System.ComponentModel.DataAnnotations.Schema;
using Zezame.Domain.Base;

namespace Zezame.Domain.Entities {
    /// <summary>
    /// Token de refresco persistido y revocable. Se guarda solo el hash (SHA-256)
    /// del token, nunca el valor en claro, para que una fuga de BD no sea utilizable.
    /// </summary>
    public class RefreshToken : BaseEntity {
        public Guid UserId { get; set; }
        public User User { get; set; } = null!;

        public string TokenHash { get; set; } = null!;
        // BL-36: sesión (dispositivo) a la que pertenece. Se conserva al rotar el token y
        // viaja en el JWT («sid»): revocar la sesión invalida también su access token.
        public Guid SessionId { get; set; }
        public DateTime ExpiresAt { get; set; }
        public DateTime? RevokedAt { get; set; }
        // BL-36: revocado por rotación (se emitió otro en su lugar). Volver a usarlo es señal de
        // robo y cierra todas las sesiones; uno revocado por logout solo se rechaza.
        public bool Rotated { get; set; }

        [NotMapped] public bool IsRevoked => RevokedAt != null;
        [NotMapped] public bool IsExpired => DateTime.UtcNow >= ExpiresAt;
        [NotMapped] public bool IsActive => !IsRevoked && !IsExpired;
    }
}

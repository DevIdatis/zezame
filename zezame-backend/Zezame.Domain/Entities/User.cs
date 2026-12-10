using Zezame.Domain.Base;

namespace Zezame.Domain.Entities {
    /// <summary>
    /// Rol del usuario dentro de su organización. Los valores enteros se conservan
    /// respecto al enum anterior (User=0, Coordinator=1, Admin=2) para no requerir
    /// migración de datos: 0→Employee, 1→Manager, 2→Admin. Owner (3) es nuevo.
    /// </summary>
    public enum OrganizationRole {
        Employee = 0,
        Manager = 1,
        Admin = 2,
        Owner = 3
    }
    public class User : BaseEntity {
        public string Email { get; set; } = null!;
        public string PasswordHash { get; set; } = null!;
        public string FullName { get; set; } = null!;
        public OrganizationRole Role { get; set; } = OrganizationRole.Employee;

        // Administrador de la plataforma (nivel SaaS, por encima de las organizaciones).
        // No pertenece a ninguna organización: OrganizationId es null en ese caso.
        public bool IsPlatformAdmin { get; set; } = false;
        // Un usuario desactivado no puede iniciar sesión ni renovar tokens.
        public bool IsActive { get; set; } = true;
        // Email verificado. Hoy no bloquea el login (verificación "soft"); queda
        // registrado para el flujo de verificación y para endurecer más adelante.
        public bool EmailConfirmed { get; set; }

        // Protección contra fuerza bruta por cuenta (además del límite por IP):
        // tras varios intentos fallidos seguidos, el login queda bloqueado un tiempo.
        public int FailedLoginAttempts { get; set; }
        public DateTime? LockoutEndsAt { get; set; }

        // BL-32: verificación en dos pasos (TOTP). El secreto se guarda cifrado (AES-GCM);
        // el pendiente es el de una activación sin confirmar. Último paso usado: evita
        // reutilizar un código. Códigos de recuperación: solo su hash, se borran al usarse.
        public string? TwoFactorSecret { get; set; }
        public string? TwoFactorPendingSecret { get; set; }
        public DateTime? TwoFactorEnabledAt { get; set; }
        public long? TwoFactorLastStep { get; set; }
        public string[] TwoFactorRecoveryCodes { get; set; } = [];
        // BL-38: cumpleaños opcional, solo día y mes (sin año), compartido con la organización
        // con consentimiento expreso (BirthdayConsentAt). Ni informes ni exportaciones de equipo.
        public int? BirthdayMonth { get; set; }
        public int? BirthdayDay { get; set; }
        public DateTime? BirthdayConsentAt { get; set; }
        // BL-35: categorías de aviso que también se envían por email; null = las de por defecto.
        public string[]? EmailNotifications { get; set; }
        // BL-34: clave de la foto de perfil (UserAvatar.Key); null = iniciales.
        public string? AvatarKey { get; set; }
        public string? Timezone { get; set; }
        public string? Language { get; set; }
        // Jornada propia (lunes..domingo, minutos). Null = hereda la de la organización.
        public int[]? WorkWeekMinutes { get; set; }
        // Baja (RGPD, BL-23). RemovedAt: sin acceso y sin datos de contacto desde entonces.
        // RetainUntil: el nombre se conserva junto a su registro de jornada hasta esa fecha
        // (obligación del empleador, art. 34.9 ET: 4 años) y después se anonimiza.
        // AnonymizedAt: ya no queda ningún dato que identifique a la persona.
        public DateTime? RemovedAt { get; set; }
        public DateTime? RetainUntil { get; set; }
        public DateTime? AnonymizedAt { get; set; }
        // Organización a la que pertenece (null solo para Platform Admin).
        public Guid? OrganizationId { get; set; }
        public Organization? Organization { get; set; }

        // Relaciones
        public ICollection<Project> OwnedProjects { get; set; } = [];
        public ICollection<ProjectMember> ProjectMemberships { get; set; } = [];
        public ICollection<Activity> AssignedActivities { get; set; } = [];
        public ICollection<TimeEntry> TimeEntries { get; set; } = [];
    }
}

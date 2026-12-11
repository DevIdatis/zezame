using Zezame.Domain.Entities;

namespace Zezame.Domain.Interfaces {
    public interface IUserRepository : IRepository<User> {
        Task<User?> GetByEmailAsync(string email);

        /// <summary>
        /// BL-37: cuentas enlazadas, las de ese email en todas las organizaciones (sin borradas ni
        /// dadas de baja, que ya no conservan el email), con su organización y por nombre de esta.
        /// </summary>
        Task<IReadOnlyList<User>> GetLinkedAccountsAsync(string email);

        /// <summary>BL-37: intentos fallidos y bloqueo de todas las cuentas de ese email a la vez.</summary>
        Task SetLoginStateForEmailAsync(string email, int failedAttempts, DateTime? lockoutEndsAt);

        /// <summary>BL-37: la contraseña es una para todas las cuentas del email.</summary>
        Task SetPasswordHashForEmailAsync(string email, string passwordHash);

        /// <summary>BL-37: verificar el email lo verifica en todas sus cuentas.</summary>
        Task ConfirmEmailForEmailAsync(string email);

        Task<User?> GetByIdWithProjectsAsync(Guid id);
        Task<IEnumerable<User>> GetAllByOrganization(Guid orgId);

        /// <summary>BL-38: personas activas con cumpleaños indicado (de todas las organizaciones).</summary>
        Task<IReadOnlyList<User>> GetWithBirthdayAsync();

        /// <summary>Usuario por id solo si pertenece a la organización indicada.</summary>
        Task<User?> GetInOrganizationAsync(Guid organizationId, Guid userId);

        /// <summary>Usuarios activos de la organización (plazas ocupadas).</summary>
        Task<int> CountActiveByOrganizationAsync(Guid organizationId);

        /// <summary>Número de Owners activos de la organización.</summary>
        Task<int> CountOwnersAsync(Guid organizationId);
    }
}

using Zezame.Domain.Entities;

namespace Zezame.Domain.Interfaces {
    public interface IUserRepository : IRepository<User> {
        Task<User?> GetByEmailAsync(string email);

        /// <summary>Actualiza solo el contador de intentos fallidos y el bloqueo (sin tocar el resto del grafo).</summary>
        Task SetLoginStateAsync(Guid userId, int failedAttempts, DateTime? lockoutEndsAt);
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

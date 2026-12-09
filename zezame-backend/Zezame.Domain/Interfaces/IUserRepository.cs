using Zezame.Domain.Entities;

namespace Zezame.Domain.Interfaces {
    public interface IUserRepository : IRepository<User> {
        Task<User?> GetByEmailAsync(string email);
        Task<User?> GetByIdWithProjectsAsync(Guid id);
        Task<IEnumerable<User>> GetAllByOrganization(Guid orgId);

        /// <summary>Usuario por id solo si pertenece a la organización indicada.</summary>
        Task<User?> GetInOrganizationAsync(Guid organizationId, Guid userId);

        /// <summary>Usuarios activos de la organización (plazas ocupadas).</summary>
        Task<int> CountActiveByOrganizationAsync(Guid organizationId);

        /// <summary>Número de Owners activos de la organización.</summary>
        Task<int> CountOwnersAsync(Guid organizationId);
    }
}

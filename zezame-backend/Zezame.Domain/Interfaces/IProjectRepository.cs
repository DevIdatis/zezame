using Zezame.Domain.Entities;

namespace Zezame.Domain.Interfaces {
    public interface IProjectRepository : IRepository<Project> {
        Task<IEnumerable<Project>> GetByUserAsync(Guid userId);
        Task<IEnumerable<Project>> GetByOwnerAsync(Guid ownerId);
        Task<Project?> GetByIdWithMembersAsync(Guid id);
        Task<bool> IsMemberAsync(Guid projectId, Guid userId);

        // Proyectos del usuario (propios o como miembro) con navegaciones para calcular stats
        // allInOrganization: Owner/Admin ven todos los proyectos de su organización (el filtro de tenant
        // de EF limita el resultado a ella); el resto, solo los suyos o en los que es miembro.
        Task<IEnumerable<Project>> GetAllWithStatsAsync(Guid userId, ProjectStatus? status = null, bool allInOrganization = false);
        Task AddMemberAsync(ProjectMember member);

        // IDs de usuarios con los que el usuario comparte proyecto (propietarios y
        // miembros de sus proyectos, incluido él mismo). Para acotar el ranking de equipo.
        Task<IEnumerable<Guid>> GetTeammateUserIdsAsync(Guid userId);
        Task RemoveMemberAsync(Guid projectId, Guid userId);
    }
}

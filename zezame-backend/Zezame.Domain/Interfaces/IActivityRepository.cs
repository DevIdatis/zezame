using Zezame.Domain.Entities;

namespace Zezame.Domain.Interfaces {
    public interface IActivityRepository : IRepository<Activity> {
        Task<IEnumerable<Activity>> GetByProjectAsync(Guid projectId);
        Task<IEnumerable<Activity>> GetByUserAsync(Guid userId);
        Task<IEnumerable<Activity>> GetByAssigneeAsync(Guid userId);
        /// <summary>Tarea con su proyecto, persona asignada y horas (para mapear y comprobar permisos).</summary>
        Task<Activity?> GetDetailedAsync(Guid id);
        /// <summary>¿Hay registros de tiempo (no borrados) asociados a la tarea?</summary>
        Task<bool> HasTimeEntriesAsync(Guid id);
    }
}

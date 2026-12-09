using Zezame.Domain.Entities;

namespace Zezame.Domain.Interfaces {
    public interface ITimeEntryRepository : IRepository<TimeEntry> {
        Task<TimeEntry?> GetRunningAsync(Guid userId, EntryType type = EntryType.Work, CancellationToken ct = default);
        Task<IReadOnlyList<TimeEntry>> ListAsync(Guid userId, DateTime from, DateTime to, CancellationToken ct = default);

        Task<IEnumerable<TimeEntry>> GetByUserAsync(Guid userId, DateTime? from = null, DateTime? to = null);
        Task<IEnumerable<TimeEntry>> GetAllInRangeAsync(DateTime from, DateTime to);

        /// <summary>
        /// Entradas cerradas que se solapan con [fromUtc, toUtc) (aunque empiecen antes), con
        /// proyecto, tarea y usuario. userId null = toda la organización.
        /// </summary>
        Task<IReadOnlyList<TimeEntry>> GetOverlappingAsync(Guid? userId, DateTime fromUtc, DateTime toUtc);
        Task<TimeEntry?> GetActiveByUserAsync(Guid userId);
        Task<IEnumerable<TimeEntry>> GetByProjectAsync(Guid projectId);
        Task<IEnumerable<TimeEntry>> GetByActivityAsync(Guid activityId);

        /// <summary>¿Hay otra entrada (no borrada) del usuario que se solape con [start, end)? Las abiertas llegan hasta ahora.</summary>
        Task<bool> HasOverlapAsync(Guid userId, DateTime start, DateTime end, Guid? excludeId = null);
        Task AddAuditAsync(TimeEntryAudit audit);
        Task<IReadOnlyList<TimeEntryAudit>> GetAuditAsync(Guid timeEntryId);
    }
}

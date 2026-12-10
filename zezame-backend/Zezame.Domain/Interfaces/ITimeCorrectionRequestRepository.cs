using Zezame.Domain.Entities;

namespace Zezame.Domain.Interfaces {
    public interface ITimeCorrectionRequestRepository {
        Task AddAsync(TimeCorrectionRequest request);
        Task UpdateAsync(TimeCorrectionRequest request);
        Task<TimeCorrectionRequest?> GetAsync(Guid id);
        Task<bool> HasPendingForEntryAsync(Guid timeEntryId);
        /// <summary>Solicitudes de una persona, las más recientes primero.</summary>
        Task<IReadOnlyList<TimeCorrectionRequest>> ListByUserAsync(Guid userId, int take);
        /// <summary>Pendientes de esas personas, las más antiguas primero.</summary>
        Task<IReadOnlyList<TimeCorrectionRequest>> ListPendingAsync(IReadOnlyCollection<Guid> userIds);
    }
}

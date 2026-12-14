using Zezame.Domain.Entities;

namespace Zezame.Domain.Interfaces {
    public interface INotificationRepository : IRepository<Notification> {
        Task<IEnumerable<Notification>> GetByUserAsync(Guid userId, int take = 50);
        Task<int> GetUnreadCountAsync(Guid userId);
        /// <summary>¿Se le envió ya un aviso con ese título desde ese instante? (incluye los que borró)</summary>
        Task<bool> ExistsSinceAsync(Guid userId, string title, DateTime sinceUtc);
        Task<bool> MarkReadAsync(Guid id, Guid userId);
        Task<int> MarkAllReadAsync(Guid userId);
        Task<bool> DeleteForUserAsync(Guid id, Guid userId);
        Task<(IReadOnlyList<Notification> Items, int Total)> GetPageAsync(Guid userId, bool unreadOnly, NotificationCategory? category, int skip, int take);
        Task<bool> MarkUnreadAsync(Guid id, Guid userId);
        Task<int> SetReadAsync(IReadOnlyCollection<Guid> ids, Guid userId, bool read);
        Task<int> DeleteManyForUserAsync(IReadOnlyCollection<Guid> ids, Guid userId);
    }
}

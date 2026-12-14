using Microsoft.EntityFrameworkCore;
using Zezame.Domain.Entities;
using Zezame.Domain.Interfaces;
using Zezame.Infrastructure.Persistence;

namespace Zezame.Infrastructure.Repositories {
    public class NotificationRepository : Repository<Notification>, INotificationRepository {
        public NotificationRepository(ZezameDbContext context) : base(context) { }

        public Task<bool> ExistsSinceAsync(Guid userId, string title, DateTime sinceUtc)
            => _dbSet.IgnoreQueryFilters()
                .AnyAsync(n => n.UserId == userId && n.Title == title && n.CreatedAt >= sinceUtc);

        public async Task<IEnumerable<Notification>> GetByUserAsync(Guid userId, int take = 50)
            => await _dbSet
                .Where(n => n.UserId == userId && !n.IsDeleted)
                .OrderByDescending(n => n.CreatedAt)
                .Take(take)
                .ToListAsync();

        public async Task<int> GetUnreadCountAsync(Guid userId)
            => await _dbSet.CountAsync(n => n.UserId == userId && !n.IsRead && !n.IsDeleted);

        public async Task<bool> MarkReadAsync(Guid id, Guid userId) {
            var notification = await _dbSet
                .FirstOrDefaultAsync(n => n.Id == id && n.UserId == userId && !n.IsDeleted);
            if (notification == null) return false;

            notification.IsRead = true;
            notification.UpdatedAt = DateTime.UtcNow;
            await _context.SaveChangesAsync();
            return true;
        }

        public async Task<int> MarkAllReadAsync(Guid userId) {
            var unread = await _dbSet
                .Where(n => n.UserId == userId && !n.IsRead && !n.IsDeleted)
                .ToListAsync();
            foreach (var n in unread) {
                n.IsRead = true;
                n.UpdatedAt = DateTime.UtcNow;
            }
            await _context.SaveChangesAsync();
            return unread.Count;
        }

        public async Task<(IReadOnlyList<Notification> Items, int Total)> GetPageAsync(
            Guid userId, bool unreadOnly, NotificationCategory? category, int skip, int take) {
            var query = _dbSet.Where(n => n.UserId == userId && !n.IsDeleted);
            if (unreadOnly) query = query.Where(n => !n.IsRead);
            if (category is not null) query = query.Where(n => n.Category == category);
            var total = await query.CountAsync();
            var items = await query.OrderByDescending(n => n.CreatedAt).ThenByDescending(n => n.Id)
                .Skip(skip).Take(take).ToListAsync();
            return (items, total);
        }

        public async Task<bool> MarkUnreadAsync(Guid id, Guid userId)
            => await SetReadAsync([id], userId, false) > 0;

        public async Task<int> SetReadAsync(IReadOnlyCollection<Guid> ids, Guid userId, bool read) {
            if (ids.Count == 0) return 0;
            var list = await _dbSet
                .Where(n => ids.Contains(n.Id) && n.UserId == userId && !n.IsDeleted && n.IsRead != read)
                .ToListAsync();
            foreach (var n in list) {
                n.IsRead = read;
                n.UpdatedAt = DateTime.UtcNow;
            }
            await _context.SaveChangesAsync();
            return list.Count;
        }

        public async Task<int> DeleteManyForUserAsync(IReadOnlyCollection<Guid> ids, Guid userId) {
            if (ids.Count == 0) return 0;
            var list = await _dbSet.Where(n => ids.Contains(n.Id) && n.UserId == userId && !n.IsDeleted).ToListAsync();
            foreach (var n in list) {
                n.IsDeleted = true;
                n.UpdatedAt = DateTime.UtcNow;
            }
            await _context.SaveChangesAsync();
            return list.Count;
        }

        public async Task<bool> DeleteForUserAsync(Guid id, Guid userId) {
            var notification = await _dbSet
                .FirstOrDefaultAsync(n => n.Id == id && n.UserId == userId && !n.IsDeleted);
            if (notification == null) return false;

            notification.IsDeleted = true;
            notification.UpdatedAt = DateTime.UtcNow;
            await _context.SaveChangesAsync();
            return true;
        }
    }
}

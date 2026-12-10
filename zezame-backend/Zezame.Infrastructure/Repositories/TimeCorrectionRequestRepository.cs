using Microsoft.EntityFrameworkCore;
using Zezame.Domain.Entities;
using Zezame.Domain.Interfaces;
using Zezame.Infrastructure.Persistence;

namespace Zezame.Infrastructure.Repositories {
    public class TimeCorrectionRequestRepository(ZezameDbContext db) : ITimeCorrectionRequestRepository {
        public async Task AddAsync(TimeCorrectionRequest request) {
            db.TimeCorrectionRequests.Add(request);
            await db.SaveChangesAsync();
        }

        public async Task UpdateAsync(TimeCorrectionRequest request) {
            request.UpdatedAt = DateTime.UtcNow;
            db.TimeCorrectionRequests.Update(request);
            await db.SaveChangesAsync();
        }

        public Task<TimeCorrectionRequest?> GetAsync(Guid id)
            => db.TimeCorrectionRequests.FirstOrDefaultAsync(r => r.Id == id);

        public Task<bool> HasPendingForEntryAsync(Guid timeEntryId)
            => db.TimeCorrectionRequests.AnyAsync(r => r.TimeEntryId == timeEntryId && r.Status == TimeCorrectionRequest.Pending);

        public async Task<IReadOnlyList<TimeCorrectionRequest>> ListByUserAsync(Guid userId, int take)
            => await db.TimeCorrectionRequests.AsNoTracking()
                .Where(r => r.UserId == userId)
                .OrderByDescending(r => r.CreatedAt)
                .Take(take)
                .ToListAsync();

        public async Task<IReadOnlyList<TimeCorrectionRequest>> ListPendingAsync(IReadOnlyCollection<Guid> userIds)
            => await db.TimeCorrectionRequests.AsNoTracking()
                .Where(r => userIds.Contains(r.UserId) && r.Status == TimeCorrectionRequest.Pending)
                .OrderBy(r => r.CreatedAt)
                .ToListAsync();

    }
}

using Microsoft.EntityFrameworkCore;
using Zezame.Domain.Entities;
using Zezame.Domain.Interfaces;
using Zezame.Infrastructure.Persistence;

namespace Zezame.Infrastructure.Repositories {
    public class SubscriptionRepository(ZezameDbContext db) : Repository<Subscription>(db), ISubscriptionRepository {
        public Task<Subscription?> GetByOrganizationAsync(Guid organizationId)
            => _dbSet.Include(s => s.Plan).FirstOrDefaultAsync(s => s.OrganizationId == organizationId);

        // La suscripción se carga con tracking: basta con guardar. Update() marcaría
        // también el Plan incluido como modificado.
        public override async Task UpdateAsync(Subscription entity) {
            entity.UpdatedAt = DateTime.UtcNow;
            if (_context.Entry(entity).State == EntityState.Detached)
                _dbSet.Update(entity);
            await _context.SaveChangesAsync();
        }
    }

    public class PlanRepository(ZezameDbContext db) : Repository<Plan>(db), IPlanRepository {
        public Task<Plan?> GetByCodeAsync(string code)
            => _dbSet.AsNoTracking().FirstOrDefaultAsync(p => p.Code == code);

        public Task<List<Plan>> GetActiveAsync()
            => _dbSet.AsNoTracking().Where(p => p.IsActive).OrderBy(p => p.SortOrder).ToListAsync();
    }
}

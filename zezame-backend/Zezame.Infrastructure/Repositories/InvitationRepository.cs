using Microsoft.EntityFrameworkCore;
using Zezame.Domain.Entities;
using Zezame.Domain.Interfaces;
using Zezame.Infrastructure.Persistence;

namespace Zezame.Infrastructure.Repositories {
    public class InvitationRepository(ZezameDbContext context)
        : Repository<Invitation>(context), IInvitationRepository {

        public Task<Invitation?> GetByTokenHashAsync(string tokenHash)
            => _dbSet.Include(x => x.Organization).FirstOrDefaultAsync(i => i.TokenHash == tokenHash);

        public async Task<Guid?> GetOrganizationIdByTokenHashAsync(string tokenHash)
            => await _dbSet.AsNoTracking()
                           .Where(i => i.TokenHash == tokenHash)
                           .Select(i => (Guid?)i.OrganizationId)
                           .FirstOrDefaultAsync();

        public async Task<IEnumerable<Invitation>> GetByOrganizationAsync(Guid organizationId)
            => await _dbSet
                .AsNoTracking()
                .Where(i => i.OrganizationId == organizationId)
                .OrderByDescending(i => i.CreatedAt)
                .ToListAsync();

        public Task<Invitation?> GetInOrganizationAsync(Guid organizationId, Guid invitationId)
            => _dbSet.FirstOrDefaultAsync(i => i.Id == invitationId && i.OrganizationId == organizationId);

        public Task<bool> HasUsablePendingAsync(Guid organizationId, string email, DateTime nowUtc)
            => _dbSet.AnyAsync(i => i.OrganizationId == organizationId
                                    && i.Email == email
                                    && i.Status == InvitationStatus.Pending
                                    && i.ExpiresAt > nowUtc);

        public Task<int> CountUsablePendingAsync(Guid organizationId, DateTime nowUtc)
            => _dbSet.CountAsync(i => i.OrganizationId == organizationId
                                      && i.Status == InvitationStatus.Pending
                                      && i.ExpiresAt > nowUtc);
    }
}

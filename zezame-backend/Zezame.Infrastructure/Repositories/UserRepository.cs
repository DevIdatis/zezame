using Microsoft.EntityFrameworkCore;
using Zezame.Domain.Entities;
using Zezame.Domain.Interfaces;
using Zezame.Infrastructure.Persistence;

namespace Zezame.Infrastructure.Repositories {
    public class UserRepository(ZezameDbContext db) : Repository<User>(db), IUserRepository {
        public Task SetLoginStateAsync(Guid userId, int failedAttempts, DateTime? lockoutEndsAt)
            => _dbSet.Where(u => u.Id == userId).ExecuteUpdateAsync(x => x
                .SetProperty(u => u.FailedLoginAttempts, failedAttempts)
                .SetProperty(u => u.LockoutEndsAt, lockoutEndsAt));

        public async Task<User?> GetByEmailAsync(string email)
        => await _dbSet
            .AsNoTracking()
            .Include(x => x.Organization)
            .FirstOrDefaultAsync(u => u.Email.ToLower() == email.ToLower() && !u.IsDeleted);

        public async Task<User?> GetByIdWithProjectsAsync(Guid id)
            => await _dbSet
                .Include(u => u.OwnedProjects)
                .Include(u => u.ProjectMemberships)
                .ThenInclude(pm => pm.Project)
                .FirstOrDefaultAsync(u => u.Id == id && !u.IsDeleted);

        public async Task<IReadOnlyList<User>> GetWithBirthdayAsync()
            => await _dbSet.AsNoTracking()
                .Where(u => u.BirthdayMonth != null && u.BirthdayDay != null && u.IsActive && u.RemovedAt == null && u.OrganizationId != null)
                .ToListAsync();

        public async Task<IEnumerable<User>> GetAllByOrganization(Guid orgId)
            => await _dbSet
                .AsNoTracking()
                .Where(x => x.OrganizationId == orgId && !x.IsDeleted)
                .OrderBy(x => x.FullName)
                .ToListAsync();

        public Task<User?> GetInOrganizationAsync(Guid organizationId, Guid userId)
            => _dbSet.AsNoTracking()
                     .FirstOrDefaultAsync(u => u.Id == userId && u.OrganizationId == organizationId);

        public Task<int> CountActiveByOrganizationAsync(Guid organizationId)
            => _dbSet.CountAsync(u => u.OrganizationId == organizationId && u.IsActive);

        public Task<int> CountOwnersAsync(Guid organizationId)
            => _dbSet.CountAsync(u => u.OrganizationId == organizationId
                                      && u.IsActive
                                      && u.Role == OrganizationRole.Owner);
    }
}

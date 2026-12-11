using Microsoft.EntityFrameworkCore;
using Zezame.Domain.Entities;
using Zezame.Domain.Interfaces;
using Zezame.Infrastructure.Persistence;

namespace Zezame.Infrastructure.Repositories {
    public class UserRepository(ZezameDbContext db) : Repository<User>(db), IUserRepository {
        public async Task<User?> GetByEmailAsync(string email)
        => await _dbSet
            .AsNoTracking()
            .Include(x => x.Organization)
            .FirstOrDefaultAsync(u => u.Email.ToLower() == email.ToLower() && !u.IsDeleted);

        public async Task<IReadOnlyList<User>> GetLinkedAccountsAsync(string email) {
            var normalized = email.Trim().ToLowerInvariant();
            return await _dbSet
                .AsNoTracking()
                .Include(u => u.Organization)
                .Where(u => u.Email.ToLower() == normalized && !u.IsDeleted && u.RemovedAt == null)
                .OrderBy(u => u.Organization == null ? "" : u.Organization.Name)
                .ThenBy(u => u.CreatedAt)
                .ToListAsync();
        }

        private IQueryable<User> SameEmail(string email) {
            var normalized = email.Trim().ToLowerInvariant();
            return _dbSet.Where(u => u.Email.ToLower() == normalized && !u.IsDeleted && u.RemovedAt == null);
        }

        public Task SetLoginStateForEmailAsync(string email, int failedAttempts, DateTime? lockoutEndsAt)
            => SameEmail(email).ExecuteUpdateAsync(x => x
                .SetProperty(u => u.FailedLoginAttempts, failedAttempts)
                .SetProperty(u => u.LockoutEndsAt, lockoutEndsAt));

        public Task SetPasswordHashForEmailAsync(string email, string passwordHash)
            => SameEmail(email).ExecuteUpdateAsync(x => x.SetProperty(u => u.PasswordHash, passwordHash));

        public Task ConfirmEmailForEmailAsync(string email)
            => SameEmail(email).ExecuteUpdateAsync(x => x.SetProperty(u => u.EmailConfirmed, true));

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

using Microsoft.EntityFrameworkCore;
using Zezame.Domain.Entities;
using Zezame.Domain.Interfaces;
using Zezame.Infrastructure.Persistence;

namespace Zezame.Infrastructure.Repositories {
    /// <summary>
    /// Consultas entre organizaciones para la administración de plataforma. Solo debe
    /// usarse detrás de la política RequirePlatformAdmin. Proyectos y entradas de tiempo
    /// tienen filtro de tenant, así que aquí se ignora explícitamente y solo se agregan.
    /// </summary>
    public class PlatformRepository(ZezameDbContext db) : IPlatformRepository {
        private static readonly SubscriptionStatus[] Granting =
            [SubscriptionStatus.Active, SubscriptionStatus.Trialing, SubscriptionStatus.PastDue];

        public async Task<PlatformStats> GetStatsAsync() {
            var orgs = await db.Organizations.AsNoTracking()
                .GroupBy(_ => 1)
                .Select(g => new { Total = g.Count(), Active = g.Count(o => o.IsActive) })
                .FirstOrDefaultAsync();
            var users = await db.Users.AsNoTracking()
                .Where(u => u.OrganizationId != null)
                .GroupBy(_ => 1)
                .Select(g => new { Total = g.Count(), Active = g.Count(u => u.IsActive) })
                .FirstOrDefaultAsync();

            var subs = await db.Subscriptions.AsNoTracking()
                .Where(s => s.Organization.IsActive && !s.Organization.IsDeleted)
                .Select(s => new {
                    s.Status, s.Seats, s.ExternalSubscriptionId,
                    s.Plan.Code, s.Plan.Name, s.Plan.SortOrder, s.Plan.IsPerSeat, s.Plan.MonthlyPrice, s.Plan.MaxSeats, s.Plan.Currency
                })
                .ToListAsync();

            var plans = await db.Plans.AsNoTracking().OrderBy(p => p.SortOrder).ToListAsync();
            var free = plans.First(p => p.Code == Plan.FreeCode);

            // Plan en vigor de cada organización (las no vigentes cuentan como Gratis, igual que en SubscriptionService).
            var effective = subs.Select(s => Granting.Contains(s.Status)
                ? new { s.Code, s.Name, Seats = s.Seats ?? s.MaxSeats ?? 0, Billed = s.ExternalSubscriptionId != null, s.IsPerSeat, s.MonthlyPrice, s.Currency }
                : new { free.Code, free.Name, Seats = free.MaxSeats ?? 0, Billed = false, free.IsPerSeat, free.MonthlyPrice, free.Currency })
                .ToList();

            var byPlan = plans.Select(p => new PlanCount(p.Code, p.Name,
                    effective.Count(e => e.Code == p.Code),
                    effective.Where(e => e.Code == p.Code).Sum(e => e.Seats)))
                .ToList();

            var billed = effective.Where(e => e.Billed && e.MonthlyPrice > 0).ToList();
            var mrr = billed.Sum(e => e.IsPerSeat ? e.MonthlyPrice * e.Seats : e.MonthlyPrice);
            var manual = effective.Count(e => !e.Billed && e.MonthlyPrice > 0);

            var total = orgs?.Total ?? 0;
            var active = orgs?.Active ?? 0;
            return new PlatformStats(total, active, total - active, users?.Total ?? 0, users?.Active ?? 0,
                byPlan, mrr, billed.Count, manual, free.Currency);
        }

        public async Task<PagedResult<OrganizationSummary>> SearchOrganizationsAsync(OrganizationQuery q) {
            var query = db.Organizations.AsNoTracking();
            if (!string.IsNullOrWhiteSpace(q.Search)) {
                var term = "%" + q.Search.Trim().Replace("\\", "\\\\").Replace("%", "\\%").Replace("_", "\\_") + "%";
                query = query.Where(o => EF.Functions.ILike(o.Name, term)
                    || o.Users.Any(u => !u.IsDeleted && EF.Functions.ILike(u.Email, term)));
            }
            if (q.IsActive is bool isActive)
                query = query.Where(o => o.IsActive == isActive);
            if (!string.IsNullOrWhiteSpace(q.PlanCode)) {
                var code = q.PlanCode.Trim().ToLowerInvariant();
                query = query.Where(o => o.Subscription != null && o.Subscription.Plan.Code == code);
            }

            var total = await query.CountAsync();
            var items = await Project(query.OrderByDescending(o => o.CreatedAt).ThenBy(o => o.Id))
                .Skip((q.Page - 1) * q.PageSize)
                .Take(q.PageSize)
                .ToListAsync();
            return new PagedResult<OrganizationSummary>(items, total, q.Page, q.PageSize);
        }

        public Task<OrganizationSummary?> GetOrganizationSummaryAsync(Guid organizationId)
            => Project(db.Organizations.AsNoTracking().Where(o => o.Id == organizationId)).FirstOrDefaultAsync();

        private static IQueryable<OrganizationSummary> Project(IQueryable<Organization> query)
            => query.Select(o => new OrganizationSummary(
                o.Id, o.Name, o.IsActive, o.CreatedAt,
                o.Users.Where(u => !u.IsDeleted && u.Role == OrganizationRole.Owner).Select(u => u.FullName).FirstOrDefault(),
                o.Users.Where(u => !u.IsDeleted && u.Role == OrganizationRole.Owner).Select(u => u.Email).FirstOrDefault(),
                o.Subscription != null ? o.Subscription.Plan.Code : Plan.FreeCode,
                o.Subscription != null ? o.Subscription.Plan.Name : "Gratis",
                o.Subscription != null ? o.Subscription.Status : SubscriptionStatus.Active,
                o.Subscription != null ? o.Subscription.Seats : null,
                o.Subscription != null && o.Subscription.ExternalSubscriptionId != null,
                o.Users.Count(u => !u.IsDeleted && u.IsActive)));

        public async Task<IReadOnlyList<OrganizationMemberInfo>> GetMembersAsync(Guid organizationId)
            => await db.Users.AsNoTracking()
                .Where(u => u.OrganizationId == organizationId)
                .OrderByDescending(u => u.Role).ThenBy(u => u.FullName)
                .Select(u => new OrganizationMemberInfo(u.Id, u.FullName, u.Email, u.Role, u.IsActive, u.EmailConfirmed, u.CreatedAt))
                .ToListAsync();

        public async Task<OrganizationActivity> GetActivityAsync(Guid organizationId) {
            var since = DateTime.UtcNow.AddDays(-30);
            var projects = await db.Projects.IgnoreQueryFilters().AsNoTracking()
                .CountAsync(p => !p.IsDeleted && p.OrganizationId == organizationId);
            var entries = db.TimeEntries.IgnoreQueryFilters().AsNoTracking()
                .Where(t => !t.IsDeleted && t.OrganizationId == organizationId);
            var recent = await entries.CountAsync(t => t.CreatedAt >= since);
            var last = await entries.MaxAsync(t => (DateTime?)t.CreatedAt);
            var pending = await db.Invitations.AsNoTracking()
                .CountAsync(i => i.OrganizationId == organizationId && i.Status == InvitationStatus.Pending && i.ExpiresAt > DateTime.UtcNow);
            return new OrganizationActivity(projects, recent, last, pending);
        }

        public async Task<PagedResult<PlatformAuditLog>> GetAuditAsync(Guid? organizationId, int page, int pageSize) {
            var query = db.PlatformAuditLogs.AsNoTracking();
            if (organizationId is Guid id) query = query.Where(a => a.OrganizationId == id);
            var total = await query.CountAsync();
            var items = await query.OrderByDescending(a => a.CreatedAt).ThenBy(a => a.Id)
                .Skip((page - 1) * pageSize).Take(pageSize).ToListAsync();
            return new PagedResult<PlatformAuditLog>(items, total, page, pageSize);
        }

        public async Task AddAuditAsync(PlatformAuditLog entry) {
            db.PlatformAuditLogs.Add(entry);
            await db.SaveChangesAsync();
        }
    }
}

using Microsoft.EntityFrameworkCore;
using Zezame.Domain.Entities;
using Zezame.Domain.Interfaces;
using Zezame.Infrastructure.Persistence;

namespace Zezame.Infrastructure.Repositories {
    public class AccountRemovalRepository(ZezameDbContext db) : IAccountRemovalRepository {
        public Task<bool> HasTimeEntriesAsync(Guid userId)
            => db.TimeEntries.IgnoreQueryFilters().AnyAsync(t => t.UserId == userId && !t.IsDeleted);

        public async Task DetachAsync(Guid userId, Guid organizationId, string formerEmail, DateTime now) {
            await db.RefreshTokens.IgnoreQueryFilters()
                .Where(t => t.UserId == userId).ExecuteDeleteAsync();
            await db.UserTokens.IgnoreQueryFilters()
                .Where(t => t.UserId == userId).ExecuteDeleteAsync();
            await db.Notifications.IgnoreQueryFilters()
                .Where(n => n.UserId == userId).ExecuteDeleteAsync();
            await db.ProjectMembers.IgnoreQueryFilters()
                .Where(m => m.UserId == userId && !m.IsDeleted)
                .ExecuteUpdateAsync(s => s.SetProperty(m => m.IsDeleted, true).SetProperty(m => m.UpdatedAt, now));
            // Las tareas abiertas vuelven a quedar sin asignar; las hechas o canceladas
            // conservan la asignación (forman parte del histórico del proyecto).
            await db.Activities.IgnoreQueryFilters()
                .Where(a => a.AssignedToId == userId &&
                            (a.Status == ActivityStatus.Todo || a.Status == ActivityStatus.InProgress))
                .ExecuteUpdateAsync(s => s.SetProperty(a => a.AssignedToId, (Guid?)null).SetProperty(a => a.UpdatedAt, now));
            // BL-34: la foto de perfil no forma parte del registro de jornada.
            await db.UserAvatars.Where(a => a.UserId == userId).ExecuteDeleteAsync();
            // BL-30: sus correcciones pendientes ya no se van a revisar.
            await db.TimeCorrectionRequests.IgnoreQueryFilters()
                .Where(r => r.UserId == userId && r.Status == TimeCorrectionRequest.Pending)
                .ExecuteUpdateAsync(s => s
                    .SetProperty(r => r.Status, TimeCorrectionRequest.Cancelled)
                    .SetProperty(r => r.ReviewComment, "Cancelada al dar de baja a la persona.")
                    .SetProperty(r => r.UpdatedAt, now));
            // Las invitaciones guardan su email: se borran las de esta organización.
            await db.Invitations.IgnoreQueryFilters()
                .Where(i => i.OrganizationId == organizationId && i.Email == formerEmail)
                .ExecuteDeleteAsync();
        }

        public async Task ReplaceAuditNameAsync(Guid userId, string replacement) {
            await db.TimeEntryAudits.IgnoreQueryFilters()
                .Where(a => a.ActorUserId == userId)
                .ExecuteUpdateAsync(s => s.SetProperty(a => a.ActorName, replacement));
            // BL-30: también cuando aparece como quien aprobó una corrección.
            await db.TimeEntryAudits.IgnoreQueryFilters()
                .Where(a => a.ApprovedByUserId == userId)
                .ExecuteUpdateAsync(s => s.SetProperty(a => a.ApprovedByName, replacement));
        }

        public async Task<IReadOnlyList<Guid>> GetDueForAnonymizationAsync(DateTime now)
            => await db.Users.IgnoreQueryFilters()
                .Where(u => u.RemovedAt != null && u.AnonymizedAt == null && u.RetainUntil != null && u.RetainUntil <= now)
                .Select(u => u.Id)
                .ToListAsync();
    }
}

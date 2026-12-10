using Microsoft.EntityFrameworkCore;
using Zezame.Domain.Entities;
using Zezame.Domain.Interfaces;
using Zezame.Infrastructure.Persistence;

namespace Zezame.Infrastructure.Repositories {
    public class AvatarRepository(ZezameDbContext db, IUnitOfWork unitOfWork) : IAvatarRepository {
        public Task<UserAvatar?> GetAsync(string key)
            => db.UserAvatars.AsNoTracking().FirstOrDefaultAsync(a => a.Key == key);

        public Task ReplaceAsync(UserAvatar avatar) => unitOfWork.ExecuteInTransactionAsync(async () => {
            await db.UserAvatars.Where(a => a.UserId == avatar.UserId).ExecuteDeleteAsync();
            db.UserAvatars.Add(avatar);
            await db.SaveChangesAsync();
            db.Entry(avatar).State = EntityState.Detached;
            await SetKeyAsync(avatar.UserId, avatar.Key);
            return true;
        });

        public Task RemoveAsync(Guid userId) => unitOfWork.ExecuteInTransactionAsync(async () => {
            await db.UserAvatars.Where(a => a.UserId == userId).ExecuteDeleteAsync();
            await SetKeyAsync(userId, null);
            return true;
        });

        private async Task SetKeyAsync(Guid userId, string? key) {
            await db.Users.IgnoreQueryFilters().Where(u => u.Id == userId)
                .ExecuteUpdateAsync(s => s.SetProperty(u => u.AvatarKey, key));
            // Si el usuario ya está cargado en este contexto, que no pise la clave al guardarse.
            var tracked = db.ChangeTracker.Entries<User>().FirstOrDefault(e => e.Entity.Id == userId);
            if (tracked is not null) {
                tracked.Entity.AvatarKey = key;
                tracked.Property(u => u.AvatarKey).OriginalValue = key;
                tracked.Property(u => u.AvatarKey).IsModified = false;
            }
        }
    }
}

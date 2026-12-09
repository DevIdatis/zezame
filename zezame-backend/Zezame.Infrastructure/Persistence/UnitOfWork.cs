using Zezame.Domain.Interfaces;

namespace Zezame.Infrastructure.Persistence {
    /// <summary>
    /// Transacción explícita sobre el DbContext de la petición. Admite anidamiento:
    /// si ya hay una transacción abierta, el bloque se une a ella.
    /// </summary>
    public class UnitOfWork(ZezameDbContext db) : IUnitOfWork {
        private readonly ZezameDbContext _db = db;

        public async Task<T> ExecuteInTransactionAsync<T>(Func<Task<T>> work, CancellationToken ct = default) {
            if (_db.Database.CurrentTransaction is not null)
                return await work();

            await using var tx = await _db.Database.BeginTransactionAsync(ct);
            try {
                var result = await work();
                await tx.CommitAsync(ct);
                return result;
            } catch {
                await tx.RollbackAsync(CancellationToken.None);
                // Las entidades rastreadas pueden quedar en un estado que no refleja la BD.
                _db.ChangeTracker.Clear();
                throw;
            }
        }

        public Task ExecuteInTransactionAsync(Func<Task> work, CancellationToken ct = default)
            => ExecuteInTransactionAsync(async () => { await work(); return true; }, ct);
    }
}

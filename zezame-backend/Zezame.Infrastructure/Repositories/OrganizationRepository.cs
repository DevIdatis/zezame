using Microsoft.EntityFrameworkCore;
using Zezame.Domain.Entities;
using Zezame.Domain.Interfaces;
using Zezame.Infrastructure.Persistence;

namespace Zezame.Infrastructure.Repositories {
    public class OrganizationRepository(ZezameDbContext db) : Repository<Organization>(db), IOrganizationRepository {
        public async Task LockAsync(Guid organizationId) {
            if (_context.Database.CurrentTransaction is null)
                throw new InvalidOperationException(
                    "LockAsync requiere una transacción activa (IUnitOfWork.ExecuteInTransactionAsync).");

            // Bloqueo de fila: las demás transacciones que bloqueen la misma
            // organización esperan hasta el commit/rollback de esta.
            await _context.Database.ExecuteSqlInterpolatedAsync(
                $"SELECT 1 FROM organizations WHERE id = {organizationId} FOR UPDATE");
        }
    }
}

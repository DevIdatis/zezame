using Zezame.Domain.Entities;

namespace Zezame.Domain.Interfaces {
    public interface IOrganizationRepository : IRepository<Organization> {
        /// <summary>
        /// Bloquea la fila de la organización (SELECT ... FOR UPDATE) hasta el final de
        /// la transacción en curso. Serializa operaciones que consumen plazas (invitar,
        /// aceptar, reactivar) y evita superar el límite con peticiones concurrentes.
        /// Debe llamarse dentro de <see cref="IUnitOfWork.ExecuteInTransactionAsync{T}"/>.
        /// </summary>
        Task LockAsync(Guid organizationId);
    }
}

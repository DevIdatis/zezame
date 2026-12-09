namespace Zezame.Domain.Interfaces {
    /// <summary>
    /// Ejecuta un bloque de trabajo en una única transacción de base de datos. Los
    /// repositorios guardan cambios por operación; dentro de este bloque todas esas
    /// escrituras se confirman o se deshacen juntas.
    /// </summary>
    public interface IUnitOfWork {
        Task<T> ExecuteInTransactionAsync<T>(Func<Task<T>> work, CancellationToken ct = default);
        Task ExecuteInTransactionAsync(Func<Task> work, CancellationToken ct = default);
    }
}

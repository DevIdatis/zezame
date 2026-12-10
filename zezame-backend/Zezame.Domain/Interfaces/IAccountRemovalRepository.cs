namespace Zezame.Domain.Interfaces {
    /// <summary>
    /// Operaciones de datos de la baja de una persona (BL-23). Ignoran el filtro de tenant
    /// a propósito: se ejecutan también desde la tarea programada, sin organización en contexto.
    /// </summary>
    public interface IAccountRemovalRepository {
        Task<bool> HasTimeEntriesAsync(Guid userId);

        /// <summary>
        /// Quita a la persona de todo lo que no es su registro de jornada: sesiones y tokens,
        /// notificaciones, proyectos, tareas abiertas asignadas e invitaciones a su email.
        /// </summary>
        Task DetachAsync(Guid userId, Guid organizationId, string formerEmail, DateTime now);

        /// <summary>Sustituye su nombre en el historial de cambios de registros horarios.</summary>
        Task ReplaceAuditNameAsync(Guid userId, string replacement);

        /// <summary>Personas dadas de baja cuyo plazo de conservación ya terminó.</summary>
        Task<IReadOnlyList<Guid>> GetDueForAnonymizationAsync(DateTime now);
    }
}

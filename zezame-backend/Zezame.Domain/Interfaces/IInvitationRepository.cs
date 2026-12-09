using Zezame.Domain.Entities;

namespace Zezame.Domain.Interfaces {
    public interface IInvitationRepository : IRepository<Invitation> {
        /// <summary>Busca una invitación por el hash de su token (uso anónimo al aceptar). Incluye la organización.</summary>
        Task<Invitation?> GetByTokenHashAsync(string tokenHash);

        /// <summary>Organización de la invitación con ese hash, sin rastrear la entidad (paso previo al bloqueo).</summary>
        Task<Guid?> GetOrganizationIdByTokenHashAsync(string tokenHash);

        /// <summary>Invitaciones de una organización (más recientes primero).</summary>
        Task<IEnumerable<Invitation>> GetByOrganizationAsync(Guid organizationId);

        /// <summary>Invitación de la organización por id (null si es de otra organización).</summary>
        Task<Invitation?> GetInOrganizationAsync(Guid organizationId, Guid invitationId);

        /// <summary>¿Hay una invitación pendiente y vigente para ese email en la organización?</summary>
        Task<bool> HasUsablePendingAsync(Guid organizationId, string email, DateTime nowUtc);

        /// <summary>Invitaciones pendientes y vigentes de la organización (plazas reservadas).</summary>
        Task<int> CountUsablePendingAsync(Guid organizationId, DateTime nowUtc);
    }
}

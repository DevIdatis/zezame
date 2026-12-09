using Zezame.Api.Exceptions;
using Zezame.Api.Models.DTOs;
using Zezame.Domain.Interfaces;

namespace Zezame.Api.Services {
    /// <summary>
    /// Control de plazas de una organización.
    ///
    /// Decisión (ver docs/ARCHITECTURE.md §Plazas): una plaza la ocupa cada usuario
    /// activo y cada invitación pendiente y vigente (reserva). Las operaciones que
    /// consumen plazas se ejecutan en transacción tras bloquear la fila de la
    /// organización, de modo que dos peticiones simultáneas no pueden quedarse con la
    /// última plaza.
    /// </summary>
    public class SeatService(IUserRepository users, IInvitationRepository invitations, IOrganizationRepository orgs) {
        public async Task<SeatUsageDto> GetUsageAsync(Guid organizationId) {
            var org = await orgs.GetByIdAsync(organizationId)
                ?? throw new NotFoundException("Organización no encontrada");
            var active = await users.CountActiveByOrganizationAsync(organizationId);
            var pending = await invitations.CountUsablePendingAsync(organizationId, DateTime.UtcNow);
            return new SeatUsageDto(org.SeatLimit, active, pending, Math.Max(0, org.SeatLimit - active - pending));
        }

        /// <summary>
        /// Exige una plaza libre para una NUEVA reserva o activación (invitar, reenviar
        /// una invitación caducada, reactivar un usuario). Llamar con la organización bloqueada.
        /// </summary>
        public async Task EnsureFreeSeatAsync(Guid organizationId) {
            var usage = await GetUsageAsync(organizationId);
            if (usage.Available <= 0)
                throw new ConflictException(
                    $"Has alcanzado el límite de {usage.Limit} plazas de tu organización " +
                    "(usuarios activos más invitaciones pendientes). Revoca una invitación o desactiva un usuario.");
        }

        /// <summary>
        /// Aceptar una invitación vigente consume la plaza que ella misma reservaba, así
        /// que solo se exige que los usuarios activos no hayan alcanzado ya el límite
        /// (p. ej. si el límite se redujo después de invitar). Llamar con la organización bloqueada.
        /// </summary>
        public async Task EnsureSeatForAcceptanceAsync(Guid organizationId) {
            var usage = await GetUsageAsync(organizationId);
            if (usage.ActiveUsers >= usage.Limit)
                throw new ConflictException(
                    "La organización ha alcanzado su límite de usuarios. Pide a un administrador que libere una plaza.");
        }
    }
}

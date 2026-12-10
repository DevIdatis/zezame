using Zezame.Api.Exceptions;
using Zezame.Api.Models.DTOs;
using Zezame.Domain;
using Zezame.Domain.Entities;
using Zezame.Domain.Interfaces;

namespace Zezame.Api.Services {
    /// <summary>
    /// Jornada de trabajo prevista (objetivos de horas). La de la organización la cambian
    /// Owner y Admin; también la de cada persona (media jornada, turnos), que si no existe
    /// se hereda de la organización. Cualquiera puede ver la suya; quien puede ver el
    /// tiempo de alguien, ve también su jornada.
    /// </summary>
    public class WorkWeekService(IUserRepository users, IOrganizationRepository organizations, TimeAccessService access) {
        /// <summary>La jornada que se aplica a la persona (propia o la de su organización).</summary>
        public async Task<int[]> EffectiveAsync(User user)
            => user.WorkWeekMinutes ?? (await OrganizationOfAsync(user))?.WorkWeekMinutes ?? WorkWeek.Default;

        public async Task<int[]> EffectiveAsync(Guid userId)
            => await users.GetByIdAsync(userId) is { } u ? await EffectiveAsync(u) : WorkWeek.Default;

        public async Task<WorkWeekDto> GetForUserAsync(Guid viewerId, Guid targetId) {
            var (_, target) = await access.EnsureCanViewAsync(viewerId, targetId);
            return await ToDtoAsync(target);
        }

        public async Task<OrganizationWorkWeekDto> GetOrganizationAsync(Guid viewerId) {
            var viewer = await users.GetByIdAsync(viewerId) ?? throw new NotFoundException("Usuario no encontrado");
            var days = (await OrganizationOfAsync(viewer))?.WorkWeekMinutes ?? WorkWeek.Default;
            return new OrganizationWorkWeekDto(days, days.Sum());
        }

        public async Task<OrganizationWorkWeekDto> SetOrganizationAsync(Guid viewerId, int[]? days) {
            var viewer = await users.GetByIdAsync(viewerId) ?? throw new NotFoundException("Usuario no encontrado");
            if (!TimeAccessService.IsAdmin(viewer))
                throw new ForbiddenException("Solo el propietario o un administrador puede cambiar la jornada.");
            Validate(days);
            var organization = await OrganizationOfAsync(viewer) ?? throw new NotFoundException("Organización no encontrada");
            organization.WorkWeekMinutes = days!.ToArray();
            await organizations.UpdateAsync(organization);
            return new OrganizationWorkWeekDto(organization.WorkWeekMinutes, organization.WorkWeekMinutes.Sum());
        }

        /// <summary>Jornada propia de una persona; <paramref name="days"/> null la quita (vuelve a heredar).</summary>
        public async Task<WorkWeekDto> SetForUserAsync(Guid viewerId, Guid targetId, int[]? days) {
            var (viewer, target) = await access.EnsureCanViewAsync(viewerId, targetId);
            if (!TimeAccessService.IsAdmin(viewer))
                throw new ForbiddenException("Solo el propietario o un administrador puede cambiar la jornada.");
            if (days is not null) Validate(days);
            target.WorkWeekMinutes = days?.ToArray();
            await users.UpdateAsync(target);
            return await ToDtoAsync(target);
        }

        private async Task<WorkWeekDto> ToDtoAsync(User user) {
            var organizationDays = (await OrganizationOfAsync(user))?.WorkWeekMinutes ?? WorkWeek.Default;
            var days = user.WorkWeekMinutes ?? organizationDays;
            return new WorkWeekDto(user.Id, days, user.WorkWeekMinutes is not null, organizationDays, days.Sum());
        }

        private async Task<Organization?> OrganizationOfAsync(User user)
            => user.OrganizationId is { } id ? await organizations.GetByIdAsync(id) : null;

        private static void Validate(int[]? days) {
            if (WorkWeek.Validate(days) is { } error) throw new InvalidOperationException(error);
        }
    }
}

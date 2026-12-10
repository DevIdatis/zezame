using Microsoft.AspNetCore.SignalR;
using Zezame.Api.Exceptions;
using Zezame.Api.Hubs;
using Zezame.Domain.Entities;
using Zezame.Domain.Interfaces;
using static Zezame.Domain.Entities.User;

namespace Zezame.Api.Services {
    /// <summary>
    /// Estado de cada persona: «working» (temporizador en marcha), «paused» (en pausa) o
    /// «idle» (sin temporizador). Since = desde cuándo; LastActivityAt = último registro
    /// cerrado de la última semana si está sin actividad.
    /// </summary>
    public sealed record TeamStatusDto(
        Guid UserId,
        string FullName,
        string Role,
        string State,
        DateTime? Since,
        string? ProjectName,
        string? ActivityName,
        string? Description,
        DateTime? LastActivityAt);

    /// <summary>
    /// BL-29 (FB-15): estado del equipo en tiempo real, derivado del temporizador. Lo ven
    /// Owner, Admin y Manager, con las mismas reglas que los informes (un Manager, solo a quien
    /// comparte proyecto con él). Los cambios se avisan por SignalR al grupo de responsables
    /// de la organización con un evento SIN datos: cada cliente vuelve a pedir el estado y la
    /// API aplica los permisos, así nadie recibe datos que no puede ver.
    /// </summary>
    public class TeamStatusService(IUserRepository users, ITimeEntryRepository entries, TimeAccessService access) {
        public const string Working = "working", Paused = "paused", Idle = "idle";

        public async Task<IReadOnlyList<TeamStatusDto>> GetAsync(Guid viewerId) {
            var viewer = await users.GetByIdAsync(viewerId) ?? throw new UnauthorizedException();
            if (viewer.Role is OrganizationRole.Employee)
                throw new ForbiddenException("Solo los responsables ven el estado del equipo.");

            var people = (await access.VisiblePeopleAsync(viewerId))
                .Where(u => u.IsActive && u.RemovedAt is null)
                .ToList();
            var ids = people.Select(u => u.Id).ToList();
            var open = (await entries.GetOpenByUsersAsync(ids))
                .GroupBy(e => e.UserId)
                .ToDictionary(g => g.Key, g => g.First());
            var lastEnd = await entries.GetLastEndByUsersAsync(ids, DateTime.UtcNow.AddDays(-7));

            return people
                .Select(u => {
                    open.TryGetValue(u.Id, out var e);
                    var state = e is null ? Idle : e.Type == EntryType.Work ? Working : Paused;
                    var working = state == Working;
                    return new TeamStatusDto(
                        u.Id, u.FullName, u.Role.ToString(), state,
                        e?.StartTime,
                        working ? e!.Project?.Name : null,
                        working ? e!.Activity?.Name : null,
                        working ? e!.Description : null,
                        state == Idle && lastEnd.TryGetValue(u.Id, out var last) ? last : null);
                })
                .OrderBy(s => s.State == Working ? 0 : s.State == Paused ? 1 : 2)
                .ThenBy(s => s.FullName, StringComparer.Create(new System.Globalization.CultureInfo("es-ES"), true))
                .ToList();
        }
    }

    /// <summary>Aviso «el estado del equipo ha cambiado» a los responsables de la organización.</summary>
    public static class TeamStatusEvents {
        public const string Changed = "TeamStatusChanged";

        public static string LeadsGroup(Guid organizationId) => $"org-leads:{organizationId:N}";

        public static Task NotifyAsync(IHubContext<TimeHub> hub, Guid? organizationId)
            => organizationId is Guid org
                ? hub.Clients.Group(LeadsGroup(org)).SendAsync(Changed)
                : Task.CompletedTask;
    }
}

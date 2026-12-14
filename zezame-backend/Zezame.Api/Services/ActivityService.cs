using Zezame.Api.Exceptions;
using Zezame.Api.Models.DTOs;
using Zezame.Api.Services.Interfaces;
using Zezame.Domain.Entities;
using Zezame.Domain.Interfaces;

namespace Zezame.Api.Services {
    public class ActivityService {
        private readonly IActivityRepository _activities;
        private readonly IProjectRepository _projects;
        private readonly IAuthorizationService _auth;
        private readonly NotificationService _notifications;

        private readonly IUserRepository _users;

        public ActivityService(
            IActivityRepository activities,
            IProjectRepository projects,
            IAuthorizationService auth,
            NotificationService notifications,
            IUserRepository users) {
            _users = users;
            _activities = activities;
            _projects = projects;
            _auth = auth;
            _notifications = notifications;
        }

        public async Task<ActivityDto> CreateAsync(Guid coordinatorId, CreateActivityDto dto) {
            // Quien gestiona el proyecto crea tareas para cualquiera. BL-19: quien solo participa
            // en él (p. ej. un empleado desde el temporizador) puede crearlas, pero para sí mismo.
            try {
                await _auth.EnsureCanManageProjectAsync(coordinatorId, dto.ProjectId);
            } catch (ForbiddenException) {
                await _auth.EnsureCanAccessProjectAsync(coordinatorId, dto.ProjectId);
                if (dto.AssignedToId.HasValue && dto.AssignedToId.Value != coordinatorId)
                    throw new ForbiddenException("Solo puedes crear tareas asignadas a ti. Pide a tu responsable que la asigne a otra persona.");
                dto = dto with { AssignedToId = coordinatorId };
            }

            var project = await _projects.GetByIdAsync(dto.ProjectId)
                ?? throw new NotFoundException("Proyecto no encontrado");

            // La persona asignada debe ser de la misma organización que el proyecto.
            if (dto.AssignedToId.HasValue) {
                var assignee = await _users.GetInOrganizationAsync(project.OrganizationId, dto.AssignedToId.Value);
                if (assignee is null || !assignee.IsActive)
                    throw new NotFoundException("Usuario asignado no encontrado");
            }

            var activity = new Activity {
                Name = dto.Name,
                Description = dto.Description,
                Emoji = dto.Emoji,
                ProjectId = dto.ProjectId,
                OrganizationId = project.OrganizationId,
                AssignedToId = dto.AssignedToId,
                CreatedById = coordinatorId,
                EstimatedMinutes = dto.EstimatedMinutes
            };

            await _activities.AddAsync(activity);

            // Avisar a la persona asignada (si no es quien la crea)
            if (dto.AssignedToId.HasValue && dto.AssignedToId.Value != coordinatorId) {
                await _notifications.NotifyAsync(
                    dto.AssignedToId.Value,
                    "Nueva actividad asignada 📌",
                    $"Se te ha asignado la actividad «{activity.Name}».",
                    NotificationType.Activity, NotificationCategory.Tasks);
            }

            // Con proyecto y persona asignada cargados (si no, saldrían «Unknown» y sin nombre).
            return await DetailedDtoAsync(activity.Id);
        }

        public async Task<IEnumerable<ActivityDto>> GetMyActivitiesAsync(Guid userId) {
            var activities = await _activities.GetByAssigneeAsync(userId);
            return activities.Select(MapToDto);
        }

        public async Task<IEnumerable<ActivityDto>> GetByProjectAsync(Guid projectId, Guid userId) {
            // Comprobación de pertenencia: impide listar actividades de proyectos ajenos (IDOR).
            await _auth.EnsureCanAccessProjectAsync(userId, projectId);
            var activities = await _activities.GetByProjectAsync(projectId);
            return activities.Select(MapToDto);
        }

        // ===== Edición, estado y borrado (BL-20) =====

        /// <summary>Edita nombre, descripción, emoji, persona asignada y estimación. Solo quien gestiona el proyecto.</summary>
        public async Task<ActivityDto> UpdateAsync(Guid userId, Guid activityId, UpdateActivityDto dto) {
            var activity = await LoadForWriteAsync(userId, activityId);
            await _auth.EnsureCanManageProjectAsync(userId, activity.ProjectId);

            var previousAssignee = activity.AssignedToId;
            if (dto.AssignedToId.HasValue && dto.AssignedToId != previousAssignee) {
                var assignee = await _users.GetInOrganizationAsync(activity.OrganizationId, dto.AssignedToId.Value);
                if (assignee is null || !assignee.IsActive)
                    throw new NotFoundException("Usuario asignado no encontrado");
            }

            activity.Name = dto.Name.Trim();
            activity.Description = string.IsNullOrWhiteSpace(dto.Description) ? null : dto.Description.Trim();
            activity.Emoji = string.IsNullOrWhiteSpace(dto.Emoji) ? null : dto.Emoji;
            activity.AssignedToId = dto.AssignedToId;
            activity.EstimatedMinutes = dto.EstimatedMinutes;
            await _activities.UpdateAsync(activity);

            if (dto.AssignedToId.HasValue && dto.AssignedToId != previousAssignee && dto.AssignedToId != userId) {
                await _notifications.NotifyAsync(
                    dto.AssignedToId.Value,
                    "Nueva actividad asignada 📌",
                    $"Se te ha asignado la actividad «{activity.Name}».",
                    NotificationType.Activity, NotificationCategory.Tasks);
            }
            return await DetailedDtoAsync(activityId);
        }

        /// <summary>
        /// Cambia el estado. Puede quien gestiona el proyecto y también la persona asignada
        /// (para marcar su tarea en curso o hecha).
        /// </summary>
        public async Task<ActivityDto> UpdateStatusAsync(Guid userId, Guid activityId, UpdateActivityStatusDto dto) {
            var status = Validation.ActivityStatuses.Parse(dto.Status)
                ?? throw new InvalidOperationException("Estado no válido: usa Todo, InProgress, Done o Cancelled.");
            var activity = await LoadForWriteAsync(userId, activityId);
            if (activity.AssignedToId != userId)
                await _auth.EnsureCanManageProjectAsync(userId, activity.ProjectId);

            activity.Status = status;
            await _activities.UpdateAsync(activity);
            return await DetailedDtoAsync(activityId);
        }

        /// <summary>
        /// Borra (lógicamente) la tarea. Si ya tiene horas registradas no se borra, para no
        /// dejar registros sin tarea en los informes: se pide cancelarla.
        /// </summary>
        public async Task DeleteAsync(Guid userId, Guid activityId) {
            var activity = await LoadForWriteAsync(userId, activityId);
            await _auth.EnsureCanManageProjectAsync(userId, activity.ProjectId);
            if (await _activities.HasTimeEntriesAsync(activityId))
                throw new ConflictException("La tarea tiene horas registradas: márcala como cancelada en lugar de borrarla.");
            await _activities.DeleteAsync(activityId);
        }

        // Tarea sin navegaciones ni seguimiento (para modificar y guardar solo esa fila).
        // Sin acceso al proyecto → 404, igual que con tareas de otra organización.
        private async Task<Activity> LoadForWriteAsync(Guid userId, Guid activityId) {
            var activity = await _activities.GetByIdAsync(activityId)
                ?? throw new NotFoundException("Tarea no encontrada");
            if (activity.AssignedToId != userId) {
                try {
                    await _auth.EnsureCanAccessProjectAsync(userId, activity.ProjectId);
                } catch (NotFoundException) {
                    throw new NotFoundException("Tarea no encontrada");
                }
            }
            return activity;
        }

        private async Task<ActivityDto> DetailedDtoAsync(Guid activityId)
            => MapToDto(await _activities.GetDetailedAsync(activityId) ?? throw new NotFoundException("Tarea no encontrada"));

        private static ActivityDto MapToDto(Activity a) => new(
            a.Id,
            a.Name,
            a.Description,
            a.Emoji,
            a.Status.ToString(),
            a.ProjectId,
            a.Project?.Name ?? "Unknown",
            a.AssignedTo?.FullName,
            a.EstimatedMinutes,
            a.TimeEntries is null ? null : Durations.ToMinutes(a.TimeEntries.Where(te => te.Type == EntryType.Work && !te.IsDeleted).Sum(Durations.Seconds)),
            a.CreatedAt,
            a.AssignedToId
        );
    }
}

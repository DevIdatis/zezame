using Zezame.Api.Exceptions;
using Zezame.Api.Models.DTOs;
using Zezame.Api.Services.Interfaces;
using Zezame.Domain.Entities;
using Zezame.Domain.Interfaces;
using static Zezame.Api.Models.AuthDtos;

namespace Zezame.Api.Services {
    public class ProjectService(
        IProjectRepository projects,
        IUserRepository users,
        Interfaces.IAuthorizationService auth,
        NotificationService notifications) : IProjectService {
        private readonly IProjectRepository _projects = projects;
        private readonly IUserRepository _users = users;
        private readonly Interfaces.IAuthorizationService _auth = auth;
        private readonly NotificationService _notifications = notifications;

        public async Task<ProjectDto> CreateAsync(Guid coordinatorId, CreateProjectDto dto) {
            // Verificar que puede crear proyectos (Manager/Admin/Owner).
            await _auth.EnsureCanCreateProjectsAsync(coordinatorId);

            var owner = await _users.GetByIdAsync(coordinatorId)
                ?? throw new NotFoundException("Usuario no encontrado");
            if (owner.OrganizationId is null)
                throw new InvalidOperationException("El usuario no pertenece a ninguna organización");

            var project = new Project {
                Name = dto.Name,
                Description = dto.Description,
                Color = dto.Color ?? "from-coral to-cyan",
                Emoji = dto.Emoji,
                Deadline = dto.Deadline,
                Status = ProjectStatus.Active,
                OwnerId = coordinatorId,
                OrganizationId = owner.OrganizationId.Value
            };

            await _projects.AddAsync(project);

            return MapToDto(project, owner.FullName, owner);
        }

        public async Task<IEnumerable<ProjectDto>> GetProjectsAsync(Guid userId, ProjectStatus? status = null) {
            var user = await _users.GetByIdAsync(userId) ?? throw new UnauthorizedException();
            var seesAll = user.Role is OrganizationRole.Admin or OrganizationRole.Owner;
            var projects = await _projects.GetAllWithStatsAsync(userId, status, seesAll);
            return projects.Select(p => MapToDto(p, p.Owner?.FullName ?? "Unknown", user));
        }

        public async Task<ProjectDto?> GetByIdAsync(Guid id, Guid userId) {
            await _auth.EnsureCanAccessProjectAsync(userId, id);
            var project = await _projects.GetByIdWithMembersAsync(id);
            var viewer = await _users.GetByIdAsync(userId);
            return project == null ? null : MapToDto(project, project.Owner?.FullName ?? "Unknown", viewer);
        }

        public async Task<ProjectDto> UpdateAsync(Guid projectId, Guid userId, UpdateProjectDto dto) {
            await _auth.EnsureCanManageProjectAsync(userId, projectId);

            var project = await _projects.GetByIdWithMembersAsync(projectId)
                ?? throw new NotFoundException("Proyecto no encontrado");

            if (dto.Name is not null) project.Name = dto.Name;
            if (dto.Description is not null) project.Description = dto.Description;
            if (dto.Color is not null) project.Color = dto.Color;
            if (dto.Emoji is not null) project.Emoji = dto.Emoji;
            if (dto.ClearDeadline) project.Deadline = null;
            else if (dto.Deadline.HasValue) project.Deadline = dto.Deadline;
            if (dto.Status is not null && Enum.TryParse<ProjectStatus>(dto.Status, true, out var st))
                project.Status = st;

            await _projects.UpdateAsync(project);
            var viewer = await _users.GetByIdAsync(userId);
            return MapToDto(project, project.Owner?.FullName ?? "Unknown", viewer);
        }

        public async Task DeleteAsync(Guid projectId, Guid userId) {
            await _auth.EnsureCanManageProjectAsync(userId, projectId);
            await _projects.DeleteAsync(projectId); // soft-delete
        }

        public async Task AddMemberAsync(Guid projectId, Guid coordinatorId, Guid userId) {
            await _auth.EnsureCanManageProjectAsync(coordinatorId, projectId);

            var project = await _projects.GetByIdAsync(projectId)
                ?? throw new NotFoundException("Proyecto no encontrado");

            var user = await _users.GetByIdAsync(userId)
                ?? throw new NotFoundException("Usuario no encontrado");

            // El usuario debe pertenecer a la misma organización que el proyecto.
            if (user.OrganizationId != project.OrganizationId)
                throw new ForbiddenException("El usuario no pertenece a esta organización");

            if (await _projects.IsMemberAsync(projectId, userId))
                throw new InvalidOperationException("Usuario ya es miembro");

            await _projects.AddMemberAsync(new ProjectMember {
                ProjectId = projectId,
                UserId = userId
            });

            await _notifications.NotifyAsync(
                userId,
                "Te han añadido a un proyecto 👥",
                $"Ahora formas parte del proyecto «{project.Name}».",
                NotificationType.Project, NotificationCategory.Tasks);
        }

        public async Task<IEnumerable<UserOrgDto>> GetMembersSameOrganization(Guid userId) {
            var owner = await _users.GetByIdAsync(userId)
                ?? throw new UnauthorizedException();

            var usersSameOrg = await _users.GetAllByOrganization(owner.OrganizationId!.Value);
            //var usersSameOrg = await _users.GetAllAsync(x => x.Role == OrganizationRole.Employee && x.OrganizationId == owner.OrganizationId);
            return usersSameOrg.Select(x => MapToDtoUser(x));

        }

        public async Task<IEnumerable<UserOrgDto>> GetProjectMembersAsync(Guid projectId, Guid userId) {
            await _auth.EnsureCanAccessProjectAsync(userId, projectId);
            var project = await _projects.GetByIdWithMembersAsync(projectId)
                ?? throw new NotFoundException("Proyecto no encontrado");

            // Si GetByIdWithMembersAsync no incluye User en Members, hay que ajustar el repo.
            return project.Members?
                .Select(m => MapToDtoUser(m.User!))
                .Where(u => u != null)
                .ToList() ?? new List<UserOrgDto>();
        }

        public async Task RemoveMemberAsync(Guid projectId, Guid coordinatorId, Guid userId) {
            await _auth.EnsureCanManageProjectAsync(coordinatorId, projectId);

            if (!await _projects.IsMemberAsync(projectId, userId))
                throw new NotFoundException("El usuario no es miembro del proyecto");

            await _projects.RemoveMemberAsync(projectId, userId);

            await _notifications.NotifyAsync(
                userId,
                "Te han quitado de un proyecto",
                "Ya no formas parte del proyecto.",
                NotificationType.Project, NotificationCategory.Tasks);
        }

        /// <summary>Espejo de AuthorizationService.EnsureCanManageProjectAsync, para la interfaz.</summary>
        private static bool CanManage(Project p, User? viewer) =>
            viewer is not null && (
                viewer.Role is OrganizationRole.Admin or OrganizationRole.Owner
                || p.OwnerId == viewer.Id
                || (viewer.Role == OrganizationRole.Manager && (p.Members?.Any(m => m.UserId == viewer.Id) ?? false)));

        private static ProjectDto MapToDto(Project p, string ownerName, User? viewer) {
            var totalSeconds = p.TimeEntries?
                .Where(te => te.Type == EntryType.Work && !te.IsDeleted)
                .Sum(Durations.Seconds) ?? 0;
            var hours = Durations.ToHours(totalSeconds);

            // Las tareas canceladas no cuentan para el progreso (ni en el total ni como hechas).
            var tasksTotal = p.Activities?.Count(a => !a.IsDeleted && a.Status != ActivityStatus.Cancelled) ?? 0;
            var tasksCompleted = p.Activities?.Count(a => !a.IsDeleted && a.Status == ActivityStatus.Done) ?? 0;
            var progress = tasksTotal > 0
                ? (int)Math.Round((double)tasksCompleted / tasksTotal * 100)
                : 0;

            return new ProjectDto(
                p.Id,
                p.Name,
                p.Description,
                p.Color,
                p.Emoji,
                p.Status.ToString(),
                p.Deadline,
                hours,
                progress,
                p.Members?.Count ?? 0,
                tasksCompleted,
                tasksTotal,
                p.OwnerId,
                ownerName,
                p.CreatedAt,
                CanManage(p, viewer)
            );
        }
        private static UserOrgDto MapToDtoUser(User n)
            => new(n.Id, n.Email, n.FullName, n.Role, n.AvatarKey);
    }
}

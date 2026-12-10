using Zezame.Api.Exceptions;
using Zezame.Domain.Entities;
using Zezame.Domain.Interfaces;
using static Zezame.Domain.Entities.User;

namespace Zezame.Api.Services {
    /// <summary>
    /// Quién puede ver o corregir el tiempo de quién dentro de una organización:
    /// cada persona, el suyo; Owner y Admin, el de cualquiera de su organización;
    /// un Manager puede ver (no corregir) el de las personas con las que comparte proyecto.
    /// Alguien de otra organización recibe siempre 404 (no se confirma que exista).
    /// </summary>
    public class TimeAccessService(IUserRepository users, IProjectRepository projects) {
        public async Task<(User Viewer, User Target)> EnsureCanViewAsync(Guid viewerId, Guid targetId) {
            var (viewer, target) = await LoadAsync(viewerId, targetId);
            if (viewer.Id == target.Id || IsAdmin(viewer)) return (viewer, target);
            if (viewer.Role == OrganizationRole.Manager &&
                (await projects.GetTeammateUserIdsAsync(viewer.Id)).Contains(target.Id))
                return (viewer, target);
            throw new ForbiddenException("No puedes ver el tiempo de esta persona.");
        }

        public async Task<(User Editor, User Target)> EnsureCanEditAsync(Guid editorId, Guid targetId) {
            var (editor, target) = await LoadAsync(editorId, targetId);
            if (editor.Id == target.Id || IsAdmin(editor)) return (editor, target);
            throw new ForbiddenException("Solo la propia persona o un administrador pueden corregir estos registros.");
        }

        /// <summary>Personas cuyo tiempo puede consultar el usuario (él incluido).</summary>
        public async Task<IReadOnlyList<User>> VisiblePeopleAsync(Guid viewerId) {
            var viewer = await users.GetByIdAsync(viewerId) ?? throw new UnauthorizedException();
            if (viewer.OrganizationId is not Guid orgId) throw new ForbiddenException("Sin organización.");
            var all = (await users.GetAllByOrganization(orgId)).ToList();
            if (IsAdmin(viewer)) return all;
            if (viewer.Role == OrganizationRole.Manager) {
                var team = (await projects.GetTeammateUserIdsAsync(viewer.Id)).ToHashSet();
                return all.Where(u => u.Id == viewer.Id || team.Contains(u.Id)).ToList();
            }
            return all.Where(u => u.Id == viewer.Id).ToList();
        }

        public static bool IsAdmin(User u) => u.Role is OrganizationRole.Admin or OrganizationRole.Owner;

        private async Task<(User, User)> LoadAsync(Guid viewerId, Guid targetId) {
            var viewer = await users.GetByIdAsync(viewerId) ?? throw new UnauthorizedException();
            if (viewer.OrganizationId is not Guid orgId) throw new NotFoundException("Usuario no encontrado");
            var target = viewerId == targetId ? viewer
                : await users.GetInOrganizationAsync(orgId, targetId) ?? throw new NotFoundException("Usuario no encontrado");
            return (viewer, target);
        }
    }
}

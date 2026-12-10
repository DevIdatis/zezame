using Zezame.Api.Exceptions;
using Zezame.Api.Models.DTOs;
using Zezame.Domain.Entities;
using Zezame.Domain.Interfaces;

namespace Zezame.Api.Services {
    /// <summary>
    /// La propia cuenta (BL-23): darse de baja y descargar los datos personales
    /// (derechos de supresión y portabilidad, arts. 17 y 20 RGPD).
    /// </summary>
    public class AccountService(
        IUserRepository users,
        IOrganizationRepository orgs,
        ITimeEntryRepository entries,
        IActivityRepository activities,
        INotificationRepository notifications,
        AccountRemovalService removal,
        TimeProvider clock) {

        /// <summary>
        /// Baja de la propia cuenta, confirmada con la contraseña. El propietario no puede:
        /// antes debe ceder la propiedad (o pedir el cierre de la organización).
        /// </summary>
        public async Task<AccountRemovalDto> RemoveSelfAsync(Guid userId, DeleteMyAccountDto dto) {
            var user = await users.GetByIdAsync(userId) ?? throw new UnauthorizedException();
            if (user.IsPlatformAdmin)
                throw new ConflictException("Las cuentas de administración de la plataforma no se dan de baja desde aquí.");
            if (user.Role == OrganizationRole.Owner)
                throw new ConflictException(
                    "Eres el propietario de la organización: transfiere la propiedad a otra persona antes de darte de baja, " +
                    "o solicita el cierre de la organización.");
            if (string.IsNullOrEmpty(dto.Password) || !BCrypt.Net.BCrypt.Verify(dto.Password, user.PasswordHash))
                throw new InvalidOperationException("La contraseña no es correcta.");
            return await removal.RemoveAsync(user, anonymizeNow: false);
        }

        /// <summary>Datos personales de quien lo pide, en JSON legible y reutilizable.</summary>
        public async Task<object> ExportAsync(Guid userId) {
            var user = await users.GetByIdAsync(userId) ?? throw new UnauthorizedException();
            var org = user.OrganizationId is Guid orgId ? await orgs.GetByIdAsync(orgId) : null;
            var myEntries = (await entries.GetByUserAsync(userId)).OrderBy(e => e.StartTime);
            var myTasks = await activities.GetByAssigneeAsync(userId);
            var myNotifications = await notifications.GetByUserAsync(userId, take: 10_000);

            return new {
                exportedAt = clock.GetUtcNow().UtcDateTime,
                notice = "Datos personales tratados por Zezame por cuenta de tu organización. Horas en UTC.",
                profile = new {
                    user.Email,
                    user.FullName,
                    role = user.Role.ToString(),
                    user.EmailConfirmed,
                    user.Timezone,
                    user.Language,
                    workWeekMinutes = user.WorkWeekMinutes,
                    // BL-38: es un dato que diste tú, así que se incluye en tu copia (no en informes).
                    birthday = user.BirthdayMonth is int bm && user.BirthdayDay is int bd ? $"{bd:00}/{bm:00}" : null,
                    user.BirthdayConsentAt,
                    user.CreatedAt,
                },
                organization = org is null ? null : new { org.Name },
                timeEntries = myEntries.Select(e => new {
                    e.StartTime,
                    e.EndTime,
                    e.DurationMin,
                    type = e.Type == EntryType.Work ? "Trabajo" : "Pausa",
                    project = e.Project?.Name,
                    task = e.Activity?.Name,
                    e.Description,
                }),
                assignedTasks = myTasks.Select(a => new {
                    a.Name, a.Description, status = a.Status.ToString(), project = a.Project?.Name, a.EstimatedMinutes, a.CreatedAt,
                }),
                notifications = myNotifications.Select(n => new { n.Title, n.Message, n.IsRead, n.CreatedAt }),
            };
        }
    }
}

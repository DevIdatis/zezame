using Zezame.Api.Exceptions;
using Zezame.Api.Models.DTOs;
using Zezame.Domain.Entities;
using Zezame.Domain.Interfaces;

namespace Zezame.Api.Services {
    /// <summary>
    /// Baja de personas (RGPD, BL-23).
    ///
    /// Zezame es encargado del tratamiento; la organización es responsable y debe conservar el
    /// registro de jornada 4 años (art. 34.9 ET; art. 17.3.b RGPD). Por eso la baja:
    /// 1. Quita el acceso y borra ya todo lo que no es el registro: email (se libera), contraseña,
    ///    sesiones, tokens, notificaciones, preferencias, proyectos, tareas abiertas e invitaciones.
    /// 2. Conserva solo el nombre junto a los registros horarios hasta RetainUntil (4 años desde la
    ///    baja) y después lo anonimiza una tarea diaria.
    /// 3. Si no hay registros horarios, o la organización lo pide expresamente, anonimiza en el acto.
    /// </summary>
    public class AccountRemovalService(
        IUserRepository users,
        IAccountRemovalRepository store,
        IUnitOfWork unitOfWork,
        TimeProvider clock,
        ILogger<AccountRemovalService> logger) {

        public const string AnonymizedName = "Persona dada de baja";
        public const int RetentionYears = 4;

        public static string TombstoneEmail(Guid userId) => $"baja-{userId:N}@eliminado.invalid";

        public async Task<AccountRemovalDto> RemoveAsync(User user, bool anonymizeNow) {
            if (user.RemovedAt is not null) throw new NotFoundException("Usuario no encontrado");
            var now = clock.GetUtcNow().UtcDateTime;
            var formerEmail = user.Email;
            var hasRecords = await store.HasTimeEntriesAsync(user.Id);

            await unitOfWork.ExecuteInTransactionAsync(async () => {
                user.IsActive = false;
                user.RemovedAt = now;
                user.Email = TombstoneEmail(user.Id);
                // Hash de un valor aleatorio que nadie conoce: no se puede iniciar sesión.
                user.PasswordHash = BCrypt.Net.BCrypt.HashPassword(Guid.NewGuid().ToString("N") + Guid.NewGuid().ToString("N"));
                user.EmailConfirmed = false;
                user.FailedLoginAttempts = 0;
                user.LockoutEndsAt = null;
                TwoFactorService.Clear(user);
                user.AvatarKey = null;
                user.Timezone = null;
                user.Language = null;
                user.WorkWeekMinutes = null;
                user.EmailNotifications = null;
                user.BirthdayMonth = user.BirthdayDay = null;
                user.BirthdayConsentAt = null;

                if (!hasRecords || anonymizeNow) {
                    user.FullName = AnonymizedName;
                    user.AnonymizedAt = now;
                    user.RetainUntil = null;
                } else {
                    user.RetainUntil = now.AddYears(RetentionYears);
                }

                await users.UpdateAsync(user);
                if (user.OrganizationId is Guid orgId)
                    await store.DetachAsync(user.Id, orgId, formerEmail, now);
                if (user.AnonymizedAt is not null)
                    await store.ReplaceAuditNameAsync(user.Id, AnonymizedName);
            });

            logger.LogInformation("Baja de la persona {UserId} (anonimizada: {Anonymized})", user.Id, user.AnonymizedAt is not null);
            return new AccountRemovalDto(user.AnonymizedAt is not null, user.RetainUntil);
        }

        /// <summary>Anonimiza a quienes ya cumplieron el plazo de conservación. Devuelve cuántos.</summary>
        public async Task<int> AnonymizeDueAsync() {
            var now = clock.GetUtcNow().UtcDateTime;
            var due = await store.GetDueForAnonymizationAsync(now);
            foreach (var id in due) {
                var user = await users.GetByIdAsync(id);
                if (user is null || user.AnonymizedAt is not null) continue;
                user.FullName = AnonymizedName;
                user.AnonymizedAt = now;
                user.RetainUntil = null;
                await users.UpdateAsync(user);
                await store.ReplaceAuditNameAsync(id, AnonymizedName);
            }
            if (due.Count > 0) logger.LogInformation("Anonimizadas {Count} personas tras su plazo de conservación", due.Count);
            return due.Count;
        }
    }

    /// <summary>Tarea diaria que anonimiza las bajas cuyo plazo de conservación terminó.</summary>
    public sealed class RetentionAnonymizationJob(IServiceScopeFactory scopes, ILogger<RetentionAnonymizationJob> logger)
        : BackgroundService {
        protected override async Task ExecuteAsync(CancellationToken stoppingToken) {
            // Primer pase poco después de arrancar; luego una vez al día.
            await Task.Delay(TimeSpan.FromMinutes(1), stoppingToken);
            using var timer = new PeriodicTimer(TimeSpan.FromDays(1));
            do {
                try {
                    using var scope = scopes.CreateScope();
                    await scope.ServiceProvider.GetRequiredService<AccountRemovalService>().AnonymizeDueAsync();
                } catch (Exception ex) when (ex is not OperationCanceledException) {
                    logger.LogError(ex, "Fallo en la anonimización programada de bajas");
                }
            } while (await timer.WaitForNextTickAsync(stoppingToken));
        }
    }
}

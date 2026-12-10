using Zezame.Api.Exceptions;
using Zezame.Domain.Entities;
using Zezame.Domain.Interfaces;

namespace Zezame.Api.Services {
    public record BirthdayDto(int? Month, int? Day, DateTime? ConsentAt);
    /// <summary>Guardar exige el consentimiento expreso para que lo vea la organización.</summary>
    public record UpdateBirthdayDto(int Month, int Day, bool Consent);
    public record UpcomingBirthdayDto(Guid UserId, string FullName, string? AvatarKey, int Month, int Day, int DaysUntil, bool IsMe);

    /// <summary>
    /// BL-38 (FB-02): cumpleaños del equipo. Solo día y mes, opcional y con consentimiento;
    /// lo ven únicamente las personas de la misma organización. El 29 de febrero se celebra
    /// el 28 los años que no son bisiestos.
    /// </summary>
    public class BirthdayService(IUserRepository users, RequestTimeZone zone, TimeProvider clock) {
        public const int UpcomingDays = 7;

        public async Task<BirthdayDto> GetAsync(Guid userId) {
            var user = await users.GetByIdAsync(userId) ?? throw new NotFoundException("Usuario no encontrado");
            return ToDto(user);
        }

        public async Task<BirthdayDto> SetAsync(Guid userId, UpdateBirthdayDto dto) {
            if (!dto.Consent)
                throw new InvalidOperationException("Para guardarlo tienes que aceptar que lo vea tu organización.");
            if (dto.Month is < 1 or > 12 || dto.Day < 1 || dto.Day > DateTime.DaysInMonth(2024, dto.Month))
                throw new InvalidOperationException("Esa fecha no existe.");
            var user = await users.GetByIdAsync(userId) ?? throw new NotFoundException("Usuario no encontrado");
            user.BirthdayMonth = dto.Month;
            user.BirthdayDay = dto.Day;
            user.BirthdayConsentAt = clock.GetUtcNow().UtcDateTime;
            await users.UpdateAsync(user);
            return ToDto(user);
        }

        public async Task RemoveAsync(Guid userId) {
            var user = await users.GetByIdAsync(userId) ?? throw new NotFoundException("Usuario no encontrado");
            user.BirthdayMonth = user.BirthdayDay = null;
            user.BirthdayConsentAt = null;
            await users.UpdateAsync(user);
        }

        /// <summary>Cumpleaños de mi organización en los próximos 7 días (hoy incluido).</summary>
        public async Task<IReadOnlyList<UpcomingBirthdayDto>> UpcomingAsync(Guid userId) {
            var me = await users.GetByIdAsync(userId) ?? throw new NotFoundException("Usuario no encontrado");
            if (me.OrganizationId is not Guid orgId) return [];
            var tz = await zone.ResolveAsync(userId);
            var today = DateOnly.FromDateTime(TimeZoneInfo.ConvertTimeFromUtc(clock.GetUtcNow().UtcDateTime, tz));

            return (await users.GetAllByOrganization(orgId))
                .Where(u => u.IsActive && u.RemovedAt is null && u.BirthdayMonth is not null && u.BirthdayDay is not null)
                .Select(u => new UpcomingBirthdayDto(u.Id, u.FullName, u.AvatarKey, u.BirthdayMonth!.Value, u.BirthdayDay!.Value,
                    DaysUntil(today, u.BirthdayMonth.Value, u.BirthdayDay.Value), u.Id == userId))
                .Where(b => b.DaysUntil < UpcomingDays)
                .OrderBy(b => b.DaysUntil).ThenBy(b => b.FullName)
                .ToList();
        }

        /// <summary>Fecha en que se celebra ese año (29/02 → 28/02 si no es bisiesto).</summary>
        public static DateOnly OccurrenceIn(int year, int month, int day)
            => new(year, month, Math.Min(day, DateTime.DaysInMonth(year, month)));

        public static int DaysUntil(DateOnly today, int month, int day) {
            var next = OccurrenceIn(today.Year, month, day);
            if (next < today) next = OccurrenceIn(today.Year + 1, month, day);
            return next.DayNumber - today.DayNumber;
        }

        private static BirthdayDto ToDto(User u) => new(u.BirthdayMonth, u.BirthdayDay, u.BirthdayConsentAt);
    }

    /// <summary>
    /// BL-38: el día del cumpleaños (a partir de las 8:00 en la zona de la persona) avisa en la
    /// campana a la persona y a su organización. Solo en la aplicación, nunca por email.
    /// </summary>
    public class BirthdayGreetingService(IUserRepository users, INotificationRepository notificationRepo,
        NotificationService notifications, ILogger<BirthdayGreetingService> logger) {
        public const int FromHour = 8;
        public static string SelfTitle(string firstName) => $"¡Feliz cumpleaños, {firstName}! 🎂";
        public static string TeamTitle(string fullName) => $"Hoy es el cumpleaños de {fullName} 🎂";

        public async Task<int> GreetAsync(DateTime nowUtc) {
            var greeted = 0;
            foreach (var person in await users.GetWithBirthdayAsync()) {
                var tz = TimeZones.TryResolve(person.Timezone) ?? TimeZoneInfo.Utc;
                var local = TimeZoneInfo.ConvertTimeFromUtc(nowUtc, tz);
                var today = DateOnly.FromDateTime(local);
                if (local.Hour < FromHour || BirthdayService.OccurrenceIn(today.Year, person.BirthdayMonth!.Value, person.BirthdayDay!.Value) != today)
                    continue;
                var firstName = person.FullName.Split(' ', StringSplitOptions.RemoveEmptyEntries).FirstOrDefault() ?? person.FullName;
                // El aviso a la propia persona marca que hoy ya se felicitó.
                if (await notificationRepo.ExistsSinceAsync(person.Id, SelfTitle(firstName), TimeZones.LocalMidnightToUtc(today, tz)))
                    continue;

                await notifications.NotifyAsync(person.Id, SelfTitle(firstName),
                    "Todo el equipo de Zezame te desea un gran día.", NotificationType.Info);
                foreach (var mate in await users.GetAllByOrganization(person.OrganizationId!.Value)) {
                    if (mate.Id == person.Id || !mate.IsActive || mate.RemovedAt is not null) continue;
                    await notifications.NotifyAsync(mate.Id, TeamTitle(person.FullName),
                        "Aprovecha para felicitarle.", NotificationType.Info);
                }
                greeted++;
            }
            if (greeted > 0) logger.LogInformation("Cumpleaños felicitados: {Count}", greeted);
            return greeted;
        }
    }

    /// <summary>Revisa cada hora si hay cumpleaños que felicitar.</summary>
    public sealed class BirthdayJob(IServiceScopeFactory scopes, ILogger<BirthdayJob> logger) : BackgroundService {
        protected override async Task ExecuteAsync(CancellationToken stoppingToken) {
            await Task.Delay(TimeSpan.FromMinutes(2), stoppingToken);
            using var timer = new PeriodicTimer(TimeSpan.FromHours(1));
            do {
                try {
                    using var scope = scopes.CreateScope();
                    await scope.ServiceProvider.GetRequiredService<BirthdayGreetingService>().GreetAsync(DateTime.UtcNow);
                } catch (Exception ex) when (ex is not OperationCanceledException) {
                    logger.LogError(ex, "Fallo al revisar cumpleaños");
                }
            } while (await timer.WaitForNextTickAsync(stoppingToken));
        }
    }
}

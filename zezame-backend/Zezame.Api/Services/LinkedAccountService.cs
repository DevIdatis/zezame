using Zezame.Api.Exceptions;
using Zezame.Domain.Entities;
using Zezame.Domain.Interfaces;

namespace Zezame.Api.Services {
    /// <summary>
    /// BL-37: cuentas enlazadas. Un mismo email puede tener una cuenta en cada organización
    /// (consultores, gestorías, personas con dos empleos). Cada cuenta es de su organización:
    /// rol, jornada, registros, verificación en dos pasos y baja son suyos, y el aislamiento
    /// entre organizaciones no cambia. Lo que comparten es la identidad:
    /// - una sola contraseña (cambiarla o restablecerla la cambia en todas);
    /// - un solo contador de intentos fallidos y bloqueo (es la misma contraseña);
    /// - la verificación del email.
    ///
    /// Solo se enlaza quien demuestra la contraseña: aceptar una invitación o crear otra
    /// organización con un email que ya tiene cuenta exige escribir la contraseña actual, y
    /// cambiar el email del perfil a uno que ya existe sigue prohibido. Así, poder cambiar de
    /// organización sin volver a escribirla no da acceso a nada que la persona no pudiera abrir.
    /// </summary>
    public class LinkedAccountService(IUserRepository users, IConfiguration cfg, ILogger<LinkedAccountService> logger) {
        // Hash con el mismo coste que los reales: si el email no existe se verifica contra
        // él igualmente, para que el tiempo de respuesta no revele qué emails tienen cuenta.
        private static readonly string DummyPasswordHash = BCrypt.Net.BCrypt.HashPassword(Guid.NewGuid().ToString("N"));

        private int MaxFailedLogins => cfg.GetValue("Auth:MaxFailedLogins", 5);
        private TimeSpan LockoutDuration => TimeSpan.FromMinutes(cfg.GetValue("Auth:LockoutMinutes", 15));

        public Task<IReadOnlyList<User>> FindAsync(string email) => users.GetLinkedAccountsAsync(email);

        /// <summary>
        /// Comprueba la contraseña de las cuentas del email (con el bloqueo por intentos fallidos)
        /// y devuelve las que la comparten. Lanza 401 si no coincide y 429 si está bloqueado.
        /// </summary>
        public async Task<IReadOnlyList<User>> VerifyPasswordAsync(
            IReadOnlyList<User> accounts, string password, string wrongPasswordMessage = "Credenciales inválidas") {
            if (accounts.Count == 0) {
                BCrypt.Net.BCrypt.Verify(password, DummyPasswordHash);
                throw new UnauthorizedAccessException(wrongPasswordMessage);
            }

            var reference = accounts[0];
            EnsureNotLockedOut(reference, "Vuelve a intentarlo en {0} min o restablece tu contraseña.");

            if (!BCrypt.Net.BCrypt.Verify(password, reference.PasswordHash)) {
                await RecordFailureAsync(reference);
                throw new UnauthorizedAccessException(wrongPasswordMessage);
            }
            // Las cuentas enlazadas comparten el hash; si alguna lo tuviera distinto (no debería),
            // la contraseña escrita no la abre y queda fuera.
            return accounts.Where(a => a.PasswordHash == reference.PasswordHash).ToList();
        }

        /// <summary>429 mientras dure el bloqueo por intentos fallidos.</summary>
        public static void EnsureNotLockedOut(User user, string hintFormat = "Vuelve a intentarlo en {0} min.") {
            var now = DateTime.UtcNow;
            if (user.LockoutEndsAt is DateTime until && until > now) {
                var minutes = (int)Math.Ceiling((until - now).TotalMinutes);
                throw new TooManyRequestsException("Demasiados intentos fallidos. " + string.Format(hintFormat, minutes));
            }
        }

        /// <summary>Suma un intento fallido (contraseña o código) y bloquea al llegar al máximo.</summary>
        public async Task<bool> RecordFailureAsync(User user) {
            user.FailedLoginAttempts++;
            var lockedOut = false;
            if (user.FailedLoginAttempts >= MaxFailedLogins) {
                user.LockoutEndsAt = DateTime.UtcNow.Add(LockoutDuration);
                user.FailedLoginAttempts = 0;
                lockedOut = true;
                logger.LogWarning("Cuenta {UserId} bloqueada {Minutes} min por intentos fallidos de acceso",
                    user.Id, LockoutDuration.TotalMinutes);
            }
            await users.SetLoginStateForEmailAsync(user.Email, user.FailedLoginAttempts, user.LockoutEndsAt);
            return lockedOut;
        }

        public async Task ClearFailuresAsync(User user) {
            if (user.FailedLoginAttempts > 0 || user.LockoutEndsAt is not null)
                await users.SetLoginStateForEmailAsync(user.Email, 0, null);
        }

        /// <summary>Cuenta que puede abrir sesión: activa y con su organización activa.</summary>
        public static bool IsUsable(User user)
            => user.IsActive && (user.OrganizationId is null
                || user.Organization is { IsActive: true, IsDeleted: false });
    }
}

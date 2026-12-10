using System.Security.Cryptography;
using System.Text;
using Zezame.Api.Exceptions;
using Zezame.Api.Security;
using Zezame.Domain.Entities;
using Zezame.Domain.Interfaces;

namespace Zezame.Api.Services {
    public sealed record TwoFactorStatusDto(bool Enabled, DateTime? EnabledAt, int RecoveryCodesLeft);
    public sealed record TwoFactorPasswordDto(string? Password);
    /// <summary>Clave para teclear en la app (en grupos de 4) y enlace otpauth:// (abre la app en el móvil).</summary>
    public sealed record TwoFactorSetupDto(string ManualKey, string OtpAuthUri);
    public sealed record TwoFactorCodeDto(string? Code);
    public sealed record TwoFactorDisableDto(string? Password, string? Code);
    /// <summary>Se muestran una sola vez: solo se guarda su hash.</summary>
    public sealed record RecoveryCodesDto(IReadOnlyList<string> Codes);

    /// <summary>
    /// BL-32 (MA-10): verificación en dos pasos con app de autenticación (TOTP) y códigos de
    /// recuperación de un solo uso. Opcional para cualquier persona; recomendada para Owner/Admin.
    /// </summary>
    public class TwoFactorService(
        IUserRepository users,
        TwoFactorSecretProtector protector,
        NotificationService notifications,
        ILogger<TwoFactorService> logger) {

        public const string Issuer = "Zezame";
        public const int RecoveryCodeCount = 10;
        // Sin caracteres que se confunden (0/o, 1/l/i).
        private const string RecoveryAlphabet = "abcdefghjkmnpqrstuvwxyz23456789";

        public async Task<TwoFactorStatusDto> StatusAsync(Guid userId) {
            var user = await RequireUserAsync(userId);
            return new TwoFactorStatusDto(user.TwoFactorEnabledAt is not null, user.TwoFactorEnabledAt, user.TwoFactorRecoveryCodes.Length);
        }

        /// <summary>Paso 1: genera el secreto (pendiente hasta confirmarlo con un código).</summary>
        public async Task<TwoFactorSetupDto> SetupAsync(Guid userId, TwoFactorPasswordDto dto) {
            var user = await RequireUserAsync(userId);
            RequirePassword(user, dto.Password);
            if (user.TwoFactorEnabledAt is not null)
                throw new ConflictException("La verificación en dos pasos ya está activada.");
            var secret = Totp.NewSecret();
            user.TwoFactorPendingSecret = protector.Protect(secret);
            await users.UpdateAsync(user);
            var key = Base32.Encode(secret);
            return new TwoFactorSetupDto(string.Join(' ', key.Chunk(4).Select(c => new string(c))), Totp.OtpAuthUri(Issuer, user.Email, secret));
        }

        /// <summary>Paso 2: confirma con el primer código y activa; devuelve los códigos de recuperación.</summary>
        public async Task<RecoveryCodesDto> EnableAsync(Guid userId, TwoFactorCodeDto dto) {
            var user = await RequireUserAsync(userId);
            if (user.TwoFactorEnabledAt is not null)
                throw new ConflictException("La verificación en dos pasos ya está activada.");
            if (user.TwoFactorPendingSecret is null)
                throw new InvalidOperationException("Empieza de nuevo la activación: no hay ninguna pendiente.");
            var secret = protector.Unprotect(user.TwoFactorPendingSecret);
            var step = Totp.Match(secret, dto.Code, DateTime.UtcNow, null)
                ?? throw new InvalidOperationException("El código no es correcto. Comprueba que la hora del móvil es la correcta y vuelve a intentarlo.");

            user.TwoFactorSecret = user.TwoFactorPendingSecret;
            user.TwoFactorPendingSecret = null;
            user.TwoFactorEnabledAt = DateTime.UtcNow;
            user.TwoFactorLastStep = step;
            var codes = NewRecoveryCodes(user);
            await users.UpdateAsync(user);
            await notifications.NotifyAsync(user.Id, "Verificación en dos pasos activada",
                "A partir de ahora te pediremos un código de tu app de autenticación al iniciar sesión.", NotificationType.Info, NotificationCategory.Security);
            logger.LogInformation("2FA activada para {UserId}", user.Id);
            return new RecoveryCodesDto(codes);
        }

        public async Task DisableAsync(Guid userId, TwoFactorDisableDto dto) {
            var user = await RequireUserAsync(userId);
            RequirePassword(user, dto.Password);
            if (user.TwoFactorEnabledAt is null) return;
            if (!TryConsume(user, dto.Code, out _))
                throw new InvalidOperationException("El código no es correcto.");
            Clear(user);
            await users.UpdateAsync(user);
            await notifications.NotifyAsync(user.Id, "Verificación en dos pasos desactivada",
                "Ya no se pedirá un código al iniciar sesión. Si no has sido tú, cambia tu contraseña.", NotificationType.Info, NotificationCategory.Security);
            logger.LogInformation("2FA desactivada por {UserId}", user.Id);
        }

        public async Task<RecoveryCodesDto> RegenerateRecoveryCodesAsync(Guid userId, TwoFactorCodeDto dto) {
            var user = await RequireUserAsync(userId);
            if (user.TwoFactorEnabledAt is null)
                throw new InvalidOperationException("La verificación en dos pasos no está activada.");
            // Solo con la app: un código de recuperación no sirve para generar otros.
            var step = Totp.Match(protector.Unprotect(user.TwoFactorSecret!), dto.Code, DateTime.UtcNow, user.TwoFactorLastStep)
                ?? throw new InvalidOperationException("El código no es correcto.");
            user.TwoFactorLastStep = step;
            var codes = NewRecoveryCodes(user);
            await users.UpdateAsync(user);
            return new RecoveryCodesDto(codes);
        }

        /// <summary>
        /// Comprueba un código de la app o de recuperación en el login y lo marca como usado.
        /// Avisa si se ha usado un código de recuperación.
        /// </summary>
        public async Task<bool> VerifyLoginAsync(User user, string? code) {
            if (!TryConsume(user, code, out var usedRecovery)) return false;
            await users.UpdateAsync(user);
            if (usedRecovery)
                await notifications.NotifyAsync(user.Id, "Has usado un código de recuperación",
                    $"Te quedan {user.TwoFactorRecoveryCodes.Length}. Si perdiste el móvil, desactiva y vuelve a activar la verificación en dos pasos.",
                    NotificationType.Info, NotificationCategory.Security);
            return true;
        }

        /// <summary>Quita la verificación en dos pasos (la persona o un administrador por ella).</summary>
        public static void Clear(User user) {
            user.TwoFactorSecret = null;
            user.TwoFactorPendingSecret = null;
            user.TwoFactorEnabledAt = null;
            user.TwoFactorLastStep = null;
            user.TwoFactorRecoveryCodes = [];
        }

        private bool TryConsume(User user, string? code, out bool usedRecovery) {
            usedRecovery = false;
            if (user.TwoFactorSecret is null || string.IsNullOrWhiteSpace(code)) return false;
            var step = Totp.Match(protector.Unprotect(user.TwoFactorSecret), code, DateTime.UtcNow, user.TwoFactorLastStep);
            if (step is not null) {
                user.TwoFactorLastStep = step;
                return true;
            }
            var hash = HashRecovery(code);
            if (hash is null || !user.TwoFactorRecoveryCodes.Contains(hash)) return false;
            user.TwoFactorRecoveryCodes = user.TwoFactorRecoveryCodes.Where(h => h != hash).ToArray();
            usedRecovery = true;
            return true;
        }

        private static List<string> NewRecoveryCodes(User user) {
            var codes = Enumerable.Range(0, RecoveryCodeCount).Select(_ => {
                var raw = RandomNumberGenerator.GetString(RecoveryAlphabet, 10);
                return $"{raw[..5]}-{raw[5..]}";
            }).ToList();
            user.TwoFactorRecoveryCodes = codes.Select(c => HashRecovery(c)!).ToArray();
            return codes;
        }

        /// <summary>Hash del código sin guiones ni espacios y en minúsculas (null si no lo parece).</summary>
        private static string? HashRecovery(string code) {
            var clean = new string(code.Where(char.IsLetterOrDigit).ToArray()).ToLowerInvariant();
            if (clean.Length != 10) return null;
            return Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(clean)));
        }

        private static void RequirePassword(User user, string? password) {
            if (string.IsNullOrEmpty(password) || !BCrypt.Net.BCrypt.Verify(password, user.PasswordHash))
                throw new InvalidOperationException("La contraseña no es correcta.");
        }

        private async Task<User> RequireUserAsync(Guid userId)
            => await users.GetByIdAsync(userId) ?? throw new UnauthorizedException();
    }
}

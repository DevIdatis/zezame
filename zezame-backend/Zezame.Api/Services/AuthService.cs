using Zezame.Api.Exceptions;
using Microsoft.IdentityModel.Tokens;
using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;
using System.Security.Cryptography;
using System.Text;
using Zezame.Api.Email;
using Zezame.Api.Models.DTOs;
using Zezame.Api.Security;
using Zezame.Api.Services.Interfaces;
using Zezame.Domain.Entities;
using Zezame.Domain.Interfaces;
using static Zezame.Api.Models.AuthDtos;

namespace Zezame.Api.Services {
    public class AuthService(
        IUserRepository users,
        IRepository<Organization> orgs,
        IRefreshTokenRepository refreshTokens,
        IUserTokenRepository userTokens,
        IEmailSender email,
        IConfiguration cfg,
        NotificationService notifications,
        IUnitOfWork unitOfWork,
        SubscriptionService subscriptions,
        TwoFactorService twoFactor,
        ILogger<AuthService> logger) : ITokenIssuer {

        private readonly IUserRepository _users = users;
        private readonly IRepository<Organization> _orgs = orgs;
        private readonly IRefreshTokenRepository _refreshTokens = refreshTokens;
        private readonly IUserTokenRepository _userTokens = userTokens;
        private readonly IEmailSender _email = email;
        private readonly IConfiguration _cfg = cfg;
        private readonly NotificationService _notifications = notifications;
        private readonly IUnitOfWork _unitOfWork = unitOfWork;
        private readonly ILogger<AuthService> _logger = logger;

        private static readonly TimeSpan VerificationTtl = TimeSpan.FromHours(48);
        private static readonly TimeSpan ResetTtl = TimeSpan.FromHours(2);
        // BL-32: tiempo para introducir el código tras acertar la contraseña.
        private static readonly TimeSpan TwoFactorChallengeTtl = TimeSpan.FromMinutes(5);

        private int AccessMinutes => int.TryParse(_cfg["Jwt:AccessTokenMinutes"], out var m) ? m : 15;
        private int RefreshDays => int.TryParse(_cfg["Jwt:RefreshTokenDays"], out var d) ? d : 7;
        private string FrontendUrl => (_cfg["FrontendUrl"] ?? "http://localhost:4200").TrimEnd('/');

        public async Task<TokenDto> RegisterAsync(RegisterDto dto) {
            var email = dto.Email.Trim().ToLowerInvariant();

            if (await _users.GetByEmailAsync(email) != null)
                throw new InvalidOperationException("Email ya registrado");

            // El registro público crea una organización nueva y convierte al
            // registrante en su Owner. El resto de usuarios entra por invitación.
            // Organización, suscripción y usuario se crean juntos o no se crea ninguno.
            var user = await _unitOfWork.ExecuteInTransactionAsync(async () => {
                var organization = new Organization {
                    Name = dto.OrganizationName.Trim(),
                    CreatedAt = DateTime.UtcNow
                };
                await _orgs.AddAsync(organization);
                // Toda organización nace en el plan gratuito.
                await subscriptions.StartFreeAsync(organization.Id);

                var owner = new User {
                    Email = email,
                    PasswordHash = BCrypt.Net.BCrypt.HashPassword(dto.Password),
                    FullName = dto.FullName.Trim(),
                    Role = OrganizationRole.Owner,
                    OrganizationId = organization.Id,
                    Organization = organization,
                    CreatedAt = DateTime.UtcNow,
                };
                await _users.AddAsync(owner);
                return owner;
            });

            // Enviar email de verificación (verificación soft: no bloquea el login).
            await SendVerificationEmailAsync(user);

            await _notifications.NotifyAsync(
                user.Id,
                "¡Bienvenid@ a Zezame! 🎉",
                "Tu cuenta está lista. Empieza a fichar tu tiempo y crea tu primer proyecto.",
                NotificationType.Welcome, NotificationCategory.General);

            return await IssueTokensAsync(user);
        }

        // Hash con el mismo coste que los reales: si el email no existe se verifica contra
        // él igualmente, para que el tiempo de respuesta no revele qué emails tienen cuenta.
        private static readonly string DummyPasswordHash = BCrypt.Net.BCrypt.HashPassword(Guid.NewGuid().ToString("N"));

        private int MaxFailedLogins => _cfg.GetValue("Auth:MaxFailedLogins", 5);
        private TimeSpan LockoutDuration => TimeSpan.FromMinutes(_cfg.GetValue("Auth:LockoutMinutes", 15));

        /// <summary>
        /// Login con contraseña. Si la persona tiene la verificación en dos pasos, no se emite la
        /// sesión: se devuelve un reto de un solo uso (5 min) para <see cref="LoginTwoFactorAsync"/>.
        /// </summary>
        public async Task<LoginOutcome> LoginAsync(LoginDto dto) {
            var email = dto.Email.ToLower();
            var user = await _users.GetByEmailAsync(email);

            if (user is null) {
                BCrypt.Net.BCrypt.Verify(dto.Password, DummyPasswordHash);
                throw new UnauthorizedAccessException("Credenciales inválidas");
            }

            var now = DateTime.UtcNow;
            if (user.LockoutEndsAt is DateTime until && until > now) {
                var minutes = (int)Math.Ceiling((until - now).TotalMinutes);
                throw new TooManyRequestsException(
                    $"Demasiados intentos fallidos. Vuelve a intentarlo en {minutes} min o restablece tu contraseña.");
            }

            if (!BCrypt.Net.BCrypt.Verify(dto.Password, user.PasswordHash)) {
                user.FailedLoginAttempts++;
                if (user.FailedLoginAttempts >= MaxFailedLogins) {
                    user.LockoutEndsAt = now.Add(LockoutDuration);
                    user.FailedLoginAttempts = 0;
                    _logger.LogWarning("Cuenta {UserId} bloqueada {Minutes} min por intentos fallidos de login",
                        user.Id, LockoutDuration.TotalMinutes);
                }
                await _users.SetLoginStateAsync(user.Id, user.FailedLoginAttempts, user.LockoutEndsAt);
                throw new UnauthorizedAccessException("Credenciales inválidas");
            }

            await EnsureActiveAsync(user);
            if (user.TwoFactorEnabledAt is not null) {
                // Los intentos fallidos NO se ponen a cero hasta acertar también el código: si no,
                // con la contraseña se podría probar códigos sin llegar nunca al bloqueo.
                var challenge = await IssueUserTokenAsync(user, UserTokenPurpose.TwoFactorLogin, TwoFactorChallengeTtl);
                return new LoginOutcome(null, challenge);
            }
            if (user.FailedLoginAttempts > 0 || user.LockoutEndsAt is not null)
                await _users.SetLoginStateAsync(user.Id, 0, null);
            return new LoginOutcome(await IssueTokensAsync(user), null);
        }

        /// <summary>Segundo paso del login: código de la app o de recuperación.</summary>
        public async Task<TokenDto> LoginTwoFactorAsync(TwoFactorLoginDto dto) {
            var token = string.IsNullOrWhiteSpace(dto.Challenge) ? null
                : await _userTokens.GetByHashAsync(UserTokenPurpose.TwoFactorLogin, HashToken(dto.Challenge));
            if (token is null || !token.IsValid)
                throw new UnauthorizedAccessException("La verificación ha caducado. Vuelve a introducir tu contraseña.");
            var user = token.User;

            var now = DateTime.UtcNow;
            if (user.LockoutEndsAt is DateTime until && until > now) {
                var minutes = (int)Math.Ceiling((until - now).TotalMinutes);
                throw new TooManyRequestsException(
                    $"Demasiados intentos fallidos. Vuelve a intentarlo en {minutes} min.");
            }

            if (!await twoFactor.VerifyLoginAsync(user, dto.Code)) {
                user.FailedLoginAttempts++;
                if (user.FailedLoginAttempts >= MaxFailedLogins) {
                    user.LockoutEndsAt = now.Add(LockoutDuration);
                    user.FailedLoginAttempts = 0;
                    // Bloqueada: el reto deja de servir y hay que empezar de nuevo.
                    token.UsedAt = now;
                    await _userTokens.UpdateAsync(token);
                    _logger.LogWarning("Cuenta {UserId} bloqueada {Minutes} min por códigos de verificación erróneos",
                        user.Id, LockoutDuration.TotalMinutes);
                }
                await _users.SetLoginStateAsync(user.Id, user.FailedLoginAttempts, user.LockoutEndsAt);
                throw new UnauthorizedAccessException("El código no es correcto.");
            }

            token.UsedAt = now;
            await _userTokens.UpdateAsync(token);
            await EnsureActiveAsync(user);
            if (user.FailedLoginAttempts > 0 || user.LockoutEndsAt is not null)
                await _users.SetLoginStateAsync(user.Id, 0, null);
            return await IssueTokensAsync(user);
        }

        public async Task<TokenDto> RefreshAsync(string rawRefreshToken) {
            if (string.IsNullOrWhiteSpace(rawRefreshToken))
                throw new UnauthorizedAccessException("Token de refresco no válido");

            var stored = await _refreshTokens.GetByTokenHashAsync(HashToken(rawRefreshToken))
                ?? throw new UnauthorizedAccessException("Token de refresco no válido");

            // Reutilización de un token ya rotado: posible robo -> revocar todos. Uno cerrado
            // (logout, «cerrar las demás sesiones», cambio de contraseña) solo se rechaza: el
            // dispositivo que lo intenta renovar no debe tumbar las sesiones que siguen abiertas.
            if (stored.IsRevoked) {
                if (stored.Rotated)
                    await _refreshTokens.RevokeAllActiveForUserAsync(stored.UserId, DateTime.UtcNow);
                throw new UnauthorizedAccessException("Token de refresco no válido");
            }
            if (stored.IsExpired)
                throw new UnauthorizedAccessException("Token de refresco caducado");

            var user = stored.User;
            await EnsureActiveAsync(user);

            // Rotación dentro de la misma sesión: primero el token nuevo y después se revoca
            // el usado, para que la sesión no quede ni un instante sin token activo (BL-36).
            var issued = await IssueTokensAsync(user, stored.SessionId);
            stored.RevokedAt = DateTime.UtcNow;
            stored.Rotated = true;
            await _refreshTokens.UpdateAsync(stored);
            return issued;
        }

        /// <summary>
        /// Cierra la sesión de este dispositivo: la del token de refresco y, si la petición
        /// trae un access token, la suya. Su access token deja de valer al momento (BL-36).
        /// </summary>
        public async Task LogoutAsync(string? rawRefreshToken, Guid? userId = null, Guid? sessionId = null) {
            var now = DateTime.UtcNow;
            if (!string.IsNullOrWhiteSpace(rawRefreshToken)) {
                var stored = await _refreshTokens.GetByTokenHashAsync(HashToken(rawRefreshToken));
                if (stored != null)
                    await _refreshTokens.RevokeSessionAsync(stored.UserId, stored.SessionId, now);
            }
            if (userId is Guid uid && sessionId is Guid sid)
                await _refreshTokens.RevokeSessionAsync(uid, sid, now);
        }

        /// <summary>BL-36: cierra la sesión en los demás dispositivos; esta sigue abierta.</summary>
        public Task LogoutOtherSessionsAsync(Guid userId, Guid? currentSessionId)
            => _refreshTokens.RevokeAllActiveForUserAsync(userId, DateTime.UtcNow, currentSessionId);

        public async Task ChangePasswordAsync(Guid userId, ChangePasswordDto dto, Guid? currentSessionId = null) {
            var user = await _users.GetByIdAsync(userId)
                ?? throw new UnauthorizedAccessException("Usuario no encontrado");

            if (!BCrypt.Net.BCrypt.Verify(dto.CurrentPassword, user.PasswordHash))
                throw new UnauthorizedAccessException("La contraseña actual no es correcta");

            user.PasswordHash = BCrypt.Net.BCrypt.HashPassword(dto.NewPassword);
            await _users.UpdateAsync(user);

            // Cambiar la contraseña invalida el resto de sesiones del usuario (también sus
            // access tokens, BL-36); la de este dispositivo sigue abierta.
            await _refreshTokens.RevokeAllActiveForUserAsync(userId, DateTime.UtcNow, currentSessionId);
        }

        public async Task VerifyEmailAsync(string rawToken) {
            var token = await _userTokens.GetByHashAsync(UserTokenPurpose.EmailVerification, HashToken(rawToken));
            if (token is null || !token.IsValid)
                throw new InvalidOperationException("Token de verificación no válido o caducado");

            token.UsedAt = DateTime.UtcNow;
            await _userTokens.UpdateAsync(token);

            token.User.EmailConfirmed = true;
            await _users.UpdateAsync(token.User);
        }

        // No revela si el email existe (evita enumeración de usuarios).
        public async Task ResendVerificationAsync(string email) {
            var user = await _users.GetByEmailAsync(email.ToLower());
            if (user is { EmailConfirmed: false })
                await SendVerificationEmailAsync(user);
        }

        // No revela si el email existe.
        public async Task ForgotPasswordAsync(string email) {
            var user = await _users.GetByEmailAsync(email.ToLower());
            // Una cuenta desactivada no puede recuperar el acceso por esta vía.
            if (user is null || !user.IsActive) return;

            var raw = await IssueUserTokenAsync(user, UserTokenPurpose.PasswordReset, ResetTtl);
            await TrySendAsync(EmailTemplates.PasswordReset(user.Email, user.FullName,
                $"{FrontendUrl}/reset-password?token={Uri.EscapeDataString(raw)}", ResetTtl));
        }

        public async Task ResetPasswordAsync(string rawToken, string newPassword) {
            var token = await _userTokens.GetByHashAsync(UserTokenPurpose.PasswordReset, HashToken(rawToken));
            if (token is null || !token.IsValid || !token.User.IsActive)
                throw new InvalidOperationException("Token de restablecimiento no válido o caducado");

            token.User.PasswordHash = BCrypt.Net.BCrypt.HashPassword(newPassword);
            // Quien demuestra controlar el email desbloquea su cuenta.
            token.User.FailedLoginAttempts = 0;
            token.User.LockoutEndsAt = null;
            await _users.UpdateAsync(token.User);

            token.UsedAt = DateTime.UtcNow;
            await _userTokens.UpdateAsync(token);

            // Restablecer la contraseña cierra el resto de sesiones del usuario.
            await _refreshTokens.RevokeAllActiveForUserAsync(token.UserId, DateTime.UtcNow);
        }

        private async Task SendVerificationEmailAsync(User user) {
            var raw = await IssueUserTokenAsync(user, UserTokenPurpose.EmailVerification, VerificationTtl);
            await TrySendAsync(EmailTemplates.EmailVerification(user.Email, user.FullName,
                $"{FrontendUrl}/verify-email?token={Uri.EscapeDataString(raw)}", VerificationTtl));
        }

        // El email es best-effort: un fallo del proveedor no debe romper el registro ni
        // revelar nada en forgot-password. Se registra sin el cuerpo (contiene el token).
        private async Task TrySendAsync(OutgoingEmail message) {
            try {
                await _email.SendAsync(message);
            } catch (Exception ex) {
                _logger.LogError(ex, "No se pudo enviar el email '{Subject}'", message.Subject);
            }
        }

        // Usado al cambiar el email desde el perfil.
        public Task SendVerificationEmailForAsync(User user) => SendVerificationEmailAsync(user);

        // Invalida los tokens pendientes del mismo propósito y emite uno nuevo.
        // Devuelve el token en claro (solo se guarda su hash).
        private async Task<string> IssueUserTokenAsync(User user, UserTokenPurpose purpose, TimeSpan ttl) {
            await _userTokens.InvalidatePendingAsync(user.Id, purpose, DateTime.UtcNow);

            var raw = GenerateUrlToken();
            await _userTokens.AddAsync(new UserToken {
                UserId = user.Id,
                Purpose = purpose,
                TokenHash = HashToken(raw),
                ExpiresAt = DateTime.UtcNow.Add(ttl),
                CreatedAt = DateTime.UtcNow
            });
            return raw;
        }

        // Un usuario o una organización desactivados no pueden iniciar sesión ni renovar.
        private async Task EnsureActiveAsync(User user) {
            if (!user.IsActive)
                throw new UnauthorizedAccessException("La cuenta está desactivada");

            if (user.OrganizationId is Guid orgId) {
                var org = await _orgs.GetByIdAsync(orgId);
                if (org == null || !org.IsActive)
                    throw new UnauthorizedAccessException("La organización está desactivada");
            }
        }

        public async Task<TokenDto> IssueTokensAsync(User user, Guid? sessionId = null) {
            var session = sessionId ?? Guid.NewGuid();
            // El nombre de la organización viaja en el JWT (solo para mostrar). Se
            // resuelve aquí si la navegación no está cargada; null para Platform Admin.
            var orgName = user.Organization?.Name;
            if (orgName is null && user.OrganizationId is Guid orgId)
                orgName = (await _orgs.GetByIdAsync(orgId))?.Name;

            var (accessToken, expires) = CreateAccessToken(user, orgName ?? string.Empty, session);

            var rawRefresh = GenerateRefreshTokenRaw();
            await _refreshTokens.AddAsync(new RefreshToken {
                UserId = user.Id,
                SessionId = session,
                TokenHash = HashToken(rawRefresh),
                ExpiresAt = DateTime.UtcNow.AddDays(RefreshDays),
                CreatedAt = DateTime.UtcNow
            });

            var userDto = new UserDto(user.Id, user.Email, user.FullName, user.Role.ToString(), user.AvatarKey);
            return new TokenDto(accessToken, expires, rawRefresh, userDto);
        }

        private (string token, DateTime expires) CreateAccessToken(User user, string organizationName, Guid sessionId) {
            var key = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(_cfg["Jwt:Key"]!));
            var creds = new SigningCredentials(key, SecurityAlgorithms.HmacSha256);

            var claims = new[] {
                new Claim(JwtRegisteredClaimNames.Sub, user.Id.ToString()),
                new Claim(JwtRegisteredClaimNames.Email, user.Email),
                new Claim(JwtRegisteredClaimNames.Name, user.FullName),
                new Claim(ClaimTypes.Role, user.Role.ToString()),
                new Claim("role", ((int)user.Role).ToString()),
                new Claim("org_id", user.OrganizationId?.ToString() ?? string.Empty),
                new Claim("org_name", organizationName),
                new Claim("is_platform_admin", user.IsPlatformAdmin ? "true" : "false"),
                new Claim(SessionClaims.Type, sessionId.ToString())
            };

            var expires = DateTime.UtcNow.AddMinutes(AccessMinutes);
            var token = new JwtSecurityToken(
                issuer: _cfg["Jwt:Issuer"],
                audience: _cfg["Jwt:Audience"],
                claims: claims,
                expires: expires,
                signingCredentials: creds);

            return (new JwtSecurityTokenHandler().WriteToken(token), expires);
        }

        private static string GenerateRefreshTokenRaw() => TokenUtils.GenerateUrlToken();
        private static string GenerateUrlToken() => TokenUtils.GenerateUrlToken();
        private static string HashToken(string raw) => TokenUtils.Hash(raw);
    }
}

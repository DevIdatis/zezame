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
        LinkedAccountService links,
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

            // BL-37: un email que ya tiene cuenta puede crear otra organización si demuestra que es
            // suyo con la contraseña que ya usa; la nueva cuenta queda enlazada y la comparte.
            var linked = await links.FindAsync(email);
            var passwordHash = BCrypt.Net.BCrypt.HashPassword(dto.Password);
            var emailConfirmed = false;
            if (linked.Count > 0) {
                if (linked.Any(u => u.OrganizationId is null))
                    throw new InvalidOperationException("Email ya registrado");
                var sharing = await links.VerifyPasswordAsync(linked, dto.Password,
                    "Ese email ya tiene cuenta en Zezame. Para crear otra organización con él, escribe la contraseña que ya usas.");
                passwordHash = sharing[0].PasswordHash;
                emailConfirmed = sharing.Any(u => u.EmailConfirmed);
                await links.ClearFailuresAsync(sharing[0]);
            }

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
                    PasswordHash = passwordHash,
                    EmailConfirmed = emailConfirmed,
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
            if (!user.EmailConfirmed)
                await SendVerificationEmailAsync(user);

            await _notifications.NotifyAsync(
                user.Id,
                "¡Bienvenid@ a Zezame! 🎉",
                "Tu cuenta está lista. Empieza a fichar tu tiempo y crea tu primer proyecto.",
                NotificationType.Welcome, NotificationCategory.General);

            return await IssueTokensAsync(user);
        }

        /// <summary>
        /// Login con contraseña. Si la persona tiene la verificación en dos pasos, no se emite la
        /// sesión: se devuelve un reto de un solo uso (5 min) para <see cref="LoginTwoFactorAsync"/>.
        /// BL-37: si el email tiene cuenta en varias organizaciones y no se indica cuál, se
        /// devuelve la lista para elegir (la contraseña ya es correcta) y no se abre sesión.
        /// </summary>
        public async Task<LoginOutcome> LoginAsync(LoginDto dto) {
            var accounts = await links.VerifyPasswordAsync(await links.FindAsync(dto.Email), dto.Password);
            var usable = accounts.Where(LinkedAccountService.IsUsable).ToList();
            if (usable.Count == 0) {
                await EnsureActiveAsync(accounts[0]); // explica por qué no puede entrar
                throw new UnauthorizedAccessException("La cuenta está desactivada");
            }

            User user;
            if (dto.OrganizationId is Guid orgId) {
                user = usable.FirstOrDefault(u => u.OrganizationId == orgId)
                    ?? throw new UnauthorizedAccessException("No tienes acceso a esa organización.");
            } else if (usable.Count > 1) {
                return new LoginOutcome(null, null, usable.Select(ToChoice).ToList());
            } else {
                user = usable[0];
            }

            return await OpenSessionAsync(user);
        }

        /// <summary>Sesión de la cuenta o, si tiene verificación en dos pasos, el reto.</summary>
        private async Task<LoginOutcome> OpenSessionAsync(User user) {
            if (user.TwoFactorEnabledAt is not null) {
                // Los intentos fallidos NO se ponen a cero hasta acertar también el código: si no,
                // con la contraseña se podría probar códigos sin llegar nunca al bloqueo.
                var challenge = await IssueUserTokenAsync(user, UserTokenPurpose.TwoFactorLogin, TwoFactorChallengeTtl);
                return new LoginOutcome(null, challenge);
            }
            await links.ClearFailuresAsync(user);
            return new LoginOutcome(await IssueTokensAsync(user), null);
        }

        private static OrganizationChoiceDto ToChoice(User u)
            => new(u.OrganizationId!.Value, u.Organization?.Name ?? string.Empty, u.Role.ToString());

        /// <summary>BL-37: organizaciones en las que la persona puede entrar con esta cuenta.</summary>
        public async Task<IReadOnlyList<LinkedOrganizationDto>> GetOrganizationsAsync(Guid userId) {
            var user = await _users.GetByIdAsync(userId) ?? throw new UnauthorizedAccessException("Usuario no encontrado");
            if (user.OrganizationId is null) return [];
            return (await links.FindAsync(user.Email))
                .Where(a => a.PasswordHash == user.PasswordHash && LinkedAccountService.IsUsable(a))
                .Select(a => new LinkedOrganizationDto(a.OrganizationId!.Value, a.Organization?.Name ?? string.Empty,
                    a.Role.ToString(), a.Id == user.Id, a.TwoFactorEnabledAt is not null))
                .ToList();
        }

        /// <summary>
        /// BL-37: pasa a la cuenta enlazada de otra organización sin volver a escribir la contraseña.
        /// Si esa cuenta tiene verificación en dos pasos, devuelve su reto (se termina en login/2fa).
        /// La sesión de la cuenta anterior en este dispositivo se cierra al abrir la nueva.
        /// </summary>
        public async Task<LoginOutcome> SwitchOrganizationAsync(Guid userId, Guid? currentSessionId, Guid organizationId) {
            var user = await _users.GetByIdAsync(userId) ?? throw new UnauthorizedAccessException("Usuario no encontrado");
            if (user.OrganizationId is null)
                throw new ForbiddenException("Tu cuenta no pertenece a ninguna organización.");
            if (user.OrganizationId == organizationId)
                throw new InvalidOperationException("Ya estás en esa organización.");

            var target = (await links.FindAsync(user.Email))
                .FirstOrDefault(a => a.OrganizationId == organizationId && a.PasswordHash == user.PasswordHash)
                ?? throw new NotFoundException("No tienes cuenta en esa organización.");
            await EnsureActiveAsync(target);
            LinkedAccountService.EnsureNotLockedOut(target);

            if (target.TwoFactorEnabledAt is not null)
                return new LoginOutcome(null,
                    await IssueUserTokenAsync(target, UserTokenPurpose.TwoFactorLogin, TwoFactorChallengeTtl));

            var tokens = await IssueTokensAsync(target);
            if (currentSessionId is Guid sid)
                await _refreshTokens.RevokeSessionAsync(user.Id, sid, DateTime.UtcNow);
            return new LoginOutcome(tokens, null);
        }

        /// <summary>Segundo paso del login: código de la app o de recuperación.</summary>
        public async Task<TokenDto> LoginTwoFactorAsync(TwoFactorLoginDto dto) {
            var token = string.IsNullOrWhiteSpace(dto.Challenge) ? null
                : await _userTokens.GetByHashAsync(UserTokenPurpose.TwoFactorLogin, HashToken(dto.Challenge));
            if (token is null || !token.IsValid)
                throw new UnauthorizedAccessException("La verificación ha caducado. Vuelve a introducir tu contraseña.");
            var user = token.User;

            LinkedAccountService.EnsureNotLockedOut(user);

            if (!await twoFactor.VerifyLoginAsync(user, dto.Code)) {
                if (await links.RecordFailureAsync(user)) {
                    // Bloqueada: el reto deja de servir y hay que empezar de nuevo.
                    token.UsedAt = DateTime.UtcNow;
                    await _userTokens.UpdateAsync(token);
                }
                throw new UnauthorizedAccessException("El código no es correcto.");
            }

            token.UsedAt = DateTime.UtcNow;
            await _userTokens.UpdateAsync(token);
            await EnsureActiveAsync(user);
            await links.ClearFailuresAsync(user);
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

            var hash = BCrypt.Net.BCrypt.HashPassword(dto.NewPassword);
            user.PasswordHash = hash;
            await _users.UpdateAsync(user);

            // Cambiar la contraseña invalida el resto de sesiones (también sus access tokens,
            // BL-36); la de este dispositivo sigue abierta. BL-37: la contraseña es la misma en
            // todas las organizaciones del email, y sus sesiones también se cierran.
            await SetSharedPasswordAsync(user, hash, currentSessionId);
        }

        private async Task SetSharedPasswordAsync(User user, string hash, Guid? keepSessionId) {
            var linkedIds = (await links.FindAsync(user.Email)).Select(a => a.Id).Append(user.Id).Distinct().ToList();
            await _users.SetPasswordHashForEmailAsync(user.Email, hash);
            var now = DateTime.UtcNow;
            foreach (var id in linkedIds)
                await _refreshTokens.RevokeAllActiveForUserAsync(id, now, keepSessionId);
        }

        public async Task VerifyEmailAsync(string rawToken) {
            var token = await _userTokens.GetByHashAsync(UserTokenPurpose.EmailVerification, HashToken(rawToken));
            if (token is null || !token.IsValid)
                throw new InvalidOperationException("Token de verificación no válido o caducado");

            token.UsedAt = DateTime.UtcNow;
            await _userTokens.UpdateAsync(token);

            token.User.EmailConfirmed = true;
            await _users.UpdateAsync(token.User);
            // BL-37: el email es el mismo en todas sus cuentas enlazadas.
            await _users.ConfirmEmailForEmailAsync(token.User.Email);
        }

        // No revela si el email existe (evita enumeración de usuarios).
        public async Task ResendVerificationAsync(string email) {
            var user = (await links.FindAsync(email)).FirstOrDefault(u => !u.EmailConfirmed);
            if (user is not null)
                await SendVerificationEmailAsync(user);
        }

        // No revela si el email existe.
        public async Task ForgotPasswordAsync(string email) {
            // Una cuenta desactivada no puede recuperar el acceso por esta vía. BL-37: con cuentas
            // en varias organizaciones basta una activa; la nueva contraseña vale para todas.
            var user = (await links.FindAsync(email)).FirstOrDefault(u => u.IsActive);
            if (user is null) return;

            var raw = await IssueUserTokenAsync(user, UserTokenPurpose.PasswordReset, ResetTtl);
            await TrySendAsync(EmailTemplates.PasswordReset(user.Email, user.FullName,
                $"{FrontendUrl}/reset-password?token={Uri.EscapeDataString(raw)}", ResetTtl));
        }

        public async Task ResetPasswordAsync(string rawToken, string newPassword) {
            var token = await _userTokens.GetByHashAsync(UserTokenPurpose.PasswordReset, HashToken(rawToken));
            if (token is null || !token.IsValid || !token.User.IsActive)
                throw new InvalidOperationException("Token de restablecimiento no válido o caducado");

            var hash = BCrypt.Net.BCrypt.HashPassword(newPassword);
            token.User.PasswordHash = hash;
            // Quien demuestra controlar el email desbloquea su cuenta.
            token.User.FailedLoginAttempts = 0;
            token.User.LockoutEndsAt = null;
            await _users.UpdateAsync(token.User);

            token.UsedAt = DateTime.UtcNow;
            await _userTokens.UpdateAsync(token);

            // Restablecer la contraseña cierra el resto de sesiones. BL-37: en todas las
            // organizaciones del email (comparten contraseña y bloqueo).
            await _users.SetLoginStateForEmailAsync(token.User.Email, 0, null);
            await SetSharedPasswordAsync(token.User, hash, keepSessionId: null);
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

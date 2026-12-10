using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.ModelBinding;
using Microsoft.AspNetCore.RateLimiting;
using Zezame.Api.Exceptions;
using Zezame.Api.Security;
using Zezame.Api.Models.DTOs;
using Zezame.Api.Services;
using static Zezame.Api.Models.AuthDtos;

namespace Zezame.Api.Controllers {
    [ApiController]
    [Route("api/[controller]")]
    [EnableRateLimiting("auth")]
    public class AuthController : ControllerBase {
        private readonly AuthService _auth;
        private readonly InvitationService _invitations;
        private readonly IConfiguration _cfg;

        public AuthController(AuthService auth, InvitationService invitations, IConfiguration cfg) {
            _auth = auth;
            _invitations = invitations;
            _cfg = cfg;
        }

        /// <summary>Pone el refresh token en la cookie HttpOnly y lo quita del cuerpo.</summary>
        private ActionResult<TokenDto> Session(TokenDto tokens) {
            RefreshTokenCookie.Set(Response, _cfg, tokens.RefreshToken!);
            return Ok(tokens with { RefreshToken = null });
        }

        /// <summary>Token de la cookie (con la cabecera anti-CSRF) o, para clientes sin navegador, del cuerpo.</summary>
        private string? IncomingRefreshToken(RefreshRequest? dto) {
            var fromCookie = RefreshTokenCookie.Read(Request);
            if (fromCookie is not null) {
                if (!RefreshTokenCookie.HasCsrfHeader(Request))
                    throw new ForbiddenException("Petición no permitida.");
                return fromCookie;
            }
            return dto?.RefreshToken;
        }

        [HttpPost("register")]
        public async Task<ActionResult<TokenDto>> Register(RegisterDto dto)
            => Session(await _auth.RegisterAsync(dto));

        // Con verificación en dos pasos responde { twoFactorRequired: true, challenge } y la
        // sesión se obtiene en login/2fa con el código.
        [HttpPost("login")]
        public async Task<ActionResult> Login(LoginDto dto) {
            return Outcome(await _auth.LoginAsync(dto));
        }

        // Sesión, reto de dos pasos o (BL-37) { organizationRequired: true, organizations }.
        private ActionResult Outcome(LoginOutcome outcome) {
            if (outcome.Tokens is not null) return Session(outcome.Tokens).Result!;
            if (outcome.Organizations is not null) return Ok(new OrganizationChoiceRequiredDto(true, outcome.Organizations));
            return Ok(new TwoFactorRequiredDto(true, outcome.TwoFactorChallenge!));
        }

        // BL-37: pasa a la cuenta enlazada de otra organización (mismo email y contraseña).
        // Si esa cuenta tiene verificación en dos pasos responde con el reto, como el login.
        [Authorize]
        [HttpPost("switch-organization")]
        public async Task<ActionResult> SwitchOrganization(SwitchOrganizationDto dto) {
            var claim = User.FindFirst(System.Security.Claims.ClaimTypes.NameIdentifier)
                ?? throw new UnauthorizedAccessException("No se encontró el UserId en los claims");
            return Outcome(await _auth.SwitchOrganizationAsync(Guid.Parse(claim.Value), SessionClaims.Of(User), dto.OrganizationId));
        }

        [HttpPost("login/2fa")]
        public async Task<ActionResult<TokenDto>> LoginTwoFactor(TwoFactorLoginDto dto)
            => Session(await _auth.LoginTwoFactorAsync(dto));

        [HttpPost("refresh")]
        public async Task<ActionResult<TokenDto>> Refresh(
            [FromBody(EmptyBodyBehavior = EmptyBodyBehavior.Allow)] RefreshRequest? dto) {
            try {
                return Session(await _auth.RefreshAsync(IncomingRefreshToken(dto) ?? ""));
            } catch (UnauthorizedAccessException) {
                // Token inválido, caducado o reutilizado: se borra la cookie para no reintentarlo.
                RefreshTokenCookie.Clear(Response, _cfg);
                throw;
            }
        }

        [HttpPost("logout")]
        public async Task<IActionResult> Logout(
            [FromBody(EmptyBodyBehavior = EmptyBodyBehavior.Allow)] RefreshRequest? dto) {
            var token = IncomingRefreshToken(dto);
            Guid? userId = Guid.TryParse(User.FindFirst(System.Security.Claims.ClaimTypes.NameIdentifier)?.Value, out var uid) ? uid : null;
            await _auth.LogoutAsync(token, userId, SessionClaims.Of(User));
            RefreshTokenCookie.Clear(Response, _cfg);
            return NoContent();
        }

        // BL-36: «Cerrar sesión en los demás dispositivos». Esta sesión sigue abierta.
        [Authorize]
        [HttpPost("logout-others")]
        public async Task<IActionResult> LogoutOthers() {
            var claim = User.FindFirst(System.Security.Claims.ClaimTypes.NameIdentifier)
                ?? throw new UnauthorizedAccessException("No se encontró el UserId en los claims");
            await _auth.LogoutOtherSessionsAsync(Guid.Parse(claim.Value), SessionClaims.Of(User));
            return NoContent();
        }

        [HttpPost("verify-email")]
        public async Task<IActionResult> VerifyEmail(VerifyEmailRequest dto) {
            await _auth.VerifyEmailAsync(dto.Token);
            return NoContent();
        }

        [HttpPost("resend-verification")]
        public async Task<IActionResult> ResendVerification(ResendVerificationRequest dto) {
            await _auth.ResendVerificationAsync(dto.Email);
            return NoContent(); // respuesta neutra: no revela si el email existe
        }

        [HttpPost("forgot-password")]
        public async Task<IActionResult> ForgotPassword(ForgotPasswordRequest dto) {
            await _auth.ForgotPasswordAsync(dto.Email);
            return NoContent(); // respuesta neutra: no revela si el email existe
        }

        [HttpPost("reset-password")]
        public async Task<IActionResult> ResetPassword(ResetPasswordRequest dto) {
            await _auth.ResetPasswordAsync(dto.Token, dto.NewPassword);
            return NoContent();
        }

        // Anónimo: datos de la invitación para la pantalla de aceptación. El token va en
        // el cuerpo (no en la URL) para que no quede en logs de acceso.
        [HttpPost("invitation-preview")]
        public async Task<ActionResult<InvitationPreviewDto>> InvitationPreview(InvitationTokenRequest dto)
            => Ok(await _invitations.PreviewAsync(dto.Token));

        // Anónimo: la persona invitada crea su cuenta en la organización y queda logueada.
        [HttpPost("accept-invitation")]
        public async Task<ActionResult<TokenDto>> AcceptInvitation(AcceptInvitationDto dto)
            => Session(await _invitations.AcceptAsync(dto));

        [Authorize]
        [HttpPost("change-password")]
        public async Task<IActionResult> ChangePassword(ChangePasswordDto dto) {
            var claim = User.FindFirst(System.Security.Claims.ClaimTypes.NameIdentifier)
                ?? throw new UnauthorizedAccessException("No se encontró el UserId en los claims");
            await _auth.ChangePasswordAsync(Guid.Parse(claim.Value), dto, SessionClaims.Of(User));
            return NoContent();
        }
    }
}

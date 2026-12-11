using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Zezame.Api.Exceptions;
using Zezame.Api.Models.DTOs;
using Zezame.Domain.Interfaces;

namespace Zezame.Api.Controllers {
    [Authorize]
    [ApiController]
    [Route("api/[controller]")]
    public class UsersController : ControllerBase {
        private readonly IUserRepository _users;
        private readonly Services.AuthService _auth;

        public UsersController(IUserRepository users, Services.AuthService auth) {
            _users = users;
            _auth = auth;
        }

        // GET /api/users/me/export — mis datos personales (portabilidad, art. 20 RGPD)
        [HttpGet("me/export")]
        public async Task<IActionResult> ExportMe([FromServices] Services.AccountService account) {
            var data = await account.ExportAsync(UserGuid());
            var json = System.Text.Json.JsonSerializer.SerializeToUtf8Bytes(data,
                new System.Text.Json.JsonSerializerOptions(System.Text.Json.JsonSerializerDefaults.Web) { WriteIndented = true });
            Response.Headers.CacheControl = "no-store";
            return File(json, "application/json", $"zezame-mis-datos-{DateTime.UtcNow:yyyy-MM-dd}.json");
        }

        // DELETE /api/users/me { password } — darme de baja (supresión, art. 17 RGPD)
        [HttpDelete("me")]
        public async Task<ActionResult<AccountRemovalDto>> DeleteMe(DeleteMyAccountDto dto,
            [FromServices] Services.AccountService account, [FromServices] IConfiguration cfg) {
            var result = await account.RemoveSelfAsync(UserGuid(), dto);
            // Borra también la cookie de la sesión, como en el logout.
            Zezame.Api.Security.RefreshTokenCookie.Clear(Response, cfg);
            return Ok(result);
        }

        // BL-37: organizaciones en las que esta persona tiene cuenta (mismo email y contraseña).
        [HttpGet("me/organizations")]
        public async Task<ActionResult<IReadOnlyList<Models.AuthDtos.LinkedOrganizationDto>>> GetMyOrganizations()
            => Ok(await _auth.GetOrganizationsAsync(UserGuid()));

        [HttpGet("me")]
        public async Task<ActionResult<ProfileDto>> GetMe() {
            var user = await _users.GetByIdAsync(UserGuid())
                ?? throw new NotFoundException("Usuario no encontrado");
            return Ok(ToDto(user));
        }

        [HttpPut("me")]
        public async Task<ActionResult<ProfileDto>> UpdateMe(UpdateProfileDto dto) {
            var user = await _users.GetByIdAsync(UserGuid())
                ?? throw new NotFoundException("Usuario no encontrado");

            var emailChanged = false;
            if (!string.IsNullOrWhiteSpace(dto.Email) &&
                !dto.Email.Trim().Equals(user.Email, StringComparison.OrdinalIgnoreCase)) {
                var newEmail = dto.Email.Trim().ToLowerInvariant();
                // BL-37: tampoco vale el email de otra cuenta propia de otra organización: las
                // cuentas solo se enlazan demostrando la contraseña (invitación o registro).
                var existing = await _users.GetByEmailAsync(newEmail);
                if (existing != null && existing.Id != user.Id)
                    throw new ConflictException("El email ya está en uso");
                // El nuevo email debe verificarse de nuevo.
                user.Email = newEmail;
                user.EmailConfirmed = false;
                emailChanged = true;
            }

            if (!string.IsNullOrWhiteSpace(dto.FullName)) user.FullName = dto.FullName;
            if (dto.Timezone != null) {
                // Vacía = automática (la del navegador). Si no, debe ser una zona IANA válida.
                var tz = dto.Timezone.Trim();
                if (tz.Length > 0 && Services.TimeZones.TryResolve(tz) is null)
                    throw new InvalidOperationException("Zona horaria no válida.");
                user.Timezone = tz.Length == 0 ? null : tz;
            }
            if (dto.Language != null) user.Language = dto.Language;

            await _users.UpdateAsync(user);
            if (emailChanged)
                await _auth.SendVerificationEmailForAsync(user);
            return Ok(ToDto(user));
        }

        // GET/PUT /api/users/me/notification-preferences — qué avisos llegan también por email (BL-35)
        [HttpGet("me/notification-preferences")]
        public async Task<ActionResult<Services.NotificationPreferencesDto>> GetNotificationPreferences() {
            var user = await _users.GetByIdAsync(UserGuid()) ?? throw new NotFoundException("Usuario no encontrado");
            return Ok(Services.NotificationPreferences.Of(user));
        }

        [HttpPut("me/notification-preferences")]
        public async Task<ActionResult<Services.NotificationPreferencesDto>> UpdateNotificationPreferences(Services.NotificationPreferencesDto dto) {
            var user = await _users.GetByIdAsync(UserGuid()) ?? throw new NotFoundException("Usuario no encontrado");
            Services.NotificationPreferences.Apply(user, dto);
            await _users.UpdateAsync(user);
            return Ok(Services.NotificationPreferences.Of(user));
        }

        private static ProfileDto ToDto(Domain.Entities.User u) =>
            new(u.Id, u.Email, u.FullName, u.Role.ToString(), u.Timezone, u.Language, u.AvatarKey);

        private Guid UserGuid() {
            var claim = User.FindFirst(System.Security.Claims.ClaimTypes.NameIdentifier);
            if (claim == null)
                throw new UnauthorizedAccessException("No se encontró el UserId en los claims");
            return Guid.Parse(claim.Value);
        }
    }
}

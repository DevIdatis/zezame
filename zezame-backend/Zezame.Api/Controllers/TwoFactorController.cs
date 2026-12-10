using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using Zezame.Api.Services;

namespace Zezame.Api.Controllers {
    /// <summary>BL-32: mi verificación en dos pasos.</summary>
    [Authorize]
    [Route("api/users/me/two-factor")]
    [EnableRateLimiting("auth")]
    public class TwoFactorController(TwoFactorService twoFactor) : ApiControllerBase {
        [HttpGet]
        public async Task<ActionResult<TwoFactorStatusDto>> Status() => Ok(await twoFactor.StatusAsync(CurrentUserId));

        // Paso 1 (con la contraseña): secreto pendiente para la app.
        [HttpPost("setup")]
        public async Task<ActionResult<TwoFactorSetupDto>> Setup(TwoFactorPasswordDto dto)
            => Ok(await twoFactor.SetupAsync(CurrentUserId, dto));

        // Paso 2: primer código de la app → activada; devuelve los códigos de recuperación.
        [HttpPost("enable")]
        public async Task<ActionResult<RecoveryCodesDto>> Enable(TwoFactorCodeDto dto)
            => Ok(await twoFactor.EnableAsync(CurrentUserId, dto));

        [HttpPost("disable")]
        public async Task<IActionResult> Disable(TwoFactorDisableDto dto) {
            await twoFactor.DisableAsync(CurrentUserId, dto);
            return NoContent();
        }

        [HttpPost("recovery-codes")]
        public async Task<ActionResult<RecoveryCodesDto>> RegenerateRecoveryCodes(TwoFactorCodeDto dto)
            => Ok(await twoFactor.RegenerateRecoveryCodesAsync(CurrentUserId, dto));
    }
}

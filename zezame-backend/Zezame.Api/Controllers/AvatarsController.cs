using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Zezame.Api.Services;

namespace Zezame.Api.Controllers {
    /// <summary>BL-34: foto de perfil.</summary>
    public class AvatarsController(AvatarService avatars) : ApiControllerBase {
        // PUT /api/users/me/avatar (multipart, campo «file»)
        [Authorize]
        [HttpPut("/api/users/me/avatar")]
        [RequestSizeLimit(AvatarService.MaxBytes + 64 * 1024)]
        [RequestFormLimits(MultipartBodyLengthLimit = AvatarService.MaxBytes + 64 * 1024)]
        public async Task<ActionResult<AvatarDto>> Upload(IFormFile? file)
            => Ok(await avatars.UploadAsync(CurrentUserId, file));

        // DELETE /api/users/me/avatar
        [Authorize]
        [HttpDelete("/api/users/me/avatar")]
        public async Task<IActionResult> Remove() {
            await avatars.RemoveAsync(CurrentUserId);
            return NoContent();
        }

        // GET /api/avatars/{key}: la clave es aleatoria y cambia con cada foto, así que
        // la imagen se sirve sin sesión (como <img>) y se cachea para siempre.
        [AllowAnonymous]
        [HttpGet("/api/avatars/{key}")]
        public async Task<IActionResult> Get(string key) {
            var avatar = await avatars.GetAsync(key);
            if (avatar is null) return NotFound();
            Response.Headers.CacheControl = "public, max-age=31536000, immutable";
            Response.Headers["Cross-Origin-Resource-Policy"] = "cross-origin";
            return File(avatar.Data, avatar.ContentType);
        }
    }
}

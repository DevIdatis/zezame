using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using System.Security.Claims;
using Zezame.Api.Services;

namespace Zezame.Api.Controllers {
    /// <summary>BL-30: aprobación de correcciones de registros de tiempo.</summary>
    [ApiController]
    [Authorize]
    [Route("api/corrections")]
    public class CorrectionsController(CorrectionService corrections) : ControllerBase {
        private Guid Me => Guid.Parse(User.FindFirstValue(ClaimTypes.NameIdentifier) ?? throw new UnauthorizedAccessException());

        // ¿Exige la organización aprobar las correcciones? (lo consulta cualquiera para avisar en la interfaz)
        [HttpGet("settings")]
        public async Task<ActionResult<CorrectionSettingsDto>> Settings() => Ok(await corrections.GetSettingsAsync(Me));

        [HttpPut("settings")]
        [Authorize(Policy = "RequireAdmin")]
        public async Task<ActionResult<CorrectionSettingsDto>> SetSettings(CorrectionSettingsDto dto)
            => Ok(await corrections.SetSettingsAsync(Me, dto));

        // Mis solicitudes (todas, las más recientes primero)
        [HttpGet("mine")]
        public async Task<ActionResult<IReadOnlyList<CorrectionRequestVm>>> Mine() => Ok(await corrections.MineAsync(Me));

        // Pendientes que puedo revisar
        [HttpGet("pending")]
        [Authorize(Policy = "RequireManager")]
        public async Task<ActionResult<IReadOnlyList<CorrectionRequestVm>>> Pending()
            => Ok(await corrections.PendingForReviewAsync(Me));

        [HttpPost("{id:guid}/approve")]
        [Authorize(Policy = "RequireManager")]
        public async Task<ActionResult<CorrectionRequestVm>> Approve(Guid id, ReviewDto dto)
            => Ok(await corrections.ApproveAsync(Me, id, dto));

        [HttpPost("{id:guid}/reject")]
        [Authorize(Policy = "RequireManager")]
        public async Task<ActionResult<CorrectionRequestVm>> Reject(Guid id, ReviewDto dto)
            => Ok(await corrections.RejectAsync(Me, id, dto));

        [HttpPost("{id:guid}/cancel")]
        public async Task<ActionResult<CorrectionRequestVm>> Cancel(Guid id) => Ok(await corrections.CancelAsync(Me, id));
    }
}

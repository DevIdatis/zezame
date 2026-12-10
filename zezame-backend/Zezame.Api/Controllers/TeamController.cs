using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using System.Security.Claims;
using Zezame.Api.Services;

namespace Zezame.Api.Controllers {
    [ApiController]
    [Authorize(Policy = "RequireManager")]
    [Route("api/team")]
    public class TeamController(TeamStatusService status) : ControllerBase {
        // GET /api/team/status — quién está trabajando, en pausa o sin actividad (BL-29)
        [HttpGet("status")]
        public async Task<ActionResult<IReadOnlyList<TeamStatusDto>>> Status() {
            var id = User.FindFirstValue(ClaimTypes.NameIdentifier) ?? throw new UnauthorizedAccessException();
            return Ok(await status.GetAsync(Guid.Parse(id)));
        }
    }
}

using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Zezame.Api.Models.DTOs;
using Zezame.Api.Services;

namespace Zezame.Api.Controllers {
    /// <summary>
    /// Personas de la organización. Lectura: Manager o superior. Escritura: Admin u
    /// Owner, con las reglas de jerarquía aplicadas en MemberService.
    /// </summary>
    [Route("api/members")]
    [Authorize(Policy = "RequireManager")]
    public class MembersController(MemberService members) : ApiControllerBase {
        [HttpGet]
        public async Task<ActionResult<IEnumerable<MemberDto>>> List()
            => Ok(await members.ListAsync(CurrentUserId));

        [HttpGet("seats")]
        public async Task<ActionResult<SeatUsageDto>> Seats()
            => Ok(await members.GetSeatsAsync(CurrentUserId));

        [HttpPut("{id:guid}/role")]
        [Authorize(Policy = "RequireAdmin")]
        public async Task<ActionResult<MemberDto>> ChangeRole(Guid id, ChangeRoleDto dto)
            => Ok(await members.ChangeRoleAsync(CurrentUserId, id, dto));

        [HttpPost("{id:guid}/deactivate")]
        [Authorize(Policy = "RequireAdmin")]
        public async Task<ActionResult<MemberDto>> Deactivate(Guid id)
            => Ok(await members.DeactivateAsync(CurrentUserId, id));

        [HttpPost("{id:guid}/reactivate")]
        [Authorize(Policy = "RequireAdmin")]
        public async Task<ActionResult<MemberDto>> Reactivate(Guid id)
            => Ok(await members.ReactivateAsync(CurrentUserId, id));

        [HttpPost("transfer-ownership")]
        [Authorize(Policy = "RequireOwner")]
        public async Task<IActionResult> TransferOwnership(TransferOwnershipDto dto) {
            await members.TransferOwnershipAsync(CurrentUserId, dto.NewOwnerId);
            return NoContent();
        }
    }
}

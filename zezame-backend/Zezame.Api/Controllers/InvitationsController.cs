using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Zezame.Api.Models.DTOs;
using Zezame.Api.Services;

namespace Zezame.Api.Controllers {
    /// <summary>Gestión de invitaciones de la organización (Owner y Admin).</summary>
    [Route("api/invitations")]
    [Authorize(Policy = "RequireAdmin")]
    public class InvitationsController(InvitationService invitations) : ApiControllerBase {
        [HttpPost]
        public async Task<ActionResult<InvitationSendResultDto>> Create(CreateInvitationDto dto)
            => Ok(await invitations.CreateAsync(CurrentUserId, dto));

        [HttpGet]
        public async Task<ActionResult<IEnumerable<InvitationDto>>> List()
            => Ok(await invitations.ListAsync(CurrentUserId));

        [HttpPost("{id:guid}/revoke")]
        public async Task<IActionResult> Revoke(Guid id) {
            await invitations.RevokeAsync(CurrentUserId, id);
            return NoContent();
        }

        [HttpPost("{id:guid}/resend")]
        public async Task<ActionResult<InvitationSendResultDto>> Resend(Guid id)
            => Ok(await invitations.ResendAsync(CurrentUserId, id));
    }
}

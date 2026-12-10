using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Zezame.Api.Models.DTOs;
using Zezame.Api.Services;

namespace Zezame.Api.Controllers {
    /// <summary>Jornada prevista (objetivos de horas) de la organización y de cada persona.</summary>
    [Authorize]
    [Route("api/work-week")]
    public class WorkWeekController(WorkWeekService workWeek) : ApiControllerBase {
        // GET /api/work-week/me — la jornada que se me aplica
        [HttpGet("me")]
        public async Task<ActionResult<WorkWeekDto>> Mine() => Ok(await workWeek.GetForUserAsync(CurrentUserId, CurrentUserId));

        // GET /api/work-week/organization
        [HttpGet("organization")]
        public async Task<ActionResult<OrganizationWorkWeekDto>> Organization() => Ok(await workWeek.GetOrganizationAsync(CurrentUserId));

        // PUT /api/work-week/organization { days: [lun..dom en minutos] } — Owner/Admin
        [HttpPut("organization")]
        public async Task<ActionResult<OrganizationWorkWeekDto>> SetOrganization(UpdateWorkWeekDto dto)
            => Ok(await workWeek.SetOrganizationAsync(CurrentUserId, dto.Days));

        // GET /api/work-week/users/{id}
        [HttpGet("users/{id:guid}")]
        public async Task<ActionResult<WorkWeekDto>> ForUser(Guid id) => Ok(await workWeek.GetForUserAsync(CurrentUserId, id));

        // PUT /api/work-week/users/{id} { days: [...] | null } — Owner/Admin; null = heredar
        [HttpPut("users/{id:guid}")]
        public async Task<ActionResult<WorkWeekDto>> SetForUser(Guid id, UpdateWorkWeekDto dto)
            => Ok(await workWeek.SetForUserAsync(CurrentUserId, id, dto.Days));
    }
}

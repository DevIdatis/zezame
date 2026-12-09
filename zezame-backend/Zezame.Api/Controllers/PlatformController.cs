using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Zezame.Api.Models.DTOs;
using Zezame.Api.Services;

namespace Zezame.Api.Controllers {
    /// <summary>
    /// Administración de plataforma (Fase 9). Solo para usuarios con IsPlatformAdmin,
    /// comprobado en BD en cada petición (TenantResolutionMiddleware añade el claim).
    /// </summary>
    [Route("api/platform")]
    [Authorize(Policy = "RequirePlatformAdmin")]
    public class PlatformController(PlatformService platform) : ApiControllerBase {
        [HttpGet("stats")]
        public async Task<ActionResult<PlatformStatsDto>> Stats()
            => Ok(await platform.GetStatsAsync());

        [HttpGet("organizations")]
        public async Task<ActionResult<PagedDto<PlatformOrganizationDto>>> Organizations(
            [FromQuery] string? search, [FromQuery] string? status, [FromQuery] string? plan,
            [FromQuery] int page = 1, [FromQuery] int pageSize = 20)
            => Ok(await platform.ListOrganizationsAsync(search, status, plan, page, pageSize));

        [HttpGet("organizations/{id:guid}")]
        public async Task<ActionResult<PlatformOrganizationDetailDto>> Organization(Guid id)
            => Ok(await platform.GetOrganizationAsync(id));

        [HttpPost("organizations/{id:guid}/suspend")]
        public async Task<ActionResult<PlatformOrganizationDetailDto>> Suspend(Guid id, SuspendOrganizationDto dto)
            => Ok(await platform.SuspendAsync(CurrentUserId, id, dto.Reason));

        [HttpPost("organizations/{id:guid}/reactivate")]
        public async Task<ActionResult<PlatformOrganizationDetailDto>> Reactivate(Guid id, ReactivateOrganizationDto dto)
            => Ok(await platform.ReactivateAsync(CurrentUserId, id, dto.Reason));

        [HttpPut("organizations/{id:guid}/plan")]
        public async Task<ActionResult<PlatformOrganizationDetailDto>> AssignPlan(Guid id, AssignPlanDto dto)
            => Ok(await platform.AssignPlanAsync(CurrentUserId, id, dto.PlanCode, dto.Seats, dto.Reason));

        [HttpGet("audit")]
        public async Task<ActionResult<PagedDto<AuditEntryDto>>> Audit(
            [FromQuery] Guid? organizationId, [FromQuery] int page = 1, [FromQuery] int pageSize = 20)
            => Ok(await platform.GetAuditAsync(organizationId, page, pageSize));
    }
}

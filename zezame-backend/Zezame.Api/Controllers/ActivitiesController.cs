using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Zezame.Api.Models.DTOs;
using Zezame.Api.Services;

namespace Zezame.Api.Controllers {
    [ApiController]
    [Route("api/[controller]")]
    [Authorize]
    public class ActivitiesController : ControllerBase {
        private readonly ActivityService _activityService;

        public ActivitiesController(ActivityService activityService) {
            _activityService = activityService;
        }

        // BL-19: cualquier miembro del proyecto crea tareas; el servicio decide a quién se asignan
        // (quien no gestiona el proyecto, solo para sí).
        [HttpPost]
        public async Task<ActionResult<ActivityDto>> Create(CreateActivityDto dto) {
            var userId = GetCurrentUserId();
            var activity = await _activityService.CreateAsync(userId, dto);
            return Ok(activity);
        }

        [HttpGet("my")]
        public async Task<ActionResult<IEnumerable<ActivityDto>>> GetMyActivities() {
            var userId = GetCurrentUserId();
            var activities = await _activityService.GetMyActivitiesAsync(userId);
            return Ok(activities);
        }

        [HttpGet("by-project/{projectId}")]
        public async Task<ActionResult<IEnumerable<ActivityDto>>> GetByProject(Guid projectId) {
            var activities = await _activityService.GetByProjectAsync(projectId, GetCurrentUserId());
            return Ok(activities);
        }

        // PUT /api/activities/{id} — editar (quien gestiona el proyecto)
        [HttpPut("{id:guid}")]
        public async Task<ActionResult<ActivityDto>> Update(Guid id, UpdateActivityDto dto)
            => Ok(await _activityService.UpdateAsync(GetCurrentUserId(), id, dto));

        // PATCH /api/activities/{id}/status { status } — gestión del proyecto o la persona asignada
        [HttpPatch("{id:guid}/status")]
        public async Task<ActionResult<ActivityDto>> UpdateStatus(Guid id, UpdateActivityStatusDto dto)
            => Ok(await _activityService.UpdateStatusAsync(GetCurrentUserId(), id, dto));

        // DELETE /api/activities/{id} — 409 si tiene horas registradas (cancelarla en su lugar)
        [HttpDelete("{id:guid}")]
        public async Task<IActionResult> Delete(Guid id) {
            await _activityService.DeleteAsync(GetCurrentUserId(), id);
            return NoContent();
        }

        private Guid GetCurrentUserId() {
            var claim = User.FindFirst(System.Security.Claims.ClaimTypes.NameIdentifier);
            if (claim == null)
                throw new UnauthorizedAccessException("No se encontró el UserId en los claims");

            return Guid.Parse(claim.Value);
        }
    }
}

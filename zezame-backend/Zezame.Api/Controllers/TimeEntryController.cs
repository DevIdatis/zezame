using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Zezame.Api.Services;
using static Zezame.Api.Models.TimeEntryDtos;

namespace Zezame.Api.Controllers {
    [Authorize]
    [ApiController]
    [Route("api/[controller]")]
    public class TimeEntriesController : ControllerBase {
        private readonly TimeService _svc;
        private readonly CorrectionService _corrections;
        public TimeEntriesController(TimeService svc, CorrectionService corrections) => (_svc, _corrections) = (svc, corrections);

        // BL-30: si la organización exige aprobación, el cambio queda pendiente → 202 con la
        // solicitud ({ pending: true, request }); si no, se aplica al momento (200/204).
        private ActionResult Outcome(CorrectionOutcome outcome, bool noContent = false)
            => outcome.Request is not null
                ? Accepted(new { pending = true, request = outcome.Request })
                : noContent ? NoContent() : Ok(outcome.Entry);

        [HttpGet]
        public async Task<ActionResult<IReadOnlyList<EntryVm>>> List([FromQuery] DateTime from, [FromQuery] DateTime to) {
            var fromUtc = DateTime.SpecifyKind(from, DateTimeKind.Utc);
            var toUtc = DateTime.SpecifyKind(to, DateTimeKind.Utc);

            return Ok(await _svc.ListAsync(UserGuid(), fromUtc, toUtc));
        }

        // PUT /api/timeEntries/{id} — corregir un registro cerrado (motivo obligatorio)
        [HttpPut("{id:guid}")]
        public async Task<ActionResult> Update(Guid id, [FromBody] UpdateEntryDto dto)
            => Outcome(await _corrections.UpdateAsync(UserGuid(), id, dto));

        // DELETE /api/timeEntries/{id} — borrar un registro cerrado (motivo obligatorio en el cuerpo)
        [HttpDelete("{id:guid}")]
        public async Task<ActionResult> Delete(Guid id, [FromBody] DeleteEntryDto dto)
            => Outcome(await _corrections.DeleteAsync(UserGuid(), id, dto), noContent: true);

        // GET /api/timeEntries/{id}/history — historial de cambios del registro
        [HttpGet("{id:guid}/history")]
        public async Task<ActionResult<IReadOnlyList<EntryAuditVm>>> History(Guid id)
            => Ok(await _svc.HistoryAsync(UserGuid(), id));

        // BL-31: a partir de cuántas horas con el temporizador abierto se avisa.
        [HttpGet("reminders")]
        public ActionResult<ReminderSettingsDto> Reminders([FromServices] ForgottenTimerService reminders)
            => Ok(new ReminderSettingsDto(reminders.ThresholdHours));

        [HttpPost("createManual")]
        public async Task<ActionResult> CreateManual(CreateManualEntryDto dto)
            => Outcome(await _corrections.CreateManualAsync(UserGuid(), dto));

        [HttpPost("start")]
        public async Task<ActionResult<EntryVm>> Start(StartEntryDto dto)
            => Ok(await _svc.StartAsync(UserGuid(), dto));

        [HttpPatch("stop")]
        public async Task<ActionResult<EntryVm>> Stop(StopEntryDto dto)
            => Ok(await _svc.StopAsync(UserGuid(), dto));

        [HttpPost("pause")]
        public async Task<ActionResult<EntryVm>> Pause()
            => Ok(await _svc.PauseAsync(UserGuid()));

        [HttpPost("resume")]
        public async Task<ActionResult<EntryVm>> Resume()
            => Ok(await _svc.ResumeAsync(UserGuid()));

        private Guid UserGuid() {
            var claim = User.FindFirst(System.Security.Claims.ClaimTypes.NameIdentifier);
            if (claim == null)
                throw new UnauthorizedAccessException("No se encontró el UserId en los claims");

            return Guid.Parse(claim.Value);
        }
    }
}

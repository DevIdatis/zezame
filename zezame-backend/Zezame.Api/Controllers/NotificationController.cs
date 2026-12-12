using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Zezame.Api.Models.DTOs;
using Zezame.Api.Services;
using Zezame.Domain.Entities;

namespace Zezame.Api.Controllers {
    [Authorize]
    [ApiController]
    [Route("api/[controller]")]
    public class NotificationsController : ControllerBase {
        private readonly NotificationService _notifications;

        public NotificationsController(NotificationService notifications) => _notifications = notifications;

        [HttpGet]
        public async Task<ActionResult<IEnumerable<NotificationDto>>> List()
            => Ok(await _notifications.GetMineAsync(UserGuid()));

        /// <summary>Página de notificaciones (filtros: solo sin leer y tipo).</summary>
        [HttpGet("page")]
        public async Task<ActionResult<NotificationPageDto>> Page(
            [FromQuery] int page = 1, [FromQuery] int pageSize = 20,
            [FromQuery] bool unread = false, [FromQuery] string? category = null) {
            NotificationCategory? cat = null;
            if (!string.IsNullOrWhiteSpace(category)) {
                if (!Enum.TryParse<NotificationCategory>(category, true, out var parsed) || !Enum.IsDefined(parsed))
                    return BadRequest(new { message = "Tipo de notificación no válido." });
                cat = parsed;
            }
            return Ok(await _notifications.GetPageAsync(UserGuid(), page, pageSize, unread, cat));
        }

        [HttpGet("unread-count")]
        public async Task<ActionResult<int>> UnreadCount()
            => Ok(await _notifications.UnreadCountAsync(UserGuid()));

        [HttpPatch("{id}/read")]
        public async Task<IActionResult> MarkRead(Guid id) {
            var ok = await _notifications.MarkReadAsync(id, UserGuid());
            return ok ? NoContent() : NotFound();
        }

        [HttpPatch("{id}/unread")]
        public async Task<IActionResult> MarkUnread(Guid id) {
            var ok = await _notifications.MarkUnreadAsync(id, UserGuid());
            return ok ? NoContent() : NotFound();
        }

        /// <summary>Marcar como leídas o no leídas, o borrar, varias a la vez.</summary>
        [HttpPost("bulk")]
        public async Task<ActionResult<int>> Bulk(NotificationBulkDto dto) {
            if (dto.Action is not ("read" or "unread" or "delete"))
                return BadRequest(new { message = "Acción no válida (usa read, unread o delete)." });
            return Ok(await _notifications.BulkAsync(UserGuid(), dto));
        }

        [HttpPost("read-all")]
        public async Task<ActionResult<int>> MarkAllRead()
            => Ok(await _notifications.MarkAllReadAsync(UserGuid()));

        [HttpDelete("{id}")]
        public async Task<IActionResult> Delete(Guid id) {
            var ok = await _notifications.DeleteAsync(id, UserGuid());
            return ok ? NoContent() : NotFound();
        }

        private Guid UserGuid() {
            var claim = User.FindFirst(System.Security.Claims.ClaimTypes.NameIdentifier);
            if (claim == null)
                throw new UnauthorizedAccessException("No se encontró el UserId en los claims");
            return Guid.Parse(claim.Value);
        }
    }
}

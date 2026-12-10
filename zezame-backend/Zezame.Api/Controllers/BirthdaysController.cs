using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Zezame.Api.Services;

namespace Zezame.Api.Controllers {
    /// <summary>BL-38: cumpleaños (día y mes) compartido con la organización.</summary>
    [Authorize]
    public class BirthdaysController(BirthdayService birthdays) : ApiControllerBase {
        [HttpGet("/api/users/me/birthday")]
        public async Task<ActionResult<BirthdayDto>> Get() => Ok(await birthdays.GetAsync(CurrentUserId));

        [HttpPut("/api/users/me/birthday")]
        public async Task<ActionResult<BirthdayDto>> Set(UpdateBirthdayDto dto) => Ok(await birthdays.SetAsync(CurrentUserId, dto));

        [HttpDelete("/api/users/me/birthday")]
        public async Task<IActionResult> Remove() {
            await birthdays.RemoveAsync(CurrentUserId);
            return NoContent();
        }

        // Solo los de mi organización (próximos 7 días).
        [HttpGet("/api/birthdays/upcoming")]
        public async Task<ActionResult<IReadOnlyList<UpcomingBirthdayDto>>> Upcoming()
            => Ok(await birthdays.UpcomingAsync(CurrentUserId));
    }
}

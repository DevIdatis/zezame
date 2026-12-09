using System.Globalization;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Zezame.Api.Models.DTOs;
using Zezame.Api.Services;
using Zezame.Api.Services.Export;
using Zezame.Domain.Interfaces;

namespace Zezame.Api.Controllers {
    [Authorize]
    [ApiController]
    [Route("api/[controller]")]
    public class ReportsController : ControllerBase {
        private readonly ReportService _reports;
        private readonly RangeReportService _range;

        public ReportsController(ReportService reports, RangeReportService range) => (_reports, _range) = (reports, range);

        // GET /api/reports/people — personas cuyo tiempo puedo consultar (yo incluido)
        [HttpGet("people")]
        public async Task<ActionResult<IReadOnlyList<ReportPersonDto>>> People()
            => Ok(await _range.PeopleAsync(UserGuid()));

        // GET /api/reports/range?from=YYYY-MM-DD&to=YYYY-MM-DD[&userId=][&tz=Europe/Madrid]
        [HttpGet("range")]
        public async Task<ActionResult<RangeReportDto>> Range(
            [FromQuery] string from, [FromQuery] string to, [FromQuery] Guid? userId, [FromQuery] string? tz)
            => Ok(await _range.GetAsync(UserGuid(), userId, ParseDate(from), ParseDate(to), tz));

        // GET /api/reports/range/export?from=&to=[&userId=][&tz=][&format=xlsx|pdf]
        // El mismo informe (mismos permisos y zona horaria) en Excel o en PDF (registro de jornada).
        [HttpGet("range/export")]
        public async Task<IActionResult> RangeExport(
            [FromQuery] string from, [FromQuery] string to, [FromQuery] Guid? userId, [FromQuery] string? tz,
            [FromQuery] string? format,
            [FromServices] ITenantContext tenant, [FromServices] IOrganizationRepository organizations) {
            var kind = (format ?? "xlsx").Trim().ToLowerInvariant();
            if (kind is not ("xlsx" or "pdf"))
                throw new InvalidOperationException("Formato no válido: usa xlsx o pdf.");

            var report = await _range.GetAsync(UserGuid(), userId, ParseDate(from), ParseDate(to), tz);
            if (kind == "xlsx")
                return File(RangeReportExcel.Build(report), XlsxWriter.ContentType, RangeReportExcel.FileName(report));

            var organization = tenant.CurrentOrganizationId is { } orgId ? await organizations.GetByIdAsync(orgId) : null;
            return File(RangeReportPdf.Build(report, organization?.Name ?? ""), PdfWriter.ContentType, RangeReportPdf.FileName(report));
        }

        private static DateOnly ParseDate(string value)
            => DateOnly.TryParseExact(value ?? "", "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var d)
                ? d
                : throw new InvalidOperationException("Formato de fecha inválido. Usa YYYY-MM-DD.");

        // GET /api/reports/calendar?month=YYYY-MM
        [HttpGet("calendar")]
        public async Task<ActionResult<IEnumerable<CalendarDayDto>>> Calendar([FromQuery] string month) {
            if (string.IsNullOrWhiteSpace(month) ||
                !DateTime.TryParseExact(month + "-01", "yyyy-MM-dd", CultureInfo.InvariantCulture,
                    DateTimeStyles.None, out var parsed)) {
                throw new InvalidOperationException("Formato de mes inválido. Usa YYYY-MM.");
            }

            var data = await _reports.GetCalendarAsync(UserGuid(), parsed.Year, parsed.Month);
            return Ok(data);
        }

        // GET /api/reports/summary?month=YYYY-MM
        [HttpGet("summary")]
        public async Task<ActionResult<SummaryDto>> Summary([FromQuery] string month) {
            var (y, m) = ParseMonth(month);
            return Ok(await _reports.GetSummaryAsync(UserGuid(), y, m));
        }

        // GET /api/reports/by-project?month=YYYY-MM
        [HttpGet("by-project")]
        public async Task<ActionResult<IEnumerable<ProjectBreakdownDto>>> ByProject([FromQuery] string month) {
            var (y, m) = ParseMonth(month);
            return Ok(await _reports.GetByProjectAsync(UserGuid(), y, m));
        }

        // GET /api/reports/weekly?month=YYYY-MM
        [HttpGet("weekly")]
        public async Task<ActionResult<IEnumerable<WeeklyPointDto>>> Weekly([FromQuery] string month) {
            var (y, m) = ParseMonth(month);
            return Ok(await _reports.GetWeeklyAsync(UserGuid(), y, m));
        }

        // GET /api/reports/team?month=YYYY-MM (solo coordinadores/admins)
        [HttpGet("team")]
        [Authorize(Policy = "RequireManager")]
        public async Task<ActionResult<IEnumerable<TeamMemberDto>>> Team([FromQuery] string month) {
            var (y, m) = ParseMonth(month);
            return Ok(await _reports.GetTeamAsync(UserGuid(), y, m));
        }

        // GET /api/reports/day?date=YYYY-MM-DD
        [HttpGet("day")]
        public async Task<ActionResult<DaySummaryDto>> Day([FromQuery] string date) {
            if (string.IsNullOrWhiteSpace(date) ||
                !DateTime.TryParseExact(date, "yyyy-MM-dd", CultureInfo.InvariantCulture,
                    DateTimeStyles.None, out var parsed)) {
                throw new InvalidOperationException("Formato de fecha inválido. Usa YYYY-MM-DD.");
            }

            var data = await _reports.GetDayAsync(UserGuid(), parsed);
            return Ok(data);
        }

        private static (int Year, int Month) ParseMonth(string month) {
            if (string.IsNullOrWhiteSpace(month) ||
                !DateTime.TryParseExact(month + "-01", "yyyy-MM-dd", CultureInfo.InvariantCulture,
                    DateTimeStyles.None, out var parsed)) {
                throw new InvalidOperationException("Formato de mes inválido. Usa YYYY-MM.");
            }
            return (parsed.Year, parsed.Month);
        }

        private Guid UserGuid() {
            var claim = User.FindFirst(System.Security.Claims.ClaimTypes.NameIdentifier);
            if (claim == null)
                throw new UnauthorizedAccessException("No se encontró el UserId en los claims");

            return Guid.Parse(claim.Value);
        }
    }
}

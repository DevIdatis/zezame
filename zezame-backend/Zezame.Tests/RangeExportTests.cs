using System.IO.Compression;
using System.Net;
using System.Xml.Linq;
using Zezame.Api.Services.Export;
using Zezame.Domain.Entities;
using Zezame.Tests.Infrastructure;
using static Zezame.Tests.Infrastructure.TestApi;

namespace Zezame.Tests {
    /// <summary>BL-15: exportación a Excel del informe por persona y rango.</summary>
    [Collection(ApiCollection.Name)]
    public class RangeExportTests(ZezameApiFactory factory) {
        private readonly TestApi _api = new(factory);
        private static readonly XNamespace S = "http://schemas.openxmlformats.org/spreadsheetml/2006/main";

        private async Task InsertAsync(Session who, string start, string end, string description, EntryType type = EntryType.Work) {
            var e = new TimeEntry {
                UserId = who.UserId, OrganizationId = who.OrganizationId, Type = type, Description = description,
                StartTime = DateTime.SpecifyKind(DateTime.Parse(start), DateTimeKind.Utc),
                EndTime = DateTime.SpecifyKind(DateTime.Parse(end), DateTimeKind.Utc),
            };
            e.DurationMin = (int)(e.EndTime!.Value - e.StartTime).TotalMinutes;
            await factory.WithDbAsync(async db => { db.TimeEntries.Add(e); await db.SaveChangesAsync(); });
        }

        private static Dictionary<string, XDocument> Open(byte[] bytes) {
            using var zip = new ZipArchive(new MemoryStream(bytes));
            return zip.Entries.ToDictionary(e => e.FullName, e => {
                using var s = e.Open();
                return XDocument.Load(s);
            });
        }

        private static XElement Cell(XDocument sheet, string reference)
            => sheet.Descendants(S + "c").Single(c => (string?)c.Attribute("r") == reference);

        [Fact]
        public async Task Exports_a_real_xlsx_with_durations_in_hours_and_minutes() {
            var owner = await _api.RegisterOwnerAsync(seatLimit: 10);
            var employee = await _api.AddMemberAsync(owner, "Employee");
            await InsertAsync(employee, "2026-11-03T08:00:00", "2026-11-03T12:30:00", "=HYPERLINK(\"http://x\",\"clic\")");
            await InsertAsync(employee, "2026-11-03T12:30:00", "2026-11-03T13:00:00", "Comida", EntryType.Break);
            await InsertAsync(employee, "2026-11-04T09:00:00", "2026-11-04T19:15:00", "Cierre <mensual> & «Ñ»");

            var res = await owner.Client.GetAsync($"/api/reports/range/export?from=2026-11-01&to=2026-11-30&userId={employee.UserId}&tz=UTC");
            AssertStatus(HttpStatusCode.OK, res);
            Assert.Equal(XlsxWriter.ContentType, res.Content.Headers.ContentType?.MediaType);
            Assert.StartsWith("zezame-horas-", res.Content.Headers.ContentDisposition?.FileNameStar ?? res.Content.Headers.ContentDisposition?.FileName?.Trim('"'));

            var files = Open(await res.Content.ReadAsByteArrayAsync());
            var sheetNames = files["xl/workbook.xml"].Descendants(S + "sheet").Select(x => (string?)x.Attribute("name"));
            Assert.Equal(["Resumen", "Por día", "Registros"], sheetNames);

            // Resumen: 14:45 h trabajadas = 885 min = 885/1440 días, con formato [h]:mm.
            var summary = files["xl/worksheets/sheet1.xml"];
            var total = Cell(summary, "B8");
            Assert.Equal(885 / 1440.0, double.Parse(total.Element(S + "v")!.Value, System.Globalization.CultureInfo.InvariantCulture), 9);
            Assert.Equal(((int)XlsxStyle.BoldDuration).ToString(), (string?)total.Attribute("s"));
            Assert.Contains("[h]:mm", files["xl/styles.xml"].ToString());

            // BL-17: objetivo (21 días laborables × 8 h) y diferencia como texto con signo.
            var summaryTexts = summary.Descendants(S + "t").Select(t => t.Value).ToList();
            Assert.Contains("Objetivo según jornada", summaryTexts);
            Assert.Equal(7.0, double.Parse(Cell(summary, "B12").Element(S + "v")!.Value, System.Globalization.CultureInfo.InvariantCulture), 9);
            Assert.Contains("-153:15", summaryTexts);
            Assert.Contains("déficit", summaryTexts);

            // Por día: 2 días + cabecera + total.
            var days = files["xl/worksheets/sheet2.xml"];
            Assert.Equal(4, days.Descendants(S + "row").Count());

            // Registros: el texto que parece fórmula queda como texto, nunca como <f>.
            var entries = files["xl/worksheets/sheet3.xml"];
            Assert.Empty(entries.Descendants(S + "f"));
            var texts = entries.Descendants(S + "t").Select(t => t.Value).ToList();
            Assert.Contains("=HYPERLINK(\"http://x\",\"clic\")", texts);
            Assert.Contains("Cierre <mensual> & «Ñ»", texts);
        }

        [Fact]
        public async Task Export_follows_the_same_permissions_as_the_report() {
            var owner = await _api.RegisterOwnerAsync(seatLimit: 10);
            var employee = await _api.AddMemberAsync(owner, "Employee");
            var colleague = await _api.AddMemberAsync(owner, "Employee");
            var url = $"/api/reports/range/export?from=2026-11-01&to=2026-11-30&userId={employee.UserId}";

            AssertStatus(HttpStatusCode.Forbidden, await colleague.Client.GetAsync(url));
            var stranger = await _api.RegisterOwnerAsync();
            AssertStatus(HttpStatusCode.NotFound, await stranger.Client.GetAsync(url));
            AssertStatus(HttpStatusCode.OK, await employee.Client.GetAsync(url));
        }

        [Fact]
        public void File_name_is_ascii_and_column_letters_are_correct() {
            Assert.Equal("A", XlsxWriter.Column(0));
            Assert.Equal("Z", XlsxWriter.Column(25));
            Assert.Equal("AA", XlsxWriter.Column(26));
            Assert.Equal("BA", XlsxWriter.Column(52));

            var dto = new Zezame.Api.Models.DTOs.RangeReportDto(Guid.NewGuid(), "Lucía Peñalver-Ó'Neill", new DateOnly(2026, 12, 1),
                new DateOnly(2026, 12, 31), "UTC", 0, 0, 0, 0, [], [], []);
            Assert.Equal("zezame-horas-lucia-penalver-o-neill-2026-12-01_2026-12-31.xlsx", RangeReportExcel.FileName(dto));
        }
    }
}

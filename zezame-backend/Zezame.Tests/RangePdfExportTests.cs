using System.IO.Compression;
using System.Net;
using System.Text;
using System.Text.RegularExpressions;
using Zezame.Api.Services.Export;
using Zezame.Domain.Entities;
using Zezame.Tests.Infrastructure;
using static Zezame.Tests.Infrastructure.TestApi;

namespace Zezame.Tests {
    /// <summary>BL-16: exportación a PDF (registro de jornada) del informe por persona y rango.</summary>
    [Collection(ApiCollection.Name)]
    public class RangePdfExportTests(ZezameApiFactory factory) {
        private readonly TestApi _api = new(factory);

        private async Task InsertAsync(Session who, params (string Start, string End, EntryType Type)[] items) {
            await factory.WithDbAsync(async db => {
                foreach (var (start, end, type) in items) {
                    var e = new TimeEntry {
                        UserId = who.UserId, OrganizationId = who.OrganizationId, Type = type,
                        StartTime = DateTime.SpecifyKind(DateTime.Parse(start), DateTimeKind.Utc),
                        EndTime = DateTime.SpecifyKind(DateTime.Parse(end), DateTimeKind.Utc),
                    };
                    e.DurationMin = (int)(e.EndTime!.Value - e.StartTime).TotalMinutes;
                    db.TimeEntries.Add(e);
                }
                await db.SaveChangesAsync();
            });
        }

        private async Task<string> OrganizationNameAsync(Session who) {
            var name = "";
            await factory.WithDbAsync(async db => {
                name = (await db.Organizations.FindAsync(who.OrganizationId))!.Name;
            });
            return name;
        }

        /// <summary>
        /// Comprueba la estructura (cabecera, tabla xref con desplazamientos exactos, %%EOF)
        /// y devuelve el número de páginas y el texto de todas ellas, descomprimido y decodificado.
        /// </summary>
        private static (int Pages, string Text) ReadPdf(byte[] pdf) {
            var raw = Encoding.Latin1.GetString(pdf);
            Assert.StartsWith("%PDF-1.4\n", raw);
            Assert.EndsWith("%%EOF\n", raw);

            var xref = int.Parse(Regex.Match(raw, @"startxref\n(\d+)\n%%EOF\n$").Groups[1].Value);
            Assert.StartsWith("xref\n0 ", raw[xref..]);
            var count = int.Parse(Regex.Match(raw[xref..], @"^xref\n0 (\d+)\n").Groups[1].Value);
            var offsets = Regex.Matches(raw[xref..], @"(\d{10}) 00000 n \n").Select(m => int.Parse(m.Groups[1].Value)).ToList();
            Assert.Equal(count - 1, offsets.Count);
            for (var i = 0; i < offsets.Count; i++)
                Assert.StartsWith($"{i + 1} 0 obj\n", raw[offsets[i]..]);

            var pages = int.Parse(Regex.Match(raw, @"/Type /Pages /Kids \[[^\]]*\] /Count (\d+)").Groups[1].Value);

            var text = new StringBuilder();
            foreach (Match m in Regex.Matches(raw, @"/Length (\d+) >>\nstream\n")) {
                var start = m.Index + m.Length;
                var length = int.Parse(m.Groups[1].Value);
                using var z = new ZLibStream(new MemoryStream(pdf, start, length), CompressionMode.Decompress);
                using var reader = new StreamReader(z, Encoding.ASCII);
                foreach (Match t in Regex.Matches(reader.ReadToEnd(), @"\(((?:\\.|[^\\)])*)\) Tj"))
                    text.Append(Decode(t.Groups[1].Value)).Append('\n');
            }
            return (pages, text.ToString());
        }

        // Cadena literal PDF (escapes \ddd, \(, \), \\) en WinAnsi → texto.
        private static string Decode(string literal) {
            var bytes = new List<byte>();
            for (var i = 0; i < literal.Length; i++) {
                if (literal[i] != '\\') { bytes.Add((byte)literal[i]); continue; }
                i++;
                if (char.IsDigit(literal[i])) {
                    bytes.Add(Convert.ToByte(literal.Substring(i, 3), 8));
                    i += 2;
                } else bytes.Add((byte)literal[i]);
            }
            return string.Concat(bytes.Select(b => b switch { 0x96 => '–', 0x85 => '…', 0x80 => '€', _ => (char)b }));
        }

        [Fact]
        public async Task Exports_a_signable_pdf_with_daily_detail_and_totals() {
            var owner = await _api.RegisterOwnerAsync(seatLimit: 10);
            var employee = await _api.AddMemberAsync(owner, "Employee");
            await InsertAsync(employee,
                ("2026-11-03T08:00:00", "2026-11-03T12:30:00", EntryType.Work),
                ("2026-11-03T12:30:00", "2026-11-03T13:00:00", EntryType.Break),
                ("2026-11-04T09:00:00", "2026-11-04T19:15:00", EntryType.Work));

            var res = await owner.Client.GetAsync(
                $"/api/reports/range/export?from=2026-11-01&to=2026-11-30&userId={employee.UserId}&tz=UTC&format=pdf");
            AssertStatus(HttpStatusCode.OK, res);
            Assert.Equal(PdfWriter.ContentType, res.Content.Headers.ContentType?.MediaType);
            var fileName = res.Content.Headers.ContentDisposition?.FileNameStar ?? res.Content.Headers.ContentDisposition?.FileName?.Trim('"');
            Assert.Matches(@"^zezame-horas-.+-2026-11-01_2026-11-30\.pdf$", fileName);

            var (pages, text) = ReadPdf(await res.Content.ReadAsByteArrayAsync());
            Assert.Equal(1, pages);
            Assert.Contains("Registro de jornada", text);
            Assert.Contains(await OrganizationNameAsync(owner), text);
            Assert.Contains("01/11/2026 – 30/11/2026", text);
            Assert.Contains("martes", text);
            Assert.Contains("miércoles", text);            // tildes correctas (WinAnsi)
            Assert.Contains("08:00", text);
            Assert.Contains("19:15", text);
            Assert.Contains("14:45", text);                // total al minuto, igual que en pantalla
            Assert.Contains("0:30", text);                 // pausas
            Assert.Contains("Firma de la persona trabajadora", text);
            Assert.Contains("Firma y sello de la empresa", text);
            Assert.Contains("Página 1 de 1", text);
            // BL-17: noviembre de 2026 tiene 21 días laborables × 8 h = 168 h de objetivo.
            Assert.Contains("Objetivo según jornada: 168:00", text);
            Assert.Contains("Diferencia: -153:15 (déficit)", text);
        }

        [Fact]
        public async Task Long_ranges_continue_on_new_pages_with_page_numbers() {
            var owner = await _api.RegisterOwnerAsync(seatLimit: 10);
            var day = new DateOnly(2026, 1, 1);
            var items = Enumerable.Range(0, 80)
                .Select(i => day.AddDays(i).ToString("yyyy-MM-dd"))
                .Select(d => ($"{d}T08:00:00", $"{d}T16:00:00", EntryType.Work))
                .ToArray();
            await InsertAsync(owner, items);

            var res = await owner.Client.GetAsync("/api/reports/range/export?from=2026-01-01&to=2026-03-31&tz=UTC&format=pdf");
            AssertStatus(HttpStatusCode.OK, res);
            var (pages, text) = ReadPdf(await res.Content.ReadAsByteArrayAsync());

            Assert.True(pages >= 2, $"Se esperaban varias páginas y hay {pages}.");
            Assert.Contains("Detalle por día (continuación)", text);
            Assert.Contains($"Página {pages} de {pages}", text);
            Assert.Contains("640:00", text);               // 80 días × 8 h, las horas pasan de 24
            Assert.Contains("20/03/2026", text);           // el último día aparece
        }

        [Fact]
        public async Task Pdf_follows_the_report_permissions_and_rejects_unknown_formats() {
            var owner = await _api.RegisterOwnerAsync(seatLimit: 10);
            var employee = await _api.AddMemberAsync(owner, "Employee");
            var colleague = await _api.AddMemberAsync(owner, "Employee");
            var url = $"/api/reports/range/export?from=2026-11-01&to=2026-11-30&userId={employee.UserId}&format=pdf";

            AssertStatus(HttpStatusCode.Forbidden, await colleague.Client.GetAsync(url));
            AssertStatus(HttpStatusCode.NotFound, await (await _api.RegisterOwnerAsync()).Client.GetAsync(url));
            AssertStatus(HttpStatusCode.OK, await employee.Client.GetAsync(url));
            AssertStatus(HttpStatusCode.BadRequest, await employee.Client.GetAsync(url.Replace("format=pdf", "format=docx")));
        }

        [Fact]
        public void Text_helpers_format_hours_escape_and_truncate() {
            Assert.Equal("24:30", RangeReportPdf.Hm(1470));
            Assert.Equal("0:05", RangeReportPdf.Hm(5));

            var fitted = PdfWriter.Fit(new string('M', 200), 100, 10);
            Assert.EndsWith("…", fitted);
            Assert.True(PdfWriter.TextWidth(fitted, 10) <= 100);
            Assert.Equal("corto", PdfWriter.Fit("corto", 100, 10));

            // Paréntesis, barras y caracteres fuera de WinAnsi no rompen el fichero.
            var pdf = new PdfWriter();
            pdf.Text(40, 40, @"Nota (con paréntesis) y \barra\ — 😀 ok");
            var (pages, text) = ReadPdf(pdf.ToBytes("Prueba (título)"));
            Assert.Equal(1, pages);
            Assert.Contains(@"Nota (con paréntesis) y \barra\ ", text);
            Assert.Contains("ok", text);
        }
    }
}

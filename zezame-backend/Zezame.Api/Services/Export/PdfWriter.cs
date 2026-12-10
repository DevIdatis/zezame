using System.Globalization;
using System.IO.Compression;
using System.Text;

namespace Zezame.Api.Services.Export {
    public enum PdfAlign { Left, Right, Center }

    /// <summary>
    /// Escritor mínimo de PDF 1.4 sin dependencias: páginas A4 con texto (Helvetica y
    /// Helvetica-Bold, fuentes estándar que todo lector tiene), líneas y rectángulos.
    /// El texto se codifica en WinAnsi (cubre español: tildes, ñ, ¿¡, «», €, –); lo que no
    /// cabe en WinAnsi se sustituye por «?». Coordenadas en puntos, origen arriba a la izquierda.
    /// </summary>
    public sealed class PdfWriter {
        public const string ContentType = "application/pdf";
        public const double PageWidth = 595.28;   // A4
        public const double PageHeight = 841.89;

        private readonly List<StringBuilder> _pages = [new StringBuilder()];
        public int PageCount => _pages.Count;

        /// <summary>Página en la que se escribe (1-based); permite volver para pintar pies.</summary>
        public int CurrentPage { get; private set; } = 1;
        public void SelectPage(int pageNumber) => CurrentPage = pageNumber;
        private StringBuilder Target => _pages[CurrentPage - 1];

        public void AddPage() {
            _pages.Add(new StringBuilder());
            CurrentPage = _pages.Count;
        }

        public void Text(double x, double top, string text, double size = 10, bool bold = false,
            PdfAlign align = PdfAlign.Left, double gray = 0) {
            if (string.IsNullOrEmpty(text)) return;
            var width = TextWidth(text, size, bold);
            var left = align switch {
                PdfAlign.Right => x - width,
                PdfAlign.Center => x - width / 2,
                _ => x,
            };
            var baseline = PageHeight - top - size * 0.8;
            Target.Append(CultureInfo.InvariantCulture,
                $"BT {G(gray)} g /{(bold ? "F2" : "F1")} {N(size)} Tf {N(left)} {N(baseline)} Td ({Escape(text)}) Tj ET\n");
        }

        public void Line(double x1, double top1, double x2, double top2, double width = 0.5, double gray = 0.75)
            => Target.Append(CultureInfo.InvariantCulture,
                $"{G(gray)} G {N(width)} w {N(x1)} {N(PageHeight - top1)} m {N(x2)} {N(PageHeight - top2)} l S\n");

        public void FillRect(double x, double top, double w, double h, double gray)
            => Target.Append(CultureInfo.InvariantCulture,
                $"{G(gray)} g {N(x)} {N(PageHeight - top - h)} {N(w)} {N(h)} re f 0 g\n");

        public void StrokeRect(double x, double top, double w, double h, double gray = 0.6, double width = 0.6)
            => Target.Append(CultureInfo.InvariantCulture,
                $"{G(gray)} G {N(width)} w {N(x)} {N(PageHeight - top - h)} {N(w)} {N(h)} re S\n");

        /// <summary>Recorta el texto con «…» para que no supere el ancho indicado.</summary>
        public static string Fit(string? text, double maxWidth, double size, bool bold = false) {
            text ??= "";
            if (TextWidth(text, size, bold) <= maxWidth) return text;
            const string ellipsis = "…";
            var end = text.Length;
            while (end > 0 && TextWidth(text[..end] + ellipsis, size, bold) > maxWidth) end--;
            return end == 0 ? "" : text[..end].TrimEnd() + ellipsis;
        }

        // ===== Métricas de Helvetica (AFM estándar, milésimas de em) =====
        private static readonly int[] AsciiWidths = [
            278, 278, 355, 556, 556, 889, 667, 191, 333, 333, 389, 584, 278, 333, 278, 278, // 32-47
            556, 556, 556, 556, 556, 556, 556, 556, 556, 556, 278, 278, 584, 584, 584, 556, // 48-63
            1015, 667, 667, 722, 722, 667, 611, 778, 722, 278, 500, 667, 556, 833, 722, 778, // 64-79
            667, 778, 722, 667, 611, 722, 667, 944, 667, 667, 611, 278, 278, 278, 469, 556, // 80-95
            333, 556, 556, 500, 556, 556, 278, 556, 556, 222, 222, 500, 222, 833, 556, 556, // 96-111
            556, 556, 333, 500, 278, 556, 500, 722, 500, 500, 500, 334, 260, 334, 584,      // 112-126
        ];

        public static double TextWidth(string text, double size, bool bold = false) {
            double units = 0;
            foreach (var raw in text) {
                var ch = Base(raw);
                units += ch is >= ' ' and <= '~' ? AsciiWidths[ch - ' '] : ch switch {
                    '…' => 1000, '–' => 556, '—' => 1000, '«' or '»' => 556, '€' => 556, '·' => 278,
                    '¿' or '¡' => 611, '“' or '”' => 333, '‘' or '’' => 222, _ => 556,
                };
            }
            // Helvetica-Bold es algo más ancha; un margen del 7 % evita desbordes al recortar.
            return units / 1000 * size * (bold ? 1.07 : 1);
        }

        // Letra base sin tilde, para medir (las acentuadas miden lo mismo que la base).
        private static char Base(char c) {
            if (c < 128 || char.IsSurrogate(c)) return c; // un surrogate suelto no se puede normalizar
            var d = c.ToString().Normalize(NormalizationForm.FormD);
            return d.Length > 0 && d[0] < 128 ? d[0] : c;
        }

        // ===== Codificación WinAnsi =====
        private static readonly Dictionary<char, byte> WinAnsiExtras = new() {
            ['€'] = 0x80, ['‚'] = 0x82, ['ƒ'] = 0x83, ['„'] = 0x84, ['…'] = 0x85, ['†'] = 0x86, ['‡'] = 0x87,
            ['ˆ'] = 0x88, ['‰'] = 0x89, ['Š'] = 0x8A, ['‹'] = 0x8B, ['Œ'] = 0x8C, ['Ž'] = 0x8E, ['‘'] = 0x91,
            ['’'] = 0x92, ['“'] = 0x93, ['”'] = 0x94, ['•'] = 0x95, ['–'] = 0x96, ['—'] = 0x97, ['˜'] = 0x98,
            ['™'] = 0x99, ['š'] = 0x9A, ['›'] = 0x9B, ['œ'] = 0x9C, ['ž'] = 0x9E, ['Ÿ'] = 0x9F,
        };

        private static string Escape(string text) {
            var sb = new StringBuilder(text.Length);
            foreach (var c in text) {
                int code = c switch {
                    >= ' ' and <= '~' => c,
                    >= ' ' and <= 'ÿ' => c,
                    '\t' or '\n' or '\r' => ' ',
                    _ => WinAnsiExtras.TryGetValue(c, out var b) ? b : '?',
                };
                switch (code) {
                    case '\\': sb.Append("\\\\"); break;
                    case '(': sb.Append("\\("); break;
                    case ')': sb.Append("\\)"); break;
                    default:
                        if (code < 128) sb.Append((char)code);
                        else sb.Append('\\').Append(Convert.ToString(code, 8).PadLeft(3, '0'));
                        break;
                }
            }
            return sb.ToString();
        }

        private static string N(double v) => Math.Round(v, 2).ToString("0.##", CultureInfo.InvariantCulture);
        private static string G(double gray) => N(Math.Clamp(gray, 0, 1));

        // ===== Serialización =====
        public byte[] ToBytes(string title) {
            var objects = new List<byte[]>();
            int Add(string body) { objects.Add(Encoding.ASCII.GetBytes(body)); return objects.Count; }
            int AddStream(byte[] data, string dict) {
                var head = Encoding.ASCII.GetBytes($"<< {dict} /Length {data.Length} >>\nstream\n");
                var tail = Encoding.ASCII.GetBytes("\nendstream");
                objects.Add([.. head, .. data, .. tail]);
                return objects.Count;
            }

            var catalog = Add("");          // 1, se rellena al final
            var pagesId = Add("");          // 2
            var font1 = Add("<< /Type /Font /Subtype /Type1 /BaseFont /Helvetica /Encoding /WinAnsiEncoding >>");
            var font2 = Add("<< /Type /Font /Subtype /Type1 /BaseFont /Helvetica-Bold /Encoding /WinAnsiEncoding >>");
            var info = Add($"<< /Title ({Escape(title)}) /Producer (Zezame) /CreationDate (D:{DateTime.UtcNow:yyyyMMddHHmmss}Z) >>");

            var pageIds = new List<int>();
            foreach (var page in _pages) {
                var content = AddStream(Deflate(Encoding.ASCII.GetBytes(page.ToString())), "/Filter /FlateDecode");
                pageIds.Add(Add(
                    $"<< /Type /Page /Parent {pagesId} 0 R /MediaBox [0 0 {N(PageWidth)} {N(PageHeight)}] " +
                    $"/Resources << /Font << /F1 {font1} 0 R /F2 {font2} 0 R >> >> /Contents {content} 0 R >>"));
            }
            objects[catalog - 1] = Encoding.ASCII.GetBytes($"<< /Type /Catalog /Pages {pagesId} 0 R >>");
            objects[pagesId - 1] = Encoding.ASCII.GetBytes(
                $"<< /Type /Pages /Kids [{string.Join(' ', pageIds.Select(id => $"{id} 0 R"))}] /Count {pageIds.Count} >>");

            using var ms = new MemoryStream();
            void W(string s) { var b = Encoding.ASCII.GetBytes(s); ms.Write(b); }
            W("%PDF-1.4\n");
            ms.Write([(byte)'%', 0xE2, 0xE3, 0xCF, 0xD3, (byte)'\n']); // marca binaria
            var offsets = new long[objects.Count];
            for (var i = 0; i < objects.Count; i++) {
                offsets[i] = ms.Position;
                W($"{i + 1} 0 obj\n");
                ms.Write(objects[i]);
                W("\nendobj\n");
            }
            var xref = ms.Position;
            W($"xref\n0 {objects.Count + 1}\n0000000000 65535 f \n");
            foreach (var o in offsets) W($"{o:D10} 00000 n \n");
            W($"trailer\n<< /Size {objects.Count + 1} /Root {catalog} 0 R /Info {info} 0 R >>\nstartxref\n{xref}\n%%EOF\n");
            return ms.ToArray();
        }

        private static byte[] Deflate(byte[] data) {
            using var ms = new MemoryStream();
            using (var z = new ZLibStream(ms, CompressionLevel.Optimal, leaveOpen: true)) z.Write(data);
            return ms.ToArray();
        }
    }
}

using System.Globalization;
using System.IO.Compression;
using System.Security;
using System.Text;

namespace Zezame.Api.Services.Export {
    /// <summary>Estilo de una celda (índice en styles.xml).</summary>
    public enum XlsxStyle {
        Normal = 0,
        Bold = 1,
        /// <summary>Duración en formato [h]:mm (suma horas por encima de 24).</summary>
        Duration = 2,
        Date = 3,
        Time = 4,
        BoldDuration = 5,
        Percent = 6,
        Title = 7,
    }

    /// <summary>
    /// Celda: texto (siempre como cadena en línea, que Excel nunca evalúa como fórmula, así
    /// que no hay inyección de fórmulas) o número con estilo (duraciones, fechas, horas).
    /// </summary>
    public readonly record struct XlsxCell(string? Text, double? Number, XlsxStyle Style) {
        public static XlsxCell Str(string? text, XlsxStyle style = XlsxStyle.Normal) => new(text ?? "", null, style);
        public static XlsxCell Num(double value, XlsxStyle style = XlsxStyle.Normal) => new(null, value, style);
        /// <summary>Minutos como fracción de día, que es como Excel guarda las duraciones.</summary>
        public static XlsxCell Minutes(int minutes, bool bold = false)
            => new(null, minutes / 1440.0, bold ? XlsxStyle.BoldDuration : XlsxStyle.Duration);
        public static XlsxCell Day(DateOnly date) => new(null, date.ToDateTime(TimeOnly.MinValue).ToOADate(), XlsxStyle.Date);
        /// <summary>Hora del día (de un instante ya convertido a hora local).</summary>
        public static XlsxCell Clock(DateTime local) => new(null, local.TimeOfDay.TotalDays, XlsxStyle.Time);
        public static readonly XlsxCell Empty = new(null, null, XlsxStyle.Normal);
    }

    public sealed class XlsxSheet(string name) {
        public string Name { get; } = name.Length > 31 ? name[..31] : name;
        public List<double> ColumnWidths { get; } = [];
        public List<IReadOnlyList<XlsxCell>> Rows { get; } = [];
        /// <summary>Fila (1-based) a partir de la cual se fija la cabecera; 0 = ninguna.</summary>
        public int FreezeBelowRow { get; set; }

        public XlsxSheet Row(params XlsxCell[] cells) {
            Rows.Add(cells);
            return this;
        }
    }

    /// <summary>
    /// Escritor mínimo de libros .xlsx (Office Open XML) sin dependencias: solo lo que necesitan
    /// los informes (varias hojas, anchos de columna, negrita y formatos de fecha/hora/duración).
    /// </summary>
    public static class XlsxWriter {
        public const string ContentType = "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet";

        public static byte[] Write(IReadOnlyList<XlsxSheet> sheets) {
            using var ms = new MemoryStream();
            using (var zip = new ZipArchive(ms, ZipArchiveMode.Create, leaveOpen: true)) {
                Add(zip, "[Content_Types].xml", ContentTypes(sheets.Count));
                Add(zip, "_rels/.rels",
                    """<?xml version="1.0" encoding="UTF-8" standalone="yes"?><Relationships xmlns="http://schemas.openxmlformats.org/package/2006/relationships"><Relationship Id="rId1" Type="http://schemas.openxmlformats.org/officeDocument/2006/relationships/officeDocument" Target="xl/workbook.xml"/></Relationships>""");
                Add(zip, "xl/workbook.xml", Workbook(sheets));
                Add(zip, "xl/_rels/workbook.xml.rels", WorkbookRels(sheets.Count));
                Add(zip, "xl/styles.xml", Styles);
                for (var i = 0; i < sheets.Count; i++)
                    Add(zip, $"xl/worksheets/sheet{i + 1}.xml", Sheet(sheets[i]));
            }
            return ms.ToArray();
        }

        private static void Add(ZipArchive zip, string path, string content) {
            var entry = zip.CreateEntry(path, CompressionLevel.Optimal);
            using var w = new StreamWriter(entry.Open(), new UTF8Encoding(false));
            w.Write(content);
        }

        private static string ContentTypes(int count) {
            var sb = new StringBuilder("""<?xml version="1.0" encoding="UTF-8" standalone="yes"?><Types xmlns="http://schemas.openxmlformats.org/package/2006/content-types"><Default Extension="rels" ContentType="application/vnd.openxmlformats-package.relationships+xml"/><Default Extension="xml" ContentType="application/xml"/><Override PartName="/xl/workbook.xml" ContentType="application/vnd.openxmlformats-officedocument.spreadsheetml.sheet.main+xml"/><Override PartName="/xl/styles.xml" ContentType="application/vnd.openxmlformats-officedocument.spreadsheetml.styles+xml"/>""");
            for (var i = 1; i <= count; i++)
                sb.Append($"""<Override PartName="/xl/worksheets/sheet{i}.xml" ContentType="application/vnd.openxmlformats-officedocument.spreadsheetml.worksheet+xml"/>""");
            return sb.Append("</Types>").ToString();
        }

        private static string Workbook(IReadOnlyList<XlsxSheet> sheets) {
            var sb = new StringBuilder("""<?xml version="1.0" encoding="UTF-8" standalone="yes"?><workbook xmlns="http://schemas.openxmlformats.org/spreadsheetml/2006/main" xmlns:r="http://schemas.openxmlformats.org/officeDocument/2006/relationships"><sheets>""");
            for (var i = 0; i < sheets.Count; i++)
                sb.Append($"""<sheet name="{Esc(sheets[i].Name)}" sheetId="{i + 1}" r:id="rId{i + 1}"/>""");
            return sb.Append("</sheets></workbook>").ToString();
        }

        private static string WorkbookRels(int count) {
            var sb = new StringBuilder("""<?xml version="1.0" encoding="UTF-8" standalone="yes"?><Relationships xmlns="http://schemas.openxmlformats.org/package/2006/relationships">""");
            for (var i = 1; i <= count; i++)
                sb.Append($"""<Relationship Id="rId{i}" Type="http://schemas.openxmlformats.org/officeDocument/2006/relationships/worksheet" Target="worksheets/sheet{i}.xml"/>""");
            sb.Append($"""<Relationship Id="rId{count + 1}" Type="http://schemas.openxmlformats.org/officeDocument/2006/relationships/styles" Target="styles.xml"/>""");
            return sb.Append("</Relationships>").ToString();
        }

        // Los índices de cellXfs coinciden con XlsxStyle.
        private const string Styles = """<?xml version="1.0" encoding="UTF-8" standalone="yes"?><styleSheet xmlns="http://schemas.openxmlformats.org/spreadsheetml/2006/main"><numFmts count="3"><numFmt numFmtId="164" formatCode="[h]:mm"/><numFmt numFmtId="165" formatCode="dd/mm/yyyy"/><numFmt numFmtId="166" formatCode="hh:mm"/></numFmts><fonts count="3"><font><sz val="11"/><name val="Calibri"/></font><font><b/><sz val="11"/><name val="Calibri"/></font><font><b/><sz val="14"/><name val="Calibri"/></font></fonts><fills count="2"><fill><patternFill patternType="none"/></fill><fill><patternFill patternType="gray125"/></fill></fills><borders count="1"><border><left/><right/><top/><bottom/><diagonal/></border></borders><cellStyleXfs count="1"><xf numFmtId="0" fontId="0" fillId="0" borderId="0"/></cellStyleXfs><cellXfs count="8"><xf numFmtId="0" fontId="0" fillId="0" borderId="0" xfId="0"/><xf numFmtId="0" fontId="1" fillId="0" borderId="0" xfId="0" applyFont="1"/><xf numFmtId="164" fontId="0" fillId="0" borderId="0" xfId="0" applyNumberFormat="1"/><xf numFmtId="165" fontId="0" fillId="0" borderId="0" xfId="0" applyNumberFormat="1"/><xf numFmtId="166" fontId="0" fillId="0" borderId="0" xfId="0" applyNumberFormat="1"/><xf numFmtId="164" fontId="1" fillId="0" borderId="0" xfId="0" applyNumberFormat="1" applyFont="1"/><xf numFmtId="9" fontId="0" fillId="0" borderId="0" xfId="0" applyNumberFormat="1"/><xf numFmtId="0" fontId="2" fillId="0" borderId="0" xfId="0" applyFont="1"/></cellXfs><cellStyles count="1"><cellStyle name="Normal" xfId="0" builtinId="0"/></cellStyles></styleSheet>""";

        private static string Sheet(XlsxSheet sheet) {
            var sb = new StringBuilder("""<?xml version="1.0" encoding="UTF-8" standalone="yes"?><worksheet xmlns="http://schemas.openxmlformats.org/spreadsheetml/2006/main">""");
            if (sheet.FreezeBelowRow > 0)
                sb.Append($"""<sheetViews><sheetView workbookViewId="0"><pane ySplit="{sheet.FreezeBelowRow}" topLeftCell="A{sheet.FreezeBelowRow + 1}" activePane="bottomLeft" state="frozen"/></sheetView></sheetViews>""");
            if (sheet.ColumnWidths.Count > 0) {
                sb.Append("<cols>");
                for (var i = 0; i < sheet.ColumnWidths.Count; i++)
                    sb.Append($"""<col min="{i + 1}" max="{i + 1}" width="{sheet.ColumnWidths[i].ToString(CultureInfo.InvariantCulture)}" customWidth="1"/>""");
                sb.Append("</cols>");
            }
            sb.Append("<sheetData>");
            for (var r = 0; r < sheet.Rows.Count; r++) {
                sb.Append($"""<row r="{r + 1}">""");
                var row = sheet.Rows[r];
                for (var c = 0; c < row.Count; c++) {
                    var cell = row[c];
                    if (cell.Text is null && cell.Number is null) continue;
                    var reference = Column(c) + (r + 1);
                    var style = cell.Style == XlsxStyle.Normal ? "" : $" s=\"{(int)cell.Style}\"";
                    if (cell.Number is { } n)
                        sb.Append($"""<c r="{reference}"{style}><v>{n.ToString("R", CultureInfo.InvariantCulture)}</v></c>""");
                    else
                        sb.Append($"""<c r="{reference}"{style} t="inlineStr"><is><t xml:space="preserve">{Esc(cell.Text!)}</t></is></c>""");
                }
                sb.Append("</row>");
            }
            return sb.Append("</sheetData></worksheet>").ToString();
        }

        /// <summary>0 → A, 25 → Z, 26 → AA.</summary>
        public static string Column(int index) {
            var s = "";
            for (var i = index + 1; i > 0; i = (i - 1) / 26) s = (char)('A' + (i - 1) % 26) + s;
            return s;
        }

        // Escapa XML y quita caracteres de control no válidos en XML 1.0.
        private static string Esc(string value) {
            var clean = new StringBuilder(value.Length);
            foreach (var ch in value)
                if (ch is '\t' or '\n' or '\r' || ch >= ' ') clean.Append(ch);
            return SecurityElement.Escape(clean.ToString()) ?? "";
        }
    }
}

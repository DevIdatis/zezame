using System.Globalization;
using Zezame.Api.Models.DTOs;

namespace Zezame.Api.Services.Export {
    /// <summary>
    /// PDF del informe por persona y rango, pensado como registro de jornada archivable:
    /// cabecera con organización y periodo, resumen, detalle diario (entrada, salida, pausas
    /// y trabajo en H:MM), reparto por proyecto, espacio de firma y pie con paginación.
    /// </summary>
    public static class RangeReportPdf {
        private const double Margin = 42;
        private const double Right = PdfWriter.PageWidth - Margin;
        private const double ContentWidth = Right - Margin;
        private const double Bottom = PdfWriter.PageHeight - 60; // deja sitio al pie
        private const double RowHeight = 17;
        private static readonly CultureInfo Es = CultureInfo.GetCultureInfo("es-ES");

        /// <summary>Duración en H:MM (las horas pueden pasar de 24): 1470 → «24:30».</summary>
        public static string Hm(int minutes) => $"{minutes / 60}:{minutes % 60:00}";

        public static byte[] Build(RangeReportDto r, string organizationName, DateTime? generatedUtc = null) {
            var tz = TimeZones.TryResolve(r.TimeZone) ?? TimeZoneInfo.Utc;
            DateTime Local(DateTime utc) => TimeZoneInfo.ConvertTimeFromUtc(DateTime.SpecifyKind(utc, DateTimeKind.Utc), tz);
            string Clock(DateTime? utc) => utc is { } u ? Local(u).ToString("HH:mm", Es) : "—";
            var generated = Local(generatedUtc ?? DateTime.UtcNow);

            var pdf = new PdfWriter();
            var y = Margin;

            // ----- Cabecera -----
            pdf.Text(Margin, y, PdfWriter.Fit(organizationName, ContentWidth * 0.6, 10, bold: true), 10, bold: true, gray: 0.35);
            pdf.Text(Right, y, "Zezame", 10, bold: true, align: PdfAlign.Right, gray: 0.35);
            y += 22;
            pdf.Text(Margin, y, "Registro de jornada", 20, bold: true);
            y += 30;
            pdf.Line(Margin, y, Right, y, 1, 0.2);
            y += 10;

            void Field(double x, string label, string value) {
                pdf.Text(x, y, label, 8, gray: 0.4);
                pdf.Text(x, y + 11, PdfWriter.Fit(value, ContentWidth / 2 - 10, 11, bold: true), 11, bold: true);
            }
            Field(Margin, "PERSONA", r.FullName);
            Field(Margin + ContentWidth / 2, "PERIODO", $"{r.From.ToString("dd/MM/yyyy", Es)} – {r.To.ToString("dd/MM/yyyy", Es)}");
            y += 32;
            Field(Margin, "ZONA HORARIA", r.TimeZone);
            Field(Margin + ContentWidth / 2, "GENERADO", generated.ToString("dd/MM/yyyy HH:mm", Es));
            y += 38;

            // ----- Resumen -----
            var boxes = new (string Label, string Value)[] {
                ("Horas trabajadas", Hm(r.WorkMinutes)),
                ("Días trabajados", r.DaysWorked.ToString(Es)),
                ("Media por día trabajado", Hm(r.AvgDailyMinutes)),
                ("Pausas (no cuentan)", Hm(r.BreakMinutes)),
            };
            const double gap = 8;
            var boxWidth = (ContentWidth - gap * (boxes.Length - 1)) / boxes.Length;
            for (var i = 0; i < boxes.Length; i++) {
                var x = Margin + i * (boxWidth + gap);
                pdf.FillRect(x, y, boxWidth, 46, 0.95);
                pdf.Text(x + 8, y + 8, boxes[i].Label, 8, gray: 0.4);
                pdf.Text(x + 8, y + 22, boxes[i].Value, 15, bold: true);
            }
            y += 56;

            // Objetivo según la jornada y diferencia (horas extra / déficit).
            pdf.Text(Margin, y, $"{RangeReportExcel.TargetLabel(r)}: {Hm(r.TargetMinutes)}", 9.5, gray: 0.25);
            pdf.Text(Margin + ContentWidth / 2, y,
                $"Diferencia: {RangeReportExcel.Signed(r.BalanceMinutes)} ({RangeReportExcel.BalanceWord(r.BalanceMinutes)})", 9.5, bold: true,
                gray: r.BalanceMinutes < 0 ? 0.15 : 0.25);
            pdf.Text(Margin, y + 13, $"Jornada semanal: {Hm(r.WeeklyTargetMinutes)}", 8.5, gray: 0.45);
            y += 40;

            // ----- Detalle por día -----
            // Columnas: fecha, día, entrada, salida, pausas, trabajo (las numéricas alineadas a la derecha).
            var cols = new (string Title, double X, PdfAlign Align)[] {
                ("Fecha", Margin + 6, PdfAlign.Left),
                ("Día", Margin + 84, PdfAlign.Left),
                ("Entrada", Margin + 205, PdfAlign.Right),
                ("Salida", Margin + 265, PdfAlign.Right),
                ("Pausas", Margin + 330, PdfAlign.Right),
                ("Objetivo", Margin + 410, PdfAlign.Right),
                ("Trabajo", Right - 6, PdfAlign.Right),
            };

            void NewPage() {
                pdf.AddPage();
                y = Margin;
            }
            void TableHeader(string title) {
                pdf.Text(Margin, y, title, 12, bold: true);
                y += 20;
                pdf.FillRect(Margin, y, ContentWidth, RowHeight, 0.9);
                foreach (var c in cols) pdf.Text(c.X, y + 4.5, c.Title, 9, bold: true, align: c.Align);
                y += RowHeight;
            }

            TableHeader("Detalle por día");
            if (r.Days.Count == 0) {
                pdf.Text(Margin + 6, y + 5, "No hay registros en este periodo.", 9, gray: 0.4);
                y += RowHeight;
            }
            for (var i = 0; i < r.Days.Count; i++) {
                if (y + RowHeight > Bottom) {
                    NewPage();
                    TableHeader("Detalle por día (continuación)");
                }
                var d = r.Days[i];
                if (i % 2 == 1) pdf.FillRect(Margin, y, ContentWidth, RowHeight, 0.975);
                string[] values = [
                    d.Date.ToString("dd/MM/yyyy", Es), Es.DateTimeFormat.GetDayName(d.Date.DayOfWeek),
                    Clock(d.FirstStart), Clock(d.LastEnd), Hm(d.BreakMinutes), Hm(d.TargetMinutes), Hm(d.WorkMinutes),
                ];
                for (var c = 0; c < cols.Length; c++) pdf.Text(cols[c].X, y + 4.5, values[c], 9, align: cols[c].Align);
                y += RowHeight;
            }
            if (y + RowHeight + 4 > Bottom) NewPage();
            pdf.Line(Margin, y, Right, y, 0.8, 0.3);
            pdf.Text(cols[0].X, y + 5, "Total", 9.5, bold: true);
            pdf.Text(cols[4].X, y + 5, Hm(r.BreakMinutes), 9.5, bold: true, align: PdfAlign.Right);
            pdf.Text(cols[6].X, y + 5, Hm(r.WorkMinutes), 9.5, bold: true, align: PdfAlign.Right);
            y += RowHeight + 20;

            // ----- Por proyecto -----
            if (r.Projects.Count > 0) {
                if (y + 20 + RowHeight * 2 > Bottom) NewPage();
                pdf.Text(Margin, y, "Horas por proyecto", 12, bold: true);
                y += 20;
                pdf.FillRect(Margin, y, ContentWidth, RowHeight, 0.9);
                pdf.Text(Margin + 6, y + 4.5, "Proyecto", 9, bold: true);
                pdf.Text(Right - 70, y + 4.5, "Horas", 9, bold: true, align: PdfAlign.Right);
                pdf.Text(Right - 6, y + 4.5, "%", 9, bold: true, align: PdfAlign.Right);
                y += RowHeight;
                foreach (var p in r.Projects) {
                    if (y + RowHeight > Bottom) NewPage();
                    pdf.Text(Margin + 6, y + 4.5, PdfWriter.Fit(p.Name, ContentWidth - 110, 9), 9);
                    pdf.Text(Right - 70, y + 4.5, Hm(p.Minutes), 9, align: PdfAlign.Right);
                    pdf.Text(Right - 6, y + 4.5, $"{p.Percentage.ToString("0.#", Es)} %", 9, align: PdfAlign.Right);
                    y += RowHeight;
                }
                y += 20;
            }

            // ----- Firmas -----
            const double signHeight = 92;
            if (y + 24 + signHeight > Bottom) NewPage();
            pdf.Text(Margin, y, "Conformidad", 12, bold: true);
            y += 20;
            var signWidth = (ContentWidth - 20) / 2;
            foreach (var (x, label) in new[] { (Margin, "Firma de la persona trabajadora"), (Margin + signWidth + 20, "Firma y sello de la empresa") }) {
                pdf.StrokeRect(x, y, signWidth, signHeight);
                pdf.Text(x + 8, y + 8, label, 8.5, gray: 0.35);
                pdf.Text(x + 8, y + signHeight - 18, "Fecha:", 8.5, gray: 0.35);
            }

            // ----- Pie en todas las páginas -----
            for (var page = 1; page <= pdf.PageCount; page++) {
                pdf.SelectPage(page);
                var footerY = PdfWriter.PageHeight - 40;
                pdf.Line(Margin, footerY - 6, Right, footerY - 6, 0.4, 0.8);
                pdf.Text(Margin, footerY, PdfWriter.Fit($"{r.FullName} · {r.From:dd/MM/yyyy} – {r.To:dd/MM/yyyy}", ContentWidth - 90, 7.5), 7.5, gray: 0.45);
                pdf.Text(Right, footerY, $"Página {page} de {pdf.PageCount}", 7.5, align: PdfAlign.Right, gray: 0.45);
            }

            return pdf.ToBytes($"Registro de jornada · {r.FullName}");
        }

        public static string FileName(RangeReportDto r) => Path.ChangeExtension(RangeReportExcel.FileName(r), ".pdf");
    }
}

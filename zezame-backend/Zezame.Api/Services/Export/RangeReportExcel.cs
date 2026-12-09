using System.Globalization;
using System.Text;
using Zezame.Api.Models.DTOs;

namespace Zezame.Api.Services.Export {
    /// <summary>
    /// Excel del informe por persona y rango: «Resumen» (totales y reparto por proyecto),
    /// «Por día» (entrada, salida, trabajo y pausas) y «Registros». Duraciones en [h]:mm,
    /// fechas y horas como valores reales de Excel en la zona horaria del informe.
    /// </summary>
    public static class RangeReportExcel {
        private static readonly CultureInfo Es = CultureInfo.GetCultureInfo("es-ES");

        public static byte[] Build(RangeReportDto r) {
            var tz = TimeZones.TryResolve(r.TimeZone) ?? TimeZoneInfo.Utc;
            DateTime Local(DateTime utc) => TimeZoneInfo.ConvertTimeFromUtc(DateTime.SpecifyKind(utc, DateTimeKind.Utc), tz);
            XlsxCell ClockOrEmpty(DateTime? utc) => utc is { } u ? XlsxCell.Clock(Local(u)) : XlsxCell.Empty;

            // ----- Resumen -----
            var summary = new XlsxSheet("Resumen");
            summary.ColumnWidths.AddRange([28, 16, 12]);
            summary.Row(XlsxCell.Str("Informe de horas", XlsxStyle.Title));
            summary.Row();
            summary.Row(XlsxCell.Str("Persona", XlsxStyle.Bold), XlsxCell.Str(r.FullName));
            summary.Row(XlsxCell.Str("Desde", XlsxStyle.Bold), XlsxCell.Day(r.From));
            summary.Row(XlsxCell.Str("Hasta", XlsxStyle.Bold), XlsxCell.Day(r.To));
            summary.Row(XlsxCell.Str("Zona horaria", XlsxStyle.Bold), XlsxCell.Str(r.TimeZone));
            summary.Row();
            summary.Row(XlsxCell.Str("Horas trabajadas", XlsxStyle.Bold), XlsxCell.Minutes(r.WorkMinutes, bold: true));
            summary.Row(XlsxCell.Str("Pausas (no cuentan)", XlsxStyle.Bold), XlsxCell.Minutes(r.BreakMinutes));
            summary.Row(XlsxCell.Str("Días trabajados", XlsxStyle.Bold), XlsxCell.Num(r.DaysWorked));
            summary.Row(XlsxCell.Str("Media por día trabajado", XlsxStyle.Bold), XlsxCell.Minutes(r.AvgDailyMinutes));
            summary.Row(XlsxCell.Str(TargetLabel(r), XlsxStyle.Bold), XlsxCell.Minutes(r.TargetMinutes));
            // Texto con signo: Excel no muestra duraciones negativas («#####»).
            summary.Row(XlsxCell.Str("Diferencia con el objetivo", XlsxStyle.Bold), XlsxCell.Str(Signed(r.BalanceMinutes)),
                XlsxCell.Str(BalanceWord(r.BalanceMinutes)));
            summary.Row(XlsxCell.Str("Jornada semanal", XlsxStyle.Bold), XlsxCell.Minutes(r.WeeklyTargetMinutes));
            summary.Row();
            summary.Row(XlsxCell.Str("Proyecto", XlsxStyle.Bold), XlsxCell.Str("Horas", XlsxStyle.Bold), XlsxCell.Str("%", XlsxStyle.Bold));
            foreach (var p in r.Projects)
                summary.Row(XlsxCell.Str(p.Name), XlsxCell.Minutes(p.Minutes), XlsxCell.Num(p.Percentage / 100.0, XlsxStyle.Percent));

            // ----- Por día -----
            var days = new XlsxSheet("Por día") { FreezeBelowRow = 1 };
            days.ColumnWidths.AddRange([12, 12, 10, 10, 12, 12, 12]);
            days.Row(
                XlsxCell.Str("Fecha", XlsxStyle.Bold), XlsxCell.Str("Día", XlsxStyle.Bold),
                XlsxCell.Str("Entrada", XlsxStyle.Bold), XlsxCell.Str("Salida", XlsxStyle.Bold),
                XlsxCell.Str("Trabajo", XlsxStyle.Bold), XlsxCell.Str("Pausas", XlsxStyle.Bold), XlsxCell.Str("Objetivo", XlsxStyle.Bold));
            foreach (var d in r.Days)
                days.Row(
                    XlsxCell.Day(d.Date), XlsxCell.Str(Es.DateTimeFormat.GetDayName(d.Date.DayOfWeek)),
                    ClockOrEmpty(d.FirstStart), ClockOrEmpty(d.LastEnd),
                    XlsxCell.Minutes(d.WorkMinutes), XlsxCell.Minutes(d.BreakMinutes), XlsxCell.Minutes(d.TargetMinutes));
            days.Row(
                XlsxCell.Str("Total", XlsxStyle.Bold), XlsxCell.Empty, XlsxCell.Empty, XlsxCell.Empty,
                XlsxCell.Minutes(r.WorkMinutes, bold: true), XlsxCell.Minutes(r.BreakMinutes, bold: true));

            // ----- Registros -----
            var entries = new XlsxSheet("Registros") { FreezeBelowRow = 1 };
            entries.ColumnWidths.AddRange([12, 10, 10, 11, 9, 26, 22, 40]);
            entries.Row(
                XlsxCell.Str("Fecha", XlsxStyle.Bold), XlsxCell.Str("Inicio", XlsxStyle.Bold), XlsxCell.Str("Fin", XlsxStyle.Bold),
                XlsxCell.Str("Duración", XlsxStyle.Bold), XlsxCell.Str("Tipo", XlsxStyle.Bold), XlsxCell.Str("Proyecto", XlsxStyle.Bold),
                XlsxCell.Str("Tarea", XlsxStyle.Bold), XlsxCell.Str("Descripción", XlsxStyle.Bold));
            foreach (var e in r.Entries)
                entries.Row(
                    XlsxCell.Day(e.Date), XlsxCell.Clock(Local(e.StartTime)), ClockOrEmpty(e.EndTime),
                    XlsxCell.Minutes(e.Minutes), XlsxCell.Str(e.Type == "Work" ? "Trabajo" : "Pausa"),
                    XlsxCell.Str(e.ProjectName ?? ""), XlsxCell.Str(e.ActivityName ?? ""), XlsxCell.Str(e.Description ?? ""));

            return XlsxWriter.Write([summary, days, entries]);
        }

        /// <summary>Duración con signo: «+2:30», «-15:30», «0:00».</summary>
        public static string Signed(int minutes) {
            var abs = Math.Abs(minutes);
            var hm = $"{abs / 60}:{abs % 60:00}";
            return minutes > 0 ? "+" + hm : minutes < 0 ? "-" + hm : hm;
        }

        public static string BalanceWord(int minutes) => minutes > 0 ? "horas extra" : minutes < 0 ? "déficit" : "en objetivo";

        /// <summary>«Objetivo según jornada» o «… (hasta el 09/12/2026)» si el rango llega al futuro.</summary>
        public static string TargetLabel(RangeReportDto r) => r.TargetUntil is { } until && until < r.To
            ? $"Objetivo (hasta el {until:dd/MM/yyyy})"
            : r.TargetUntil is null ? "Objetivo (periodo futuro)" : "Objetivo según jornada";

        /// <summary>«zezame-horas-lucia-penalver-2026-12-01_2026-12-31.xlsx» (solo ASCII).</summary>
        public static string FileName(RangeReportDto r) {
            var slug = new StringBuilder();
            foreach (var ch in r.FullName.Normalize(NormalizationForm.FormD)) {
                if (CharUnicodeInfo.GetUnicodeCategory(ch) == UnicodeCategory.NonSpacingMark) continue;
                slug.Append(char.IsAsciiLetterOrDigit(ch) ? char.ToLowerInvariant(ch) : '-');
            }
            var name = string.Join('-', slug.ToString().Split('-', StringSplitOptions.RemoveEmptyEntries));
            return $"zezame-horas-{(name.Length > 0 ? name : "informe")}-{r.From:yyyy-MM-dd}_{r.To:yyyy-MM-dd}.xlsx";
        }
    }
}

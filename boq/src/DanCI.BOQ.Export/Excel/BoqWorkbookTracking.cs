using System.Linq;
using ClosedXML.Excel;
using DanCI.BOQ.Core.Planning;

namespace DanCI.BOQ.Export.Excel
{
    /// <summary>Feuille « Suivi de chantier » : valeur planifiee / acquise par niveau, lot et tache a la date d'etat.</summary>
    public static partial class BoqWorkbookWriter
    {
        public const string TrackingSheetName = "Suivi de chantier";

        private static void TrackingSheet(IXLWorksheet ws, ExportContext ctx)
        {
            TrackingReport r = ctx.Tracking;
            string cur = ctx.Boq.Currency.ToString();
            int[] widths = { 46, 15, 10, 10, 15, 15, 15, 8, 15, 8, 34 };
            for (int c = 0; c < widths.Length; c++) ws.Column(c + 1).Width = widths[c];
            ws.Range(1, 1, 1, 11).Merge().Value = "SUIVI DE CHANTIER — " + ctx.ProjectTitle;
            ws.Cell(1, 1).Style.Font.SetFontName("Segoe UI Light").Font.SetFontSize(18).Font.SetFontColor(Blue); ws.Row(1).Height = 30;
            ws.Range(2, 1, 2, 11).Merge().Value = "Date d'état : " + r.StatusDate.ToString("dd/MM/yyyy") + "   ·   " + r.MarkedElements + " élément(s) relevé(s) sur la maquette   ·   montants HT en " + cur +
                                                  ".   " + string.Join(" ", r.Notes);
            ws.Range(2, 1, 2, 11).Style.Font.SetItalic().Font.SetFontColor(XLColor.Gray).Alignment.SetWrapText();
            ws.Row(2).Height = 44;

            // Indicateurs du projet.
            TrackingRow p = r.Project;
            var kpi = new (string Label, XLCellValue Value, string Format)[]
            {
                ("Budget (BAC)", p.Budget, MoneyFormat), ("Valeur planifiée (PV)", p.Planned, MoneyFormat), ("Valeur acquise (EV)", p.Earned, MoneyFormat),
                ("Écart de délai (EV − PV)", p.ScheduleVariance, MoneyFormat), ("SPI (EV / PV)", p.Spi.HasValue ? p.Spi.Value : (XLCellValue)"—", "0.00"),
                ("Dépenses réelles (AC)", p.Actual.HasValue ? p.Actual.Value : (XLCellValue)"non saisies", MoneyFormat),
                ("CPI (EV / AC)", p.Cpi.HasValue ? p.Cpi.Value : (XLCellValue)"—", "0.00"),
                ("Estimation à l'achèvement (EAC)", r.EstimateAtCompletion.HasValue ? r.EstimateAtCompletion.Value : (XLCellValue)"—", MoneyFormat),
                ("Fin prévisionnelle", r.ForecastFinish.HasValue ? r.ForecastFinish.Value : (XLCellValue)"—", "dd/mm/yyyy")
            };
            int row = 4;
            foreach (var (label, value, format) in kpi)
            {
                ws.Cell(row, 1).Value = label;
                ws.Cell(row, 1).Style.Font.SetFontColor(XLColor.FromHtml("#6B7A90"));
                ws.Cell(row, 2).Value = value;
                ws.Cell(row, 2).Style.Font.SetBold().Font.SetFontColor(Blue).NumberFormat.Format = format;
                row++;
            }
            row++;

            string[] head = { "Désignation", "Budget", "Prévu %", "Réel %", "Valeur planifiée", "Valeur acquise", "Écart (EV − PV)", "SPI", "Dépenses réelles", "CPI", "Éléments (réalisés · en cours · en retard / total)" };
            void Section(string title, System.Collections.Generic.IEnumerable<TrackingRow> rows)
            {
                ws.Range(row, 1, row, 11).Merge().Value = title;
                ws.Range(row, 1, row, 11).Style.Font.SetBold().Font.SetFontColor(XLColor.White).Fill.SetBackgroundColor(XLColor.FromHtml("#13294B"));
                row++;
                for (int c = 0; c < head.Length; c++) ws.Cell(row, c + 1).Value = head[c];
                ws.Range(row, 1, row, 11).Style.Font.SetBold().Fill.SetBackgroundColor(XLColor.FromHtml("#DCE5F2")).Alignment.SetWrapText();
                row++;
                foreach (TrackingRow t in rows)
                {
                    ws.Cell(row, 1).Value = t.Label;
                    ws.Cell(row, 2).Value = t.Budget;
                    ws.Cell(row, 3).Value = t.PlannedPercent / 100.0;
                    ws.Cell(row, 4).Value = t.ActualPercent / 100.0;
                    ws.Cell(row, 5).Value = t.Planned;
                    ws.Cell(row, 6).Value = t.Earned;
                    ws.Cell(row, 7).FormulaA1 = "F" + row + "-E" + row;
                    if (t.Planned > 0) ws.Cell(row, 8).FormulaA1 = "IF(E" + row + ">0,F" + row + "/E" + row + ",\"\")";
                    if (t.Actual.HasValue)
                    {
                        ws.Cell(row, 9).Value = t.Actual.Value;
                        ws.Cell(row, 10).FormulaA1 = "IF(I" + row + ">0,F" + row + "/I" + row + ",\"\")";
                    }
                    ws.Cell(row, 11).Value = t.ElementsDone + " · " + t.ElementsInProgress + " · " + t.ElementsLate + " / " + t.Elements;
                    ws.Range(row, 2, row, 2).Style.NumberFormat.Format = MoneyFormat;
                    ws.Range(row, 3, row, 4).Style.NumberFormat.Format = "0%";
                    ws.Range(row, 5, row, 7).Style.NumberFormat.Format = MoneyFormat;
                    ws.Cell(row, 8).Style.NumberFormat.Format = "0.00";
                    ws.Cell(row, 9).Style.NumberFormat.Format = MoneyFormat;
                    ws.Cell(row, 10).Style.NumberFormat.Format = "0.00";
                    if (t.ScheduleVariance < -0.5m) ws.Cell(row, 7).Style.Font.SetFontColor(Red);
                    ws.Range(row, 1, row, 11).Style.Border.SetBottomBorder(XLBorderStyleValues.Hair).Border.SetBottomBorderColor(XLColor.LightGray);
                    row++;
                }
                row++;
            }
            Section("PAR NIVEAU", r.Levels);
            Section("PAR LOT", r.Lots);
            Section("PAR TÂCHE", r.Tasks);
            ws.SheetView.FreezeRows(2);
        }
    }
}

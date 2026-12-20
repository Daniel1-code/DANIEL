using System;
using System.Globalization;
using System.IO;
using ClosedXML.Excel;
using DanCI.BOQ.Core.Contract;

namespace DanCI.BOQ.Export.Contract
{
    /// <summary>
    /// Tresorerie previsionnelle (0.134.0) : un classeur avec les hypotheses saisies, le tableau mois par mois
    /// (solde et tresorerie cumulee en formules) et les notes de calcul.
    /// </summary>
    public static class CashflowWorkbook
    {
        private static readonly CultureInfo Fr = CultureInfo.GetCultureInfo("fr-FR");
        private const string Blue = "#13294B";
        private const string Money = "#,##0.00;[Red]-#,##0.00";

        /// <summary>Ecrit « &lt;projet&gt;_Tresorerie.xlsx » dans le dossier donne et renvoie son chemin.</summary>
        public static string Write(string folder, CashflowExportRequest r)
        {
            if (r?.Forecast == null) throw new ArgumentNullException(nameof(r));
            Directory.CreateDirectory(folder);
            string path = Path.Combine(folder, r.FileStem + ".xlsx");
            CashflowForecastResult f = r.Forecast;
            CashflowSettings s = r.Settings ?? new CashflowSettings();
            using (var wb = new XLWorkbook())
            {
                IXLWorksheet ws = wb.AddWorksheet("Trésorerie");
                ws.Column(1).Width = 14;
                for (int c = 2; c <= 9; c++) ws.Column(c).Width = 17;
                ws.Cell(1, 1).Value = "TRÉSORERIE PRÉVISIONNELLE DU CHANTIER (HT)";
                ws.Cell(1, 1).Style.Font.SetFontSize(16).Font.SetBold().Font.SetFontColor(XLColor.FromHtml(Blue));
                ws.Cell(2, 1).Value = (r.ProjectTitle ?? string.Empty) + " — " + (f.Currency ?? string.Empty) + " — établie le " + DateTime.Today.ToString("dd/MM/yyyy", Fr);

                int row = 4;
                void Hyp(string label, object value, string note)
                {
                    ws.Cell(row, 1).Value = label;
                    ws.Range(row, 1, row, 3).Merge();
                    if (value is decimal d) { ws.Cell(row, 4).Value = d; ws.Cell(row, 4).Style.NumberFormat.Format = Money; }
                    else if (value is int n) ws.Cell(row, 4).Value = n;
                    else ws.Cell(row, 4).Value = value?.ToString() ?? "non renseigné";
                    ws.Cell(row, 5).Value = note;
                    ws.Cell(row, 5).Style.Font.SetItalic();
                    row++;
                }
                ws.Cell(3, 1).Value = "Hypothèses";
                ws.Cell(3, 1).Style.Font.SetBold();
                Hyp("Marché HT (avenants validés compris)", f.MarketHT, "devis + avenants validés");
                Hyp("Avance de démarrage", f.Advance, "clauses de l'onglet Situations");
                Hyp("Retenue de garantie totale", f.RetentionTotal, "clauses de l'onglet Situations");
                Hyp("Délai de paiement du client (jours)", s.ClientDelayDays, "saisi");
                Hyp("Coût de revient (% des travaux)", s.CostPercent.HasValue ? (object)s.CostPercent.Value : null, "saisi — vide : dépenses non calculées");
                Hyp("Délai de paiement des fournisseurs (jours)", s.SupplierDelayDays, "saisi");
                Hyp("Trésorerie au démarrage", s.StartingCash, "saisi");
                int startRow = row - 1;
                Hyp("Restitution de la retenue (mois après la fin)", s.RetentionReleaseMonths.HasValue ? (object)s.RetentionReleaseMonths.Value : null, "saisi");
                row++;

                string[] h = { "Mois", "Travaux prévus", "Situation nette émise", "Avance reçue", "Retenue restituée", "Encaissements", "Dépenses", "Solde du mois", "Trésorerie fin de mois" };
                int head = row;
                for (int i = 0; i < h.Length; i++) ws.Cell(head, i + 1).Value = h[i];
                ws.Range(head, 1, head, h.Length).Style.Font.SetBold().Font.SetFontColor(XLColor.White).Fill.SetBackgroundColor(XLColor.FromHtml(Blue));
                row++;
                int first = row;
                foreach (CashflowMonth m in f.Months)
                {
                    ws.Cell(row, 1).Value = Fr.TextInfo.ToTitleCase(m.Month.ToString("MMMM yyyy", Fr));
                    ws.Cell(row, 2).Value = m.PlannedWorks;
                    ws.Cell(row, 3).Value = m.Billed;
                    ws.Cell(row, 4).Value = m.AdvanceReceived;
                    ws.Cell(row, 5).Value = m.RetentionReleased;
                    ws.Cell(row, 6).Value = m.Received;
                    if (m.Spent.HasValue)
                    {
                        ws.Cell(row, 7).Value = m.Spent.Value;
                        ws.Cell(row, 8).FormulaA1 = "F" + row + "-G" + row;
                        ws.Cell(row, 9).FormulaA1 = (row == first ? "D" + startRow : "I" + (row - 1)) + "+H" + row;
                    }
                    else ws.Cell(row, 7).Value = "—";
                    row++;
                }
                int last = row - 1;
                if (last >= first)
                {
                    ws.Range(first, 2, last, 9).Style.NumberFormat.Format = Money;
                    ws.Cell(row, 1).Value = "TOTAL";
                    foreach (int c in new[] { 2, 3, 4, 5, 6 })
                        ws.Cell(row, c).FormulaA1 = "SUM(" + ws.Cell(first, c).Address.ToStringRelative() + ":" + ws.Cell(last, c).Address.ToStringRelative() + ")";
                    if (f.HasExpenses)
                    {
                        ws.Cell(row, 7).FormulaA1 = "SUM(G" + first + ":G" + last + ")";
                        ws.Cell(row, 8).FormulaA1 = "SUM(H" + first + ":H" + last + ")";
                        ws.Cell(row, 9).FormulaA1 = "MIN(I" + first + ":I" + last + ")";
                        ws.Cell(row + 1, 8).Value = "← trésorerie la plus basse";
                    }
                    ws.Range(row, 1, row, 9).Style.Font.SetBold();
                    ws.Range(row, 2, row, 9).Style.NumberFormat.Format = Money;
                    row += 3;
                }
                foreach (string n in f.Notes)
                {
                    ws.Cell(row, 1).Value = "• " + n;
                    ws.Cell(row, 1).Style.Font.SetItalic();
                    row++;
                }
                ws.SheetView.FreezeRows(head);
                wb.SaveAs(path);
            }
            return path;
        }
    }
}

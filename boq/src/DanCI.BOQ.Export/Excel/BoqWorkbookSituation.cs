using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using ClosedXML.Excel;
using DanCI.BOQ.Core.Model;
using DanCI.BOQ.Core.Planning;

namespace DanCI.BOQ.Export.Excel
{
    /// <summary>
    /// Feuille « Situation de travaux » : un article par ligne, avancement cumule modifiable (cellules
    /// jaunes), quantites et montants en formules, decompte complet en formules (clauses modifiables).
    /// </summary>
    public static partial class BoqWorkbookWriter
    {
        public const string SituationSheetName = "Situation de travaux";

        private static void SituationSheet(IXLWorksheet ws, ExportContext ctx)
        {
            SituationReport r = ctx.Situation;
            string cur = r.Currency;
            var blue = XLColor.FromHtml("#13294B");
            var muted = XLColor.FromHtml("#6B7A90");
            var input = XLColor.FromHtml("#FFF6D5");
            int[] widths = { 11, 46, 6, 12, 12, 15, 10, 12, 15, 15, 15 };
            for (int c = 0; c < widths.Length; c++) ws.Column(c + 1).Width = widths[c];
            ws.ShowGridLines = false;

            ws.Range(1, 1, 1, 11).Merge().Value = "SITUATION DE TRAVAUX N° " + r.Number + " — " + ctx.ProjectTitle;
            ws.Cell(1, 1).Style.Font.SetFontName("Segoe UI Light").Font.SetFontSize(18).Font.SetFontColor(blue);
            ws.Row(1).Height = 30;
            ws.Range(2, 1, 2, 11).Merge().Value = "Travaux exécutés au " + r.Date.ToString("dd/MM/yyyy") + "   ·   montants en " + cur +
                (r.IsSaved ? "   ·   situation enregistrée" : "   ·   projet de situation") +
                "   ·   Modifiez les cellules jaunes (avancement cumulé, clauses) : quantités, montants et décompte se recalculent.";
            ws.Range(2, 1, 2, 11).Style.Font.SetItalic().Font.SetFontColor(muted).Alignment.SetWrapText();
            ws.Row(2).Height = 30;

            string[] head = { "Article", "Désignation", "U", "Qté marché", "PU", "Montant marché", "Cumul %", "Qté cumulée", "Cumul HT", "Précédent", "Période" };
            int row = 4;
            for (int c = 0; c < head.Length; c++) ws.Cell(row, c + 1).Value = head[c];
            ws.Range(row, 1, row, 11).Style.Font.SetBold().Font.SetFontColor(XLColor.White).Fill.SetBackgroundColor(blue).Alignment.SetWrapText();
            int headerRow = row;
            row++;
            int first = row;
            foreach (var lot in r.Lines.GroupBy(l => l.Lot))
            {
                SituationLine f = lot.First();
                ws.Range(row, 1, row, 11).Merge().Value = "LOT " + f.Lot + " — " + f.LotDesignation;
                ws.Range(row, 1, row, 11).Style.Font.SetBold().Font.SetFontColor(blue).Fill.SetBackgroundColor(XLColor.FromHtml("#E8F1FB"));
                row++;
                int lotFirst = row;
                foreach (SituationLine l in lot)
                {
                    ws.Cell(row, 1).Value = l.Code;
                    ws.Cell(row, 2).Value = l.Designation;
                    ws.Cell(row, 3).Value = l.Unit.Symbol();
                    ws.Cell(row, 4).Value = l.Quantity;
                    if (l.UnitPrice.HasValue) ws.Cell(row, 5).Value = l.UnitPrice.Value;
                    ws.Cell(row, 6).Value = l.Amount;
                    ws.Cell(row, 7).Value = l.CumulativePercent / 100m;
                    ws.Cell(row, 7).Style.Fill.SetBackgroundColor(input).NumberFormat.Format = "0.0%";
                    if (l.IsOverridden) ws.Cell(row, 7).CreateComment().AddText("Corrigé à la main (suivi : " + l.PlannedFromTracking.ToString("0.#", CultureInfo.GetCultureInfo("fr-FR")) + " %).");
                    ws.Cell(row, 8).FormulaA1 = "ROUND(D" + row + "*G" + row + ",2)";
                    ws.Cell(row, 9).FormulaA1 = "ROUND(F" + row + "*G" + row + ",2)";
                    ws.Cell(row, 10).Value = l.PreviousAmount;
                    ws.Cell(row, 11).FormulaA1 = "I" + row + "-J" + row;
                    row++;
                }
                int lotLast = row - 1;
                ws.Cell(row, 2).Value = "Sous-total lot " + f.Lot;
                foreach (int c in new[] { 6, 9, 10, 11 })
                {
                    string col = Col(c);
                    ws.Cell(row, c).FormulaA1 = "SUBTOTAL(9," + col + lotFirst + ":" + col + lotLast + ")";
                }
                ws.Range(row, 1, row, 11).Style.Font.SetBold().Fill.SetBackgroundColor(XLColor.FromHtml("#F3F7FC"));
                row++;
            }
            int last = row - 1;
            ws.Cell(row, 2).Value = "TOTAL DES TRAVAUX HT";
            foreach (int c in new[] { 6, 9, 10, 11 })
            {
                string col = Col(c);
                ws.Cell(row, c).FormulaA1 = "SUBTOTAL(9," + col + first + ":" + col + last + ")";
            }
            ws.Range(row, 1, row, 11).Style.Font.SetBold().Font.SetFontColor(XLColor.White).Fill.SetBackgroundColor(blue);
            int total = row;
            foreach (int c in new[] { 4, 5, 6, 8, 9, 10, 11 }) ws.Range(first, c, total, c).Style.NumberFormat.Format = c == 4 || c == 8 ? "#,##0.00" : MoneyFormat;
            ws.SheetView.FreezeRows(headerRow);
            row += 2;

            // ---- Clauses (modifiables) et valeurs de la situation precedente.
            ws.Range(row, 1, row, 5).Merge().Value = "CLAUSES ET SITUATION PRÉCÉDENTE";
            ws.Range(row, 1, row, 5).Style.Font.SetBold().Font.SetFontColor(blue);
            int dec = row;
            ws.Range(row, 7, row, 11).Merge().Value = "DÉCOMPTE";
            ws.Range(row, 7, row, 11).Style.Font.SetBold().Font.SetFontColor(blue);
            row++;
            var cells = new Dictionary<string, string>();
            void Param(string key, string label, decimal value, string format, bool editable)
            {
                ws.Range(row, 1, row, 4).Merge().Value = label;
                ws.Cell(row, 5).Value = value;
                ws.Cell(row, 5).Style.NumberFormat.Format = format;
                if (editable) ws.Cell(row, 5).Style.Fill.SetBackgroundColor(input);
                cells[key] = "$E$" + row;
                row++;
            }
            Param("market", "Marché HT (majorations comprises)", r.MarketHT, MoneyFormat, false);
            Param("factor", "Coefficient des majorations (total HT / travaux HT)", r.MarkupFactor, "0.0000", false);
            Param("vat", "TVA (%)", r.VatPercent, "0.00", false);
            Param("rg", "Retenue de garantie (%)", r.Settings.RetentionPercent, "0.00", true);
            Param("adv", "Avance de démarrage (% du marché HT)", r.Settings.AdvancePercent, "0.00", true);
            Param("start", "Remboursement de l'avance : début (% d'exécution)", r.Settings.AdvanceRepayStart, "0.00", true);
            Param("end", "Remboursement de l'avance : fin (% d'exécution)", r.Settings.AdvanceRepayEnd, "0.00", true);
            Param("k", "Coefficient de révision de la période (1 = aucune)", r.RevisionCoefficient, "0.0000", true);
            Param("pen", "Pénalités de la période (HT)", r.PenaltiesPeriod, MoneyFormat, true);
            Param("pcum", "Situation précédente : cumul HT", r.PreviousCumulativeHT, MoneyFormat, false);
            Param("prev", "Situation précédente : révision cumulée", r.RevisionCumulative - r.RevisionPeriod, MoneyFormat, false);
            Param("ppen", "Situation précédente : pénalités cumulées", r.PenaltiesCumulative - r.PenaltiesPeriod, MoneyFormat, false);
            Param("pttc", "Situation précédente : net cumulé TTC (déjà payé)", r.PreviousNetTTC, MoneyFormat, false);

            string C(string k) => cells[k];
            int d = dec + 1;
            void Line(string key, string label, string formula, bool strong = false)
            {
                ws.Range(d, 7, d, 10).Merge().Value = label;
                ws.Cell(d, 11).FormulaA1 = formula;
                ws.Cell(d, 11).Style.NumberFormat.Format = MoneyFormat;
                if (strong) ws.Range(d, 7, d, 11).Style.Font.SetBold();
                cells[key] = "$K$" + d;
                d++;
            }
            Line("cum", "Travaux cumulés HT (majorations comprises)", "ROUND($I$" + total + "*" + C("factor") + ",2)", true);
            Line("per", "dont travaux de la période", C("cum") + "-" + C("pcum"));
            Line("rev", "Révision des prix cumulée", C("prev") + "+ROUND(" + C("per") + "*(" + C("k") + "-1),2)");
            Line("crev", "Montant cumulé révisé HT", C("cum") + "+" + C("rev"), true);
            Line("ret", "− Retenue de garantie", "ROUND(" + C("crev") + "*" + C("rg") + "/100,2)");
            Line("advm", "Avance de démarrage (pour mémoire)", "ROUND(" + C("market") + "*" + C("adv") + "/100,2)");
            string exec = "IF(" + C("market") + "=0,0," + C("cum") + "/" + C("market") + "*100)";
            Line("rep", "− Remboursement de l'avance",
                "ROUND(" + C("advm") + "*IF(" + C("end") + "<=" + C("start") + ",IF(" + exec + ">=" + C("start") + ",1,0),MAX(0,MIN(1,(" + exec + "-" + C("start") + ")/(" + C("end") + "-" + C("start") + ")))),2)");
            Line("pcm", "− Pénalités cumulées", C("ppen") + "+" + C("pen"));
            Line("net", "Net cumulé HT", C("crev") + "-" + C("ret") + "-" + C("rep") + "-" + C("pcm"), true);
            Line("tva", "TVA", "ROUND(" + C("net") + "*" + C("vat") + "/100,2)");
            Line("ttc", "Net cumulé TTC", C("net") + "+" + C("tva"), true);
            Line("due", "MONTANT À PAYER TTC — situation n° " + r.Number, C("ttc") + "-" + C("pttc"), true);
            ws.Range(d - 1, 7, d - 1, 11).Style.Font.SetFontColor(XLColor.White).Fill.SetBackgroundColor(blue);
            ws.Range(dec + 1, 7, d - 1, 11).Style.Border.SetOutsideBorder(XLBorderStyleValues.Thin).Border.SetOutsideBorderColor(XLColor.FromHtml("#C9D6E6"));

            row = System.Math.Max(row, d) + 1;
            ws.Range(row, 1, row + 2, 11).Merge().Value = string.Join(" ", r.Notes);
            ws.Range(row, 1, row + 2, 11).Style.Font.SetItalic().Font.SetFontSize(8).Font.SetFontColor(muted).Alignment.SetWrapText().Alignment.SetVertical(XLAlignmentVerticalValues.Top);
            row += 4;
            string[] visas = { "L'entreprise", "Le maître d'œuvre (vérification)", "Le maître d'ouvrage (bon à payer)" };
            for (int i = 0; i < visas.Length; i++)
            {
                int c0 = 1 + i * 4;
                ws.Range(row, c0, row, c0 + 2).Merge().Value = visas[i];
                ws.Range(row, c0, row + 3, c0 + 2).Style.Border.SetOutsideBorder(XLBorderStyleValues.Thin).Border.SetOutsideBorderColor(XLColor.FromHtml("#C9D6E6"));
                ws.Cell(row, c0).Style.Font.SetBold().Font.SetFontColor(blue);
            }
            ws.PageSetup.PageOrientation = XLPageOrientation.Landscape;
            ws.PageSetup.PaperSize = XLPaperSize.A4Paper;
            ws.PageSetup.FitToPages(1, 0);
            ws.PageSetup.SetRowsToRepeatAtTop(headerRow, headerRow);
        }
    }
}

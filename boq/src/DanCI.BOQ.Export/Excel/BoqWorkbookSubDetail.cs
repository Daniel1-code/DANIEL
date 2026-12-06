using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using ClosedXML.Excel;
using DanCI.BOQ.Core.Model;
using DanCI.BOQ.Core.Planning;
using DanCI.BOQ.Core.Pricing;

namespace DanCI.BOQ.Export.Excel
{
    /// <summary>Feuille « Sous-détail des prix » (deboursé sec, coefficient de vente K, comparaison avec le PU).</summary>
    public static partial class BoqWorkbookWriter
    {
        public const string SubDetailSheetName = "Sous-détail des prix";

        private static void SubDetailSheet(IXLWorksheet ws, ExportContext ctx)
        {
            SubDetailSettings s = ctx.EffectiveSubDetail;
            var rows = PriceSubDetail.Build(ctx.Boq, ctx.Configuration?.Materials, ctx.Configuration?.Planning ?? new PlanningSettings(), s, ctx.Configuration?.Prices);
            string cur = ctx.Boq.Currency.ToString();
            var inv = CultureInfo.InvariantCulture;
            int[] widths = { 11, 50, 7, 12, 11, 11, 12, 12, 9, 12, 13, 8, 13, 13, 10, 15, 44 };
            for (int c = 0; c < widths.Length; c++) ws.Column(c + 1).Width = widths[c];
            ws.Range(1, 1, 1, 17).Merge().Value = "SOUS-DÉTAIL DES PRIX — DÉBOURSÉ SEC — " + ctx.ProjectTitle;
            ws.Cell(1, 1).Style.Font.SetFontName("Segoe UI Light").Font.SetFontSize(18).Font.SetFontColor(Blue); ws.Row(1).Height = 30;
            ws.Range(2, 1, 2, 17).Merge().Value =
                "Déboursé sec par unité = main-d'œuvre (temps unitaire × taux horaire chargé) + matériaux (composition par unité × prix d'achat, pertes comprises) + matériel (% de la main-d'œuvre). " +
                "Prix de vente HT = déboursé sec × K. Hypothèses du projet (onglet « Sous-détail des prix » de la fenêtre), à défaut config\\sous_detail.json. " +
                "Aucun prix n'est inventé : une valeur manquante laisse l'article « à renseigner ». Les cellules bleues sont modifiables, les formules se recalculent.";
            ws.Range(2, 1, 2, 17).Style.Font.SetItalic().Font.SetFontColor(XLColor.Gray).Alignment.SetWrapText();
            ws.Row(2).Height = 44;

            // Hypotheses : coefficient K recalcule dans le classeur.
            string[] kLabels = { "Frais de chantier (%)", "Frais généraux (%)", "Aléas (%)", "Bénéfice (%)" };
            decimal[] kValues = { s.SiteCostsPct, s.OverheadPct, s.RiskPct, s.ProfitPct };
            for (int i = 0; i < 4; i++)
            {
                ws.Cell(4 + i, 2).Value = kLabels[i];
                ws.Cell(4 + i, 3).Value = kValues[i];
                ws.Cell(4 + i, 3).Style.Fill.SetBackgroundColor(XLColor.FromHtml("#DDEBFF"));
            }
            ws.Cell(8, 2).Value = "Coefficient de vente K = (1 + FC)(1 + FG)(1 + aléas)(1 + bénéfice)";
            ws.Cell(8, 3).FormulaA1 = "(1+C4/100)*(1+C5/100)*(1+C6/100)*(1+C7/100)";
            ws.Cell(8, 3).Style.NumberFormat.Format = "0.0000";
            ws.Range(8, 2, 8, 3).Style.Font.SetBold();
            ws.Cell(9, 2).Value = "Taux horaire chargé de la main-d'œuvre (" + cur + "/h)";
            if (s.HourlyRate.HasValue) ws.Cell(9, 3).Value = s.HourlyRate.Value; else ws.Cell(9, 3).Value = "à renseigner";
            ws.Cell(9, 3).Style.Fill.SetBackgroundColor(XLColor.FromHtml("#DDEBFF"));
            if (s.HourlyRateByLot != null && s.HourlyRateByLot.Count > 0)
                ws.Cell(9, 4).Value = "par lot : " + string.Join(", ", s.HourlyRateByLot.Select(p => p.Key + " = " + p.Value.ToString("0.##", inv)));

            const int head = 11;
            string[] titles = { "N°", "Désignation", "Unité", "Quantité", "Temps unitaire (h.h/u)", "Taux horaire (" + cur + "/h)", "Main-d'œuvre (" + cur + "/u)",
                                "Matériaux (" + cur + "/u)", "Matériel (% MO)", "Matériel (" + cur + "/u)", "DÉBOURSÉ SEC (" + cur + "/u)", "K",
                                "Prix de vente HT (" + cur + "/u)", "PU actuel (" + cur + "/u)", "Écart PU / calcul", "Montant au prix calculé (" + cur + ")", "À renseigner" };
            for (int c = 0; c < titles.Length; c++) ws.Cell(head, c + 1).Value = titles[c];
            ws.Range(head, 1, head, 17).Style.Font.SetBold().Font.SetFontColor(XLColor.White).Fill.SetBackgroundColor(XLColor.FromHtml("#13294B")).Alignment.SetWrapText();
            ws.Row(head).Height = 32;
            int r = head + 1;
            var materialCells = new List<(int Row, string Code)>();
            foreach (var g in rows.GroupBy(x => (x.LotCode, x.LotDesignation)))
            {
                ws.Cell(r, 1).Value = "LOT " + g.Key.LotCode;
                ws.Cell(r, 2).Value = g.Key.LotDesignation;
                ws.Range(r, 1, r, 17).Style.Font.SetBold().Fill.SetBackgroundColor(LightBlue);
                int first = ++r;
                foreach (SubDetailRow x in g)
                {
                    ws.Cell(r, 1).Value = x.Code;
                    ws.Cell(r, 2).Value = x.Designation;
                    ws.Cell(r, 3).Value = x.Unit.Symbol();
                    ws.Cell(r, 4).Value = x.Quantity;
                    ws.Cell(r, 5).Value = x.UnitHours;
                    if (x.HourlyRate.HasValue)
                    {
                        ws.Cell(r, 6).Value = x.HourlyRate.Value;
                        ws.Cell(r, 7).FormulaA1 = "E" + r + "*F" + r;
                        ws.Cell(r, 10).FormulaA1 = "G" + r + "*I" + r + "/100";
                    }
                    if (x.Materials.HasValue) materialCells.Add((r, x.LotCode + "|" + x.Code));
                    ws.Cell(r, 9).Value = x.EquipmentPct;
                    if (x.IsComplete)
                    {
                        ws.Cell(r, 11).FormulaA1 = "G" + r + "+H" + r + "+J" + r;
                        ws.Cell(r, 12).FormulaA1 = "$C$8";
                        ws.Cell(r, 13).FormulaA1 = "ROUND(K" + r + "*L" + r + ",2)";
                        ws.Cell(r, 16).FormulaA1 = "M" + r + "*D" + r;
                        if (x.CurrentPrice.HasValue) ws.Cell(r, 15).FormulaA1 = "IF(M" + r + ">0,(N" + r + "-M" + r + ")/M" + r + ",\"\")";
                    }
                    if (x.CurrentPrice.HasValue) ws.Cell(r, 14).Value = x.CurrentPrice.Value;
                    ws.Cell(r, 17).Value = x.Missing.Count == 0 ? "—" : string.Join(" ; ", x.Missing.Distinct());
                    if (!x.IsComplete) ws.Cell(r, 17).Style.Fill.SetBackgroundColor(Orange);
                    if (x.GapPct.HasValue && System.Math.Abs(x.GapPct.Value) > 15m) ws.Cell(r, 15).Style.Font.SetFontColor(XLColor.FromHtml("#B3261E")).Font.SetBold();
                    ws.Range(r, 4, r, 4).Style.NumberFormat.Format = "#,##0.00";
                    ws.Range(r, 5, r, 5).Style.NumberFormat.Format = "#,##0.000";
                    ws.Range(r, 6, r, 8).Style.NumberFormat.Format = MoneyFormat;
                    ws.Range(r, 10, r, 11).Style.NumberFormat.Format = MoneyFormat;
                    ws.Cell(r, 12).Style.NumberFormat.Format = "0.000";
                    ws.Range(r, 13, r, 14).Style.NumberFormat.Format = MoneyFormat;
                    ws.Cell(r, 15).Style.NumberFormat.Format = "+0.0%;-0.0%;0.0%";
                    ws.Cell(r, 16).Style.NumberFormat.Format = MoneyFormat;
                    ws.Cell(r, 11).Style.Font.SetBold();
                    ws.Cell(r, 17).Style.Font.SetFontSize(9).Alignment.SetWrapText();
                    r++;
                }
                ws.Cell(r, 2).Value = "Total lot " + g.Key.LotCode + " au prix calculé (articles complets)";
                ws.Cell(r, 16).FormulaA1 = "SUM(P" + first + ":P" + (r - 1) + ")";
                ws.Range(r, 1, r, 17).Style.Font.SetBold();
                ws.Cell(r, 16).Style.NumberFormat.Format = MoneyFormat;
                r++;
            }
            ws.Cell(r + 1, 2).Value = "TOTAL AU PRIX CALCULÉ (HT, articles complets)";
            ws.Cell(r + 1, 16).FormulaA1 = "SUMIF(B" + (head + 1) + ":B" + r + ",\"Total lot*\",P" + (head + 1) + ":P" + r + ")";
            ws.Range(r + 1, 1, r + 1, 17).Style.Font.SetBold().Fill.SetBackgroundColor(XLColor.FromHtml("#FFE7A3"));
            ws.Cell(r + 1, 16).Style.NumberFormat.Format = MoneyFormat;
            int complete = rows.Count(x => x.IsComplete);
            ws.Cell(r + 2, 2).Value = complete + " article(s) sur " + rows.Count + " ont un sous-détail complet ; les autres sont à renseigner (colonne Q).";
            ws.Cell(r + 2, 2).Style.Font.SetItalic().Font.SetFontColor(XLColor.Gray);

            // Detail des materiaux par article : quantites par unite x prix d'achat (formules).
            int c0 = r + 4;
            ws.Range(c0, 1, c0, 7).Merge().Value = "DÉTAIL DES MATÉRIAUX PAR ARTICLE (quantité par unité d'ouvrage × prix d'achat)";
            ws.Cell(c0, 1).Style.Font.SetBold().Font.SetFontSize(12).Font.SetFontColor(Blue);
            string[] ct = { "N°", "Matériau", "Unité", "Quantité / u", "Prix d'achat (" + cur + ")", "Montant (" + cur + "/u)", "Origine", "Clé (lot|n°)" };
            for (int c = 0; c < ct.Length; c++) ws.Cell(c0 + 1, c + 1).Value = ct[c];
            ws.Range(c0 + 1, 1, c0 + 1, 8).Style.Font.SetBold().Font.SetFontColor(XLColor.White).Fill.SetBackgroundColor(XLColor.FromHtml("#13294B"));
            int cr = c0 + 2, cFirst = cr;
            foreach (SubDetailRow x in rows.Where(x => x.Components.Count > 0))
            {
                foreach (SubDetailComponent comp in x.Components)
                {
                    ws.Cell(cr, 1).Value = x.Code;
                    ws.Cell(cr, 2).Value = comp.Material;
                    ws.Cell(cr, 3).Value = comp.Unit;
                    ws.Cell(cr, 4).Value = comp.PerUnit;
                    if (comp.Price.HasValue)
                    {
                        ws.Cell(cr, 5).Value = comp.Price.Value;
                        ws.Cell(cr, 6).FormulaA1 = "D" + cr + "*E" + cr;
                    }
                    else
                    {
                        ws.Cell(cr, 5).Value = "à renseigner";
                        ws.Cell(cr, 5).Style.Fill.SetBackgroundColor(Orange);
                    }
                    ws.Cell(cr, 7).Value = comp.Basis;
                    ws.Cell(cr, 8).Value = x.LotCode + "|" + x.Code;
                    ws.Cell(cr, 4).Style.NumberFormat.Format = "#,##0.0000";
                    ws.Range(cr, 5, cr, 6).Style.NumberFormat.Format = MoneyFormat;
                    ws.Cell(cr, 7).Style.Font.SetFontColor(XLColor.Gray).Font.SetFontSize(9);
                    cr++;
                }
            }
            int cLast = System.Math.Max(cFirst, cr - 1);
            foreach (var (row, code) in materialCells)
                ws.Cell(row, 8).FormulaA1 = "SUMIF($H$" + cFirst + ":$H$" + cLast + ",\"" + code.Replace("\"", "\"\"") + "\",$F$" + cFirst + ":$F$" + cLast + ")";
            ws.SheetView.FreezeRows(head);
        }
    }
}

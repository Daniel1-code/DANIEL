using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using ClosedXML.Excel;
using DanCI.BOQ.Core.Dashboard;
using DanCI.BOQ.Core.Engine;
using DanCI.BOQ.Core.Model;

namespace DanCI.BOQ.Export.Excel
{
    /// <summary>
    /// Feuille « Tableau interactif » : la planche « Dynamique du devis » en version manipulable.
    /// Deux listes deroulantes (niveau, lot) pilotent des indicateurs et deux graphiques natifs
    /// (montant par lot, montant par niveau) : tout se recalcule dans Excel, sans macro.
    /// Les donnees (une ligne par niveau × lot × article) sont dans un tableau filtrable a droite.
    /// </summary>
    public static partial class BoqWorkbookWriter
    {
        public const string InteractiveSheetName = "Tableau interactif";
        private const string AllLevels = "Tous les niveaux";
        private const string AllLots = "Tous les lots";

        private static void InteractiveSheet(IXLWorksheet ws, ExportContext ctx, BoqSheetMap map)
        {
            SheetTheme t = ThemeFor(ctx);
            string cur = ctx.Boq.Currency.ToString();
            ws.ShowGridLines = false;
            ws.Column(1).Width = 2;
            for (int c = 2; c <= 15; c++) ws.Column(c).Width = 11;
            ws.Column(16).Width = 3;
            if (t.Dark) ws.Range(1, 1, 120, 16).Style.Fill.SetBackgroundColor(t.Page);

            List<LevelBlock> blocks = LevelBreakdown.Build(ctx.Boq, ctx.LevelOrder, null, null, null,
                LevelBreakdown.GroundLevel(ctx.LevelOrder, ctx.Configuration?.Extraction));
            var lots = ctx.Boq.Lots.Select(l => (l.Code, l.Designation)).ToList();
            var levels = blocks.Select(b => b.Level).Where(l => !string.IsNullOrWhiteSpace(l)).Distinct().ToList();

            // ---- En-tete
            ws.Range(1, 2, 1, 12).Merge().Value = "TABLEAU DE BORD INTERACTIF";
            ws.Cell(1, 2).Style.Font.SetFontSize(18).Font.SetFontColor(t.Accent);
            ws.Row(1).Height = 30;
            ws.Range(2, 2, 2, 15).Merge().Value = "Choisissez un niveau et un lot dans les listes ci-dessous (cellules encadrées) : " +
                                                 "indicateurs et graphiques se recalculent. Le tableau de données à droite se filtre avec ▼.";
            ws.Cell(2, 2).Style.Font.SetFontColor(t.Muted).Font.SetFontSize(9);

            // ---- Navigation (liens internes)
            int nav = 3;
            var links = new List<(string Label, string Sheet)>
            {
                ("◂ Planche", VisualSheetName), ("Tableau de bord", DashboardSheetName), ("BOQ", "BOQ"), ("Récapitulatif", "Récapitulatif"),
                ("Contrôles", ChecksSheetName), ("BPU", BpuSheetName)
            };
            for (int i = 0; i < links.Count; i++)
            {
                IXLCell cell = ws.Cell(nav, 2 + i * 2);
                ws.Range(nav, 2 + i * 2, nav, 3 + i * 2).Merge();
                cell.Value = links[i].Label + " ▸";
                cell.SetHyperlink(new XLHyperlink("'" + links[i].Sheet + "'!A1"));
                cell.Style.Font.SetFontColor(t.Accent2).Font.SetFontSize(9).Font.SetUnderline(XLFontUnderlineValues.None)
                    .Fill.SetBackgroundColor(t.Panel).Alignment.SetHorizontal(XLAlignmentHorizontalValues.Center);
            }

            // ---- Donnees (colonnes R a Y) : niveau, lot, code, designation, unite, quantite, PU, montant.
            const int dc = 18; // R
            int dataHeader = 5;
            string[] heads = { "Niveau", "Lot", "Article", "Désignation", "Unité", "Quantité", "PU", "Montant HT" };
            WriteHeader(ws, t, dataHeader, dc, heads);
            int[] widths = { 16, 7, 11, 40, 7, 12, 12, 14 };
            for (int i = 0; i < widths.Length; i++) ws.Column(dc + i).Width = widths[i];
            int row = dataHeader + 1;
            foreach (LevelBlock b in blocks)
            {
                foreach (LevelLot lot in b.Lots)
                {
                    foreach (LevelArticle a in lot.Articles)
                    {
                        ws.Cell(row, dc).Value = b.Level ?? string.Empty;
                        ws.Cell(row, dc + 1).Value = lot.Code;
                        ws.Cell(row, dc + 2).Value = a.Code;
                        ws.Cell(row, dc + 3).Value = a.Designation;
                        ws.Cell(row, dc + 4).Value = a.Unit.Symbol();
                        ws.Cell(row, dc + 5).Value = a.Quantity;
                        ws.Cell(row, dc + 5).Style.NumberFormat.Format = "#,##0.00";
                        if (a.UnitPrice.HasValue) ws.Cell(row, dc + 6).Value = a.UnitPrice.Value;
                        ws.Cell(row, dc + 6).Style.NumberFormat.Format = MoneyFormat;
                        // Montant = quantite × PU : changer un PU ici met a jour indicateurs et graphiques.
                        ws.Cell(row, dc + 7).FormulaA1 = "IF(" + Col(dc + 6) + row + "=\"\",0," + Col(dc + 5) + row + "*" + Col(dc + 6) + row + ")";
                        ws.Cell(row, dc + 7).Style.NumberFormat.Format = MoneyFormat;
                        row++;
                    }
                }
            }
            int dataFirst = dataHeader + 1, dataLast = Math.Max(dataFirst, row - 1);
            if (row > dataFirst)
            {
                IXLTable table = ws.Range(dataHeader, dc, dataLast, dc + heads.Length - 1).CreateTable("DanciDonnees");
                table.Theme = XLTableTheme.None;
                table.ShowRowStripes = false;
                ws.Range(dataFirst, dc, dataLast, dc + heads.Length - 1).Style.Fill.SetBackgroundColor(t.Panel).Font.SetFontColor(t.Text);
            }
            string R(int c) => "$" + Col(c) + "$" + dataFirst + ":$" + Col(c) + "$" + dataLast;
            string lvRange = R(dc), lotRange = R(dc + 1), amtRange = R(dc + 7), priceRange = R(dc + 6);

            // ---- Listes de choix (cachees a droite, colonne AB) pour la validation.
            const int lc = 28; // AB
            ws.Cell(5, lc).Value = AllLevels;
            for (int i = 0; i < levels.Count; i++) ws.Cell(6 + i, lc).Value = levels[i];
            ws.Cell(5, lc + 1).Value = AllLots;
            for (int i = 0; i < lots.Count; i++) ws.Cell(6 + i, lc + 1).Value = lots[i].Code;
            ws.Column(lc).Hide();
            ws.Column(lc + 1).Hide();

            // ---- Selecteurs
            int sel = 5;
            ws.Range(sel, 2, sel, 3).Merge().Value = "NIVEAU";
            ws.Range(sel, 7, sel, 8).Merge().Value = "LOT";
            foreach (int c in new[] { 2, 7 })
            {
                ws.Cell(sel, c).Style.Font.SetFontSize(8).Font.SetFontColor(t.Muted).Alignment.SetVertical(XLAlignmentVerticalValues.Center)
                    .Alignment.SetHorizontal(XLAlignmentHorizontalValues.Right);
            }
            IXLRange levelBox = ws.Range(sel, 4, sel, 6).Merge();
            levelBox.Value = AllLevels;
            IXLRange lotBox = ws.Range(sel, 9, sel, 11).Merge();
            lotBox.Value = AllLots;
            foreach (IXLRange box in new[] { levelBox, lotBox })
            {
                box.Style.Font.SetBold().Font.SetFontSize(11).Font.SetFontColor(t.Text).Fill.SetBackgroundColor(t.Panel)
                    .Border.SetOutsideBorder(XLBorderStyleValues.Medium).Border.SetOutsideBorderColor(t.Accent)
                    .Alignment.SetHorizontal(XLAlignmentHorizontalValues.Center);
            }
            ws.Row(sel).Height = 22;
            ws.Cell(sel, 4).CreateDataValidation().List(ws.Range(5, lc, 5 + levels.Count, lc), true);
            ws.Cell(sel, 9).CreateDataValidation().List(ws.Range(5, lc + 1, 5 + lots.Count, lc + 1), true);
            ws.Range(sel, 12, sel, 15).Merge().Value = "▼ cliquez la cellule pour choisir";
            ws.Cell(sel, 12).Style.Font.SetFontSize(8).Font.SetItalic().Font.SetFontColor(t.Muted).Alignment.SetVertical(XLAlignmentVerticalValues.Center);

            string lvSel = "$D$" + sel, lotSel = "$I$" + sel;
            string lvCrit = "IF(" + lvSel + "=\"" + AllLevels + "\",\"*\"," + lvSel + ")";
            string lotCrit = "IF(" + lotSel + "=\"" + AllLots + "\",\"*\"," + lotSel + ")";
            string selAmount = "SUMIFS(" + amtRange + "," + lvRange + "," + lvCrit + "," + lotRange + "," + lotCrit + ")";

            // ---- Indicateurs de la selection
            int k = 7;
            string money = MoneyFormat + "\" " + cur + "\"";
            void Kpi(int col, string label, string formula, string format, XLColor color)
            {
                IXLRange l = ws.Range(k, col, k, col + 2).Merge();
                l.Value = label;
                l.Style.Font.SetFontSize(7).Font.SetFontColor(t.Muted).Fill.SetBackgroundColor(t.Panel);
                IXLRange v = ws.Range(k + 1, col, k + 1, col + 2).Merge();
                v.FirstCell().FormulaA1 = formula;
                v.Style.NumberFormat.Format = format;
                v.Style.Font.SetBold().Font.SetFontSize(15).Font.SetFontColor(color ?? t.Text).Fill.SetBackgroundColor(t.Panel);
                ws.Range(k, col, k + 1, col).Style.Border.SetLeftBorder(XLBorderStyleValues.Thick).Border.SetLeftBorderColor(color ?? t.Accent);
            }
            Kpi(2, "MONTANT HT DE LA SÉLECTION", selAmount, money, t.Accent);
            Kpi(5, "PART DU TOTAL DES TRAVAUX", "IF(SUM(" + amtRange + ")=0,0," + selAmount + "/SUM(" + amtRange + "))", "0.0%", t.Accent2);
            Kpi(8, "ARTICLES", "COUNTIFS(" + lvRange + "," + lvCrit + "," + lotRange + "," + lotCrit + ")", "#,##0", null);
            Kpi(11, "ARTICLES SANS PRIX", "COUNTIFS(" + lvRange + "," + lvCrit + "," + lotRange + "," + lotCrit + "," + priceRange + ",\"\")", "#,##0", t.Warn);
            ws.Range(k + 2, 2, k + 2, 15).Merge().FirstCell().FormulaA1 =
                "\"Sélection : \"&" + lvSel + "&\"  ·  \"&IF(" + lotSel + "=\"" + AllLots + "\"," + lotSel + "," + lotSel + "&\" — \"&IFERROR(VLOOKUP(" + lotSel +
                ",$B$13:$C$" + (12 + Math.Max(1, lots.Count)) + ",2,FALSE),\"\"))";
            ws.Cell(k + 2, 2).Style.Font.SetFontSize(9).Font.SetFontColor(t.Muted);
            ws.Row(k + 1).Height = 24;

            // ---- Tables des graphiques : par lot (pour le niveau choisi), par niveau (pour le lot choisi).
            int tab = 12;
            PanelTitle(ws, t, tab, 2, 8, "MONTANT PAR LOT — niveau choisi");
            PanelTitle(ws, t, tab, 9, 15, "MONTANT PAR NIVEAU — lot choisi");
            int lotFirst = tab + 1;
            for (int i = 0; i < lots.Count; i++)
            {
                int rr = lotFirst + i;
                ws.Cell(rr, 2).Value = lots[i].Code;
                ws.Cell(rr, 2).Style.Font.SetBold().Font.SetFontColor(t.Dark ? XLColor.FromHtml(Palette.ForLot(lots[i].Code)) : t.Accent);
                ws.Range(rr, 3, rr, 6).Merge().Value = lots[i].Designation;
                ws.Range(rr, 7, rr, 8).Merge().FirstCell().FormulaA1 = "SUMIFS(" + amtRange + "," + lvRange + "," + lvCrit + "," + lotRange + ",B" + rr + ")";
                ws.Cell(rr, 7).Style.NumberFormat.Format = MoneyFormat;
                ws.Range(rr, 2, rr, 8).Style.Fill.SetBackgroundColor(t.Panel).Font.SetFontColor(t.Text);
                ws.Cell(rr, 2).Style.Font.SetFontColor(t.Dark ? XLColor.FromHtml(Palette.ForLot(lots[i].Code)) : t.Accent);
            }
            int lotLast = lotFirst + Math.Max(0, lots.Count - 1);
            int lvFirst = tab + 1;
            for (int i = 0; i < levels.Count; i++)
            {
                int rr = lvFirst + i;
                ws.Range(rr, 9, rr, 12).Merge().Value = levels[i];
                ws.Range(rr, 13, rr, 15).Merge().FirstCell().FormulaA1 = "SUMIFS(" + amtRange + "," + lvRange + ",I" + rr + "," + lotRange + "," + lotCrit + ")";
                ws.Cell(rr, 13).Style.NumberFormat.Format = MoneyFormat;
                ws.Range(rr, 9, rr, 15).Style.Fill.SetBackgroundColor(t.Panel).Font.SetFontColor(t.Text);
            }
            int lvLast = lvFirst + Math.Max(0, levels.Count - 1);
            // Mise en evidence de la ligne choisie (mise en forme conditionnelle).
            if (lots.Count > 0)
            {
                ws.Range(lotFirst, 2, lotLast, 8).AddConditionalFormat().WhenIsTrue("$B" + lotFirst + "=" + lotSel)
                  .Fill.SetBackgroundColor(XLColor.FromHtml(t.Dark ? "#23396B" : "#DCEBFA"));
            }
            if (levels.Count > 0)
            {
                ws.Range(lvFirst, 9, lvLast, 15).AddConditionalFormat().WhenIsTrue("$I" + lvFirst + "=" + lvSel)
                  .Fill.SetBackgroundColor(XLColor.FromHtml(t.Dark ? "#23396B" : "#DCEBFA"));
            }

            // ---- Graphiques natifs relies aux deux tables (se recalculent avec les listes).
            int chartTop = Math.Max(lotLast, lvLast) + 2;
            string sheetRef = "'" + ws.Name + "'!";
            if (lots.Count > 0)
            {
                ChartSpec byLot = Chart(ws, t, ChartKind.Column, "Montant HT par lot (niveau choisi)", sheetRef, "B", lotFirst, lotLast, "G", 1, chartTop, 8, chartTop + 18);
                foreach (var l in lots)
                {
                    byLot.Categories.Add(l.Code);
                    byLot.PointColors.Add(Palette.ForLot(l.Code));
                    byLot.Values.Add((double)blocks.SelectMany(b => b.Lots).Where(x => x.Code == l.Code).Sum(x => x.Total));
                }
                map.Charts.Add(byLot);
            }
            if (levels.Count > 0)
            {
                ChartSpec byLevel = Chart(ws, t, ChartKind.Bar, "Montant HT par niveau (lot choisi)", sheetRef, "I", lvFirst, lvLast, "M", 8, chartTop, 15, chartTop + 18);
                foreach (string lv in levels)
                {
                    byLevel.Categories.Add(lv);
                    byLevel.Values.Add((double)blocks.Where(b => b.Level == lv).Sum(b => b.Total));
                }
                map.Charts.Add(byLevel);
            }
            int note = chartTop + 20;
            ws.Range(note, 2, note + 1, 15).Merge().Value =
                "Montants = quantité × prix unitaire de cette analyse (tableau de données à droite). Modifier un PU dans ce tableau met à jour la sélection ; " +
                "le devis de référence reste la feuille BOQ.";
            ws.Range(note, 2, note + 1, 15).Style.Alignment.SetWrapText().Font.SetItalic().Font.SetFontSize(8).Font.SetFontColor(t.Muted);
            ws.SheetView.FreezeRows(5);
            ws.PageSetup.PrintAreas.Add(1, 1, note + 1, 16);
            SetupPrint(ws, ctx, XLPageOrientation.Landscape);
        }

        private static string Col(int c) => XLHelper.GetColumnLetterFromNumber(c);
    }
}

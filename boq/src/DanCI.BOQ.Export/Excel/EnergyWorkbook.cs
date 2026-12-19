using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using ClosedXML.Excel;
using DanCI.BOQ.Core.Carbon;
using DanCI.BOQ.Core.Model;

namespace DanCI.BOQ.Export.Excel
{
    /// <summary>
    /// 0.243.0 : rapport Excel de l'energie grise des materiaux (fichier SEPARE « projet_Energie_grise.xlsx »).
    /// Le rapport du bilan carbone n'est pas modifie. Valeurs : MJ (detail), MWh (totaux), kWh/m².
    /// </summary>
    public static class EnergyWorkbook
    {
        public static readonly string[] ReportSheets = { "Lisez-moi", "Bilan", "Détail", "Sans valeur" };

        private static readonly CultureInfo Fr = CultureInfo.GetCultureInfo("fr-FR");
        private const string Navy = "#16324F";
        private const string Blue = "#2F7FC1";
        private const string TotalFill = "#EEF3F8";
        private const string Warn = "#B4232A";

        public static void WriteReport(string path, CarbonResult energy, string projectTitle, string factorsOrigin)
        {
            if (energy == null || !energy.HasData) throw new ArgumentException("Énergie grise vide : lancez d'abord une analyse.");
            using (var wb = new XLWorkbook())
            {
                wb.Style.Font.FontName = "Calibri";
                wb.Style.Font.FontSize = 10;
                ReadMe(wb.AddWorksheet(ReportSheets[0]), energy, projectTitle, factorsOrigin);
                Summary(wb.AddWorksheet(ReportSheets[1]), energy, projectTitle);
                Detail(wb.AddWorksheet(ReportSheets[2]), energy, projectTitle);
                Missing(wb.AddWorksheet(ReportSheets[3]), energy, projectTitle);
                foreach (IXLWorksheet ws in wb.Worksheets)
                {
                    ws.PageSetup.PageOrientation = XLPageOrientation.Landscape;
                    ws.PageSetup.FitToPages(1, 0);
                }
                wb.SaveAs(path);
            }
        }

        private static void ReadMe(IXLWorksheet ws, CarbonResult e, string project, string origin)
        {
            Title(ws, "Énergie grise des matériaux — " + project, 2);
            int r = 3;
            void Line(string label, string value, bool bold = false)
            {
                ws.Cell(r, 1).SetValue(label);
                ws.Cell(r, 2).SetValue(value);
                if (bold) ws.Range(r, 1, r, 2).Style.Font.Bold = true;
                r++;
            }
            Line("Total", MWh(e.TotalKg) + " MWh (" + e.TotalKg.ToString("#,##0", Fr) + " MJ)", true);
            decimal? perM2 = EnergyBalance.KWhPerM2(e);
            Line("Par m² de pièces", perM2.HasValue ? perM2.Value.ToString("#,##0.0", Fr) + " kWh/m² (" + e.FloorAreaM2.Value.ToString("#,##0.0", Fr) + " m² de pièces placées)"
                                                    : "non calculé : aucune pièce placée dans le modèle");
            Line("Valeurs non vérifiées", e.TotalKg > 0m ? (e.UnverifiedKg / e.TotalKg).ToString("0%", Fr) + " du total" : "—");
            Line("Lignes sans valeur", e.NoFactorLines + " (non comptées : voir la feuille « Sans valeur »)");
            Line("Lignes hors bilan", e.OutOfScopeLines + " (terrassements, coffrages…)");
            Line("Valeurs", origin);
            r++;
            foreach (string t in new[]
            {
                "Méthode : quantité de chaque ligne du BOQ × énergie grise de son ouvrage (MJ par m³, m², kg…), colonne « MJ / unité » du modèle des facteurs. Les quantités sont celles du BOQ.",
                "Périmètre : énergie primaire pour fabriquer les matériaux (A1-A3). Transport, chantier, chauffage du bâtiment et fin de vie non compris.",
                "DanCI ne fournit AUCUNE valeur de départ : chaque valeur vient de vous (FDES : « utilisation totale des ressources d'énergie primaire » ; ou base ICE), convertie à l'unité du métré.",
                "Une ligne sans valeur n'est jamais comptée à zéro en silence : elle est listée dans « Sans valeur ».",
                "1 kWh = 3,6 MJ ; 1 MWh = 3 600 MJ."
            })
            {
                ws.Cell(r, 1).SetValue(t);
                ws.Range(r, 1, r, 2).Merge().Style.Alignment.WrapText = true;
                ws.Row(r).Height = 30;
                r++;
            }
            ws.Column(1).Width = 26;
            ws.Column(2).Width = 100;
        }

        private static void Summary(IXLWorksheet ws, CarbonResult e, string project)
        {
            Title(ws, "Énergie grise — " + project, 4);
            int r = Groups(ws, 3, "Par lot", e.ByLot, e.TotalKg);
            r = Groups(ws, r + 2, "Par niveau", e.ByLevel, e.TotalKg);
            Groups(ws, r + 2, "Par ouvrage", e.ByFactor, e.TotalKg);
            ws.Column(1).Width = 60; ws.Column(2).Width = 14; ws.Column(3).Width = 10; ws.Column(4).Width = 32;
        }

        private static int Groups(IXLWorksheet ws, int r, string title, List<CarbonGroup> groups, decimal total)
        {
            r = Header(ws, r, new[] { title, "MWh", "Part", "" });
            foreach (CarbonGroup g in groups)
            {
                r++;
                ws.Cell(r, 1).SetValue(g.Label);
                Num(ws.Cell(r, 2), EnergyBalance.MWh(g.Kg), "#,##0.000");
                Num(ws.Cell(r, 3), g.Share, "0.0%");
                ws.Cell(r, 4).SetValue(new string('█', (int)Math.Round(g.Share * 30m)));
                ws.Cell(r, 4).Style.Font.FontColor = XLColor.FromHtml(Blue);
            }
            r++;
            ws.Cell(r, 1).SetValue("Total");
            Num(ws.Cell(r, 2), EnergyBalance.MWh(total), "#,##0.000");
            Fill(ws, r, 4, TotalFill, true);
            return r;
        }

        private static void Detail(IXLWorksheet ws, CarbonResult e, string project)
        {
            string[] head = { "Lot", "Code", "Désignation", "Nature", "Quantité", "Unité", "Ouvrage", "MJ / unité", "MJ", "kWh", "Source", "État" };
            Title(ws, "Détail ligne par ligne — " + project, head.Length);
            int r = Header(ws, 3, head);
            foreach (CarbonLine l in e.Lines)
            {
                r++;
                ws.Cell(r, 1).SetValue(l.LotCode);
                ws.Cell(r, 2).SetValue(l.Line.Code);
                ws.Cell(r, 3).SetValue(l.Line.Designation);
                ws.Cell(r, 4).SetValue(l.Nature);
                Num(ws.Cell(r, 5), l.Quantity, "#,##0.00");
                ws.Cell(r, 6).SetValue(l.Line.Unit.Symbol());
                ws.Cell(r, 7).SetValue(l.Factor?.Designation ?? "—");
                if (l.Factor?.KgPerUnit != null && !l.Factor.OutOfScope) Num(ws.Cell(r, 8), l.Factor.KgPerUnit.Value, "#,##0.000");
                if (l.Kg.HasValue)
                {
                    Num(ws.Cell(r, 9), l.Kg.Value, "#,##0.0");
                    Num(ws.Cell(r, 10), EnergyBalance.KWh(l.Kg.Value), "#,##0.0");
                }
                ws.Cell(r, 11).SetValue(l.Factor?.Source ?? string.Empty);
                ws.Cell(r, 12).SetValue(l.State == CarbonState.NoFactor ? "Sans valeur" : l.StateText.Replace("facteur", "valeur"));
                if (l.State == CarbonState.NoFactor) ws.Cell(r, 12).Style.Font.FontColor = XLColor.FromHtml(Warn);
            }
            r++;
            ws.Cell(r, 1).SetValue("Total");
            Num(ws.Cell(r, 9), e.TotalKg, "#,##0.0");
            Num(ws.Cell(r, 10), EnergyBalance.KWh(e.TotalKg), "#,##0.0");
            Fill(ws, r, head.Length, TotalFill, true);
            ws.Column(3).Width = 50; ws.Column(4).Width = 16; ws.Column(7).Width = 40; ws.Column(11).Width = 36; ws.Column(12).Width = 26;
            ws.SheetView.FreezeRows(3);
            ws.Range(3, 1, r - 1, head.Length).SetAutoFilter();
        }

        private static void Missing(IXLWorksheet ws, CarbonResult e, string project)
        {
            string[] head = { "Lot", "Code", "Désignation", "Nature", "Quantité", "Unité", "À faire" };
            Title(ws, "Lignes sans énergie grise — " + project, head.Length);
            int r = Header(ws, 3, head);
            var missing = e.Lines.Where(l => l.State == CarbonState.NoFactor).ToList();
            if (missing.Count == 0) ws.Cell(++r, 1).SetValue("Toutes les lignes ont une valeur (ou sont hors bilan).");
            foreach (CarbonLine l in missing)
            {
                r++;
                ws.Cell(r, 1).SetValue(l.LotCode);
                ws.Cell(r, 2).SetValue(l.Line.Code);
                ws.Cell(r, 3).SetValue(l.Line.Designation);
                ws.Cell(r, 4).SetValue(l.Nature);
                Num(ws.Cell(r, 5), l.Quantity, "#,##0.00");
                ws.Cell(r, 6).SetValue(l.Line.Unit.Symbol());
                ws.Cell(r, 7).SetValue(l.Factor != null
                    ? "Renseigner « MJ / unité (énergie grise) » de la clé " + l.Factor.Key + " dans le modèle des facteurs"
                    : "Ajouter une ligne au modèle des facteurs : code d'article " + l.Line.Code + " (ou nature " + l.Nature + "), unité " + l.Line.Unit.Symbol());
            }
            ws.Column(3).Width = 50; ws.Column(4).Width = 16; ws.Column(7).Width = 80;
        }

        private static string MWh(decimal mj) => EnergyBalance.MWh(mj).ToString("#,##0.0", Fr);

        private static void Num(IXLCell c, decimal v, string format)
        {
            c.Value = v;
            c.Style.NumberFormat.Format = format;
        }

        private static void Title(IXLWorksheet ws, string text, int cols)
        {
            ws.Cell(1, 1).SetValue(text);
            ws.Cell(1, 1).Style.Font.Bold = true;
            ws.Cell(1, 1).Style.Font.FontSize = 14;
            ws.Cell(1, 1).Style.Font.FontColor = XLColor.FromHtml(Navy);
            ws.Range(1, 1, 1, cols).Style.Border.BottomBorder = XLBorderStyleValues.Medium;
            ws.Range(1, 1, 1, cols).Style.Border.BottomBorderColor = XLColor.FromHtml(Navy);
        }

        private static int Header(IXLWorksheet ws, int row, string[] head)
        {
            for (int c = 0; c < head.Length; c++) ws.Cell(row, c + 1).SetValue(head[c]);
            IXLRange h = ws.Range(row, 1, row, head.Length);
            h.Style.Font.Bold = true;
            h.Style.Font.FontColor = XLColor.White;
            h.Style.Fill.BackgroundColor = XLColor.FromHtml(Navy);
            h.Style.Alignment.WrapText = true;
            return row;
        }

        private static void Fill(IXLWorksheet ws, int r, int cols, string color, bool bold = false)
        {
            IXLRange range = ws.Range(r, 1, r, cols);
            if (color != null) range.Style.Fill.BackgroundColor = XLColor.FromHtml(color);
            range.Style.Font.Bold = bold;
        }
    }
}

using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using ClosedXML.Excel;
using DanCI.BOQ.Core.Model;
using DanCI.BOQ.Core.Rooms;

namespace DanCI.BOQ.Export.Excel
{
    /// <summary>
    /// Export « façon Roombook » (0.224.0) : les trois livres de l'extension Autodesk, en francais.
    ///   • Roombook : niveau → piece → postes (sol, plafond, murs bruts, ouvertures deduites, murs nets, plinthe,
    ///     portes et fenetres, ouvrages metres par DanCI), numerotes 01.001.01 et repliables (plan Excel).
    ///   • Areabook : surfaces des pieces par niveau avec sous-totaux, puis par service.
    ///   • Buildingbook : le metre range par categorie, type et niveau.
    /// AUCUNE valeur inventee : chaque poste dit d'ou il vient (Revit, calcul, metre DanCI mesure ou estime).
    /// Ne remplace rien : le « Carnet des pièces » et les autres exports restent identiques.
    /// </summary>
    public static class RoombookStyleWorkbook
    {
        public static readonly string[] SheetNames = { "Lisez-moi", "Roombook", "Areabook", "Buildingbook" };

        private static readonly CultureInfo Fr = CultureInfo.GetCultureInfo("fr-FR");
        private const string Navy = "#16324F";
        private const string LevelFill = "#D9E7F3";
        private const string RoomFill = "#F2F7FB";
        private const string Warn = "#B4232A";
        private const string Num = "#,##0.00";

        public static bool CanWrite(ExportContext ctx) => RoomBookWorkbook.CanWrite(ctx);

        public static void Write(ExportContext ctx, string path)
        {
            if (!CanWrite(ctx)) throw new ArgumentException("Aucune pièce lue dans le modèle.");
            RoomBookResult book = RoomBook.Build(ctx.Rooms, ctx.Quantities, ctx.LevelOrder);
            using (var wb = new XLWorkbook())
            {
                wb.Style.Font.FontName = "Calibri";
                wb.Style.Font.FontSize = 10;
                ReadMe(wb.AddWorksheet(SheetNames[0]), ctx, book);
                Roombook(wb.AddWorksheet(SheetNames[1]), ctx, book);
                Areabook(wb.AddWorksheet(SheetNames[2]), ctx, book);
                Buildingbook(wb.AddWorksheet(SheetNames[3]), ctx);
                wb.SaveAs(path);
            }
        }

        // ------------------------------------------------------------------ Roombook
        private static void Roombook(IXLWorksheet ws, ExportContext ctx, RoomBookResult book)
        {
            Title(ws, "Roombook — " + ctx.ProjectTitle, 6);
            string[] head = { "Position", "Désignation", "Calcul / origine", "Quantité", "Unité", "Source" };
            int r = Header(ws, 3, head);
            int levelNo = 0;
            foreach (var level in book.Rows.GroupBy(x => string.IsNullOrWhiteSpace(x.Room.Level) ? "(sans niveau)" : x.Room.Level))
            {
                levelNo++;
                string lp = levelNo.ToString("00", CultureInfo.InvariantCulture);
                r++;
                Row(ws, r, lp, "Niveau " + level.Key, level.Count() + " pièce(s)", null, null, null);
                Fill(ws, r, 6, LevelFill, bold: true, size: 11);
                int levelStart = r + 1;
                int roomNo = 0;
                foreach (RoomBookRow row in level)
                {
                    roomNo++;
                    string rp = lp + "." + roomNo.ToString("000", CultureInfo.InvariantCulture);
                    RoomRecord room = row.Room;
                    r++;
                    string head1 = "Pièce " + (string.IsNullOrWhiteSpace(room.Number) ? "—" : room.Number.Trim()) + " — " + (room.Name ?? "(sans nom)");
                    string meta = string.Join(" · ", new[]
                    {
                        string.IsNullOrWhiteSpace(room.Department) ? null : "Service : " + room.Department,
                        row.State == RoomState.Ok ? null : row.StateText
                    }.Where(x => x != null));
                    Row(ws, r, rp, head1, meta, room.AreaM2 > 0 ? (double?)room.AreaM2 : null, room.AreaM2 > 0 ? "m²" : null, "Revit");
                    Fill(ws, r, 6, RoomFill, bold: true);
                    if (row.State != RoomState.Ok) ws.Cell(r, 3).Style.Font.FontColor = XLColor.FromHtml(Warn);
                    int itemsStart = r + 1;
                    int item = 0;
                    string P() => rp + "." + (++item).ToString("00", CultureInfo.InvariantCulture);

                    if (row.State == RoomState.NotPlaced || room.AreaM2 <= 0)
                    {
                        r++;
                        Row(ws, r, P(), "Aucun poste", RoomBook.Remedy(row.State), null, null, "—");
                        ws.Cell(r, 3).Style.Font.FontColor = XLColor.FromHtml(Warn);
                    }
                    else
                    {
                        r++; Row(ws, r, P(), "Sol" + Finish(room.FinishFloor), "Surface nette de la pièce", room.AreaM2, "m²", "Revit");
                        r++; Row(ws, r, P(), "Plafond" + Finish(room.FinishCeiling), "= surface de la pièce", room.AreaM2, "m²", "Revit");
                        if (row.GrossWallAreaM2.HasValue)
                        {
                            r++; Row(ws, r, P(), "Murs bruts" + Finish(room.FinishWall),
                                "Périmètre " + F(room.PerimeterM) + " m × hauteur " + F(room.HeightM) + " m", row.GrossWallAreaM2, "m²", "Calcul");
                            List<RoomOpening> sized = room.Openings.Where(o => o.HasSize).ToList();
                            double? net = RoomBook.NetWallArea(row, out int unknown);
                            if (sized.Count > 0)
                            {
                                r++; Row(ws, r, P(), "À déduire : portes et fenêtres",
                                    string.Join(" + ", sized.Select(o => F(o.WidthM) + " × " + F(o.HeightM))), -Math.Round(sized.Sum(o => o.AreaM2), 2), "m²", "Revit");
                            }
                            r++; Row(ws, r, P(), "Murs nets" + Finish(room.FinishWall),
                                unknown > 0 ? unknown + " ouverture(s) sans dimensions : NON déduite(s)" : "Murs bruts − ouvertures", net, "m²", "Calcul");
                            if (unknown > 0) ws.Cell(r, 3).Style.Font.FontColor = XLColor.FromHtml(Warn);
                        }
                        else
                        {
                            r++; Row(ws, r, P(), "Murs" + Finish(room.FinishWall), "Hauteur ou périmètre inconnu : surface non calculée", null, null, "—");
                        }
                        double? skirting = RoomBook.SkirtingLength(room);
                        if (skirting.HasValue)
                        {
                            int doors = room.Openings.Count(o => o.IsDoor);
                            r++; Row(ws, r, P(), "Plinthe" + Finish(room.FinishBase),
                                "Périmètre " + F(room.PerimeterM) + " m − " + doors + " porte(s)", skirting, "ml", "Calcul");
                        }
                        if (room.VolumeM3 > 0) { r++; Row(ws, r, P(), "Volume de la pièce", "Calculé par Revit", room.VolumeM3, "m³", "Revit"); }
                    }
                    foreach (var g in room.Openings.GroupBy(o => (o.IsDoor, o.Type ?? string.Empty, o.WidthM, o.HeightM))
                                 .OrderByDescending(g => g.Key.IsDoor).ThenBy(g => g.Key.Item2, StringComparer.OrdinalIgnoreCase))
                    {
                        RoomOpening o = g.First();
                        r++; Row(ws, r, P(), o.KindText + (o.Type.Length > 0 ? " : " + o.Type : string.Empty),
                            o.HasSize ? F(o.WidthM) + " × " + F(o.HeightM) + " m" : "Dimensions non lues", g.Count(), "U", "Revit");
                    }
                    foreach (RoomFinishLine f in row.Finishes)
                    {
                        r++; Row(ws, r, P(), "Métré DanCI : " + f.Work + (string.IsNullOrEmpty(f.Material) ? string.Empty : " — " + f.Material),
                            "Même quantité que le BOQ", f.Value, f.UnitSymbol, "DanCI " + f.ReliabilityText);
                        if (f.Reliability != Reliability.Measured) ws.Cell(r, 6).Style.Font.FontColor = XLColor.FromHtml("#9A6700");
                    }
                    if (r >= itemsStart) ws.Rows(itemsStart, r).Group();
                }
                r++;
                double levelArea = level.Where(x => x.State == RoomState.Ok || x.State == RoomState.DuplicateNumber).Sum(x => x.Room.AreaM2);
                Row(ws, r, null, "Total niveau " + level.Key, "Pièces fermées", Math.Round(levelArea, 2), "m²", null);
                Fill(ws, r, 6, null, bold: true);
                ws.Range(r, 1, r, 6).Style.Border.TopBorder = XLBorderStyleValues.Thin;
                if (r - 1 >= levelStart) ws.Rows(levelStart, r - 1).Group();
            }
            r += 2;
            Row(ws, r, null, "TOTAL DES PIÈCES", book.Rows.Count + " pièce(s)", Math.Round(book.TotalAreaMeasured(), 2), "m²", null);
            Fill(ws, r, 6, LevelFill, bold: true, size: 11);
            ws.Outline.SummaryVLocation = XLOutlineSummaryVLocation.Top;
            Widths(ws, 13, 52, 46, 12, 7, 15);
            ws.SheetView.FreezeRows(3);
            ws.PageSetup.PageOrientation = XLPageOrientation.Portrait;
            ws.PageSetup.FitToPages(1, 0);
            ws.PageSetup.SetRowsToRepeatAtTop(3, 3);
        }

        // ------------------------------------------------------------------ Areabook
        private static void Areabook(IXLWorksheet ws, ExportContext ctx, RoomBookResult book)
        {
            Title(ws, "Areabook — surfaces des pièces", 6);
            int r = Header(ws, 3, new[] { "Niveau", "N°", "Pièce", "Service", "Surface (m²)", "Part du niveau" });
            double total = book.ByLevel.Sum(t => t.AreaM2);
            foreach (var level in book.Rows.Where(x => x.State == RoomState.Ok || x.State == RoomState.DuplicateNumber)
                         .GroupBy(x => string.IsNullOrWhiteSpace(x.Room.Level) ? "(sans niveau)" : x.Room.Level))
            {
                double la = level.Sum(x => x.Room.AreaM2);
                int start = r + 1;
                foreach (RoomBookRow x in level)
                {
                    r++;
                    ws.Cell(r, 1).SetValue(level.Key);
                    ws.Cell(r, 2).SetValue(x.Room.Number ?? string.Empty);
                    ws.Cell(r, 3).SetValue(x.Room.Name ?? string.Empty);
                    ws.Cell(r, 4).SetValue(x.Room.Department ?? string.Empty);
                    ws.Cell(r, 5).Value = x.Room.AreaM2;
                    if (la > 0) { ws.Cell(r, 6).Value = x.Room.AreaM2 / la; ws.Cell(r, 6).Style.NumberFormat.Format = "0.0%"; }
                }
                r++;
                ws.Cell(r, 1).SetValue("Sous-total " + level.Key);
                ws.Cell(r, 3).SetValue(level.Count() + " pièce(s)");
                ws.Cell(r, 5).Value = Math.Round(la, 2);
                ws.Cell(r, 5).Style.NumberFormat.Format = Num;
                if (total > 0) { ws.Cell(r, 6).Value = la / total; ws.Cell(r, 6).Style.NumberFormat.Format = "0.0%"; }
                Fill(ws, r, 6, RoomFill, bold: true);
                if (r - 1 >= start) ws.Rows(start, r - 1).Group();
            }
            r++;
            ws.Cell(r, 1).SetValue("TOTAL");
            ws.Cell(r, 5).Value = Math.Round(total, 2);
            Fill(ws, r, 6, LevelFill, bold: true);

            r += 3;
            ws.Cell(r, 1).SetValue("Par service");
            ws.Cell(r, 1).Style.Font.Bold = true;
            ws.Cell(r, 1).Style.Font.FontColor = XLColor.FromHtml(Navy);
            r = Header(ws, r + 1, new[] { "Service", "Pièces", "Surface (m²)", "Part du total" });
            foreach (RoomBookTotal t in book.ByDepartment)
            {
                r++;
                ws.Cell(r, 1).SetValue(t.Key);
                ws.Cell(r, 2).Value = t.Rooms;
                ws.Cell(r, 3).Value = t.AreaM2;
                ws.Cell(r, 3).Style.NumberFormat.Format = Num;
                if (total > 0) { ws.Cell(r, 4).Value = t.AreaM2 / total; ws.Cell(r, 4).Style.NumberFormat.Format = "0.0%"; }
            }
            ws.Column(5).Style.NumberFormat.Format = Num;
            ws.Outline.SummaryVLocation = XLOutlineSummaryVLocation.Bottom;
            Widths(ws, 24, 10, 32, 22, 14, 14);
            ws.SheetView.FreezeRows(3);
            ws.PageSetup.FitToPages(1, 0);
            ws.PageSetup.SetRowsToRepeatAtTop(3, 3);
        }

        // ------------------------------------------------------------------ Buildingbook
        private static void Buildingbook(IXLWorksheet ws, ExportContext ctx)
        {
            Title(ws, "Buildingbook — éléments du bâtiment", 7);
            int r = Header(ws, 3, new[] { "Catégorie", "Type", "Ouvrage", "Niveau", "Éléments", "Quantité", "Unité" });
            List<BuildingBookRow> rows = BuildingBook.Build(ctx.Quantities, ctx.LevelOrder);
            if (rows.Count == 0)
            {
                ws.Cell(r + 1, 1).SetValue("Aucune quantité métrée.");
            }
            foreach (var cat in rows.GroupBy(x => x.Category))
            {
                r++;
                ws.Cell(r, 1).SetValue(cat.Key);
                ws.Cell(r, 5).Value = cat.Sum(x => x.Elements);
                Fill(ws, r, 7, LevelFill, bold: true);
                int start = r + 1;
                foreach (BuildingBookRow x in cat)
                {
                    r++;
                    ws.Cell(r, 2).SetValue(x.Type);
                    ws.Cell(r, 3).SetValue(x.Work + (x.Estimated ? " (estimé)" : string.Empty));
                    ws.Cell(r, 4).SetValue(x.Level);
                    ws.Cell(r, 5).Value = x.Elements;
                    ws.Cell(r, 6).Value = x.Quantity;
                    ws.Cell(r, 7).SetValue(x.Unit.Symbol());
                    if (x.Estimated) ws.Cell(r, 3).Style.Font.FontColor = XLColor.FromHtml("#9A6700");
                }
                if (r >= start) ws.Rows(start, r).Group();
            }
            ws.Column(6).Style.NumberFormat.Format = "#,##0.000";
            ws.Outline.SummaryVLocation = XLOutlineSummaryVLocation.Top;
            Widths(ws, 26, 44, 26, 18, 10, 14, 7);
            ws.SheetView.FreezeRows(3);
            ws.PageSetup.FitToPages(1, 0);
            ws.PageSetup.SetRowsToRepeatAtTop(3, 3);
        }

        // ------------------------------------------------------------------ Lisez-moi
        private static void ReadMe(IXLWorksheet ws, ExportContext ctx, RoomBookResult book)
        {
            string[] lines =
            {
                "DanCI — export façon Roombook",
                "Projet : " + ctx.ProjectTitle + " — export du " + ctx.GeneratedAt.ToString("dd/MM/yyyy HH:mm", Fr),
                "",
                "Trois livres, comme l'extension Roombook / Areabook / Buildingbook d'Autodesk :",
                "• Roombook : chaque niveau, chaque pièce, puis ses postes numérotés (sol, plafond, murs bruts, portes et fenêtres déduites,",
                "  murs nets, plinthe, volume, portes et fenêtres, ouvrages métrés par DanCI). Cliquez sur les « + » et « − » à gauche pour replier.",
                "• Areabook : surface de chaque pièce par niveau, sous-totaux, part du niveau ; puis surfaces par service.",
                "• Buildingbook : toutes les quantités du métré rangées par catégorie, type et niveau.",
                "",
                "D'où viennent les chiffres (colonne « Source ») :",
                "• Revit : valeur calculée par Revit (surface, périmètre, volume, dimensions des portes et fenêtres).",
                "• Calcul : opération simple et écrite dans la colonne « Calcul » (ex. périmètre × hauteur).",
                "• DanCI mesuré / estimé : quantité du métré, la même que dans le BOQ.",
                "",
                "Bon à savoir :",
                "• Rien n'est inventé : une finition non saisie dans la pièce n'est pas affichée ; une porte sans dimensions n'est pas déduite (signalé en rouge).",
                "• Murs bruts = périmètre × hauteur de la pièce ; murs nets = murs bruts − portes et fenêtres de dimensions connues.",
                "• Plinthe = périmètre − largeur des portes (même règle que le métré DanCI).",
                "• Pièces à corriger : " + (book.Problems == 0 ? "aucune." : book.Problems + " (voir les lignes en rouge)."),
                "• Cet export ne remplace rien : le « Carnet des pièces » et le BOQ restent inchangés.",
            };
            for (int i = 0; i < lines.Length; i++) ws.Cell(i + 1, 1).SetValue(lines[i]);
            ws.Cell(1, 1).Style.Font.Bold = true;
            ws.Cell(1, 1).Style.Font.FontSize = 16;
            ws.Cell(1, 1).Style.Font.FontColor = XLColor.FromHtml(Navy);
            ws.Column(1).Width = 130;
        }

        // ------------------------------------------------------------------ outils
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
            return row;
        }

        private static void Row(IXLWorksheet ws, int r, string pos, string text, string calc, double? qty, string unit, string source)
        {
            if (pos != null) ws.Cell(r, 1).SetValue(pos);
            ws.Cell(r, 2).SetValue(text ?? string.Empty);
            if (!string.IsNullOrEmpty(calc)) ws.Cell(r, 3).SetValue(calc);
            if (qty.HasValue) { ws.Cell(r, 4).Value = qty.Value; ws.Cell(r, 4).Style.NumberFormat.Format = Num; }
            if (unit != null) ws.Cell(r, 5).SetValue(unit);
            if (source != null) ws.Cell(r, 6).SetValue(source);
        }

        private static void Row(IXLWorksheet ws, int r, string pos, string text, string calc, int qty, string unit, string source)
        {
            Row(ws, r, pos, text, calc, (double?)qty, unit, source);
            ws.Cell(r, 4).Style.NumberFormat.Format = "0";
        }

        private static void Fill(IXLWorksheet ws, int r, int cols, string color, bool bold = false, double size = 0)
        {
            IXLRange range = ws.Range(r, 1, r, cols);
            if (color != null) range.Style.Fill.BackgroundColor = XLColor.FromHtml(color);
            range.Style.Font.Bold = bold;
            if (size > 0) range.Style.Font.FontSize = size;
        }

        private static void Widths(IXLWorksheet ws, params double[] w)
        {
            for (int i = 0; i < w.Length; i++) ws.Column(i + 1).Width = w[i];
        }

        private static string Finish(string f) => string.IsNullOrWhiteSpace(f) ? string.Empty : " — " + f.Trim();

        private static string F(double v) => v.ToString("0.00", Fr);

        private static double TotalAreaMeasured(this RoomBookResult b) => b.ByLevel.Sum(t => t.AreaM2);
    }
}

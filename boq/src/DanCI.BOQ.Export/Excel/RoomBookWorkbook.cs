using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using ClosedXML.Excel;
using DanCI.BOQ.Core.Rooms;

namespace DanCI.BOQ.Export.Excel
{
    /// <summary>
    /// Classeur « Carnet des pièces » (0.223.0), inspire de Roombook / Areabook / Buildingbook d'Autodesk :
    /// une fiche par piece (surfaces Revit + finitions saisies + ouvrages du metre rattaches a la piece),
    /// totaux par niveau, par finition et par service, et les pieces a corriger. Aucune valeur inventee.
    /// </summary>
    public static class RoomBookWorkbook
    {
        public static readonly string[] SheetNames =
            { "Lisez-moi", "Pièces", "Ouvrages par pièce", "Par niveau", "Par finition", "Par service", "À corriger" };

        private const string Ink = "#16324F";
        private const string Band = "#E8F1F8";

        public static bool CanWrite(ExportContext ctx) => ctx?.Rooms != null && ctx.Rooms.Count > 0;

        public static void Write(ExportContext ctx, string path)
        {
            if (!CanWrite(ctx)) throw new ArgumentException("Aucune pièce lue dans le modèle.");
            RoomBookResult book = RoomBook.Build(ctx.Rooms, ctx.Quantities, ctx.LevelOrder);
            using (var wb = new XLWorkbook())
            {
                ReadMe(wb.AddWorksheet(SheetNames[0]), ctx, book);

                Sheet(wb, SheetNames[1], "T_Pieces",
                    new[] { "Niveau", "Numéro", "Nom", "Service", "Surface (m²)", "Périmètre (m)", "Hauteur (m)", "Volume (m³)",
                            "Murs bruts (m²)", "Finition sol", "Finition murs", "Finition plafond", "Finition plinthe",
                            "Portes", "Fenêtres", "Finitions non renseignées", "État", "Document", "Id Revit" },
                    book.Rows.Select(r => new object[]
                    {
                        r.Room.Level, r.Room.Number, r.Room.Name, r.Room.Department,
                        Num(r.Room.AreaM2), Num(r.Room.PerimeterM), Num(r.Room.HeightM), Num(r.Room.VolumeM3),
                        r.GrossWallAreaM2, r.Room.FinishFloor, r.Room.FinishWall, r.Room.FinishCeiling, r.Room.FinishBase,
                        r.Room.Doors, r.Room.Windows, r.MissingFinishes, r.StateText,
                        string.IsNullOrEmpty(r.Room.SourceDocument) ? "Modèle hôte" : r.Room.SourceDocument, r.Room.ElementId
                    }), totalsOf: new[] { 5, 6, 8, 9 });

                Sheet(wb, SheetNames[2], "T_Ouvrages_piece",
                    new[] { "Niveau", "Numéro", "Nom", "Ouvrage", "Matériau", "Quantité", "Unité", "Fiabilité" },
                    book.Rows.SelectMany(r => r.Finishes.Select(f => new object[]
                    {
                        r.Room.Level, r.Room.Number, r.Room.Name, f.Work, f.Material, f.Value, f.UnitSymbol, f.ReliabilityText
                    })));

                Totals(wb, SheetNames[3], "T_Niveaux", "Niveau", book.ByLevel);
                FinishSheet(wb, book);
                Totals(wb, SheetNames[5], "T_Services", "Service", book.ByDepartment);

                Sheet(wb, SheetNames[6], "T_A_corriger",
                    new[] { "Niveau", "Numéro", "Nom", "Problème", "Que faire", "Document", "Id Revit" },
                    book.Rows.Where(r => r.State != RoomState.Ok).Select(r => new object[]
                    {
                        r.Room.Level, r.Room.Number, r.Room.Name, r.StateText, RoomBook.Remedy(r.State),
                        string.IsNullOrEmpty(r.Room.SourceDocument) ? "Modèle hôte" : r.Room.SourceDocument, r.Room.ElementId
                    }));
                wb.SaveAs(path);
            }
        }

        private static object Num(double v) => v > 0 ? (object)v : null;

        private static void FinishSheet(XLWorkbook wb, RoomBookResult book)
        {
            var rows = new List<object[]>();
            void Add(string face, IEnumerable<RoomBookTotal> totals)
            {
                foreach (RoomBookTotal t in totals) rows.Add(new object[] { face, t.Key, t.Rooms, t.AreaM2, t.PerimeterM });
            }
            Add("Sol", book.ByFloorFinish);
            Add("Murs", book.ByWallFinish);
            Add("Plafond", book.ByCeilingFinish);
            Sheet(wb, SheetNames[4], "T_Finitions",
                new[] { "Face", "Finition (saisie dans la pièce)", "Pièces", "Surface des pièces (m²)", "Périmètre (m)" }, rows);
        }

        private static void Totals(XLWorkbook wb, string sheet, string table, string label, IEnumerable<RoomBookTotal> totals) =>
            Sheet(wb, sheet, table, new[] { label, "Pièces", "Surface (m²)", "Périmètre (m)", "Volume (m³)" },
                totals.Select(t => new object[] { t.Key, t.Rooms, t.AreaM2, t.PerimeterM, Num(t.VolumeM3) }), totalsOf: new[] { 2, 3, 4, 5 });

        /// <summary>Tableau Excel nomme ; <paramref name="totalsOf"/> = colonnes (1-based) totalisees en bas.</summary>
        private static void Sheet(XLWorkbook wb, string sheet, string table, string[] head, IEnumerable<object[]> rows, int[] totalsOf = null)
        {
            IXLWorksheet ws = wb.AddWorksheet(sheet);
            for (int c = 0; c < head.Length; c++) ws.Cell(1, c + 1).Value = head[c];
            int r = 1;
            foreach (object[] row in rows)
            {
                r++;
                for (int c = 0; c < head.Length && c < row.Length; c++) Set(ws.Cell(r, c + 1), row[c]);
            }
            int last = Math.Max(r, 2);
            IXLTable t = ws.Range(1, 1, last, head.Length).CreateTable(table);
            t.Theme = XLTableTheme.TableStyleLight9;
            t.ShowAutoFilter = true;
            if (totalsOf != null && r > 1)
            {
                t.ShowTotalsRow = true;
                t.Field(0).TotalsRowLabel = "Total";
                foreach (int col in totalsOf) t.Field(col - 1).TotalsRowFunction = XLTotalsRowFunction.Sum;
            }
            IXLRange header = ws.Range(1, 1, 1, head.Length);
            header.Style.Font.Bold = true;
            header.Style.Font.FontColor = XLColor.White;
            header.Style.Fill.BackgroundColor = XLColor.FromHtml(Ink);
            header.Style.Alignment.WrapText = true;
            ws.Row(1).Height = 30;
            ws.SheetView.FreezeRows(1);
            ws.Columns(1, head.Length).AdjustToContents(1, Math.Min(last, 300), 8, 48);
        }

        private static void Set(IXLCell cell, object v)
        {
            switch (v)
            {
                case null: return;
                case string s: cell.SetValue(s); break;
                case double d: cell.Value = d; cell.Style.NumberFormat.Format = "#,##0.00"; break;
                case int i: cell.Value = i; break;
                case long l: cell.Value = l; cell.Style.NumberFormat.Format = "0"; break;
                default: cell.SetValue(Convert.ToString(v, CultureInfo.InvariantCulture)); break;
            }
        }

        private static void ReadMe(IXLWorksheet ws, ExportContext ctx, RoomBookResult book)
        {
            var fr = CultureInfo.GetCultureInfo("fr-FR");
            int placed = book.Rows.Count(r => r.State != RoomState.NotPlaced);
            string[] lines =
            {
                "DanCI — Carnet des pièces",
                "Projet : " + ctx.ProjectTitle + " — export du " + ctx.GeneratedAt.ToString("dd/MM/yyyy HH:mm", fr),
                "",
                book.Rows.Count + " pièce(s) lue(s), " + placed + " placée(s) ; surface totale des pièces fermées : " +
                book.ByLevel.Sum(t => t.AreaM2).ToString("#,##0.00", fr) + " m².",
                book.Problems == 0 ? "Aucune pièce à corriger." : book.Problems + " pièce(s) à corriger : voir la feuille « À corriger ».",
                "",
                "Ce que contient ce classeur :",
                "• Pièces : une ligne par pièce — surfaces, périmètre, hauteur et volume calculés par Revit ; finitions saisies dans la pièce.",
                "• Ouvrages par pièce : carrelage, plinthes, enduits, peintures… que DanCI a métrés sur la pièce (mêmes chiffres que le BOQ).",
                "• Par niveau, Par finition, Par service : totaux des pièces fermées.",
                "• À corriger : pièces non placées, non fermées ou au numéro en double, avec ce qu'il faut faire.",
                "",
                "Bon à savoir :",
                "• Rien n'est inventé : une finition non saisie dans Revit reste vide (colonne « Finitions non renseignées »).",
                "• « Murs bruts » = périmètre × hauteur de la pièce, portes et fenêtres NON déduites : un ordre de grandeur, pas un métré.",
                "• Volume vide : le calcul des volumes est peut-être désactivé dans Revit (Surfaces et volumes).",
                "• Ce carnet est informatif : il ne change pas le BOQ.",
            };
            for (int i = 0; i < lines.Length; i++) ws.Cell(i + 1, 1).SetValue(lines[i]);
            ws.Cell(1, 1).Style.Font.Bold = true;
            ws.Cell(1, 1).Style.Font.FontSize = 16;
            ws.Cell(1, 1).Style.Font.FontColor = XLColor.FromHtml(Ink);
            ws.Range(4, 1, 5, 1).Style.Fill.BackgroundColor = XLColor.FromHtml(Band);
            ws.Column(1).Width = 120;
        }
    }
}

using ClosedXML.Excel;
using DanCI.BOQ.Core.Audit;

namespace DanCI.BOQ.Export.Excel
{
    /// <summary>Feuille « Contrôle de la maquette » : note sur 100, verdict et chaque exigence de la charte de modelisation.</summary>
    public static partial class BoqWorkbookWriter
    {
        public const string ModelCheckSheetName = "Contrôle de la maquette";

        private static void ModelCheckSheet(IXLWorksheet ws, ExportContext ctx)
        {
            ModelCheckReport r = ctx.ModelCheck;
            var blue = XLColor.FromHtml("#13294B");
            int[] widths = { 5, 13, 38, 13, 46, 8, 70 };
            for (int c = 0; c < widths.Length; c++) ws.Column(c + 1).Width = widths[c];
            ws.ShowGridLines = false;
            ws.Range(1, 1, 1, 7).Merge().Value = "CONTRÔLE DE LA MAQUETTE — " + ctx.ProjectTitle;
            ws.Cell(1, 1).Style.Font.SetFontName("Segoe UI Light").Font.SetFontSize(18).Font.SetFontColor(blue);
            ws.Row(1).Height = 30;
            ws.Range(2, 1, 2, 3).Merge().Value = "Note : " + r.Score + " / 100";
            ws.Cell(2, 1).Style.Font.SetBold().Font.SetFontSize(14).Font.SetFontColor(blue);
            ws.Range(2, 4, 2, 7).Merge().Value = r.Verdict + "   ·   " + r.ElementCount + " élément(s) analysé(s)   ·   " + r.Failed + " à corriger, " + r.Warnings + " à vérifier";
            ws.Cell(2, 4).Style.Font.SetBold().Font.SetFontColor(XLColor.FromHtml(r.VerdictColor == "#FFC21A" ? "#B07A00" : r.VerdictColor));
            string[] head = { "N°", "Thème", "Exigence de la charte", "État", "Mesure sur la maquette", "Poids", "Comment corriger dans Revit" };
            for (int c = 0; c < head.Length; c++) ws.Cell(4, c + 1).Value = head[c];
            ws.Range(4, 1, 4, 7).Style.Font.SetBold().Font.SetFontColor(XLColor.White).Fill.SetBackgroundColor(blue);
            int row = 5;
            foreach (CharterCheck c in r.Checks)
            {
                ws.Cell(row, 1).Value = c.Rule.Number;
                ws.Cell(row, 2).Value = c.Rule.Theme;
                ws.Cell(row, 3).Value = c.Rule.Title + " — " + c.Rule.Requirement;
                ws.Cell(row, 4).Value = c.StatusLabel;
                ws.Cell(row, 4).Style.Fill.SetBackgroundColor(XLColor.FromHtml(c.StatusColor)).Font.SetBold().Font.SetFontColor(XLColor.FromHtml("#0B1730"))
                    .Alignment.SetHorizontal(XLAlignmentHorizontalValues.Center);
                ws.Cell(row, 5).Value = c.Measure;
                ws.Cell(row, 6).Value = c.Rule.Weight;
                ws.Cell(row, 7).Value = c.Rule.HowToFix;
                ws.Range(row, 1, row, 7).Style.Alignment.SetWrapText().Alignment.SetVertical(XLAlignmentVerticalValues.Top)
                    .Border.SetBottomBorder(XLBorderStyleValues.Thin).Border.SetBottomBorderColor(XLColor.FromHtml("#E3EAF3"));
                row++;
            }
            row++;
            ws.Range(row, 1, row + 1, 7).Merge().Value = "Conforme = tout le poids, à vérifier = la moitié, à corriger = rien. 85 et plus : maquette prête pour le métré ; " +
                "60 à 84 : métré possible, points à vérifier ; moins de 60 : maquette à reprendre. Le contrôle porte sur ce que DanCI lit dans la maquette : " +
                "il ne remplace pas la vérification du métreur et du BET.";
            ws.Range(row, 1, row + 1, 7).Style.Font.SetItalic().Font.SetFontSize(8).Font.SetFontColor(XLColor.Gray).Alignment.SetWrapText();
            ws.SheetView.FreezeRows(4);
            ws.PageSetup.PageOrientation = XLPageOrientation.Landscape;
            ws.PageSetup.FitToPages(1, 0);
        }
    }
}

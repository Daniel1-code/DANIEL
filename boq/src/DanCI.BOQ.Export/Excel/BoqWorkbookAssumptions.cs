using System.Linq;
using ClosedXML.Excel;
using DanCI.BOQ.Core.Validation;

namespace DanCI.BOQ.Export.Excel
{
    /// <summary>Feuille « Hypothèses à valider » : registre de tout ce qui est estime, avec colonnes de visa.</summary>
    public static partial class BoqWorkbookWriter
    {
        public const string AssumptionsSheetName = "Hypothèses à valider";

        private static void AssumptionsSheet(IXLWorksheet ws, ExportContext ctx)
        {
            var items = AssumptionRegister.Build(ctx.Boq, ctx.Configuration, ctx.WorkPlan, ctx.EffectiveSubDetail);
            string cur = ctx.Boq.Currency.ToString();
            int[] widths = { 5, 12, 44, 54, 44, 15, 46, 14, 26, 30 };
            for (int c = 0; c < widths.Length; c++) ws.Column(c + 1).Width = widths[c];
            ws.Range(1, 1, 1, 10).Merge().Value = "HYPOTHÈSES À VALIDER — " + ctx.ProjectTitle;
            ws.Cell(1, 1).Style.Font.SetFontName("Segoe UI Light").Font.SetFontSize(18).Font.SetFontColor(Blue); ws.Row(1).Height = 30;
            int open = items.Count(i => i.IsOpen);
            ws.Range(2, 1, 2, 10).Merge().Value =
                "Tout ce que ce devis ESTIME, en un seul endroit : valeur retenue, où elle intervient, montant HT des articles concernés (" + cur + ") et fichier où la modifier. " +
                open + " point(s) sur " + items.Count + " restent à valider ou à renseigner. Colonnes « Visa » et « Commentaire » à remplir par le maître d'ouvrage ou le contrôleur.";
            ws.Range(2, 1, 2, 10).Style.Font.SetItalic().Font.SetFontColor(XLColor.Gray).Alignment.SetWrapText();
            ws.Row(2).Height = 32;
            string[] head = { "N°", "Domaine", "Hypothèse", "Valeur retenue", "Où elle intervient", "Montant exposé (" + cur + ")", "Où la modifier", "Statut", "Visa (nom, date)", "Commentaire" };
            for (int c = 0; c < head.Length; c++) ws.Cell(4, c + 1).Value = head[c];
            ws.Range(4, 1, 4, 10).Style.Font.SetBold().Font.SetFontColor(XLColor.White).Fill.SetBackgroundColor(XLColor.FromHtml("#13294B")).Alignment.SetWrapText();
            int r = 5;
            foreach (AssumptionItem x in items)
            {
                ws.Cell(r, 1).Value = x.Number;
                ws.Cell(r, 2).Value = x.Domain;
                ws.Cell(r, 3).Value = x.Subject;
                ws.Cell(r, 4).Value = x.Value;
                ws.Cell(r, 5).Value = x.UsedIn;
                if (x.Exposure.HasValue) ws.Cell(r, 6).Value = x.Exposure.Value;
                ws.Cell(r, 7).Value = x.Source;
                ws.Cell(r, 8).Value = x.Status;
                ws.Cell(r, 8).Style.Font.SetBold().Font.SetFontColor(XLColor.FromHtml(x.Status == AssumptionRegister.ToFill ? "#B3261E" : x.IsOpen ? "#C05600" : "#1E7A3C"));
                ws.Range(r, 9, r, 10).Style.Fill.SetBackgroundColor(XLColor.FromHtml("#FFF8E1"));
                ws.Range(r, 1, r, 10).Style.Alignment.SetWrapText().Alignment.SetVertical(XLAlignmentVerticalValues.Top);
                ws.Cell(r, 6).Style.NumberFormat.Format = MoneyFormat;
                ws.Cell(r, 7).Style.Font.SetFontColor(XLColor.Gray).Font.SetFontSize(9);
                r++;
            }
            ws.Range(4, 1, System.Math.Max(4, r - 1), 10).SetAutoFilter();
            ws.SheetView.FreezeRows(4);
        }

        public const string ChecksSheetName = "Contrôles de vraisemblance";

        /// <summary>Ratios de chantier du projet compares aux fourchettes usuelles, bilan des terres, completude.</summary>
        private static void ChecksSheet(IXLWorksheet ws, ExportContext ctx)
        {
            var items = PlausibilityChecks.Build(ctx.Boq);
            int[] widths = { 46, 52, 22, 16, 70 };
            for (int c = 0; c < widths.Length; c++) ws.Column(c + 1).Width = widths[c];
            ws.Range(1, 1, 1, 5).Merge().Value = "CONTRÔLES DE VRAISEMBLANCE DU MÉTRÉ — " + ctx.ProjectTitle;
            ws.Cell(1, 1).Style.Font.SetFontName("Segoe UI Light").Font.SetFontSize(18).Font.SetFontColor(Blue); ws.Row(1).Height = 30;
            int warn = items.Count(i => i.IsWarning);
            ws.Range(2, 1, 2, 5).Merge().Value = "Ratios du projet comparés aux fourchettes usuelles du bâtiment courant. Un ratio hors fourchette n'est pas une erreur : " +
                                                 "c'est un point à regarder. " + (warn == 0 ? "Tous les contrôles sont conformes." : warn + " point(s) à vérifier.");
            ws.Range(2, 1, 2, 5).Style.Font.SetItalic().Font.SetFontColor(XLColor.Gray).Alignment.SetWrapText();
            ws.Row(2).Height = 30;
            string[] head = { "Contrôle", "Valeur du projet", "Fourchette usuelle", "Statut", "Que faire" };
            for (int c = 0; c < head.Length; c++) ws.Cell(4, c + 1).Value = head[c];
            ws.Range(4, 1, 4, 5).Style.Font.SetBold().Font.SetFontColor(XLColor.White).Fill.SetBackgroundColor(XLColor.FromHtml("#13294B"));
            int r = 5;
            foreach (PlausibilityCheck x in items)
            {
                ws.Cell(r, 1).Value = x.Subject;
                ws.Cell(r, 2).Value = x.Value;
                ws.Cell(r, 3).Value = x.UsualRange;
                ws.Cell(r, 4).Value = x.Status;
                ws.Cell(r, 5).Value = x.Advice;
                ws.Cell(r, 4).Style.Font.SetBold().Font.SetFontColor(XLColor.FromHtml(x.Status == PlausibilityChecks.Ok ? "#1E7A3C" : x.IsWarning ? "#C05600" : "#3E4C5E"));
                ws.Range(r, 1, r, 5).Style.Alignment.SetWrapText().Alignment.SetVertical(XLAlignmentVerticalValues.Top);
                r++;
            }
            ws.SheetView.FreezeRows(4);
        }

        public const string MethodSheetName = "Note de méthode";
        public const string CrossCheckSheetName = "Recoupement avec Revit";

        /// <summary>Note de methode : comment ce devis a ete etabli (source, mesure, estimation, conventions, lecture).</summary>
        private static void MethodSheet(IXLWorksheet ws, ExportContext ctx)
        {
            ws.Column(1).Width = 150;
            ws.Cell(1, 1).Value = "NOTE DE MÉTHODE — " + ctx.ProjectTitle;
            ws.Cell(1, 1).Style.Font.SetFontName("Segoe UI Light").Font.SetFontSize(18).Font.SetFontColor(Blue); ws.Row(1).Height = 30;
            int r = 3;
            foreach (var (title, lines) in MethodNote.Build(ctx))
            {
                ws.Cell(r, 1).Value = title.ToUpperInvariant();
                ws.Cell(r, 1).Style.Font.SetBold().Font.SetFontColor(Blue).Fill.SetBackgroundColor(LightBlue);
                r++;
                foreach (string l in lines)
                {
                    ws.Cell(r, 1).Value = "• " + l;
                    ws.Cell(r, 1).Style.Alignment.SetWrapText();
                    r++;
                }
                r++;
            }
        }

        /// <summary>Recoupement : totaux du BOQ / valeurs calculees par Revit, ecart et explication.</summary>
        private static void CrossCheckSheet(IXLWorksheet ws, ExportContext ctx)
        {
            var items = CrossCheck.Build(ctx.Boq, ctx.RevitTotals);
            int[] widths = { 40, 16, 16, 8, 12, 16, 80 };
            for (int c = 0; c < widths.Length; c++) ws.Column(c + 1).Width = widths[c];
            ws.Range(1, 1, 1, 7).Merge().Value = "RECOUPEMENT AVEC REVIT — " + ctx.ProjectTitle;
            ws.Cell(1, 1).Style.Font.SetFontName("Segoe UI Light").Font.SetFontSize(18).Font.SetFontColor(Blue); ws.Row(1).Height = 30;
            ws.Range(2, 1, 2, 7).Merge().Value = "Totaux du BOQ comparés aux valeurs calculées par Revit lui-même (paramètres Volume et Surface des éléments, nombres d'éléments, " +
                                                 "longueurs), maquette hôte. Un écart n'est pas forcément une erreur : il est expliqué.";
            ws.Range(2, 1, 2, 7).Style.Font.SetItalic().Font.SetFontColor(XLColor.Gray).Alignment.SetWrapText();
            ws.Row(2).Height = 30;
            string[] head = { "Contrôle", "BOQ", "Revit", "Unité", "Écart", "Statut", "Explication" };
            for (int c = 0; c < head.Length; c++) ws.Cell(4, c + 1).Value = head[c];
            ws.Range(4, 1, 4, 7).Style.Font.SetBold().Font.SetFontColor(XLColor.White).Fill.SetBackgroundColor(XLColor.FromHtml("#13294B"));
            int r = 5;
            if (items.Count == 0)
            {
                ws.Cell(r, 1).Value = "Aucune valeur de Revit disponible (analyse faite hors Revit ou aucun élément concerné).";
                ws.Cell(r, 1).Style.Font.SetItalic();
            }
            foreach (CrossCheckItem x in items)
            {
                ws.Cell(r, 1).Value = x.Subject;
                ws.Cell(r, 2).Value = x.Boq;
                ws.Cell(r, 3).Value = x.Revit;
                ws.Cell(r, 4).Value = x.Unit;
                ws.Cell(r, 5).FormulaA1 = "IF(C" + r + "<>0,(B" + r + "-C" + r + ")/C" + r + ",\"\")";
                ws.Cell(r, 6).Value = x.Status;
                ws.Cell(r, 7).Value = x.Explanation;
                ws.Range(r, 2, r, 3).Style.NumberFormat.Format = x.Unit == "U" ? "#,##0" : "#,##0.00";
                ws.Cell(r, 5).Style.NumberFormat.Format = "+0.0%;-0.0%;0.0%";
                ws.Cell(r, 6).Style.Font.SetBold().Font.SetFontColor(XLColor.FromHtml(x.Status == CrossCheck.Ok ? "#1E7A3C" : x.IsWarning ? "#B3261E" : "#C05600"));
                ws.Range(r, 1, r, 7).Style.Alignment.SetWrapText().Alignment.SetVertical(XLAlignmentVerticalValues.Top);
                r++;
            }
            ws.SheetView.FreezeRows(4);
        }
    }
}

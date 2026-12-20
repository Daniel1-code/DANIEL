using System;
using System.Globalization;
using System.IO;
using ClosedXML.Excel;
using DanCI.BOQ.Core.Model;
using DanCI.BOQ.Core.Planning;

namespace DanCI.BOQ.Export.Planning
{
    /// <summary>Approvisionnements (0.135.0) : feuille des commandes (dates, statut) et feuille par article.</summary>
    public static class SupplyWorkbook
    {
        private static readonly CultureInfo Fr = CultureInfo.GetCultureInfo("fr-FR");
        private const string Blue = "#13294B";

        /// <summary>Ecrit « &lt;projet&gt;_Approvisionnements.xlsx » dans le dossier donne et renvoie son chemin.</summary>
        public static string Write(string folder, SupplyExportRequest r)
        {
            if (r?.Plan == null) throw new ArgumentNullException(nameof(r));
            Directory.CreateDirectory(folder);
            string path = Path.Combine(folder, r.FileStem + ".xlsx");
            using (var wb = new XLWorkbook())
            {
                IXLWorksheet ws = wb.AddWorksheet("Commandes");
                ws.Cell(1, 1).Value = "APPROVISIONNEMENTS DU CHANTIER";
                ws.Cell(1, 1).Style.Font.SetFontSize(16).Font.SetBold().Font.SetFontColor(XLColor.FromHtml(Blue));
                ws.Cell(2, 1).Value = (r.ProjectTitle ?? string.Empty) + " — situation au " + r.Today.ToString("dd/MM/yyyy", Fr);
                string[] h = { "Commander au plus tard", "Statut", "N°", "Article", "Unité", "Niveau", "Tâche", "Qté métré", "Pertes %", "Qté à commander",
                               "Délai livraison (j)", "Livraison voulue", "Début travaux", "Fournisseur", "Commandé le", "Livré le", "Note" };
                for (int i = 0; i < h.Length; i++) ws.Cell(4, i + 1).Value = h[i];
                ws.Range(4, 1, 4, h.Length).Style.Font.SetBold().Font.SetFontColor(XLColor.White).Fill.SetBackgroundColor(XLColor.FromHtml(Blue));
                int row = 5;
                foreach (SupplyLine l in r.Plan.Lines)
                {
                    if (l.OrderBy.HasValue) ws.Cell(row, 1).Value = l.OrderBy.Value; else ws.Cell(row, 1).Value = "délai à saisir";
                    ws.Cell(row, 2).Value = l.StatusText;
                    ws.Cell(row, 3).Value = l.Code;
                    ws.Cell(row, 4).Value = l.Designation;
                    ws.Cell(row, 5).Value = l.Unit.Symbol();
                    ws.Cell(row, 6).Value = l.Level ?? string.Empty;
                    ws.Cell(row, 7).Value = l.TaskName;
                    ws.Cell(row, 8).Value = l.Quantity;
                    if (l.WastePercent.HasValue) ws.Cell(row, 9).Value = l.WastePercent.Value;
                    ws.Cell(row, 10).FormulaA1 = "ROUND(H" + row + "*(1+I" + row + "/100),3)";
                    if (l.LeadDays.HasValue) ws.Cell(row, 11).Value = l.LeadDays.Value;
                    ws.Cell(row, 12).Value = l.NeedDate;
                    ws.Cell(row, 13).Value = l.WorkStart;
                    ws.Cell(row, 14).Value = l.Supplier ?? string.Empty;
                    if (l.OrderedOn.HasValue) ws.Cell(row, 15).Value = l.OrderedOn.Value;
                    if (l.DeliveredOn.HasValue) ws.Cell(row, 16).Value = l.DeliveredOn.Value;
                    ws.Cell(row, 17).Value = l.Note ?? string.Empty;
                    if (l.Status == SupplyStatus.Late || l.Status == SupplyStatus.DeliveryLate)
                        ws.Range(row, 1, row, 2).Style.Font.SetFontColor(XLColor.FromHtml("#C00000")).Font.SetBold();
                    else if (l.Status == SupplyStatus.NoLeadTime)
                        ws.Cell(row, 11).Style.Fill.SetBackgroundColor(XLColor.FromHtml("#FFF2CC"));
                    row++;
                }
                foreach (int c in new[] { 1, 12, 13, 15, 16 }) ws.Column(c).Style.DateFormat.Format = "dd/MM/yyyy";
                foreach (int c in new[] { 8, 10 }) ws.Column(c).Style.NumberFormat.Format = "#,##0.###";
                ws.Column(1).Width = 14; ws.Column(2).Width = 24; ws.Column(3).Width = 8; ws.Column(4).Width = 40; ws.Column(5).Width = 6;
                ws.Column(6).Width = 12; ws.Column(7).Width = 34; for (int c = 8; c <= 16; c++) ws.Column(c).Width = 13; ws.Column(17).Width = 30;
                row++;
                foreach (string n in r.Plan.Notes)
                {
                    ws.Cell(row, 1).Value = "• " + n;
                    ws.Cell(row, 1).Style.Font.SetItalic();
                    row++;
                }
                ws.SheetView.FreezeRows(4);

                IXLWorksheet wa = wb.AddWorksheet("Par article");
                string[] ha = { "N°", "Article", "Unité", "Qté métré", "Qté à commander", "Livraisons", "Premier besoin", "Première commande au plus tard", "Délai (j)", "Pertes %", "Fournisseur" };
                for (int i = 0; i < ha.Length; i++) wa.Cell(1, i + 1).Value = ha[i];
                wa.Range(1, 1, 1, ha.Length).Style.Font.SetBold().Font.SetFontColor(XLColor.White).Fill.SetBackgroundColor(XLColor.FromHtml(Blue));
                int ra = 2;
                foreach (SupplyArticle a in r.Plan.Articles)
                {
                    wa.Cell(ra, 1).Value = a.Code;
                    wa.Cell(ra, 2).Value = a.Designation;
                    wa.Cell(ra, 3).Value = a.Unit.Symbol();
                    wa.Cell(ra, 4).Value = a.Quantity;
                    wa.Cell(ra, 5).Value = a.OrderQuantity;
                    wa.Cell(ra, 6).Value = a.Deliveries;
                    wa.Cell(ra, 7).Value = a.FirstNeed;
                    if (a.FirstOrderBy.HasValue) wa.Cell(ra, 8).Value = a.FirstOrderBy.Value; else wa.Cell(ra, 8).Value = "délai à saisir";
                    if (a.LeadDays.HasValue) wa.Cell(ra, 9).Value = a.LeadDays.Value;
                    if (a.WastePercent.HasValue) wa.Cell(ra, 10).Value = a.WastePercent.Value;
                    wa.Cell(ra, 11).Value = a.Supplier ?? string.Empty;
                    ra++;
                }
                foreach (int c in new[] { 7, 8 }) wa.Column(c).Style.DateFormat.Format = "dd/MM/yyyy";
                foreach (int c in new[] { 4, 5 }) wa.Column(c).Style.NumberFormat.Format = "#,##0.###";
                wa.Column(1).Width = 8; wa.Column(2).Width = 44; for (int c = 3; c <= 11; c++) wa.Column(c).Width = 15;
                wa.SheetView.FreezeRows(1);
                wb.SaveAs(path);
            }
            return path;
        }
    }
}

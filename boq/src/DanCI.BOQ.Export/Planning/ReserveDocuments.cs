using System;
using System.Globalization;
using System.IO;
using System.Linq;
using ClosedXML.Excel;
using DanCI.BOQ.Core.Planning;
using DanCI.BOQ.Export.Pdf;
using QuestPDF.Fluent;
using QuestPDF.Helpers;
using QuestPDF.Infrastructure;

namespace DanCI.BOQ.Export.Planning
{
    /// <summary>Liste des reserves (0.137.0) : PDF (recapitulatif par entreprise, fiches avec photos, visas) et classeur Excel.</summary>
    public static class ReserveDocuments
    {
        private static readonly CultureInfo Fr = CultureInfo.GetCultureInfo("fr-FR");
        private const string Blue = "#13294B";
        private const string Muted = "#6B7A90";
        private const string LineColor = "#E3EAF3";
        private const int MaxPhotosPerReserve = 4;

        public static (string Pdf, string Excel) Write(string folder, ReserveExportRequest r)
        {
            if (r?.Register == null) throw new ArgumentNullException(nameof(r));
            Directory.CreateDirectory(folder);
            string pdf = Path.Combine(folder, r.FileStem + ".pdf");
            string xlsx = Path.Combine(folder, r.FileStem + ".xlsx");
            File.WriteAllBytes(pdf, Pdf(r));
            WriteWorkbook(xlsx, r);
            return (pdf, xlsx);
        }

        private static string T(string s) => string.IsNullOrWhiteSpace(s) ? "—" : PdfTheme.Clean(s.Trim());
        private static string D(DateTime? d) => d.HasValue ? d.Value.ToString("dd/MM/yyyy", Fr) : "—";
        private static string StatusColor(ReserveRecord x) => x.Status == ReserveStatus.Accepted ? "#2E7D32" : x.Status == ReserveStatus.Lifted ? "#1565C0" : "#C00000";

        private static byte[] Photo(ReserveExportRequest r, string name)
        {
            try
            {
                string p = Path.Combine(r.PhotoFolder, name ?? string.Empty);
                string ext = Path.GetExtension(p).ToLowerInvariant();
                if ((ext == ".jpg" || ext == ".jpeg" || ext == ".png") && File.Exists(p) && new FileInfo(p).Length < 25_000_000) return File.ReadAllBytes(p);
            }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
            return null;
        }

        public static byte[] Pdf(ReserveExportRequest r)
        {
            QuestPDF.Settings.License = LicenseType.Community;
            var list = r.Selected.ToList();
            ReserveSummary s = ReserveBook.Summarize(list, r.Today);
            return Document.Create(doc => doc.Page(page =>
            {
                page.Size(PageSizes.A4);
                page.Margin(14, Unit.Millimetre);
                page.DefaultTextStyle(t => t.FontSize(8.5f).FontColor("#1E2A3B"));
                page.Header().Column(h =>
                {
                    h.Item().Row(row =>
                    {
                        row.RelativeItem().Column(c =>
                        {
                            c.Item().Text("Liste des réserves").Light().FontSize(18).FontColor(Blue);
                            c.Item().Text(PdfTheme.Clean(r.ProjectTitle) + (r.Company == null ? string.Empty : "  ·  Entreprise : " + PdfTheme.Clean(r.Company))).FontSize(9).FontColor(Muted);
                        });
                        row.AutoItem().AlignBottom().Text("Situation au " + r.Today.ToString("dd MMMM yyyy", Fr)).FontSize(8.5f).FontColor(Blue);
                    });
                    h.Item().PaddingTop(3).LineHorizontal(2).LineColor(Blue);
                });
                page.Content().PaddingTop(8).Column(col =>
                {
                    col.Spacing(7);
                    col.Item().Row(row =>
                    {
                        Card(row, "RÉSERVES", s.Total.ToString(Fr));
                        Card(row, "À LEVER", s.Open + (s.Overdue > 0 ? " (dont " + s.Overdue + " en retard)" : string.Empty));
                        Card(row, "LEVÉES, À CONTRÔLER", s.Lifted.ToString(Fr));
                        Card(row, "LEVÉES ACCEPTÉES", s.Accepted.ToString(Fr));
                        Card(row, "BLOQUANTES NON LEVÉES", s.BlockingNotClosed.ToString(Fr), last: true);
                    });
                    if (s.ByCompany.Count > 0 && r.Company == null)
                    {
                        col.Item().Text("Réserves non closes par entreprise : " + string.Join("  ·  ", s.ByCompany.Select(k => PdfTheme.Clean(k.Key) + " : " + k.Value))).FontSize(8).FontColor(Muted);
                    }
                    foreach (ReserveRecord x in list)
                    {
                        col.Item().ShowEntire().Border(0.5f).BorderColor(LineColor).Padding(6).Column(c =>
                        {
                            c.Spacing(3);
                            c.Item().Row(row =>
                            {
                                row.RelativeItem().Text(t =>
                                {
                                    t.Span("R" + x.Number.ToString("000") + "  ").SemiBold().FontSize(10).FontColor(Blue);
                                    t.Span(x.SeverityText).SemiBold().FontColor(x.Severity == ReserveSeverity.Blocking ? "#C00000" : x.Severity == ReserveSeverity.Major ? "#B7791F" : Muted);
                                    t.Span("  ·  " + T(x.Level) + "  ·  " + T(x.Location) + "  ·  lot " + T(x.Lot)).FontColor(Muted);
                                });
                                row.AutoItem().Text(x.StatusText + (x.IsOverdue(r.Today) ? " — EN RETARD" : string.Empty)).SemiBold().FontColor(StatusColor(x));
                            });
                            c.Item().Text(T(x.Description));
                            c.Item().Text("Entreprise : " + T(x.Company) + "   ·   Constatée le " + D(x.Date) + " (" + T(x.Origin) + ")   ·   À lever avant le " + D(x.DueDate)).FontSize(7.5f).FontColor(Muted);
                            if (x.LiftedOn.HasValue || x.AcceptedOn.HasValue)
                                c.Item().Text("Levée le " + D(x.LiftedOn) + (string.IsNullOrWhiteSpace(x.LiftNote) ? string.Empty : " (" + PdfTheme.Clean(x.LiftNote) + ")") +
                                              (x.AcceptedOn.HasValue ? "   ·   Acceptée le " + D(x.AcceptedOn) + " par " + T(x.AcceptedBy) : string.Empty)).FontSize(7.5f).FontColor("#2E7D32");
                            foreach (string rej in x.Rejections) c.Item().Text("Levée refusée le " + PdfTheme.Clean(rej)).FontSize(7.5f).FontColor("#C00000");
                            var photos = x.Photos.Take(MaxPhotosPerReserve).Select(p => Photo(r, p)).Where(b => b != null).ToList();
                            if (photos.Count > 0)
                            {
                                c.Item().PaddingTop(2).Row(row =>
                                {
                                    foreach (byte[] img in photos)
                                    {
                                        row.ConstantItem(118).Height(88).Image(img).FitArea();
                                        row.ConstantItem(6);
                                    }
                                });
                            }
                            if (x.Photos.Count > photos.Count)
                                c.Item().Text((x.Photos.Count - photos.Count) + " photo(s) non reproduite(s) (format non pris en charge, absente ou au-delà de " + MaxPhotosPerReserve + ").").FontSize(7).Italic().FontColor(Muted);
                        });
                    }
                    if (list.Count == 0) col.Item().Text("Aucune réserve.").Italic().FontColor(Muted);
                    col.Item().PaddingTop(14).Row(row =>
                    {
                        foreach (string who in new[] { "L'entreprise", "Le maître d'œuvre", "Le maître d'ouvrage" })
                        {
                            row.RelativeItem().Border(0.5f).BorderColor(LineColor).Padding(6).Height(60).Column(c =>
                            {
                                c.Item().Text(who).SemiBold().FontSize(8);
                                c.Item().Text("Date et signature :").FontSize(7.5f).FontColor(Muted);
                            });
                            if (who != "Le maître d'ouvrage") row.ConstantItem(8);
                        }
                    });
                });
                page.Footer().AlignRight().Text(x =>
                {
                    x.Span("Page ").FontSize(7).FontColor(Muted);
                    x.CurrentPageNumber().FontSize(7).FontColor(Muted);
                    x.Span(" / ").FontSize(7).FontColor(Muted);
                    x.TotalPages().FontSize(7).FontColor(Muted);
                });
            })).GeneratePdf();
        }

        private static void Card(RowDescriptor row, string label, string value, bool last = false)
        {
            row.RelativeItem().Border(0.5f).BorderColor(LineColor).Padding(5).Column(c =>
            {
                c.Item().Text(label).FontSize(6.5f).SemiBold().FontColor(Muted);
                c.Item().Text(value).FontSize(10).SemiBold().FontColor(Blue);
            });
            if (!last) row.ConstantItem(5);
        }

        public static void WriteWorkbook(string path, ReserveExportRequest r)
        {
            using (var wb = new XLWorkbook())
            {
                IXLWorksheet ws = wb.AddWorksheet("Réserves");
                ws.Cell(1, 1).Value = "LISTE DES RÉSERVES — " + (r.ProjectTitle ?? string.Empty) + (r.Company == null ? string.Empty : " — " + r.Company);
                ws.Cell(1, 1).Style.Font.SetFontSize(14).Font.SetBold().Font.SetFontColor(XLColor.FromHtml(Blue));
                ws.Cell(2, 1).Value = "Situation au " + r.Today.ToString("dd/MM/yyyy", Fr);
                string[] h = { "N°", "Constatée le", "Origine", "Niveau", "Localisation", "Lot", "Entreprise", "Description", "Gravité", "À lever avant", "Statut", "En retard",
                               "Levée le", "Note de levée", "Acceptée le", "Acceptée par", "Refus", "Photos", "Éléments Revit" };
                for (int i = 0; i < h.Length; i++) ws.Cell(4, i + 1).Value = h[i];
                ws.Range(4, 1, 4, h.Length).Style.Font.SetBold().Font.SetFontColor(XLColor.White).Fill.SetBackgroundColor(XLColor.FromHtml(Blue));
                int row = 5;
                foreach (ReserveRecord x in r.Selected)
                {
                    ws.Cell(row, 1).Value = "R" + x.Number.ToString("000");
                    ws.Cell(row, 2).Value = x.Date;
                    ws.Cell(row, 3).Value = x.Origin ?? string.Empty;
                    ws.Cell(row, 4).Value = x.Level ?? string.Empty;
                    ws.Cell(row, 5).Value = x.Location ?? string.Empty;
                    ws.Cell(row, 6).Value = x.Lot ?? string.Empty;
                    ws.Cell(row, 7).Value = x.Company ?? string.Empty;
                    ws.Cell(row, 8).Value = x.Description ?? string.Empty;
                    ws.Cell(row, 9).Value = x.SeverityText;
                    if (x.DueDate.HasValue) ws.Cell(row, 10).Value = x.DueDate.Value;
                    ws.Cell(row, 11).Value = x.StatusText;
                    ws.Cell(row, 12).Value = x.IsOverdue(r.Today) ? "oui" : string.Empty;
                    if (x.LiftedOn.HasValue) ws.Cell(row, 13).Value = x.LiftedOn.Value;
                    ws.Cell(row, 14).Value = x.LiftNote ?? string.Empty;
                    if (x.AcceptedOn.HasValue) ws.Cell(row, 15).Value = x.AcceptedOn.Value;
                    ws.Cell(row, 16).Value = x.AcceptedBy ?? string.Empty;
                    ws.Cell(row, 17).Value = string.Join(" | ", x.Rejections);
                    ws.Cell(row, 18).Value = string.Join(", ", x.Photos);
                    ws.Cell(row, 19).Value = string.Join(", ", x.Elements.Select(e => e.ToRef().ToString()));
                    if (x.IsOverdue(r.Today)) ws.Range(row, 11, row, 12).Style.Font.SetFontColor(XLColor.FromHtml("#C00000")).Font.SetBold();
                    row++;
                }
                foreach (int c in new[] { 2, 10, 13, 15 }) ws.Column(c).Style.DateFormat.Format = "dd/MM/yyyy";
                ws.Column(1).Width = 7; ws.Column(2).Width = 11; ws.Column(3).Width = 22; ws.Column(4).Width = 12; ws.Column(5).Width = 22; ws.Column(6).Width = 10;
                ws.Column(7).Width = 22; ws.Column(8).Width = 50; ws.Column(8).Style.Alignment.WrapText = true;
                for (int c = 9; c <= 19; c++) ws.Column(c).Width = 14;
                ws.SheetView.FreezeRows(4);
                if (row > 5) ws.Range(4, 1, row - 1, h.Length).SetAutoFilter();
                wb.SaveAs(path);
            }
        }
    }
}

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
    /// <summary>Journal de chantier (0.136.0) : PDF (une page par jour, visas) et classeur Excel (une ligne par jour, effectifs).</summary>
    public static class SiteDiaryDocuments
    {
        private static readonly CultureInfo Fr = CultureInfo.GetCultureInfo("fr-FR");
        private const string Blue = "#13294B";
        private const string Muted = "#6B7A90";
        private const string LineColor = "#E3EAF3";

        public static (string Pdf, string Excel) Write(string folder, DiaryExportRequest r)
        {
            if (r?.Diary == null) throw new ArgumentNullException(nameof(r));
            Directory.CreateDirectory(folder);
            string pdf = Path.Combine(folder, r.FileStem + ".pdf");
            string xlsx = Path.Combine(folder, r.FileStem + ".xlsx");
            File.WriteAllBytes(pdf, Pdf(r));
            WriteWorkbook(xlsx, r);
            return (pdf, xlsx);
        }

        private static string T(string s) => string.IsNullOrWhiteSpace(s) ? "—" : PdfTheme.Clean(s.Trim());
        private static string Day(DateTime d) => Fr.TextInfo.ToTitleCase(d.ToString("dddd dd MMMM yyyy", Fr));

        public static byte[] Pdf(DiaryExportRequest r)
        {
            QuestPDF.Settings.License = LicenseType.Community;
            var pages = r.Pages.ToList();
            DiarySummary s = r.Summary ?? SiteDiaryBook.Summarize(r.Diary);
            return Document.Create(doc =>
            {
                doc.Page(page =>
                {
                    Setup(page, r);
                    page.Content().PaddingTop(10).Column(col =>
                    {
                        col.Spacing(8);
                        col.Item().Text("Récapitulatif").FontSize(13).SemiBold().FontColor(Blue);
                        col.Item().Table(t =>
                        {
                            t.ColumnsDefinition(c => { c.RelativeColumn(2); c.RelativeColumn(3); });
                            void Row(string a, string b)
                            {
                                t.Cell().BorderBottom(0.5f).BorderColor(LineColor).Padding(3).Text(a).FontColor(Muted);
                                t.Cell().BorderBottom(0.5f).BorderColor(LineColor).Padding(3).Text(b).SemiBold();
                            }
                            Row("Période", pages.Count == 0 ? "—" : pages.First().Date.ToString("dd/MM/yyyy", Fr) + " au " + pages.Last().Date.ToString("dd/MM/yyyy", Fr));
                            Row("Pages du journal", pages.Count + " (dont " + pages.Count(p => p.IsValidated) + " visées)");
                            decimal lost = pages.Sum(p => Math.Max(0m, p.LostHours ?? 0m));
                            decimal hpd = r.Diary.HoursPerDay > 0m ? r.Diary.HoursPerDay : 8m;
                            Row("Heures perdues (intempéries, arrêts)", lost.ToString("0.##", Fr) + " h, soit " + (lost / hpd).ToString("0.##", Fr) + " journée(s) de " + hpd.ToString("0.##", Fr) + " h");
                            Row("Jours avec arrêt", pages.Count(p => (p.LostHours ?? 0m) > 0m).ToString(Fr));
                            var crew = pages.Where(p => p.Workforce > 0).ToList();
                            Row("Effectif moyen / maximum", crew.Count == 0 ? "non renseigné" : crew.Average(p => p.Workforce).ToString("0.#", Fr) + " / " + crew.Max(p => p.Workforce));
                            if (s.MissingDays.Count > 0) Row("Jours ouvrés sans page", s.MissingDays.Count.ToString(Fr));
                        });
                        col.Item().Text("Toutes les informations sont celles saisies dans le journal ; rien n'est déduit ni estimé.").FontSize(7.5f).Italic().FontColor(Muted);
                    });
                    Footer(page);
                });
                foreach (DiaryEntry e in pages)
                {
                    doc.Page(page =>
                    {
                        Setup(page, r);
                        page.Content().PaddingTop(8).Column(col =>
                        {
                            col.Spacing(6);
                            col.Item().Row(row =>
                            {
                                row.RelativeItem().Text(Day(e.Date)).FontSize(14).SemiBold().FontColor(Blue);
                                row.AutoItem().AlignBottom().Text(e.IsValidated ? "Visée par " + PdfTheme.Clean(e.ValidatedBy) + " le " + e.ValidatedOn.Value.ToString("dd/MM/yyyy", Fr) : "Non visée")
                                   .FontSize(8).SemiBold().FontColor(e.IsValidated ? "#2E7D32" : "#B7791F");
                            });
                            col.Item().Row(row =>
                            {
                                Card(row, "MÉTÉO", T(e.Weather) + (string.IsNullOrWhiteSpace(e.Temperature) ? string.Empty : " · " + PdfTheme.Clean(e.Temperature)));
                                Card(row, "HEURES PERDUES", e.LostHours.HasValue ? e.LostHours.Value.ToString("0.##", Fr) + " h" + (string.IsNullOrWhiteSpace(e.StopCause) ? string.Empty : " (" + PdfTheme.Clean(e.StopCause) + ")") : "—");
                                Card(row, "EFFECTIF", e.Workforce > 0 ? e.Workforce + " personne(s)" : "—", last: true);
                            });
                            if (e.Crews.Any(c => c != null && (c.Count > 0 || !string.IsNullOrWhiteSpace(c.Company))))
                            {
                                col.Item().Table(t =>
                                {
                                    t.ColumnsDefinition(c => { c.RelativeColumn(3); c.RelativeColumn(3); c.ConstantColumn(50); });
                                    t.Header(h =>
                                    {
                                        foreach (string x in new[] { "Entreprise / équipe", "Métier", "Nombre" })
                                            h.Cell().Background(Blue).Padding(3).Text(x).FontColor(Colors.White).SemiBold().FontSize(7.5f);
                                    });
                                    foreach (DiaryCrew c in e.Crews.Where(c => c != null))
                                    {
                                        t.Cell().BorderBottom(0.5f).BorderColor(LineColor).Padding(3).Text(T(c.Company));
                                        t.Cell().BorderBottom(0.5f).BorderColor(LineColor).Padding(3).Text(T(c.Trade));
                                        t.Cell().BorderBottom(0.5f).BorderColor(LineColor).Padding(3).AlignRight().Text(c.Count.ToString(Fr));
                                    }
                                });
                            }
                            Block(col, "Travaux réalisés", e.WorkDone);
                            Block(col, "Matériel sur le chantier", e.Equipment);
                            Block(col, "Livraisons", e.Deliveries);
                            Block(col, "Événements, incidents, sécurité", e.Events);
                            Block(col, "Visites", e.Visitors);
                            Block(col, "Instructions, observations", e.Instructions);
                            col.Item().PaddingTop(10).Row(row =>
                            {
                                row.RelativeItem().Border(0.5f).BorderColor(LineColor).Padding(6).Height(55).Column(c =>
                                {
                                    c.Item().Text("Rédigé par : " + T(e.Author)).FontSize(8);
                                    c.Item().Text("Signature :").FontSize(8).FontColor(Muted);
                                });
                                row.ConstantItem(10);
                                row.RelativeItem().Border(0.5f).BorderColor(LineColor).Padding(6).Height(55).Column(c =>
                                {
                                    c.Item().Text("Visa du maître d'œuvre" + (e.IsValidated ? " : " + PdfTheme.Clean(e.ValidatedBy) : string.Empty)).FontSize(8);
                                    c.Item().Text("Signature :").FontSize(8).FontColor(Muted);
                                });
                            });
                        });
                        Footer(page);
                    });
                }
            }).GeneratePdf();
        }

        private static void Setup(PageDescriptor page, DiaryExportRequest r)
        {
            page.Size(PageSizes.A4);
            page.Margin(14, Unit.Millimetre);
            page.DefaultTextStyle(t => t.FontSize(8.5f).FontColor("#1E2A3B"));
            page.Header().Column(h =>
            {
                h.Item().Row(row =>
                {
                    row.RelativeItem().Text("Journal de chantier").Light().FontSize(18).FontColor(Blue);
                    row.AutoItem().AlignBottom().Text(PdfTheme.Clean(r.ProjectTitle)).FontSize(9).FontColor(Muted);
                });
                h.Item().PaddingTop(3).LineHorizontal(2).LineColor(Blue);
            });
        }

        private static void Footer(PageDescriptor page) =>
            page.Footer().AlignRight().Text(x =>
            {
                x.Span("Page ").FontSize(7).FontColor(Muted);
                x.CurrentPageNumber().FontSize(7).FontColor(Muted);
                x.Span(" / ").FontSize(7).FontColor(Muted);
                x.TotalPages().FontSize(7).FontColor(Muted);
            });

        private static void Card(RowDescriptor row, string label, string value, bool last = false)
        {
            row.RelativeItem().Border(0.5f).BorderColor(LineColor).Padding(6).Column(c =>
            {
                c.Item().Text(label).FontSize(6.5f).SemiBold().FontColor(Muted);
                c.Item().Text(value).FontSize(10).SemiBold().FontColor(Blue);
            });
            if (!last) row.ConstantItem(6);
        }

        private static void Block(ColumnDescriptor col, string title, string text)
        {
            if (string.IsNullOrWhiteSpace(text)) return;
            col.Item().Column(c =>
            {
                c.Item().Text(title).FontSize(9).SemiBold().FontColor(Blue);
                c.Item().PaddingLeft(6).Text(PdfTheme.Clean(text.Trim()));
            });
        }

        public static void WriteWorkbook(string path, DiaryExportRequest r)
        {
            using (var wb = new XLWorkbook())
            {
                IXLWorksheet ws = wb.AddWorksheet("Journal");
                ws.Cell(1, 1).Value = "JOURNAL DE CHANTIER — " + (r.ProjectTitle ?? string.Empty);
                ws.Cell(1, 1).Style.Font.SetFontSize(14).Font.SetBold().Font.SetFontColor(XLColor.FromHtml(Blue));
                string[] h = { "Date", "Météo", "Température", "Heures perdues", "Cause", "Effectif", "Travaux réalisés", "Matériel", "Livraisons", "Événements", "Visites", "Instructions", "Rédacteur", "Visée par", "Visée le" };
                for (int i = 0; i < h.Length; i++) ws.Cell(3, i + 1).Value = h[i];
                ws.Range(3, 1, 3, h.Length).Style.Font.SetBold().Font.SetFontColor(XLColor.White).Fill.SetBackgroundColor(XLColor.FromHtml(Blue));
                int row = 4;
                foreach (DiaryEntry e in r.Pages)
                {
                    ws.Cell(row, 1).Value = e.Date;
                    ws.Cell(row, 2).Value = e.Weather ?? string.Empty;
                    ws.Cell(row, 3).Value = e.Temperature ?? string.Empty;
                    if (e.LostHours.HasValue) ws.Cell(row, 4).Value = e.LostHours.Value;
                    ws.Cell(row, 5).Value = e.StopCause ?? string.Empty;
                    ws.Cell(row, 6).Value = e.Workforce;
                    ws.Cell(row, 7).Value = e.WorkDone ?? string.Empty;
                    ws.Cell(row, 8).Value = e.Equipment ?? string.Empty;
                    ws.Cell(row, 9).Value = e.Deliveries ?? string.Empty;
                    ws.Cell(row, 10).Value = e.Events ?? string.Empty;
                    ws.Cell(row, 11).Value = e.Visitors ?? string.Empty;
                    ws.Cell(row, 12).Value = e.Instructions ?? string.Empty;
                    ws.Cell(row, 13).Value = e.Author ?? string.Empty;
                    ws.Cell(row, 14).Value = e.ValidatedBy ?? string.Empty;
                    if (e.ValidatedOn.HasValue) ws.Cell(row, 15).Value = e.ValidatedOn.Value;
                    row++;
                }
                int last = row - 1;
                if (last >= 4)
                {
                    ws.Cell(row, 1).Value = "TOTAL";
                    ws.Cell(row, 4).FormulaA1 = "SUM(D4:D" + last + ")";
                    ws.Cell(row, 6).FormulaA1 = "MAX(F4:F" + last + ")";
                    ws.Cell(row, 7).Value = "← heures perdues (total) et effectif maximum";
                    ws.Range(row, 1, row, 7).Style.Font.SetBold();
                }
                ws.Column(1).Style.DateFormat.Format = "dd/MM/yyyy";
                ws.Column(15).Style.DateFormat.Format = "dd/MM/yyyy";
                ws.Column(1).Width = 12; ws.Column(2).Width = 14; ws.Column(3).Width = 10; ws.Column(4).Width = 10; ws.Column(5).Width = 18; ws.Column(6).Width = 9;
                for (int c = 7; c <= 12; c++) { ws.Column(c).Width = 38; ws.Column(c).Style.Alignment.WrapText = true; }
                ws.Column(13).Width = 16; ws.Column(14).Width = 16; ws.Column(15).Width = 11;
                ws.Range(4, 1, Math.Max(4, last), 15).Style.Alignment.Vertical = XLAlignmentVerticalValues.Top;
                ws.SheetView.FreezeRows(3);

                IXLWorksheet we = wb.AddWorksheet("Effectifs");
                string[] he = { "Date", "Entreprise / équipe", "Métier", "Nombre" };
                for (int i = 0; i < he.Length; i++) we.Cell(1, i + 1).Value = he[i];
                we.Range(1, 1, 1, he.Length).Style.Font.SetBold().Font.SetFontColor(XLColor.White).Fill.SetBackgroundColor(XLColor.FromHtml(Blue));
                int re = 2;
                foreach (DiaryEntry e in r.Pages)
                    foreach (DiaryCrew c in e.Crews.Where(c => c != null))
                    {
                        we.Cell(re, 1).Value = e.Date;
                        we.Cell(re, 2).Value = c.Company ?? string.Empty;
                        we.Cell(re, 3).Value = c.Trade ?? string.Empty;
                        we.Cell(re, 4).Value = c.Count;
                        re++;
                    }
                we.Column(1).Style.DateFormat.Format = "dd/MM/yyyy";
                we.Column(1).Width = 12; we.Column(2).Width = 30; we.Column(3).Width = 22; we.Column(4).Width = 9;
                wb.SaveAs(path);
            }
        }
    }
}

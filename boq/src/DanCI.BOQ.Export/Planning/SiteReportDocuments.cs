using System;
using System.Globalization;
using System.IO;
using System.Linq;
using DanCI.BOQ.Core.Planning;
using DanCI.BOQ.Export.Pdf;
using QuestPDF.Fluent;
using QuestPDF.Helpers;
using QuestPDF.Infrastructure;

namespace DanCI.BOQ.Export.Planning
{
    /// <summary>Rapport de chantier d'une periode (0.141.0) : un PDF qui reprend ce que disent les onglets du chantier.</summary>
    public static class SiteReportDocuments
    {
        private static readonly CultureInfo Fr = CultureInfo.GetCultureInfo("fr-FR");
        private const string Blue = "#13294B";
        private const string Muted = "#6B7A90";
        private const string Red = "#C00000";
        private const string Ink = "#1E2A3B";

        /// <summary>Construit le rapport (lecture seule des onglets) et ecrit le PDF ; renvoie son chemin.</summary>
        public static string Write(string folder, SiteReportRequest r)
        {
            if (r == null) throw new ArgumentNullException(nameof(r));
            Directory.CreateDirectory(folder);
            string pdf = Path.Combine(folder, r.FileStem + ".pdf");
            File.WriteAllBytes(pdf, Pdf(SiteReportBuilder.Build(r)));
            return pdf;
        }

        private static string D(DateTime d) => d.ToString("dd/MM/yyyy", Fr);

        public static byte[] Pdf(SiteReport report)
        {
            QuestPDF.Settings.License = LicenseType.Community;
            return Document.Create(doc => doc.Page(page =>
            {
                page.Size(PageSizes.A4);
                page.Margin(14, Unit.Millimetre);
                page.DefaultTextStyle(t => t.FontSize(8.5f).FontColor(Ink));
                page.Header().Column(h =>
                {
                    h.Item().Row(row =>
                    {
                        row.RelativeItem().Column(c =>
                        {
                            c.Item().Text("Rapport de chantier").Light().FontSize(18).FontColor(Blue);
                            c.Item().Text(PdfTheme.Clean(report.ProjectTitle ?? "Projet")).FontSize(9).FontColor(Muted);
                        });
                        row.AutoItem().AlignBottom().Text("Période du " + D(report.From) + " au " + D(report.To)).FontSize(8.5f).FontColor(Blue);
                    });
                    h.Item().PaddingTop(3).LineHorizontal(2).LineColor(Blue);
                });
                page.Footer().Row(row =>
                {
                    row.RelativeItem().Text("Établi d'après les onglets du projet — aucune valeur n'est estimée.").FontSize(7).FontColor(Muted);
                    row.AutoItem().Text(x =>
                    {
                        x.Span("Page ").FontSize(7).FontColor(Muted);
                        x.CurrentPageNumber().FontSize(7).FontColor(Muted);
                        x.Span(" / ").FontSize(7).FontColor(Muted);
                        x.TotalPages().FontSize(7).FontColor(Muted);
                    });
                });
                page.Content().PaddingTop(8).Column(col =>
                {
                    col.Spacing(6);
                    if (!string.IsNullOrWhiteSpace(report.Author))
                        col.Item().Text("Rédigé par : " + PdfTheme.Clean(report.Author.Trim())).FontColor(Muted);

                    // Points d'attention : toutes les alertes en tete
                    var highlights = report.Highlights;
                    col.Item().Background(highlights.Count > 0 ? "#FDECEC" : "#EAF6EC").Padding(6).Column(c =>
                    {
                        c.Item().Text(highlights.Count > 0 ? "Points d'attention (" + highlights.Count + ")" : "Aucun point d'attention relevé dans les onglets.")
                            .SemiBold().FontColor(highlights.Count > 0 ? Red : "#2E7D32");
                        foreach (string a in highlights) c.Item().PaddingLeft(6).Text("• " + PdfTheme.Clean(a)).FontSize(8);
                    });

                    if (!string.IsNullOrWhiteSpace(report.Comment))
                    {
                        col.Item().PaddingTop(4).BorderBottom(0.5f).BorderColor(Blue).PaddingBottom(2).Text("Commentaire").SemiBold().FontSize(10).FontColor(Blue);
                        col.Item().Text(PdfTheme.Clean(report.Comment.Trim()));
                    }

                    foreach (ReportSection s in report.Sections)
                    {
                        col.Item().PaddingTop(4).BorderBottom(0.5f).BorderColor(Blue).PaddingBottom(2).Text(s.Title).SemiBold().FontSize(10).FontColor(Blue);
                        if (!s.HasData) { col.Item().Text(PdfTheme.Clean(s.Empty)).Italic().FontColor(Muted); continue; }
                        if (s.Figures.Count > 0)
                        {
                            col.Item().Table(tb =>
                            {
                                tb.ColumnsDefinition(cd => { cd.RelativeColumn(); cd.RelativeColumn(); cd.RelativeColumn(); });
                                foreach (ReportFigure f in s.Figures)
                                    tb.Cell().Padding(2).BorderLeft(2).BorderColor(f.Alert ? Red : "#9FB3CC").PaddingLeft(5).Column(c =>
                                    {
                                        c.Item().Text(PdfTheme.Clean(f.Label)).FontSize(7).FontColor(Muted);
                                        c.Item().Text(PdfTheme.Clean(f.Value)).FontSize(10).SemiBold().FontColor(f.Alert ? Red : Ink);
                                    });
                            });
                        }
                        foreach (string line in s.Lines)
                        {
                            bool head = !line.StartsWith(" ", StringComparison.Ordinal);
                            var t = col.Item().PaddingLeft(head ? 0 : 8).Text(PdfTheme.Clean(line.Trim())).FontSize(8);
                            if (head) t.SemiBold();
                            else if (line.Contains("RETARD")) t.FontColor(Red);
                        }
                    }

                    col.Item().PaddingTop(14).Row(row =>
                    {
                        row.RelativeItem().Text("Visa conducteur de travaux :").FontColor(Muted);
                        row.RelativeItem().Text("Visa maître d'œuvre :").FontColor(Muted);
                    });
                });
            })).GeneratePdf();
        }
    }
}

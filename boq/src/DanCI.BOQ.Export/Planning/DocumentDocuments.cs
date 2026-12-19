using System;
using System.Collections.Generic;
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
    /// <summary>Registre des plans et documents (0.143.0) : PDF (synthese, visas en retard, liste) et Excel (Documents, Indices).</summary>
    public static class DocumentDocuments
    {
        private static readonly CultureInfo Fr = CultureInfo.GetCultureInfo("fr-FR");
        private const string Blue = "#13294B";
        private const string Muted = "#6B7A90";
        private const string Red = "#C00000";
        private const string Green = "#2E7D32";
        private const string Amber = "#B7791F";

        public static (string Pdf, string Excel) Write(string folder, DocumentExportRequest r)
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

        public static string VisaColor(DocVisa v) =>
            v == DocVisa.Approved ? Green : v == DocVisa.ApprovedWithComments ? "#1565C0" : v == DocVisa.Rejected ? Red : v == DocVisa.ForInfo ? Muted : Amber;

        public static byte[] Pdf(DocumentExportRequest r)
        {
            QuestPDF.Settings.License = LicenseType.Community;
            DocumentRegisterFile reg = r.Register;
            DocumentSummary s = DocumentBook.Summarize(reg, r.Today);
            var docs = reg.Documents.OrderBy(d => d.Lot ?? "~").ThenBy(d => d.Code ?? "~").ThenBy(d => d.Number).ToList();
            var late = docs.Where(d => d.IsVisaLate(r.Today, reg.VisaDelayDays)).OrderBy(d => d.VisaDue(reg.VisaDelayDays)).ToList();
            return Document.Create(doc => doc.Page(page =>
            {
                page.Size(PageSizes.A4.Landscape());
                page.Margin(12, Unit.Millimetre);
                page.DefaultTextStyle(t => t.FontSize(8).FontColor("#1E2A3B"));
                page.Header().Column(h =>
                {
                    h.Item().Row(row =>
                    {
                        row.RelativeItem().Column(c =>
                        {
                            c.Item().Text("Registre des plans et documents").Light().FontSize(18).FontColor(Blue);
                            c.Item().Text(PdfTheme.Clean(r.ProjectTitle ?? "Projet")).FontSize(9).FontColor(Muted);
                        });
                        row.AutoItem().AlignBottom().Text("Situation au " + r.Today.ToString("dd/MM/yyyy", Fr) +
                            (reg.VisaDelayDays.HasValue ? "  ·  délai de visa " + reg.VisaDelayDays.Value + " j" : "  ·  délai de visa non saisi")).FontSize(8.5f).FontColor(Blue);
                    });
                    h.Item().PaddingTop(3).LineHorizontal(2).LineColor(Blue);
                });
                page.Footer().AlignRight().Text(x =>
                {
                    x.Span("Page ").FontSize(7).FontColor(Muted);
                    x.CurrentPageNumber().FontSize(7).FontColor(Muted);
                    x.Span(" / ").FontSize(7).FontColor(Muted);
                    x.TotalPages().FontSize(7).FontColor(Muted);
                });
                page.Content().PaddingTop(8).Column(col =>
                {
                    col.Spacing(6);
                    col.Item().Row(row =>
                    {
                        void Card(string label, string value, string color)
                        {
                            row.RelativeItem().Padding(2).BorderLeft(2).BorderColor(color).PaddingLeft(6).Column(c =>
                            {
                                c.Item().Text(label).FontSize(7).FontColor(Muted);
                                c.Item().Text(value).FontSize(14).SemiBold().FontColor(color);
                            });
                        }
                        Card("Documents", s.Total.ToString(Fr), Blue);
                        Card("Bons pour exécution", s.ForConstruction.ToString(Fr) + (s.WithComments > 0 ? " (dont " + s.WithComments + " VAO)" : string.Empty), Green);
                        Card("En attente de visa", s.Pending.ToString(Fr), Amber);
                        Card("Visas en retard", reg.VisaDelayDays.HasValue ? s.Late.ToString(Fr) : "délai non saisi", s.Late > 0 ? Red : Muted);
                        Card("Refusés (à reprendre)", s.Rejected.ToString(Fr), s.Rejected > 0 ? Red : Muted);
                    });
                    if (late.Count > 0)
                    {
                        col.Item().Background("#FDECEC").Padding(5).Column(c =>
                        {
                            c.Item().Text("Visas en retard (" + late.Count + ")").SemiBold().FontColor(Red);
                            foreach (ProjectDocument d in late)
                                c.Item().PaddingLeft(6).Text("• " + PdfTheme.Clean(d.Label) + " — indice " + d.Current.Index + " envoyé le " + D(d.Current.IssuedOn) +
                                                             " à " + T(d.Reviewer) + ", visa attendu le " + D(d.VisaDue(reg.VisaDelayDays))).FontSize(8);
                        });
                    }
                    if (docs.Count == 0) { col.Item().Text("Aucun document.").Italic().FontColor(Muted); return; }
                    col.Item().Table(tb =>
                    {
                        tb.ColumnsDefinition(cd =>
                        {
                            cd.ConstantColumn(80); cd.RelativeColumn(4); cd.RelativeColumn(1.6f); cd.ConstantColumn(40); cd.RelativeColumn(1.6f); cd.RelativeColumn(2);
                            cd.ConstantColumn(28); cd.ConstantColumn(52); cd.RelativeColumn(2.4f); cd.ConstantColumn(52); cd.RelativeColumn(3);
                        });
                        foreach (string h in new[] { "Code", "Titre", "Type", "Lot", "Niveau", "Émetteur → viseur", "Ind.", "Envoyé le", "Visa", "Visé le", "Observations" })
                            tb.Cell().BorderBottom(0.5f).BorderColor(Blue).PaddingBottom(2).Text(h).FontSize(7).SemiBold().FontColor(Blue);
                        foreach (ProjectDocument d in docs)
                        {
                            DocRevision cur = d.Current;
                            bool isLate = d.IsVisaLate(r.Today, reg.VisaDelayDays);
                            tb.Cell().PaddingVertical(1.5f).Text(string.IsNullOrWhiteSpace(d.Code) ? "D" + d.Number.ToString("000") : PdfTheme.Clean(d.Code)).FontSize(7.5f).SemiBold();
                            tb.Cell().PaddingVertical(1.5f).Text(T(d.Title)).FontSize(7.5f);
                            tb.Cell().PaddingVertical(1.5f).Text(T(d.Kind)).FontSize(7.5f);
                            tb.Cell().PaddingVertical(1.5f).Text(T(d.Lot)).FontSize(7.5f);
                            tb.Cell().PaddingVertical(1.5f).Text(T(d.Level)).FontSize(7.5f);
                            tb.Cell().PaddingVertical(1.5f).Text(T(d.Author) + " → " + T(d.Reviewer)).FontSize(7.5f);
                            tb.Cell().PaddingVertical(1.5f).Text(cur?.Index ?? "—").FontSize(7.5f).SemiBold();
                            tb.Cell().PaddingVertical(1.5f).Text(D(cur?.IssuedOn)).FontSize(7.5f);
                            tb.Cell().PaddingVertical(1.5f).Text(cur == null ? "—" : cur.VisaText + (isLate ? " — EN RETARD" : string.Empty)).FontSize(7.5f)
                                .FontColor(cur == null ? Muted : isLate ? Red : VisaColor(cur.Visa));
                            tb.Cell().PaddingVertical(1.5f).Text(D(cur?.VisaOn) + (string.IsNullOrWhiteSpace(cur?.VisaBy) ? string.Empty : " " + PdfTheme.Clean(cur.VisaBy))).FontSize(7.5f);
                            tb.Cell().PaddingVertical(1.5f).Text(T(cur?.Comments)).FontSize(7.5f);
                        }
                    });
                    col.Item().PaddingTop(4).Text("VSO : visa sans observation · VAO : visa avec observations (exécutable, observations à reprendre) · REF : refusé. " +
                                                  "Bon pour exécution = dernier indice VSO ou VAO. Tous les visas sont saisis : aucun n'est supposé.").FontSize(7).FontColor(Muted);
                });
            })).GeneratePdf();
        }

        private static void Head(IXLWorksheet ws, int row, string[] h)
        {
            for (int i = 0; i < h.Length; i++) ws.Cell(row, i + 1).Value = h[i];
            ws.Range(row, 1, row, h.Length).Style.Font.SetBold().Font.SetFontColor(XLColor.White).Fill.SetBackgroundColor(XLColor.FromHtml(Blue));
            ws.SheetView.FreezeRows(row);
        }

        public static void WriteWorkbook(string path, DocumentExportRequest r)
        {
            DocumentRegisterFile reg = r.Register;
            using (var wb = new XLWorkbook())
            {
                IXLWorksheet ds = wb.AddWorksheet("Documents");
                ds.Cell(1, 1).Value = "REGISTRE DES DOCUMENTS — " + (r.ProjectTitle ?? string.Empty) + " — au " + r.Today.ToString("dd/MM/yyyy", Fr);
                ds.Cell(1, 1).Style.Font.SetFontSize(14).Font.SetBold().Font.SetFontColor(XLColor.FromHtml(Blue));
                string[] h = { "N°", "Code", "Titre", "Type", "Lot", "Niveau", "Émetteur", "Viseur", "Dernier indice", "Envoyé le", "Visa", "Visé par", "Visé le",
                               "Observations", "Visa attendu le", "En retard", "Bon pour exécution" };
                Head(ds, 3, h);
                int row = 4;
                foreach (ProjectDocument d in reg.Documents.OrderBy(x => x.Number))
                {
                    DocRevision cur = d.Current;
                    ds.Cell(row, 1).Value = "D" + d.Number.ToString("000");
                    ds.Cell(row, 2).Value = d.Code ?? string.Empty;
                    ds.Cell(row, 3).Value = d.Title ?? string.Empty;
                    ds.Cell(row, 4).Value = d.Kind ?? string.Empty;
                    ds.Cell(row, 5).Value = d.Lot ?? string.Empty;
                    ds.Cell(row, 6).Value = d.Level ?? string.Empty;
                    ds.Cell(row, 7).Value = d.Author ?? string.Empty;
                    ds.Cell(row, 8).Value = d.Reviewer ?? string.Empty;
                    if (cur != null)
                    {
                        ds.Cell(row, 9).Value = cur.Index ?? string.Empty;
                        ds.Cell(row, 10).Value = cur.IssuedOn;
                        ds.Cell(row, 11).Value = cur.VisaText;
                        ds.Cell(row, 12).Value = cur.VisaBy ?? string.Empty;
                        if (cur.VisaOn.HasValue) ds.Cell(row, 13).Value = cur.VisaOn.Value;
                        ds.Cell(row, 14).Value = cur.Comments ?? string.Empty;
                        ds.Cell(row, 11).Style.Font.SetFontColor(XLColor.FromHtml(VisaColor(cur.Visa)));
                    }
                    if (d.VisaDue(reg.VisaDelayDays) is DateTime due) ds.Cell(row, 15).Value = due;
                    ds.Cell(row, 16).Value = d.IsVisaLate(r.Today, reg.VisaDelayDays) ? "oui" : string.Empty;
                    ds.Cell(row, 17).Value = d.IsForConstruction ? "oui" : string.Empty;
                    row++;
                }
                foreach (int c in new[] { 10, 13, 15 }) ds.Column(c).Style.DateFormat.Format = "dd/MM/yyyy";
                ds.Columns(1, h.Length).Width = 13;
                ds.Column(3).Width = 36; ds.Column(14).Width = 40;
                if (row > 4) ds.Range(3, 1, row - 1, h.Length).SetAutoFilter();

                IXLWorksheet rs = wb.AddWorksheet("Indices");
                rs.Cell(1, 1).Value = "HISTORIQUE DES INDICES — " + (r.ProjectTitle ?? string.Empty);
                rs.Cell(1, 1).Style.Font.SetFontSize(14).Font.SetBold().Font.SetFontColor(XLColor.FromHtml(Blue));
                string[] rh = { "N°", "Code", "Titre", "Indice", "Envoyé le", "Objet", "Visa", "Visé par", "Visé le", "Observations" };
                Head(rs, 3, rh);
                row = 4;
                foreach (ProjectDocument d in reg.Documents.OrderBy(x => x.Number))
                {
                    foreach (DocRevision v in d.Revisions)
                    {
                        rs.Cell(row, 1).Value = "D" + d.Number.ToString("000");
                        rs.Cell(row, 2).Value = d.Code ?? string.Empty;
                        rs.Cell(row, 3).Value = d.Title ?? string.Empty;
                        rs.Cell(row, 4).Value = v.Index ?? string.Empty;
                        rs.Cell(row, 5).Value = v.IssuedOn;
                        rs.Cell(row, 6).Value = v.Note ?? string.Empty;
                        rs.Cell(row, 7).Value = v.VisaText;
                        rs.Cell(row, 8).Value = v.VisaBy ?? string.Empty;
                        if (v.VisaOn.HasValue) rs.Cell(row, 9).Value = v.VisaOn.Value;
                        rs.Cell(row, 10).Value = v.Comments ?? string.Empty;
                        row++;
                    }
                }
                foreach (int c in new[] { 5, 9 }) rs.Column(c).Style.DateFormat.Format = "dd/MM/yyyy";
                rs.Columns(1, rh.Length).Width = 13;
                rs.Column(3).Width = 36; rs.Column(6).Width = 30; rs.Column(10).Width = 40;
                if (row > 4) rs.Range(3, 1, row - 1, rh.Length).SetAutoFilter();
                wb.SaveAs(path);
            }
        }
    }
}

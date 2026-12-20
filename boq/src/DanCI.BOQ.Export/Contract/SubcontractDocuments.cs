using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using ClosedXML.Excel;
using DanCI.BOQ.Core.Contract;
using DanCI.BOQ.Export.Pdf;
using QuestPDF.Fluent;
using QuestPDF.Helpers;
using QuestPDF.Infrastructure;

namespace DanCI.BOQ.Export.Contract
{
    /// <summary>Suivi des sous-traitants (0.138.0) : PDF (synthese, alertes, fiche par contrat avec ses decomptes) et classeur Excel.</summary>
    public static class SubcontractDocuments
    {
        private static readonly CultureInfo Fr = CultureInfo.GetCultureInfo("fr-FR");
        private const string Blue = "#13294B";
        private const string Muted = "#6B7A90";
        private const string LineColor = "#E3EAF3";
        private const string Red = "#C00000";

        public static (string Pdf, string Excel) Write(string folder, SubcontractExportRequest r)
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
        private static string M(decimal v, string cur) => v.ToString("N2", Fr) + (string.IsNullOrWhiteSpace(cur) ? string.Empty : " " + cur);
        private static string M(decimal? v, string cur) => v.HasValue ? M(v.Value, cur) : "à saisir";

        public static byte[] Pdf(SubcontractExportRequest r)
        {
            QuestPDF.Settings.License = LicenseType.Community;
            List<Subcontract> list = r.Register.Contracts.OrderBy(c => c.Number).ToList();
            SubcontractSummary s = SubcontractBook.Summarize(list, r.Today);
            string cur = r.Currency;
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
                            c.Item().Text("Suivi des sous-traitants").Light().FontSize(18).FontColor(Blue);
                            c.Item().Text(PdfTheme.Clean(r.ProjectTitle)).FontSize(9).FontColor(Muted);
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
                        Card(row, "CONTRATS (HT)", M(s.Contracted, cur) + (s.WithoutAmount > 0 ? "  + " + s.WithoutAmount + " à saisir" : string.Empty));
                        Card(row, "EXÉCUTÉ (HT)", M(s.Executed, cur));
                        Card(row, "PAYÉ", M(s.Paid, cur));
                        Card(row, "RESTE À PAYER", M(s.Unpaid, cur));
                        Card(row, "RETENUES DE GARANTIE", M(s.RetentionHeld, cur), last: true);
                    });
                    if (s.Alerts.Count > 0)
                    {
                        col.Item().Border(0.5f).BorderColor(LineColor).Padding(6).Column(c =>
                        {
                            c.Item().Text("Points d'attention").SemiBold().FontColor(Blue);
                            foreach (SubcontractAlert a in s.Alerts)
                                c.Item().Text("• " + PdfTheme.Clean(a.Text)).FontSize(8).FontColor(a.IsSerious ? Red : "#B7791F");
                        });
                    }
                    foreach (Subcontract x in list)
                    {
                        col.Item().ShowEntire().Border(0.5f).BorderColor(LineColor).Padding(6).Column(c =>
                        {
                            c.Spacing(3);
                            c.Item().Row(row =>
                            {
                                row.RelativeItem().Text(t =>
                                {
                                    t.Span("ST" + x.Number.ToString("00") + "  ").SemiBold().FontSize(10).FontColor(Blue);
                                    t.Span(T(x.Company)).SemiBold().FontSize(10);
                                    t.Span("  ·  " + T(x.Trade) + (x.Lots.Count > 0 ? "  ·  lots " + PdfTheme.Clean(string.Join(", ", x.Lots)) : string.Empty)).FontColor(Muted);
                                });
                                row.AutoItem().Text(x.StatusText).SemiBold().FontColor(x.Status == SubcontractStatus.Terminated ? Red : Blue);
                            });
                            if (!string.IsNullOrWhiteSpace(x.Scope)) c.Item().Text(T(x.Scope));
                            c.Item().Text("Contact : " + T(x.Contact) + "  ·  " + T(x.Phone) + "  ·  " + T(x.Email)).FontSize(7.5f).FontColor(Muted);
                            c.Item().Text("Montant : " + M(x.ContractAmount, cur) + "  ·  Avenants : " + M(x.AmendmentsAmount, cur) + "  ·  Actualisé : " + M(x.UpdatedAmount, cur) +
                                          "  ·  Retenue : " + x.RetentionPercent.ToString("0.##", Fr) + " %  ·  Avance : " + M(x.AdvanceAmount, cur) +
                                          "  ·  Paiement à " + (x.PaymentDelayDays.HasValue ? x.PaymentDelayDays + " jours" : "—")).FontSize(7.5f);
                            c.Item().Text("Signé le " + D(x.SignedOn) + "  ·  Du " + D(x.Start) + " au " + D(x.End) + "  ·  Agréé le " + D(x.ApprovedOn) +
                                          "  ·  Assurance valable jusqu'au " + D(x.InsuranceUntil)).FontSize(7.5f).FontColor(Muted);
                            if (x.Statements.Count > 0)
                            {
                                c.Item().PaddingTop(2).Table(tb =>
                                {
                                    tb.ColumnsDefinition(cd =>
                                    {
                                        cd.ConstantColumn(26); cd.ConstantColumn(52); cd.RelativeColumn(); cd.RelativeColumn(); cd.RelativeColumn(); cd.RelativeColumn();
                                        cd.ConstantColumn(56); cd.ConstantColumn(52); cd.RelativeColumn();
                                    });
                                    foreach (string head in new[] { "N°", "Date", "Cumul exécuté", "Retenue cumulée", "Avance remb. cum.", "Net à payer", "Échéance", "Payé le", "Montant payé" })
                                        tb.Cell().BorderBottom(0.5f).BorderColor(Blue).PaddingBottom(2).Text(head).FontSize(7).SemiBold().FontColor(Blue);
                                    foreach (SubcontractStatement st in x.Statements.OrderBy(q => q.Number))
                                    {
                                        bool late = x.IsLate(st, r.Today);
                                        tb.Cell().Text(st.Number.ToString(Fr)).FontSize(7.5f);
                                        tb.Cell().Text(D(st.Date)).FontSize(7.5f);
                                        tb.Cell().AlignRight().Text(M(st.CumulativeWorks, null)).FontSize(7.5f);
                                        tb.Cell().AlignRight().Text(M(st.CumulativeRetention, null)).FontSize(7.5f);
                                        tb.Cell().AlignRight().Text(M(st.CumulativeAdvanceRepaid, null)).FontSize(7.5f);
                                        tb.Cell().AlignRight().Text(M(st.NetDue, null)).FontSize(7.5f).SemiBold();
                                        tb.Cell().PaddingLeft(4).Text(D(x.DueDate(st)) + (late ? " !" : string.Empty)).FontSize(7.5f).FontColor(late ? Red : "#1E2A3B");
                                        tb.Cell().Text(D(st.PaidOn)).FontSize(7.5f);
                                        tb.Cell().AlignRight().Text(st.IsPaid ? M(st.PaidAmount ?? st.NetDue, null) : "—").FontSize(7.5f);
                                    }
                                });
                            }
                            c.Item().Text("Exécuté : " + M(x.Executed, cur) + (x.ExecutedShare.HasValue ? " (" + (x.ExecutedShare.Value * 100m).ToString("0.#", Fr) + " %)" : string.Empty) +
                                          "  ·  Payé : " + M(x.TotalPaid, cur) + "  ·  Reste à payer : " + M(x.Unpaid, cur) + "  ·  Retenue détenue : " + M(x.RetentionHeld, cur))
                                .FontSize(8).SemiBold().FontColor(Blue);
                            if (!string.IsNullOrWhiteSpace(x.Note)) c.Item().Text("Note : " + PdfTheme.Clean(x.Note)).FontSize(7.5f).Italic().FontColor(Muted);
                        });
                    }
                    if (list.Count == 0) col.Item().Text("Aucun contrat de sous-traitance.").Italic().FontColor(Muted);
                    col.Item().PaddingTop(4).Text("Montants saisis par l'utilisateur ; rien n'est déduit du devis. L'avance versée est remboursée au prorata de l'exécution.")
                        .FontSize(7).Italic().FontColor(Muted);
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
                c.Item().Text(value).FontSize(9.5f).SemiBold().FontColor(Blue);
            });
            if (!last) row.ConstantItem(5);
        }

        private static void Header(IXLWorksheet ws, int row, string[] h)
        {
            for (int i = 0; i < h.Length; i++) ws.Cell(row, i + 1).Value = h[i];
            ws.Range(row, 1, row, h.Length).Style.Font.SetBold().Font.SetFontColor(XLColor.White).Fill.SetBackgroundColor(XLColor.FromHtml(Blue));
        }

        public static void WriteWorkbook(string path, SubcontractExportRequest r)
        {
            List<Subcontract> list = r.Register.Contracts.OrderBy(c => c.Number).ToList();
            const string money = "#,##0.00";
            using (var wb = new XLWorkbook())
            {
                IXLWorksheet ws = wb.AddWorksheet("Contrats");
                ws.Cell(1, 1).Value = "SOUS-TRAITANTS — " + (r.ProjectTitle ?? string.Empty);
                ws.Cell(1, 1).Style.Font.SetFontSize(14).Font.SetBold().Font.SetFontColor(XLColor.FromHtml(Blue));
                ws.Cell(2, 1).Value = "Situation au " + r.Today.ToString("dd/MM/yyyy", Fr) + (string.IsNullOrWhiteSpace(r.Currency) ? string.Empty : " — montants en " + r.Currency + " HT");
                string[] h = { "N°", "Entreprise", "Métier", "Lots", "Objet", "Contact", "Téléphone", "E-mail", "Montant HT", "Avenants HT", "Montant actualisé", "Retenue %",
                               "Avance HT", "Délai paiement (j)", "Signé le", "Début", "Fin", "Agréé le", "Assurance jusqu'au", "Statut", "Exécuté HT", "% exécuté",
                               "Payé", "Reste à payer", "Retenue détenue", "Alertes", "Note" };
                Header(ws, 4, h);
                int row = 5;
                foreach (Subcontract x in list)
                {
                    ws.Cell(row, 1).Value = "ST" + x.Number.ToString("00");
                    ws.Cell(row, 2).Value = x.Company ?? string.Empty;
                    ws.Cell(row, 3).Value = x.Trade ?? string.Empty;
                    ws.Cell(row, 4).Value = string.Join(", ", x.Lots);
                    ws.Cell(row, 5).Value = x.Scope ?? string.Empty;
                    ws.Cell(row, 6).Value = x.Contact ?? string.Empty;
                    ws.Cell(row, 7).Value = x.Phone ?? string.Empty;
                    ws.Cell(row, 8).Value = x.Email ?? string.Empty;
                    if (x.ContractAmount.HasValue) ws.Cell(row, 9).Value = x.ContractAmount.Value;
                    ws.Cell(row, 10).Value = x.AmendmentsAmount;
                    if (x.UpdatedAmount.HasValue) ws.Cell(row, 11).Value = x.UpdatedAmount.Value;
                    ws.Cell(row, 12).Value = x.RetentionPercent;
                    ws.Cell(row, 13).Value = x.AdvanceAmount;
                    if (x.PaymentDelayDays.HasValue) ws.Cell(row, 14).Value = x.PaymentDelayDays.Value;
                    if (x.SignedOn.HasValue) ws.Cell(row, 15).Value = x.SignedOn.Value;
                    if (x.Start.HasValue) ws.Cell(row, 16).Value = x.Start.Value;
                    if (x.End.HasValue) ws.Cell(row, 17).Value = x.End.Value;
                    if (x.ApprovedOn.HasValue) ws.Cell(row, 18).Value = x.ApprovedOn.Value;
                    if (x.InsuranceUntil.HasValue) ws.Cell(row, 19).Value = x.InsuranceUntil.Value;
                    ws.Cell(row, 20).Value = x.StatusText;
                    ws.Cell(row, 21).Value = x.Executed;
                    if (x.ExecutedShare.HasValue) ws.Cell(row, 22).Value = x.ExecutedShare.Value;
                    ws.Cell(row, 23).Value = x.TotalPaid;
                    ws.Cell(row, 24).Value = x.Unpaid;
                    ws.Cell(row, 25).Value = x.RetentionHeld;
                    List<SubcontractAlert> alerts = SubcontractBook.Alerts(x, r.Today);
                    ws.Cell(row, 26).Value = string.Join(" | ", alerts.Select(a => a.Text));
                    if (alerts.Any(a => a.IsSerious)) ws.Cell(row, 26).Style.Font.SetFontColor(XLColor.FromHtml(Red));
                    ws.Cell(row, 27).Value = x.Note ?? string.Empty;
                    row++;
                }
                foreach (int c in new[] { 9, 10, 11, 13, 21, 23, 24, 25 }) ws.Column(c).Style.NumberFormat.Format = money;
                foreach (int c in new[] { 15, 16, 17, 18, 19 }) ws.Column(c).Style.DateFormat.Format = "dd/MM/yyyy";
                ws.Column(22).Style.NumberFormat.Format = "0.0%";
                ws.Columns(1, h.Length).Width = 14;
                ws.Column(1).Width = 7; ws.Column(2).Width = 24; ws.Column(5).Width = 30; ws.Column(26).Width = 50; ws.Column(27).Width = 30;
                ws.SheetView.FreezeRows(4);
                if (row > 5) ws.Range(4, 1, row - 1, h.Length).SetAutoFilter();

                IXLWorksheet ds = wb.AddWorksheet("Décomptes");
                ds.Cell(1, 1).Value = "DÉCOMPTES DES SOUS-TRAITANTS — " + (r.ProjectTitle ?? string.Empty);
                ds.Cell(1, 1).Style.Font.SetFontSize(14).Font.SetBold().Font.SetFontColor(XLColor.FromHtml(Blue));
                string[] dh = { "Contrat", "Entreprise", "N°", "Date", "Cumul exécuté HT", "Retenue cumulée", "Avance remboursée cumulée", "Net à payer", "Échéance",
                                "Payé le", "Montant payé", "En retard", "Note" };
                Header(ds, 3, dh);
                int dr = 4;
                foreach (Subcontract x in list)
                {
                    foreach (SubcontractStatement st in x.Statements.OrderBy(q => q.Number))
                    {
                        ds.Cell(dr, 1).Value = "ST" + x.Number.ToString("00");
                        ds.Cell(dr, 2).Value = x.Company ?? string.Empty;
                        ds.Cell(dr, 3).Value = st.Number;
                        ds.Cell(dr, 4).Value = st.Date;
                        ds.Cell(dr, 5).Value = st.CumulativeWorks;
                        ds.Cell(dr, 6).Value = st.CumulativeRetention;
                        ds.Cell(dr, 7).Value = st.CumulativeAdvanceRepaid;
                        ds.Cell(dr, 8).Value = st.NetDue;
                        DateTime? due = x.DueDate(st);
                        if (due.HasValue) ds.Cell(dr, 9).Value = due.Value;
                        if (st.PaidOn.HasValue) ds.Cell(dr, 10).Value = st.PaidOn.Value;
                        if (st.IsPaid) ds.Cell(dr, 11).Value = st.PaidAmount ?? st.NetDue;
                        bool late = x.IsLate(st, r.Today);
                        ds.Cell(dr, 12).Value = late ? "oui" : string.Empty;
                        if (late) ds.Range(dr, 9, dr, 12).Style.Font.SetFontColor(XLColor.FromHtml(Red)).Font.SetBold();
                        ds.Cell(dr, 13).Value = st.Note ?? string.Empty;
                        dr++;
                    }
                }
                foreach (int c in new[] { 5, 6, 7, 8, 11 }) ds.Column(c).Style.NumberFormat.Format = money;
                foreach (int c in new[] { 4, 9, 10 }) ds.Column(c).Style.DateFormat.Format = "dd/MM/yyyy";
                ds.Columns(1, dh.Length).Width = 15;
                ds.Column(2).Width = 24; ds.Column(3).Width = 6;
                ds.SheetView.FreezeRows(3);
                if (dr > 4) ds.Range(3, 1, dr - 1, dh.Length).SetAutoFilter();
                wb.SaveAs(path);
            }
        }
    }
}

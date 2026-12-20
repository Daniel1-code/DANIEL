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
    /// <summary>Risques et reunions (0.139.0) : compte rendu de reunion (PDF) ; registre des risques et actions (PDF + Excel).</summary>
    public static class MeetingRiskDocuments
    {
        private static readonly CultureInfo Fr = CultureInfo.GetCultureInfo("fr-FR");
        private const string Blue = "#13294B";
        private const string Muted = "#6B7A90";
        private const string LineColor = "#E3EAF3";
        private const string Red = "#C00000";

        /// <summary>Ecrit le compte rendu (PDF seul, Excel = null) ou le registre (PDF + Excel).</summary>
        public static (string Pdf, string Excel) Write(string folder, MeetingRiskExportRequest r)
        {
            if (r?.Register == null) throw new ArgumentNullException(nameof(r));
            Directory.CreateDirectory(folder);
            string pdf = Path.Combine(folder, r.FileStem + ".pdf");
            if (r.MeetingNumber.HasValue)
            {
                Meeting m = r.Register.MeetingOf(r.MeetingNumber) ?? throw new InvalidOperationException("Réunion n° " + r.MeetingNumber + " introuvable.");
                File.WriteAllBytes(pdf, MinutesPdf(r, m));
                return (pdf, null);
            }
            string xlsx = Path.Combine(folder, r.FileStem + ".xlsx");
            File.WriteAllBytes(pdf, RegisterPdf(r));
            WriteWorkbook(xlsx, r);
            return (pdf, xlsx);
        }

        private static string T(string s) => string.IsNullOrWhiteSpace(s) ? "—" : PdfTheme.Clean(s.Trim());
        private static string D(DateTime? d) => d.HasValue ? d.Value.ToString("dd/MM/yyyy", Fr) : "—";
        private static string LevelColor(int score) => score >= 12 ? Red : score >= 8 ? "#B7791F" : score >= 4 ? "#1565C0" : "#2E7D32";

        private static void Header(PageDescriptor page, string title, string subtitle, string right)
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
                        c.Item().Text(title).Light().FontSize(18).FontColor(Blue);
                        c.Item().Text(subtitle).FontSize(9).FontColor(Muted);
                    });
                    row.AutoItem().AlignBottom().Text(right).FontSize(8.5f).FontColor(Blue);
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
        }

        private static void Section(ColumnDescriptor col, string title) =>
            col.Item().PaddingTop(4).BorderBottom(0.5f).BorderColor(Blue).PaddingBottom(2).Text(title).SemiBold().FontSize(10).FontColor(Blue);

        private static void ActionTable(ColumnDescriptor col, MeetingRiskRegister reg, IEnumerable<ActionItem> actions, DateTime today)
        {
            var list = actions.ToList();
            if (list.Count == 0) { col.Item().Text("Aucune action.").Italic().FontColor(Muted); return; }
            col.Item().Table(tb =>
            {
                tb.ColumnsDefinition(cd => { cd.ConstantColumn(30); cd.RelativeColumn(4); cd.RelativeColumn(2); cd.ConstantColumn(55); cd.ConstantColumn(70); cd.ConstantColumn(45); });
                foreach (string h in new[] { "N°", "Action", "Responsable", "Échéance", "Statut", "Origine" })
                    tb.Cell().BorderBottom(0.5f).BorderColor(Blue).PaddingBottom(2).Text(h).FontSize(7).SemiBold().FontColor(Blue);
                foreach (ActionItem a in list)
                {
                    bool late = a.IsOverdue(today);
                    tb.Cell().PaddingVertical(1.5f).Text("A" + a.Number.ToString("000")).FontSize(7.5f);
                    tb.Cell().PaddingVertical(1.5f).Text(T(a.Text) + (string.IsNullOrWhiteSpace(a.Note) ? string.Empty : " — " + PdfTheme.Clean(a.Note))).FontSize(7.5f);
                    tb.Cell().PaddingVertical(1.5f).Text(T(a.Owner) + (string.IsNullOrWhiteSpace(a.Company) ? string.Empty : " (" + PdfTheme.Clean(a.Company) + ")")).FontSize(7.5f);
                    tb.Cell().PaddingVertical(1.5f).Text(D(a.DueDate)).FontSize(7.5f).FontColor(late ? Red : "#1E2A3B");
                    tb.Cell().PaddingVertical(1.5f).Text(a.StatusText + (late ? " — EN RETARD" : a.DoneOn.HasValue ? " le " + D(a.DoneOn) : string.Empty)).FontSize(7.5f)
                        .FontColor(late ? Red : a.Status == ActionStatus.Done ? "#2E7D32" : "#1E2A3B");
                    string origin = (a.MeetingNumber.HasValue ? "R" + a.MeetingNumber.Value.ToString("00") : string.Empty) +
                                    (a.RiskNumber.HasValue ? (a.MeetingNumber.HasValue ? " " : string.Empty) + "K" + a.RiskNumber.Value.ToString("00") : string.Empty);
                    tb.Cell().PaddingVertical(1.5f).Text(origin.Length == 0 ? "—" : origin).FontSize(7.5f).FontColor(Muted);
                }
            });
        }

        public static byte[] MinutesPdf(MeetingRiskExportRequest r, Meeting m)
        {
            QuestPDF.Settings.License = LicenseType.Community;
            MeetingRiskRegister reg = r.Register;
            List<ActionItem> actions = MeetingRiskBook.ActionsFor(reg, m);
            List<RiskItem> risks = reg.Risks.Where(k => k.Status != RiskStatus.Closed && k.Score >= 8 && k.CreatedOn.Date <= m.Date.Date)
                .OrderByDescending(k => k.Score).ThenBy(k => k.Number).ToList();
            return Document.Create(doc => doc.Page(page =>
            {
                Header(page, "Compte rendu n° " + m.Number.ToString("00"), PdfTheme.Clean(r.ProjectTitle) + "  ·  " + T(m.Kind),
                    m.Date.ToString("dddd dd MMMM yyyy", Fr) + (string.IsNullOrWhiteSpace(m.Place) ? string.Empty : "  ·  " + PdfTheme.Clean(m.Place)));
                page.Content().PaddingTop(8).Column(col =>
                {
                    col.Spacing(6);
                    if (!m.IsValidated)
                        col.Item().Background("#FFF4E5").Padding(4).Text("PROJET — compte rendu non diffusé").SemiBold().FontColor("#B7791F");
                    Section(col, "Participants");
                    if (m.Attendees.Count == 0) col.Item().Text("Aucun participant saisi.").Italic().FontColor(Muted);
                    else
                    {
                        col.Item().Table(tb =>
                        {
                            tb.ColumnsDefinition(cd => { cd.RelativeColumn(3); cd.RelativeColumn(3); cd.RelativeColumn(3); cd.ConstantColumn(55); });
                            foreach (string h in new[] { "Nom", "Entreprise / organisme", "Rôle", "Présence" })
                                tb.Cell().BorderBottom(0.5f).BorderColor(LineColor).PaddingBottom(2).Text(h).FontSize(7).SemiBold().FontColor(Muted);
                            foreach (MeetingAttendee a in m.Attendees)
                            {
                                tb.Cell().Text(T(a.Name)).FontSize(8);
                                tb.Cell().Text(T(a.Company)).FontSize(8);
                                tb.Cell().Text(T(a.Role)).FontSize(8);
                                tb.Cell().Text(a.Present ? "Présent" : "Excusé / absent").FontSize(8).FontColor(a.Present ? "#1E2A3B" : Muted);
                            }
                        });
                    }
                    Section(col, "Points abordés");
                    col.Item().Text(T(m.Notes));
                    Section(col, "Actions (décidées dans cette réunion et suites des réunions précédentes)");
                    ActionTable(col, reg, actions, m.Date);
                    if (risks.Count > 0)
                    {
                        Section(col, "Risques élevés et critiques en cours");
                        foreach (RiskItem k in risks)
                            col.Item().Text(t =>
                            {
                                t.Span("K" + k.Number.ToString("00") + "  " + k.LevelText + " (" + k.Score + ")  ").SemiBold().FontColor(LevelColor(k.Score));
                                t.Span(T(k.Title));
                                t.Span("  ·  mesures : " + T(k.Mitigation) + "  ·  responsable : " + T(k.Owner)).FontColor(Muted);
                            });
                    }
                    col.Item().PaddingTop(6).Text("Prochaine réunion : " + D(m.NextMeeting)).SemiBold().FontColor(Blue);
                    col.Item().Text(m.IsValidated ? "Compte rendu diffusé le " + D(m.ValidatedOn) + " par " + T(m.ValidatedBy) + "." : string.Empty).FontSize(7.5f).FontColor(Muted);
                    col.Item().Text("Sans observation écrite dans les 8 jours suivant sa diffusion, ce compte rendu est réputé accepté par les participants.")
                        .FontSize(7).Italic().FontColor(Muted);
                });
            })).GeneratePdf();
        }

        public static byte[] RegisterPdf(MeetingRiskExportRequest r)
        {
            QuestPDF.Settings.License = LicenseType.Community;
            MeetingRiskRegister reg = r.Register;
            MeetingRiskSummary s = MeetingRiskBook.Summarize(reg, r.Today);
            string cur = string.IsNullOrWhiteSpace(r.Currency) ? string.Empty : " " + r.Currency;
            return Document.Create(doc => doc.Page(page =>
            {
                Header(page, "Risques et actions", PdfTheme.Clean(r.ProjectTitle), "Situation au " + r.Today.ToString("dd MMMM yyyy", Fr));
                page.Content().PaddingTop(8).Column(col =>
                {
                    col.Spacing(6);
                    col.Item().Row(row =>
                    {
                        Card(row, "RISQUES OUVERTS", s.RisksOpen.ToString(Fr));
                        Card(row, "CRITIQUES / ÉLEVÉS", s.RisksCritical + " / " + s.RisksHigh);
                        Card(row, "COÛT POSSIBLE (ESTIMÉ)", s.OpenRiskCost.ToString("N0", Fr) + cur + (s.OpenRisksWithoutCost > 0 ? "  + " + s.OpenRisksWithoutCost + " non estimé(s)" : string.Empty));
                        Card(row, "ACTIONS À FAIRE", s.ActionsOpen + (s.ActionsOverdue > 0 ? " (dont " + s.ActionsOverdue + " en retard)" : string.Empty));
                        Card(row, "RÉUNIONS", s.Meetings.ToString(Fr), last: true);
                    });
                    Section(col, "Matrice des risques ouverts (probabilité × gravité)");
                    col.Item().Row(row => { row.ConstantItem(260).Element(e => Matrix(e, reg)); row.RelativeItem(); });
                    Section(col, "Registre des risques");
                    var risks = reg.Risks.OrderBy(k => k.Status == RiskStatus.Closed ? 1 : 0).ThenByDescending(k => k.Score).ThenBy(k => k.Number).ToList();
                    if (risks.Count == 0) col.Item().Text("Aucun risque.").Italic().FontColor(Muted);
                    foreach (RiskItem k in risks)
                    {
                        col.Item().ShowEntire().Border(0.5f).BorderColor(LineColor).Padding(5).Column(c =>
                        {
                            c.Item().Row(row =>
                            {
                                row.RelativeItem().Text(t =>
                                {
                                    t.Span("K" + k.Number.ToString("00") + "  ").SemiBold().FontSize(9.5f).FontColor(Blue);
                                    t.Span(T(k.Title)).SemiBold();
                                    t.Span("  ·  " + T(k.Category) + "  ·  lot " + T(k.Lot)).FontColor(Muted);
                                });
                                row.AutoItem().Text(k.LevelText + " " + k.Score + " (P" + RiskItem.Clamp(k.Probability) + " × G" + RiskItem.Clamp(k.Impact) + ")  ·  " + k.StatusText)
                                    .SemiBold().FontColor(k.Status == RiskStatus.Closed ? Muted : LevelColor(k.Score));
                            });
                            if (!string.IsNullOrWhiteSpace(k.Description)) c.Item().Text(T(k.Description));
                            c.Item().Text("Mesures : " + T(k.Mitigation)).FontSize(8);
                            c.Item().Text("Responsable : " + T(k.Owner) + "   ·   Échéance : " + D(k.DueDate) + (k.IsOverdue(r.Today) ? " (DÉPASSÉE)" : string.Empty) +
                                          "   ·   Coût possible : " + (k.CostImpact.HasValue ? k.CostImpact.Value.ToString("N0", Fr) + cur : "non estimé") +
                                          "   ·   Retard possible : " + (k.DelayDays.HasValue ? k.DelayDays + " j" : "non estimé") +
                                          (k.ClosedOn.HasValue ? "   ·   Clos le " + D(k.ClosedOn) : string.Empty)).FontSize(7.5f).FontColor(Muted);
                        });
                    }
                    Section(col, "Actions à faire");
                    ActionTable(col, reg, reg.Actions.Where(a => a.IsOpen).OrderBy(a => a.DueDate ?? DateTime.MaxValue).ThenBy(a => a.Number), r.Today);
                    Section(col, "Réunions");
                    if (reg.Meetings.Count == 0) col.Item().Text("Aucune réunion.").Italic().FontColor(Muted);
                    foreach (Meeting m in reg.Meetings.OrderBy(x => x.Date).ThenBy(x => x.Number))
                        col.Item().Text("R" + m.Number.ToString("00") + "  " + D(m.Date) + "  ·  " + T(m.Kind) + "  ·  " + m.Attendees.Count(a => a.Present) + " présent(s)  ·  " +
                                        reg.Actions.Count(a => a.MeetingNumber == m.Number) + " action(s)  ·  " + (m.IsValidated ? "diffusé le " + D(m.ValidatedOn) : "non diffusé")).FontSize(8);
                    col.Item().PaddingTop(4).Text("Probabilités, gravités, coûts et retards possibles sont saisis par l'utilisateur ; rien n'est calculé à sa place.")
                        .FontSize(7).Italic().FontColor(Muted);
                });
            })).GeneratePdf();
        }

        private static void Matrix(IContainer e, MeetingRiskRegister reg)
        {
            var open = reg.Risks.Where(k => k.Status != RiskStatus.Closed).ToList();
            e.Table(tb =>
            {
                tb.ColumnsDefinition(cd => { cd.ConstantColumn(60); for (int i = 0; i < 4; i++) cd.RelativeColumn(); });
                for (int p = 4; p >= 1; p--)
                {
                    tb.Cell().AlignMiddle().Text("Probabilité " + p).FontSize(7).FontColor(Muted);
                    for (int g = 1; g <= 4; g++)
                    {
                        int score = p * g;
                        string bg = score >= 12 ? "#F8D7DA" : score >= 8 ? "#FCE8C8" : score >= 4 ? "#DCEBFA" : "#E3F4E6";
                        var here = open.Where(k => RiskItem.Clamp(k.Probability) == p && RiskItem.Clamp(k.Impact) == g).Select(k => "K" + k.Number.ToString("00")).ToList();
                        tb.Cell().Border(0.5f).BorderColor("#FFFFFF").Background(bg).Height(26).Padding(2).AlignCenter().AlignMiddle()
                            .Text(here.Count == 0 ? string.Empty : string.Join(" ", here)).FontSize(6.5f).SemiBold();
                    }
                }
                tb.Cell().Text(string.Empty);
                for (int g = 1; g <= 4; g++) tb.Cell().AlignCenter().Text("Gravité " + g).FontSize(7).FontColor(Muted);
            });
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

        private static void Head(IXLWorksheet ws, int row, string[] h)
        {
            for (int i = 0; i < h.Length; i++) ws.Cell(row, i + 1).Value = h[i];
            ws.Range(row, 1, row, h.Length).Style.Font.SetBold().Font.SetFontColor(XLColor.White).Fill.SetBackgroundColor(XLColor.FromHtml(Blue));
            ws.SheetView.FreezeRows(row);
        }

        public static void WriteWorkbook(string path, MeetingRiskExportRequest r)
        {
            MeetingRiskRegister reg = r.Register;
            using (var wb = new XLWorkbook())
            {
                IXLWorksheet rs = wb.AddWorksheet("Risques");
                rs.Cell(1, 1).Value = "REGISTRE DES RISQUES — " + (r.ProjectTitle ?? string.Empty) + " — au " + r.Today.ToString("dd/MM/yyyy", Fr);
                rs.Cell(1, 1).Style.Font.SetFontSize(14).Font.SetBold().Font.SetFontColor(XLColor.FromHtml(Blue));
                string[] rh = { "N°", "Créé le", "Titre", "Description", "Catégorie", "Lot", "Responsable", "Probabilité", "Gravité", "Note", "Niveau", "Mesures",
                                "Échéance", "Coût possible", "Retard possible (j)", "Statut", "Clos le", "Échéance dépassée" };
                Head(rs, 3, rh);
                int row = 4;
                foreach (RiskItem k in reg.Risks.OrderBy(x => x.Number))
                {
                    rs.Cell(row, 1).Value = "K" + k.Number.ToString("00");
                    rs.Cell(row, 2).Value = k.CreatedOn;
                    rs.Cell(row, 3).Value = k.Title ?? string.Empty;
                    rs.Cell(row, 4).Value = k.Description ?? string.Empty;
                    rs.Cell(row, 5).Value = k.Category ?? string.Empty;
                    rs.Cell(row, 6).Value = k.Lot ?? string.Empty;
                    rs.Cell(row, 7).Value = k.Owner ?? string.Empty;
                    rs.Cell(row, 8).Value = RiskItem.Clamp(k.Probability);
                    rs.Cell(row, 9).Value = RiskItem.Clamp(k.Impact);
                    rs.Cell(row, 10).Value = k.Score;
                    rs.Cell(row, 11).Value = k.LevelText;
                    rs.Cell(row, 12).Value = k.Mitigation ?? string.Empty;
                    if (k.DueDate.HasValue) rs.Cell(row, 13).Value = k.DueDate.Value;
                    if (k.CostImpact.HasValue) rs.Cell(row, 14).Value = k.CostImpact.Value;
                    if (k.DelayDays.HasValue) rs.Cell(row, 15).Value = k.DelayDays.Value;
                    rs.Cell(row, 16).Value = k.StatusText;
                    if (k.ClosedOn.HasValue) rs.Cell(row, 17).Value = k.ClosedOn.Value;
                    rs.Cell(row, 18).Value = k.IsOverdue(r.Today) ? "oui" : string.Empty;
                    if (k.Status != RiskStatus.Closed && k.Score >= 8) rs.Range(row, 10, row, 11).Style.Font.SetBold().Font.SetFontColor(XLColor.FromHtml(k.Score >= 12 ? Red : "#B7791F"));
                    row++;
                }
                foreach (int c in new[] { 2, 13, 17 }) rs.Column(c).Style.DateFormat.Format = "dd/MM/yyyy";
                rs.Column(14).Style.NumberFormat.Format = "#,##0";
                rs.Columns(1, rh.Length).Width = 13;
                rs.Column(3).Width = 30; rs.Column(4).Width = 40; rs.Column(12).Width = 40;
                if (row > 4) rs.Range(3, 1, row - 1, rh.Length).SetAutoFilter();

                IXLWorksheet acs = wb.AddWorksheet("Actions");
                acs.Cell(1, 1).Value = "ACTIONS — " + (r.ProjectTitle ?? string.Empty);
                acs.Cell(1, 1).Style.Font.SetFontSize(14).Font.SetBold().Font.SetFontColor(XLColor.FromHtml(Blue));
                string[] ah = { "N°", "Créée le", "Réunion", "Risque", "Action", "Responsable", "Entreprise", "Échéance", "Statut", "Faite le", "En retard", "Note" };
                Head(acs, 3, ah);
                row = 4;
                foreach (ActionItem a in reg.Actions.OrderBy(x => x.Number))
                {
                    acs.Cell(row, 1).Value = "A" + a.Number.ToString("000");
                    acs.Cell(row, 2).Value = a.CreatedOn;
                    acs.Cell(row, 3).Value = a.MeetingNumber.HasValue ? "R" + a.MeetingNumber.Value.ToString("00") : string.Empty;
                    acs.Cell(row, 4).Value = a.RiskNumber.HasValue ? "K" + a.RiskNumber.Value.ToString("00") : string.Empty;
                    acs.Cell(row, 5).Value = a.Text ?? string.Empty;
                    acs.Cell(row, 6).Value = a.Owner ?? string.Empty;
                    acs.Cell(row, 7).Value = a.Company ?? string.Empty;
                    if (a.DueDate.HasValue) acs.Cell(row, 8).Value = a.DueDate.Value;
                    acs.Cell(row, 9).Value = a.StatusText;
                    if (a.DoneOn.HasValue) acs.Cell(row, 10).Value = a.DoneOn.Value;
                    bool late = a.IsOverdue(r.Today);
                    acs.Cell(row, 11).Value = late ? "oui" : string.Empty;
                    if (late) acs.Range(row, 8, row, 11).Style.Font.SetBold().Font.SetFontColor(XLColor.FromHtml(Red));
                    acs.Cell(row, 12).Value = a.Note ?? string.Empty;
                    row++;
                }
                foreach (int c in new[] { 2, 8, 10 }) acs.Column(c).Style.DateFormat.Format = "dd/MM/yyyy";
                acs.Columns(1, ah.Length).Width = 13;
                acs.Column(5).Width = 50; acs.Column(12).Width = 30;
                if (row > 4) acs.Range(3, 1, row - 1, ah.Length).SetAutoFilter();

                IXLWorksheet ms = wb.AddWorksheet("Réunions");
                ms.Cell(1, 1).Value = "RÉUNIONS — " + (r.ProjectTitle ?? string.Empty);
                ms.Cell(1, 1).Style.Font.SetFontSize(14).Font.SetBold().Font.SetFontColor(XLColor.FromHtml(Blue));
                string[] mh = { "N°", "Date", "Type", "Lieu", "Présents", "Absents / excusés", "Points abordés", "Actions décidées", "Prochaine réunion", "Diffusé le", "Diffusé par" };
                Head(ms, 3, mh);
                row = 4;
                foreach (Meeting m in reg.Meetings.OrderBy(x => x.Date).ThenBy(x => x.Number))
                {
                    ms.Cell(row, 1).Value = "R" + m.Number.ToString("00");
                    ms.Cell(row, 2).Value = m.Date;
                    ms.Cell(row, 3).Value = m.Kind ?? string.Empty;
                    ms.Cell(row, 4).Value = m.Place ?? string.Empty;
                    ms.Cell(row, 5).Value = string.Join(", ", m.Attendees.Where(a => a.Present).Select(Who));
                    ms.Cell(row, 6).Value = string.Join(", ", m.Attendees.Where(a => !a.Present).Select(Who));
                    ms.Cell(row, 7).Value = m.Notes ?? string.Empty;
                    ms.Cell(row, 8).Value = reg.Actions.Count(a => a.MeetingNumber == m.Number);
                    if (m.NextMeeting.HasValue) ms.Cell(row, 9).Value = m.NextMeeting.Value;
                    if (m.ValidatedOn.HasValue) ms.Cell(row, 10).Value = m.ValidatedOn.Value;
                    ms.Cell(row, 11).Value = m.ValidatedBy ?? string.Empty;
                    row++;
                }
                foreach (int c in new[] { 2, 9, 10 }) ms.Column(c).Style.DateFormat.Format = "dd/MM/yyyy";
                ms.Columns(1, mh.Length).Width = 14;
                ms.Column(5).Width = 40; ms.Column(6).Width = 30; ms.Column(7).Width = 60; ms.Column(7).Style.Alignment.WrapText = true;
                wb.SaveAs(path);
            }
        }

        private static string Who(MeetingAttendee a) =>
            (a.Name ?? "?") + (string.IsNullOrWhiteSpace(a.Company) ? string.Empty : " (" + a.Company + ")");
    }
}

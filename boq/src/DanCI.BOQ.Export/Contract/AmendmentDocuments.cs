using System;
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
    /// <summary>
    /// Avenant n° k (0.133.0) : PDF a signer (objet, montants du marche, lignes par lot, visas) et classeur
    /// Excel (lignes avec formules quantite × PU). Les lignes sans prix restent « PRIX À SAISIR ».
    /// </summary>
    public static class AmendmentDocuments
    {
        private static readonly CultureInfo Fr = CultureInfo.GetCultureInfo("fr-FR");
        private const string Blue = "#13294B";
        private const string Muted = "#6B7A90";
        private const string LineColor = "#E3EAF3";

        /// <summary>Ecrit « &lt;projet&gt;_Avenant_nXX.pdf » et « .xlsx » dans le dossier donne ; renvoie les deux chemins.</summary>
        public static (string Pdf, string Excel) Write(string folder, AmendmentExportRequest r)
        {
            if (r?.Amendment == null) throw new ArgumentNullException(nameof(r));
            Directory.CreateDirectory(folder);
            string pdf = Path.Combine(folder, r.FileStem + ".pdf");
            string xlsx = Path.Combine(folder, r.FileStem + ".xlsx");
            File.WriteAllBytes(pdf, Pdf(r));
            WriteWorkbook(xlsx, r);
            return (pdf, xlsx);
        }

        private static string M(decimal v) => v.ToString("N2", Fr);
        private static string S(decimal v) => v == 0m ? "0,00" : (v > 0m ? "+ " : "− ") + Math.Abs(v).ToString("N2", Fr);

        public static byte[] Pdf(AmendmentExportRequest r)
        {
            QuestPDF.Settings.License = LicenseType.Community;
            AmendmentRecord a = r.Amendment;
            string cur = r.Currency ?? a.Currency ?? string.Empty;
            decimal before = r.InitialWorks + r.PreviousValidated;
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
                            c.Item().Text("Avenant n° " + a.Number).Light().FontSize(20).FontColor(Blue);
                            c.Item().Text(PdfTheme.Clean(a.Title)).FontSize(10).SemiBold().FontColor(Blue);
                            c.Item().Text(PdfTheme.Clean(r.ProjectTitle) + (string.IsNullOrWhiteSpace(r.Client) ? string.Empty : "  ·  Maître d'ouvrage : " + PdfTheme.Clean(r.Client)))
                             .FontSize(8.5f).FontColor(Muted);
                        });
                        row.AutoItem().AlignBottom().Column(c =>
                        {
                            c.Item().AlignRight().Text("Établi le " + a.Date.ToString("dd MMMM yyyy", Fr)).FontSize(8.5f).FontColor(Blue);
                            c.Item().AlignRight().Text("Statut : " + a.StatusText +
                                (a.DecisionDate.HasValue ? " le " + a.DecisionDate.Value.ToString("dd/MM/yyyy", Fr) + (string.IsNullOrWhiteSpace(a.DecidedBy) ? string.Empty : " par " + PdfTheme.Clean(a.DecidedBy)) : string.Empty))
                             .FontSize(8).SemiBold().FontColor(a.Status == AmendmentStatus.Validated ? "#2E7D32" : a.Status == AmendmentStatus.Refused ? "#C00000" : "#B7791F");
                        });
                    });
                    h.Item().PaddingTop(4).LineHorizontal(2).LineColor(Blue);
                });
                page.Content().PaddingTop(8).Column(col =>
                {
                    col.Spacing(8);
                    col.Item().Text("Référence : " + PdfTheme.Clean(r.BaselineLabel ?? "Marché signé") + " du " + r.BaselineDate.ToString("dd/MM/yyyy", Fr) +
                                    ". Écarts de quantités entre la maquette actuelle et le marché, valorisés aux prix unitaires du marché (ou aux prix nouveaux convenus).")
                       .FontSize(8).FontColor(Muted);
                    col.Item().Row(row =>
                    {
                        Card(row, "MARCHÉ INITIAL HT", M(r.InitialWorks) + " " + cur);
                        Card(row, "AVENANTS VALIDÉS AVANT", S(r.PreviousValidated));
                        Card(row, "CET AVENANT HT", S(a.Total) + (a.IsComplete ? string.Empty : " *"));
                        Card(row, "MARCHÉ APRÈS AVENANT HT", M(before + a.Total) + " " + cur, last: true);
                    });
                    if (!a.IsComplete)
                    {
                        col.Item().Background("#FDECEC").Padding(6).Text("* " + a.LinesToPrice + " ligne(s) sans prix : « PRIX À SAISIR ». Le montant de cet avenant n'est pas complet ; il ne peut pas être validé en l'état.")
                           .FontSize(8).SemiBold().FontColor("#C00000");
                    }
                    col.Item().Table(table =>
                    {
                        table.ColumnsDefinition(c =>
                        {
                            c.ConstantColumn(44); c.RelativeColumn(3); c.ConstantColumn(28); c.ConstantColumn(62); c.ConstantColumn(62); c.ConstantColumn(72);
                        });
                        table.Header(h =>
                        {
                            foreach (string x in new[] { "Article", "Désignation", "U", "Écart qté", "PU", "Montant HT" })
                                h.Cell().Background(Blue).PaddingVertical(4).PaddingHorizontal(3).Text(x).FontColor(Colors.White).SemiBold().FontSize(7.5f);
                        });
                        foreach (var lot in a.Lines.GroupBy(l => l.Lot ?? string.Empty))
                        {
                            decimal lotTotal = lot.Sum(l => l.Amount ?? 0m);
                            table.Cell().ColumnSpan(5).Background("#E8F1FB").PaddingVertical(3).PaddingHorizontal(4).Text("LOT " + lot.Key).SemiBold().FontSize(8).FontColor(Blue);
                            table.Cell().Background("#E8F1FB").PaddingVertical(3).PaddingHorizontal(4).AlignRight().Text(S(lotTotal)).SemiBold().FontSize(8).FontColor(Blue);
                            int k = 0;
                            foreach (AmendmentRecordLine l in lot)
                            {
                                string bg = k++ % 2 == 1 ? "#F8FAFD" : "#FFFFFF";
                                IContainer Cell() => table.Cell().Background(bg).BorderBottom(0.25f).BorderColor(LineColor).PaddingVertical(2.5f).PaddingHorizontal(3);
                                Cell().Text(l.Code ?? string.Empty).FontSize(7.5f);
                                Cell().Text(PdfTheme.Clean(l.Designation) + (l.IsNewPrice ? "  (prix nouveau)" : string.Empty)).FontSize(7.5f);
                                Cell().Text(l.Unit ?? string.Empty).FontSize(7.5f);
                                Cell().AlignRight().Text(S(l.DeltaQuantity)).FontSize(7.5f);
                                Cell().AlignRight().Text(l.UnitPrice.HasValue ? M(l.UnitPrice.Value) : "—").FontSize(7.5f);
                                if (l.Amount.HasValue) Cell().AlignRight().Text(S(l.Amount.Value)).FontSize(7.5f).SemiBold();
                                else Cell().AlignRight().Text("PRIX À SAISIR").FontSize(7).SemiBold().FontColor("#C00000");
                            }
                        }
                        table.Cell().ColumnSpan(5).Background(Blue).PaddingVertical(4).PaddingHorizontal(4).Text("TOTAL DE L'AVENANT HT (" + cur + ")").SemiBold().FontColor(Colors.White);
                        table.Cell().Background(Blue).PaddingVertical(4).PaddingHorizontal(4).AlignRight().Text(S(a.Total)).SemiBold().FontColor(Colors.White);
                    });
                    col.Item().Text("Travaux en plus : " + S(a.Increase) + " " + cur + "   ·   Travaux en moins : " + S(a.Decrease) + " " + cur +
                                    "   ·   Montants hors taxes, avant frais et marges éventuels du devis.").FontSize(7.5f).FontColor(Muted);
                    if (a.Status == AmendmentStatus.Refused && !string.IsNullOrWhiteSpace(a.Reason))
                        col.Item().Text("Motif du refus : " + PdfTheme.Clean(a.Reason)).FontSize(8).FontColor("#C00000");
                    col.Item().PaddingTop(10).Row(row =>
                    {
                        foreach (string who in new[] { "L'entreprise" + (string.IsNullOrWhiteSpace(r.Contractor) ? string.Empty : "\n" + PdfTheme.Clean(r.Contractor)), "Le maître d'œuvre", "Le maître d'ouvrage" + (string.IsNullOrWhiteSpace(r.Client) ? string.Empty : "\n" + PdfTheme.Clean(r.Client)) })
                        {
                            row.RelativeItem().Padding(3).Border(0.5f).BorderColor(LineColor).Height(80).Padding(5).Column(c =>
                            {
                                c.Item().Text(who).SemiBold().FontSize(8).FontColor(Blue);
                                c.Item().Text("Date, nom, signature et cachet").FontSize(7).FontColor(Muted);
                            });
                        }
                    });
                });
                page.Footer().AlignCenter().Text(t =>
                {
                    t.Span("DanCI — Métré & BOQ · Avenant n° " + a.Number + " · page ").FontSize(7).FontColor(Muted);
                    t.CurrentPageNumber().FontSize(7).FontColor(Muted);
                    t.Span(" / ").FontSize(7).FontColor(Muted);
                    t.TotalPages().FontSize(7).FontColor(Muted);
                });
            })).GeneratePdf();
        }

        private static void Card(RowDescriptor row, string label, string value, bool last = false)
        {
            row.RelativeItem().PaddingRight(last ? 0 : 6).Border(0.5f).BorderColor(LineColor).Background("#F3F7FC").Padding(6).Column(c =>
            {
                c.Item().Text(label).FontSize(6.5f).SemiBold().FontColor(Muted);
                c.Item().Text(value).FontSize(11).FontColor(Blue);
            });
        }

        public static void WriteWorkbook(string path, AmendmentExportRequest r)
        {
            AmendmentRecord a = r.Amendment;
            using (var wb = new XLWorkbook())
            {
                IXLWorksheet ws = wb.AddWorksheet("Avenant n° " + a.Number);
                ws.Column(1).Width = 10; ws.Column(2).Width = 52; ws.Column(3).Width = 7; ws.Column(4).Width = 14; ws.Column(5).Width = 14; ws.Column(6).Width = 18; ws.Column(7).Width = 14;
                ws.Cell(1, 1).Value = "AVENANT N° " + a.Number + " — " + (a.Title ?? string.Empty);
                ws.Cell(1, 1).Style.Font.SetFontSize(16).Font.SetFontColor(XLColor.FromHtml(Blue)).Font.SetBold();
                ws.Cell(2, 1).Value = (r.ProjectTitle ?? string.Empty) + (string.IsNullOrWhiteSpace(r.Client) ? string.Empty : " — Maître d'ouvrage : " + r.Client);
                ws.Cell(3, 1).Value = "Établi le " + a.Date.ToString("dd/MM/yyyy", Fr) + " — statut : " + a.StatusText +
                                      (a.DecisionDate.HasValue ? " le " + a.DecisionDate.Value.ToString("dd/MM/yyyy", Fr) + " par " + a.DecidedBy : string.Empty) +
                                      " — référence : " + (r.BaselineLabel ?? "Marché signé") + " du " + r.BaselineDate.ToString("dd/MM/yyyy", Fr) + " — devise : " + (r.Currency ?? a.Currency);
                string[] h = { "Article", "Désignation", "U", "Écart qté", "PU", "Montant HT", "Lot" };
                for (int i = 0; i < h.Length; i++) ws.Cell(5, i + 1).Value = h[i];
                ws.Range(5, 1, 5, h.Length).Style.Font.SetBold().Font.SetFontColor(XLColor.White).Fill.SetBackgroundColor(XLColor.FromHtml(Blue));
                int row = 6;
                foreach (AmendmentRecordLine l in a.Lines)
                {
                    ws.Cell(row, 1).Value = l.Code;
                    ws.Cell(row, 2).Value = (l.Designation ?? string.Empty) + (l.IsNewPrice ? " (prix nouveau)" : string.Empty);
                    ws.Cell(row, 3).Value = l.Unit;
                    ws.Cell(row, 4).Value = l.DeltaQuantity;
                    if (l.UnitPrice.HasValue)
                    {
                        ws.Cell(row, 5).Value = l.UnitPrice.Value;
                        ws.Cell(row, 6).FormulaA1 = "ROUND(D" + row + "*E" + row + ",2)";
                    }
                    else
                    {
                        ws.Cell(row, 5).Style.Fill.SetBackgroundColor(XLColor.FromHtml("#FFF2CC"));
                        ws.Cell(row, 6).FormulaA1 = "IF(E" + row + "=\"\",\"PRIX À SAISIR\",ROUND(D" + row + "*E" + row + ",2))";
                        ws.Cell(row, 6).Style.Font.SetFontColor(XLColor.FromHtml("#C00000"));
                    }
                    ws.Cell(row, 7).Value = l.Lot;
                    row++;
                }
                int last = row - 1;
                ws.Range(6, 4, Math.Max(6, last), 6).Style.NumberFormat.Format = "#,##0.00";
                ws.Cell(row, 2).Value = "TOTAL DE L'AVENANT HT";
                ws.Cell(row, 6).FormulaA1 = last >= 6 ? "SUM(F6:F" + last + ")" : "0";
                ws.Range(row, 1, row, 7).Style.Font.SetBold();
                ws.Cell(row, 6).Style.NumberFormat.Format = "#,##0.00";
                row += 2;
                void Sum(string label, string formula)
                {
                    ws.Cell(row, 2).Value = label;
                    ws.Cell(row, 6).FormulaA1 = formula;
                    ws.Cell(row, 6).Style.NumberFormat.Format = "#,##0.00";
                    row++;
                }
                int totalRow = row - 2;
                ws.Cell(row, 2).Value = "Marché initial HT";
                ws.Cell(row, 6).Value = r.InitialWorks;
                ws.Cell(row, 6).Style.NumberFormat.Format = "#,##0.00";
                int initRow = row++;
                ws.Cell(row, 2).Value = "Avenants validés avant celui-ci";
                ws.Cell(row, 6).Value = r.PreviousValidated;
                ws.Cell(row, 6).Style.NumberFormat.Format = "#,##0.00";
                int prevRow = row++;
                Sum("MARCHÉ APRÈS CET AVENANT HT", "F" + initRow + "+F" + prevRow + "+F" + totalRow);
                ws.Range(row - 1, 1, row - 1, 7).Style.Font.SetBold();
                row++;
                ws.Cell(row, 1).Value = "Cellules jaunes : prix nouveaux à saisir. Montants hors taxes, aux prix du marché, avant frais et marges éventuels du devis.";
                ws.Cell(row, 1).Style.Font.SetItalic();
                ws.SheetView.FreezeRows(5);
                wb.SaveAs(path);
            }
        }
    }
}

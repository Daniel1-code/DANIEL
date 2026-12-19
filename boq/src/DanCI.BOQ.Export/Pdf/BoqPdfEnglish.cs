using System;
using System.IO;
using System.Linq;
using DanCI.BOQ.Core;
using DanCI.BOQ.Core.Localization;
using QuestPDF.Fluent;
using QuestPDF.Helpers;
using QuestPDF.Infrastructure;

namespace DanCI.BOQ.Export.Pdf
{
    /// <summary>Bordereau des quantites en anglais, PDF (fichier separe, 0.238.0). Montants du devis francais.</summary>
    public static class BoqPdfEnglish
    {
        private const string Navy = "#13294B";
        private const string Pale = "#E8EFF8";
        private const string Band = "#DCE5F2";
        private const string Muted = "#6B7A90";

        public static void Write(ExportContext ctx, EnglishBoq en, string path) => File.WriteAllBytes(path, Generate(ctx, en));

        public static byte[] Generate(ExportContext ctx, EnglishBoq en)
        {
            BoqPdfWriter.EnsureConfigured();
            return Compose(ctx, en).GeneratePdf();
        }

        private static string C(string s) => PdfTheme.Clean(s);

        private static string M(decimal? v) => v.HasValue ? v.Value.ToString("#,##0.00", English.Culture) : "—";

        public static IDocument Compose(ExportContext ctx, EnglishBoq en)
        {
            string cur = en.Currency.ToString();
            return Document.Create(doc => doc.Page(page =>
            {
                page.Size(PageSizes.A4);
                page.Margin(14, Unit.Millimetre);
                page.DefaultTextStyle(t => t.FontSize(8.5f).FontColor("#1C2633"));

                page.Header().PaddingBottom(8).Column(h =>
                {
                    h.Item().Row(row =>
                    {
                        if (!string.IsNullOrEmpty(ctx.EffectiveLogo) && File.Exists(ctx.EffectiveLogo))
                        {
                            row.ConstantItem(64).Height(32).Image(ctx.EffectiveLogo).FitArea();
                            row.ConstantItem(10);
                        }
                        row.RelativeItem().Column(c =>
                        {
                            c.Item().Text("Bill of Quantities").Light().FontSize(16).FontColor(Navy);
                            c.Item().Text(C(ctx.ProjectTitle + (string.IsNullOrWhiteSpace(ctx.Project?.Number) ? string.Empty : " — No. " + ctx.Project.Number))).FontSize(10).SemiBold();
                        });
                        row.ConstantItem(170).AlignRight().Column(c =>
                        {
                            c.Item().AlignRight().Text(C(ctx.Company.DisplayShort)).Bold();
                            c.Item().AlignRight().Text("Employer: " + C(string.IsNullOrWhiteSpace(ctx.Project?.Client) ? "—" : ctx.Project.Client)).FontColor(Muted);
                            c.Item().AlignRight().Text("Amounts in " + cur + "   |   Revision " + C(string.IsNullOrWhiteSpace(ctx.Project?.Revision) ? "—" : ctx.Project.Revision)).FontColor(Muted);
                        });
                    });
                    h.Item().PaddingTop(4).Height(3).Svg(BoqPdfWriter.Rule(420)).FitArea();
                });

                page.Footer().BorderTop(0.6f).BorderColor("#BFD0E6").PaddingTop(4).Row(row =>
                {
                    row.RelativeItem().Column(fc =>
                    {
                        if (!string.IsNullOrEmpty(ctx.LicenseNotice)) fc.Item().Text(C(ctx.LicenseNotice)).FontSize(7).SemiBold().FontColor("#B4233F");
                        fc.Item().Text(C(ProductInfo.Name + " " + ProductInfo.ApplicationVersion + " — generated on " +
                                         ctx.GeneratedAt.ToString("dd MMM yyyy HH:mm", English.Culture) + " — take-off fingerprint " +
                                         DanCI.BOQ.Core.Validation.QuantityFingerprint.Short(ctx.Fingerprint))).FontSize(7).FontColor(Muted);
                    });
                    row.AutoItem().AlignMiddle().Text(t =>
                    {
                        t.DefaultTextStyle(x => x.FontSize(7.5f).FontColor(Muted));
                        t.Span("Page "); t.CurrentPageNumber(); t.Span(" of "); t.TotalPages();
                    });
                });

                page.Content().Column(col =>
                {
                    if (!en.IsComplete)
                    {
                        col.Item().PaddingBottom(6).Background("#FDECEE").Padding(6).Text(en.UnpricedItems > 0
                            ? "Warning: " + en.UnpricedItems + " item(s) without a rate — totals are lower bounds of the real cost."
                            : "Warning: incomplete estimate — totals are lower bounds of the real cost.").SemiBold().FontColor("#B4233F");
                    }
                    Summary(col, en, cur);
                    foreach (EnglishBoqBill bill in en.Bills)
                    {
                        col.Item().PageBreak();
                        Bill(col, bill, en, cur);
                    }
                    col.Item().PaddingTop(10).Text("(E): quantity estimated in whole or in part (ratio, assumption). Quantities, rates and amounts are those of the French estimate; only the texts are translated.")
                        .Italic().FontSize(7.5f).FontColor(Muted);
                });
            }));
        }

        private static void Summary(ColumnDescriptor col, EnglishBoq en, string cur)
        {
            col.Item().PaddingBottom(4).Text("Grand Summary").FontSize(13).Light().FontColor(Navy);
            col.Item().Table(t =>
            {
                t.ColumnsDefinition(c => { c.ConstantColumn(56); c.RelativeColumn(); c.ConstantColumn(48); c.ConstantColumn(96); });
                Head(t, "Bill", "Description", "%", "Amount (" + cur + ")");
                foreach (EnglishBoqBill b in en.Bills)
                {
                    Cell(t, "No. " + b.Number); Cell(t, C(b.Title) + (b.IsComplete ? string.Empty : " (incomplete)")); Cell(t, string.Empty); Cell(t, M(b.Total), true);
                }
                TotalRow(t, "Total of works (excluding VAT)", null, en.WorksTotal);
                foreach (EnglishBoqAdjustment a in en.Adjustments)
                {
                    Cell(t, string.Empty); Cell(t, C(a.Description)); Cell(t, a.Percent.ToString("0.00", English.Culture) + " %", true); Cell(t, M(a.Amount), true);
                }
                TotalRow(t, "Total excluding VAT", null, en.TotalExcludingVat);
                Cell(t, string.Empty); Cell(t, "VAT"); Cell(t, en.VatPercent.ToString("0.00", English.Culture) + " %", true); Cell(t, M(en.Vat), true);
                TotalRow(t, "TOTAL INCLUDING VAT (" + cur + ")", null, en.TotalIncludingVat, true);
                if (en.SecondaryCurrency.HasValue && en.TotalIncludingVatSecondary.HasValue)
                {
                    Cell(t, string.Empty); Cell(t, "i.e. total including VAT in " + en.SecondaryCurrency); Cell(t, string.Empty); Cell(t, M(en.TotalIncludingVatSecondary), true);
                }
            });
            col.Item().PaddingTop(8).Background(Pale).Padding(8).Text(C(en.AmountInWords) + (en.IsComplete ? string.Empty : " (INCOMPLETE amount: items without a rate)"))
                .SemiBold().FontColor(Navy);
        }

        private static void Bill(ColumnDescriptor col, EnglishBoqBill bill, EnglishBoq en, string cur)
        {
            col.Item().Background(Navy).Padding(6).Text("BILL No. " + bill.Number + " — " + C(bill.Title).ToUpperInvariant()).Bold().FontColor("#FFFFFF");
            col.Item().Table(t =>
            {
                t.ColumnsDefinition(c => { c.ConstantColumn(44); c.RelativeColumn(); c.ConstantColumn(30); c.ConstantColumn(52); c.ConstantColumn(58); c.ConstantColumn(70); });
                t.Header(h =>
                {
                    foreach (string s in new[] { "Item", "Description", "Unit", "Qty", "Rate (" + cur + ")", "Amount (" + cur + ")" })
                        h.Cell().Background(Band).PaddingVertical(3).PaddingHorizontal(3).Text(s).SemiBold().FontColor(Navy);
                });
                foreach (EnglishBoqSection s in bill.Sections)
                {
                    if (s.Title != null)
                        t.Cell().ColumnSpan(6).Background(Pale).PaddingVertical(3).PaddingHorizontal(3).Text(C(s.Title)).SemiBold().FontColor(Navy);
                    string group = null;
                    foreach (EnglishBoqItem it in s.Items)
                    {
                        if (it.Group != group)
                        {
                            group = it.Group;
                            if (!string.IsNullOrEmpty(group))
                                t.Cell().ColumnSpan(6).PaddingTop(3).PaddingHorizontal(3).Text(C(group)).Italic().FontColor("#3D5A80");
                        }
                        Cell(t, C(it.Ref));
                        Cell(t, C(it.Description) + (it.Estimated ? " (E)" : string.Empty));
                        Cell(t, C(it.UnitText), false, true);
                        Cell(t, it.Quantity.ToString(it.QuantityDecimals <= 0 ? "#,##0" : "#,##0." + new string('0', it.QuantityDecimals), English.Culture), true);
                        Cell(t, M(it.Rate), true);
                        Cell(t, M(it.Amount), true);
                    }
                    if (s.Title != null)
                    {
                        t.Cell().ColumnSpan(5).PaddingVertical(2).PaddingHorizontal(3).AlignRight().Text("Sub-total " + C(s.Title)).Italic().SemiBold();
                        t.Cell().PaddingVertical(2).PaddingHorizontal(3).AlignRight().Text(M(s.Total)).Italic().SemiBold();
                    }
                }
                t.Cell().ColumnSpan(5).BorderTop(0.8f).BorderColor(Navy).Background(Band).Padding(4).AlignRight()
                    .Text("Total Bill No. " + bill.Number + " carried to Grand Summary" + (bill.IsComplete ? string.Empty : " (incomplete)")).Bold();
                t.Cell().BorderTop(0.8f).BorderColor(Navy).Background(Band).Padding(4).AlignRight().Text(M(bill.Total)).Bold();
            });
        }

        private static void Head(TableDescriptor t, params string[] titles) => t.Header(h =>
        {
            foreach (string s in titles) h.Cell().Background(Navy).PaddingVertical(4).PaddingHorizontal(4).Text(s).SemiBold().FontColor("#FFFFFF");
        });

        private static void Cell(TableDescriptor t, string text, bool right = false, bool center = false)
        {
            var c = t.Cell().BorderBottom(0.4f).BorderColor("#E3E9F2").PaddingVertical(2.5f).PaddingHorizontal(3);
            if (right) c.AlignRight().Text(text);
            else if (center) c.AlignCenter().Text(text);
            else c.Text(text);
        }

        private static void TotalRow(TableDescriptor t, string label, string pct, decimal amount, bool big = false)
        {
            t.Cell().ColumnSpan(3).BorderTop(0.8f).BorderColor(Navy).PaddingVertical(3).PaddingHorizontal(4).AlignRight().Text(label).Bold().FontSize(big ? 10.5f : 8.5f).FontColor(Navy);
            t.Cell().BorderTop(0.8f).BorderColor(Navy).PaddingVertical(3).PaddingHorizontal(4).AlignRight().Text(M(amount)).Bold().FontSize(big ? 10.5f : 8.5f).FontColor(Navy);
        }
    }
}

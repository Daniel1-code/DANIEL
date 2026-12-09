using System;
using System.Globalization;
using System.Linq;
using DanCI.BOQ.Core.Model;
using DanCI.BOQ.Core.Planning;
using QuestPDF.Fluent;
using QuestPDF.Helpers;
using QuestPDF.Infrastructure;

namespace DanCI.BOQ.Export.Pdf
{
    /// <summary>
    /// « Situation de travaux n° k » : articles (cumul, precedent, periode) groupes par lot, decompte
    /// (retenue, avance, revision, penalites, TVA, deja paye) et visas.
    /// </summary>
    internal static class SituationPdf
    {
        private static readonly CultureInfo Fr = CultureInfo.GetCultureInfo("fr-FR");
        private const string Blue = "#13294B";
        private const string Muted = "#6B7A90";
        private const string Soft = "#F3F7FC";
        private const string Line = "#E3EAF3";

        public static void Page(IDocumentContainer doc, ExportContext ctx)
        {
            SituationReport r = ctx.Situation;
            if (r == null) return;
            string cur = r.Currency;
            string M(decimal v) => v.ToString("N2", Fr);
            doc.Page(page =>
            {
                page.Size(PageSizes.A4.Landscape());
                page.Margin(12, Unit.Millimetre);
                page.Background().Svg(size => PdfChrome.LightPage(size.Width, size.Height)); // 0.195.0 : habillage cockpit
                page.DefaultTextStyle(t => t.FontSize(8).FontColor("#1E2A3B"));
                page.Header().Column(h =>
                {
                    h.Item().Row(row =>
                    {
                        row.RelativeItem().Column(c =>
                        {
                            c.Item().Text("Situation de travaux n° " + r.Number).Light().FontSize(18).FontColor(Blue);
                            c.Item().Text(PdfTheme.Clean(ctx.ProjectTitle) + (string.IsNullOrWhiteSpace(ctx.Project?.Client) ? string.Empty : "  ·  Maître d'ouvrage : " + PdfTheme.Clean(ctx.Project.Client)))
                             .FontSize(9).FontColor(Muted);
                        });
                        row.AutoItem().AlignBottom().Column(c =>
                        {
                            c.Item().AlignRight().Text("Travaux exécutés au " + r.Date.ToString("dd MMMM yyyy", Fr)).FontSize(9).SemiBold().FontColor(Blue);
                            c.Item().AlignRight().Text(PdfTheme.Clean(ctx.Company.DisplayShort) + (r.IsSaved ? "  ·  situation enregistrée" : "  ·  projet de situation")).FontSize(8).FontColor(Muted);
                        });
                    });
                    h.Item().PaddingTop(4).Height(3).Svg(BoqPdfWriter.Rule(780)).FitArea();
                });
                page.Content().PaddingTop(8).Column(col =>
                {
                    col.Spacing(8);
                    col.Item().Row(row =>
                    {
                        Card(row, "MARCHÉ HT", M(r.MarketHT) + " " + cur, "#5B9BD5");
                        Card(row, "CUMUL EXÉCUTÉ HT", M(r.CumulativeHT) + " · " + (r.CumulativeShare * 100m).ToString("0.#", Fr) + " %", "#2EBD6B");
                        Card(row, "TRAVAUX DE LA PÉRIODE HT", M(r.PeriodHT), "#FFC21A");
                        Card(row, "MONTANT À PAYER TTC", M(r.DueTTC) + " " + cur, "#00B8D4", last: true);
                    });

                    col.Item().Table(table =>
                    {
                        table.ColumnsDefinition(c =>
                        {
                            c.ConstantColumn(48); c.RelativeColumn(3); c.ConstantColumn(26); c.ConstantColumn(56); c.ConstantColumn(56);
                            c.ConstantColumn(64); c.ConstantColumn(40); c.ConstantColumn(56); c.ConstantColumn(64); c.ConstantColumn(64); c.ConstantColumn(64);
                        });
                        table.Header(h =>
                        {
                            foreach (string x in new[] { "Article", "Désignation", "U", "Qté marché", "PU", "Montant marché", "Cumul %", "Qté cumulée", "Cumul HT", "Précédent", "Période" })
                                h.Cell().Background(Blue).PaddingVertical(4).PaddingHorizontal(3).Text(x).FontColor(Colors.White).SemiBold().FontSize(7);
                        });
                        foreach (var lot in r.Lines.GroupBy(l => l.Lot))
                        {
                            var first = lot.First();
                            table.Cell().ColumnSpan(11).Background("#E8F1FB").PaddingVertical(3).PaddingHorizontal(4)
                                 .Text("LOT " + first.Lot + " — " + PdfTheme.Clean(first.LotDesignation)).SemiBold().FontSize(8).FontColor(Blue);
                            int k = 0;
                            foreach (SituationLine l in lot)
                            {
                                string bg = k++ % 2 == 1 ? "#F8FAFD" : "#FFFFFF";
                                IContainer Cell() => table.Cell().Background(bg).BorderBottom(0.25f).BorderColor(Line).PaddingVertical(2.5f).PaddingHorizontal(3);
                                Cell().Text(l.Code).FontSize(7);
                                Cell().Text(PdfTheme.Clean(l.Designation)).FontSize(7);
                                Cell().Text(l.Unit.Symbol()).FontSize(7);
                                Cell().AlignRight().Text(l.Quantity.ToString("N2", Fr)).FontSize(7);
                                Cell().AlignRight().Text(l.UnitPrice.HasValue ? M(l.UnitPrice.Value) : "—").FontSize(7);
                                Cell().AlignRight().Text(M(l.Amount)).FontSize(7);
                                Cell().AlignRight().Text(l.CumulativePercent.ToString("0.#", Fr) + (l.IsOverridden ? " *" : string.Empty)).FontSize(7).SemiBold();
                                Cell().AlignRight().Text(l.CumulativeQuantity.ToString("N2", Fr)).FontSize(7);
                                Cell().AlignRight().Text(M(l.CumulativeAmount)).FontSize(7);
                                Cell().AlignRight().Text(M(l.PreviousAmount)).FontSize(7).FontColor(Muted);
                                Cell().AlignRight().Text(M(l.PeriodAmount)).FontSize(7).SemiBold().FontColor(l.PeriodAmount < 0m ? "#D6336C" : Blue);
                            }
                            IContainer Sub(uint span = 1) => table.Cell().ColumnSpan(span).Background(Soft).PaddingVertical(2.5f).PaddingHorizontal(3);
                            Sub(5).Text("Sous-total lot " + first.Lot).SemiBold().FontSize(7);
                            Sub().AlignRight().Text(M(lot.Sum(x => x.Amount))).SemiBold().FontSize(7);
                            Sub(2).Text(string.Empty);
                            Sub().AlignRight().Text(M(lot.Sum(x => x.CumulativeAmount))).SemiBold().FontSize(7);
                            Sub().AlignRight().Text(M(lot.Sum(x => x.PreviousAmount))).SemiBold().FontSize(7);
                            Sub().AlignRight().Text(M(lot.Sum(x => x.PeriodAmount))).SemiBold().FontSize(7);
                        }
                    });

                    // Decompte et visas.
                    col.Item().ShowEntire().Row(row =>
                    {
                        row.RelativeItem(1.25f).Border(0.6f).BorderColor("#DCE6F2").Background(Soft).CornerRadius(6).Padding(8).Column(c =>
                        {
                            c.Item().Text("DÉCOMPTE").FontSize(9).SemiBold().LetterSpacing(0.1f).FontColor(Blue);
                            void L(string label, decimal v, bool strong = false, bool minus = false) => c.Item().BorderBottom(0.25f).BorderColor(Line).PaddingVertical(2).Row(x =>
                            {
                                var t = x.RelativeItem().Text(label).FontSize(7.8f);
                                var n = x.ConstantItem(110).AlignRight().Text((minus ? "− " : string.Empty) + M(v) + " " + cur).FontSize(7.8f);
                                if (strong) { t.SemiBold(); n.SemiBold(); }
                                if (minus) n.FontColor("#B4233F");
                            });
                            L("Travaux cumulés HT (× " + r.MarkupFactor.ToString("0.####", Fr) + " majorations du devis)", r.CumulativeHT, true);
                            L("dont situations précédentes", r.PreviousCumulativeHT);
                            L("dont travaux de la période", r.PeriodHT);
                            if (r.RevisionCumulative != 0m) L("Révision des prix cumulée (K période = " + r.RevisionCoefficient.ToString("0.####", Fr) + ")", r.RevisionCumulative);
                            L("Montant cumulé révisé HT", r.CumulativeRevisedHT, true);
                            L("Retenue de garantie " + r.Settings.RetentionPercent.ToString("0.##", Fr) + " %", r.Retention, minus: true);
                            if (r.Advance != 0m) L("Remboursement de l'avance (avance " + M(r.Advance) + ")", r.AdvanceRepaid, minus: true);
                            if (r.PenaltiesCumulative != 0m) L("Pénalités cumulées", r.PenaltiesCumulative, minus: true);
                            L("Net cumulé HT", r.NetHT, true);
                            L("TVA " + r.VatPercent.ToString("0.##", Fr) + " %", r.Vat);
                            L("Net cumulé TTC", r.NetTTC, true);
                            L("Déjà payé (situations précédentes)", r.PreviousNetTTC, minus: true);
                            c.Item().PaddingTop(4).Background(Blue).CornerRadius(4).Padding(5).Row(x =>
                            {
                                x.RelativeItem().Text("MONTANT À PAYER TTC — SITUATION N° " + r.Number).FontColor(Colors.White).SemiBold().FontSize(9);
                                x.AutoItem().Text(M(r.DueTTC) + " " + cur).FontColor(Colors.White).SemiBold().FontSize(9);
                            });
                        });
                        row.ConstantItem(10);
                        row.RelativeItem().Column(c =>
                        {
                            c.Spacing(6);
                            foreach (string who in new[] { "L'entreprise", "Le maître d'œuvre (vérification)", "Le maître d'ouvrage (bon à payer)" })
                            {
                                c.Item().Height(48).Border(0.6f).BorderColor("#C9D6E6").CornerRadius(4).Padding(5).Column(v =>
                                {
                                    v.Item().Text(who).FontSize(7.5f).SemiBold().FontColor(Blue);
                                    v.Item().Text("Date, nom et signature").FontSize(6.5f).FontColor(Muted);
                                });
                            }
                        });
                    });
                    col.Item().Text("* avancement corrigé à la main.  " + string.Join(" ", r.Notes)).FontSize(6.5f).Italic().FontColor(Muted);
                });
                page.Footer().AlignRight().Text(t =>
                {
                    t.DefaultTextStyle(x => x.FontSize(7).FontColor(Muted));
                    t.Span("Situation de travaux n° " + r.Number + " — page ");
                    t.CurrentPageNumber();
                });
            });
        }

        private static void Card(RowDescriptor row, string label, string value, string color, bool last = false)
        {
            row.RelativeItem().Background(Soft).CornerRadius(8).Border(0.6f).BorderColor("#DCE6F2").Row(r =>
            {
                r.ConstantItem(3).Background(color).CornerRadius(1.5f);
                r.RelativeItem().PaddingVertical(6).PaddingHorizontal(8).Column(c =>
                {
                    c.Item().Text(label).FontSize(6.8f).SemiBold().LetterSpacing(0.1f).FontColor(Muted);
                    c.Item().Text(value).FontSize(11).Light().FontColor(Blue);
                });
            });
            if (!last) row.ConstantItem(6);
        }
    }
}

using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using DanCI.BOQ.Core.Planning;
using QuestPDF.Fluent;
using QuestPDF.Helpers;
using QuestPDF.Infrastructure;

namespace DanCI.BOQ.Export.Pdf
{
    /// <summary>Page « Suivi de chantier » du PDF : indicateurs de la valeur acquise, avancement par niveau et par lot, taches en retard.</summary>
    internal static class TrackingPdf
    {
        private static readonly CultureInfo Fr = CultureInfo.GetCultureInfo("fr-FR");
        private const string Blue = "#13294B";
        private const string Cyan = "#0097B2";
        private const string Muted = "#6B7A90";
        private const string Soft = "#F3F7FC";

        public static void Page(IDocumentContainer doc, ExportContext ctx)
        {
            TrackingReport r = ctx.Tracking;
            if (r == null) return;
            string cur = ctx.Boq.Currency.ToString();
            doc.Page(page =>
            {
                page.Size(PageSizes.A4);
                page.Margin(14, Unit.Millimetre);
                page.Background().Svg(size => PdfChrome.LightPage(size.Width, size.Height)); // 0.195.0 : habillage cockpit
                page.DefaultTextStyle(t => t.FontSize(8.5f).FontColor("#1E2A3B"));
                page.Header().Column(h =>
                {
                    h.Item().Row(row =>
                    {
                        row.RelativeItem().Text("Suivi de chantier").Light().FontSize(18).FontColor(Blue);
                        row.AutoItem().AlignBottom().Text("Date d'état : " + r.StatusDate.ToString("dddd dd MMMM yyyy", Fr)).FontSize(9).FontColor(Muted);
                    });
                    h.Item().PaddingTop(4).Height(3).Svg(BoqPdfWriter.Rule(560)).FitArea();
                });
                page.Content().PaddingTop(8).Column(col =>
                {
                    col.Spacing(8);
                    TrackingRow p = r.Project;
                    col.Item().Row(row =>
                    {
                        Card(row, "BUDGET (BAC)", Money(p.Budget) + " " + cur, "#5B9BD5");
                        Card(row, "VALEUR PLANIFIÉE", Money(p.Planned) + " · " + p.PlannedPercent.ToString("0", Fr) + " %", "#8FA6C8");
                        Card(row, "VALEUR ACQUISE", Money(p.Earned) + " · " + p.ActualPercent.ToString("0", Fr) + " %", "#2EBD6B");
                        Card(row, "SPI (DÉLAIS)", p.Spi.HasValue ? p.Spi.Value.ToString("0.00", Fr) : "—", "#00B8D4", last: true);
                    });
                    col.Item().Row(row =>
                    {
                        Card(row, "ÉCART DE DÉLAI", (p.ScheduleVariance >= 0 ? "+" : string.Empty) + Money(p.ScheduleVariance) + " " + cur, p.ScheduleVariance < 0 ? "#F0306E" : "#2EBD6B");
                        Card(row, "DÉPENSES RÉELLES", p.Actual.HasValue ? Money(p.Actual.Value) + " " + cur : "non saisies", "#FFC21A");
                        Card(row, "CPI · FIN ESTIMÉE", (p.Cpi.HasValue ? p.Cpi.Value.ToString("0.00", Fr) : "—") +
                                                       (r.EstimateAtCompletion.HasValue ? " · " + Money(r.EstimateAtCompletion.Value) : string.Empty), "#FF7A59");
                        Card(row, "FIN PRÉVISIONNELLE", r.ForecastFinish.HasValue ? r.ForecastFinish.Value.ToString("dd/MM/yyyy", Fr) : "—", "#9A7BFF", last: true);
                    });
                    // Legende des couleurs de la vue 3D.
                    var counts = r.States.GroupBy(kv => kv.Value).ToDictionary(g => g.Key, g => g.Count());
                    col.Item().Inlined(inl =>
                    {
                        inl.Spacing(10);
                        foreach (TrackingState s in new[] { TrackingState.Done, TrackingState.DoneAhead, TrackingState.InProgress, TrackingState.Late, TrackingState.Upcoming, TrackingState.NotDone })
                        {
                            inl.Item().Row(r =>
                            {
                                r.AutoItem().AlignMiddle().Width(9).Height(9).Background(TrackingReport.Color(s)).CornerRadius(2);
                                r.AutoItem().PaddingLeft(4).Text(TrackingReport.Label(s) + " (" + (counts.TryGetValue(s, out int c) ? c : 0) + ")").FontSize(7.8f);
                            });
                        }
                    });
                    Table(col, "AVANCEMENT PAR NIVEAU", r.Levels, cur);
                    Table(col, "AVANCEMENT PAR LOT", r.Lots, cur);
                    var late = r.Tasks.Where(t => t.ElementsLate > 0 || (t.Spi.HasValue && t.Spi.Value < 0.9)).OrderBy(t => t.ScheduleVariance).Take(12).ToList();
                    if (late.Count > 0) Table(col, "TÂCHES EN RETARD (les plus grands écarts)", late, cur);
                    col.Item().PaddingTop(4).Text(string.Join(" ", r.Notes)).FontSize(7).Italic().FontColor(Muted);
                });
                page.Footer().AlignRight().Text(t =>
                {
                    t.DefaultTextStyle(x => x.FontSize(7).FontColor(Muted));
                    t.Span("Suivi de chantier — page ");
                    t.CurrentPageNumber();
                });
            });
        }

        private static string Money(decimal v) => v.ToString("N0", Fr);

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

        private static void Table(ColumnDescriptor col, string title, IReadOnlyList<TrackingRow> rows, string cur)
        {
            col.Item().PaddingTop(2).Text(title).FontSize(10).Light().LetterSpacing(0.08f).FontColor(Blue);
            col.Item().Table(table =>
            {
                table.ColumnsDefinition(c =>
                {
                    c.RelativeColumn(3.2f); c.ConstantColumn(62); c.ConstantColumn(96); c.ConstantColumn(56); c.ConstantColumn(56); c.ConstantColumn(56); c.ConstantColumn(34);
                });
                table.Header(h =>
                {
                    foreach (string x in new[] { "Désignation", "Budget", "Prévu / réel", "Planifié", "Acquis", "Écart", "SPI" })
                        h.Cell().Background(Blue).PaddingVertical(4).PaddingHorizontal(4).Text(x).FontColor(Colors.White).SemiBold().FontSize(7.5f);
                });
                int k = 0;
                foreach (TrackingRow t in rows)
                {
                    string bg = k++ % 2 == 1 ? "#F6F9FD" : "#FFFFFF";
                    IContainer Cell() => table.Cell().Background(bg).BorderBottom(0.25f).BorderColor("#E3EAF3").PaddingVertical(3).PaddingHorizontal(4);
                    Cell().Text(t.Label).FontSize(7.8f);
                    Cell().AlignRight().Text(Money(t.Budget)).FontSize(7.8f);
                    Cell().AlignMiddle().Column(c =>
                    {
                        c.Item().Height(4).Row(b =>
                        {
                            float pl = (float)Math.Max(0.001, Math.Min(1, t.PlannedPercent / 100));
                            b.RelativeItem(pl).Background("#8FA6C8").CornerRadius(2);
                            if (pl < 0.999f) b.RelativeItem(1 - pl).Background("#E3EAF3").CornerRadius(2);
                        });
                        c.Item().PaddingTop(2).Height(4).Row(b =>
                        {
                            float ac = (float)Math.Max(0.001, Math.Min(1, t.ActualPercent / 100));
                            b.RelativeItem(ac).Background("#2EBD6B").CornerRadius(2);
                            if (ac < 0.999f) b.RelativeItem(1 - ac).Background("#E3EAF3").CornerRadius(2);
                        });
                        c.Item().Text(t.PlannedPercent.ToString("0", Fr) + " % / " + t.ActualPercent.ToString("0", Fr) + " %").FontSize(6.5f).FontColor(Muted);
                    });
                    Cell().AlignRight().Text(Money(t.Planned)).FontSize(7.8f);
                    Cell().AlignRight().Text(Money(t.Earned)).FontSize(7.8f);
                    Cell().AlignRight().Text((t.ScheduleVariance >= 0 ? "+" : string.Empty) + Money(t.ScheduleVariance)).FontSize(7.8f).SemiBold()
                        .FontColor(t.ScheduleVariance < -0.5m ? "#D6336C" : t.ScheduleVariance > 0.5m ? "#2E9E5B" : Muted);
                    Cell().AlignRight().Text(t.Spi.HasValue ? t.Spi.Value.ToString("0.00", Fr) : "—").FontSize(7.8f);
                }
            });
        }
    }
}

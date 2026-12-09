using System.Globalization;
using System.Linq;
using DanCI.BOQ.Core;
using DanCI.BOQ.Core.Audit;
using QuestPDF.Fluent;
using QuestPDF.Helpers;
using QuestPDF.Infrastructure;

namespace DanCI.BOQ.Export.Pdf
{
    /// <summary>
    /// « Charte de modélisation DanCI » : document autonome (couverture, exigences par thème, pourquoi,
    /// comment corriger dans Revit) et, si une maquette a été analysée, son contrôle noté.
    /// Le contrôle seul est aussi une page du PDF du devis.
    /// </summary>
    public static class CharterPdf
    {
        private static readonly CultureInfo Fr = CultureInfo.GetCultureInfo("fr-FR");
        private const string Blue = "#13294B";
        private const string Night = "#0B1730";
        private const string Cyan = "#0097B2";
        private const string Soft = "#F3F7FC";
        private const string Ink = "#1E2A3B";
        private const string Muted = "#6B7A90";

        /// <param name="check">Controle de la maquette analysee (facultatif).</param>
        /// <param name="projectTitle">Projet controle (facultatif).</param>
        public static byte[] Generate(ModelCheckReport check = null, string projectTitle = null)
        {
            BoqPdfWriter.EnsureConfigured();
            return Document.Create(doc =>
            {
                doc.Page(page =>
                {
                    page.Size(PageSizes.A4);
                    page.Margin(0);
                    page.PageColor(Night);
                    page.Background().Svg(UserGuidePdf.CoverBackground(forQuote: true));
                    page.Content().PaddingHorizontal(56).PaddingTop(150).Column(col =>
                    {
                        col.Item().Text("CHARTE DE MODÉLISATION").FontSize(10).SemiBold().LetterSpacing(0.3f).FontColor("#6FD3E6");
                        col.Item().PaddingTop(10).Text("Une maquette").FontSize(40).Light().FontColor("#F2F6FF");
                        col.Item().Text("prête pour le métré").FontSize(40).Light().FontColor("#BFEFFF");
                        col.Item().Height(26);
                        col.Item().Width(330).Text("Ce que la maquette Revit doit contenir pour que DanCI produise un métré, un devis et un planning justes — " +
                                                    ModelCharter.Rules.Count + " exigences, pourquoi elles comptent, et comment les corriger dans Revit.")
                           .FontSize(11.5f).Light().Italic().FontColor("#C9D6EA");
                        if (check != null)
                        {
                            col.Item().PaddingTop(40).Width(330).Background("#16294A").CornerRadius(10).Padding(14).Column(c =>
                            {
                                c.Item().Text("CONTRÔLE DE LA MAQUETTE" + (string.IsNullOrWhiteSpace(projectTitle) ? string.Empty : " — " + PdfTheme.Clean(projectTitle).ToUpperInvariant()))
                                    .FontSize(8).SemiBold().LetterSpacing(0.15f).FontColor("#6FD3E6");
                                c.Item().PaddingTop(4).Text(check.Score + " / 100").FontSize(30).Light().FontColor("#F2F6FF");
                                c.Item().Text(check.Verdict).FontSize(11).FontColor(check.VerdictColor);
                            });
                        }
                    });
                    page.Footer().PaddingHorizontal(56).PaddingBottom(30).Text("DanCI — Métré & BOQ · version " + ProductInfo.ApplicationVersion + " · Daniel AMISI RIDVAN")
                        .FontSize(8).FontColor("#8FA6C8");
                });
                doc.Page(page =>
                {
                    page.Size(PageSizes.A4);
                    page.MarginHorizontal(46);
                    page.MarginVertical(32);
                    page.DefaultTextStyle(t => t.FontSize(9.5f).LineHeight(1.38f).FontColor(Ink));
                    page.Header().PaddingBottom(8).Column(h =>
                    {
                        h.Item().Row(r =>
                        {
                            r.RelativeItem().Text(t =>
                            {
                                t.Span("DanCI").SemiBold().FontColor(Blue).FontSize(8.5f);
                                t.Span("   Charte de modélisation").FontColor(Muted).FontSize(8);
                            });
                            r.AutoItem().Text(t =>
                            {
                                t.DefaultTextStyle(x => x.FontSize(8).FontColor(Muted));
                                t.CurrentPageNumber();
                                t.Span(" / ");
                                t.TotalPages();
                            });
                        });
                        h.Item().PaddingTop(3).Height(3).Svg(BoqPdfWriter.Rule(520)).FitArea();
                    });
                    page.Content().Column(col =>
                    {
                        col.Spacing(7);
                        col.Item().Text("Pourquoi une charte ?").FontSize(20).Light().FontColor(Blue);
                        col.Item().Text("DanCI mesure ce qui est modélisé, rien de plus. Un élément sans niveau, sans matériau ou en double se retrouve tel quel dans le devis. " +
                                        "Cette charte dit ce que le modeleur doit respecter ; à chaque analyse, DanCI contrôle la maquette, donne une note sur 100 " +
                                        "et désigne les éléments à corriger (onglet Audit, bouton « Sélectionner »).");
                        col.Item().Background(Soft).CornerRadius(8).Padding(10).Column(c =>
                        {
                            c.Item().Text("Lire la note").SemiBold().FontColor(Blue);
                            c.Item().Text("Chaque exigence a un poids. Conforme = tout le poids, à vérifier = la moitié, à corriger = rien. " +
                                          "85 et plus : maquette prête pour le métré. De 60 à 84 : métré possible, points à vérifier. Moins de 60 : maquette à reprendre avant le métré.")
                                .FontSize(9);
                        });
                        foreach (var theme in ModelCharter.Rules.GroupBy(r => r.Theme))
                        {
                            col.Item().PaddingTop(8).Text(theme.Key.ToUpperInvariant()).FontSize(10).SemiBold().LetterSpacing(0.2f).FontColor(Cyan);
                            foreach (CharterRule rule in theme) RuleCard(col, rule, check?.Checks.FirstOrDefault(c => c.Rule.Id == rule.Id));
                        }
                        col.Item().PaddingTop(10).Text("Ce que la charte ne remplace pas").FontSize(14).Light().FontColor(Blue);
                        col.Item().Text("Le contrôle porte sur ce que DanCI sait lire dans la maquette. Il ne vérifie ni la conception, ni les dimensions, ni la conformité aux plans : " +
                                        "le métreur et le BET restent responsables des quantités remises.").FontSize(9).Italic().FontColor(Muted);
                        if (check != null)
                        {
                            col.Item().PageBreak();
                            CheckSection(col, check, projectTitle);
                        }
                    });
                });
            }).GeneratePdf();
        }

        private static void RuleCard(ColumnDescriptor col, CharterRule rule, CharterCheck result)
        {
            col.Item().ShowEntire().Border(0.6f).BorderColor("#DCE6F2").CornerRadius(8).Padding(9).Column(c =>
            {
                c.Item().Row(r =>
                {
                    r.ConstantItem(24).Height(24).Background(Blue).CornerRadius(12).AlignCenter().AlignMiddle()
                     .Text(rule.Number.ToString(Fr)).FontColor(Colors.White).SemiBold().FontSize(9);
                    r.ConstantItem(8);
                    r.RelativeItem().AlignMiddle().Text(rule.Title).FontSize(11).SemiBold().FontColor(Blue);
                    if (result != null)
                        r.AutoItem().AlignMiddle().Background(result.StatusColor).CornerRadius(8).PaddingHorizontal(7).PaddingVertical(2)
                         .Text(result.StatusLabel).FontSize(7.5f).SemiBold().FontColor("#0B1730");
                    r.AutoItem().AlignMiddle().PaddingLeft(6).Text("poids " + rule.Weight).FontSize(7.5f).FontColor(Muted);
                });
                c.Item().PaddingTop(4).Text(t => { t.Span("Exigence : ").SemiBold(); t.Span(rule.Requirement); });
                c.Item().Text(t => { t.Span("Pourquoi : ").SemiBold(); t.Span(rule.Why); });
                c.Item().Background(Soft).CornerRadius(5).Padding(5).Text(t => { t.Span("Dans Revit : ").SemiBold().FontColor(Cyan); t.Span(rule.HowToFix); });
                if (result != null) c.Item().Text("Votre maquette : " + result.Measure).FontSize(8.5f).Italic().FontColor(Muted);
            });
        }

        /// <summary>Tableau du controle (note, verdict, un critere par ligne).</summary>
        internal static void CheckSection(ColumnDescriptor col, ModelCheckReport check, string projectTitle)
        {
            col.Item().Row(r =>
            {
                r.RelativeItem().Column(c =>
                {
                    c.Item().Text("Contrôle de la maquette").FontSize(20).Light().FontColor(Blue);
                    c.Item().Text((string.IsNullOrWhiteSpace(projectTitle) ? string.Empty : PdfTheme.Clean(projectTitle) + " · ") + check.ElementCount + " élément(s) analysé(s), selon la charte de modélisation DanCI")
                        .FontSize(9).FontColor(Muted);
                });
                r.ConstantItem(170).Background(Soft).CornerRadius(8).Border(0.6f).BorderColor("#DCE6F2").Padding(8).Column(c =>
                {
                    c.Item().AlignRight().Text(check.Score + " / 100").FontSize(24).Light().FontColor(Blue);
                    c.Item().AlignRight().Text(check.Verdict).FontSize(8.5f).SemiBold().FontColor(check.VerdictColor == "#FFC21A" ? "#B07A00" : check.VerdictColor);
                });
            });
            col.Item().PaddingTop(6).Table(table =>
            {
                table.ColumnsDefinition(c => { c.ConstantColumn(22); c.RelativeColumn(2.2f); c.ConstantColumn(62); c.RelativeColumn(2.4f); c.ConstantColumn(34); });
                table.Header(h =>
                {
                    foreach (string x in new[] { "N°", "Exigence", "État", "Mesure sur la maquette", "Poids" })
                        h.Cell().Background(Blue).PaddingVertical(4).PaddingHorizontal(4).Text(x).FontColor(Colors.White).SemiBold().FontSize(7.5f);
                });
                int k = 0;
                foreach (CharterCheck c in check.Checks)
                {
                    string bg = k++ % 2 == 1 ? "#F6F9FD" : "#FFFFFF";
                    IContainer Cell() => table.Cell().Background(bg).BorderBottom(0.25f).BorderColor("#E3EAF3").PaddingVertical(3).PaddingHorizontal(4);
                    Cell().Text(c.Rule.Number.ToString(Fr)).FontSize(8);
                    Cell().Text(c.Rule.Title).FontSize(8);
                    Cell().AlignMiddle().Background(c.StatusColor).CornerRadius(6).PaddingHorizontal(4).Text(c.StatusLabel).FontSize(7).SemiBold().FontColor("#0B1730");
                    Cell().Text(c.Measure).FontSize(7.8f);
                    Cell().AlignRight().Text(c.Rule.Weight.ToString(Fr)).FontSize(8);
                }
            });
            col.Item().PaddingTop(4).Text("Éléments à corriger : onglet Audit de DanCI (panneau « Contrôle de la maquette », bouton Sélectionner). " +
                                          "Exigences détaillées : document « Charte de modélisation DanCI ».").FontSize(7.5f).Italic().FontColor(Muted);
        }

        /// <summary>Page « Controle de la maquette » du PDF du devis.</summary>
        internal static void Page(IDocumentContainer doc, ExportContext ctx)
        {
            ModelCheckReport check = ctx.ModelCheck;
            if (check == null) return;
            doc.Page(page =>
            {
                page.Size(PageSizes.A4);
                page.Margin(14, Unit.Millimetre);
                page.Background().Svg(size => PdfChrome.LightPage(size.Width, size.Height)); // 0.195.0 : habillage cockpit
                page.DefaultTextStyle(t => t.FontSize(8.5f).FontColor(Ink));
                page.Content().Column(col => CheckSection(col, check, ctx.ProjectTitle));
                page.Footer().AlignRight().Text(t =>
                {
                    t.DefaultTextStyle(x => x.FontSize(7).FontColor(Muted));
                    t.Span("Contrôle de la maquette — page ");
                    t.CurrentPageNumber();
                });
            });
        }
    }
}

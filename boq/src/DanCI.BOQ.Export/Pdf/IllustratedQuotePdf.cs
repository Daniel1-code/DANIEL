using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using DanCI.BOQ.Core;
using DanCI.BOQ.Core.Dashboard;
using DanCI.BOQ.Core.Engine;
using DanCI.BOQ.Core.Model;
using QuestPDF.Fluent;
using QuestPDF.Helpers;
using QuestPDF.Infrastructure;

namespace DanCI.BOQ.Export.Pdf
{
    /// <summary>
    /// DEVIS ILLUSTRÉ (0.122.0) : un PDF court, prêt à envoyer au client.
    /// 1. Page de garde : logo de l'entreprise (et du client), projet, client, date, total TTC, vue 3D.
    /// 2. Le projet en un coup d'œil : bâtiment étage par étage (montant de chaque niveau), corps d'état.
    /// 3. Le détail : chaque lot, article par article (quantité, prix unitaire, montant), puis les totaux.
    /// Les quantités sont celles du métré, les prix ceux du projet : un article sans prix est écrit
    /// « à chiffrer », jamais estimé. Le devis complet (méthode, hypothèses, audit) reste le PDF « Exporter ».
    /// </summary>
    public static class IllustratedQuotePdf
    {
        private static readonly CultureInfo Fr = CultureInfo.GetCultureInfo("fr-FR");
        private const string Night = "#0B1730";
        private const string Ink = "#1E2A3B";
        private const string Muted = "#6B7A90";
        private const string Soft = "#F3F7FC";
        private const string Line = "#D5DFEA";
        private const string Cyan = "#0097B2";
        private const string Orange = "#E07B00";
        private static readonly string[] TradeColors = { "#0097B2", "#6A4FD6", "#E07B00", "#2E9E6B", "#C2417F", "#B7791F", "#3F6FD8" };

        public static void Write(ExportContext ctx, string path)
        {
            File.WriteAllBytes(path, Generate(ctx));
        }

        public static byte[] Generate(ExportContext ctx)
        {
            if (ctx?.Boq == null) throw new ArgumentException("Aucun BOQ : lancez l'analyse avant le devis illustré.", nameof(ctx));
            BoqPdfWriter.EnsureConfigured();
            BoqResult boq = ctx.Boq;
            string cur = boq.Currency.ToString();
            List<LevelBlock> blocks = LevelBreakdown.Build(boq, ctx.LevelOrder, null, null, null,
                LevelBreakdown.GroundLevel(ctx.LevelOrder, ctx.Configuration?.Extraction));
            DashboardVisuals visuals = DashboardVisuals.Build(blocks, ctx.LevelElevations, null, null, null, cur);
            PartyInfo company = ctx.Company;
            string companyName = Clean(company?.Name);
            if (string.IsNullOrEmpty(companyName)) companyName = "Votre entreprise";

            return Document.Create(doc =>
            {
                Cover(doc, ctx, visuals, companyName, cur);
                Overview(doc, ctx, visuals, companyName, cur);
                Detail(doc, ctx, companyName, cur);
            }).GeneratePdf();
        }

        // ---------------------------------------------------------------------------------------- 1. garde
        private static void Cover(IDocumentContainer doc, ExportContext ctx, DashboardVisuals v, string companyName, string cur)
        {
            BoqResult boq = ctx.Boq;
            doc.Page(page =>
            {
                page.Size(PageSizes.A4);
                page.Margin(0);
                page.PageColor(Night);
                page.Background().Svg(UserGuidePdf.CoverBackground(forQuote: true));
                page.Content().PaddingHorizontal(52).PaddingTop(40).Column(col =>
                {
                    col.Item().Row(row =>
                    {
                        string logo = Existing(ctx.EffectiveLogo);
                        if (logo != null) row.ConstantItem(110).Height(52).AlignLeft().AlignMiddle().Image(logo).FitArea();
                        else row.ConstantItem(0);
                        row.RelativeItem().PaddingLeft(logo != null ? 12 : 0).AlignMiddle().Column(c =>
                        {
                            c.Item().Text(companyName).FontSize(13).SemiBold().FontColor("#F2F6FF");
                            string contact = Join(" · ", ctx.Company?.City, ctx.Company?.Phone, ctx.Company?.Email);
                            if (contact.Length > 0) c.Item().Text(contact).FontSize(8.5f).FontColor("#9FB4D4");
                        });
                        string clientLogo = Existing(ctx.ClientLogo);
                        if (clientLogo != null) row.ConstantItem(80).Height(40).AlignRight().AlignMiddle().Image(clientLogo).FitArea();
                    });
                    col.Item().PaddingTop(70).Text("DEVIS ESTIMATIF").FontSize(10).SemiBold().LetterSpacing(0.3f).FontColor("#6FD3E6");
                    col.Item().PaddingTop(8).Text(Clean(ctx.ProjectTitle)).FontSize(34).Light().FontColor("#F2F6FF");
                    string where = Join(" · ", ctx.Project?.Location, string.IsNullOrWhiteSpace(ctx.Project?.Revision) ? null : "indice " + ctx.Project.Revision);
                    if (where.Length > 0) col.Item().PaddingTop(2).Text(Clean(where)).FontSize(11).FontColor("#BFEFFF");
                    string client = ctx.Project?.ClientParty?.Name ?? ctx.Project?.Client;
                    if (!string.IsNullOrWhiteSpace(client))
                    {
                        col.Item().PaddingTop(18).Text(t =>
                        {
                            t.Span("Pour : ").FontSize(11).FontColor("#9FB4D4");
                            t.Span(Clean(client)).FontSize(12).SemiBold().FontColor("#F2F6FF");
                        });
                    }
                    col.Item().PaddingTop(4).Text("Établi le " + ctx.GeneratedAt.ToString("d MMMM yyyy", Fr)).FontSize(10).FontColor("#9FB4D4");

                    col.Item().PaddingTop(24).Row(row =>
                    {
                        row.RelativeItem(5).Background("#16294A").CornerRadius(12).Padding(16).Column(c =>
                        {
                            c.Item().Text("MONTANT TOTAL TTC").FontSize(8.5f).SemiBold().LetterSpacing(0.15f).FontColor("#6FD3E6");
                            c.Item().PaddingTop(4).Text(Money(boq.TotalIncludingVat) + " " + cur).FontSize(26).Light().FontColor("#F2F6FF");
                            c.Item().PaddingTop(2).Text("dont TVA " + boq.VatPercent.ToString("0.##", Fr) + " % : " + Money(boq.Vat) + " " + cur)
                                .FontSize(9).FontColor("#9FB4D4");
                            if (boq.TotalIncludingVatSecondary.HasValue && boq.SecondaryCurrency.HasValue)
                            {
                                c.Item().Text("soit " + Money(boq.TotalIncludingVatSecondary.Value) + " " + boq.SecondaryCurrency.Value).FontSize(9).FontColor("#9FB4D4");
                            }
                            if (!boq.IsComplete)
                            {
                                c.Item().PaddingTop(6).Text("Des articles restent à chiffrer : ce total est provisoire.").FontSize(9).SemiBold().FontColor("#FFC233");
                            }
                        });
                        row.ConstantItem(14);
                        row.RelativeItem(3).Background("#16294A").CornerRadius(12).Padding(16).Column(c =>
                        {
                            c.Item().Text("EN BREF").FontSize(8.5f).SemiBold().LetterSpacing(0.15f).FontColor("#6FD3E6");
                            c.Item().PaddingTop(6).Text(v.Levels.Count + " niveau(x)").FontSize(11).FontColor("#F2F6FF");
                            c.Item().Text(boq.Lots.Count(l => l.Lines.Count > 0) + " lot(s)").FontSize(11).FontColor("#F2F6FF");
                            c.Item().Text(boq.AllLines.Count() + " article(s)").FontSize(11).FontColor("#F2F6FF");
                        });
                    });

                    string image = Existing(ctx.EffectiveProjectImage);
                    if (image != null)
                    {
                        col.Item().PaddingTop(20).Height(230).Border(0.8f).BorderColor("#335E8C").CornerRadius(10).Padding(4)
                            .AlignCenter().AlignMiddle().Image(image).FitArea();
                    }
                    else
                    {
                        col.Item().PaddingTop(20).Height(230).AlignCenter().AlignMiddle().Svg(BuildingSvg(v, cur, dark: true, 480, 230)).FitArea();
                    }
                });
                page.Footer().PaddingHorizontal(52).PaddingBottom(26).Column(f =>
                {
                    if (!string.IsNullOrEmpty(ctx.LicenseNotice))
                        f.Item().Text(Clean(ctx.LicenseNotice)).FontSize(8).SemiBold().FontColor("#FF6B81");
                    f.Item().Text("Quantités issues de la maquette numérique · prix unitaires du projet · établi avec DanCI — Métré & BOQ " + ProductInfo.ApplicationVersion)
                        .FontSize(7.5f).FontColor("#8FA6C8");
                });
            });
        }

        // ---------------------------------------------------------------------------------------- 2. coup d'oeil
        private static void Overview(IDocumentContainer doc, ExportContext ctx, DashboardVisuals v, string companyName, string cur)
        {
            doc.Page(page =>
            {
                Frame(page, ctx, companyName);
                page.Content().Column(col =>
                {
                    Title(col, "Le projet en un coup d'œil", "Montant de chaque niveau et de chaque corps d'état, à partir du métré de la maquette.");
                    if (v.HasLevels)
                    {
                        col.Item().PaddingTop(6).Height(280).AlignCenter().Svg(BuildingSvg(v, cur, dark: false, 500, 280)).FitArea();
                        col.Item().PaddingTop(8).Table(t =>
                        {
                            t.ColumnsDefinition(c =>
                            {
                                c.RelativeColumn(4);
                                c.RelativeColumn(2);
                                c.RelativeColumn(2);
                                c.RelativeColumn(3);
                            });
                            Header(t, "Niveau", "Articles", "Part", "Montant HT (" + cur + ")");
                            foreach (LevelSlab s in Enumerable.Reverse(v.Levels))
                            {
                                Cell(t).Text(Clean(s.Label));
                                Cell(t).AlignRight().Text(s.ArticleCount.ToString(Fr));
                                Cell(t).AlignRight().Text(PdfTheme.Percent(s.Share));
                                Cell(t).AlignRight().Text(Money(s.Amount) + (s.IsComplete ? string.Empty : " *"));
                            }
                            if (v.Unassigned != null)
                            {
                                Cell(t).Text("Sans niveau / forfaits").Italic();
                                Cell(t).AlignRight().Text(v.Unassigned.ArticleCount.ToString(Fr));
                                Cell(t).AlignRight().Text(PdfTheme.Percent(v.Unassigned.Share));
                                Cell(t).AlignRight().Text(Money(v.Unassigned.Amount) + (v.Unassigned.IsComplete ? string.Empty : " *"));
                            }
                        });
                    }
                    else
                    {
                        col.Item().PaddingTop(10).Text("Aucun niveau dans le métré : le détail par lot suit.").FontColor(Muted);
                    }

                    if (v.HasTrades)
                    {
                        col.Item().PaddingTop(18).Text("PAR CORPS D'ÉTAT").FontSize(9).SemiBold().LetterSpacing(0.12f).FontColor(Cyan);
                        bool anyAmount = v.Trades.Any(x => x.Amount > 0m);
                        int maxArticles = v.Trades.Max(x => x.ArticleCount);
                        int i = 0;
                        foreach (TradeRing tr in v.Trades)
                        {
                            string color = TradeColors[i++ % TradeColors.Length];
                            float share = anyAmount ? (float)tr.Share : (float)tr.ArticleCount / Math.Max(1, maxArticles);
                            col.Item().PaddingTop(6).Row(row =>
                            {
                                row.ConstantItem(150).Text(Clean(tr.Trade)).SemiBold();
                                row.ConstantItem(70).AlignRight().PaddingRight(10).Text(tr.ArticleCount + " art.").FontColor(Muted);
                                row.RelativeItem().AlignMiddle().Height(9).Background(Soft).Row(bar =>
                                {
                                    float w = Math.Max(0.001f, Math.Min(1f, share));
                                    bar.RelativeItem(w).Background(color);
                                    if (w < 1f) bar.RelativeItem(1f - w);
                                });
                                row.ConstantItem(110).AlignRight().Text(anyAmount ? Money(tr.Amount) + " " + cur : "sans prix").FontColor(anyAmount ? Ink : Muted);
                            });
                        }
                    }
                    if (!ctx.Boq.IsComplete)
                    {
                        col.Item().PaddingTop(12).Text("* des articles de ce niveau n'ont pas encore de prix unitaire : ils sont notés « à chiffrer » dans le détail.")
                            .FontSize(8.5f).Italic().FontColor(Orange);
                    }
                });
            });
        }

        // ---------------------------------------------------------------------------------------- 3. detail
        private static void Detail(IDocumentContainer doc, ExportContext ctx, string companyName, string cur)
        {
            BoqResult boq = ctx.Boq;
            doc.Page(page =>
            {
                Frame(page, ctx, companyName);
                page.Content().Column(col =>
                {
                    Title(col, "Le détail du devis", "Quantités du métré, prix unitaires du projet. Un article sans prix est « à chiffrer » : il n'est jamais estimé.");
                    int li = 0;
                    foreach (BoqLotResult lot in boq.Lots.Where(l => l.Lines.Count > 0))
                    {
                        string color = TradeColors[li++ % TradeColors.Length];
                        col.Item().PaddingTop(12).ShowEntire().Row(row =>
                        {
                            row.ConstantItem(4).Background(color);
                            row.RelativeItem().PaddingLeft(8).Text(t =>
                            {
                                t.Span("LOT " + Clean(lot.Code) + "  ").FontSize(10).SemiBold().FontColor(color);
                                t.Span(Clean(lot.Designation)).FontSize(10).SemiBold();
                                if (!string.IsNullOrWhiteSpace(lot.Trade)) t.Span("   " + Clean(lot.Trade)).FontSize(8.5f).FontColor(Muted);
                            });
                        });
                        col.Item().PaddingTop(4).Table(t =>
                        {
                            t.ColumnsDefinition(c =>
                            {
                                c.ConstantColumn(44);
                                c.RelativeColumn(6);
                                c.ConstantColumn(30);
                                c.RelativeColumn(1.7f);
                                c.RelativeColumn(1.9f);
                                c.RelativeColumn(2.2f);
                            });
                            Header(t, "Code", "Désignation", "U", "Quantité", "P.U. (" + cur + ")", "Montant (" + cur + ")");
                            foreach (BoqLine l in lot.Lines)
                            {
                                Cell(t).Text(Clean(l.Code)).FontColor(Muted);
                                Cell(t).Text(Clean(l.Designation));
                                Cell(t).Text(l.Unit.Symbol());
                                Cell(t).AlignRight().Text(l.Quantity.ToString("N2", Fr));
                                if (l.UnitPrice.HasValue) Cell(t).AlignRight().Text(Money(l.UnitPrice.Value));
                                else Cell(t).AlignRight().Text("à chiffrer").Italic().FontColor(Orange);
                                Cell(t).AlignRight().Text(l.Amount.HasValue ? Money(l.Amount.Value) : "—");
                            }
                            t.Cell().ColumnSpan(5).Background(Soft).PaddingVertical(4).PaddingHorizontal(6).AlignRight()
                                .Text("Total lot " + Clean(lot.Code) + (lot.IsComplete ? string.Empty : " (incomplet)")).SemiBold();
                            t.Cell().Background(Soft).PaddingVertical(4).PaddingHorizontal(6).AlignRight().Text(Money(lot.Total)).SemiBold();
                        });
                    }

                    // Totaux
                    col.Item().PaddingTop(18).ShowEntire().AlignRight().Width(300).Column(tot =>
                    {
                        void AddTotal(string label, decimal value, bool strong = false)
                        {
                            tot.Item().PaddingVertical(2).Row(r =>
                            {
                                var a = r.RelativeItem().Text(label);
                                var b = r.ConstantItem(130).AlignRight().Text(Money(value) + " " + cur);
                                if (strong)
                                {
                                    a.SemiBold();
                                    b.SemiBold();
                                }
                            });
                        }
                        AddTotal("Total des travaux", boq.WorksTotal);
                        foreach (MarkupLine m in boq.Markups.Where(m => m.Amount != 0m))
                            AddTotal(Clean(m.Designation) + " (" + m.Percent.ToString("0.##", Fr) + " %)", m.Amount);
                        tot.Item().PaddingTop(2).LineHorizontal(0.6f).LineColor(Line);
                        AddTotal("Total HT", boq.TotalExcludingVat, true);
                        AddTotal("TVA " + boq.VatPercent.ToString("0.##", Fr) + " %", boq.Vat);
                        tot.Item().PaddingTop(4).Background(Night).CornerRadius(6).Padding(8).Row(r =>
                        {
                            r.RelativeItem().Text("TOTAL TTC").SemiBold().FontColor("#BFEFFF");
                            r.AutoItem().Text(Money(boq.TotalIncludingVat) + " " + cur).FontSize(12).SemiBold().FontColor("#F2F6FF");
                        });
                        if (!boq.IsComplete)
                            tot.Item().PaddingTop(4).Text("Total provisoire : des articles restent à chiffrer.").FontSize(8.5f).Italic().FontColor(Orange);
                    });

                    col.Item().PaddingTop(30).ShowEntire().Row(row =>
                    {
                        row.RelativeItem().Column(c =>
                        {
                            c.Item().Text("Bon pour accord — le client").FontSize(9).FontColor(Muted);
                            c.Item().PaddingTop(4).Height(54).Border(0.6f).BorderColor(Line);
                        });
                        row.ConstantItem(20);
                        row.RelativeItem().Column(c =>
                        {
                            c.Item().Text("Pour " + companyName).FontSize(9).FontColor(Muted);
                            c.Item().PaddingTop(4).Height(54).Border(0.6f).BorderColor(Line);
                        });
                    });
                });
            });
        }

        // ---------------------------------------------------------------------------------------- outils
        private static void Frame(PageDescriptor page, ExportContext ctx, string companyName)
        {
            page.Size(PageSizes.A4);
            page.MarginHorizontal(42);
            page.MarginVertical(30);
            page.DefaultTextStyle(t => t.FontSize(9).LineHeight(1.3f).FontColor(Ink));
            page.Header().PaddingBottom(10).Row(r =>
            {
                string logo = Existing(ctx.EffectiveLogo);
                if (logo != null) r.ConstantItem(60).Height(26).AlignLeft().AlignMiddle().Image(logo).FitArea();
                r.RelativeItem().PaddingLeft(logo != null ? 8 : 0).AlignMiddle().Text(t =>
                {
                    t.Span(companyName).SemiBold().FontSize(9).FontColor(Night);
                    t.Span("   Devis — " + Clean(ctx.ProjectTitle)).FontSize(8.5f).FontColor(Muted);
                });
                r.AutoItem().AlignMiddle().Text(t =>
                {
                    t.DefaultTextStyle(x => x.FontSize(8).FontColor(Muted));
                    t.Span("page ");
                    t.CurrentPageNumber();
                    t.Span(" / ");
                    t.TotalPages();
                });
            });
            page.Footer().Column(f =>
            {
                f.Item().LineHorizontal(0.5f).LineColor(Line);
                if (!string.IsNullOrEmpty(ctx.LicenseNotice))
                    f.Item().PaddingTop(3).Text(Clean(ctx.LicenseNotice)).FontSize(7.5f).SemiBold().FontColor("#B4233F");
                f.Item().PaddingTop(3).Text(Join(" · ", companyName, ctx.Company?.Address, ctx.Company?.City, ctx.Company?.Phone, ctx.Company?.Email))
                    .FontSize(7.5f).FontColor(Muted);
            });
        }

        private static void Title(ColumnDescriptor col, string title, string sub)
        {
            col.Item().Row(r =>
            {
                r.ConstantItem(5).Background(Cyan);
                r.RelativeItem().PaddingLeft(10).Column(c =>
                {
                    c.Item().Text(title).FontSize(18).Light().FontColor(Night);
                    c.Item().Text(sub).FontSize(9).FontColor(Muted);
                });
            });
        }

        private static void Header(TableDescriptor t, params string[] titles)
        {
            t.Header(h =>
            {
                foreach (string s in titles)
                    h.Cell().Background(Night).PaddingVertical(4).PaddingHorizontal(6).Text(s).FontSize(8).SemiBold().FontColor("#E6F1FF");
            });
        }

        private static IContainer Cell(TableDescriptor t) =>
            t.Cell().BorderBottom(0.4f).BorderColor(Line).PaddingVertical(3).PaddingHorizontal(6);

        /// <summary>
        /// Batiment etage par etage en SVG (dalles isometriques empilees et ecartees, du bas vers le haut),
        /// avec le nom et le montant de chaque niveau. Dessin seul : les chiffres viennent du metre.
        /// </summary>
        public static string BuildingSvg(DashboardVisuals v, string cur, bool dark, double width, double height)
        {
            var inv = CultureInfo.InvariantCulture;
            var sb = new StringBuilder();
            sb.AppendFormat(inv, "<svg xmlns='http://www.w3.org/2000/svg' width='{0}' height='{1}' viewBox='0 0 {0} {1}'>", width, height);
            List<LevelSlab> levels = v?.Levels ?? new List<LevelSlab>();
            if (levels.Count == 0)
            {
                sb.Append("</svg>");
                return sb.ToString();
            }
            string text = dark ? "#E6F1FF" : "#1E2A3B", sub = dark ? "#9FB4D4" : "#6B7A90";
            string[] stops = { "#22E4FF", "#8B6CFF", "#FF8A00" };
            int n = levels.Count;
            double labelW = width * 0.34, cx = labelW + (width - labelW) / 2;
            // Les etages s'ecartent d'une demi-profondeur de dalle : la pile tient dans la hauteur donnee.
            double thick = Math.Max(5, Math.Min(12, height / (n * 6.0)));
            double half = Math.Min(Math.Min((width - labelW) / 2 - 10, 140), (height - 24 - thick) / (1 + 0.55 * (n - 1)));
            double step = Math.Max(thick + 6, half * 0.55);
            double baseY = height - half / 2 - thick - 10;
            sb.AppendFormat(inv, "<ellipse cx='{0:0.#}' cy='{1:0.#}' rx='{2:0.#}' ry='{3:0.#}' fill='{4}' fill-opacity='0.18'/>",
                cx, baseY + half / 2 + thick + 2, half * 1.1, half * 0.28, stops[0]);
            int largest = 0;
            for (int i = 1; i < n; i++) if (levels[i].Amount > levels[largest].Amount) largest = i;
            for (int i = 0; i < n; i++)
            {
                double y = baseY - i * step;
                double t = n <= 1 ? 0 : (double)i / (n - 1);
                string c = t < 0.5 ? MixHex(stops[0], stops[1], t * 2) : MixHex(stops[1], stops[2], (t - 0.5) * 2);
                bool big = i == largest;
                sb.AppendFormat(inv, "<polygon points='{0:0.#},{1:0.#} {2:0.#},{3:0.#} {4:0.#},{1:0.#} {2:0.#},{5:0.#}' fill='{6}' fill-opacity='{7}' stroke='{8}' stroke-width='{9}'/>",
                    cx - half, y, cx, y - half / 2, cx + half, y + half / 2, c, big ? 0.95 : 0.75, dark ? "#FFFFFF" : "#0B1730", big ? 1.1 : 0.4);
                sb.AppendFormat(inv, "<polygon points='{0:0.#},{1:0.#} {2:0.#},{3:0.#} {2:0.#},{4:0.#} {0:0.#},{5:0.#}' fill='{6}'/>",
                    cx - half, y, cx, y + half / 2, y + half / 2 + thick, y + thick, MixHex(c, "#000000", 0.45));
                sb.AppendFormat(inv, "<polygon points='{0:0.#},{1:0.#} {2:0.#},{3:0.#} {2:0.#},{4:0.#} {0:0.#},{5:0.#}' fill='{6}'/>",
                    cx, y + half / 2, cx + half, y, y + thick, y + half / 2 + thick, MixHex(c, "#000000", 0.65));
                double share = (double)levels[i].Share;
                if (share > 0)
                {
                    double s = Math.Max(0.12, Math.Sqrt(share)) * half * 0.8;
                    sb.AppendFormat(inv, "<polygon points='{0:0.#},{1:0.#} {2:0.#},{3:0.#} {4:0.#},{1:0.#} {2:0.#},{5:0.#}' fill='#FFFFFF' fill-opacity='{6}'/>",
                        cx - s, y, cx, y - s / 2, cx + s, y + s / 2, big ? 0.45 : 0.25);
                }
                sb.AppendFormat(inv, "<line x1='{0:0.#}' y1='{1:0.#}' x2='{2:0.#}' y2='{1:0.#}' stroke='{3}' stroke-width='0.6' stroke-dasharray='1.5 2'/>",
                    labelW - 6, y, cx - half - 4, c);
                sb.AppendFormat(inv, "<text x='{0:0.#}' y='{1:0.#}' font-family='Lato, Segoe UI, sans-serif' font-size='9.5' font-weight='bold' fill='{2}' text-anchor='end'>{3}</text>",
                    labelW - 10, y - 1, big ? c : text, Xml(Shorten(levels[i].Label, 30)));
                sb.AppendFormat(inv, "<text x='{0:0.#}' y='{1:0.#}' font-family='Lato, Segoe UI, sans-serif' font-size='8' fill='{2}' text-anchor='end'>{3}</text>",
                    labelW - 10, y + 9, sub, Xml(Money(levels[i].Amount) + " " + cur + " · " + PdfTheme.Percent(levels[i].Share)));
            }
            sb.Append("</svg>");
            return sb.ToString();
        }

        private static string MixHex(string a, string b, double t)
        {
            t = Math.Max(0, Math.Min(1, t));
            int A(string h, int i) => Convert.ToInt32(h.Substring(1 + i * 2, 2), 16);
            var sb = new StringBuilder("#");
            for (int i = 0; i < 3; i++) sb.Append(((int)Math.Round(A(a, i) + (A(b, i) - A(a, i)) * t)).ToString("X2", CultureInfo.InvariantCulture));
            return sb.ToString();
        }

        private static string Shorten(string s, int max) => string.IsNullOrEmpty(s) || s.Length <= max ? s ?? string.Empty : s.Substring(0, max - 1) + "…";

        private static string Xml(string s) => Clean(s).Replace("&", "&amp;").Replace("<", "&lt;").Replace(">", "&gt;").Replace("'", "&apos;");

        private static string Clean(string s) => PdfTheme.Clean(s);

        private static string Money(decimal v) => PdfTheme.Money(v);

        private static string Existing(string path) => !string.IsNullOrWhiteSpace(path) && File.Exists(path) ? path : null;

        private static string Join(string sep, params string[] parts) =>
            string.Join(sep, parts.Where(p => !string.IsNullOrWhiteSpace(p)).Select(p => Clean(p)));
    }
}

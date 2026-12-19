using System;
using System.Globalization;
using System.IO;
using System.Linq;
using DanCI.BOQ.Core;
using DanCI.BOQ.Core.Model;
using DanCI.BOQ.Core.Pricing;
using QuestPDF.Fluent;
using QuestPDF.Helpers;
using QuestPDF.Infrastructure;

namespace DanCI.BOQ.Export.Pdf
{
    /// <summary>
    /// PDF du devis, pret a signer : en-tete projet, BOQ par lot avec sous-totaux, recapitulatif
    /// avec graphique de repartition, pied de devis, indice de fiabilite, cases de signature.
    /// Les lignes estimees sont marquees (E), comme dans le classeur.
    /// </summary>
    public static class BoqPdfWriter
    {
        // Palette « chic » commune a l'extension : bleu nuit, cyan, violet.
        private const string Blue = "#13294B";
        private const string LightBlue = "#E8EFF8";
        private const string Cyan = "#0097B2";
        private const string MutedInk = "#6B7A90";

        /// <summary>Filet en degrade cyan → violet qui s'efface (SVG).</summary>
        internal static string Rule(int width = 600) =>
            "<svg xmlns='http://www.w3.org/2000/svg' width='" + width + "' height='4' viewBox='0 0 " + width + " 4'><defs><linearGradient id='g' x1='0' x2='1'>" +
            "<stop offset='0' stop-color='#00B8D4'/><stop offset='0.55' stop-color='#6E56CF'/><stop offset='1' stop-color='#6E56CF' stop-opacity='0'/></linearGradient></defs>" +
            "<rect width='" + width + "' height='2.4' rx='1.2' fill='url(#g)'/></svg>";

        /// <summary>Titre de section : texte fin bleu nuit, filet degrade dessous.</summary>
        private static void SectionTitle(ColumnDescriptor col, string title, float topPadding = 0)
        {
            col.Item().PaddingTop(topPadding).Row(r =>
            {
                r.ConstantItem(11).AlignMiddle().Height(11).Svg(PdfChrome.TitleMark()).FitArea();
                r.ConstantItem(7);
                r.RelativeItem().Text(Clean(title)).FontSize(14).Light().FontColor(Blue).LetterSpacing(0.02f);
            });
            col.Item().PaddingBottom(3).Height(3).Svg(Rule(420)).FitArea();
        }
        private static readonly CultureInfo Fr = CultureInfo.GetCultureInfo("fr-FR");

        static BoqPdfWriter()
        {
            // Licence Community de QuestPDF : gratuite pour une entreprise dont le chiffre
            // d'affaires annuel est inferieur a 1 000 000 USD. Eligibilite confirmee par DanCI le
            // 22/11/2026 (README) ; a revoir si le seuil est depasse ou en cas de diffusion.
            QuestPDF.Settings.License = LicenseType.Community;
            // Pas d'exception sur un glyphe absent de la police : le texte est assaini avant.
            QuestPDF.Settings.ThrowOnMissingTextGlyphs = false;
        }

        /// <summary>Declare la licence et les reglages QuestPDF (appel sans effet, declenche le constructeur statique).</summary>
        public static void EnsureConfigured()
        {
        }

        public static void Write(ExportContext ctx, string path)
        {
            if (ctx?.Boq == null) throw new ArgumentException("Aucun BOQ à exporter.", nameof(ctx));
            byte[] pdf = Generate(ctx);
            File.WriteAllBytes(path, pdf);
        }

        public static byte[] Generate(ExportContext ctx) => Compose(ctx).GeneratePdf();

        /// <summary>
        /// Pages du PDF en images PNG, pour l'apercu avant export : MEME document que le fichier
        /// (meme composition), seule la sortie change.
        /// </summary>
        public static System.Collections.Generic.IReadOnlyList<byte[]> GeneratePageImages(ExportContext ctx, int dpi = 110)
        {
            if (ctx?.Boq == null) throw new ArgumentException("Aucun BOQ à prévisualiser.", nameof(ctx));
            return Compose(ctx).GenerateImages(new ImageGenerationSettings
            {
                ImageFormat = ImageFormat.Png,
                RasterDpi = Math.Max(48, Math.Min(200, dpi))
            }).ToList();
        }

        public static IDocument Compose(ExportContext ctx)
        {
            BoqResult boq = ctx.Boq;
            EstimateSettings settings = ctx.Configuration?.Settings ?? new EstimateSettings();
            string cur = boq.Currency.ToString();

            return Document.Create(container =>
            {
                CoverAndDashboardPdf.Cover(container, ctx);
                CoverAndDashboardPdf.Dashboard(container, ctx);
                DesignPdf.Pages(container, ctx);
                container.Page(page =>
            {
                page.Size(PageSizes.A4);
                page.Margin(0);
                page.DefaultTextStyle(t => t.FontSize(8.5f));

                // 0.195.0 : bandeau « cockpit » pleine largeur (nuit, aurores, filet lumineux, coin coupe).
                page.Background().Svg(size => PdfChrome.LightPage(size.Width, size.Height));
                page.Header().Layers(layers =>
                {
                    layers.Layer().Svg(size => PdfChrome.HeaderBand(size.Width, size.Height));
                    layers.PrimaryLayer().PaddingHorizontal(14, Unit.Millimetre).PaddingTop(9, Unit.Millimetre).PaddingBottom(14).Row(row =>
                    {
                        if (!string.IsNullOrEmpty(ctx.EffectiveLogo) && File.Exists(ctx.EffectiveLogo))
                        {
                            row.ConstantItem(70).Height(35).Background(Colors.White).Padding(3).Image(ctx.EffectiveLogo).FitArea();
                            row.ConstantItem(10);
                        }
                        row.RelativeItem().Column(c =>
                        {
                            c.Item().Text("Bordereau des quantités et devis estimatif").Light().FontSize(15).FontColor("#F2F6FF");
                            c.Item().Text(Clean(ctx.ProjectTitle + (string.IsNullOrWhiteSpace(ctx.Project?.Number) ? string.Empty : " — n° " + ctx.Project.Number))).FontSize(10).FontColor("#7FE9FF");
                        });
                        row.ConstantItem(160).AlignRight().Column(c =>
                        {
                            c.Item().AlignRight().Text(Clean(PartyInfo.JoinPublic(" — ", ctx.Company.DisplayShort, ctx.Company.Name == ctx.Company.DisplayShort ? null : ctx.Company.Name))).Bold().FontColor("#F2F6FF");
                            c.Item().AlignRight().Text("Indice : " + Clean(Or(ctx.Project?.Revision, "—"))).FontColor("#9FB4D4");
                            c.Item().AlignRight().Text(Clean(Or(ctx.Project?.IssueDate, ctx.GeneratedAt.ToString("dd/MM/yyyy", Fr)))).FontColor("#9FB4D4");
                        });
                    });
                });

                page.Content().PaddingHorizontal(14, Unit.Millimetre).PaddingTop(8).Column(col =>
                {
                    col.Spacing(6);
                    col.Item().Text(text =>
                    {
                        text.Span("Maître d'ouvrage : ").Bold();
                        text.Span(Clean(Or(ctx.Project?.Client, "—")));
                        text.Span("     Lieu : ").Bold();
                        text.Span(Clean(Or(ctx.Project?.Location, "—")));
                        text.Span("     Montants en ").Bold();
                        text.Span(cur);
                    });

                    // Note de methode en tete : comment ce devis a ete etabli.
                    var method = MethodNote.Build(ctx);
                    if (method.Count > 0)
                    {
                        SectionTitle(col, "NOTE DE MÉTHODE");
                        foreach (var (title, lines) in method)
                        {
                            col.Item().PaddingTop(2).Text(Clean(title)).Bold().FontSize(8.5f).FontColor(Blue);
                            foreach (string l in lines)
                                col.Item().PaddingLeft(8).Row(r => { r.ConstantItem(8).Text("•").FontSize(7.5f); r.RelativeItem().Text(Clean(l)).FontSize(7.5f); });
                        }
                        col.Item().PageBreak();
                    }

                    int unpriced = boq.AllLines.Count(l => !l.Amount.HasValue);
                    if (!boq.IsComplete)
                    {
                        col.Item().Background("#FDECEA").BorderLeft(3).BorderColor("#C00000").PaddingVertical(4).PaddingHorizontal(6).Text(
                            unpriced > 0
                                ? "ATTENTION : " + unpriced + " ligne(s) sans prix unitaire — les totaux sont des MINORANTS du coût réel."
                                : "ATTENTION : devis incomplet (voir l'audit) — les totaux sont des MINORANTS du coût réel.").Bold().FontColor("#C00000");
                    }

                    col.Item().Table(table =>
                    {
                        table.ColumnsDefinition(c =>
                        {
                            c.ConstantColumn(48);
                            c.RelativeColumn();
                            c.ConstantColumn(28);
                            c.ConstantColumn(58);
                            c.ConstantColumn(58);
                            c.ConstantColumn(68);
                        });
                        table.Header(header =>
                        {
                            foreach (string h in new[] { "N°", "Désignation", "Unité", "Quantité", "PU (" + cur + ")", "Montant (" + cur + ")" })
                            {
                                header.Cell().Background(Blue).BorderBottom(1.4f).BorderColor("#00D4EF").Padding(3).Text(h).FontColor(Colors.White).Bold();
                            }
                        });

                        if (settings.IsByLevel)
                        {
                            // BOQ par NIVEAU : chapitre = niveau (cote en m), puis ses sous-lots et leurs articles.
                            var blocks = DanCI.BOQ.Core.Engine.LevelBreakdown.Build(boq, ctx.LevelOrder, null, null, null,
                                DanCI.BOQ.Core.Engine.LevelBreakdown.GroundLevel(ctx.LevelOrder, ctx.Configuration?.Extraction));
                            int chapter = 0;
                            foreach (var b in blocks)
                            {
                                chapter++;
                                string label = DanCI.BOQ.Core.Engine.LevelBreakdown.Label(b.IsWithoutLevel ? null : b.Level, ctx.LevelElevations);
                                string elevation = !b.IsWithoutLevel && ctx.LevelElevations != null && ctx.LevelElevations.ContainsKey(b.Level)
                                    ? label.Substring(label.LastIndexOf('(') + 1).TrimEnd(')') : null;
                                LevelBand(table, 6, "NIVEAU " + chapter + "  ·  " + (b.IsWithoutLevel ? label : b.Level).ToUpperInvariant(), elevation);
                                foreach (var tg in b.Lots.GroupBy(l => l.Trade ?? Trades.Of(l.Code)))
                                {
                                TradeBand(table, 6, tg.Key);
                                foreach (var lot in tg)
                                {
                                    LotBand(table, 6, lot.Code, chapter + "." + lot.Code + "   Lot " + lot.Code + " — " + lot.Designation);
                                    int k = 0;
                                    string group = null;
                                    foreach (var a in lot.Articles)
                                    {
                                        if (a.Line.Group != group) { group = a.Line.Group; GroupBand(table, 6, group); k = 0; }
                                        int decimals = settings.DecimalsFor(a.Unit);
                                        bool z = k++ % 2 == 1;
                                        Cell(table, z).Text(Clean(a.Code)).FontColor(Colors.Grey.Darken2);
                                        Cell(table, z).Text(Clean(a.Line.DesignationWithDerived + (a.Reliability == Reliability.Estimated ? " (E)" : string.Empty)));
                                        Cell(table, z).AlignCenter().Text(a.Unit.Symbol());
                                        Cell(table, z).AlignRight().Text(Number(a.Quantity, decimals));
                                        Cell(table, z).AlignRight().Text(a.UnitPrice.HasValue ? Number(a.UnitPrice.Value, settings.AmountDecimals) : "—");
                                        Cell(table, z).AlignRight().Text(a.Amount.HasValue ? Number(a.Amount.Value, settings.AmountDecimals) : "—").SemiBold();
                                    }
                                    Subtotal(table, 6, "Sous-total lot " + lot.Code + (lot.IsComplete ? string.Empty : " (incomplet)"), Number(lot.Total, settings.AmountDecimals), false);
                                }
                                Subtotal(table, 6, "Sous-total " + tg.Key + " — " + (b.IsWithoutLevel ? "sans niveau" : b.Level), Number(tg.Sum(l => l.Total), settings.AmountDecimals), true);
                                }
                                table.Cell().ColumnSpan(5).Background("#0B1F3A").PaddingVertical(4).PaddingHorizontal(6).AlignRight()
                                    .Text(Clean("TOTAL NIVEAU " + chapter + " — " + label + (b.IsComplete ? string.Empty : " (incomplet)"))).Bold().FontColor(Colors.White);
                                table.Cell().Background("#0B1F3A").PaddingVertical(4).PaddingHorizontal(3).AlignRight()
                                    .Text(Number(b.Total, settings.AmountDecimals)).Bold().FontColor("#7CF2FF");
                            }
                        }
                        else
                        {
                        // Corps d'etat > lot > categorie Revit (ou nature du travail) > lignes par type.
                        string byLotTrade = null;
                        foreach (BoqLotResult lot in boq.Lots)
                        {
                            string lotTrade = lot.Trade ?? Trades.Of(lot.Code);
                            if (lotTrade != byLotTrade) { byLotTrade = lotTrade; TradeBand(table, 6, lotTrade); }
                            LotBand(table, 6, lot.Code, "LOT " + lot.Code + " — " + lot.Designation);
                            int k = 0;
                            string group = null;
                            foreach (BoqLine line in lot.Lines)
                            {
                                if (line.Group != group) { group = line.Group; GroupBand(table, 6, group); k = 0; }
                                int decimals = settings.DecimalsFor(line.Unit);
                                bool z = k++ % 2 == 1;
                                Cell(table, z).Text(Clean(line.Code)).FontColor(Colors.Grey.Darken2);
                                Cell(table, z).Text(Clean(line.DesignationWithDerived + (line.Reliability == Reliability.Estimated ? " (E)" : string.Empty)));
                                Cell(table, z).AlignCenter().Text(line.Unit.Symbol());
                                Cell(table, z).AlignRight().Text(Number(line.Quantity, decimals));
                                Cell(table, z).AlignRight().Text(line.UnitPrice.HasValue ? Number(line.UnitPrice.Value, settings.AmountDecimals) : "—");
                                Cell(table, z).AlignRight().Text(line.Amount.HasValue ? Number(line.Amount.Value, settings.AmountDecimals) : "—").SemiBold();
                            }
                            Subtotal(table, 6, "Sous-total LOT " + lot.Code + (lot.IsComplete ? string.Empty : " (incomplet)"), Number(lot.Total, settings.AmountDecimals), true);
                        }
                        }
                    });

                    // Bordereau des prix unitaires (dynamique : articles et variantes du modele, prix en lettres).
                    var bpu = DanCI.BOQ.Core.Pricing.UnitPriceSchedule.Build(boq, ctx.Configuration?.Prices, settings.IsByLevel, ctx.LevelOrder,
                        DanCI.BOQ.Core.Engine.LevelBreakdown.GroundLevel(ctx.LevelOrder, ctx.Configuration?.Extraction), ctx.LevelElevations);
                    if (bpu.Count > 0)
                    {
                        col.Item().PageBreak();
                        SectionTitle(col, "BORDEREAU DES PRIX UNITAIRES" + (settings.IsByLevel ? " NIVEAU PAR NIVEAU" : string.Empty));
                        col.Item().PaddingBottom(4).Text(Clean("Prix hors taxes en " + cur + ", établis pour les ouvrages présents dans le modèle ; sous chaque article, ses variantes " +
                            "(famille, type, matériau) et le prix qui s'y applique. « À CHIFFRER » : aucun prix (rien n'est inventé).")).FontSize(7).Italic().FontColor(Colors.Grey.Darken2);
                        col.Item().Table(table =>
                        {
                            table.ColumnsDefinition(c =>
                            {
                                c.ConstantColumn(42);
                                c.RelativeColumn(4);
                                c.ConstantColumn(30);
                                c.ConstantColumn(62);
                                c.RelativeColumn(3);
                            });
                            table.Header(h =>
                            {
                                foreach (string t in new[] { "N°", "Désignation", "Unité", "PU (" + cur + ")", "Prix unitaire en toutes lettres" })
                                {
                                    h.Cell().Background(Blue).BorderBottom(1.4f).BorderColor("#00D4EF").PaddingVertical(4).PaddingHorizontal(4).Text(t).FontColor(Colors.White).SemiBold().LetterSpacing(0.03f);
                                }
                            });
                            string levelHeader = null, tradeHeader = null, lotCode = null;
                            int bpuIndex = 0;
                            foreach (var row in bpu)
                            {
                                if (row.LevelHeader != null && row.LevelHeader != levelHeader)
                                {
                                    levelHeader = row.LevelHeader; tradeHeader = null; lotCode = null;
                                    LevelBand(table, 5, row.LevelHeader.ToUpperInvariant(), null);
                                }
                                string rowTrade = row.Trade ?? Trades.Of(row.LotCode);
                                if (rowTrade != tradeHeader) { tradeHeader = rowTrade; lotCode = null; TradeBand(table, 5, rowTrade); }
                                if (row.LotCode != lotCode)
                                {
                                    lotCode = row.LotCode;
                                    LotBand(table, 5, row.LotCode, "LOT " + row.LotCode + " — " + row.LotDesignation);
                                    bpuIndex = 0;
                                }
                                bool z = !row.IsVariant && bpuIndex++ % 2 == 1;
                                if (row.IsVariant)
                                {
                                    Cell(table).Text(string.Empty);
                                    Cell(table).Text(Clean(row.Designation)).FontSize(7).FontColor(row.HasOwnPrice ? Blue : Colors.Grey.Darken1);
                                    Cell(table).AlignCenter().Text(row.Unit.Symbol()).FontSize(7);
                                    Cell(table).AlignRight().Text(row.UnitPrice.HasValue ? Number(row.UnitPrice.Value, settings.AmountDecimals) : "à chiffrer").FontSize(7);
                                    Cell(table).Text(Clean(row.UnitPriceInWords)).FontSize(7).Italic();
                                }
                                else
                                {
                                    Cell(table, z).Text(Clean(row.Code)).Bold();
                                    Cell(table, z).Text(Clean(row.Designation)).Bold();
                                    Cell(table, z).AlignCenter().Text(row.Unit.Symbol());
                                    if (row.UnitPrice.HasValue) Cell(table, z).AlignRight().Text(Number(row.UnitPrice.Value, settings.AmountDecimals)).Bold();
                                    else Cell(table, z).AlignRight().Text("À CHIFFRER").Bold().FontColor("#C00000");
                                    Cell(table, z).Text(Clean(row.UnitPriceInWords)).Italic().FontColor("#3A4A63");
                                }
                            }
                        });
                    }

                    // BOQ descriptif : prescriptions, composition reelle du modele, mode de metre.
                    var descriptive = DanCI.BOQ.Core.Pricing.DescriptiveBoq.Build(boq, ctx.Configuration?.Mapping, settings.IsByLevel, ctx.LevelOrder,
                        DanCI.BOQ.Core.Engine.LevelBreakdown.GroundLevel(ctx.LevelOrder, ctx.Configuration?.Extraction), ctx.LevelElevations);
                    if (descriptive.Count > 0)
                    {
                        col.Item().PageBreak();
                        SectionTitle(col, "BORDEREAU DES QUANTITÉS DESCRIPTIF" + (settings.IsByLevel ? " NIVEAU PAR NIVEAU" : string.Empty));
                        col.Item().PaddingBottom(4).Text(Clean("Descriptions tirées du modèle Revit (Description et Commentaires du type) ; en italique : ligne sans description dans le modèle. " +
                            "Composition réelle tirée du modèle Revit : types et nombres, matériaux, niveaux ; mode de métré et fiabilité. Montants hors taxes en " + cur + "."))
                            .FontSize(7).Italic().FontColor(Colors.Grey.Darken2);
                        col.Item().Table(table =>
                        {
                            table.ColumnsDefinition(c =>
                            {
                                c.ConstantColumn(42);
                                c.RelativeColumn();
                                c.ConstantColumn(28);
                                c.ConstantColumn(54);
                                c.ConstantColumn(56);
                                c.ConstantColumn(64);
                            });
                            table.Header(h =>
                            {
                                foreach (string t in new[] { "N°", "Désignation et description", "Unité", "Quantité", "PU (" + cur + ")", "Montant (" + cur + ")" })
                                    h.Cell().Background(Blue).BorderBottom(1.4f).BorderColor("#00D4EF").PaddingVertical(4).PaddingHorizontal(4).Text(t).FontColor(Colors.White).SemiBold().LetterSpacing(0.03f);
                            });
                            string levelHeader = null, tradeHeader = null, lotCode = null, groupHeader = null;
                            int k = 0;
                            foreach (var row in descriptive)
                            {
                                if (row.LevelHeader != null && row.LevelHeader != levelHeader)
                                {
                                    levelHeader = row.LevelHeader; tradeHeader = null; lotCode = null; groupHeader = null;
                                    LevelBand(table, 6, row.LevelHeader.ToUpperInvariant(), null);
                                }
                                if (row.TradeHeader != tradeHeader) { tradeHeader = row.TradeHeader; lotCode = null; TradeBand(table, 6, row.TradeHeader); }
                                if (row.LotCode != lotCode)
                                {
                                    lotCode = row.LotCode; groupHeader = null;
                                    LotBand(table, 6, row.LotCode, "LOT " + row.LotCode + " — " + row.LotDesignation);
                                    k = 0;
                                }
                                if (row.GroupHeader != groupHeader) { groupHeader = row.GroupHeader; GroupBand(table, 6, groupHeader); k = 0; }
                                bool z = k++ % 2 == 1;
                                Cell(table, z).Text(Clean(row.Code)).Bold();
                                Cell(table, z).Column(c =>
                                {
                                    c.Item().Text(Clean(row.Designation)).Bold().FontColor(Blue);
                                    var pres = c.Item().PaddingTop(1).Text(Clean(row.Prescription)).FontSize(7.3f);
                                    if (!row.PrescriptionFromCatalog) pres.Italic();
                                    c.Item().PaddingTop(1).Text(Clean(row.Composition)).FontSize(7).FontColor("#3E4C5E");
                                    c.Item().PaddingTop(1).Text(Clean("Métré : " + row.Measurement)).FontSize(6.5f).FontColor(Colors.Grey.Darken1);
                                    if (!string.IsNullOrEmpty(row.Derived)) c.Item().Text(Clean("Quantités dérivées : " + row.Derived)).FontSize(6.5f).FontColor(Colors.Grey.Darken1);
                                });
                                Cell(table, z).AlignCenter().Text(row.Unit.Symbol());
                                Cell(table, z).AlignRight().Text(Number(row.Quantity, settings.DecimalsFor(row.Unit)));
                                Cell(table, z).AlignRight().Text(row.UnitPrice.HasValue ? Number(row.UnitPrice.Value, settings.AmountDecimals) : "—");
                                Cell(table, z).AlignRight().Text(row.Amount.HasValue ? Number(row.Amount.Value, settings.AmountDecimals) : "—").SemiBold();
                            }
                        });
                    }

                    // Temps unitaires de main-d'oeuvre (heures-homme par unite), totaux par lot.
                    var planning = ctx.Configuration?.Planning ?? new DanCI.BOQ.Core.Planning.PlanningSettings();
                    var times = DanCI.BOQ.Core.Planning.UnitTimes.Build(boq, planning, ctx.Configuration?.Prices);
                    if (times.Count > 0)
                    {
                        var fr = System.Globalization.CultureInfo.GetCultureInfo("fr-FR");
                        col.Item().PageBreak();
                        SectionTitle(col, "TEMPS UNITAIRES DE MAIN-D'ŒUVRE");
                        col.Item().PaddingBottom(4).Text(Clean("Temps unitaire (h.h/u) = " + planning.HoursPerDay.ToString("0.#", fr) + " h/jour × effectif de l'équipe ÷ rendement journalier " +
                            "(config\\planning.json). ESTIMATION à valider par l'entreprise. Taux horaire implicite = main-d'œuvre du PU ÷ temps unitaire."))
                            .FontSize(7).Italic().FontColor(Colors.Grey.Darken2);
                        col.Item().Table(table =>
                        {
                            table.ColumnsDefinition(c =>
                            {
                                c.ConstantColumn(42); c.RelativeColumn(); c.ConstantColumn(26); c.ConstantColumn(50); c.ConstantColumn(46);
                                c.ConstantColumn(30); c.ConstantColumn(46); c.ConstantColumn(54); c.ConstantColumn(42); c.ConstantColumn(48);
                            });
                            table.Header(h =>
                            {
                                foreach (string t in new[] { "N°", "Désignation", "Unité", "Quantité", "Rendement u/j", "Eff.", "T.U. h.h/u", "Heures-homme", "Jours éq.", "Taux " + cur + "/h" })
                                    h.Cell().Background(Blue).BorderBottom(1.4f).BorderColor("#00D4EF").PaddingVertical(4).PaddingHorizontal(4).Text(t).FontColor(Colors.White).SemiBold().LetterSpacing(0.03f).FontSize(7);
                            });
                            foreach (var g in times.GroupBy(x => (x.LotCode, x.LotDesignation)))
                            {
                                LotBand(table, 10, g.Key.LotCode, "LOT " + g.Key.LotCode + " — " + g.Key.LotDesignation);
                                int k = 0;
                                foreach (var x in g)
                                {
                                    bool z = k++ % 2 == 1;
                                    Cell(table, z).Text(Clean(x.Code)).FontSize(7);
                                    Cell(table, z).Text(Clean(x.Designation)).FontSize(7);
                                    Cell(table, z).AlignCenter().Text(x.Unit.Symbol()).FontSize(7);
                                    Cell(table, z).AlignRight().Text(Number(x.Quantity, settings.DecimalsFor(x.Unit))).FontSize(7);
                                    Cell(table, z).AlignRight().Text(x.PerDay.ToString("#,##0.##", fr) + (x.IsDefaultRate ? " *" : string.Empty)).FontSize(7)
                                        .FontColor(x.IsDefaultRate ? "#C05600" : Colors.Black);
                                    Cell(table, z).AlignRight().Text(x.Workers.ToString(fr)).FontSize(7);
                                    Cell(table, z).AlignRight().Text(x.UnitHours.ToString("#,##0.00", fr)).FontSize(7).SemiBold();
                                    Cell(table, z).AlignRight().Text(x.TotalHours.ToString("#,##0.0", fr)).FontSize(7);
                                    Cell(table, z).AlignRight().Text(x.CrewDays.ToString("#,##0.0", fr)).FontSize(7);
                                    Cell(table, z).AlignRight().Text(x.ImpliedHourlyRate.HasValue ? Number(x.ImpliedHourlyRate.Value, 2) : "—").FontSize(7);
                                }
                                Subtotal(table, 10, "Total lot " + g.Key.LotCode + " : " + g.Sum(x => x.TotalHours).ToString("#,##0.0", fr) + " heures-homme, " +
                                    g.Sum(x => x.CrewDays).ToString("#,##0.0", fr) + " jours d'équipe", string.Empty, false);
                            }
                            double total = times.Sum(x => x.TotalHours);
                            Subtotal(table, 10, "TOTAL : " + total.ToString("#,##0", fr) + " heures-homme, soit " +
                                (total / (planning.HoursPerDay > 0 ? planning.HoursPerDay : 8)).ToString("#,##0", fr) + " jours-homme", string.Empty, true);
                        });
                        if (times.Any(x => x.IsDefaultRate))
                            col.Item().PaddingTop(3).Text("* Rendement par défaut (aucun rendement dans config\\planning.json pour cet article et cette unité).").FontSize(6.5f).FontColor("#C05600");
                    }

                    // Sous-detail des prix : deboursé sec par unite, coefficient K, prix de vente, ecart avec le PU.
                    var sd = ctx.EffectiveSubDetail;
                    var subRows = DanCI.BOQ.Core.Pricing.PriceSubDetail.Build(boq, ctx.Configuration?.Materials, planning, sd, ctx.Configuration?.Prices);
                    if (subRows.Count > 0)
                    {
                        var fr = System.Globalization.CultureInfo.GetCultureInfo("fr-FR");
                        int complete = subRows.Count(x => x.IsComplete);
                        col.Item().PageBreak();
                        SectionTitle(col, "SOUS-DÉTAIL DES PRIX — DÉBOURSÉ SEC");
                        col.Item().PaddingBottom(4).Text(Clean("Déboursé sec / u = main-d'œuvre (temps unitaire × taux horaire " +
                            (sd.HourlyRate.HasValue ? Number(sd.HourlyRate.Value, 2) + " " + cur + "/h" : "à renseigner") + ") + matériaux (composition × prix d'achat, pertes comprises) + matériel (% MO). " +
                            "Prix de vente HT = déboursé sec × K = " + sd.SaleCoefficient.ToString("0.000", fr) + " (frais de chantier " + sd.SiteCostsPct.ToString("0.#", fr) + " %, frais généraux " +
                            sd.OverheadPct.ToString("0.#", fr) + " %, aléas " + sd.RiskPct.ToString("0.#", fr) + " %, bénéfice " + sd.ProfitPct.ToString("0.#", fr) + " %). " +
                            complete + " article(s) sur " + subRows.Count + " complets ; aucun prix n'est inventé : les autres restent à renseigner."))
                            .FontSize(7).Italic().FontColor(Colors.Grey.Darken2);
                        col.Item().Table(table =>
                        {
                            table.ColumnsDefinition(c =>
                            {
                                c.ConstantColumn(40); c.RelativeColumn(); c.ConstantColumn(24); c.ConstantColumn(36); c.ConstantColumn(44);
                                c.ConstantColumn(46); c.ConstantColumn(40); c.ConstantColumn(50); c.ConstantColumn(50); c.ConstantColumn(46); c.ConstantColumn(38);
                            });
                            table.Header(h =>
                            {
                                foreach (string t in new[] { "N°", "Désignation", "Unité", "T.U. h.h/u", "M.O. " + cur + "/u", "Matériaux " + cur + "/u", "Matériel " + cur + "/u",
                                                              "Déb. sec " + cur + "/u", "P.V. HT " + cur + "/u", "PU actuel", "Écart" })
                                    h.Cell().Background(Blue).BorderBottom(1.4f).BorderColor("#00D4EF").PaddingVertical(4).PaddingHorizontal(4).Text(t).FontColor(Colors.White).SemiBold().LetterSpacing(0.03f).FontSize(7);
                            });
                            foreach (var g in subRows.GroupBy(x => (x.LotCode, x.LotDesignation)))
                            {
                                LotBand(table, 11, g.Key.LotCode, "LOT " + g.Key.LotCode + " — " + g.Key.LotDesignation);
                                int k = 0;
                                foreach (var x in g)
                                {
                                    bool z = k++ % 2 == 1;
                                    string Money(decimal? v) => v.HasValue ? Number(v.Value, 2) : "à renseigner";
                                    Cell(table, z).Text(Clean(x.Code)).FontSize(7);
                                    Cell(table, z).Text(Clean(x.Designation)).FontSize(7);
                                    Cell(table, z).AlignCenter().Text(x.Unit.Symbol()).FontSize(7);
                                    Cell(table, z).AlignRight().Text(x.UnitHours.ToString("#,##0.00", fr)).FontSize(7);
                                    Cell(table, z).AlignRight().Text(Money(x.Labour)).FontSize(7).FontColor(x.Labour.HasValue ? Colors.Black : "#C05600");
                                    Cell(table, z).AlignRight().Text(x.HasComposition ? Money(x.Materials) : "sans compo.").FontSize(7).FontColor(x.Materials.HasValue ? Colors.Black : "#C05600");
                                    Cell(table, z).AlignRight().Text(Money(x.Equipment)).FontSize(7).FontColor(x.Equipment.HasValue ? Colors.Black : "#C05600");
                                    Cell(table, z).AlignRight().Text(x.DryCost.HasValue ? Number(x.DryCost.Value, 2) : "—").FontSize(7).SemiBold();
                                    Cell(table, z).AlignRight().Text(x.SalePrice.HasValue ? Number(x.SalePrice.Value, 2) : "—").FontSize(7).Bold().FontColor(Blue);
                                    Cell(table, z).AlignRight().Text(x.CurrentPrice.HasValue ? Number(x.CurrentPrice.Value, 2) : "—").FontSize(7);
                                    Cell(table, z).AlignRight().Text(x.GapPct.HasValue ? (x.GapPct.Value > 0 ? "+" : string.Empty) + x.GapPct.Value.ToString("0.0", fr) + " %" : "—").FontSize(7)
                                        .FontColor(x.GapPct.HasValue && System.Math.Abs(x.GapPct.Value) > 15m ? "#B3261E" : Colors.Black);
                                }
                                var done = g.Where(x => x.IsComplete).ToList();
                                Subtotal(table, 11, "Total lot " + g.Key.LotCode + " au prix calculé (" + done.Count + "/" + g.Count() + " articles complets) : " +
                                    Number(done.Sum(x => x.SalePrice.Value * x.Quantity), settings.AmountDecimals) + " " + cur, string.Empty, false);
                            }
                            var all = subRows.Where(x => x.IsComplete).ToList();
                            Subtotal(table, 11, "TOTAL AU PRIX CALCULÉ (HT, articles complets) : " + Number(all.Sum(x => x.SalePrice.Value * x.Quantity), settings.AmountDecimals) + " " + cur,
                                string.Empty, true);
                        });
                        col.Item().PaddingTop(3).Text("Écart = (PU actuel − prix calculé) ÷ prix calculé ; en rouge au-delà de ±15 %. Détail des matériaux par article : classeur Excel, feuille « Sous-détail des prix ».")
                            .FontSize(6.5f).FontColor(Colors.Grey.Darken2);
                    }

                    // Registre des hypotheses a valider : tout ce qui est ESTIME, en un seul endroit.
                    var register = DanCI.BOQ.Core.Validation.AssumptionRegister.Build(boq, ctx.Configuration, ctx.WorkPlan, sd);
                    if (register.Count > 0)
                    {
                        col.Item().PageBreak();
                        SectionTitle(col, "HYPOTHÈSES À VALIDER");
                        int open = register.Count(x => x.IsOpen);
                        col.Item().PaddingBottom(4).Text(Clean("Tout ce que ce devis ESTIME, en un seul endroit : valeur retenue, où elle intervient, montant HT des articles concernés et " +
                            "fichier où la modifier. " + open + " point(s) sur " + register.Count + " restent à valider ou à renseigner. À faire viser par le maître d'ouvrage ou le contrôleur."))
                            .FontSize(7).Italic().FontColor(Colors.Grey.Darken2);
                        col.Item().Table(table =>
                        {
                            table.ColumnsDefinition(c =>
                            {
                                c.ConstantColumn(18); c.ConstantColumn(46); c.RelativeColumn(2.2f); c.RelativeColumn(2.6f); c.RelativeColumn(2f); c.ConstantColumn(52); c.RelativeColumn(1.6f); c.ConstantColumn(50);
                            });
                            table.Header(h =>
                            {
                                foreach (string t in new[] { "N°", "Domaine", "Hypothèse", "Valeur retenue", "Où elle intervient", "Montant exposé", "Où la modifier", "Statut" })
                                    h.Cell().Background(Blue).BorderBottom(1.4f).BorderColor("#00D4EF").PaddingVertical(4).PaddingHorizontal(4).Text(t).FontColor(Colors.White).SemiBold().LetterSpacing(0.03f).FontSize(6.5f);
                            });
                            int k = 0;
                            foreach (var x in register)
                            {
                                bool z = k++ % 2 == 1;
                                string color = x.Status == DanCI.BOQ.Core.Validation.AssumptionRegister.ToFill ? "#B3261E" : x.IsOpen ? "#C05600" : "#1E7A3C";
                                Cell(table, z).Text(x.Number.ToString(Fr)).FontSize(6.5f);
                                Cell(table, z).Text(Clean(x.Domain)).FontSize(6.5f).SemiBold();
                                Cell(table, z).Text(Clean(x.Subject)).FontSize(6.5f);
                                Cell(table, z).Text(Clean(x.Value)).FontSize(6.5f);
                                Cell(table, z).Text(Clean(x.UsedIn)).FontSize(6.5f).FontColor(Colors.Grey.Darken2);
                                Cell(table, z).AlignRight().Text(x.Exposure.HasValue ? Number(x.Exposure.Value, settings.AmountDecimals) : "—").FontSize(6.5f);
                                Cell(table, z).Text(Clean(x.Source)).FontSize(6).FontColor(Colors.Grey.Darken1);
                                Cell(table, z).Text(x.Status).FontSize(6.5f).Bold().FontColor(color);
                            }
                        });
                        col.Item().PaddingTop(6).Row(row =>
                        {
                            row.Spacing(10);
                            foreach (string who in new[] { "Hypothèses vérifiées par", "Validées par le maître d'ouvrage / contrôleur" })
                                row.RelativeItem().Border(0.5f).Height(50).Padding(4).Column(c =>
                                {
                                    c.Item().Text(who).Bold().FontSize(8);
                                    c.Item().Text("Nom, date et signature :").FontSize(7).FontColor(Colors.Grey.Darken1);
                                });
                        });
                    }

                    // Controles de vraisemblance : ratios du projet / fourchettes usuelles, bilan des terres.
                    var checks = DanCI.BOQ.Core.Validation.PlausibilityChecks.Build(boq);
                    if (checks.Count > 0)
                    {
                        col.Item().PageBreak();
                        SectionTitle(col, "CONTRÔLES DE VRAISEMBLANCE DU MÉTRÉ");
                        int warn = checks.Count(x => x.IsWarning);
                        col.Item().PaddingBottom(4).Text(Clean("Ratios du projet comparés aux fourchettes usuelles du bâtiment courant. Un ratio hors fourchette n'est pas une erreur : " +
                            "c'est un point à regarder. " + (warn == 0 ? "Tous les contrôles sont conformes." : warn + " point(s) à vérifier.")))
                            .FontSize(7).Italic().FontColor(Colors.Grey.Darken2);
                        col.Item().Table(table =>
                        {
                            table.ColumnsDefinition(c => { c.RelativeColumn(2.2f); c.RelativeColumn(2.4f); c.RelativeColumn(1.3f); c.ConstantColumn(56); c.RelativeColumn(3f); });
                            table.Header(h =>
                            {
                                foreach (string t in new[] { "Contrôle", "Valeur du projet", "Fourchette usuelle", "Statut", "Que faire" })
                                    h.Cell().Background(Blue).BorderBottom(1.4f).BorderColor("#00D4EF").PaddingVertical(4).PaddingHorizontal(4).Text(t).FontColor(Colors.White).SemiBold().LetterSpacing(0.03f).FontSize(7);
                            });
                            int k = 0;
                            foreach (var x in checks)
                            {
                                bool z = k++ % 2 == 1;
                                string color = x.Status == DanCI.BOQ.Core.Validation.PlausibilityChecks.Ok ? "#1E7A3C" : x.IsWarning ? "#C05600" : "#3E4C5E";
                                Cell(table, z).Text(Clean(x.Subject)).FontSize(7).SemiBold();
                                Cell(table, z).Text(Clean(x.Value)).FontSize(7);
                                Cell(table, z).Text(Clean(x.UsualRange)).FontSize(7);
                                Cell(table, z).Text(x.Status).FontSize(7).Bold().FontColor(color);
                                Cell(table, z).Text(Clean(x.Advice)).FontSize(6.5f).FontColor(Colors.Grey.Darken2);
                            }
                        });
                    }

                    // Recoupement avec Revit : totaux du BOQ / valeurs calculees par Revit.
                    var cross = DanCI.BOQ.Core.Validation.CrossCheck.Build(boq, ctx.RevitTotals);
                    if (cross.Count > 0)
                    {
                        SectionTitle(col, "RECOUPEMENT AVEC REVIT", 10);
                        col.Item().PaddingBottom(4).Text(Clean("Totaux du BOQ comparés aux valeurs calculées par Revit lui-même (Volume et Surface des éléments, nombres, longueurs), maquette hôte. " +
                            "Un écart n'est pas forcément une erreur : il est expliqué.")).FontSize(7).Italic().FontColor(Colors.Grey.Darken2);
                        col.Item().Table(table =>
                        {
                            table.ColumnsDefinition(c => { c.RelativeColumn(2.2f); c.ConstantColumn(58); c.ConstantColumn(58); c.ConstantColumn(26); c.ConstantColumn(40); c.ConstantColumn(58); c.RelativeColumn(3f); });
                            table.Header(h =>
                            {
                                foreach (string t in new[] { "Contrôle", "BOQ", "Revit", "Unité", "Écart", "Statut", "Explication" })
                                    h.Cell().Background(Blue).BorderBottom(1.4f).BorderColor("#00D4EF").PaddingVertical(4).PaddingHorizontal(4).Text(t).FontColor(Colors.White).SemiBold().LetterSpacing(0.03f).FontSize(7);
                            });
                            int k = 0;
                            foreach (var x in cross)
                            {
                                bool z = k++ % 2 == 1;
                                string fmt = x.Unit == "U" ? "N0" : "N2";
                                string color = x.Status == DanCI.BOQ.Core.Validation.CrossCheck.Ok ? "#1E7A3C" : x.IsWarning ? "#B3261E" : "#C05600";
                                Cell(table, z).Text(Clean(x.Subject)).FontSize(7).SemiBold();
                                Cell(table, z).AlignRight().Text(x.Boq.ToString(fmt, Fr)).FontSize(7);
                                Cell(table, z).AlignRight().Text(x.Revit.ToString(fmt, Fr)).FontSize(7);
                                Cell(table, z).AlignCenter().Text(x.Unit).FontSize(7);
                                Cell(table, z).AlignRight().Text(x.GapPct.HasValue ? (x.GapPct.Value > 0 ? "+" : string.Empty) + x.GapPct.Value.ToString("0.0", Fr) + " %" : "—").FontSize(7);
                                Cell(table, z).Text(x.Status).FontSize(7).Bold().FontColor(color);
                                Cell(table, z).Text(Clean(x.Explanation)).FontSize(6.5f).FontColor(Colors.Grey.Darken2);
                            }
                        });
                    }

                    col.Item().PageBreak();
                    if (settings.IsByLevel)
                    {
                        // Recapitulatif par niveau, avant celui par lot.
                        var blocks = DanCI.BOQ.Core.Engine.LevelBreakdown.Build(boq, ctx.LevelOrder, null, null, null,
                            DanCI.BOQ.Core.Engine.LevelBreakdown.GroundLevel(ctx.LevelOrder, ctx.Configuration?.Extraction));
                        SectionTitle(col, "RÉCAPITULATIF PAR NIVEAU");
                        col.Item().Table(table =>
                        {
                            table.ColumnsDefinition(c =>
                            {
                                c.ConstantColumn(60);
                                c.RelativeColumn(3);
                                c.ConstantColumn(80);
                                c.ConstantColumn(40);
                                c.RelativeColumn(2);
                            });
                            foreach (string h in new[] { "Niveau", "Désignation (cote)", "Montant HT", "Part", "Répartition" })
                            {
                                table.Cell().Background(Blue).BorderBottom(1.4f).BorderColor("#00D4EF").Padding(3).Text(h).FontColor(Colors.White).Bold();
                            }
                            int n = 0;
                            decimal all = blocks.Sum(x => x.Total);
                            foreach (var b in blocks)
                            {
                                decimal share = all > 0 ? b.Total / all : 0m;
                                Cell(table).Text("Niveau " + (++n));
                                Cell(table).Text(Clean(DanCI.BOQ.Core.Engine.LevelBreakdown.Label(b.IsWithoutLevel ? null : b.Level, ctx.LevelElevations) +
                                                       " — lots " + string.Join(", ", b.Lots.Select(l => l.Code))));
                                Cell(table).AlignRight().Text(Number(b.Total, settings.AmountDecimals));
                                Cell(table).AlignRight().Text((share * 100m).ToString("0.0", Fr) + " %");
                                Cell(table).AlignMiddle().Element(e => Bar(e, (float)share));
                            }
                        });
                        col.Item().PaddingTop(8);
                    }
                    SectionTitle(col, "RÉCAPITULATIF PAR LOT");
                    decimal works = boq.WorksTotal;
                    col.Item().Table(table =>
                    {
                        table.ColumnsDefinition(c =>
                        {
                            c.ConstantColumn(40);
                            c.RelativeColumn(3);
                            c.ConstantColumn(80);
                            c.ConstantColumn(40);
                            c.RelativeColumn(2);
                        });
                        foreach (string h in new[] { "Lot", "Désignation", "Montant HT", "Part", "Répartition" })
                        {
                            table.Cell().Background(Blue).BorderBottom(1.4f).BorderColor("#00D4EF").Padding(3).Text(h).FontColor(Colors.White).Bold();
                        }
                        foreach (BoqLotResult lot in boq.Lots)
                        {
                            decimal share = works > 0 ? lot.Total / works : 0m;
                            Cell(table).Text(lot.Code);
                            Cell(table).Text(Clean(lot.Designation + (lot.IsComplete ? string.Empty : " (incomplet)")));
                            Cell(table).AlignRight().Text(Number(lot.Total, settings.AmountDecimals));
                            Cell(table).AlignRight().Text((share * 100m).ToString("0.0", Fr) + " %");
                            Cell(table).AlignMiddle().Element(e => Bar(e, (float)share));
                        }
                    });

                    col.Item().PaddingTop(4).AlignRight().Width(300).Table(table =>
                    {
                        table.ColumnsDefinition(c =>
                        {
                            c.RelativeColumn();
                            c.ConstantColumn(95);
                        });
                        void Line(string label, decimal amount, bool strong = false)
                        {
                            var l = table.Cell().Padding(2).AlignRight().Text(Clean(label));
                            var a = table.Cell().Padding(2).AlignRight().Text(Number(amount, settings.AmountDecimals) + " " + cur);
                            if (strong)
                            {
                                l.Bold();
                                a.Bold();
                            }
                        }
                        Line("Total des travaux HT", boq.WorksTotal, true);
                        foreach (MarkupLine m in boq.Markups)
                        {
                            Line(m.Designation + " (" + m.Percent.ToString("0.##", Fr) + " %)", m.Amount);
                        }
                        Line("Total HT", boq.TotalExcludingVat, true);
                        Line("TVA " + boq.VatPercent.ToString("0.##", Fr) + " %", boq.Vat);
                        Line("TOTAL TTC", boq.TotalIncludingVat, true);
                        if (boq.TotalIncludingVatSecondary.HasValue && boq.SecondaryCurrency.HasValue)
                        {
                            table.Cell().ColumnSpan(2).Padding(2).AlignRight().Text(
                                "soit " + Number(boq.TotalIncludingVatSecondary.Value, settings.AmountDecimals) + " " + boq.SecondaryCurrency +
                                " (taux du " + (settings.ExchangeRate?.Date?.ToString("dd/MM/yyyy", Fr) ?? "—") + ")");
                        }
                    });

                    col.Item().PaddingTop(4).Border(0.5f).BorderColor(Blue).Background(LightBlue).Padding(6)
                        .Text(Clean(AmountInWords.Sentence(boq.TotalIncludingVat, boq.Currency)) +
                              (boq.IsComplete ? string.Empty : " (montant INCOMPLET : lignes sans prix)")).Bold().FontColor(Blue);

                    col.Item().Text(text =>
                    {
                        text.Span("(E) : quantité estimée en tout ou partie (ratio, hypothèse), justifiée dans le classeur (feuilles Audit et Hypothèses). ").Italic();
                        text.Span(boq.PricedQuantity == PricedQuantity.Nette
                            ? "Quantités nettes en place ; les pertes sont comprises dans les prix unitaires. "
                            : "Quantités brutes (pertes comprises) ; les prix unitaires sont hors pertes. ").Italic();
                        text.Span(boq.ReliabilityIndex.HasValue
                            ? "Indice de fiabilité : " + (boq.ReliabilityIndex.Value * 100m).ToString("0.0", Fr) + " % du montant issu de quantités mesurées."
                            : "Indice de fiabilité : non calculable (aucun montant).").Italic();
                    });

                    ProjectInfo terms = ctx.Project ?? new ProjectInfo();
                    if (!string.IsNullOrWhiteSpace(terms.ValidityDays) || !string.IsNullOrWhiteSpace(terms.ExecutionTime) ||
                        !string.IsNullOrWhiteSpace(terms.PaymentTerms) || !string.IsNullOrWhiteSpace(terms.Notes) || !string.IsNullOrWhiteSpace(ctx.Company.Bank))
                    {
                        col.Item().PaddingTop(6).Column(c =>
                        {
                            c.Item().Text("CONDITIONS DE L'OFFRE").Bold().FontColor(Blue);
                            if (!string.IsNullOrWhiteSpace(terms.ValidityDays)) c.Item().Text("Validité de l'offre : " + Clean(terms.ValidityDays) + " jours");
                            if (!string.IsNullOrWhiteSpace(terms.ExecutionTime)) c.Item().Text("Délai d'exécution : " + Clean(terms.ExecutionTime));
                            if (!string.IsNullOrWhiteSpace(terms.PaymentTerms)) c.Item().Text("Conditions de paiement : " + Clean(terms.PaymentTerms));
                            if (!string.IsNullOrWhiteSpace(ctx.Company.Bank)) c.Item().Text("Paiement : " + Clean(ctx.Company.Bank));
                            if (!string.IsNullOrWhiteSpace(terms.Notes)) c.Item().Text(Clean(terms.Notes)).Italic();
                        });
                    }

                    // Code QR de verification a cote des signatures.
                    col.Item().PaddingTop(10).Row(row =>
                    {
                        row.ConstantItem(70).Height(70).Image(VerificationCode.Png(VerificationCode.Payload(ctx), 5)).FitArea();
                        row.ConstantItem(8);
                        row.RelativeItem().AlignMiddle().Text(Clean(
                            "Code de vérification : il contient l'émetteur, le projet, l'indice, la date, le montant TTC et l'empreinte complète du métré (" +
                            DanCI.BOQ.Core.Validation.QuantityFingerprint.Short(ctx.Fingerprint) + "…). Une nouvelle analyse du même modèle doit donner la même empreinte ; " +
                            "tout écart signale un devis modifié ou un modèle changé.")).FontSize(7).FontColor(Colors.Grey.Darken2);
                    });

                    var approval = ctx.ApprovalState;
                    if (approval?.ExportNotice != null)
                    {
                        col.Item().PaddingTop(12).Background(approval.IsApproved ? "#E3F6EA" : "#FFF4D6").CornerRadius(4).Padding(5)
                           .Text(Clean(approval.ExportNotice)).FontSize(8.5f).SemiBold().FontColor(approval.IsApproved ? "#1E7A44" : "#8A5A00");
                    }
                    col.Item().PaddingTop(16).Row(row =>
                    {
                        row.Spacing(10);
                        if (approval != null && approval.IsUsed)
                        {
                            // Visas du circuit de validation (date et compte), en plus des cases de signature manuscrite.
                            foreach (var st in approval.Steps)
                            {
                                row.RelativeItem().Border(0.5f).Height(70).Padding(4).Column(c =>
                                {
                                    c.Item().Text(DanCI.BOQ.Core.Validation.ApprovalWorkflow.StepName(st.Step) + " (" + DanCI.BOQ.Core.Validation.ApprovalWorkflow.RoleName(st.Step) + ")").Bold();
                                    c.Item().Text(Clean(st.Text)).FontSize(7.5f).FontColor(st.Status == DanCI.BOQ.Core.Validation.StepStatus.Done ? "#1E7A44" : "#8A5A00");
                                    c.Item().Text("Signature :").FontSize(7).FontColor(Colors.Grey.Darken1);
                                });
                            }
                        }
                        foreach (string who in (approval != null && approval.IsUsed) ? new[] { "Lu et approuvé — Maître d'ouvrage" } : new[] { "Établi par" + (string.IsNullOrWhiteSpace(ctx.Project?.Author) ? " (" + Clean(ctx.Company.DisplayShort) + ")" : " : " + Clean(ctx.Project.Author)), "Vérifié par" + (string.IsNullOrWhiteSpace(ctx.Project?.CheckedBy) ? string.Empty : " : " + Clean(ctx.Project.CheckedBy)), "Lu et approuvé — Maître d'ouvrage" })
                        {
                            row.RelativeItem().Border(0.5f).Height(70).Padding(4).Column(c =>
                            {
                                c.Item().Text(who).Bold();
                                c.Item().Text("Nom, date et signature :").FontSize(7).FontColor(Colors.Grey.Darken1);
                            });
                        }
                    });
                });

                page.Footer().PaddingHorizontal(14, Unit.Millimetre).PaddingBottom(11, Unit.Millimetre).BorderTop(0.6f).BorderColor("#BFE3EE").PaddingTop(4).Row(row =>
                {
                    row.RelativeItem().Column(fc =>
                    {
                        if (!string.IsNullOrEmpty(ctx.LicenseNotice)) fc.Item().Text(Clean(ctx.LicenseNotice)).FontSize(7).SemiBold().FontColor("#B4233F");
                        fc.Item().Text(Clean(ProductInfo.Name + " " + ProductInfo.ApplicationVersion + " — généré le " +
                                                  ctx.GeneratedAt.ToString("dd/MM/yyyy HH:mm", Fr) + " — empreinte du métré " +
                                                  DanCI.BOQ.Core.Validation.QuantityFingerprint.Short(ctx.Fingerprint) +
                                                  (string.IsNullOrWhiteSpace(ctx.LicensedTo) ? string.Empty : " — licence : " + ctx.LicensedTo))).FontSize(7).FontColor(MutedInk);
                    });
                    row.AutoItem().AlignMiddle().Background("#0B1730").Border(0.8f).BorderColor("#00C8E6").PaddingVertical(1.5f).PaddingHorizontal(9).Text(t =>
                    {
                        t.DefaultTextStyle(x => x.FontSize(7).FontColor("#7FE9FF").SemiBold());
                        t.CurrentPageNumber();
                        t.Span(" / ");
                        t.TotalPages();
                    });
                });
            });
                CoverAndDashboardPdf.SchedulePage(container, ctx);
                GanttPages(container, ctx);
                if (ctx.HasTracking) TrackingPdf.Page(container, ctx);
                if (ctx.HasSituation) SituationPdf.Page(container, ctx);
                CoverAndDashboardPdf.MaterialsPage(container, ctx);
                CharterPdf.Page(container, ctx); // controle de la maquette selon la charte
            });
        }

        /// <summary>Planning des travaux : diagramme de Gantt, une ou plusieurs pages A4 paysage.</summary>
        private static void GanttPages(IDocumentContainer doc, ExportContext ctx)
        {
            DanCI.BOQ.Core.Planning.WorkPlan plan = ctx.WorkPlan;
            if (plan == null || plan.Tasks.Count == 0) return;
            foreach (string svg in GanttChart.Pages(plan, Clean(ctx.ProjectTitle), (ctx.Configuration?.Settings ?? new EstimateSettings()).IsByLevel, ctx.LevelElevations))
            {
                doc.Page(page =>
                {
                    page.Size(PageSizes.A4.Landscape());
                    page.Margin(0);
                    // Meme procede que la planche du tableau de bord : SVG a la taille de la page.
                    page.Background().Svg(svg);
                    page.Content().Text(string.Empty);
                });
            }
        }

        private static IContainer Cell(TableDescriptor table) =>
            table.Cell().BorderBottom(0.25f).BorderColor(Colors.Grey.Lighten2).PaddingVertical(2).PaddingHorizontal(3);

        /// <summary>Cellule d'une ligne d'article : une ligne sur deux legerement teintee (lecture facile).</summary>
        private static IContainer Cell(TableDescriptor table, bool zebra) =>
            (zebra ? table.Cell().Background("#F6F9FD") : table.Cell()).BorderBottom(0.25f).BorderColor("#E3EAF3").PaddingVertical(2.5f).PaddingHorizontal(3);

        /// <summary>Bandeau de niveau : fond nuit, filet cyan a gauche, cote dans une etiquette.</summary>
        private static void LevelBand(TableDescriptor table, int columns, string title, string elevation)
        {
            table.Cell().ColumnSpan((uint)columns).PaddingTop(8).Background("#0B1730").BorderBottom(1.2f).BorderColor("#8B6CFF").Row(row =>
            {
                row.ConstantItem(4).Background("#00B8D4").CornerRadius(2);
                row.RelativeItem().PaddingVertical(5.5f).PaddingHorizontal(8).Text(Clean(title)).SemiBold().FontSize(9.5f).FontColor("#EAF6FF").LetterSpacing(0.05f);
                if (!string.IsNullOrEmpty(elevation))
                {
                    row.AutoItem().AlignMiddle().PaddingRight(8).Background("#00B8D4").CornerRadius(7).PaddingVertical(1.5f).PaddingHorizontal(7)
                        .Text(Clean(elevation)).SemiBold().FontSize(8).FontColor("#0B1730");
                }
            });
        }

        /// <summary>Bandeau de corps d'etat (GROS ŒUVRE / SECOND ŒUVRE) : filet bleu a gauche.</summary>
        private static void TradeBand(TableDescriptor table, int columns, string trade)
        {
            table.Cell().ColumnSpan((uint)columns).PaddingTop(3).Background("#EAF0F9").CornerRadius(4).Row(row =>
            {
                row.ConstantItem(3).Background(Cyan).CornerRadius(1.5f);
                row.RelativeItem().PaddingVertical(3.5f).PaddingHorizontal(7).Text(Clean(trade.ToUpperInvariant())).SemiBold().FontSize(8.5f).FontColor(Blue).LetterSpacing(0.1f);
            });
        }

        /// <summary>Intertitre sous le lot : categorie Revit (Poteaux, Murs…) ou nature du travail (Coffrages, Armatures).</summary>
        private static void GroupBand(TableDescriptor table, int columns, string group)
        {
            if (string.IsNullOrWhiteSpace(group)) return;
            table.Cell().ColumnSpan((uint)columns).PaddingLeft(10).PaddingTop(3).BorderBottom(0.3f).BorderColor("#D5DFEC").Row(r =>
            {
                r.ConstantItem(9).AlignMiddle().Height(4).Width(4).Background(Cyan).CornerRadius(2);
                r.RelativeItem().Text(Clean(group)).SemiBold().Italic().FontSize(7.5f).FontColor("#33415C");
            });
        }

        /// <summary>En-tete de lot : pastille de la couleur du lot (la meme que dans la fenetre et le Gantt).</summary>
        private static void LotBand(TableDescriptor table, int columns, string lotCode, string text)
        {
            table.Cell().ColumnSpan((uint)columns).BorderBottom(0.5f).BorderColor(DanCI.BOQ.Core.Dashboard.Palette.ForLot(lotCode)).PaddingTop(3).Row(row =>
            {
                row.ConstantItem(9).AlignMiddle().Height(9).Background(DanCI.BOQ.Core.Dashboard.Palette.ForLot(lotCode)).CornerRadius(4.5f);
                row.RelativeItem().PaddingVertical(2.5f).PaddingHorizontal(6).Text(Clean(text)).SemiBold().FontColor(Blue);
            });
        }

        /// <summary>Ligne de sous-total : libelle a droite, montant encadre.</summary>
        private static void Subtotal(TableDescriptor table, int columns, string label, string amount, bool strong)
        {
            var l = table.Cell().ColumnSpan((uint)(columns - 1)).PaddingVertical(2.5f).PaddingRight(6).AlignRight().Text(Clean(label));
            var a = table.Cell().Background(strong ? "#E3ECF8" : "#F3F7FC").BorderTop(strong ? 0.75f : 0.4f).BorderColor(strong ? Cyan : "#C9D6EA")
                .PaddingVertical(2.5f).PaddingHorizontal(3).AlignRight().Text(amount);
            if (strong) { l.Bold(); a.Bold(); } else { l.Italic().FontColor(Colors.Grey.Darken2); a.SemiBold(); }
        }

        private static void Bar(IContainer container, float share)
        {
            share = Math.Max(0f, Math.Min(1f, share));
            if (share <= 0.0005f)
            {
                container.Height(7);
                return;
            }
            container.Height(7).Row(row =>
            {
                row.RelativeItem(share).Background(Blue);
                if (share < 0.9995f)
                {
                    row.RelativeItem(1f - share);
                }
            });
        }

        private static string Number(decimal value, int decimals) =>
            Clean(value.ToString("N" + Math.Max(0, decimals), Fr));

        /// <summary>Espaces insecables (separateur de milliers francais) remplaces : la police du PDF ne les a pas toutes.</summary>
        private static string Clean(string s) =>
            (s ?? string.Empty).Replace(' ', ' ').Replace(' ', ' ');

        private static string Or(string value, string fallback) => string.IsNullOrWhiteSpace(value) ? fallback : value;
    }
}

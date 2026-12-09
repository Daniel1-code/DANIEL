using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using DanCI.BOQ.Core;
using DanCI.BOQ.Core.Model;
using DanCI.BOQ.Core.Pricing;
using DocumentFormat.OpenXml;
using DocumentFormat.OpenXml.Packaging;
using DocumentFormat.OpenXml.Wordprocessing;
using A = DocumentFormat.OpenXml.Drawing;
using DW = DocumentFormat.OpenXml.Drawing.Wordprocessing;
using PIC = DocumentFormat.OpenXml.Drawing.Pictures;

namespace DanCI.BOQ.Export.Word
{
    /// <summary>
    /// Devis au format Word (.docx), entierement modifiable : page de garde, note de methode, BOQ (par niveau
    /// ou par lot), bordereau des prix unitaires, hypotheses a valider, recapitulatifs, totaux et montant en
    /// lettres, conditions de l'offre, visas et signatures. Memes donnees que le PDF ; rien n'est invente
    /// (« — » ou « À CHIFFRER » quand un prix manque). Aucune dependance a Word : Open XML seulement.
    /// </summary>
    public static class BoqWordWriter
    {
        private const string Blue = "13294B";
        private const string LightBlue = "E8EFF8";
        private const string Night = "0B1F3A";
        private const string Muted = "6B7A90";
        private const string Red = "C00000";
        private const string Zebra = "F5F8FC";
        private const string Cyan = "00C8E6";
        private const string Violet = "7B5CF0";
        private const string Font = "Calibri";
        private static readonly CultureInfo Fr = CultureInfo.GetCultureInfo("fr-FR");

        [ThreadStatic] private static int amountDecimals;

        public static void Write(ExportContext ctx, string path) => File.WriteAllBytes(path, Generate(ctx));

        public static byte[] Generate(ExportContext ctx)
        {
            if (ctx?.Boq == null) throw new InvalidOperationException("Aucun BOQ à exporter : lancez d'abord l'analyse.");
            using (var ms = new MemoryStream())
            {
                using (WordprocessingDocument doc = WordprocessingDocument.Create(ms, WordprocessingDocumentType.Document))
                {
                    MainDocumentPart main = doc.AddMainDocumentPart();
                    main.Document = new Document(new Body());
                    AddStyles(main);
                    var w = new Builder(main, ctx);
                    w.Compose();
                    main.Document.Save();
                }
                return ms.ToArray();
            }
        }

        private sealed class Builder
        {
            private readonly MainDocumentPart main;
            private readonly ExportContext ctx;
            private readonly Body body;
            private readonly BoqResult boq;
            private readonly EstimateSettings settings;
            private readonly string cur;
            private uint imageId = 1;

            public Builder(MainDocumentPart main, ExportContext ctx)
            {
                this.main = main;
                this.ctx = ctx;
                body = main.Document.Body;
                boq = ctx.Boq;
                settings = ctx.Configuration?.Settings ?? new EstimateSettings();
                cur = boq.Currency.ToString();
                amountDecimals = settings.AmountDecimals;
            }

            public void Compose()
            {
                Cover();
                PageBreak();
                Method();
                Boq();
                UnitPrices();
                Assumptions();
                Summary();
                Signatures();
                Section();
            }

            // ---------------------------------------------------------------- page de garde
            private void Cover()
            {
                if (ctx.EffectiveLogo != null) body.Append(new Paragraph(Image(ctx.EffectiveLogo, 4.0, 2.0)));
                body.Append(Para(Clean(PartyInfo.JoinPublic(" — ", ctx.Company.DisplayShort, ctx.Company.Name == ctx.Company.DisplayShort ? null : ctx.Company.Name)),
                    bold: true, color: Blue, size: 12));
                string companyLine = PartyInfo.JoinPublic(" · ", ctx.Company.Address, ctx.Company.City, ctx.Company.Country, ctx.Company.Phone, ctx.Company.Email);
                if (!string.IsNullOrWhiteSpace(companyLine)) body.Append(Para(Clean(companyLine), color: Muted, size: 9));
                body.Append(Para(string.Empty, spaceAfter: 600));
                // 0.195.0 : bloc titre « cockpit » : nuit, trait lumineux a gauche, filet violet dessous.
                var hero = NewTable(new[] { 17.0 }, border: false);
                var heroCell = new TableCell(new TableCellProperties(
                    new TableCellBorders(
                        new LeftBorder { Val = BorderValues.Single, Size = 36, Color = Cyan },
                        new BottomBorder { Val = BorderValues.Single, Size = 12, Color = Violet }),
                    new Shading { Val = ShadingPatternValues.Clear, Fill = Night, Color = "auto" },
                    new TableCellMargin(new TopMargin { Width = "340", Type = TableWidthUnitValues.Dxa }, new LeftMargin { Width = "340", Type = TableWidthUnitValues.Dxa },
                        new BottomMargin { Width = "300", Type = TableWidthUnitValues.Dxa }, new RightMargin { Width = "300", Type = TableWidthUnitValues.Dxa })));
                heroCell.Append(Para("BORDEREAU DES QUANTITÉS & DEVIS ESTIMATIF", bold: true, color: "7FE9FF", size: 10, spaceAfter: 120));
                heroCell.Append(Para(Clean(ctx.ProjectTitle), color: "FFFFFF", size: 28, spaceAfter: 80));
                if (!string.IsNullOrWhiteSpace(ctx.Project?.Number)) heroCell.Append(Para("Projet n° " + Clean(ctx.Project.Number), size: 12, color: "9FB4D4", spaceAfter: 0));
                else heroCell.Append(Para(string.Empty, size: 4, spaceAfter: 0));
                hero.Append(new TableRow(heroCell));
                body.Append(hero);

                string image = ctx.EffectiveProjectImage;
                if (image != null) body.Append(new Paragraph(new ParagraphProperties(new SpacingBetweenLines { Before = "240", After = "240" },
                    new Justification { Val = JustificationValues.Center }), Image(image, 15.0, 9.5)));

                var rows = new List<(string, string)>
                {
                    ("Maître d'ouvrage", Or(ctx.Project?.Client, "—")),
                    ("Lieu", Or(ctx.Project?.Location, "—")),
                    ("Bureau d'études", ctx.Company.DisplayShort),
                    ("Indice", Or(ctx.Project?.Revision, "—")),
                    ("Date", Or(ctx.Project?.IssueDate, ctx.GeneratedAt.ToString("dd/MM/yyyy", Fr))),
                    ("Montant total TTC", Amount(boq.TotalIncludingVat) + " " + cur + (boq.IsComplete ? string.Empty : " (incomplet — minorant)"))
                };
                if (!string.IsNullOrWhiteSpace(ctx.Project?.Author)) rows.Insert(3, ("Établi par", ctx.Project.Author));
                var t = NewTable(new[] { 4.5, 12.0 }, border: false);
                foreach (var (k, v) in rows)
                {
                    var tr = new TableRow();
                    bool money = k.StartsWith("Montant", StringComparison.Ordinal);
                    tr.Append(Underline(Cell(k, fill: Night, bold: true, color: "7FE9FF", size: 9), Cyan));
                    tr.Append(Underline(money ? Cell(v, fill: Night, bold: true, color: "FFFFFF", size: 13) : Cell(v), money ? Violet : "BFE3EE"));
                    t.Append(tr);
                }
                body.Append(t);
                if (!string.IsNullOrWhiteSpace(ctx.LicenseNotice))
                    body.Append(Para(Clean(ctx.LicenseNotice), bold: true, color: "B4233F", size: 9, spaceBefore: 240));
            }

            // ---------------------------------------------------------------- note de methode
            private void Method()
            {
                var method = MethodNote.Build(ctx);
                if (method.Count == 0) return;
                Heading("Note de méthode");
                foreach (var (title, lines) in method)
                {
                    body.Append(Para(Clean(title), bold: true, color: Blue, size: 10, spaceBefore: 120, spaceAfter: 40));
                    foreach (string l in lines) Bullet(l);
                }
                PageBreak();
            }

            // ---------------------------------------------------------------- BOQ
            private void Boq()
            {
                Heading("Bordereau des quantités et devis estimatif" + (settings.IsByLevel ? " — niveau par niveau" : string.Empty));
                body.Append(Para("Maître d'ouvrage : " + Clean(Or(ctx.Project?.Client, "—")) + "     Lieu : " + Clean(Or(ctx.Project?.Location, "—")) +
                                 "     Montants en " + cur, size: 9, color: Muted));
                int unpriced = boq.AllLines.Count(l => !l.Amount.HasValue);
                if (!boq.IsComplete)
                    body.Append(Para(unpriced > 0
                        ? "ATTENTION : " + unpriced + " ligne(s) sans prix unitaire — les totaux sont des MINORANTS du coût réel."
                        : "ATTENTION : devis incomplet (voir l'audit) — les totaux sont des MINORANTS du coût réel.", bold: true, color: Red, size: 9, fill: "FDECEA"));

                double[] widths = { 1.9, 8.6, 1.2, 2.0, 2.0, 2.4 };
                var t = NewTable(widths);
                t.Append(HeaderRow("N°", "Désignation", "Unité", "Quantité", "PU (" + cur + ")", "Montant (" + cur + ")"));
                if (settings.IsByLevel)
                {
                    var blocks = DanCI.BOQ.Core.Engine.LevelBreakdown.Build(boq, ctx.LevelOrder, null, null, null,
                        DanCI.BOQ.Core.Engine.LevelBreakdown.GroundLevel(ctx.LevelOrder, ctx.Configuration?.Extraction));
                    int chapter = 0;
                    foreach (var b in blocks)
                    {
                        chapter++;
                        string label = DanCI.BOQ.Core.Engine.LevelBreakdown.Label(b.IsWithoutLevel ? null : b.Level, ctx.LevelElevations);
                        t.Append(Band("NIVEAU " + chapter + " · " + label.ToUpperInvariant(), 6, Night, "FFFFFF"));
                        foreach (var tg in b.Lots.GroupBy(l => l.Trade ?? Trades.Of(l.Code)))
                        {
                            t.Append(Band(tg.Key.ToUpperInvariant(), 6, LightBlue, Blue));
                            foreach (var lot in tg)
                            {
                                t.Append(Band(chapter + "." + lot.Code + "   Lot " + lot.Code + " — " + lot.Designation, 6, null, Blue));
                                int k = 0;
                                string group = null;
                                foreach (var a in lot.Articles)
                                {
                                    if (a.Line.Group != group) { group = a.Line.Group; if (!string.IsNullOrWhiteSpace(group)) t.Append(Band("▸ " + group, 6, null, Muted, italic: true)); k = 0; }
                                    t.Append(ArticleRow(a.Code, a.Line.DesignationWithDerived, a.Reliability, a.Unit, a.Quantity, a.UnitPrice, a.Amount, k++ % 2 == 1));
                                }
                                t.Append(SubtotalRow("Sous-total lot " + lot.Code + (lot.IsComplete ? string.Empty : " (incomplet)"), lot.Total, false, 6));
                            }
                            t.Append(SubtotalRow("Sous-total " + tg.Key + " — " + (b.IsWithoutLevel ? "sans niveau" : b.Level), tg.Sum(l => l.Total), true, 6));
                        }
                        t.Append(SubtotalRow("TOTAL NIVEAU " + chapter + " — " + label + (b.IsComplete ? string.Empty : " (incomplet)"), b.Total, true, 6, Night, "FFFFFF"));
                    }
                }
                else
                {
                    string trade = null;
                    foreach (BoqLotResult lot in boq.Lots)
                    {
                        string lotTrade = lot.Trade ?? Trades.Of(lot.Code);
                        if (lotTrade != trade) { trade = lotTrade; t.Append(Band(lotTrade.ToUpperInvariant(), 6, LightBlue, Blue)); }
                        t.Append(Band("LOT " + lot.Code + " — " + lot.Designation, 6, null, Blue));
                        int k = 0;
                        string group = null;
                        foreach (BoqLine line in lot.Lines)
                        {
                            if (line.Group != group) { group = line.Group; if (!string.IsNullOrWhiteSpace(group)) t.Append(Band("▸ " + group, 6, null, Muted, italic: true)); k = 0; }
                            t.Append(ArticleRow(line.Code, line.DesignationWithDerived, line.Reliability, line.Unit, line.Quantity, line.UnitPrice, line.Amount, k++ % 2 == 1));
                        }
                        t.Append(SubtotalRow("Sous-total LOT " + lot.Code + (lot.IsComplete ? string.Empty : " (incomplet)"), lot.Total, true, 6));
                    }
                }
                body.Append(t);
                body.Append(Para("(E) : quantité estimée en tout ou partie (ratio, hypothèse), justifiée dans le classeur Excel (feuilles Audit et Hypothèses). " +
                                 (boq.PricedQuantity == PricedQuantity.Nette
                                     ? "Quantités nettes en place ; les pertes sont comprises dans les prix unitaires."
                                     : "Quantités brutes (pertes comprises) ; les prix unitaires sont hors pertes."), italic: true, size: 8, color: Muted, spaceBefore: 80));
            }

            private TableRow ArticleRow(string code, string designation, Reliability reliability, BoqUnit unit, decimal quantity, decimal? pu, decimal? amount, bool zebra)
            {
                string fill = zebra ? Zebra : null;
                var tr = new TableRow(new TableRowProperties(new CantSplit()));
                tr.Append(Cell(code, fill: fill, color: Muted, size: 8));
                tr.Append(Cell(designation + (reliability == Reliability.Estimated ? " (E)" : string.Empty), fill: fill, size: 8));
                tr.Append(Cell(unit.Symbol(), fill: fill, size: 8, align: JustificationValues.Center));
                tr.Append(Cell(Number(quantity, settings.DecimalsFor(unit)), fill: fill, size: 8, align: JustificationValues.Right));
                tr.Append(Cell(pu.HasValue ? Amount(pu.Value) : "—", fill: fill, size: 8, align: JustificationValues.Right));
                tr.Append(Cell(amount.HasValue ? Amount(amount.Value) : "—", fill: fill, size: 8, bold: true, align: JustificationValues.Right));
                return tr;
            }

            // ---------------------------------------------------------------- BPU
            private void UnitPrices()
            {
                var bpu = UnitPriceSchedule.Build(boq, ctx.Configuration?.Prices, settings.IsByLevel, ctx.LevelOrder,
                    DanCI.BOQ.Core.Engine.LevelBreakdown.GroundLevel(ctx.LevelOrder, ctx.Configuration?.Extraction), ctx.LevelElevations);
                if (bpu.Count == 0) return;
                PageBreak();
                Heading("Bordereau des prix unitaires" + (settings.IsByLevel ? " — niveau par niveau" : string.Empty));
                body.Append(Para("Prix hors taxes en " + cur + ", établis pour les ouvrages présents dans le modèle. « À CHIFFRER » : aucun prix (rien n'est inventé).",
                    italic: true, size: 8, color: Muted));
                var t = NewTable(new[] { 1.8, 7.0, 1.2, 2.3, 5.8 });
                t.Append(HeaderRow("N°", "Désignation", "Unité", "PU (" + cur + ")", "Prix unitaire en toutes lettres"));
                string level = null, trade = null, lot = null;
                int i = 0;
                foreach (var row in bpu)
                {
                    if (row.LevelHeader != null && row.LevelHeader != level) { level = row.LevelHeader; trade = null; lot = null; t.Append(Band(row.LevelHeader.ToUpperInvariant(), 5, Night, "FFFFFF")); }
                    string rowTrade = row.Trade ?? Trades.Of(row.LotCode);
                    if (rowTrade != trade) { trade = rowTrade; lot = null; t.Append(Band(rowTrade.ToUpperInvariant(), 5, LightBlue, Blue)); }
                    if (row.LotCode != lot) { lot = row.LotCode; t.Append(Band("LOT " + row.LotCode + " — " + row.LotDesignation, 5, null, Blue)); i = 0; }
                    var tr = new TableRow(new TableRowProperties(new CantSplit()));
                    if (row.IsVariant)
                    {
                        tr.Append(Cell(string.Empty, size: 7));
                        tr.Append(Cell(row.Designation, size: 7, color: row.HasOwnPrice ? Blue : Muted));
                        tr.Append(Cell(row.Unit.Symbol(), size: 7, align: JustificationValues.Center));
                        tr.Append(Cell(row.UnitPrice.HasValue ? Amount(row.UnitPrice.Value) : "à chiffrer", size: 7, align: JustificationValues.Right));
                        tr.Append(Cell(row.UnitPriceInWords, size: 7, italic: true));
                    }
                    else
                    {
                        string fill = i++ % 2 == 1 ? Zebra : null;
                        tr.Append(Cell(row.Code, fill: fill, size: 8, bold: true));
                        tr.Append(Cell(row.Designation, fill: fill, size: 8, bold: true));
                        tr.Append(Cell(row.Unit.Symbol(), fill: fill, size: 8, align: JustificationValues.Center));
                        tr.Append(row.UnitPrice.HasValue
                            ? Cell(Amount(row.UnitPrice.Value), fill: fill, size: 8, bold: true, align: JustificationValues.Right)
                            : Cell("À CHIFFRER", fill: fill, size: 8, bold: true, color: Red, align: JustificationValues.Right));
                        tr.Append(Cell(row.UnitPriceInWords, fill: fill, size: 8, italic: true, color: "3A4A63"));
                    }
                    t.Append(tr);
                }
                body.Append(t);
            }

            // ---------------------------------------------------------------- hypotheses
            private void Assumptions()
            {
                var register = DanCI.BOQ.Core.Validation.AssumptionRegister.Build(boq, ctx.Configuration, ctx.WorkPlan, ctx.EffectiveSubDetail);
                if (register.Count == 0) return;
                PageBreak();
                Heading("Hypothèses à valider");
                int open = register.Count(x => x.IsOpen);
                body.Append(Para("Tout ce que ce devis ESTIME, en un seul endroit. " + open + " point(s) sur " + register.Count +
                                 " restent à valider ou à renseigner. À faire viser par le maître d'ouvrage ou le contrôleur.", italic: true, size: 8, color: Muted));
                var t = NewTable(new[] { 0.8, 2.0, 4.0, 4.0, 3.0, 2.0, 2.0 });
                t.Append(HeaderRow("N°", "Domaine", "Hypothèse", "Valeur retenue", "Où elle intervient", "Montant exposé", "Statut"));
                int k = 0;
                foreach (var x in register)
                {
                    string fill = k++ % 2 == 1 ? Zebra : null;
                    string color = x.Status == DanCI.BOQ.Core.Validation.AssumptionRegister.ToFill ? "B3261E" : x.IsOpen ? "C05600" : "1E7A3C";
                    var tr = new TableRow(new TableRowProperties(new CantSplit()));
                    tr.Append(Cell(x.Number.ToString(Fr), fill: fill, size: 7));
                    tr.Append(Cell(x.Domain, fill: fill, size: 7, bold: true));
                    tr.Append(Cell(x.Subject, fill: fill, size: 7));
                    tr.Append(Cell(x.Value, fill: fill, size: 7));
                    tr.Append(Cell(x.UsedIn, fill: fill, size: 7, color: Muted));
                    tr.Append(Cell(x.Exposure.HasValue ? Amount(x.Exposure.Value) : "—", fill: fill, size: 7, align: JustificationValues.Right));
                    tr.Append(Cell(x.Status, fill: fill, size: 7, bold: true, color: color));
                    t.Append(tr);
                }
                body.Append(t);
                SignatureBoxes(new[] { "Hypothèses vérifiées par", "Validées par le maître d'ouvrage / contrôleur" });
            }

            // ---------------------------------------------------------------- recapitulatifs et totaux
            private void Summary()
            {
                PageBreak();
                if (settings.IsByLevel)
                {
                    var blocks = DanCI.BOQ.Core.Engine.LevelBreakdown.Build(boq, ctx.LevelOrder, null, null, null,
                        DanCI.BOQ.Core.Engine.LevelBreakdown.GroundLevel(ctx.LevelOrder, ctx.Configuration?.Extraction));
                    Heading("Récapitulatif par niveau");
                    var tl = NewTable(new[] { 2.2, 9.6, 3.2, 2.0 });
                    tl.Append(HeaderRow("Niveau", "Désignation (cote)", "Montant HT", "Part"));
                    decimal all = blocks.Sum(x => x.Total);
                    int n = 0;
                    foreach (var b in blocks)
                    {
                        var tr = new TableRow();
                        tr.Append(Cell("Niveau " + (++n), size: 9));
                        tr.Append(Cell(DanCI.BOQ.Core.Engine.LevelBreakdown.Label(b.IsWithoutLevel ? null : b.Level, ctx.LevelElevations) +
                                       " — lots " + string.Join(", ", b.Lots.Select(l => l.Code)), size: 9));
                        tr.Append(Cell(Amount(b.Total), size: 9, align: JustificationValues.Right));
                        tr.Append(Cell(Share(b.Total, all), size: 9, align: JustificationValues.Right));
                        tl.Append(tr);
                    }
                    body.Append(tl);
                    body.Append(Para(string.Empty));
                }
                Heading("Récapitulatif par lot");
                var t = NewTable(new[] { 1.6, 10.2, 3.2, 2.0 });
                t.Append(HeaderRow("Lot", "Désignation", "Montant HT", "Part"));
                foreach (BoqLotResult lot in boq.Lots)
                {
                    var tr = new TableRow();
                    tr.Append(Cell(lot.Code, size: 9));
                    tr.Append(Cell(lot.Designation + (lot.IsComplete ? string.Empty : " (incomplet)"), size: 9));
                    tr.Append(Cell(Amount(lot.Total), size: 9, align: JustificationValues.Right));
                    tr.Append(Cell(Share(lot.Total, boq.WorksTotal), size: 9, align: JustificationValues.Right));
                    t.Append(tr);
                }
                body.Append(t);

                body.Append(Para(string.Empty));
                var tt = NewTable(new[] { 11.0, 6.0 }, border: false);
                void Line(string label, decimal amount, bool strong, string fill = null, string color = null)
                {
                    var tr = new TableRow();
                    tr.Append(Cell(label, bold: strong, fill: fill, color: color, align: JustificationValues.Right));
                    tr.Append(Cell(Amount(amount) + " " + cur, bold: strong, fill: fill, color: color, align: JustificationValues.Right));
                    tt.Append(tr);
                }
                Line("Total des travaux HT", boq.WorksTotal, true);
                foreach (MarkupLine m in boq.Markups) Line(m.Designation + " (" + m.Percent.ToString("0.##", Fr) + " %)", m.Amount, false);
                Line("Total HT", boq.TotalExcludingVat, true);
                Line("TVA " + boq.VatPercent.ToString("0.##", Fr) + " %", boq.Vat, false);
                Line("TOTAL TTC", boq.TotalIncludingVat, true, Blue, "FFFFFF");
                body.Append(tt);
                if (boq.TotalIncludingVatSecondary.HasValue && boq.SecondaryCurrency.HasValue)
                    body.Append(Para("soit " + Amount(boq.TotalIncludingVatSecondary.Value) + " " + boq.SecondaryCurrency + " (taux du " +
                                     (settings.ExchangeRate?.Date?.ToString("dd/MM/yyyy", Fr) ?? "—") + ")", size: 9, align: JustificationValues.Right));
                body.Append(Para(AmountInWords.Sentence(boq.TotalIncludingVat, boq.Currency) + (boq.IsComplete ? string.Empty : " (montant INCOMPLET : lignes sans prix)"),
                    bold: true, color: Blue, fill: LightBlue, spaceBefore: 160));
                body.Append(Para(boq.ReliabilityIndex.HasValue
                    ? "Indice de fiabilité : " + (boq.ReliabilityIndex.Value * 100m).ToString("0.0", Fr) + " % du montant issu de quantités mesurées."
                    : "Indice de fiabilité : non calculable (aucun montant).", italic: true, size: 8, color: Muted));

                ProjectInfo terms = ctx.Project ?? new ProjectInfo();
                if (!string.IsNullOrWhiteSpace(terms.ValidityDays) || !string.IsNullOrWhiteSpace(terms.ExecutionTime) ||
                    !string.IsNullOrWhiteSpace(terms.PaymentTerms) || !string.IsNullOrWhiteSpace(terms.Notes) || !string.IsNullOrWhiteSpace(ctx.Company.Bank))
                {
                    body.Append(Para("CONDITIONS DE L'OFFRE", bold: true, color: Blue, spaceBefore: 200));
                    if (!string.IsNullOrWhiteSpace(terms.ValidityDays)) body.Append(Para("Validité de l'offre : " + terms.ValidityDays + " jours", size: 9));
                    if (!string.IsNullOrWhiteSpace(terms.ExecutionTime)) body.Append(Para("Délai d'exécution : " + terms.ExecutionTime, size: 9));
                    if (!string.IsNullOrWhiteSpace(terms.PaymentTerms)) body.Append(Para("Conditions de paiement : " + terms.PaymentTerms, size: 9));
                    if (!string.IsNullOrWhiteSpace(ctx.Company.Bank)) body.Append(Para("Paiement : " + ctx.Company.Bank, size: 9));
                    if (!string.IsNullOrWhiteSpace(terms.Notes)) body.Append(Para(terms.Notes, size: 9, italic: true));
                }
            }

            // ---------------------------------------------------------------- visas et signatures
            private void Signatures()
            {
                body.Append(Para("Code de vérification (empreinte du métré) : " + DanCI.BOQ.Core.Validation.QuantityFingerprint.Short(ctx.Fingerprint) +
                                 "… Une nouvelle analyse du même modèle doit donner la même empreinte. La version PDF porte le code QR complet.",
                    size: 8, color: Muted, spaceBefore: 200));
                var approval = ctx.ApprovalState;
                if (approval?.ExportNotice != null)
                    body.Append(Para(approval.ExportNotice, bold: true, size: 9, color: approval.IsApproved ? "1E7A44" : "8A5A00",
                        fill: approval.IsApproved ? "E3F6EA" : "FFF4D6", spaceBefore: 120));
                var boxes = new List<(string Title, string Text)>();
                if (approval != null && approval.IsUsed)
                {
                    foreach (var st in approval.Steps)
                        boxes.Add((DanCI.BOQ.Core.Validation.ApprovalWorkflow.StepName(st.Step) + " (" + DanCI.BOQ.Core.Validation.ApprovalWorkflow.RoleName(st.Step) + ")", st.Text));
                    boxes.Add(("Lu et approuvé — Maître d'ouvrage", null));
                }
                else
                {
                    boxes.Add(("Établi par" + (string.IsNullOrWhiteSpace(ctx.Project?.Author) ? " (" + ctx.Company.DisplayShort + ")" : " : " + ctx.Project.Author), null));
                    boxes.Add(("Vérifié par" + (string.IsNullOrWhiteSpace(ctx.Project?.CheckedBy) ? string.Empty : " : " + ctx.Project.CheckedBy), null));
                    boxes.Add(("Lu et approuvé — Maître d'ouvrage", null));
                }
                SignatureBoxes(boxes.Select(b => b.Title).ToArray(), boxes.Select(b => b.Text).ToArray());
            }

            private void SignatureBoxes(string[] titles, string[] texts = null)
            {
                double w = 17.0 / titles.Length;
                var t = NewTable(titles.Select(_ => w).ToArray());
                var tr = new TableRow(new TableRowProperties(new TableRowHeight { Val = 1500, HeightType = HeightRuleValues.AtLeast }, new CantSplit()));
                for (int i = 0; i < titles.Length; i++)
                {
                    var c = Cell(titles[i], bold: true, size: 9);
                    if (texts != null && !string.IsNullOrWhiteSpace(texts[i])) c.Append(Para(texts[i], size: 8, color: "1E7A44"));
                    c.Append(Para("Nom, date et signature :", size: 8, color: Muted));
                    tr.Append(c);
                }
                t.Append(tr);
                body.Append(Para(string.Empty, spaceAfter: 60));
                body.Append(t);
            }

            // ---------------------------------------------------------------- section, en-tete, pied
            private void Section()
            {
                HeaderPart hp = main.AddNewPart<HeaderPart>();
                // 0.195.0 : en-tete en bandeau nuit, texte clair, filet cyan dessous.
                var head = Para("  Bordereau des quantités et devis estimatif — " + Clean(ctx.ProjectTitle) +
                         (string.IsNullOrWhiteSpace(ctx.Project?.Number) ? string.Empty : " — n° " + ctx.Project.Number) +
                         "   ·   Indice " + Or(ctx.Project?.Revision, "—"), size: 8, color: "E6F1FF", fill: Night, bottomBorder: true, spaceAfter: 0);
                hp.Header = new Header(head);
                FooterPart fp = main.AddNewPart<FooterPart>();
                var footer = new Footer();
                if (!string.IsNullOrWhiteSpace(ctx.LicenseNotice)) footer.Append(Para(ctx.LicenseNotice, bold: true, size: 7, color: "B4233F"));
                var p = Para(ProductInfo.Name + " " + ProductInfo.ApplicationVersion + " — généré le " + ctx.GeneratedAt.ToString("dd/MM/yyyy HH:mm", Fr) +
                             " — empreinte " + DanCI.BOQ.Core.Validation.QuantityFingerprint.Short(ctx.Fingerprint) +
                             (string.IsNullOrWhiteSpace(ctx.LicensedTo) ? string.Empty : " — licence : " + ctx.LicensedTo) + "      Page ", size: 7, color: Muted);
                p.ParagraphProperties.PrependChild(new ParagraphBorders(new TopBorder { Val = BorderValues.Single, Size = 6, Color = Cyan, Space = 4 }));
                p.Append(new SimpleField(TextRun("1", 7.5, "0097B2", bold: true)) { Instruction = " PAGE " });
                p.Append(TextRun(" / ", 7.5, "0097B2", bold: true));
                p.Append(new SimpleField(TextRun("1", 7.5, "0097B2", bold: true)) { Instruction = " NUMPAGES " });
                footer.Append(p);
                fp.Footer = footer;

                body.Append(new SectionProperties(
                    new HeaderReference { Type = HeaderFooterValues.Default, Id = main.GetIdOfPart(hp) },
                    new FooterReference { Type = HeaderFooterValues.Default, Id = main.GetIdOfPart(fp) },
                    new PageSize { Width = 11906, Height = 16838 },
                    new PageMargin { Top = 1020, Bottom = 1020, Left = 850, Right = 850, Header = 450, Footer = 450, Gutter = 0 }));
            }

            // ---------------------------------------------------------------- briques
            private void Heading(string text) =>
                body.Append(new Paragraph(new ParagraphProperties(new ParagraphStyleId { Val = "Heading1" }), new Run(new Text(text.ToUpper(Fr)))));

            private void Bullet(string text) =>
                body.Append(new Paragraph(new ParagraphProperties(new SpacingBetweenLines { After = "30" }, new Indentation { Left = "360", Hanging = "200" }),
                    TextRun("•  " + Clean(text), 9, null)));

            private void PageBreak() => body.Append(new Paragraph(new Run(new Break { Type = BreakValues.Page })));

            private Run Image(string path, double maxWidthCm, double maxHeightCm)
            {
                (int px, int py) = PixelSize(path);
                if (px <= 0 || py <= 0) return new Run();
                double wCm = maxWidthCm, hCm = wCm * py / px;
                if (hCm > maxHeightCm) { hCm = maxHeightCm; wCm = hCm * px / py; }
                long cx = (long)(wCm * 360000), cy = (long)(hCm * 360000);
                bool png = path.EndsWith(".png", StringComparison.OrdinalIgnoreCase);
                ImagePart part = main.AddImagePart(png ? ImagePartType.Png : ImagePartType.Jpeg);
                using (FileStream fs = File.OpenRead(path)) part.FeedData(fs);
                string rid = main.GetIdOfPart(part);
                uint id = imageId++;
                var graphic = new A.Graphic(new A.GraphicData(
                    new PIC.Picture(
                        new PIC.NonVisualPictureProperties(new PIC.NonVisualDrawingProperties { Id = 0U, Name = "image" + id }, new PIC.NonVisualPictureDrawingProperties()),
                        new PIC.BlipFill(new A.Blip { Embed = rid }, new A.Stretch(new A.FillRectangle())),
                        new PIC.ShapeProperties(new A.Transform2D(new A.Offset { X = 0L, Y = 0L }, new A.Extents { Cx = cx, Cy = cy }),
                            new A.PresetGeometry(new A.AdjustValueList()) { Preset = A.ShapeTypeValues.Rectangle })))
                { Uri = "http://schemas.openxmlformats.org/drawingml/2006/picture" });
                var inline = new DW.Inline(
                    new DW.Extent { Cx = cx, Cy = cy },
                    new DW.EffectExtent { LeftEdge = 0L, TopEdge = 0L, RightEdge = 0L, BottomEdge = 0L },
                    new DW.DocProperties { Id = id, Name = "Image " + id },
                    new DW.NonVisualGraphicFrameDrawingProperties(new A.GraphicFrameLocks { NoChangeAspect = true }),
                    graphic)
                { DistanceFromTop = 0U, DistanceFromBottom = 0U, DistanceFromLeft = 0U, DistanceFromRight = 0U };
                return new Run(new Drawing(inline));
            }

            private string Amount(decimal v) => Number(v, settings.AmountDecimals);
        }

        // ---------------------------------------------------------------- helpers statiques
        private static Paragraph Para(string text, bool bold = false, bool italic = false, string color = null, double size = 10, string fill = null,
            int spaceBefore = 0, int spaceAfter = 80, JustificationValues? align = null, bool bottomBorder = false)
        {
            var pp = new ParagraphProperties(); // ordre du schema : pBdr, shd, spacing, jc
            if (bottomBorder) pp.Append(new ParagraphBorders(new BottomBorder { Val = BorderValues.Single, Size = fill != null ? 12u : 6u, Color = fill != null ? Cyan : "2A8FB0", Space = 2 }));
            if (fill != null) pp.Append(new Shading { Val = ShadingPatternValues.Clear, Fill = fill, Color = "auto" });
            pp.Append(new SpacingBetweenLines { Before = spaceBefore.ToString(CultureInfo.InvariantCulture), After = spaceAfter.ToString(CultureInfo.InvariantCulture) });
            if (align.HasValue) pp.Append(new Justification { Val = align.Value });
            return new Paragraph(pp, TextRun(text, size, color, bold, italic));
        }

        private static Run TextRun(string text, double size, string color, bool bold = false, bool italic = false)
        {
            var rp = new RunProperties();
            if (bold) rp.Append(new Bold());
            if (italic) rp.Append(new Italic());
            if (color != null) rp.Append(new Color { Val = color });
            rp.Append(new FontSize { Val = ((int)Math.Round(size * 2)).ToString(CultureInfo.InvariantCulture) });
            return new Run(rp, new Text(Clean(text)) { Space = SpaceProcessingModeValues.Preserve });
        }

        private static Table NewTable(double[] widthsCm, bool border = true)
        {
            var props = new TableProperties(
                new TableWidth { Type = TableWidthUnitValues.Dxa, Width = ((int)(widthsCm.Sum() * 567)).ToString(CultureInfo.InvariantCulture) },
                new TableLayout { Type = TableLayoutValues.Fixed },
                new TableCellMarginDefault(new TopMargin { Width = "30", Type = TableWidthUnitValues.Dxa }, new TableCellLeftMargin { Width = 70, Type = TableWidthValues.Dxa },
                    new BottomMargin { Width = "30", Type = TableWidthUnitValues.Dxa }, new TableCellRightMargin { Width = 70, Type = TableWidthValues.Dxa }));
            if (border) // ordre impose par le schema : tblW, tblBorders, tblLayout, tblCellMar
                props.TableLayout.InsertBeforeSelf(new TableBorders(
                    new TopBorder { Val = BorderValues.Single, Size = 4, Color = "C9D3E0" }, new LeftBorder { Val = BorderValues.Single, Size = 4, Color = "C9D3E0" },
                    new BottomBorder { Val = BorderValues.Single, Size = 4, Color = "C9D3E0" }, new RightBorder { Val = BorderValues.Single, Size = 4, Color = "C9D3E0" },
                    new InsideHorizontalBorder { Val = BorderValues.Single, Size = 2, Color = "DDE4EE" }, new InsideVerticalBorder { Val = BorderValues.Single, Size = 2, Color = "DDE4EE" }));
            var grid = new TableGrid(widthsCm.Select(w => new GridColumn { Width = ((int)(w * 567)).ToString(CultureInfo.InvariantCulture) }));
            return new Table(props, grid);
        }

        private static TableRow HeaderRow(params string[] titles)
        {
            var tr = new TableRow(new TableRowProperties(new TableHeader(), new CantSplit()));
            foreach (string t in titles) tr.Append(Underline(Cell(t, fill: Blue, color: "FFFFFF", bold: true, size: 8), Cyan, 12));
            return tr;
        }

        /// <summary>Bande sur toute la largeur (niveau, corps d'etat, lot, groupe).</summary>
        private static TableRow Band(string text, int span, string fill, string color, bool italic = false)
        {
            var tr = new TableRow(new TableRowProperties(new CantSplit()));
            var c = Cell(text, fill: fill, color: color, bold: !italic, italic: italic, size: italic ? 8 : 9);
            if (fill == Night) // 0.195.0 : bandeau de niveau « cockpit » : trait cyan a gauche, filet violet dessous
                c.TableCellProperties.GetFirstChild<Shading>().InsertBeforeSelf(new TableCellBorders(
                    new LeftBorder { Val = BorderValues.Single, Size = 24, Color = Cyan },
                    new BottomBorder { Val = BorderValues.Single, Size = 8, Color = Violet }));
            c.TableCellProperties.PrependChild(new GridSpan { Val = span });
            tr.Append(c);
            return tr;
        }

        private static TableRow SubtotalRow(string label, decimal amount, bool strong, int span, string fill = null, string color = null, int decimals = -1)
        {
            var tr = new TableRow(new TableRowProperties(new CantSplit()));
            var c = Cell(label, bold: strong, fill: fill ?? (strong ? LightBlue : null), color: color ?? Blue, size: 8, align: JustificationValues.Right);
            c.TableCellProperties.PrependChild(new GridSpan { Val = span - 1 });
            tr.Append(c);
            tr.Append(Cell(Number(amount, decimals < 0 ? amountDecimals : decimals), bold: true, fill: fill ?? (strong ? LightBlue : null), color: color ?? Blue, size: 8, align: JustificationValues.Right));
            return tr;
        }

        /// <summary>Filet colore sous une cellule (0.195.0).</summary>
        private static TableCell Underline(TableCell c, string color, uint size = 8)
        {
            var tcp = c.TableCellProperties;
            var borders = new TableCellBorders(new BottomBorder { Val = BorderValues.Single, Size = size, Color = color });
            // ordre du schema : tcW, gridSpan, ..., tcBorders, shd
            var shd = tcp.GetFirstChild<Shading>();
            if (shd != null) shd.InsertBeforeSelf(borders); else tcp.Append(borders);
            return c;
        }

        private static TableCell Cell(string text, string fill = null, string color = null, bool bold = false, bool italic = false, double size = 9,
            JustificationValues? align = null)
        {
            var tcp = new TableCellProperties();
            if (fill != null) tcp.Append(new Shading { Val = ShadingPatternValues.Clear, Fill = fill, Color = "auto" });
            var pp = new ParagraphProperties(new SpacingBetweenLines { Before = "0", After = "0" });
            if (align.HasValue) pp.Append(new Justification { Val = align.Value });
            return new TableCell(tcp, new Paragraph(pp, TextRun(text ?? string.Empty, size, color, bold, italic)));
        }

        private static void AddStyles(MainDocumentPart main)
        {
            StyleDefinitionsPart sp = main.AddNewPart<StyleDefinitionsPart>();
            var styles = new Styles(
                new DocDefaults(
                    new RunPropertiesDefault(new RunPropertiesBaseStyle(
                        new RunFonts { Ascii = Font, HighAnsi = Font, ComplexScript = Font, EastAsia = Font },
                        new FontSize { Val = "20" }, new Languages { Val = "fr-FR" })),
                    new ParagraphPropertiesDefault(new ParagraphPropertiesBaseStyle(new SpacingBetweenLines { After = "80", Line = "252", LineRule = LineSpacingRuleValues.Auto }))),
                new Style(new StyleName { Val = "Normal" }, new PrimaryStyle()) { Type = StyleValues.Paragraph, StyleId = "Normal", Default = true },
                new Style(
                    new StyleName { Val = "heading 1" }, new BasedOn { Val = "Normal" }, new NextParagraphStyle { Val = "Normal" }, new PrimaryStyle(),
                    new StyleParagraphProperties(new KeepNext(),
                        new ParagraphBorders(new LeftBorder { Val = BorderValues.Single, Size = 36, Color = Cyan, Space = 8 },
                            new BottomBorder { Val = BorderValues.Single, Size = 6, Color = Violet, Space = 3 }),
                        new SpacingBetweenLines { Before = "120", After = "120" }, new OutlineLevel { Val = 0 }),
                    new StyleRunProperties(new Color { Val = Blue }, new FontSize { Val = "30" }))
                { Type = StyleValues.Paragraph, StyleId = "Heading1" });
            sp.Styles = styles;
            sp.Styles.Save();
        }

        /// <summary>Taille en pixels d'une image PNG ou JPEG (lecture de l'en-tete), (0,0) si illisible.</summary>
        internal static (int Width, int Height) PixelSize(string path)
        {
            try
            {
                byte[] b = File.ReadAllBytes(path);
                if (b.Length > 24 && b[0] == 0x89 && b[1] == 0x50)
                    return ((b[16] << 24) | (b[17] << 16) | (b[18] << 8) | b[19], (b[20] << 24) | (b[21] << 16) | (b[22] << 8) | b[23]);
                if (b.Length > 4 && b[0] == 0xFF && b[1] == 0xD8)
                {
                    int i = 2;
                    while (i + 9 < b.Length)
                    {
                        if (b[i] != 0xFF) { i++; continue; }
                        byte m = b[i + 1];
                        int len = (b[i + 2] << 8) | b[i + 3];
                        if (m >= 0xC0 && m <= 0xCF && m != 0xC4 && m != 0xC8 && m != 0xCC)
                            return ((b[i + 7] << 8) | b[i + 8], (b[i + 5] << 8) | b[i + 6]);
                        i += 2 + len;
                    }
                }
            }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
            return (0, 0);
        }

        private static string Number(decimal value, int decimals) => value.ToString("N" + Math.Max(0, decimals), Fr);

        private static string Share(decimal part, decimal all) => (all > 0 ? part / all * 100m : 0m).ToString("0.0", Fr) + " %";

        /// <summary>Caracteres de controle retires (interdits dans le XML de Word).</summary>
        private static string Clean(string s) =>
            new string((s ?? string.Empty).Where(ch => ch == '\t' || ch == '\n' || ch >= ' ').ToArray());

        private static string Or(string value, string fallback) => string.IsNullOrWhiteSpace(value) ? fallback : value;
    }
}

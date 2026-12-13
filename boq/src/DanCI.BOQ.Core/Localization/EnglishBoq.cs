using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using DanCI.BOQ.Core.Configuration;
using DanCI.BOQ.Core.Engine;
using DanCI.BOQ.Core.Extraction;
using DanCI.BOQ.Core.Model;
using DanCI.BOQ.Core.Pricing;

namespace DanCI.BOQ.Core.Localization
{
    /// <summary>Poste du bordereau anglais (quantites, PU et montants : ceux du devis francais, inchanges).</summary>
    public sealed class EnglishBoqItem
    {
        public string Ref { get; set; }
        public string Description { get; set; }
        public string Group { get; set; }
        public BoqUnit Unit { get; set; }
        public string UnitText { get; set; }
        public decimal Quantity { get; set; }
        public int QuantityDecimals { get; set; }
        public decimal? Rate { get; set; }
        public decimal? Amount { get; set; }
        public bool Estimated { get; set; }
        /// <summary>Vrai si Montant = arrondi(Quantite x PU) : l'Excel peut le calculer par formule.</summary>
        public bool AmountIsProduct { get; set; }
    }

    /// <summary>Section d'un bordereau (un lot dans un bordereau par niveau).</summary>
    public sealed class EnglishBoqSection
    {
        public string Title { get; set; }
        public string LotCode { get; set; }
        public List<EnglishBoqItem> Items { get; } = new List<EnglishBoqItem>();
        public decimal Total => Items.Sum(i => i.Amount ?? 0m);
    }

    /// <summary>Bordereau (« Bill ») : un niveau, ou un lot.</summary>
    public sealed class EnglishBoqBill
    {
        public int Number { get; set; }
        public string Title { get; set; }
        public List<EnglishBoqSection> Sections { get; } = new List<EnglishBoqSection>();
        public decimal Total => Sections.Sum(s => s.Total);
        public bool IsComplete => Sections.SelectMany(s => s.Items).All(i => i.Amount.HasValue);
    }

    public sealed class EnglishBoqAdjustment
    {
        public string Description { get; set; }
        public decimal Percent { get; set; }
        public decimal Amount { get; set; }
        /// <summary>Calcule sur le cumul (travaux + majorations precedentes) plutot que sur les travaux seuls.</summary>
        public bool OnCumulative { get; set; }
    }

    /// <summary>Bordereau des quantites en anglais, construit a partir du BOQ calcule (aucun recalcul de montant).</summary>
    public sealed class EnglishBoq
    {
        public Currency Currency { get; set; }
        public bool ByLevel { get; set; }
        public int AmountDecimals { get; set; }
        public List<EnglishBoqBill> Bills { get; } = new List<EnglishBoqBill>();
        public decimal WorksTotal { get; set; }
        public List<EnglishBoqAdjustment> Adjustments { get; } = new List<EnglishBoqAdjustment>();
        public decimal TotalExcludingVat { get; set; }
        public decimal VatPercent { get; set; }
        public decimal Vat { get; set; }
        public decimal TotalIncludingVat { get; set; }
        public Currency? SecondaryCurrency { get; set; }
        public decimal? TotalIncludingVatSecondary { get; set; }
        public bool IsComplete { get; set; }
        public int UnpricedItems { get; set; }
        public string AmountInWords { get; set; }
        /// <summary>Tarif (Schedule of Rates) : un poste par article, dans l'ordre du devis.</summary>
        public List<EnglishBoqItem> Rates { get; } = new List<EnglishBoqItem>();
        /// <summary>Textes restes en francais (a ajouter au glossaire).</summary>
        public IReadOnlyList<string> Untranslated { get; set; } = new string[0];

        public static EnglishBoq Build(BoqResult boq, EstimateSettings settings, EnglishGlossary g,
            IEnumerable<string> levelOrder = null, IReadOnlyDictionary<string, double> elevations = null, ExtractionSettings extraction = null)
        {
            if (boq == null) throw new ArgumentNullException(nameof(boq));
            settings = settings ?? new EstimateSettings();
            g = g ?? EnglishGlossary.Load(null, out _);
            var en = new EnglishBoq
            {
                Currency = boq.Currency,
                ByLevel = settings.IsByLevel,
                AmountDecimals = settings.AmountDecimals,
                WorksTotal = boq.WorksTotal,
                TotalExcludingVat = boq.TotalExcludingVat,
                VatPercent = boq.VatPercent,
                Vat = boq.Vat,
                TotalIncludingVat = boq.TotalIncludingVat,
                SecondaryCurrency = boq.SecondaryCurrency,
                TotalIncludingVatSecondary = boq.TotalIncludingVatSecondary,
                IsComplete = boq.IsComplete,
                UnpricedItems = boq.AllLines.Count(l => !l.Amount.HasValue),
                AmountInWords = English.AmountSentence(boq.TotalIncludingVat, boq.Currency)
            };

            EnglishBoqItem Item(string code, BoqLine line, decimal qty, decimal? rate, decimal? amount, Reliability rel)
            {
                bool product = rate.HasValue && amount.HasValue &&
                               Math.Round(qty * rate.Value, settings.AmountDecimals, MidpointRounding.AwayFromZero) == amount.Value;
                return new EnglishBoqItem
                {
                    Ref = code,
                    Description = Description(line, g),
                    Group = line.Group == null ? null : g.T(line.Group),
                    Unit = line.Unit,
                    UnitText = English.Unit(line.Unit),
                    Quantity = qty,
                    QuantityDecimals = settings.DecimalsFor(line.Unit),
                    Rate = rate,
                    Amount = amount,
                    Estimated = rel == Reliability.Estimated,
                    AmountIsProduct = product || !rate.HasValue
                };
            }


            if (en.ByLevel)
            {
                var blocks = LevelBreakdown.Build(boq, levelOrder, null, null, null, LevelBreakdown.GroundLevel(levelOrder, extraction));
                int n = 0;
                foreach (LevelBlock b in blocks)
                {
                    var bill = new EnglishBoqBill { Number = ++n, Title = English.LevelLabel(b.IsWithoutLevel ? null : b.Level, elevations, g) };
                    foreach (LevelLot lot in b.Lots)
                    {
                        var s = new EnglishBoqSection { Title = "Trade " + lot.Code + " — " + g.T(lot.Designation), LotCode = lot.Code };
                        foreach (LevelArticle a in lot.Articles)
                            s.Items.Add(Item(n + "." + a.Code, a.Line, a.Quantity, a.UnitPrice, a.Amount, a.Reliability));
                        bill.Sections.Add(s);
                    }
                    en.Bills.Add(bill);
                }
            }
            else
            {
                int n = 0;
                foreach (BoqLotResult lot in boq.Lots)
                {
                    var bill = new EnglishBoqBill { Number = ++n, Title = g.T(lot.Designation) };
                    var s = new EnglishBoqSection { Title = null, LotCode = lot.Code };
                    foreach (BoqLine line in lot.Lines)
                        s.Items.Add(Item(line.Code, line, line.Quantity, line.UnitPrice, line.Amount, line.Reliability));
                    bill.Sections.Add(s);
                    en.Bills.Add(bill);
                }
            }

            foreach (MarkupLine mk in boq.Markups)
            {
                en.Adjustments.Add(new EnglishBoqAdjustment
                {
                    Description = g.T(mk.Designation) + (mk.Base == MarkupBase.Cumul ? " (on cumulative total)" : " (on works total)"),
                    Percent = mk.Percent,
                    Amount = mk.Amount,
                    OnCumulative = mk.Base == MarkupBase.Cumul
                });
            }
            foreach (BoqLotResult lot in boq.Lots)
            {
                foreach (BoqLine line in lot.Lines)
                    en.Rates.Add(Item(line.Code, line, line.Quantity, line.UnitPrice, line.Amount, line.Reliability));
            }
            en.Untranslated = g.Missing.ToList();
            return en;
        }

        /// <summary>Designation traduite, quantites derivees comprises (« — approx. 1,250 No. (blocks 40×20×20, 12.5 No./m²) »).</summary>
        public static string Description(BoqLine line, EnglishGlossary g)
        {
            string d = g.T(line.Designation);
            if (line.Derived.Count == 0) return d;
            var inv = English.Culture;
            return d + " — approx. " + string.Join("; ", line.Derived.Select(x =>
                x.Value.ToString("N0", inv) + " " + English.Unit(x.Unit) + " (" + g.T(x.Designation) + ", " +
                x.PerUnit.ToString("0.###", CultureInfo.InvariantCulture) + " " + English.Unit(x.Unit) + "/" + English.Unit(line.Unit) + ")"));
        }
    }
}

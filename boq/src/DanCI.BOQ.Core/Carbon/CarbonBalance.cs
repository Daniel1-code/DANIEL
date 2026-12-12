using System;
using System.Collections.Generic;
using System.Linq;
using DanCI.BOQ.Core.Engine;
using DanCI.BOQ.Core.Model;

namespace DanCI.BOQ.Core.Carbon
{
    public enum CarbonState
    {
        /// <summary>Facteur trouve : kg CO2e calcules.</summary>
        Counted,
        /// <summary>Aucun facteur (ou facteur vide) : a renseigner, jamais compte a zero en silence.</summary>
        NoFactor,
        /// <summary>Hors du bilan par choix de methode (terrassement, coffrage…).</summary>
        OutOfScope
    }

    public sealed class CarbonLine
    {
        public BoqLine Line { get; set; }
        public string LotCode { get; set; }
        public string LotDesignation { get; set; }
        /// <summary>Nature du metre la plus representee dans la ligne.</summary>
        public string Nature { get; set; }
        public CarbonFactor Factor { get; set; }
        public CarbonState State { get; set; }
        public decimal Quantity { get; set; }
        /// <summary>kg CO2e ; null si sans facteur ou hors bilan.</summary>
        public decimal? Kg { get; set; }
        public string StateText => State == CarbonState.Counted ? (Factor.Verified ? "Calculé" : "Calculé (facteur à vérifier)")
            : State == CarbonState.OutOfScope ? "Hors bilan" : "Sans facteur";
    }

    public sealed class CarbonGroup
    {
        public string Key { get; set; }
        public string Label { get; set; }
        public decimal Kg { get; set; }
        /// <summary>Part du total (0..1).</summary>
        public decimal Share { get; set; }
    }

    public sealed class CarbonResult
    {
        public List<CarbonLine> Lines { get; } = new List<CarbonLine>();
        public decimal TotalKg { get; set; }
        /// <summary>Part du total calculee avec des facteurs non verifies.</summary>
        public decimal UnverifiedKg { get; set; }
        public int NoFactorLines => Lines.Count(l => l.State == CarbonState.NoFactor);
        public int OutOfScopeLines => Lines.Count(l => l.State == CarbonState.OutOfScope);
        public List<CarbonGroup> ByLot { get; } = new List<CarbonGroup>();
        public List<CarbonGroup> ByLevel { get; } = new List<CarbonGroup>();
        public List<CarbonGroup> ByFactor { get; } = new List<CarbonGroup>();
        /// <summary>Les 10 lignes qui emettent le plus.</summary>
        public List<CarbonLine> Top { get; } = new List<CarbonLine>();
        /// <summary>kg CO2e par element (prorata de sa quantite dans chaque ligne comptee).</summary>
        public Dictionary<ElementRef, decimal> PerElement { get; } = new Dictionary<ElementRef, decimal>();
        /// <summary>Elements dont une ligne au moins est sans facteur.</summary>
        public HashSet<ElementRef> NoFactorElements { get; } = new HashSet<ElementRef>();
        /// <summary>Surface des pieces placees (m²), si connue.</summary>
        public double? FloorAreaM2 { get; set; }
        public decimal? KgPerM2 => FloorAreaM2 > 0 ? Math.Round(TotalKg / (decimal)FloorAreaM2.Value, 1) : (decimal?)null;
        public bool HasData => Lines.Count > 0;
    }

    /// <summary>
    /// Bilan carbone des materiaux (A1-A3) : quantite de chaque ligne du BOQ × facteur de son ouvrage.
    /// Les quantites sont celles du BOQ (aucune n'est ajoutee) ; une ligne sans facteur reste « sans
    /// facteur » et n'est pas comptee a zero en silence.
    /// </summary>
    public static class CarbonBalance
    {
        public const string NoLevel = "(sans niveau)";

        public static CarbonResult Build(BoqResult boq, IReadOnlyList<CarbonFactor> factors, double? floorAreaM2 = null)
        {
            if (boq == null) throw new ArgumentNullException(nameof(boq));
            factors = factors ?? new CarbonFactor[0];
            var result = new CarbonResult { FloorAreaM2 = floorAreaM2 };
            var levels = new Dictionary<string, decimal>(StringComparer.Ordinal);
            foreach (BoqLotResult lot in boq.Lots)
            {
                foreach (BoqLine line in lot.Lines)
                {
                    string nature = line.Contributions.GroupBy(c => c.Element.Kind ?? string.Empty)
                        .OrderByDescending(g => g.Count()).ThenBy(g => g.Key, StringComparer.Ordinal).Select(g => g.Key).FirstOrDefault();
                    CarbonFactor f = Match(line, nature, factors);
                    var cl = new CarbonLine
                    {
                        Line = line, LotCode = lot.Code, LotDesignation = lot.Designation, Nature = nature, Factor = f, Quantity = line.Quantity,
                        State = f == null ? CarbonState.NoFactor : f.OutOfScope ? CarbonState.OutOfScope : f.KgPerUnit.HasValue ? CarbonState.Counted : CarbonState.NoFactor
                    };
                    if (cl.State == CarbonState.Counted)
                    {
                        cl.Kg = Math.Round(line.Quantity * f.KgPerUnit.Value, 2, MidpointRounding.AwayFromZero);
                        result.TotalKg += cl.Kg.Value;
                        if (!f.Verified) result.UnverifiedKg += cl.Kg.Value;
                    }
                    result.Lines.Add(cl);
                    Spread(result, cl, levels);
                }
            }
            decimal total = result.TotalKg;
            decimal Share(decimal kg) => total > 0m ? kg / total : 0m;
            foreach (var g in result.Lines.Where(l => l.Kg.HasValue).GroupBy(l => l.LotCode).OrderByDescending(g => g.Sum(l => l.Kg.Value)))
            {
                decimal kg = g.Sum(l => l.Kg.Value);
                result.ByLot.Add(new CarbonGroup { Key = g.Key, Label = g.Key + " " + g.First().LotDesignation, Kg = kg, Share = Share(kg) });
            }
            foreach (var g in result.Lines.Where(l => l.Kg.HasValue).GroupBy(l => l.Factor.Key).OrderByDescending(g => g.Sum(l => l.Kg.Value)))
            {
                decimal kg = g.Sum(l => l.Kg.Value);
                result.ByFactor.Add(new CarbonGroup { Key = g.Key, Label = g.First().Factor.Designation, Kg = kg, Share = Share(kg) });
            }
            foreach (var kv in levels.Where(kv => kv.Value != 0m).OrderByDescending(kv => kv.Value))
            {
                result.ByLevel.Add(new CarbonGroup { Key = kv.Key, Label = kv.Key, Kg = kv.Value, Share = Share(kv.Value) });
            }
            result.Top.AddRange(result.Lines.Where(l => l.Kg > 0m).OrderByDescending(l => l.Kg.Value).ThenBy(l => l.Line.Code, StringComparer.Ordinal).Take(10));
            return result;
        }

        /// <summary>Facteur d'une ligne : par code d'article d'abord, puis par nature et unite (mot-cle prioritaire).</summary>
        public static CarbonFactor Match(BoqLine line, string nature, IReadOnlyList<CarbonFactor> factors)
        {
            CarbonFactor byArticle = factors.FirstOrDefault(f => f.ArticleList.Any(a =>
                string.Equals(a, line.Code, StringComparison.OrdinalIgnoreCase) || string.Equals(a, line.ArticleCode, StringComparison.OrdinalIgnoreCase)));
            if (byArticle != null) return byArticle;
            if (string.IsNullOrEmpty(nature)) return null;
            string unit = NormalizeUnit(line.Unit.Symbol());
            var candidates = factors.Where(f => f.NatureList.Contains(nature, StringComparer.OrdinalIgnoreCase) &&
                                                (f.OutOfScope && string.IsNullOrWhiteSpace(f.Unit) || NormalizeUnit(f.Unit) == unit)).ToList();
            string text = string.Join(" ", new[] { line.Designation }.Concat(line.Contributions.SelectMany(c => new[] { c.Element.Material, c.Element.TypeName, c.Element.Family })))
                .ToLowerInvariant();
            return candidates.FirstOrDefault(f => !string.IsNullOrWhiteSpace(f.Keyword) && text.Contains(f.Keyword.Trim().ToLowerInvariant()))
                   ?? candidates.FirstOrDefault(f => string.IsNullOrWhiteSpace(f.Keyword));
        }

        public static string NormalizeUnit(string u) =>
            (u ?? string.Empty).Trim().ToLowerInvariant().Replace("m3", "m³").Replace("m2", "m²").Replace("ml", "m").Replace("u.", "u");

        /// <summary>Repartit la ligne entre ses elements (prorata des quantites mesurees) et ses niveaux.</summary>
        private static void Spread(CarbonResult result, CarbonLine cl, Dictionary<string, decimal> levels)
        {
            var groups = cl.Line.Contributions.GroupBy(c => ElementRef.Of(c.Element))
                .Select(g => (Ref: g.Key, Net: g.Sum(c => (decimal)c.Element.Value), Level: g.Select(c => c.Element.Level).FirstOrDefault(l => !string.IsNullOrWhiteSpace(l))))
                .ToList();
            if (cl.State == CarbonState.NoFactor)
            {
                foreach (var g in groups) result.NoFactorElements.Add(g.Ref);
                return;
            }
            if (!cl.Kg.HasValue) return;
            if (groups.Count == 0)
            {
                levels[NoLevel] = (levels.TryGetValue(NoLevel, out decimal v0) ? v0 : 0m) + cl.Kg.Value;
                return;
            }
            decimal net = groups.Sum(g => g.Net);
            List<decimal> shares = groups.Select(g => net != 0m ? g.Net / net : 1m / groups.Count).ToList();
            List<decimal> kgs = LevelBreakdown.Allocate(cl.Kg.Value, shares, 2);
            for (int i = 0; i < groups.Count; i++)
            {
                result.PerElement[groups[i].Ref] = (result.PerElement.TryGetValue(groups[i].Ref, out decimal e) ? e : 0m) + kgs[i];
                string level = groups[i].Level ?? NoLevel;
                levels[level] = (levels.TryGetValue(level, out decimal v) ? v : 0m) + kgs[i];
            }
        }
    }
}

using System;
using System.Collections.Generic;
using System.Linq;
using DanCI.BOQ.Core.Model;

namespace DanCI.BOQ.Core.Dashboard
{
    public enum ColoringMode
    {
        /// <summary>Une couleur par lot (celle du BOQ, du PDF et d'Excel).</summary>
        Lot,
        /// <summary>Mesure vert, estime ambre, forfait violet, manquant rouge.</summary>
        Reliability,
        /// <summary>Prix renseigne vert, prix manquant rouge.</summary>
        Price,
        /// <summary>Montant de l'element, du vert (bon marche) au rouge (cher) ; sans prix violet.</summary>
        Cost
    }

    public sealed class ColoringResult
    {
        /// <summary>Elements du modele HOTE et leur couleur (#RRGGBB).</summary>
        public Dictionary<long, string> Colors { get; } = new Dictionary<long, string>();
        /// <summary>Legende : libelle et couleur, dans l'ordre d'affichage.</summary>
        public List<(string Label, string Color, int Count)> Legend { get; } = new List<(string, string, int)>();
        /// <summary>Elements de liens RVT (non colorables un par un dans la vue de l'hote).</summary>
        public int LinkedElements { get; set; }
    }

    /// <summary>
    /// Couleur de chaque element metre pour la vue 3D « DanCI ». Un element present sur plusieurs
    /// lignes prend : le lot de sa ligne au plus gros montant (mode Lot), sa fiabilite la plus
    /// faible (mode Fiabilite), « sans prix » si une de ses lignes n'a pas de prix (mode Prix).
    /// </summary>
    public static class ModelColoring
    {
        public static ColoringResult Build(BoqResult boq, ColoringMode mode)
        {
            if (boq == null) throw new ArgumentNullException(nameof(boq));
            var result = new ColoringResult();
            if (mode == ColoringMode.Cost) return BuildCost(boq, result);
            var perElement = new Dictionary<long, List<BoqLine>>();
            var linked = new HashSet<(long?, long)>();
            foreach (BoqLine line in boq.AllLines)
            {
                foreach (LineContribution c in line.Contributions)
                {
                    ElementRef r = ElementRef.Of(c.Element);
                    if (r.IsLinked)
                    {
                        linked.Add((r.LinkInstanceId, r.ElementId));
                        continue;
                    }
                    if (!perElement.TryGetValue(r.ElementId, out List<BoqLine> lines))
                    {
                        perElement[r.ElementId] = lines = new List<BoqLine>();
                    }
                    if (!lines.Contains(line)) lines.Add(line);
                }
            }
            result.LinkedElements = linked.Count;
            var legend = new Dictionary<string, (string Label, string Color, int Count)>(StringComparer.Ordinal);
            foreach (var kv in perElement)
            {
                (string key, string label, string color) = Pick(kv.Value, mode);
                result.Colors[kv.Key] = color;
                legend[key] = legend.TryGetValue(key, out var e) ? (e.Label, e.Color, e.Count + 1) : (label, color, 1);
            }
            foreach (var e in legend.OrderBy(k => k.Key, StringComparer.Ordinal))
            {
                result.Legend.Add(e.Value);
            }
            return result;
        }

        /// <summary>Du moins cher au plus cher : vert, vert-jaune, jaune, orange, rouge.</summary>
        public static readonly string[] CostColors = { Palette.Green, Palette.Lime, Palette.Yellow, Palette.Orange, Palette.Red };

        /// <summary>Couleur des elements dont une ligne au moins n'a pas de prix.</summary>
        public const string NoPriceColor = Palette.Violet;

        /// <summary>
        /// Classes de cout par element (quantiles des montants : chaque classe compte a peu pres autant
        /// d'elements). Un element dont une ligne n'a pas de prix est « Sans prix » : son montant
        /// connu n'est qu'un minorant, le classer tromperait.
        /// </summary>
        private static ColoringResult BuildCost(BoqResult boq, ColoringResult result)
        {
            List<ElementCost> costs = ElementCosts.Build(boq);
            result.LinkedElements = costs.Count(c => c.Ref.IsLinked);
            return Classify(result, costs.Where(c => !c.Ref.IsLinked).Select(c => (c.Ref.ElementId, c.MissingPrice ? (decimal?)null : c.Amount)), "Sans prix", "#,##0");
        }

        /// <summary>
        /// Vue 3D du bilan carbone (0.231.0) : kg CO2e de chaque element, du vert (peu emetteur) au rouge
        /// (tres emetteur) ; violet si un de ses ouvrages n'a pas de facteur.
        /// </summary>
        public static ColoringResult BuildCarbon(DanCI.BOQ.Core.Carbon.CarbonResult carbon)
        {
            if (carbon == null) throw new ArgumentNullException(nameof(carbon));
            var result = new ColoringResult();
            var refs = new HashSet<ElementRef>(carbon.PerElement.Keys);
            refs.UnionWith(carbon.NoFactorElements);
            result.LinkedElements = refs.Count(r => r.IsLinked);
            return Classify(result, refs.Where(r => !r.IsLinked).Select(r => (r.ElementId,
                carbon.NoFactorElements.Contains(r) ? (decimal?)null : carbon.PerElement.TryGetValue(r, out decimal kg) ? kg : 0m)), "Sans facteur", "#,##0' kg'");
        }

        /// <summary>0.243.0 : energie grise par element (MJ), memes classes et memes couleurs que le carbone.</summary>
        public static ColoringResult BuildEnergy(DanCI.BOQ.Core.Carbon.CarbonResult energy)
        {
            if (energy == null) throw new ArgumentNullException(nameof(energy));
            var result = new ColoringResult();
            var refs = new HashSet<ElementRef>(energy.PerElement.Keys);
            refs.UnionWith(energy.NoFactorElements);
            result.LinkedElements = refs.Count(r => r.IsLinked);
            return Classify(result, refs.Where(r => !r.IsLinked).Select(r => (r.ElementId,
                energy.NoFactorElements.Contains(r) ? (decimal?)null : energy.PerElement.TryGetValue(r, out decimal mj) ? mj : 0m)), "Sans valeur", "#,##0' MJ'");
        }

        /// <summary>0.244.0 : deperditions par paroi (W/K = U × surface) ; violet = sans U.</summary>
        public static ColoringResult BuildHeatLoss(DanCI.BOQ.Core.Carbon.CarbonResult heat)
        {
            if (heat == null) throw new ArgumentNullException(nameof(heat));
            var result = new ColoringResult();
            var refs = new HashSet<ElementRef>(heat.PerElement.Keys);
            refs.UnionWith(heat.NoFactorElements);
            return Classify(result, refs.Select(r => (r.ElementId,
                heat.NoFactorElements.Contains(r) ? (decimal?)null : heat.PerElement.TryGetValue(r, out decimal w) ? w : 0m)), "Sans U", "#,##0.0' W/K'");
        }

        /// <summary>Classes d'effectif egal ; valeur null = « manquant » (violet).</summary>
        private static ColoringResult Classify(ColoringResult result, IEnumerable<(long Id, decimal? Value)> items, string missingLabel, string format)
        {
            var fr = System.Globalization.CultureInfo.GetCultureInfo("fr-FR");
            var list = items.ToList();
            List<decimal> limits = ElementCosts.Thresholds(list.Where(i => i.Value.HasValue).Select(i => i.Value.Value), CostColors.Length);
            // Avec moins de 5 classes, on garde le vert pour la plus basse et le rouge pour la plus haute.
            int classes = limits.Count + 1;
            string ColorOf(int k) => classes == 1 ? CostColors[0]
                : CostColors[(int)Math.Round(k * (CostColors.Length - 1) / (double)(classes - 1))];
            var counts = new int[classes];
            int missing = 0;
            foreach (var (id, value) in list)
            {
                if (!value.HasValue)
                {
                    result.Colors[id] = NoPriceColor;
                    missing++;
                    continue;
                }
                int k = 0;
                while (k < limits.Count && value.Value > limits[k]) k++;
                result.Colors[id] = ColorOf(k);
                counts[k]++;
            }
            for (int k = 0; k < classes; k++)
            {
                if (counts[k] == 0) continue;
                string label = classes == 1 ? "Une seule classe"
                    : k == 0 ? "≤ " + limits[0].ToString(format, fr)
                    : k == classes - 1 ? "> " + limits[k - 1].ToString(format, fr)
                    : limits[k - 1].ToString(format, fr) + " à " + limits[k].ToString(format, fr);
                result.Legend.Add((label, ColorOf(k), counts[k]));
            }
            if (missing > 0) result.Legend.Add((missingLabel, NoPriceColor, missing));
            return result;
        }

        private static (string key, string label, string color) Pick(List<BoqLine> lines, ColoringMode mode)
        {
            switch (mode)
            {
                case ColoringMode.Reliability:
                    Reliability worst = lines.Max(l => l.Reliability);
                    return (((int)worst).ToString(), worst.Label(), Palette.ForReliability(worst));
                case ColoringMode.Price:
                    bool missing = lines.Any(l => !l.Amount.HasValue);
                    return missing ? ("1", "Prix manquant", Palette.Red) : ("0", "Prix renseigné", Palette.Green);
                default:
                    BoqLine main = lines.OrderByDescending(l => l.Amount ?? 0m).ThenBy(l => l.Code, StringComparer.Ordinal).First();
                    return (main.LotCode, "Lot " + main.LotCode, Palette.ForLot(main.LotCode));
            }
        }
    }
}

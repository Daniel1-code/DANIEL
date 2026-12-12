using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using DanCI.BOQ.Core.Engine;
using DanCI.BOQ.Core.Model;

namespace DanCI.BOQ.Core.Dashboard
{
    /// <summary>Part d'une ligne du BOQ portee par un element.</summary>
    public sealed class ElementCostPart
    {
        public string Code { get; set; }
        public string LotCode { get; set; }
        public BoqUnit Unit { get; set; }
        /// <summary>Quantite de la ligne attribuee a l'element (arrondie comme la ligne).</summary>
        public decimal Quantity { get; set; }
        /// <summary>PU de la ligne (moyenne ponderee si la ligne a plusieurs variantes de prix) ; null = sans prix.</summary>
        public decimal? UnitPrice { get; set; }
        /// <summary>Part du montant de la ligne ; null = sans prix.</summary>
        public decimal? Amount { get; set; }
        /// <summary>Vrai si le PU de la ligne est une moyenne de plusieurs variantes.</summary>
        public bool IsAveragePrice { get; set; }
    }

    /// <summary>Ce qu'un element du modele « coute » dans le BOQ.</summary>
    public sealed class ElementCost
    {
        public ElementRef Ref { get; set; }
        public List<ElementCostPart> Parts { get; } = new List<ElementCostPart>();

        public IEnumerable<string> Codes => Parts.Select(p => p.Code).Distinct().OrderBy(c => c, StringComparer.Ordinal);
        public IEnumerable<string> Lots => Parts.Select(p => p.LotCode).Distinct().OrderBy(c => c, StringComparer.Ordinal);

        /// <summary>Vrai si une ligne au moins de l'element n'a pas de prix.</summary>
        public bool MissingPrice => Parts.Any(p => !p.Amount.HasValue);

        /// <summary>Somme des parts chiffrees (un minorant si MissingPrice).</summary>
        public decimal Amount => Parts.Sum(p => p.Amount ?? 0m);

        /// <summary>Ligne principale : la plus grosse part chiffree, sinon la premiere par code.</summary>
        public ElementCostPart Main => Parts
            .OrderByDescending(p => p.Amount.HasValue)
            .ThenByDescending(p => p.Amount ?? 0m)
            .ThenBy(p => p.Code, StringComparer.Ordinal)
            .FirstOrDefault();

        /// <summary>« B2.1 : 3,25 m³ × 85 000 = 276 250 ; C1.2 : 4 U, sans prix ».</summary>
        public string Detail
        {
            get
            {
                var fr = CultureInfo.GetCultureInfo("fr-FR");
                return string.Join(" ; ", Parts.OrderBy(p => p.Code, StringComparer.Ordinal).Select(p =>
                    p.Code + " : " + p.Quantity.ToString("#,##0.###", fr) + " " + p.Unit.Symbol() +
                    (p.Amount.HasValue
                        ? " × " + p.UnitPrice.Value.ToString("#,##0.##", fr) + (p.IsAveragePrice ? " (PU moyen)" : string.Empty) +
                          " = " + p.Amount.Value.ToString("#,##0.##", fr)
                        : ", sans prix")));
            }
        }
    }

    /// <summary>
    /// Repartit chaque ligne du BOQ entre ses elements, au prorata de leur quantite mesuree (comme
    /// le suivi de chantier et le BOQ par niveau). Les parts d'une ligne retombent EXACTEMENT sur sa
    /// quantite et son montant : aucun prix n'est invente, une ligne sans PU reste « sans prix ».
    /// </summary>
    public static class ElementCosts
    {
        public static List<ElementCost> Build(BoqResult boq)
        {
            if (boq == null) throw new ArgumentNullException(nameof(boq));
            var byRef = new Dictionary<ElementRef, ElementCost>();
            var order = new List<ElementCost>();
            foreach (BoqLotResult lot in boq.Lots)
            {
                foreach (BoqLine line in lot.Lines)
                {
                    var groups = line.Contributions
                        .GroupBy(c => ElementRef.Of(c.Element))
                        .Select(g => (Ref: g.Key, Net: g.Sum(c => (decimal)c.Element.Value)))
                        .ToList();
                    if (groups.Count == 0) continue;
                    decimal net = groups.Sum(g => g.Net);
                    List<decimal> shares = groups.Select(g => net != 0m ? g.Net / net : 1m / groups.Count).ToList();
                    List<decimal> quantities = LevelBreakdown.Allocate(line.Quantity, shares, 3);
                    List<decimal> amounts = line.Amount.HasValue ? LevelBreakdown.Allocate(line.Amount.Value, shares, 2) : null;
                    bool average = line.PriceParts != null && line.PriceParts.Select(p => p.UnitPrice).Distinct().Count() > 1;
                    for (int i = 0; i < groups.Count; i++)
                    {
                        if (!byRef.TryGetValue(groups[i].Ref, out ElementCost cost))
                        {
                            byRef[groups[i].Ref] = cost = new ElementCost { Ref = groups[i].Ref };
                            order.Add(cost);
                        }
                        cost.Parts.Add(new ElementCostPart
                        {
                            Code = line.Code,
                            LotCode = lot.Code,
                            Unit = line.Unit,
                            Quantity = quantities[i],
                            UnitPrice = line.Amount.HasValue ? line.UnitPrice : null,
                            Amount = amounts?[i],
                            IsAveragePrice = average
                        });
                    }
                }
            }
            return order;
        }

        /// <summary>
        /// Seuils de classes de cout (quantiles des montants &gt; 0 des elements entierement chiffres) :
        /// au plus « classes - 1 » seuils croissants et distincts.
        /// </summary>
        public static List<decimal> Thresholds(IEnumerable<decimal> amounts, int classes)
        {
            List<decimal> sorted = amounts.Where(a => a > 0m).OrderBy(a => a).ToList();
            var result = new List<decimal>();
            if (sorted.Count < 2 || classes < 2) return result;
            for (int k = 1; k < classes; k++)
            {
                decimal t = sorted[Math.Min(sorted.Count - 1, (int)Math.Ceiling(sorted.Count * k / (double)classes) - 1)];
                if (t < sorted[sorted.Count - 1] && (result.Count == 0 || t > result[result.Count - 1])) result.Add(t);
            }
            return result;
        }
    }
}

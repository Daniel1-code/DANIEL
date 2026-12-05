using System;
using System.Collections.Generic;
using System.Linq;
using DanCI.BOQ.Core.Engine;
using DanCI.BOQ.Core.Model;
using DanCI.BOQ.Core.Planning;

namespace DanCI.BOQ.Core.Dashboard
{
    /// <summary>Un etage du batiment eclate du tableau de bord (chiffres tires du BOQ par niveau).</summary>
    public sealed class LevelSlab
    {
        public string Level { get; set; }
        /// <summary>Nom du niveau avec sa cote, par exemple « R+1 (+3,20 m) ».</summary>
        public string Label { get; set; }
        public double? ElevationM { get; set; }
        /// <summary>Montant HT des articles prices de ce niveau.</summary>
        public decimal Amount { get; set; }
        /// <summary>Part du montant de ce niveau dans le total des niveaux (0..1).</summary>
        public decimal Share { get; set; }
        public int ElementCount { get; set; }
        public int ArticleCount { get; set; }
        /// <summary>Beton mesure (m³ nets) : articles en m³ des lots 02 (fondations) et 03 (beton arme).</summary>
        public decimal ConcreteM3 { get; set; }
        /// <summary>Vrai si tous les articles du niveau ont un prix.</summary>
        public bool IsComplete { get; set; }
        /// <summary>Les trois lots les plus chers du niveau.</summary>
        public List<(string Code, string Designation, decimal Amount)> TopLots { get; } = new List<(string, string, decimal)>();
    }

    /// <summary>Un corps d'etat : nombre d'articles distincts et montant.</summary>
    public sealed class TradeRing
    {
        public string Trade { get; set; }
        public int ArticleCount { get; set; }
        public decimal Amount { get; set; }
        /// <summary>Part du montant total (0..1).</summary>
        public decimal Share { get; set; }
    }

    /// <summary>Un axe du radar de sante. Value est entre 0 et 1, ou null si l'information manque.</summary>
    public sealed class HealthAxis
    {
        public string Label { get; set; }
        public double? Value { get; set; }
        public string Detail { get; set; }
    }

    /// <summary>
    /// Donnees des visuels du tableau de bord (batiment eclate, anneaux des corps d'etat, courbe en S,
    /// radar de sante, beton par niveau). Tout est calcule a partir de l'analyse : rien n'est invente.
    /// Une information absente reste absente (liste vide, valeur null) et l'ecran le dit.
    /// </summary>
    public sealed class DashboardVisuals
    {
        /// <summary>Etages du bas vers le haut (le bloc « sans niveau / forfaits » est a part).</summary>
        public List<LevelSlab> Levels { get; } = new List<LevelSlab>();
        public LevelSlab Unassigned { get; set; }
        public List<TradeRing> Trades { get; } = new List<TradeRing>();
        /// <summary>Courbe en S : montant cumule du planning, mois par mois.</summary>
        public List<CashMonth> SCurve { get; } = new List<CashMonth>();
        public List<HealthAxis> Health { get; } = new List<HealthAxis>();
        public string Currency { get; set; }

        public bool HasLevels => Levels.Count > 0;
        public bool HasConcrete => Levels.Any(l => l.ConcreteM3 > 0m);
        public bool HasSCurve => SCurve.Count > 1 && SCurve.Last().Cumulative > 0m;
        public bool HasTrades => Trades.Count > 0;

        /// <summary>Lots dont les articles en m³ sont comptes comme beton.</summary>
        public static readonly string[] ConcreteLots = { "02", "03" };

        public static DashboardVisuals Build(IList<LevelBlock> blocks, IReadOnlyDictionary<string, double> elevationsM,
            BoqDashboard dashboard, WorkPlan plan, int? charterScore, string currency)
        {
            var v = new DashboardVisuals { Currency = currency };
            blocks = blocks ?? new List<LevelBlock>();

            // ---- Etages
            var real = blocks.Where(b => !b.IsWithoutLevel).ToList();
            decimal grand = blocks.Sum(b => b.Total);
            List<LevelBlock> ordered = real;
            if (elevationsM != null && real.All(b => elevationsM.ContainsKey(b.Level)))
            {
                ordered = real.OrderBy(b => elevationsM[b.Level]).ToList();
            }
            foreach (LevelBlock b in ordered) v.Levels.Add(Slab(b, elevationsM, grand));
            LevelBlock none = blocks.FirstOrDefault(b => b.IsWithoutLevel);
            if (none != null && none.ArticleCount > 0) v.Unassigned = Slab(none, elevationsM, grand);

            // ---- Corps d'etat
            var trades = blocks.SelectMany(b => b.Lots)
                .GroupBy(l => string.IsNullOrWhiteSpace(l.Trade) ? "Autres" : l.Trade)
                .Select(g => new TradeRing
                {
                    Trade = g.Key,
                    ArticleCount = g.SelectMany(l => l.Articles).Select(a => a.Code).Distinct().Count(),
                    Amount = g.Sum(l => l.Total)
                })
                .Where(t => t.ArticleCount > 0)
                .OrderByDescending(t => t.Amount).ThenByDescending(t => t.ArticleCount)
                .ToList();
            decimal tradeTotal = trades.Sum(t => t.Amount);
            foreach (TradeRing t in trades)
            {
                t.Share = tradeTotal == 0m ? 0m : t.Amount / tradeTotal;
                v.Trades.Add(t);
            }

            // ---- Courbe en S (planning)
            if (plan != null && plan.Tasks.Count > 0)
            {
                v.SCurve.AddRange(plan.CashFlow());
            }

            // ---- Radar de sante
            if (dashboard != null)
            {
                v.Health.Add(new HealthAxis
                {
                    Label = "Prix",
                    Value = (double)dashboard.PriceCoverage,
                    Detail = dashboard.PricedLineCount + " / " + dashboard.LineCount + " lignes ont un prix"
                });
                v.Health.Add(new HealthAxis
                {
                    Label = "Fiabilité",
                    Value = dashboard.ReliabilityIndex.HasValue ? (double)dashboard.ReliabilityIndex.Value : (double?)null,
                    Detail = "part du montant issue de quantités mesurées"
                });
                v.Health.Add(new HealthAxis
                {
                    Label = "Devis",
                    Value = Math.Max(0, Math.Min(100, dashboard.HealthScore)) / 100.0,
                    Detail = "note de santé du devis : " + dashboard.HealthScore + " / 100"
                });
                v.Health.Add(new HealthAxis
                {
                    Label = "Charte",
                    Value = charterScore.HasValue ? Math.Max(0, Math.Min(100, charterScore.Value)) / 100.0 : (double?)null,
                    Detail = charterScore.HasValue ? "contrôle de la maquette : " + charterScore.Value + " / 100" : "contrôle de la maquette non disponible"
                });
                v.Health.Add(new HealthAxis
                {
                    Label = "Classement",
                    Value = dashboard.LineCount == 0 ? (double?)null : 1.0 - (double)dashboard.UnclassifiedLineCount / dashboard.LineCount,
                    Detail = dashboard.UnclassifiedLineCount + " ligne(s) non classée(s) sur " + dashboard.LineCount
                });
            }
            return v;
        }

        private static LevelSlab Slab(LevelBlock b, IReadOnlyDictionary<string, double> elevationsM, decimal grand)
        {
            var s = new LevelSlab
            {
                Level = b.IsWithoutLevel ? LevelBreakdown.NoLevel : b.Level,
                Label = b.IsWithoutLevel ? LevelBreakdown.NoLevel : LevelBreakdown.Label(b.Level, elevationsM),
                ElevationM = !b.IsWithoutLevel && elevationsM != null && elevationsM.TryGetValue(b.Level, out double z) ? z : (double?)null,
                Amount = b.Total,
                Share = grand == 0m ? 0m : b.Total / grand,
                ElementCount = b.ElementCount,
                ArticleCount = b.ArticleCount,
                IsComplete = b.IsComplete,
                ConcreteM3 = b.Lots.Where(l => ConcreteLots.Contains(l.Code))
                                   .SelectMany(l => l.Articles)
                                   .Where(a => a.Unit == BoqUnit.CubicMeter)
                                   .Sum(a => a.NetQuantity)
            };
            foreach (LevelLot l in b.Lots.Where(l => l.Total > 0m).OrderByDescending(l => l.Total).Take(3))
            {
                s.TopLots.Add((l.Code, l.Designation, l.Total));
            }
            return s;
        }
    }
}

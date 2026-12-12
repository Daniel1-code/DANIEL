using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using DanCI.BOQ.Core.Extraction;
using DanCI.BOQ.Core.Model;
using DanCI.BOQ.Core.Reference;

namespace DanCI.BOQ.Core.Reinforcement
{
    /// <summary>Un jeu de barres modelise (une ligne de la nomenclature d'aciers faconnes).</summary>
    public sealed class BarItem
    {
        public ElementQuantity Source { get; set; }
        public string HostKey { get; set; } = string.Empty;
        public string HostLabel { get; set; } = string.Empty;
        public string HostCategory { get; set; } = string.Empty;
        public string Level { get; set; } = string.Empty;
        public string Mark { get; set; } = string.Empty;
        public string Shape { get; set; } = string.Empty;
        public int DiameterMm { get; set; }
        /// <summary>Nombre de barres du jeu (1 si non lu).</summary>
        public int Count { get; set; } = 1;
        public bool CountRead { get; set; }
        /// <summary>Longueur d'une barre (m) ; jeux a longueur variable : longueur moyenne (total / nombre).</summary>
        public double BarLengthM { get; set; }
        public double MinLengthM { get; set; }
        public double MaxLengthM { get; set; }
        public bool VariableLength => MaxLengthM > 0 && MinLengthM > 0 && MaxLengthM - MinLengthM > 0.005;
        public double TotalLengthM { get; set; }
        public double MassKg { get; set; }
        public double KgPerM { get; set; }
        /// <summary>Cotes de la forme, ex. « A=1200 · B=300 » (mm).</summary>
        public string Dimensions { get; set; } = string.Empty;
        public string Hooks { get; set; } = string.Empty;
        public bool IsFabric { get; set; }
        /// <summary>Croquis de faconnage lu dans Revit (0.229.0) ; null si la forme n'a pas pu etre lue.</summary>
        public BarShape Sketch { get; set; }
        public string FabricType { get; set; } = string.Empty;
        public List<string> Problems { get; } = new List<string>();
    }

    /// <summary>Element porteur (poteau, poutre, dalle...) et ses barres.</summary>
    public sealed class BarHost
    {
        public string Key { get; set; } = string.Empty;
        public string Label { get; set; } = string.Empty;
        public string Category { get; set; } = string.Empty;
        public string Level { get; set; } = string.Empty;
        public long ElementId { get; set; }
        public string SourceDocument { get; set; } = string.Empty;
        /// <summary>Volume de beton de l'element lu dans le metre (null : inconnu).</summary>
        public double? ConcreteM3 { get; set; }
        public List<BarItem> Bars { get; } = new List<BarItem>();
        public double MassKg => Bars.Sum(b => b.MassKg);
        /// <summary>Ratio REEL kg/m³ (acier modelise / beton de l'element).</summary>
        public double? RatioKgM3 => ConcreteM3.HasValue && ConcreteM3.Value > 1e-6 ? MassKg / ConcreteM3.Value : (double?)null;
    }

    /// <summary>Total par diametre, avec la commande en barres du commerce.</summary>
    public sealed class DiameterTotal
    {
        public int DiameterMm { get; set; }
        public double KgPerM { get; set; }
        public int Bars { get; set; }
        public double TotalLengthM { get; set; }
        public double MassKg { get; set; }
        /// <summary>Barres du commerce a commander (decoupe optimisee).</summary>
        public int StockBars { get; set; }
        public double StockLengthM { get; set; }
        public double OffcutM => Math.Max(0, StockBars * StockLengthM - CutLengthM);
        public double OffcutPercent => StockBars > 0 ? 100.0 * OffcutM / (StockBars * StockLengthM) : 0;
        public double StockMassKg => StockBars * StockLengthM * KgPerM;
        /// <summary>Longueur reellement decoupee (barres comptees dans la commande).</summary>
        public double CutLengthM { get; set; }
        /// <summary>Barres plus longues que la barre du commerce (recouvrement a prevoir, non compte).</summary>
        public int LongBars { get; set; }
    }

    /// <summary>Masse par niveau et par diametre.</summary>
    public sealed class LevelDiameterRow
    {
        public string Level { get; set; } = string.Empty;
        public SortedDictionary<int, double> ByDiameter { get; } = new SortedDictionary<int, double>();
        public double MassKg => ByDiameter.Values.Sum();
    }

    public sealed class BarScheduleResult
    {
        public double StockLengthM { get; set; } = BarSchedule.DefaultStockLengthM;
        public List<BarItem> Items { get; } = new List<BarItem>();
        public List<BarHost> Hosts { get; } = new List<BarHost>();
        public List<DiameterTotal> ByDiameter { get; } = new List<DiameterTotal>();
        public List<LevelDiameterRow> ByLevel { get; } = new List<LevelDiameterRow>();
        public List<BarItem> Fabric { get; } = new List<BarItem>();
        /// <summary>Elements encore estimes par ratio (aucune barre modelisee) : nombre et masse.</summary>
        public int EstimatedHosts { get; set; }
        public double EstimatedMassKg { get; set; }
        public double BarMassKg => Items.Where(i => !i.IsFabric).Sum(i => i.MassKg);
        public double FabricMassKg => Fabric.Sum(i => i.MassKg);
        public double TotalMassKg => BarMassKg + FabricMassKg;
        public int BarCount => Items.Where(i => !i.IsFabric).Sum(i => i.Count);
        public int ProblemCount => Items.Count(i => i.Problems.Count > 0) + Fabric.Count(i => i.Problems.Count > 0);
        public bool IsEmpty => Items.Count == 0 && Fabric.Count == 0;
        /// <summary>Part de l'acier du projet qui vient de barres modelisees (0..1).</summary>
        public double ModelledShare => TotalMassKg + EstimatedMassKg > 0 ? TotalMassKg / (TotalMassKg + EstimatedMassKg) : 0;
    }

    /// <summary>
    /// Nomenclature d'aciers faconnes (0.228.0) a partir des armatures MODELISEES dans Revit : une ligne par jeu de barres
    /// (repere, forme, diametre, nombre, longueur, cotes, masse), groupee par element porteur ; recapitulatif par diametre
    /// et par niveau ; ratio REEL kg/m³ par element ; commande en barres du commerce (12 m par defaut) avec decoupe optimisee.
    /// AUCUNE valeur inventee : ce qui n'est pas lu dans Revit est signale « à vérifier ». Les masses sont celles du metre
    /// (memes chiffres que le BOQ). Lecture seule.
    /// </summary>
    public static class BarSchedule
    {
        public const double DefaultStockLengthM = 12.0;
        private static readonly CultureInfo Inv = CultureInfo.InvariantCulture;

        public static bool IsModelled(ElementQuantity q) =>
            q != null && q.Kind == QuantityKinds.Reinforcement && !q.ExcludedByUser && q.MethodCode != RebarRatioRule.MethodCode;

        public static BarScheduleResult Build(IEnumerable<ElementQuantity> quantities, IList<string> levelOrder = null, double stockLengthM = DefaultStockLengthM)
        {
            var result = new BarScheduleResult { StockLengthM = stockLengthM > 0.5 ? stockLengthM : DefaultStockLengthM };
            List<ElementQuantity> all = (quantities ?? Enumerable.Empty<ElementQuantity>()).Where(q => q != null).ToList();

            // Volumes de beton par element (pour le ratio reel).
            var concrete = new Dictionary<string, ElementQuantity>(StringComparer.Ordinal);
            foreach (ElementQuantity c in all.Where(q => q.Kind == QuantityKinds.ConcreteVolume && !q.ExcludedByUser))
            {
                string k = RebarRatioRule.HostKey(c.SourceDocument, c.ElementId);
                if (concrete.TryGetValue(k, out ElementQuantity prev)) { if (c.Value > prev.Value) concrete[k] = c; }
                else concrete[k] = c;
            }

            foreach (ElementQuantity q in all.Where(q => q.Kind == QuantityKinds.Reinforcement && !q.ExcludedByUser))
            {
                if (q.MethodCode == RebarRatioRule.MethodCode)
                {
                    result.EstimatedHosts++;
                    result.EstimatedMassKg += Math.Max(0, q.Value);
                    continue;
                }
                BarItem item = Item(q);
                if (item.IsFabric) result.Fabric.Add(item);
                else result.Items.Add(item);
            }

            // Elements porteurs.
            var hosts = new Dictionary<string, BarHost>(StringComparer.Ordinal);
            foreach (BarItem b in result.Items.Concat(result.Fabric))
            {
                if (!hosts.TryGetValue(b.HostKey, out BarHost h))
                {
                    h = new BarHost { Key = b.HostKey, Label = b.HostLabel, Category = b.HostCategory, Level = b.Level };
                    if (concrete.TryGetValue(b.HostKey, out ElementQuantity c))
                    {
                        h.ConcreteM3 = c.Value;
                        h.ElementId = c.ElementId;
                        h.SourceDocument = c.SourceDocument ?? string.Empty;
                        if (string.IsNullOrEmpty(h.Label)) h.Label = string.Join(" ", new[] { c.Family, c.TypeName }.Where(x => !string.IsNullOrWhiteSpace(x)).Distinct());
                        if (string.IsNullOrEmpty(h.Level)) h.Level = c.Level ?? string.Empty;
                    }
                    hosts[b.HostKey] = h;
                }
                h.Bars.Add(b);
            }
            int Rank(string level)
            {
                int i = levelOrder == null || level == null ? -1 : levelOrder.IndexOf(level);
                return i < 0 ? int.MaxValue : i;
            }
            result.Hosts.AddRange(hosts.Values
                .OrderBy(h => Rank(h.Level)).ThenBy(h => h.Level, StringComparer.CurrentCultureIgnoreCase)
                .ThenBy(h => h.Category, StringComparer.CurrentCultureIgnoreCase)
                .ThenBy(h => h.Label, NaturalComparer.Instance));
            foreach (BarHost h in result.Hosts)
            {
                List<BarItem> sorted = h.Bars.OrderBy(b => b.IsFabric).ThenBy(b => b.Mark, NaturalComparer.Instance).ThenByDescending(b => b.DiameterMm).ToList();
                h.Bars.Clear();
                h.Bars.AddRange(sorted);
            }

            // Par diametre + commande.
            foreach (var g in result.Items.Where(i => i.DiameterMm > 0).GroupBy(i => i.DiameterMm).OrderBy(g => g.Key))
            {
                var t = new DiameterTotal
                {
                    DiameterMm = g.Key,
                    KgPerM = KgPerMeter(g.Key),
                    Bars = g.Sum(i => i.Count),
                    TotalLengthM = g.Sum(i => i.TotalLengthM),
                    MassKg = g.Sum(i => i.MassKg),
                    StockLengthM = result.StockLengthM
                };
                Order(g.ToList(), result.StockLengthM, out int stock, out double cut, out int longBars);
                t.StockBars = stock;
                t.CutLengthM = cut;
                t.LongBars = longBars;
                result.ByDiameter.Add(t);
            }

            // Par niveau.
            foreach (var g in result.Items.Where(i => i.DiameterMm > 0).GroupBy(i => string.IsNullOrWhiteSpace(i.Level) ? "(sans niveau)" : i.Level)
                         .OrderBy(g => Rank(g.Key)).ThenBy(g => g.Key, StringComparer.CurrentCultureIgnoreCase))
            {
                var row = new LevelDiameterRow { Level = g.Key };
                foreach (BarItem i in g) row.ByDiameter[i.DiameterMm] = (row.ByDiameter.TryGetValue(i.DiameterMm, out double v) ? v : 0) + i.MassKg;
                result.ByLevel.Add(row);
            }
            return result;
        }

        /// <summary>Masse lineique : table HA, sinon theorique πd²/4 × 7850.</summary>
        public static double KgPerMeter(int diameterMm)
        {
            if (RebarMass.TryGet(diameterMm, out decimal kgm)) return (double)kgm;
            return diameterMm > 0 ? Math.PI * Math.Pow(diameterMm / 1000.0, 2) / 4.0 * 7850.0 : 0;
        }

        private static BarItem Item(ElementQuantity q)
        {
            IDictionary<string, string> p = q.Parameters ?? new Dictionary<string, string>();
            string Get(string k) => p.TryGetValue(k, out string v) && !string.IsNullOrWhiteSpace(v) ? v.Trim() : null;
            double Num(string k) => Get(k) != null && double.TryParse(Get(k), NumberStyles.Float, Inv, out double d) ? d : 0;

            bool fabric = q.MethodCode == "FABRIC_SHEET_MASS" || (q.MethodCode == "NONE" && Get("DiametreMm") == null && (q.MethodDescription ?? string.Empty).Contains("treillis"));
            string hostId = Get("HoteId");
            var b = new BarItem
            {
                Source = q,
                HostKey = hostId != null ? (q.SourceDocument ?? string.Empty) + "|" + hostId : "(sans hôte)",
                HostCategory = Get("HoteCategorie") ?? string.Empty,
                HostLabel = Get("HoteLibelle") ?? string.Empty,
                Level = q.Level ?? string.Empty,
                Mark = Get("Repere") ?? string.Empty,
                Shape = Get("Forme") ?? string.Empty,
                MassKg = Math.Max(0, q.Value),
                IsFabric = fabric,
                FabricType = fabric ? (q.Material ?? q.TypeName ?? string.Empty) : string.Empty,
                Dimensions = (Get("Cotes") ?? string.Empty).Replace(";", " · ")
            };
            string hs = Get("CrochetDebut"), he = Get("CrochetFin");
            if (hs != null || he != null) b.Hooks = (hs ?? "—") + " / " + (he ?? "—");
            if (fabric)
            {
                if (b.MassKg <= 0) b.Problems.Add("Masse du treillis manquante");
                if (hostId == null) b.Problems.Add("Sans élément porteur");
                return b;
            }

            b.Sketch = BarShape.Parse(Get("Trace"), Get("Trace3D") != null);
            int.TryParse(Get("DiametreMm") ?? "0", NumberStyles.Integer, Inv, out int dia);
            b.DiameterMm = dia;
            b.KgPerM = KgPerMeter(dia);
            int n = 0;
            b.CountRead = Get("NbBarres") != null && int.TryParse(Get("NbBarres"), NumberStyles.Integer, Inv, out n) && n > 0;
            b.Count = b.CountRead ? n : 1;
            b.TotalLengthM = Num("LongueurTotaleM");
            b.MinLengthM = Num("LongueurMinM");
            b.MaxLengthM = Num("LongueurMaxM");
            double one = Num("LongueurBarreM");
            b.BarLengthM = b.VariableLength || one <= 0 ? (b.Count > 0 ? b.TotalLengthM / b.Count : b.TotalLengthM) : one;
            if (b.TotalLengthM <= 0 && b.BarLengthM > 0) b.TotalLengthM = b.BarLengthM * b.Count;

            if (dia <= 0) b.Problems.Add("Diamètre illisible");
            else if (!RebarMass.TryGet(dia, out _)) b.Problems.Add("Diamètre hors table HA (masse théorique)");
            if (string.IsNullOrEmpty(b.Mark)) b.Problems.Add("Sans repère");
            if (!b.CountRead) b.Problems.Add("Nombre de barres non lu (1 compté)");
            if (b.VariableLength) b.Problems.Add("Longueur variable (moyenne utilisée)");
            if (b.TotalLengthM <= 0) b.Problems.Add("Longueur non lue");
            if (hostId == null) b.Problems.Add("Sans élément porteur");
            return b;
        }

        /// <summary>
        /// Commande en barres du commerce : decoupe « premier qui convient, plus longues d'abord » (au cm).
        /// Une barre plus longue que la barre du commerce compte ses barres entieres et son reste ; le recouvrement
        /// n'est PAS ajoute (signale a part). Au-dela de 200 000 barres d'un diametre : simple division (plus rapide).
        /// </summary>
        public static void Order(IList<BarItem> items, double stockLengthM, out int stockBars, out double cutLengthM, out int longBars)
        {
            int cap = (int)Math.Round(stockLengthM * 100);
            stockBars = 0;
            cutLengthM = 0;
            longBars = 0;
            var pieces = new List<(int Cm, int Count)>();
            foreach (BarItem b in items)
            {
                int cm = (int)Math.Round(b.BarLengthM * 100);
                if (cm <= 0 || b.Count <= 0) continue;
                cutLengthM += cm / 100.0 * b.Count;
                if (cm > cap)
                {
                    longBars += b.Count;
                    stockBars += cm / cap * b.Count;
                    cm %= cap;
                    if (cm == 0) continue;
                }
                pieces.Add((cm, b.Count));
            }
            long totalPieces = pieces.Sum(x => (long)x.Count);
            if (totalPieces == 0) return;
            if (totalPieces > 200000)
            {
                stockBars += (int)Math.Ceiling(pieces.Sum(x => (double)x.Cm * x.Count) / cap);
                return;
            }
            // free[r] = nombre de barres entamees avec r cm restants.
            var free = new int[cap + 1];
            foreach (var (cm, count) in pieces.OrderByDescending(x => x.Cm))
            {
                for (int k = 0; k < count; k++)
                {
                    int r = cm;
                    while (r <= cap && free[r] == 0) r++;
                    if (r > cap)
                    {
                        stockBars++;
                        free[cap - cm]++;
                    }
                    else
                    {
                        free[r]--;
                        free[r - cm]++;
                    }
                }
            }
        }

        /// <summary>Tri naturel : « P2 » avant « P10 ».</summary>
        private sealed class NaturalComparer : IComparer<string>
        {
            public static readonly NaturalComparer Instance = new NaturalComparer();
            public int Compare(string a, string b)
            {
                a = a ?? string.Empty;
                b = b ?? string.Empty;
                int i = 0, j = 0;
                while (i < a.Length && j < b.Length)
                {
                    if (char.IsDigit(a[i]) && char.IsDigit(b[j]))
                    {
                        int si = i, sj = j;
                        while (i < a.Length && char.IsDigit(a[i])) i++;
                        while (j < b.Length && char.IsDigit(b[j])) j++;
                        string na = a.Substring(si, i - si).TrimStart('0'), nb = b.Substring(sj, j - sj).TrimStart('0');
                        int c = na.Length != nb.Length ? na.Length.CompareTo(nb.Length) : string.CompareOrdinal(na, nb);
                        if (c != 0) return c;
                    }
                    else
                    {
                        int c = char.ToUpperInvariant(a[i]).CompareTo(char.ToUpperInvariant(b[j]));
                        if (c != 0) return c;
                        i++;
                        j++;
                    }
                }
                return (a.Length - i).CompareTo(b.Length - j);
            }
        }
    }
}

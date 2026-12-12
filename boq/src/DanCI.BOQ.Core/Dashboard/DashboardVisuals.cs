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
        /// <summary>Fiche du niveau : ses principaux ouvrages (quantite nette, origine).</summary>
        public List<LevelItem> Items { get; } = new List<LevelItem>();
        public int ItemCount { get; set; }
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

    /// <summary>Origine d'une quantite, en clair : « modèle » (mesuree), « estimé », « saisi », ou un melange.</summary>
    public static class OriginText
    {
        public const string Model = "modèle";
        public const string Estimated = "estimé";
        public const string Manual = "saisi";

        public static string Of(Reliability r) =>
            r == Reliability.Measured ? Model : r == Reliability.Manual ? Manual : r == Reliability.Estimated ? Estimated : "manquant";

        /// <summary>Part mesuree (0..1) : 1 = « modèle », 0 = « estimé », sinon « 64 % modèle ».</summary>
        public static string OfShare(decimal measuredShare) =>
            measuredShare >= 0.995m ? Model : measuredShare <= 0.005m ? Estimated :
            Math.Round(measuredShare * 100m, 0).ToString("0", System.Globalization.CultureInfo.InvariantCulture) + " % " + Model;
    }

    /// <summary>Carte chiffre du tableau de bord (beton, armatures, coffrage, elements lus) avec une barre par niveau.</summary>
    public sealed class KpiTile
    {
        public string Label { get; set; }
        public decimal Value { get; set; }
        public string Unit { get; set; }
        /// <summary>« modèle », « estimé » ou « 64 % modèle » ; vide pour un comptage.</summary>
        public string Origin { get; set; }
        /// <summary>Valeur de chaque niveau, du bas vers le haut (meme ordre que <see cref="DashboardVisuals.Levels"/>).</summary>
        public List<decimal> PerLevel { get; } = new List<decimal>();
        /// <summary>Couleur de la famille de materiau (#AARRGGBB) ; vide : couleur par position.</summary>
        public string Color { get; set; }
        /// <summary>Nature des quantites (VolumeBeton, BoisCharpente...) ; vide pour le comptage des elements.</summary>
        public string Kind { get; set; }
        /// <summary>Discipline de la carte : Structure, Architecture, Plomberie, Électricité, CVC ; vide pour les elements lus.</summary>
        public string Discipline { get; set; }
        /// <summary>Materiaux Revit de la maquette pour cette carte (les plus gros d'abord), ex. « Béton C25/30 · Béton C30/37 +1 ».</summary>
        public string Materials { get; set; }
    }

    /// <summary>Un ouvrage d'un niveau (fiche du niveau) : quantite nette mesuree sur ce niveau et son origine.</summary>
    public sealed class LevelItem
    {
        public string Code { get; set; }
        public string Designation { get; set; }
        public decimal Quantity { get; set; }
        public string Unit { get; set; }
        public string Origin { get; set; }
        public decimal? Amount { get; set; }
        /// <summary>Longueur de la barre (0..1) : montant rapporte au plus gros ouvrage du niveau.</summary>
        public double Bar { get; set; }
    }

    /// <summary>Une ligne de l'extrait du BOQ (premieres lignes du bordereau, avec leur origine).</summary>
    public sealed class ExtractLine
    {
        public string Code { get; set; }
        public string Designation { get; set; }
        public string Origin { get; set; }
        public string Unit { get; set; }
        public decimal Quantity { get; set; }
    }

    /// <summary>Une semaine du planning : avancement prevu (0..1) de chaque niveau et du chantier.</summary>
    public sealed class BuildWeek
    {
        public int Index { get; set; }
        public DateTime Date { get; set; }
        /// <summary>Avancement prevu de chaque niveau a la fin de la semaine (meme ordre que les niveaux).</summary>
        public double[] LevelProgress { get; set; } = new double[0];
        /// <summary>Avancement prevu du chantier (part du montant cumulee, 0..1).</summary>
        public double Planned { get; set; }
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

        /// <summary>
        /// Cartes chiffres (0.199.0 : dynamiques) : une carte par famille de materiau REELLEMENT trouvee dans la maquette
        /// analysee, toutes disciplines (0.200.0) : structure, architecture, plomberie, electricite, CVC (voir
        /// <see cref="MaterialFamilies"/>), puis les elements lus. Une famille absente n'a pas de carte : rien n'est invente.
        /// </summary>
        public List<KpiTile> Kpis { get; } = new List<KpiTile>();
        /// <summary>Premieres lignes du BOQ (ordre des codes).</summary>
        public List<ExtractLine> Extract { get; } = new List<ExtractLine>();
        public int ExtractTotal { get; set; }
        /// <summary>Simulation 4D du tableau de bord : une entree par semaine du planning (vide sans planning).</summary>
        public List<BuildWeek> Weeks { get; } = new List<BuildWeek>();
        /// <summary>Semaine d'aujourd'hui dans le planning (-1 = hors du planning).</summary>
        public int TodayWeek { get; set; } = -1;
        /// <summary>Avancement reel saisi (suivi), pondere par les montants ; null = rien saisi.</summary>
        public double? ActualProgress { get; set; }
        /// <summary>Note de sante du devis (0..100) ; null sans tableau de bord.</summary>
        public int? HealthScore { get; set; }
        public bool HasWeeks => Weeks.Count > 1;
        public const int ExtractSize = 6;

        public bool HasLevels => Levels.Count > 0;
        public bool HasConcrete => Levels.Any(l => l.ConcreteM3 > 0m);
        public bool HasSCurve => SCurve.Count > 1 && SCurve.Last().Cumulative > 0m;
        public bool HasTrades => Trades.Count > 0;

        /// <summary>Lots dont les articles en m³ sont comptes comme beton.</summary>
        public static readonly string[] ConcreteLots = { "02", "03" };

        public static DashboardVisuals Build(IList<LevelBlock> blocks, IReadOnlyDictionary<string, double> elevationsM,
            BoqDashboard dashboard, WorkPlan plan, int? charterScore, string currency, DateTime? today = null)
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

            // ---- Cartes chiffres, fiche des niveaux, extrait du BOQ, simulation 4D
            BuildKpis(v, ordered, dashboard);
            for (int i = 0; i < ordered.Count; i++) FillItems(v.Levels[i], ordered[i]);
            BuildExtract(v, blocks);
            BuildWeeks(v, ordered, plan, today ?? DateTime.Today);

            // ---- Radar de sante
            if (dashboard != null)
            {
                v.HealthScore = Math.Max(0, Math.Min(100, dashboard.HealthScore));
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

        private static string Sym(BoqUnit u)
        {
            try { return u.Symbol(); } catch (ArgumentOutOfRangeException) { return string.Empty; }
        }

        public const string Structure = "Structure";
        public const string Architecture = "Architecture";
        public const string Plumbing = "Plomberie";
        public const string Electrical = "Électricité";
        public const string Hvac = "CVC";
        /// <summary>Ordre des disciplines dans le filtre des cartes.</summary>
        public static readonly string[] Disciplines = { Structure, Architecture, Plumbing, Electrical, Hvac };

        /// <summary>
        /// Familles possibles des cartes, toutes disciplines (0.200.0), dans l'ordre d'affichage. Une famille = une nature de
        /// quantite, et pour les ouvrages comptes ou en longueur, les categories Revit concernees (null = toutes).
        /// Seules les familles REELLEMENT presentes dans la maquette analysee ont une carte.
        /// </summary>
        public static readonly (string Discipline, string Kind, string[] Categories, string Label, string Color)[] MaterialFamilies =
        {
            (Structure, QuantityKinds.ConcreteVolume, null, "Béton", "#FF22E4FF"),
            (Structure, QuantityKinds.Reinforcement, null, "Armatures", "#FFFF8A00"),
            (Structure, QuantityKinds.Formwork, null, "Coffrage", "#FFFFC233"),
            (Structure, QuantityKinds.StructuralSteel, null, "Acier de charpente", "#FF4DA3FF"),
            (Structure, QuantityKinds.SteelConnections, null, "Assemblages acier", "#FFB8C7DD"),
            (Structure, QuantityKinds.Timber, null, "Bois", "#FFD99A5B"),
            (Architecture, QuantityKinds.Masonry, null, "Maçonnerie", "#FFFF6B5C"),
            (Architecture, QuantityKinds.Roofing, null, "Couverture", "#FF21E6A1"),
            (Architecture, QuantityKinds.Waterproofing, null, "Étanchéité", "#FF5CC8FF"),
            (Architecture, QuantityKinds.Insulation, null, "Isolation", "#FFF06BD8"),
            (Architecture, QuantityKinds.Plaster, null, "Enduits", "#FFE8D5B0"),
            (Architecture, QuantityKinds.Paint, null, "Peinture", "#FFB388FF"),
            (Architecture, QuantityKinds.FloorFinish, null, "Revêtements de sol", "#FF7FD6C2"),
            (Architecture, QuantityKinds.Area, new[] { "OST_Ceilings" }, "Faux-plafonds", "#FFA8C4E6"),
            (Architecture, QuantityKinds.Count, new[] { "OST_Doors" }, "Portes", "#FFFFB35C"),
            (Architecture, QuantityKinds.Count, new[] { "OST_Windows" }, "Fenêtres", "#FF6FC3FF"),
            (Plumbing, QuantityKinds.Length, new[] { "OST_PipeCurves", "OST_FlexPipeCurves" }, "Canalisations", "#FF3D8BFF"),
            (Plumbing, QuantityKinds.Length, new[] { "OST_PipeInsulations" }, "Calorifuge", "#FF9AA8C2"),
            (Plumbing, QuantityKinds.Count, new[] { "OST_PlumbingFixtures" }, "Appareils sanitaires", "#FF5CE1E6"),
            (Plumbing, QuantityKinds.Count, new[] { "OST_PipeFitting", "OST_PipeAccessory" }, "Raccords et vannes", "#FF4F8BC9"),
            (Plumbing, QuantityKinds.Count, new[] { "OST_Sprinklers" }, "Sprinklers", "#FFFF5C7A"),
            (Electrical, QuantityKinds.Length, new[] { "OST_Conduit", "OST_CableTray" }, "Conduits et chemins de câbles", "#FFFFD84D"),
            (Electrical, QuantityKinds.Count, new[] { "OST_LightingFixtures" }, "Luminaires", "#FFFFF08A"),
            (Electrical, QuantityKinds.Count, new[] { "OST_ElectricalFixtures", "OST_ElectricalEquipment" }, "Appareillage et tableaux", "#FFFFB000"),
            (Electrical, QuantityKinds.Count, new[] { "OST_LightingDevices", "OST_FireAlarmDevices", "OST_CommunicationDevices" }, "Commandes, courants faibles, sécurité", "#FFE0A030"),
            (Electrical, QuantityKinds.Count, new[] { "OST_ConduitFitting", "OST_CableTrayFitting" }, "Raccords électriques", "#FFC9A64D"),
            (Hvac, QuantityKinds.Length, new[] { "OST_DuctCurves" }, "Gaines de ventilation", "#FF8BE0FF"),
            (Hvac, QuantityKinds.Count, new[] { "OST_DuctTerminal" }, "Bouches et grilles", "#FF6BD9B8"),
            (Hvac, QuantityKinds.Count, new[] { "OST_DuctFitting", "OST_DuctAccessory" }, "Raccords et accessoires de gaines", "#FF5FA8C8"),
            (Hvac, QuantityKinds.Count, new[] { "OST_MechanicalEquipment" }, "Équipements CVC", "#FF9DF29D")
        };

        /// <summary>Quantites d'une nature (et de ses categories Revit) sur un niveau, toutes unites.</summary>
        private static List<ElementQuantity> KindOn(LevelBlock b, string kind, string[] categories) =>
            b.Lots.SelectMany(l => l.Articles).SelectMany(a => a.Elements)
                  .Where(q => q != null && q.Kind == kind && !q.ExcludedByUser &&
                              !double.IsNaN(q.Value) && !double.IsInfinity(q.Value) && Math.Abs(q.Value) < 1e15 &&   // 0.204.0 : valeur illisible ignoree
                              (categories == null || categories.Contains(q.Category ?? string.Empty, StringComparer.Ordinal)))
                  .Distinct().ToList();

        /// <summary>Materiaux Revit d'une famille, les plus gros d'abord : « A · B +2 ».</summary>
        private static string MaterialNames(IEnumerable<ElementQuantity> qs)
        {
            // Materiau Revit ; a defaut (appareils, equipements) : le type de la famille.
            var names = qs.Select(q => new { q, n = !string.IsNullOrWhiteSpace(q.Material) ? q.Material : q.TypeName })
                .Where(x => !string.IsNullOrWhiteSpace(x.n))
                .GroupBy(x => x.n.Trim(), StringComparer.OrdinalIgnoreCase)
                .Select(g => new { Key = g.Key, Value = g.Sum(x => x.q.Value) })
                .OrderByDescending(g => g.Value).ThenBy(g => g.Key, StringComparer.Ordinal)
                .Select(g => g.Key).ToList();
            if (names.Count == 0) return string.Empty;
            string text = string.Join(" · ", names.Take(2));
            return names.Count > 2 ? text + " +" + (names.Count - 2) : text;
        }

        private static void BuildKpis(DashboardVisuals v, List<LevelBlock> ordered, BoqDashboard dashboard)
        {
            foreach ((string discipline, string kind, string[] categories, string label, string color) in MaterialFamilies)
            {
              try
              {
                var perLevelAll = ordered.Select(b => KindOn(b, kind, categories)).ToList();
                var present = perLevelAll.SelectMany(x => x).Where(q => q.Value > 0).ToList();
                // Chiffre cle du devis : seulement pour une nature entiere (pas pour une partie des categories).
                KeyQuantity key0 = categories == null ? dashboard?.KeyQuantities.FirstOrDefault(k => k.Kind == kind) : null;
                // Unite de la carte : la plus frequente dans la maquette, sinon celle du chiffre cle du devis.
                BoqUnit unit;
                if (present.Count > 0) unit = present.GroupBy(q => q.Unit).OrderByDescending(g => g.Count()).ThenBy(g => (int)g.Key).First().Key;
                else if (key0 != null) unit = key0.Unit;
                else continue;   // famille absente de la maquette : pas de carte (rien n'est invente)
                var perLevel = perLevelAll.Select(l => l.Where(q => q.Unit == unit).ToList()).ToList();
                var all = perLevel.SelectMany(x => x).ToList();
                decimal total = all.Sum(q => (decimal)q.Value);
                KeyQuantity key = categories == null ? dashboard?.KeyQuantities.FirstOrDefault(k => k.Kind == kind && k.Unit == unit) : null;
                if (total <= 0m && (key == null || key.Value <= 0m)) continue;
                decimal measured = all.Where(q => q.Reliability == Reliability.Measured).Sum(q => (decimal)q.Value);
                var tile = new KpiTile
                {
                    Label = label,
                    Kind = kind,
                    Discipline = discipline,
                    Color = color,
                    Value = key?.Value ?? total,
                    Unit = Sym(unit),
                    Origin = OriginText.OfShare(key != null ? key.MeasuredShare : total == 0m ? 0m : measured / total),
                    Materials = MaterialNames(all)
                };
                if (unit == BoqUnit.Kilogram && tile.Value >= 1000m)
                {
                    tile.Value = tile.Value / 1000m;   // masses en tonnes, plus lisible
                    tile.Unit = "t";
                    foreach (var l in perLevel) tile.PerLevel.Add(l.Sum(q => (decimal)q.Value) / 1000m);
                }
                else
                {
                    foreach (var l in perLevel) tile.PerLevel.Add(l.Sum(q => (decimal)q.Value));
                }
                v.Kpis.Add(tile);
              }
              catch (Exception ex)
              {
                  // 0.204.0 : une famille illisible ne doit jamais empecher le tableau de bord de s'ouvrir.
                  DanCI.BOQ.Core.Diagnostics.BoqLog.Error("Carte matériau « " + label + " » ignorée.", ex);
              }
            }
            if (dashboard != null || ordered.Count > 0)
            {
                var count = new KpiTile { Label = "Éléments lus dans la maquette", Unit = string.Empty, Origin = string.Empty, Color = "#FF8B6CFF", Kind = string.Empty };
                foreach (LevelBlock b in ordered) count.PerLevel.Add(b.ElementCount);
                count.Value = dashboard != null && dashboard.ElementCount > 0 ? dashboard.ElementCount : count.PerLevel.Sum();
                v.Kpis.Add(count);
            }
        }

        /// <summary>Fiche du niveau : ses 5 ouvrages les plus chers (a defaut : les plus gros), quantite nette et origine.</summary>
        private static void FillItems(LevelSlab s, LevelBlock b)
        {
            var arts = b.Lots.SelectMany(l => l.Articles).Where(a => a.NetQuantity > 0m || (a.Amount ?? 0m) > 0m)
                .OrderByDescending(a => a.Amount ?? 0m).ThenByDescending(a => a.NetQuantity).ThenBy(a => a.Code, StringComparer.Ordinal)
                .Take(5).ToList();
            decimal max = arts.Count == 0 ? 0m : arts.Max(a => a.Amount ?? 0m);
            decimal maxQ = arts.Count == 0 ? 0m : arts.Max(a => a.NetQuantity);
            foreach (LevelArticle a in arts)
            {
                s.Items.Add(new LevelItem
                {
                    Code = a.Code,
                    Designation = a.Designation,
                    Quantity = a.NetQuantity,
                    Unit = Sym(a.Unit),
                    Origin = OriginText.Of(a.Reliability),
                    Amount = a.Amount,
                    Bar = max > 0m ? (double)((a.Amount ?? 0m) / max) : maxQ > 0m ? (double)(a.NetQuantity / maxQ) : 0
                });
            }
        }

        private static void BuildExtract(DashboardVisuals v, IList<LevelBlock> blocks)
        {
            var lines = blocks.SelectMany(b => b.Lots).SelectMany(l => l.Articles).Select(a => a.Line)
                .Where(l => l != null).Distinct().OrderBy(l => l.Code, StringComparer.Ordinal).ToList();
            v.ExtractTotal = lines.Count;
            foreach (BoqLine l in lines.Take(ExtractSize))
            {
                v.Extract.Add(new ExtractLine
                {
                    Code = l.Code,
                    Designation = l.Designation,
                    Origin = OriginText.Of(l.Reliability),
                    Unit = Sym(l.Unit),
                    Quantity = l.Quantity
                });
            }
        }

        /// <summary>
        /// Simulation 4D : pour chaque semaine du planning, avancement prevu de chaque niveau (taches du
        /// niveau ponderees par leur montant, a defaut par leur duree) et du chantier. Avancement reel :
        /// seulement si des pourcentages ont ete saisis dans le suivi.
        /// </summary>
        private static void BuildWeeks(DashboardVisuals v, List<LevelBlock> ordered, WorkPlan plan, DateTime today)
        {
            if (plan == null || plan.Tasks.Count == 0 || plan.TotalDays <= 0) return;
            int per = plan.WorkingDaysPerWeek == 5 ? 5 : 6;
            var weekly = plan.WeeklyAmounts();
            // Taches de chaque niveau, regroupees une seule fois (grands projets : calcul rapide).
            var byLevel = ordered.Select(b => plan.Tasks.Where(t => string.Equals(t.Level, b.Level, StringComparison.Ordinal)).ToList()).ToList();
            for (int w = 0; w < weekly.Count; w++)
            {
                int day = Math.Min(plan.TotalDays, (w + 1) * per);
                var progress = new double[ordered.Count];
                for (int i = 0; i < ordered.Count; i++)
                {
                    var tasks = byLevel[i];
                    if (tasks.Count == 0) continue;
                    double weightSum = tasks.Sum(t => t.Amount > 0m ? (double)t.Amount : Math.Max(1, t.DurationDays));
                    double done = tasks.Sum(t => (t.Amount > 0m ? (double)t.Amount : Math.Max(1, t.DurationDays)) * WorkPlan.ProgressAt(t, day - 1));
                    progress[i] = weightSum <= 0 ? 0 : Math.Max(0, Math.Min(1, done / weightSum));
                }
                v.Weeks.Add(new BuildWeek
                {
                    Index = w,
                    Date = plan.StartDate.AddDays(7 * w),
                    LevelProgress = progress,
                    Planned = (double)weekly[w].CumulativeShare
                });
            }
            if (today.Date >= plan.StartDate.Date && today.Date <= plan.FinishDate.Date)
            {
                v.TodayWeek = Math.Max(0, Math.Min(v.Weeks.Count - 1, plan.DayOf(today) / per));
            }
            var withActual = plan.Tasks.Where(t => t.ActualPercent.HasValue).ToList();
            if (withActual.Count > 0)
            {
                double weight = plan.Tasks.Sum(t => t.Amount > 0m ? (double)t.Amount : Math.Max(1, t.DurationDays));
                double done = plan.Tasks.Sum(t => (t.Amount > 0m ? (double)t.Amount : Math.Max(1, t.DurationDays)) * (t.ActualPercent ?? 0) / 100.0);
                v.ActualProgress = weight <= 0 ? (double?)null : Math.Max(0, Math.Min(1, done / weight));
            }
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
                ItemCount = b.ArticleCount,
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

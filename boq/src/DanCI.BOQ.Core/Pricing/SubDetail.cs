using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text.Json.Serialization;
using DanCI.BOQ.Core.Materials;
using DanCI.BOQ.Core.Model;
using DanCI.BOQ.Core.Planning;
using DanCI.BOQ.Core.Rules;

namespace DanCI.BOQ.Core.Pricing
{
    /// <summary>Prix d'achat d'un materiau, rendu chantier (devise du devis). Vide = a renseigner.</summary>
    public sealed class MaterialPrice
    {
        [JsonPropertyName("materiau")] public string Material { get; set; }
        [JsonPropertyName("unite")] public string Unit { get; set; }
        [JsonPropertyName("prix")] public decimal? Price { get; set; }
    }

    /// <summary>Composant d'une composition : materiau (nom de la liste des prix) et quantite par unite d'ouvrage.</summary>
    public sealed class CompositionItem
    {
        /// <summary>Nom du materiau ; « {type} » et « {materiau} » sont remplaces par le type et le materiau Revit de la ligne.</summary>
        [JsonPropertyName("materiau")] public string Material { get; set; }
        [JsonPropertyName("unite")] public string Unit { get; set; }
        [JsonPropertyName("parUnite")] public decimal PerUnit { get; set; }
        [JsonPropertyName("note")] public string Note { get; set; }
    }

    /// <summary>Composition propre a des articles (remplace la composition type) : ex. une porte = 1 bloc-porte.</summary>
    public sealed class CompositionRule
    {
        [JsonPropertyName("articles")] public PatternList Articles { get; set; }
        /// <summary>Facultatif : la regle ne s'applique que si le materiau Revit de la ligne correspond (ex. « *carrel* »).</summary>
        [JsonPropertyName("materiauModele")] public PatternList ModelMaterial { get; set; }
        [JsonPropertyName("designation")] public string Designation { get; set; }
        [JsonPropertyName("composants")] public List<CompositionItem> Items { get; set; } = new List<CompositionItem>();
    }

    /// <summary>
    /// Hypotheses du sous-detail de prix (config\sous_detail.json, remplacees par celles du projet) :
    /// taux horaire charge de la main-d'oeuvre, prix d'achat des materiaux, materiel en % de la main-d'oeuvre,
    /// coefficient de vente (frais de chantier, frais generaux, aleas, benefice). AUCUN prix n'est fourni par
    /// l'extension : les prix vides sont « a renseigner » et le sous-detail le signale.
    /// </summary>
    public sealed class SubDetailSettings
    {
        [JsonPropertyName("schemaVersion")] public int SchemaVersion { get; set; } = 1;
        /// <summary>Cout horaire charge d'un ouvrier (salaire + charges), devise du devis.</summary>
        [JsonPropertyName("tauxHoraireMO")] public decimal? HourlyRate { get; set; }
        [JsonPropertyName("tauxHoraireParLot")] public Dictionary<string, decimal> HourlyRateByLot { get; set; } = new Dictionary<string, decimal>(StringComparer.Ordinal);
        /// <summary>Materiel (betonniere, vibreur, echafaudage...) en % de la main-d'oeuvre, par lot ; « * » = autres lots.</summary>
        [JsonPropertyName("materielPctMO")] public Dictionary<string, decimal> EquipmentPctOfLabour { get; set; } = new Dictionary<string, decimal>(StringComparer.Ordinal);
        [JsonPropertyName("fraisChantierPct")] public decimal SiteCostsPct { get; set; }
        [JsonPropertyName("fraisGenerauxPct")] public decimal OverheadPct { get; set; }
        [JsonPropertyName("aleasPct")] public decimal RiskPct { get; set; }
        [JsonPropertyName("beneficePct")] public decimal ProfitPct { get; set; }
        [JsonPropertyName("prixMateriaux")] public List<MaterialPrice> MaterialPrices { get; set; } = DefaultMaterials();
        [JsonPropertyName("compositions")] public List<CompositionRule> Compositions { get; set; } = new List<CompositionRule>();

        /// <summary>Coefficient de vente K = (1 + frais de chantier)(1 + frais generaux)(1 + aleas)(1 + benefice).</summary>
        [JsonIgnore]
        public decimal SaleCoefficient => (1 + SiteCostsPct / 100m) * (1 + OverheadPct / 100m) * (1 + RiskPct / 100m) * (1 + ProfitPct / 100m);

        public decimal? RateFor(string lot) =>
            HourlyRateByLot != null && lot != null && HourlyRateByLot.TryGetValue(lot, out decimal r) && r > 0 ? r : HourlyRate;

        public decimal EquipmentPctFor(string lot)
        {
            if (EquipmentPctOfLabour == null) return 0m;
            if (lot != null && EquipmentPctOfLabour.TryGetValue(lot, out decimal p)) return p;
            return EquipmentPctOfLabour.TryGetValue("*", out decimal d) ? d : 0m;
        }

        /// <summary>
        /// Hypotheses du projet completees par celles de l'installation : compositions de l'installation si le projet
        /// n'en a pas, materiaux de l'installation absents de la liste du projet (prix vide). Jamais de prix ajoute.
        /// </summary>
        public static SubDetailSettings Merge(SubDetailSettings project, SubDetailSettings installation)
        {
            if (project == null) return installation ?? new SubDetailSettings();
            if (installation == null) return project;
            // Copie : les hypotheses enregistrees du projet ne sont pas modifiees.
            var r = new SubDetailSettings
            {
                SchemaVersion = project.SchemaVersion, HourlyRate = project.HourlyRate,
                HourlyRateByLot = project.HourlyRateByLot ?? new Dictionary<string, decimal>(StringComparer.Ordinal),
                EquipmentPctOfLabour = project.EquipmentPctOfLabour ?? new Dictionary<string, decimal>(StringComparer.Ordinal),
                SiteCostsPct = project.SiteCostsPct, OverheadPct = project.OverheadPct, RiskPct = project.RiskPct, ProfitPct = project.ProfitPct,
                Compositions = project.Compositions != null && project.Compositions.Count > 0 ? project.Compositions : installation.Compositions ?? new List<CompositionRule>(),
                MaterialPrices = new List<MaterialPrice>(project.MaterialPrices ?? new List<MaterialPrice>())
            };
            foreach (MaterialPrice m in installation.MaterialPrices ?? new List<MaterialPrice>())
                if (r.Price(m.Material) == null) r.MaterialPrices.Add(new MaterialPrice { Material = m.Material, Unit = m.Unit, Price = null });
            return r;
        }

        public MaterialPrice Price(string material) =>
            MaterialPrices?.FirstOrDefault(m => string.Equals(m.Material, material, StringComparison.OrdinalIgnoreCase));

        /// <summary>Materiaux des compositions types (prix vides : a renseigner).</summary>
        public static List<MaterialPrice> DefaultMaterials() => new List<MaterialPrice>
        {
            new MaterialPrice { Material = SubDetailMaterials.Cement, Unit = "kg" },
            new MaterialPrice { Material = SubDetailMaterials.Sand, Unit = "m³" },
            new MaterialPrice { Material = SubDetailMaterials.Gravel, Unit = "m³" },
            new MaterialPrice { Material = SubDetailMaterials.Water, Unit = "l" },
            new MaterialPrice { Material = SubDetailMaterials.Steel, Unit = "kg" },
            new MaterialPrice { Material = SubDetailMaterials.TieWire, Unit = "kg" },
            new MaterialPrice { Material = SubDetailMaterials.Block, Unit = "U" },
            new MaterialPrice { Material = SubDetailMaterials.FormPanel, Unit = "m²" },
            new MaterialPrice { Material = SubDetailMaterials.FormOil, Unit = "l" },
            new MaterialPrice { Material = SubDetailMaterials.Paint, Unit = "l" },
            new MaterialPrice { Material = SubDetailMaterials.StructuralSteel, Unit = "kg" }
        };
    }

    /// <summary>Noms des materiaux des compositions types.</summary>
    public static class SubDetailMaterials
    {
        public const string Cement = "Ciment";
        public const string Sand = "Sable";
        public const string Gravel = "Gravier";
        public const string Water = "Eau";
        public const string Steel = "Acier HA";
        public const string TieWire = "Fil à ligaturer";
        public const string Block = "Bloc de ciment";
        public const string FormPanel = "Panneau de coffrage";
        public const string FormOil = "Huile de décoffrage";
        public const string Paint = "Peinture";
        public const string StructuralSteel = "Acier de charpente";
    }

    public sealed class SubDetailComponent
    {
        public string Material { get; set; }
        public string Unit { get; set; }
        /// <summary>Quantite par unite d'ouvrage (pertes comprises si le PU doit les inclure).</summary>
        public decimal PerUnit { get; set; }
        public decimal? Price { get; set; }
        public decimal? Amount => Price.HasValue ? Math.Round(PerUnit * Price.Value, 4) : (decimal?)null;
        public string Basis { get; set; }
    }

    /// <summary>Sous-detail d'un article : deboursé sec par unite et prix de vente.</summary>
    public sealed class SubDetailRow
    {
        public string Code { get; set; }
        public string ArticleCode { get; set; }
        public string LotCode { get; set; }
        public string LotDesignation { get; set; }
        public string Designation { get; set; }
        public BoqUnit Unit { get; set; }
        public decimal Quantity { get; set; }
        /// <summary>Temps unitaire (h.h/u) et taux horaire.</summary>
        public double UnitHours { get; set; }
        public decimal? HourlyRate { get; set; }
        public decimal? Labour { get; set; }
        public List<SubDetailComponent> Components { get; } = new List<SubDetailComponent>();
        /// <summary>Materiaux par unite (null si un prix manque ou s'il n'y a pas de composition).</summary>
        public decimal? Materials { get; set; }
        public decimal EquipmentPct { get; set; }
        public decimal? Equipment { get; set; }
        /// <summary>Deboursé sec par unite = main-d'oeuvre + materiaux + materiel (null si incomplet).</summary>
        public decimal? DryCost { get; set; }
        public decimal SaleCoefficient { get; set; }
        /// <summary>Prix de vente HT par unite = deboursé sec x K.</summary>
        public decimal? SalePrice { get; set; }
        /// <summary>Prix unitaire actuel du devis (bibliotheque).</summary>
        public decimal? CurrentPrice { get; set; }
        /// <summary>Ecart du PU actuel par rapport au prix calcule, en %.</summary>
        public decimal? GapPct { get; set; }
        /// <summary>Ce qui manque pour conclure (taux horaire, prix d'achat, composition).</summary>
        public List<string> Missing { get; } = new List<string>();
        public bool HasComposition { get; set; }
        public bool IsComplete => DryCost.HasValue;
        public string MissingText => Missing.Count == 0 ? "complet ✓" : string.Join(" ; ", Missing.Distinct());
        public string UnitSymbol => Unit.Symbol();
    }

    /// <summary>
    /// SOUS-DETAIL DE PRIX (deboursé sec) de chaque article du BOQ :
    /// main-d'oeuvre = temps unitaire (rendements du planning) x taux horaire charge ;
    /// materiaux = composition par unite (dosages de materiaux.json, pertes comprises) x prix d'achat ;
    /// materiel = % de la main-d'oeuvre ; deboursé sec = somme ; prix de vente = deboursé sec x K.
    /// Comparaison avec le PU du devis. Tout prix manquant est signale, jamais invente.
    /// </summary>
    public static class PriceSubDetail
    {
        private static readonly CultureInfo Fr = CultureInfo.GetCultureInfo("fr-FR");

        public static List<SubDetailRow> Build(BoqResult boq, MaterialSettings materials, PlanningSettings planning, SubDetailSettings s, PriceLibrary library = null)
        {
            var rows = new List<SubDetailRow>();
            if (boq == null) return rows;
            s = s ?? new SubDetailSettings();
            materials = materials ?? new MaterialSettings();
            // Un meme code peut apparaitre dans plusieurs lots (ligne manuelle, ventilation) : cle lot + code.
            var times = UnitTimes.Build(boq, planning, library).GroupBy(t => t.LotCode + "|" + t.Code, StringComparer.Ordinal)
                .ToDictionary(g => g.Key, g => g.First(), StringComparer.Ordinal);
            decimal k = s.SaleCoefficient;
            foreach (BoqLotResult lot in boq.Lots)
            {
                foreach (BoqLine line in lot.Lines.Where(l => !l.IsUnclassified && l.Quantity != 0m))
                {
                    string article = line.ArticleCode ?? line.Code;
                    var row = new SubDetailRow
                    {
                        Code = line.Code, ArticleCode = article, LotCode = lot.Code, LotDesignation = lot.Designation, Designation = line.Designation,
                        Unit = line.Unit, Quantity = line.Quantity, CurrentPrice = line.UnitPrice, SaleCoefficient = k,
                        EquipmentPct = s.EquipmentPctFor(lot.Code)
                    };
                    // Main-d'oeuvre
                    if (times.TryGetValue(lot.Code + "|" + line.Code, out UnitTimeRow t)) row.UnitHours = t.UnitHours;
                    row.HourlyRate = s.RateFor(lot.Code);
                    if (row.HourlyRate.HasValue) row.Labour = Math.Round((decimal)row.UnitHours * row.HourlyRate.Value, 4);
                    else row.Missing.Add("taux horaire de la main-d'œuvre");
                    // Materiaux : composition propre aux articles, sinon composition type selon la nature de l'ouvrage.
                    decimal losses = boq.PricedQuantity == PricedQuantity.Nette ? line.CoefficientFactor : 1m;
                    List<SubDetailComponent> comps = Composition(line, article, materials, s, losses);
                    row.HasComposition = comps.Count > 0;
                    row.Components.AddRange(comps);
                    foreach (var c in comps)
                    {
                        MaterialPrice mp = s.Price(c.Material);
                        c.Price = mp?.Price;
                        if (string.IsNullOrEmpty(c.Unit)) c.Unit = mp?.Unit;
                        if (!c.Price.HasValue) row.Missing.Add("prix d'achat : " + c.Material);
                    }
                    if (!row.HasComposition) row.Missing.Add("composition des matériaux (à définir dans sous_detail.json, « compositions »)");
                    row.Materials = row.HasComposition && comps.All(c => c.Price.HasValue) ? comps.Sum(c => c.Amount.Value) : (decimal?)null;
                    // Materiel
                    if (row.Labour.HasValue) row.Equipment = Math.Round(row.Labour.Value * row.EquipmentPct / 100m, 4);
                    // Deboursé sec et prix de vente
                    if (row.Labour.HasValue && row.Materials.HasValue && row.Equipment.HasValue)
                    {
                        row.DryCost = Math.Round(row.Labour.Value + row.Materials.Value + row.Equipment.Value, 2);
                        row.SalePrice = Math.Round(row.DryCost.Value * k, 2);
                        if (row.CurrentPrice.HasValue && row.SalePrice.Value > 0m)
                            row.GapPct = Math.Round((row.CurrentPrice.Value - row.SalePrice.Value) / row.SalePrice.Value * 100m, 1);
                    }
                    rows.Add(row);
                }
            }
            return rows;
        }

        private static string Dominant(BoqLine line, Func<ElementQuantity, string> pick) =>
            line.Contributions.Select(c => pick(c.Element)).Where(v => !string.IsNullOrWhiteSpace(v))
                .GroupBy(v => v.Trim(), StringComparer.OrdinalIgnoreCase).OrderByDescending(g => g.Count()).Select(g => g.Key).FirstOrDefault();

        /// <summary>« Bloc-porte — {type} » -> « Bloc-porte — Porte simple : 90x210 » ; valeur absente -> « Bloc-porte ».</summary>
        public static string Fill(string template, string type, string material)
        {
            string t = template ?? string.Empty;
            foreach (var (key, value) in new[] { ("{type}", type), ("{materiau}", material) })
            {
                if (!t.Contains(key)) continue;
                if (!string.IsNullOrWhiteSpace(value)) t = t.Replace(key, value.Trim());
                else t = t.Replace(" — " + key, string.Empty).Replace(" - " + key, string.Empty).Replace(" " + key, string.Empty).Replace(key, string.Empty);
            }
            return t.Trim();
        }

        /// <summary>Composition par unite d'ouvrage (quantites par unite, pertes comprises si le PU les inclut).</summary>
        public static List<SubDetailComponent> Composition(BoqLine line, string article, MaterialSettings m, SubDetailSettings s, decimal losses)
        {
            var list = new List<SubDetailComponent>();
            string modelMaterial = Dominant(line, e => e.Material);
            string modelType = Dominant(line, e => string.IsNullOrWhiteSpace(e.TypeName) ? null :
                (string.IsNullOrWhiteSpace(e.Family) ? e.TypeName : e.Family + " : " + e.TypeName));
            CompositionRule rule = s.Compositions?.FirstOrDefault(r => r.Articles != null && !r.Articles.IsEmpty && r.Articles.IsMatch(article) &&
                (r.ModelMaterial == null || r.ModelMaterial.IsEmpty || (!string.IsNullOrWhiteSpace(modelMaterial) && r.ModelMaterial.IsMatch(modelMaterial))));
            if (rule != null)
            {
                string origin = "composition " + (string.IsNullOrWhiteSpace(rule.Designation) ? "de sous_detail.json" : "« " + rule.Designation + " » (sous_detail.json)");
                foreach (var it in rule.Items.Where(i => i.PerUnit > 0m))
                    list.Add(new SubDetailComponent
                    {
                        Material = Fill(it.Material, modelType, modelMaterial), Unit = it.Unit, PerUnit = Math.Round(it.PerUnit * losses, 6),
                        Basis = origin + (string.IsNullOrWhiteSpace(it.Note) ? string.Empty : " — " + it.Note) + (losses != 1m ? " ; pertes ×" + losses.ToString("0.###", Fr) : string.Empty)
                    });
                return list;
            }
            string kind = line.Contributions.GroupBy(c => c.Element.Kind).OrderByDescending(g => g.Count()).Select(g => g.Key).FirstOrDefault();
            void Add(string mat, string unit, decimal perUnit, string basis)
            {
                if (perUnit > 0m) list.Add(new SubDetailComponent { Material = mat, Unit = unit, PerUnit = Math.Round(perUnit * losses, 6), Basis = basis + (losses != 1m ? " ; pertes ×" + losses.ToString("0.###", Fr) : string.Empty) });
            }
            void Concrete(ConcreteMix mix, string label)
            {
                if (mix == null) return;
                Add(SubDetailMaterials.Cement, "kg", mix.CementKg, label);
                Add(SubDetailMaterials.Sand, "m³", mix.SandM3, label);
                Add(SubDetailMaterials.Gravel, "m³", mix.GravelM3, label);
                Add(SubDetailMaterials.Water, "l", mix.WaterL, label);
            }
            switch (kind)
            {
                case QuantityKinds.ConcreteVolume when line.Unit == BoqUnit.CubicMeter:
                {
                    string cls = line.Contributions.Select(c => c.Element.Parameters != null && c.Element.Parameters.TryGetValue("ClasseBeton", out string v) ? v : null)
                        .Where(v => !string.IsNullOrWhiteSpace(v)).GroupBy(v => v).OrderByDescending(g => g.Count()).Select(g => g.Key).FirstOrDefault();
                    ConcreteMix mix = m.Concretes?.FirstOrDefault(x => x.Class == null || x.Class.IsEmpty || (cls != null && x.Class.IsMatch(cls)))
                                      ?? m.Concretes?.LastOrDefault();
                    Concrete(mix, "dosage " + (mix?.Designation ?? "béton") + " (materiaux.json)");
                    break;
                }
                case QuantityKinds.BlindingConcrete when line.Unit == BoqUnit.CubicMeter:
                    Concrete(m.Blinding, "béton de propreté (materiaux.json)");
                    break;
                case QuantityKinds.Reinforcement when line.Unit == BoqUnit.Kilogram:
                    Add(SubDetailMaterials.Steel, "kg", 1m, "1 kg d'acier par kg");
                    Add(SubDetailMaterials.TieWire, "kg", 0.01m, "ligatures ≈ 1 %");
                    break;
                case QuantityKinds.StructuralSteel when line.Unit == BoqUnit.Kilogram:
                    Add(SubDetailMaterials.StructuralSteel, "kg", 1m, "1 kg de profilé par kg");
                    break;
                case QuantityKinds.Masonry when line.Unit == BoqUnit.SquareMeter:
                    Add(SubDetailMaterials.Block, "U", m.BlocksPerM2, m.BlocksPerM2.ToString("0.##", Fr) + " blocs/m² (materiaux.json)");
                    if (m.LayingMortar != null)
                    {
                        Add(SubDetailMaterials.Cement, "kg", m.LayingMortarM3PerM2 * m.LayingMortar.CementKg, "mortier de pose " + m.LayingMortarM3PerM2.ToString("0.###", Fr) + " m³/m²");
                        Add(SubDetailMaterials.Sand, "m³", m.LayingMortarM3PerM2 * m.LayingMortar.SandM3, "mortier de pose");
                    }
                    break;
                case QuantityKinds.Plaster when line.Unit == BoqUnit.SquareMeter:
                    if (m.PlasterMortar != null)
                    {
                        Add(SubDetailMaterials.Cement, "kg", m.PlasterThicknessM * m.PlasterMortar.CementKg, "enduit " + (m.PlasterThicknessM * 1000m).ToString("0.#", Fr) + " mm");
                        Add(SubDetailMaterials.Sand, "m³", m.PlasterThicknessM * m.PlasterMortar.SandM3, "enduit");
                    }
                    break;
                case QuantityKinds.Formwork when line.Unit == BoqUnit.SquareMeter:
                    if (m.FormworkReuses > 0m) Add(SubDetailMaterials.FormPanel, "m²", 1m / m.FormworkReuses, m.FormworkReuses.ToString("0.#", Fr) + " réemplois (materiaux.json)");
                    Add(SubDetailMaterials.FormOil, "l", 0.1m, "≈ 0,1 l/m²");
                    break;
                case QuantityKinds.Paint when line.Unit == BoqUnit.SquareMeter:
                    if (m.PaintCoverageM2PerL > 0m) Add(SubDetailMaterials.Paint, "l", m.PaintCoats / m.PaintCoverageM2PerL, m.PaintCoats.ToString("0", Fr) + " couches à " + m.PaintCoverageM2PerL.ToString("0.#", Fr) + " m²/l");
                    break;
            }
            return list;
        }
    }
}

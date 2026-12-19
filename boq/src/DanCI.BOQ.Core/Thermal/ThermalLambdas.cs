using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;

namespace DanCI.BOQ.Core.Thermal
{
    /// <summary>Conductivite d'un materiau du modele (W/m.K) : Revit, valeur normalisee de depart, valeur saisie.</summary>
    public sealed class MaterialLambda
    {
        public string Name { get; set; } = string.Empty;
        public decimal? LambdaRevit { get; set; }
        public decimal? LambdaDefault { get; set; }
        /// <summary>Materiau reconnu pour la valeur de depart (ex. « Béton armé »).</summary>
        public string DefaultLabel { get; set; } = string.Empty;
        public string DefaultSource { get; set; } = string.Empty;
        public decimal? LambdaUser { get; set; }
        public string Source { get; set; } = string.Empty;
        public bool Verified { get; set; }
        /// <summary>Lame d'air : resistance fixe au lieu d'un λ.</summary>
        public bool IsAirGap { get; set; }
    }

    /// <summary>
    /// 0.245.0 : valeurs de depart des conductivites, choisies par mot-cle dans le nom du materiau Revit.
    /// Valeurs de calcul courantes (EN ISO 10456 pour les materiaux qu'elle couvre ; blocs et briques : valeurs
    /// equivalentes indicatives, a remplacer par la fiche du produit). TOUTES « à vérifier » ; l'utilisateur les
    /// corrige dans le classeur (colonne « λ saisi »), sa valeur passe avant. L'ordre compte : le premier mot-cle
    /// trouve l'emporte (« béton cellulaire » avant « béton »).
    /// </summary>
    public static class ThermalLambdas
    {
        public const string Iso10456 = "EN ISO 10456, valeur de calcul courante, à vérifier";
        public const string Indicative = "valeur équivalente indicative (bloc ou brique courant), à vérifier sur la fiche du produit";
        public const string Iso6946 = "EN ISO 6946, lame d'air non ventilée, à vérifier";
        /// <summary>Resistance d'une lame d'air non ventilee (m².K/W), EN ISO 6946, ordre de grandeur pour ≥ 25 mm.</summary>
        public const decimal AirGapR = 0.18m;

        private static readonly (string[] Keys, string Label, decimal Lambda, string Source)[] Table =
        {
            (new[] { "cellulaire", "autoclave", " aac ", "siporex", "ytong" }, "Béton cellulaire (≈ 500 kg/m³)", 0.16m, Iso10456),
            (new[] { "laine de verre", "laine de roche", "laine minérale", "laine minerale", "mineral wool", "glass wool", "rock wool", "fibre de verre" }, "Laine minérale", 0.040m, Iso10456),
            (new[] { "polystyrène extrudé", "polystyrene extrude", " xps " }, "Polystyrène extrudé (XPS)", 0.035m, Iso10456),
            (new[] { "polystyrène", "polystyrene", " eps " }, "Polystyrène expansé (EPS)", 0.038m, Iso10456),
            (new[] { "polyuréthane", "polyurethane", " pur ", " pir " }, "Polyuréthane (PUR/PIR)", 0.025m, Iso10456),
            (new[] { "isolant", "isolation", "insulation" }, "Isolant non précisé (pris comme laine minérale)", 0.040m, Iso10456),
            (new[] { "béton armé", "beton arme", "reinforced concrete", "ba " }, "Béton armé", 2.5m, Iso10456),
            (new[] { "parpaing", "agglo", "bloc béton", "bloc beton", "bloc creux", "concrete block", " cmu ", "concrete masonry" }, "Bloc béton creux (parpaing)", 0.90m, Indicative),
            (new[] { " btc ", "terre comprimée", "terre comprimee", "adobe", "terre crue", "banco", "compressed earth" }, "Terre comprimée / crue", 1.0m, Indicative),
            (new[] { "brique creuse", "brique alvéolaire", "brique alveolaire", "hollow brick" }, "Brique creuse terre cuite", 0.50m, Indicative),
            (new[] { "brique", "brick" }, "Brique pleine terre cuite", 0.80m, Indicative),
            (new[] { "béton", "beton", "concrete", "chape", "screed" }, "Béton plein", 2.0m, Iso10456),
            (new[] { "plaque de plâtre", "plaque de platre", "placo", "gypsum board", "plasterboard", "ba13" }, "Plaque de plâtre", 0.25m, Iso10456),
            (new[] { "plâtre", "platre", "gypsum", "plaster" }, "Plâtre", 0.43m, Iso10456),
            (new[] { "enduit", "mortier", "crépi", "crepi", "render", "mortar", "ciment", "cement" }, "Mortier / enduit ciment", 1.0m, Iso10456),
            (new[] { "carrelage", "faïence", "faience", "céramique", "ceramique", "ceramic", "tile" }, "Carreau céramique", 1.3m, Iso10456),
            (new[] { "granit", "granite" }, "Granit", 2.8m, Iso10456),
            (new[] { "marbre", "marble" }, "Marbre", 3.5m, Iso10456),
            (new[] { "pierre", "stone" }, "Pierre calcaire (moyenne)", 1.4m, Iso10456),
            (new[] { "contreplaqué", "contreplaque", "plywood", " osb ", "aggloméré de bois", "particle" }, "Panneau de bois", 0.13m, Iso10456),
            (new[] { "bois", "wood", "timber", "parquet" }, "Bois résineux", 0.13m, Iso10456),
            (new[] { "aluminium", "aluminum" }, "Aluminium", 160m, Iso10456),
            (new[] { "acier", "steel", "tôle", "tole", "bac ", "métal", "metal", " fer " }, "Acier", 50m, Iso10456),
            (new[] { "verre", "glass", "vitrage" }, "Verre", 1.0m, Iso10456),
            (new[] { "bitume", "bitumen", "asphalt", "étanchéité", "etancheite" }, "Bitume", 0.23m, Iso10456),
            (new[] { " pvc " }, "PVC", 0.17m, Iso10456),
            (new[] { "polyéthylène", "polyethylene", "polyane", "pe " }, "Polyéthylène", 0.33m, Iso10456),
            (new[] { "sable", "gravier", "gravel", "sand", "hérisson", "herisson" }, "Sable / gravier", 2.0m, Iso10456),
            (new[] { "terre", "soil", "earth", "argile", "clay" }, "Terre argileuse", 1.5m, Iso10456),
        };

        private static readonly string[] AirKeys = { "lame d'air", "lame d air", "vide d'air", "air gap", "air space", "airspace", "cavity" };

        public static bool IsAirGap(string material)
        {
            string n = " " + (material ?? string.Empty).ToLowerInvariant() + " ";
            return AirKeys.Any(k => n.Contains(k)) || n.Trim() == "air";
        }

        /// <summary>Valeur de depart pour un materiau (null si aucun mot-cle ne correspond).</summary>
        public static (decimal Lambda, string Label, string Source)? Default(string material)
        {
            string n = " " + (material ?? string.Empty).ToLowerInvariant().Replace('_', ' ').Replace('-', ' ') + " ";
            foreach (var row in Table)
                if (row.Keys.Any(k => n.Contains(k))) return (row.Lambda, row.Label, row.Source);
            return null;
        }

        /// <summary>Resistances superficielles (m².K/W), EN ISO 6946 : flux horizontal (murs), ascendant (toitures), descendant (planchers bas).</summary>
        public static (decimal Rsi, decimal Rse) Surface(EnvelopeKind kind)
        {
            switch (kind)
            {
                case EnvelopeKind.Roof: return (0.10m, 0.04m);
                case EnvelopeKind.Floor: return (0.17m, 0.04m);
                default: return (0.13m, 0.04m);
            }
        }

        /// <summary>λ retenu : saisi, sinon Revit, sinon valeur de depart. Origine dans <paramref name="origin"/>.</summary>
        public static decimal? Pick(MaterialLambda m, out string origin, out bool verified)
        {
            verified = false;
            if (m == null) { origin = string.Empty; return null; }
            if (m.LambdaUser > 0m) { origin = "saisi"; verified = m.Verified; return m.LambdaUser; }
            if (m.LambdaRevit > 0m) { origin = "Revit"; return m.LambdaRevit; }
            if (m.LambdaDefault > 0m) { origin = "normalisé"; return m.LambdaDefault; }
            origin = string.Empty;
            return null;
        }

        /// <summary>Un materiau par nom, avec Revit, la valeur de depart et ce qui etait deja saisi.</summary>
        public static List<MaterialLambda> Materials(IEnumerable<EnvelopeItem> items, IEnumerable<MaterialLambda> existing)
        {
            var saved = (existing ?? new MaterialLambda[0]).Where(m => !string.IsNullOrWhiteSpace(m.Name))
                .GroupBy(m => m.Name.Trim(), StringComparer.OrdinalIgnoreCase).ToDictionary(g => g.Key, g => g.First(), StringComparer.OrdinalIgnoreCase);
            var result = new List<MaterialLambda>();
            foreach (var g in (items ?? new EnvelopeItem[0]).SelectMany(i => i.Layers).Where(l => !string.IsNullOrWhiteSpace(l.Material))
                         .GroupBy(l => l.Material.Trim(), StringComparer.OrdinalIgnoreCase).OrderBy(g => g.Key, StringComparer.CurrentCultureIgnoreCase))
            {
                saved.TryGetValue(g.Key, out MaterialLambda old);
                var m = new MaterialLambda
                {
                    Name = g.Key, LambdaRevit = g.Select(l => l.LambdaRevit).FirstOrDefault(x => x.HasValue),
                    LambdaUser = old?.LambdaUser, Source = old?.Source ?? string.Empty, Verified = old?.Verified ?? false,
                    IsAirGap = IsAirGap(g.Key)
                };
                var d = Default(g.Key);
                if (d.HasValue && !m.IsAirGap) { m.LambdaDefault = d.Value.Lambda; m.DefaultLabel = d.Value.Label; m.DefaultSource = d.Value.Source; }
                result.Add(m);
            }
            foreach (MaterialLambda old in saved.Values.Where(o => result.All(r => !string.Equals(r.Name, o.Name, StringComparison.OrdinalIgnoreCase))))
            {
                var d = Default(old.Name);
                result.Add(new MaterialLambda
                {
                    Name = old.Name, LambdaRevit = old.LambdaRevit, LambdaUser = old.LambdaUser, Source = old.Source, Verified = old.Verified,
                    IsAirGap = IsAirGap(old.Name), LambdaDefault = d?.Lambda, DefaultLabel = d?.Label ?? string.Empty, DefaultSource = d?.Source ?? string.Empty
                });
            }
            return result;
        }

        public static string Fmt(decimal v, string f = "0.###") => v.ToString(f, CultureInfo.GetCultureInfo("fr-FR"));
    }
}

using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using DanCI.BOQ.Core.Carbon;
using DanCI.BOQ.Core.Model;

namespace DanCI.BOQ.Core.Thermal
{
    /// <summary>Parois de l'enveloppe lues dans la maquette (0.244.0).</summary>
    public enum EnvelopeKind { Wall, CurtainWall, Roof, Floor, Window, Door }

    /// <summary>Une couche de la paroi (type compose Revit).</summary>
    public sealed class EnvelopeLayer
    {
        public string Material { get; set; } = string.Empty;
        public double ThicknessM { get; set; }
        /// <summary>Conductivite de l'actif thermique du materiau Revit (W/m.K), si renseignee.</summary>
        public decimal? LambdaRevit { get; set; }
    }

    /// <summary>Liaisons (ponts thermiques lineiques) mesurees dans la maquette.</summary>
    public enum JunctionKind { Openings, GroundFloor, IntermediateFloor, Roof }

    public sealed class ThermalJunction
    {
        public JunctionKind Kind { get; set; }
        public double LengthM { get; set; }
        public string Source { get; set; } = string.Empty;
    }

    /// <summary>ψ saisi par l'utilisateur pour une liaison (W/m.K). Aucune valeur de depart.</summary>
    public sealed class JunctionPsi
    {
        public JunctionKind Kind { get; set; }
        public decimal? PsiUser { get; set; }
        public string Source { get; set; } = string.Empty;
        public bool Verified { get; set; }
    }

    /// <summary>Tout ce que la maquette fournit pour les deperditions (0.245.0).</summary>
    public sealed class EnvelopeModel
    {
        public List<EnvelopeItem> Items { get; } = new List<EnvelopeItem>();
        public List<ThermalJunction> Junctions { get; } = new List<ThermalJunction>();
        /// <summary>Volume chauffe ou climatise (m³) : volume des pieces placees.</summary>
        public double? VolumeM3 { get; set; }
        public string VolumeSource { get; set; } = string.Empty;
        public List<string> Notes { get; } = new List<string>();
    }

    /// <summary>Une paroi : element Revit, surface (m²) et U du type Revit s'il est renseigne.</summary>
    public sealed class EnvelopeItem
    {
        public long ElementId { get; set; }
        public EnvelopeKind Kind { get; set; }
        public string TypeName { get; set; } = string.Empty;
        public string Level { get; set; } = string.Empty;
        public double AreaM2 { get; set; }
        /// <summary>U du type dans Revit (W/m².K) ; null si Revit n'a pas de proprietes thermiques pour ce type.</summary>
        public decimal? URevit { get; set; }
        /// <summary>Comment la surface a ete obtenue (trace).</summary>
        public string AreaSource { get; set; } = string.Empty;
        /// <summary>0.245.0 : couches du type compose (murs, toitures, sols).</summary>
        public List<EnvelopeLayer> Layers { get; set; } = new List<EnvelopeLayer>();
        /// <summary>Fenetres, portes : dimensions (m) ; orientation de la face exterieure (degres depuis le nord, sens horaire).</summary>
        public double WidthM { get; set; }
        public double HeightM { get; set; }
        public double? AzimuthDeg { get; set; }
        /// <summary>Facteur solaire g de la famille Revit (0..1), si renseigne.</summary>
        public decimal? GRevit { get; set; }
        public string Key => HeatLoss.TypeKey(Kind, TypeName);
    }

    /// <summary>Valeur U saisie par l'utilisateur pour un type (prioritaire sur Revit).</summary>
    public sealed class UValue
    {
        public string Key { get; set; }
        public EnvelopeKind Kind { get; set; }
        public string TypeName { get; set; }
        public decimal? URevit { get; set; }
        public decimal? UUser { get; set; }
        public string Source { get; set; } = string.Empty;
        public bool Verified { get; set; }
        public double AreaM2 { get; set; }
        /// <summary>0.245.0 : U calcule par DanCI a partir des couches (pour memoire dans le classeur).</summary>
        public decimal? ULayers { get; set; }
        /// <summary>0.245.0 : fenetres, portes : facteur solaire g de Revit et g saisi.</summary>
        public decimal? GRevit { get; set; }
        public decimal? GUser { get; set; }
    }

    /// <summary>Climat du site, saisi par l'utilisateur. DanCI n'invente aucune valeur.</summary>
    public sealed class ClimateInput
    {
        /// <summary>Degres-jours annuels (K.jour) : chauffage ou climatisation, selon le site.</summary>
        public decimal? DegreeDays { get; set; }
        /// <summary>Temperature interieure de consigne (°C).</summary>
        public decimal? IndoorC { get; set; }
        /// <summary>Temperature exterieure de base (°C), pour la puissance de pointe.</summary>
        public decimal? OutdoorBaseC { get; set; }
        public string Site { get; set; } = string.Empty;
        /// <summary>0.245.0 : climatisation (vrai) ou chauffage (faux) : change le sens des apports solaires.</summary>
        public bool Cooling { get; set; }
        /// <summary>Renouvellement d'air (volumes par heure), saisi.</summary>
        public decimal? AirChangesPerHour { get; set; }
        /// <summary>Ensoleillement sur la periode (kWh/m²) par orientation de vitrage, saisi.</summary>
        public Dictionary<string, decimal?> Irradiation { get; } = new Dictionary<string, decimal?>(StringComparer.OrdinalIgnoreCase);
        /// <summary>Facteur d'ombrage (0..1) ; vide = 1 (aucun masque), dit dans les resultats.</summary>
        public decimal? ShadingFactor { get; set; }
        /// <summary>0.246.0 : apports internes moyens (occupants, appareils, eclairage) en W par m² de pieces, saisis.</summary>
        public decimal? InternalGainsWPerM2 { get; set; }
        /// <summary>0.246.0 : duree de la periode de chauffage (ou de climatisation) en jours, saisie.</summary>
        public decimal? SeasonDays { get; set; }
        /// <summary>0.246.0 : classe d'inertie choisie (EN ISO 13790, tableau 12) ; vide = taux d'utilisation non applique.</summary>
        public string InertiaClass { get; set; } = string.Empty;
        public bool HasDegreeDays => DegreeDays > 0m;
        public bool HasDesignTemperatures => IndoorC.HasValue && OutdoorBaseC.HasValue && IndoorC.Value != OutdoorBaseC.Value;
    }

    public enum HeatLossState { Counted, NoU }

    public sealed class HeatLossLine
    {
        public EnvelopeItem Item { get; set; }
        public decimal? U { get; set; }
        /// <summary>« saisi », « Revit » ou vide.</summary>
        public string UOrigin { get; set; } = string.Empty;
        public bool Verified { get; set; }
        public decimal AreaM2 { get; set; }
        /// <summary>U × A (W/K) ; null si U inconnu.</summary>
        public decimal? WPerK { get; set; }
        /// <summary>0.245.0 : detail du calcul par couches, ou ce qui manque.</summary>
        public string UDetail { get; set; } = string.Empty;
        public HeatLossState State => WPerK.HasValue ? HeatLossState.Counted : HeatLossState.NoU;
        public string StateText => State == HeatLossState.NoU ? "Sans U" : UOrigin == HeatLoss.FromUser ? (Verified ? "U saisi, vérifié" : "U saisi, à vérifier")
            : UOrigin == HeatLoss.FromLayers ? (Verified ? "U des couches, λ vérifiés" : "U des couches, à vérifier") : "U de Revit, à vérifier";
    }

    /// <summary>Pont thermique : longueur de la maquette × ψ saisi.</summary>
    public sealed class JunctionLine
    {
        public JunctionKind Kind { get; set; }
        public decimal LengthM { get; set; }
        public decimal? Psi { get; set; }
        public decimal? WPerK { get; set; }
        public string Source { get; set; } = string.Empty;
        public bool Verified { get; set; }
    }

    /// <summary>Apports solaires d'une fenetre (kWh sur la periode).</summary>
    public sealed class SolarLine
    {
        public EnvelopeItem Item { get; set; }
        public string Orientation { get; set; } = string.Empty;
        public decimal AreaM2 { get; set; }
        public decimal? G { get; set; }
        public string GOrigin { get; set; } = string.Empty;
        public decimal? Irradiation { get; set; }
        public decimal? KWh { get; set; }
        public string Missing { get; set; } = string.Empty;
    }

    /// <summary>Groupe (type de paroi, niveau, type Revit).</summary>
    public sealed class HeatLossGroup
    {
        public string Key { get; set; }
        public string Label { get; set; }
        public decimal AreaM2 { get; set; }
        public decimal WPerK { get; set; }
        public decimal Share { get; set; }
        public int Elements { get; set; }
        public int NoU { get; set; }
        /// <summary>U moyen pondere par la surface comptee (W/m².K).</summary>
        public decimal? MeanU { get; set; }
    }

    public sealed class HeatLossResult
    {
        public List<HeatLossLine> Lines { get; } = new List<HeatLossLine>();
        public List<HeatLossGroup> ByKind { get; } = new List<HeatLossGroup>();
        public List<HeatLossGroup> ByLevel { get; } = new List<HeatLossGroup>();
        public List<HeatLossGroup> ByType { get; } = new List<HeatLossGroup>();
        public ClimateInput Climate { get; set; } = new ClimateInput();
        /// <summary>Transmission par les parois Σ U × A (W/K), parois avec U seulement.</summary>
        public decimal TransmissionWPerK { get; set; }
        /// <summary>0.245.0 : ponts thermiques Σ ψ × L (W/K), liaisons avec ψ seulement.</summary>
        public decimal BridgesWPerK { get; set; }
        /// <summary>0.245.0 : renouvellement d'air 0,34 × n × V (W/K) ; null sans taux ou sans volume.</summary>
        public decimal? AirWPerK { get; set; }
        public double? VolumeM3 { get; set; }
        public string VolumeSource { get; set; } = string.Empty;
        public List<JunctionLine> Junctions { get; } = new List<JunctionLine>();
        public List<SolarLine> Solar { get; } = new List<SolarLine>();
        /// <summary>Coefficient total H = transmission + ponts thermiques + air (W/K).</summary>
        public decimal TotalWPerK { get; set; }
        public decimal CountedAreaM2 { get; set; }
        public decimal NoUAreaM2 { get; set; }
        public decimal UnverifiedWPerK { get; set; }
        public int NoULines => Lines.Count(l => l.State == HeatLossState.NoU);
        public double? FloorAreaM2 { get; set; }
        public bool HasData => Lines.Count > 0;

        /// <summary>kWh par an = H × DJ × 24 / 1000 ; null sans degres-jours.</summary>
        public decimal? KWhPerYear => Climate.HasDegreeDays ? Math.Round(TotalWPerK * Climate.DegreeDays.Value * 24m / 1000m, 0) : (decimal?)null;
        /// <summary>Puissance de pointe (W) = H × (Ti − Te) ; null sans temperatures.</summary>
        public decimal? PeakW => Climate.HasDesignTemperatures ? Math.Round(TotalWPerK * Math.Abs(Climate.IndoorC.Value - Climate.OutdoorBaseC.Value), 0) : (decimal?)null;
        public decimal? KWhPerM2 => KWhPerYear.HasValue && FloorAreaM2 > 0 ? Math.Round(KWhPerYear.Value / (decimal)FloorAreaM2.Value, 1) : (decimal?)null;
        /// <summary>U moyen de l'enveloppe comptee (W/m².K).</summary>
        public decimal? MeanU => CountedAreaM2 > 0m ? Math.Round(TransmissionWPerK / CountedAreaM2, 2) : (decimal?)null;
        /// <summary>Apports solaires par les vitrages sur la periode (kWh) ; null si aucun ensoleillement saisi.</summary>
        public decimal? SolarKWh => Solar.Any(s => s.KWh.HasValue) ? Math.Round(Solar.Sum(s => s.KWh ?? 0m), 0) : (decimal?)null;
        /// <summary>0.246.0 : apports internes sur la periode (kWh) = W/m² × m² de pieces × jours × 24 / 1000 ; null s'il manque une donnee.</summary>
        public decimal? InternalKWh => Climate.InternalGainsWPerM2 >= 0m && Climate.SeasonDays > 0m && FloorAreaM2 > 0
            ? Math.Round(Climate.InternalGainsWPerM2.Value * (decimal)FloorAreaM2.Value * Climate.SeasonDays.Value * 24m / 1000m, 0) : (decimal?)null;
        /// <summary>0.246.0 : ce qui manque pour compter les apports internes (vide si comptes).</summary>
        public string InternalMissing => InternalKWh.HasValue ? string.Empty
            : !Climate.InternalGainsWPerM2.HasValue ? "apports internes (W/m²) non saisis"
            : !(Climate.SeasonDays > 0m) ? "durée de la période (jours) non saisie"
            : "surface des pièces inconnue";
        /// <summary>Apports totaux (solaires + internes) sur la periode (kWh) ; null si aucun n'est connu.</summary>
        public decimal? GainsKWh => SolarKWh.HasValue || InternalKWh.HasValue ? (SolarKWh ?? 0m) + (InternalKWh ?? 0m) : (decimal?)null;
        /// <summary>0.246.0 : capacite thermique Cm (J/K par m² de pieces) de la classe d'inertie ; null si classe vide ou inconnue.</summary>
        public decimal? InertiaCm => HeatLoss.InertiaCmOf(Climate.InertiaClass);
        /// <summary>0.246.0 : constante de temps τ = Cm × surface / 3600 / H (heures) ; null sans inertie, surface ou H.</summary>
        public decimal? TimeConstantH => InertiaCm.HasValue && FloorAreaM2 > 0 && TotalWPerK > 0m
            ? Math.Round(InertiaCm.Value * (decimal)FloorAreaM2.Value / 3600m / TotalWPerK, 1) : (decimal?)null;
        /// <summary>
        /// 0.246.0 : taux d'utilisation des apports η (chauffage, EN ISO 13790 §12.2.1, applique a la periode entiere) :
        /// a = 1 + τ/15 ; γ = apports / pertes ; η = (1 − γ^a) / (1 − γ^(a+1)), ou a/(a+1) si γ = 1. Null = non applique (η = 1).
        /// </summary>
        public decimal? Utilization => Climate.Cooling || !TimeConstantH.HasValue || !(KWhPerYear > 0m) || !(GainsKWh > 0m)
            ? (decimal?)null : HeatLoss.UtilizationFactor((double)(GainsKWh.Value / KWhPerYear.Value), 1.0 + (double)TimeConstantH.Value / 15.0);
        /// <summary>
        /// Besoin estime (kWh/an) : chauffage = pertes − η × (apports solaires + internes), au moins 0 (η = 1 si l'inertie n'est pas choisie) ;
        /// climatisation = echanges + apports solaires + internes. Methode simplifiee.
        /// </summary>
        public decimal? NeedKWh => !KWhPerYear.HasValue ? (decimal?)null
            : Climate.Cooling ? KWhPerYear.Value + (GainsKWh ?? 0m)
            : Math.Max(0m, Math.Round(KWhPerYear.Value - (Utilization ?? 1m) * (GainsKWh ?? 0m), 0));
        public int MissingPsi => Junctions.Count(j => !j.WPerK.HasValue && j.LengthM > 0m);
        public IEnumerable<long> NoUElements => Lines.Where(l => l.State == HeatLossState.NoU).Select(l => l.Item.ElementId).Distinct();
    }

    /// <summary>
    /// Deperditions de l'enveloppe par transmission (0.244.0) : H = Σ U × A (W/K) sur les murs exterieurs,
    /// murs-rideaux, toitures, planchers bas, fenetres et portes exterieures lus dans la maquette.
    /// U = valeur saisie par l'utilisateur pour le type, sinon U du type dans Revit ; sinon « Sans U » (jamais zero).
    /// Energie annuelle = H × degres-jours × 24 / 1000 (kWh), seulement si les degres-jours du site sont saisis.
    /// Ponts thermiques, renouvellement d'air et apports ne sont pas comptes.
    /// </summary>
    public static class HeatLoss
    {
        public const string FromUser = "saisi";
        public const string FromRevit = "Revit";
        public const string FromLayers = "couches";
        /// <summary>Capacite thermique volumique de l'air (Wh/m³.K).</summary>
        public const decimal AirCapacity = 0.34m;
        public static readonly string[] Orientations = { "Nord", "Nord-Est", "Est", "Sud-Est", "Sud", "Sud-Ouest", "Ouest", "Nord-Ouest" };

        /// <summary>
        /// 0.246.0 : classes d'inertie et capacite thermique interne Cm en J/K par m² de surface de plancher
        /// (valeurs normalisees EN ISO 13790:2008, tableau 12).
        /// </summary>
        public static readonly (string Name, decimal Cm)[] InertiaClasses =
        {
            ("Très légère", 80000m), ("Légère", 110000m), ("Moyenne", 165000m), ("Lourde", 260000m), ("Très lourde", 370000m)
        };

        public static decimal? InertiaCmOf(string name)
        {
            if (string.IsNullOrWhiteSpace(name)) return null;
            string n = name.Trim();
            foreach (var c in InertiaClasses) if (string.Equals(c.Name, n, StringComparison.CurrentCultureIgnoreCase)) return c.Cm;
            string plain = Plain(n);
            foreach (var c in InertiaClasses) if (Plain(c.Name) == plain) return c.Cm;
            return null;
        }

        private static string Plain(string s) => new string(s.Normalize(System.Text.NormalizationForm.FormD)
            .Where(ch => System.Globalization.CharUnicodeInfo.GetUnicodeCategory(ch) != System.Globalization.UnicodeCategory.NonSpacingMark).ToArray())
            .ToLowerInvariant().Replace("-", " ").Trim();

        /// <summary>Taux d'utilisation des apports (EN ISO 13790 eq. 33-34) pour un rapport apports/pertes γ et un parametre a.</summary>
        public static decimal UtilizationFactor(double gamma, double a)
        {
            if (gamma <= 0) return 1m;
            double eta = Math.Abs(gamma - 1.0) < 1e-9 ? a / (a + 1.0) : (1.0 - Math.Pow(gamma, a)) / (1.0 - Math.Pow(gamma, a + 1.0));
            return Math.Round((decimal)Math.Max(0.0, Math.Min(1.0, eta)), 3);
        }

        public static string OrientationOf(double azimuthDeg)
        {
            double a = ((azimuthDeg % 360) + 360) % 360;
            return Orientations[(int)Math.Floor((a + 22.5) / 45.0) % 8];
        }

        public static string JunctionLabel(JunctionKind k)
        {
            switch (k)
            {
                case JunctionKind.Openings: return "Tour des fenêtres et portes";
                case JunctionKind.GroundFloor: return "Plancher bas / murs extérieurs";
                case JunctionKind.IntermediateFloor: return "Planchers intermédiaires / murs extérieurs";
                default: return "Toiture / murs extérieurs";
            }
        }

        public static bool TryParseJunction(string label, out JunctionKind kind)
        {
            foreach (JunctionKind k in Enum.GetValues(typeof(JunctionKind)))
                if (string.Equals(JunctionLabel(k), (label ?? string.Empty).Trim(), StringComparison.OrdinalIgnoreCase)) { kind = k; return true; }
            kind = JunctionKind.Openings;
            return false;
        }

        /// <summary>
        /// U d'une paroi composee : 1 / (Rsi + Σ e/λ + Rse), EN ISO 6946. λ : saisi, sinon Revit, sinon normalise.
        /// Lame d'air : 0,18 m².K/W. null si un λ manque (le detail dit lequel).
        /// </summary>
        public static decimal? LayersU(EnvelopeItem item, IReadOnlyDictionary<string, MaterialLambda> lambdas, out string detail, out bool verified)
        {
            verified = false;
            var layers = (item?.Layers ?? new List<EnvelopeLayer>()).Where(l => l.ThicknessM > 0.0001).ToList();
            if (layers.Count == 0) { detail = "pas de couches dans le type Revit"; return null; }
            var (rsi, rse) = ThermalLambdas.Surface(item.Kind);
            decimal r = rsi + rse;
            bool allVerified = true;
            var parts = new List<string> { "Rsi " + ThermalLambdas.Fmt(rsi) };
            var missing = new List<string>();
            foreach (EnvelopeLayer l in layers)
            {
                decimal e = Math.Round((decimal)l.ThicknessM, 4);
                if (ThermalLambdas.IsAirGap(l.Material))
                {
                    r += ThermalLambdas.AirGapR;
                    parts.Add("air " + ThermalLambdas.Fmt(ThermalLambdas.AirGapR));
                    allVerified = false;
                    continue;
                }
                MaterialLambda m = null;
                lambdas?.TryGetValue((l.Material ?? string.Empty).Trim(), out m);
                if (m == null)
                {
                    var d = ThermalLambdas.Default(l.Material);
                    m = new MaterialLambda { Name = l.Material, LambdaRevit = l.LambdaRevit, LambdaDefault = d?.Lambda };
                }
                decimal? lambda = ThermalLambdas.Pick(m, out string origin, out bool v);
                if (!lambda.HasValue) { missing.Add(string.IsNullOrWhiteSpace(l.Material) ? "(couche sans matériau)" : l.Material); continue; }
                if (!v) allVerified = false;
                r += e / lambda.Value;
                parts.Add(ThermalLambdas.Fmt(e * 100m, "0.#") + " cm / " + ThermalLambdas.Fmt(lambda.Value) + " (" + origin + ")");
            }
            parts.Add("Rse " + ThermalLambdas.Fmt(rse));
            if (missing.Count > 0) { detail = "λ manquant : " + string.Join(", ", missing.Distinct()); return null; }
            verified = allVerified;
            detail = string.Join(" + ", parts) + " → R " + ThermalLambdas.Fmt(Math.Round(r, 3)) + " m².K/W";
            return Math.Round(1m / r, 3);
        }
        private static readonly CultureInfo Fr = CultureInfo.GetCultureInfo("fr-FR");

        public static string KindLabel(EnvelopeKind k)
        {
            switch (k)
            {
                case EnvelopeKind.Wall: return "Murs extérieurs";
                case EnvelopeKind.CurtainWall: return "Murs-rideaux";
                case EnvelopeKind.Roof: return "Toitures";
                case EnvelopeKind.Floor: return "Planchers bas";
                case EnvelopeKind.Window: return "Fenêtres";
                default: return "Portes extérieures";
            }
        }

        public static bool TryParseKind(string label, out EnvelopeKind kind)
        {
            foreach (EnvelopeKind k in Enum.GetValues(typeof(EnvelopeKind)))
            {
                if (string.Equals(KindLabel(k), (label ?? string.Empty).Trim(), StringComparison.OrdinalIgnoreCase)) { kind = k; return true; }
            }
            kind = EnvelopeKind.Wall;
            return false;
        }

        public static string TypeKey(EnvelopeKind kind, string typeName) => KindLabel(kind) + " | " + (typeName ?? string.Empty).Trim();

        /// <summary>Une ligne par type de paroi du modele, avec la valeur deja saisie si elle existe.</summary>
        public static List<UValue> Types(IEnumerable<EnvelopeItem> items, IEnumerable<UValue> existing) => Types(items, existing, null);

        public static List<UValue> Types(IEnumerable<EnvelopeItem> items, IEnumerable<UValue> existing, IReadOnlyDictionary<string, MaterialLambda> lambdas)
        {
            var saved = (existing ?? new UValue[0]).Where(u => !string.IsNullOrWhiteSpace(u.Key))
                .GroupBy(u => u.Key, StringComparer.OrdinalIgnoreCase).ToDictionary(g => g.Key, g => g.First(), StringComparer.OrdinalIgnoreCase);
            var result = new List<UValue>();
            foreach (var g in (items ?? new EnvelopeItem[0]).GroupBy(i => i.Key, StringComparer.OrdinalIgnoreCase)
                         .OrderBy(g => (int)g.First().Kind).ThenBy(g => g.First().TypeName, StringComparer.CurrentCultureIgnoreCase))
            {
                EnvelopeItem first = g.First();
                saved.TryGetValue(g.Key, out UValue old);
                result.Add(new UValue
                {
                    Key = g.Key, Kind = first.Kind, TypeName = first.TypeName,
                    URevit = g.Select(i => i.URevit).FirstOrDefault(u => u.HasValue),
                    UUser = old?.UUser, Source = old?.Source ?? string.Empty, Verified = old?.Verified ?? false,
                    AreaM2 = Math.Round(g.Sum(i => i.AreaM2), 2),
                    ULayers = lambdas == null ? (decimal?)null : LayersU(first, lambdas, out _, out _),
                    GRevit = g.Select(i => i.GRevit).FirstOrDefault(x => x.HasValue), GUser = old?.GUser
                });
            }
            // Les types qui ne sont plus dans le modele gardent leur valeur (autre projet).
            foreach (UValue old in saved.Values.Where(o => result.All(r => !string.Equals(r.Key, o.Key, StringComparison.OrdinalIgnoreCase))))
            {
                result.Add(new UValue { Key = old.Key, Kind = old.Kind, TypeName = old.TypeName, URevit = old.URevit, UUser = old.UUser, Source = old.Source, Verified = old.Verified, GUser = old.GUser });
            }
            return result;
        }

        public static HeatLossResult Build(IEnumerable<EnvelopeItem> items, IEnumerable<UValue> userValues, ClimateInput climate, double? floorAreaM2 = null)
        {
            var model = new EnvelopeModel();
            model.Items.AddRange(items ?? new EnvelopeItem[0]);
            return Build(model, userValues, null, null, climate, floorAreaM2);
        }

        /// <summary>0.245.0 : bilan complet (transmission par couches, ponts thermiques, air, soleil).</summary>
        public static HeatLossResult Build(EnvelopeModel model, IEnumerable<UValue> userValues, IEnumerable<MaterialLambda> lambdaValues,
            IEnumerable<JunctionPsi> psis, ClimateInput climate, double? floorAreaM2 = null)
        {
            model = model ?? new EnvelopeModel();
            IEnumerable<EnvelopeItem> items = model.Items;
            var lambdas = (lambdaValues ?? new MaterialLambda[0]).Where(m => !string.IsNullOrWhiteSpace(m.Name))
                .GroupBy(m => m.Name.Trim(), StringComparer.OrdinalIgnoreCase).ToDictionary(g => g.Key, g => g.First(), StringComparer.OrdinalIgnoreCase);
            var result = new HeatLossResult { Climate = climate ?? new ClimateInput(), FloorAreaM2 = floorAreaM2 };
            var user = (userValues ?? new UValue[0]).Where(u => u.UUser.HasValue && u.UUser.Value > 0m && !string.IsNullOrWhiteSpace(u.Key))
                .GroupBy(u => u.Key, StringComparer.OrdinalIgnoreCase).ToDictionary(g => g.Key, g => g.First(), StringComparer.OrdinalIgnoreCase);
            foreach (EnvelopeItem item in items ?? new EnvelopeItem[0])
            {
                if (item == null || item.AreaM2 <= 0.0001) continue;
                var line = new HeatLossLine { Item = item, AreaM2 = Math.Round((decimal)item.AreaM2, 2) };
                if (user.TryGetValue(item.Key, out UValue u)) { line.U = u.UUser; line.UOrigin = FromUser; line.Verified = u.Verified; line.UDetail = "U saisi"; }
                else if (item.URevit.HasValue && item.URevit.Value > 0m) { line.U = item.URevit; line.UOrigin = FromRevit; line.UDetail = "propriétés thermiques du type Revit"; }
                else
                {
                    decimal? lu = LayersU(item, lambdas, out string detail, out bool verified);
                    line.UDetail = detail;
                    if (lu.HasValue) { line.U = lu; line.UOrigin = FromLayers; line.Verified = verified; }
                }
                if (line.U.HasValue) line.WPerK = Math.Round(line.U.Value * line.AreaM2, 2);
                result.Lines.Add(line);
            }
            result.TransmissionWPerK = result.Lines.Sum(l => l.WPerK ?? 0m);

            // Ponts thermiques : longueur de la maquette × ψ saisi (aucun ψ de depart).
            var psi = (psis ?? new JunctionPsi[0]).GroupBy(p => p.Kind).ToDictionary(g => g.Key, g => g.First());
            foreach (var g in model.Junctions.GroupBy(j => j.Kind).OrderBy(g => (int)g.Key))
            {
                var jl = new JunctionLine { Kind = g.Key, LengthM = Math.Round((decimal)g.Sum(j => j.LengthM), 1), Source = string.Join(" ; ", g.Select(j => j.Source).Distinct()) };
                if (psi.TryGetValue(g.Key, out JunctionPsi p) && p.PsiUser.HasValue && p.PsiUser.Value >= 0m)
                {
                    jl.Psi = p.PsiUser; jl.Verified = p.Verified;
                    jl.WPerK = Math.Round(jl.LengthM * p.PsiUser.Value, 2);
                }
                result.Junctions.Add(jl);
            }
            result.BridgesWPerK = result.Junctions.Sum(j => j.WPerK ?? 0m);

            // Renouvellement d'air : 0,34 × n × V.
            result.VolumeM3 = model.VolumeM3;
            result.VolumeSource = model.VolumeSource ?? string.Empty;
            if (result.Climate.AirChangesPerHour > 0m && model.VolumeM3 > 0)
                result.AirWPerK = Math.Round(AirCapacity * result.Climate.AirChangesPerHour.Value * (decimal)model.VolumeM3.Value, 2);

            result.TotalWPerK = result.TransmissionWPerK + result.BridgesWPerK + (result.AirWPerK ?? 0m);

            // Apports solaires des fenetres : A × g × Fs × ensoleillement de l'orientation.
            var userG = (userValues ?? new UValue[0]).Where(v => v.GUser.HasValue && !string.IsNullOrWhiteSpace(v.Key))
                .GroupBy(v => v.Key, StringComparer.OrdinalIgnoreCase).ToDictionary(g => g.Key, g => g.First().GUser, StringComparer.OrdinalIgnoreCase);
            decimal fs = result.Climate.ShadingFactor.HasValue ? Math.Max(0m, Math.Min(1m, result.Climate.ShadingFactor.Value)) : 1m;
            foreach (EnvelopeItem w in model.Items.Where(i => i.Kind == EnvelopeKind.Window && i.AreaM2 > 0))
            {
                var sl = new SolarLine { Item = w, AreaM2 = Math.Round((decimal)w.AreaM2, 2), Orientation = w.AzimuthDeg.HasValue ? OrientationOf(w.AzimuthDeg.Value) : string.Empty };
                if (userG.TryGetValue(w.Key, out decimal? gu) && gu > 0m) { sl.G = gu; sl.GOrigin = FromUser; }
                else if (w.GRevit > 0m) { sl.G = w.GRevit; sl.GOrigin = FromRevit; }
                if (sl.Orientation.Length > 0 && result.Climate.Irradiation.TryGetValue(sl.Orientation, out decimal? irr) && irr >= 0m) sl.Irradiation = irr;
                if (!sl.G.HasValue) sl.Missing = "facteur solaire g";
                else if (sl.Orientation.Length == 0) sl.Missing = "orientation";
                else if (!sl.Irradiation.HasValue) sl.Missing = "ensoleillement « " + sl.Orientation + " »";
                else sl.KWh = Math.Round(sl.AreaM2 * sl.G.Value * fs * sl.Irradiation.Value, 1);
                result.Solar.Add(sl);
            }
            result.CountedAreaM2 = result.Lines.Where(l => l.WPerK.HasValue).Sum(l => l.AreaM2);
            result.NoUAreaM2 = result.Lines.Where(l => !l.WPerK.HasValue).Sum(l => l.AreaM2);
            result.UnverifiedWPerK = result.Lines.Where(l => l.WPerK.HasValue && !l.Verified).Sum(l => l.WPerK.Value);
            result.ByKind.AddRange(Group(result, l => KindLabel(l.Item.Kind), l => (int)l.Item.Kind));
            result.ByLevel.AddRange(Group(result, l => string.IsNullOrWhiteSpace(l.Item.Level) ? CarbonBalance.NoLevel : l.Item.Level, null));
            result.ByType.AddRange(Group(result, l => l.Item.Key, null));
            return result;
        }

        private static IEnumerable<HeatLossGroup> Group(HeatLossResult r, Func<HeatLossLine, string> key, Func<HeatLossLine, int> order)
        {
            var groups = new List<(HeatLossGroup Group, int Order)>();
            foreach (var g in r.Lines.GroupBy(key))
            {
                decimal counted = g.Where(l => l.WPerK.HasValue).Sum(l => l.AreaM2);
                decimal w = g.Sum(l => l.WPerK ?? 0m);
                groups.Add((new HeatLossGroup
                {
                    Key = g.Key, Label = g.Key,
                    AreaM2 = g.Sum(l => l.AreaM2),
                    WPerK = w,
                    Elements = g.Select(l => l.Item.ElementId).Distinct().Count(),
                    NoU = g.Count(l => l.State == HeatLossState.NoU),
                    MeanU = counted > 0m ? Math.Round(w / counted, 2) : (decimal?)null,
                    Share = r.TransmissionWPerK > 0m ? w / r.TransmissionWPerK : 0m
                }, order != null ? g.Min(order) : 0));
            }
            return order != null
                ? groups.OrderBy(g => g.Order).Select(g => g.Group)
                : groups.Select(g => g.Group).OrderByDescending(g => g.WPerK).ThenBy(g => g.Label, StringComparer.CurrentCultureIgnoreCase);
        }

        /// <summary>
        /// Meme forme que le bilan carbone, pour reutiliser la vue 3D coloree et sa legende : « Kg » = W/K,
        /// lots = types de paroi, niveaux = niveaux, elements sans U = « sans valeur ».
        /// </summary>
        public static CarbonResult AsBalance(HeatLossResult r)
        {
            var c = new CarbonResult { TotalKg = r.TransmissionWPerK, FloorAreaM2 = r.FloorAreaM2 };
            foreach (HeatLossGroup g in r.ByKind) c.ByLot.Add(new CarbonGroup { Key = g.Key, Label = g.Label, Kg = g.WPerK, Share = g.Share });
            foreach (HeatLossGroup g in r.ByLevel) c.ByLevel.Add(new CarbonGroup { Key = g.Key, Label = g.Label, Kg = g.WPerK, Share = g.Share });
            foreach (HeatLossGroup g in r.ByType) c.ByFactor.Add(new CarbonGroup { Key = g.Key, Label = g.Label, Kg = g.WPerK, Share = g.Share });
            foreach (HeatLossLine l in r.Lines)
            {
                var e = new ElementRef(l.Item.ElementId);
                if (l.WPerK.HasValue) c.PerElement[e] = (c.PerElement.TryGetValue(e, out decimal v) ? v : 0m) + l.WPerK.Value;
                else c.NoFactorElements.Add(e);
            }
            foreach (ElementRef e in c.NoFactorElements) c.PerElement.Remove(e);
            return c;
        }

        public static string Number(decimal v, string format = "#,##0") => v.ToString(format, Fr);
    }
}

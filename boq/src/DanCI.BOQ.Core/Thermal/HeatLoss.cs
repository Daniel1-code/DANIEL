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
        public HeatLossState State => WPerK.HasValue ? HeatLossState.Counted : HeatLossState.NoU;
        public string StateText => State == HeatLossState.NoU ? "Sans U" : UOrigin == HeatLoss.FromUser ? (Verified ? "U saisi, vérifié" : "U saisi, à vérifier") : "U de Revit, à vérifier";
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
        /// <summary>Coefficient de deperdition par transmission H = Σ U × A (W/K), parois avec U seulement.</summary>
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
        public decimal? MeanU => CountedAreaM2 > 0m ? Math.Round(TotalWPerK / CountedAreaM2, 2) : (decimal?)null;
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
        public static List<UValue> Types(IEnumerable<EnvelopeItem> items, IEnumerable<UValue> existing)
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
                    AreaM2 = Math.Round(g.Sum(i => i.AreaM2), 2)
                });
            }
            // Les types qui ne sont plus dans le modele gardent leur valeur (autre projet).
            foreach (UValue old in saved.Values.Where(o => result.All(r => !string.Equals(r.Key, o.Key, StringComparison.OrdinalIgnoreCase))))
            {
                result.Add(new UValue { Key = old.Key, Kind = old.Kind, TypeName = old.TypeName, URevit = old.URevit, UUser = old.UUser, Source = old.Source, Verified = old.Verified });
            }
            return result;
        }

        public static HeatLossResult Build(IEnumerable<EnvelopeItem> items, IEnumerable<UValue> userValues, ClimateInput climate, double? floorAreaM2 = null)
        {
            var result = new HeatLossResult { Climate = climate ?? new ClimateInput(), FloorAreaM2 = floorAreaM2 };
            var user = (userValues ?? new UValue[0]).Where(u => u.UUser.HasValue && u.UUser.Value > 0m && !string.IsNullOrWhiteSpace(u.Key))
                .GroupBy(u => u.Key, StringComparer.OrdinalIgnoreCase).ToDictionary(g => g.Key, g => g.First(), StringComparer.OrdinalIgnoreCase);
            foreach (EnvelopeItem item in items ?? new EnvelopeItem[0])
            {
                if (item == null || item.AreaM2 <= 0.0001) continue;
                var line = new HeatLossLine { Item = item, AreaM2 = Math.Round((decimal)item.AreaM2, 2) };
                if (user.TryGetValue(item.Key, out UValue u)) { line.U = u.UUser; line.UOrigin = FromUser; line.Verified = u.Verified; }
                else if (item.URevit.HasValue && item.URevit.Value > 0m) { line.U = item.URevit; line.UOrigin = FromRevit; }
                if (line.U.HasValue) line.WPerK = Math.Round(line.U.Value * line.AreaM2, 2);
                result.Lines.Add(line);
            }
            result.TotalWPerK = result.Lines.Sum(l => l.WPerK ?? 0m);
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
                    Share = r.TotalWPerK > 0m ? w / r.TotalWPerK : 0m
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
            var c = new CarbonResult { TotalKg = r.TotalWPerK, FloorAreaM2 = r.FloorAreaM2 };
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

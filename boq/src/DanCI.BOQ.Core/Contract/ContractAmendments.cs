using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using DanCI.BOQ.Core.Configuration;
using DanCI.BOQ.Core.Model;
using DanCI.BOQ.Core.Revisions;

namespace DanCI.BOQ.Core.Contract
{
    /// <summary>Un element de la maquette tel qu'il etait au marche signe (une ligne du BOQ par element).</summary>
    public sealed class ContractElement
    {
        [JsonPropertyName("uid")] public string UniqueId { get; set; }
        [JsonPropertyName("id")] public long ElementId { get; set; }
        [JsonPropertyName("categorie")] public string Category { get; set; }
        [JsonPropertyName("type")] public string TypeName { get; set; }
        [JsonPropertyName("niveau")] public string Level { get; set; }
        [JsonPropertyName("ligne")] public string LineCode { get; set; }
        [JsonPropertyName("unite")] public string Unit { get; set; }
        [JsonPropertyName("valeur")] public double Value { get; set; }

        /// <summary>Cle de rapprochement : meme element (identifiant unique Revit) et meme article.</summary>
        [JsonIgnore]
        public string Key => (string.IsNullOrEmpty(UniqueId) ? "#" + ElementId.ToString(CultureInfo.InvariantCulture) : UniqueId) + "|" + (LineCode ?? string.Empty);

        /// <summary>Elements de chaque ligne du BOQ (lignes manuelles et forfaits : aucun element).</summary>
        public static List<ContractElement> From(BoqResult boq)
        {
            var list = new List<ContractElement>();
            if (boq == null) return list;
            foreach (BoqLine line in boq.AllLines)
            {
                foreach (LineContribution c in line.Contributions)
                {
                    ElementQuantity e = c.Element;
                    if (e == null) continue;
                    list.Add(new ContractElement
                    {
                        UniqueId = e.UniqueId, ElementId = e.ElementId, Category = e.CategoryLabel ?? e.Category, TypeName = e.TypeName,
                        Level = e.Level, LineCode = line.Code, Unit = e.Unit.Symbol(), Value = e.Value
                    });
                }
            }
            return list;
        }
    }

    /// <summary>
    /// MARCHE DE REFERENCE (0.132.0) : le devis et le metre figes le jour de la signature. Les avenants
    /// se calculent toujours par rapport a lui, aux prix unitaires du marche. Fichier
    /// « &lt;projet&gt;_DanCI_marche.json » a cote du fichier projet ; la maquette n'est jamais modifiee.
    /// </summary>
    public sealed class ContractBaseline
    {
        [JsonPropertyName("schemaVersion")] public int SchemaVersion { get; set; } = 1;
        [JsonPropertyName("libelle")] public string Label { get; set; }
        [JsonPropertyName("date")] public DateTime Date { get; set; }
        [JsonPropertyName("perimetre")] public string Scope { get; set; }
        [JsonPropertyName("note")] public string Note { get; set; }
        [JsonPropertyName("devis")] public BoqSnapshot Snapshot { get; set; }
        [JsonPropertyName("elements")] public List<ContractElement> Elements { get; set; } = new List<ContractElement>();

        public static ContractBaseline From(BoqResult boq, ProjectInfo project, string fingerprint, string scope, string label, DateTime date) => new ContractBaseline
        {
            Label = string.IsNullOrWhiteSpace(label) ? "Marché signé" : label.Trim(),
            Date = date,
            Scope = scope,
            Snapshot = BoqSnapshot.From(boq, project, fingerprint, date),
            Elements = ContractElement.From(boq)
        };
    }

    public static class ContractBaselineStore
    {
        public const string Suffix = "_DanCI_marche.json";

        public static string PathFor(string projectFilePath)
        {
            string stem = Path.GetFileName(projectFilePath ?? "projet");
            if (stem.EndsWith(ProjectFile.Extension, StringComparison.OrdinalIgnoreCase)) stem = stem.Substring(0, stem.Length - ProjectFile.Extension.Length);
            return Path.Combine(Path.GetDirectoryName(projectFilePath ?? string.Empty) ?? string.Empty, stem + Suffix);
        }

        /// <summary>Fichier absent : null. Fichier illisible : null et un message dans <paramref name="issues"/>.</summary>
        public static ContractBaseline Load(string path, List<BoqIssue> issues)
        {
            if (string.IsNullOrEmpty(path) || !File.Exists(path)) return null;
            ContractBaseline b = ConfigurationLoader.ReadText<ContractBaseline>(File.ReadAllText(path), Path.GetFileName(path), issues);
            if (b?.Snapshot == null) return null;
            if (b.Elements == null) b.Elements = new List<ContractElement>();
            if (b.Snapshot.Lines == null) b.Snapshot.Lines = new List<SnapshotLine>();
            if (b.Snapshot.Lots == null) b.Snapshot.Lots = new List<SnapshotLot>();
            return b;
        }

        /// <summary>Ecriture sure : fichier temporaire puis remplacement (jamais de fichier a moitie ecrit).</summary>
        public static void Save(string path, ContractBaseline baseline)
        {
            if (baseline == null) throw new ArgumentNullException(nameof(baseline));
            Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(path)));
            string temp = path + ".tmp";
            File.WriteAllText(temp, JsonSerializer.Serialize(baseline, BoqJson.Options), new UTF8Encoding(false));
            if (File.Exists(path)) File.Replace(temp, path, null);
            else File.Move(temp, path);
        }
    }

    /// <summary>Ecart d'un article entre le marche et la maquette actuelle, valorise aux PU du marche.</summary>
    public sealed class AmendmentLine
    {
        public string Code { get; set; }
        public string Lot { get; set; }
        public string Designation { get; set; }
        public string Unit { get; set; }
        public ChangeKind Kind { get; set; }
        public decimal? ContractQuantity { get; set; }
        public decimal? CurrentQuantity { get; set; }
        public decimal DeltaQuantity => (CurrentQuantity ?? 0m) - (ContractQuantity ?? 0m);
        /// <summary>PU du marche (null : article absent du marche ou sans prix au marche).</summary>
        public decimal? ContractUnitPrice { get; set; }
        /// <summary>PU du devis actuel : indication seulement, jamais utilise pour chiffrer l'avenant.</summary>
        public decimal? CurrentUnitPrice { get; set; }
        /// <summary>Prix nouveau convenu (0.133.0), saisi par l'utilisateur pour un article sans PU au marche.</summary>
        public decimal? AgreedUnitPrice { get; set; }
        /// <summary>Prix servant au chiffrage : PU du marche, sinon prix nouveau convenu.</summary>
        public decimal? EffectiveUnitPrice => ContractUnitPrice ?? AgreedUnitPrice;
        public bool UsesAgreedPrice => !ContractUnitPrice.HasValue && AgreedUnitPrice.HasValue;
        /// <summary>Ecart valorise = ecart de quantite × PU du marche (ou prix nouveau convenu) ; null si un prix doit etre saisi.</summary>
        public decimal? Amount => EffectiveUnitPrice.HasValue ? Math.Round(DeltaQuantity * EffectiveUnitPrice.Value, 2, MidpointRounding.AwayFromZero) : (decimal?)null;
        /// <summary>Vrai : la quantite change mais il n'y a ni PU au marche ni prix nouveau convenu.</summary>
        public bool NeedsPrice => DeltaQuantity != 0m && !EffectiveUnitPrice.HasValue;

        public string Cause =>
            Kind == ChangeKind.Added ? "Article nouveau (absent du marché)" :
            Kind == ChangeKind.Removed ? "Article supprimé" :
            DeltaQuantity > 0m ? "Quantité en plus" : DeltaQuantity < 0m ? "Quantité en moins" : "—";
    }

    public sealed class AmendmentLot
    {
        public string Code { get; set; }
        public string Designation { get; set; }
        public decimal PricedAmount { get; set; }
        public int ChangedLines { get; set; }
        public int LinesToPrice { get; set; }
    }

    /// <summary>Un element ajoute, supprime ou modifie depuis le marche (pour un article donne).</summary>
    public sealed class AmendmentElement
    {
        public ChangeKind Kind { get; set; }
        public string UniqueId { get; set; }
        public long ElementId { get; set; }
        public string Category { get; set; }
        public string TypeName { get; set; }
        public string Level { get; set; }
        public string LineCode { get; set; }
        public string Unit { get; set; }
        public double? ContractValue { get; set; }
        public double? CurrentValue { get; set; }
        public double Delta => (CurrentValue ?? 0d) - (ContractValue ?? 0d);
    }

    /// <summary>Changements d'un niveau (nombre d'elements ajoutes, supprimes, modifies).</summary>
    public sealed class AmendmentLevel
    {
        public string Level { get; set; }
        public int Added { get; set; }
        public int Removed { get; set; }
        public int Modified { get; set; }
        public int Total => Added + Removed + Modified;
    }

    public sealed class AmendmentComparison
    {
        public ContractBaseline Baseline { get; set; }
        public BoqSnapshot Current { get; set; }
        public List<AmendmentLine> Lines { get; } = new List<AmendmentLine>();
        public List<AmendmentLot> Lots { get; } = new List<AmendmentLot>();
        public List<AmendmentElement> Elements { get; } = new List<AmendmentElement>();
        public List<AmendmentLevel> Levels { get; } = new List<AmendmentLevel>();

        public IEnumerable<AmendmentLine> Changed => Lines.Where(l => l.DeltaQuantity != 0m);
        /// <summary>Somme des ecarts chiffres aux PU du marche (travaux HT, avant majorations du devis).</summary>
        public decimal PricedDelta => Changed.Sum(l => l.Amount ?? 0m);
        public decimal PricedIncrease => Changed.Where(l => (l.Amount ?? 0m) > 0m).Sum(l => l.Amount.Value);
        public decimal PricedDecrease => Changed.Where(l => (l.Amount ?? 0m) < 0m).Sum(l => l.Amount.Value);
        public int LinesToPrice => Changed.Count(l => l.NeedsPrice);
        /// <summary>Articles dont seul le PU du devis a change (quantite identique) : hors avenant, prix du marche bloques.</summary>
        public int PriceOnlyChanges => Lines.Count(l => l.DeltaQuantity == 0m && l.ContractUnitPrice.HasValue && l.CurrentUnitPrice.HasValue && l.ContractUnitPrice != l.CurrentUnitPrice);
        public bool SameCurrency => string.Equals(Baseline.Snapshot.Currency, Current.Currency, StringComparison.Ordinal);
        public bool SameModel => string.Equals(Baseline.Snapshot.Fingerprint, Current.Fingerprint, StringComparison.Ordinal);
        public bool HasChanges => Changed.Any();
        /// <summary>Le perimetre d'analyse differe de celui du marche (vue, selection...) : comparaison a lire avec prudence.</summary>
        public bool ScopeDiffers { get; set; }
    }

    /// <summary>
    /// Compare la maquette actuelle au marche de reference. Chiffrage : ecart de quantite × PU DU MARCHE.
    /// Aucun prix n'est invente : article nouveau ou sans prix au marche = « prix à saisir ».
    /// </summary>
    public static class AmendmentComparer
    {
        /// <summary>Precision de rapprochement des valeurs d'elements (unites du metre).</summary>
        public const double ElementTolerance = 0.0005;

        public static AmendmentComparison Compare(ContractBaseline baseline, BoqSnapshot current, IEnumerable<ContractElement> currentElements, string currentScope = null,
            IReadOnlyDictionary<string, decimal> agreedPrices = null)
        {
            if (baseline?.Snapshot == null) throw new ArgumentNullException(nameof(baseline));
            if (current == null) throw new ArgumentNullException(nameof(current));
            var result = new AmendmentComparison
            {
                Baseline = baseline,
                Current = current,
                ScopeDiffers = currentScope != null && baseline.Scope != null && !string.Equals(currentScope, baseline.Scope, StringComparison.Ordinal)
            };

            // ---- Articles
            var a = (baseline.Snapshot.Lines ?? new List<SnapshotLine>()).Where(l => l?.Code != null).GroupBy(l => l.Code).ToDictionary(g => g.Key, g => g.First(), StringComparer.Ordinal);
            var b = (current.Lines ?? new List<SnapshotLine>()).Where(l => l?.Code != null).GroupBy(l => l.Code).ToDictionary(g => g.Key, g => g.First(), StringComparer.Ordinal);
            foreach (string code in a.Keys.Union(b.Keys).OrderBy(c => c, StringComparer.Ordinal))
            {
                a.TryGetValue(code, out SnapshotLine la);
                b.TryGetValue(code, out SnapshotLine lb);
                SnapshotLine any = lb ?? la;
                result.Lines.Add(new AmendmentLine
                {
                    Code = code, Lot = any.Lot, Designation = any.Designation, Unit = any.Unit,
                    Kind = la == null ? ChangeKind.Added : lb == null ? ChangeKind.Removed : la.Quantity != lb.Quantity ? ChangeKind.Modified : ChangeKind.Unchanged,
                    ContractQuantity = la?.Quantity, CurrentQuantity = lb?.Quantity,
                    ContractUnitPrice = la?.UnitPrice, CurrentUnitPrice = lb?.UnitPrice,
                    AgreedUnitPrice = agreedPrices != null && agreedPrices.TryGetValue(code, out decimal agreed) ? agreed : (decimal?)null
                });
            }

            // ---- Lots (ordre du marche, puis lots nouveaux)
            var lotNames = new Dictionary<string, string>(StringComparer.Ordinal);
            var lotOrder = new List<string>();
            foreach (SnapshotLot l in (baseline.Snapshot.Lots ?? new List<SnapshotLot>()).Concat(current.Lots ?? new List<SnapshotLot>()))
            {
                if (l?.Code == null || lotNames.ContainsKey(l.Code)) continue;
                lotNames[l.Code] = l.Designation;
                lotOrder.Add(l.Code);
            }
            foreach (string lot in result.Lines.Select(l => l.Lot ?? string.Empty).Distinct().Where(c => !lotNames.ContainsKey(c)))
            {
                lotNames[lot] = lot;
                lotOrder.Add(lot);
            }
            foreach (string lot in lotOrder)
            {
                List<AmendmentLine> lines = result.Changed.Where(l => string.Equals(l.Lot ?? string.Empty, lot, StringComparison.Ordinal)).ToList();
                if (lines.Count == 0) continue;
                result.Lots.Add(new AmendmentLot
                {
                    Code = lot, Designation = lotNames[lot], PricedAmount = lines.Sum(l => l.Amount ?? 0m),
                    ChangedLines = lines.Count, LinesToPrice = lines.Count(l => l.NeedsPrice)
                });
            }

            // ---- Elements
            Dictionary<string, ContractElement> ea = Merge(baseline.Elements);
            Dictionary<string, ContractElement> eb = Merge(currentElements);
            foreach (string key in ea.Keys.Union(eb.Keys).OrderBy(k => k, StringComparer.Ordinal))
            {
                ea.TryGetValue(key, out ContractElement x);
                eb.TryGetValue(key, out ContractElement y);
                ChangeKind kind = x == null ? ChangeKind.Added : y == null ? ChangeKind.Removed :
                    Math.Abs(x.Value - y.Value) > ElementTolerance ? ChangeKind.Modified : ChangeKind.Unchanged;
                if (kind == ChangeKind.Unchanged) continue;
                ContractElement any = y ?? x;
                result.Elements.Add(new AmendmentElement
                {
                    Kind = kind, UniqueId = any.UniqueId, ElementId = any.ElementId, Category = any.Category, TypeName = any.TypeName,
                    Level = string.IsNullOrWhiteSpace(any.Level) ? null : any.Level, LineCode = any.LineCode, Unit = any.Unit,
                    ContractValue = x?.Value, CurrentValue = y?.Value
                });
            }
            foreach (var g in result.Elements.GroupBy(e => e.Level ?? "(sans niveau)").OrderBy(g => g.Key, StringComparer.CurrentCulture))
            {
                result.Levels.Add(new AmendmentLevel
                {
                    Level = g.Key,
                    Added = g.Count(e => e.Kind == ChangeKind.Added),
                    Removed = g.Count(e => e.Kind == ChangeKind.Removed),
                    Modified = g.Count(e => e.Kind == ChangeKind.Modified)
                });
            }
            return result;
        }

        /// <summary>Regroupe par cle (un element peut apparaitre plusieurs fois pour un meme article : valeurs additionnees).</summary>
        private static Dictionary<string, ContractElement> Merge(IEnumerable<ContractElement> elements)
        {
            var map = new Dictionary<string, ContractElement>(StringComparer.Ordinal);
            foreach (ContractElement e in elements ?? Enumerable.Empty<ContractElement>())
            {
                if (e == null) continue;
                if (map.TryGetValue(e.Key, out ContractElement existing))
                {
                    map[e.Key] = new ContractElement
                    {
                        UniqueId = existing.UniqueId, ElementId = existing.ElementId, Category = existing.Category, TypeName = existing.TypeName,
                        Level = existing.Level, LineCode = existing.LineCode, Unit = existing.Unit, Value = existing.Value + e.Value
                    };
                }
                else
                {
                    map[e.Key] = e;
                }
            }
            return map;
        }
    }
}

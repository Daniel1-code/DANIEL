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

namespace DanCI.BOQ.Core.Contract
{
    [JsonConverter(typeof(JsonStringEnumConverter))]
    public enum AmendmentStatus
    {
        Proposed,
        Validated,
        Refused
    }

    /// <summary>Prix nouveau convenu pour un article absent du marche (ou sans PU au marche).</summary>
    public sealed class AgreedPrice
    {
        [JsonPropertyName("code")] public string Code { get; set; }
        [JsonPropertyName("pu")] public decimal UnitPrice { get; set; }
        [JsonPropertyName("date")] public DateTime Date { get; set; }
    }

    /// <summary>Une ligne d'un avenant : ecart de quantite d'un article et son prix, figes a la creation.</summary>
    public sealed class AmendmentRecordLine
    {
        [JsonPropertyName("code")] public string Code { get; set; }
        [JsonPropertyName("lot")] public string Lot { get; set; }
        [JsonPropertyName("designation")] public string Designation { get; set; }
        [JsonPropertyName("unite")] public string Unit { get; set; }
        [JsonPropertyName("ecartQuantite")] public decimal DeltaQuantity { get; set; }
        /// <summary>PU retenu : celui du marche, sinon le prix nouveau convenu ; null = a saisir.</summary>
        [JsonPropertyName("pu")] public decimal? UnitPrice { get; set; }
        /// <summary>Vrai : prix nouveau (article absent du marche ou sans PU au marche).</summary>
        [JsonPropertyName("prixNouveau")] public bool IsNewPrice { get; set; }

        [JsonIgnore]
        public decimal? Amount => UnitPrice.HasValue ? Math.Round(DeltaQuantity * UnitPrice.Value, 2, MidpointRounding.AwayFromZero) : (decimal?)null;
    }

    /// <summary>Un avenant numerote : propose, puis valide ou refuse.</summary>
    public sealed class AmendmentRecord
    {
        [JsonPropertyName("numero")] public int Number { get; set; }
        [JsonPropertyName("objet")] public string Title { get; set; }
        [JsonPropertyName("date")] public DateTime Date { get; set; }
        [JsonPropertyName("devise")] public string Currency { get; set; }
        [JsonPropertyName("statut")] public AmendmentStatus Status { get; set; } = AmendmentStatus.Proposed;
        [JsonPropertyName("decisionPar")] public string DecidedBy { get; set; }
        [JsonPropertyName("decisionDate")] public DateTime? DecisionDate { get; set; }
        [JsonPropertyName("motif")] public string Reason { get; set; }
        [JsonPropertyName("lignes")] public List<AmendmentRecordLine> Lines { get; set; } = new List<AmendmentRecordLine>();

        /// <summary>Total HT des lignes chiffrees.</summary>
        [JsonIgnore] public decimal Total => Lines.Sum(l => l.Amount ?? 0m);
        [JsonIgnore] public decimal Increase => Lines.Where(l => (l.Amount ?? 0m) > 0m).Sum(l => l.Amount.Value);
        [JsonIgnore] public decimal Decrease => Lines.Where(l => (l.Amount ?? 0m) < 0m).Sum(l => l.Amount.Value);
        [JsonIgnore] public int LinesToPrice => Lines.Count(l => !l.UnitPrice.HasValue);
        /// <summary>Toutes les lignes ont un prix : l'avenant peut etre valide.</summary>
        [JsonIgnore] public bool IsComplete => LinesToPrice == 0;

        [JsonIgnore]
        public string StatusText => Status == AmendmentStatus.Validated ? "Validé" : Status == AmendmentStatus.Refused ? "Refusé" : "Proposé";
    }

    /// <summary>
    /// Registre des avenants du projet (0.133.0) : fichier « &lt;projet&gt;_DanCI_avenants.json », a cote du
    /// fichier projet et du marche de reference. La maquette n'est jamais modifiee.
    /// </summary>
    public sealed class AmendmentRegister
    {
        [JsonPropertyName("schemaVersion")] public int SchemaVersion { get; set; } = 1;
        [JsonPropertyName("prixNouveaux")] public List<AgreedPrice> AgreedPrices { get; set; } = new List<AgreedPrice>();
        [JsonPropertyName("avenants")] public List<AmendmentRecord> Amendments { get; set; } = new List<AmendmentRecord>();

        public Dictionary<string, decimal> AgreedPriceMap() =>
            AgreedPrices.Where(p => p?.Code != null).GroupBy(p => p.Code, StringComparer.Ordinal)
                .ToDictionary(g => g.Key, g => g.OrderByDescending(p => p.Date).First().UnitPrice, StringComparer.Ordinal);

        public decimal ValidatedTotal => Amendments.Where(a => a.Status == AmendmentStatus.Validated).Sum(a => a.Total);
        public decimal ProposedTotal => Amendments.Where(a => a.Status == AmendmentStatus.Proposed).Sum(a => a.Total);
        public int NextNumber => Amendments.Count == 0 ? 1 : Amendments.Max(a => a.Number) + 1;
    }

    public static class AmendmentRegisterStore
    {
        public const string Suffix = "_DanCI_avenants.json";

        public static string PathFor(string projectFilePath)
        {
            string stem = Path.GetFileName(projectFilePath ?? "projet");
            if (stem.EndsWith(ProjectFile.Extension, StringComparison.OrdinalIgnoreCase)) stem = stem.Substring(0, stem.Length - ProjectFile.Extension.Length);
            return Path.Combine(Path.GetDirectoryName(projectFilePath ?? string.Empty) ?? string.Empty, stem + Suffix);
        }

        /// <summary>Fichier absent : registre vide. Fichier illisible : null et un message.</summary>
        public static AmendmentRegister Load(string path, List<BoqIssue> issues)
        {
            if (string.IsNullOrEmpty(path) || !File.Exists(path)) return new AmendmentRegister();
            AmendmentRegister r = ConfigurationLoader.ReadText<AmendmentRegister>(File.ReadAllText(path), Path.GetFileName(path), issues);
            if (r == null) return null;
            if (r.AgreedPrices == null) r.AgreedPrices = new List<AgreedPrice>();
            if (r.Amendments == null) r.Amendments = new List<AmendmentRecord>();
            r.Amendments.RemoveAll(a => a == null);
            foreach (AmendmentRecord a in r.Amendments)
            {
                if (a.Lines == null) a.Lines = new List<AmendmentRecordLine>();
                a.Lines.RemoveAll(l => l == null);
            }
            return r;
        }

        public static void Save(string path, AmendmentRegister register)
        {
            if (register == null) throw new ArgumentNullException(nameof(register));
            Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(path)));
            string temp = path + ".tmp";
            File.WriteAllText(temp, JsonSerializer.Serialize(register, BoqJson.Options), new UTF8Encoding(false));
            if (File.Exists(path)) File.Replace(temp, path, null);
            else File.Move(temp, path);
        }
    }

    /// <summary>Regles des avenants : ce qui reste a passer en avenant, creation, validation, refus, montant du marche.</summary>
    public static class AmendmentBook
    {
        /// <summary>
        /// Ecarts pas encore couverts par un avenant propose ou valide (un avenant refuse ne couvre rien) :
        /// ecart actuel avec le marche − somme des ecarts deja passes en avenant, article par article.
        /// </summary>
        public static List<AmendmentRecordLine> Pending(AmendmentComparison comparison, AmendmentRegister register)
        {
            if (comparison == null) throw new ArgumentNullException(nameof(comparison));
            var covered = new Dictionary<string, decimal>(StringComparer.Ordinal);
            foreach (AmendmentRecordLine l in (register?.Amendments ?? new List<AmendmentRecord>())
                         .Where(a => a.Status != AmendmentStatus.Refused).SelectMany(a => a.Lines))
            {
                covered.TryGetValue(l.Code ?? string.Empty, out decimal q);
                covered[l.Code ?? string.Empty] = q + l.DeltaQuantity;
            }
            var result = new List<AmendmentRecordLine>();
            foreach (AmendmentLine l in comparison.Lines)
            {
                covered.TryGetValue(l.Code, out decimal done);
                covered.Remove(l.Code);
                decimal rest = l.DeltaQuantity - done;
                if (rest == 0m) continue;
                result.Add(new AmendmentRecordLine
                {
                    Code = l.Code, Lot = l.Lot, Designation = l.Designation, Unit = l.Unit, DeltaQuantity = rest,
                    UnitPrice = l.EffectiveUnitPrice, IsNewPrice = !l.ContractUnitPrice.HasValue
                });
            }
            // Article passe en avenant puis disparu du marche ET de la maquette : on annule ce qui reste.
            foreach (KeyValuePair<string, decimal> kv in covered.Where(kv => kv.Value != 0m))
            {
                AmendmentRecordLine last = register.Amendments.Where(a => a.Status != AmendmentStatus.Refused).SelectMany(a => a.Lines)
                    .Last(x => string.Equals(x.Code ?? string.Empty, kv.Key, StringComparison.Ordinal));
                result.Add(new AmendmentRecordLine
                {
                    Code = last.Code, Lot = last.Lot, Designation = last.Designation, Unit = last.Unit, DeltaQuantity = -kv.Value,
                    UnitPrice = last.UnitPrice, IsNewPrice = last.IsNewPrice
                });
            }
            return result.OrderBy(l => l.Code, StringComparer.Ordinal).ToList();
        }

        /// <summary>Cree l'avenant suivant (propose) avec les ecarts non couverts ; null s'il n'y en a pas.</summary>
        public static AmendmentRecord CreateNext(AmendmentComparison comparison, AmendmentRegister register, string title, DateTime date)
        {
            if (register == null) throw new ArgumentNullException(nameof(register));
            List<AmendmentRecordLine> lines = Pending(comparison, register);
            if (lines.Count == 0) return null;
            int n = register.NextNumber;
            var a = new AmendmentRecord
            {
                Number = n,
                Title = string.IsNullOrWhiteSpace(title) ? "Avenant n° " + n.ToString(CultureInfo.InvariantCulture) : title.Trim(),
                Date = date,
                Currency = comparison.Baseline?.Snapshot?.Currency,
                Lines = lines
            };
            register.Amendments.Add(a);
            return a;
        }

        /// <summary>Donne les prix nouveaux convenus aux lignes sans prix des avenants encore proposes.</summary>
        public static int ApplyAgreedPrices(AmendmentRegister register)
        {
            Dictionary<string, decimal> map = register.AgreedPriceMap();
            int n = 0;
            foreach (AmendmentRecordLine l in register.Amendments.Where(a => a.Status == AmendmentStatus.Proposed).SelectMany(a => a.Lines))
            {
                if (l.UnitPrice.HasValue || l.Code == null || !map.TryGetValue(l.Code, out decimal pu)) continue;
                l.UnitPrice = pu;
                n++;
            }
            return n;
        }

        /// <summary>Valide un avenant propose et complet (tous les prix connus). Renvoie la raison du refus, ou null.</summary>
        public static string Validate(AmendmentRecord a, string by, DateTime date)
        {
            if (a == null) return "Aucun avenant choisi.";
            if (a.Status != AmendmentStatus.Proposed) return "Seul un avenant « Proposé » peut être validé.";
            if (!a.IsComplete) return a.LinesToPrice + " ligne(s) sans prix : saisissez les prix nouveaux convenus avant de valider.";
            if (string.IsNullOrWhiteSpace(by)) return "Indiquez qui valide l'avenant.";
            a.Status = AmendmentStatus.Validated;
            a.DecidedBy = by.Trim();
            a.DecisionDate = date;
            return null;
        }

        public static string Refuse(AmendmentRecord a, string by, string reason, DateTime date)
        {
            if (a == null) return "Aucun avenant choisi.";
            if (a.Status != AmendmentStatus.Proposed) return "Seul un avenant « Proposé » peut être refusé.";
            if (string.IsNullOrWhiteSpace(by)) return "Indiquez qui refuse l'avenant.";
            a.Status = AmendmentStatus.Refused;
            a.DecidedBy = by.Trim();
            a.DecisionDate = date;
            a.Reason = string.IsNullOrWhiteSpace(reason) ? null : reason.Trim();
            return null;
        }

        /// <summary>Supprime le dernier avenant s'il est encore propose (pour le refaire).</summary>
        public static string DeleteLastProposed(AmendmentRegister register)
        {
            AmendmentRecord last = register?.Amendments.OrderByDescending(a => a.Number).FirstOrDefault();
            if (last == null) return "Aucun avenant.";
            if (last.Status != AmendmentStatus.Proposed) return "Le dernier avenant est « " + last.StatusText + " » : il ne peut plus être supprimé.";
            register.Amendments.Remove(last);
            return null;
        }
    }
}

namespace DanCI.BOQ.Core.Contract
{
    /// <summary>Ce qu'il faut pour editer le PDF et l'Excel d'un avenant (0.133.0).</summary>
    public sealed class AmendmentExportRequest
    {
        public string ProjectFilePath { get; set; }
        public string ProjectTitle { get; set; }
        public string Client { get; set; }
        public string Contractor { get; set; }
        public string BaselineLabel { get; set; }
        public System.DateTime BaselineDate { get; set; }
        /// <summary>Montant des travaux HT du marche initial.</summary>
        public decimal InitialWorks { get; set; }
        /// <summary>Total des avenants valides AVANT celui-ci (numeros inferieurs).</summary>
        public decimal PreviousValidated { get; set; }
        public string Currency { get; set; }
        public AmendmentRecord Amendment { get; set; }

        public string FileStem
        {
            get
            {
                string stem = System.IO.Path.GetFileName(ProjectFilePath ?? "projet");
                if (stem.EndsWith(DanCI.BOQ.Core.Model.ProjectFile.Extension, System.StringComparison.OrdinalIgnoreCase))
                    stem = stem.Substring(0, stem.Length - DanCI.BOQ.Core.Model.ProjectFile.Extension.Length);
                return stem + "_Avenant_n" + (Amendment?.Number ?? 0).ToString("00", System.Globalization.CultureInfo.InvariantCulture);
            }
        }
    }
}

using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text.Json.Serialization;

namespace DanCI.Studio.Common
{
    /// <summary>Domaines de regles par pays.</summary>
    public static class RuleDomains
    {
        public const string Accessibility = "accessibilite";
        public const string Fire = "incendie";
        public const string Areas = "surfaces";
        public const string Reinforcement = "ferraillage";
        public const string Carbon = "carbone";

        public static IReadOnlyList<string> All { get; } = new[] { Accessibility, Fire, Areas, Reinforcement, Carbon };
    }

    /// <summary>Statut d'une regle pour un pays.</summary>
    public enum RuleStatus
    {
        /// <summary>Valeur inconnue : l'outil le dit et demande de la saisir. Etat livre pour TOUS les pays.</summary>
        Unknown,
        /// <summary>Saisie par l'utilisateur, pas encore validee.</summary>
        Entered,
        /// <summary>Saisie et validee par l'utilisateur (nom et date enregistres).</summary>
        Validated
    }

    /// <summary>Une regle du modele (config\regles\modele\&lt;domaine&gt;.json) : ce que l'outil sait verifier, SANS valeur.</summary>
    public sealed class RuleDefinition
    {
        [JsonPropertyName("id")] public string Id { get; set; }
        [JsonPropertyName("libelle")] public string LabelFr { get; set; }
        [JsonPropertyName("libelleEn")] public string LabelEn { get; set; }
        [JsonPropertyName("unite")] public string Unit { get; set; }
        /// <summary>« min » : la valeur du projet doit etre au moins egale ; « max » : au plus egale ; « info » : simple information.</summary>
        [JsonPropertyName("sens")] public string Direction { get; set; } = "min";
    }

    /// <summary>Modele d'un domaine : la liste des regles, sans aucune valeur.</summary>
    public sealed class RuleTemplate
    {
        [JsonPropertyName("schemaVersion")] public int SchemaVersion { get; set; } = 1;
        [JsonPropertyName("domaine")] public string Domain { get; set; }
        [JsonPropertyName("libelle")] public string LabelFr { get; set; }
        [JsonPropertyName("libelleEn")] public string LabelEn { get; set; }
        [JsonPropertyName("regles")] public List<RuleDefinition> Rules { get; set; } = new List<RuleDefinition>();
    }

    /// <summary>Valeur saisie par l'utilisateur pour un pays (fichier de l'utilisateur, jamais livre rempli).</summary>
    public sealed class RuleValue
    {
        [JsonPropertyName("id")] public string Id { get; set; }
        [JsonPropertyName("valeur")] public decimal? Value { get; set; }
        /// <summary>« saisie » ou « validee ».</summary>
        [JsonPropertyName("statut")] public string Status { get; set; }
        /// <summary>Texte officiel et article : « Arrete n° ..., art. 12 ». Obligatoire pour valider.</summary>
        [JsonPropertyName("source")] public string Source { get; set; }
        [JsonPropertyName("par")] public string By { get; set; }
        [JsonPropertyName("le")] public DateTime? On { get; set; }
    }

    /// <summary>Fichier de l'utilisateur : regles/&lt;PAYS&gt;/&lt;domaine&gt;.json.</summary>
    public sealed class CountryRuleFile
    {
        [JsonPropertyName("schemaVersion")] public int SchemaVersion { get; set; } = 1;
        [JsonPropertyName("pays")] public string Country { get; set; }
        [JsonPropertyName("domaine")] public string Domain { get; set; }
        [JsonPropertyName("regles")] public List<RuleValue> Values { get; set; } = new List<RuleValue>();
    }

    /// <summary>Une regle telle que l'outil l'utilise : definition + valeur du pays (ou inconnue).</summary>
    public sealed class RuleEntry
    {
        public RuleDefinition Definition { get; set; }
        public decimal? Value { get; set; }
        public RuleStatus Status { get; set; }
        public string Source { get; set; }
        public string By { get; set; }
        public DateTime? On { get; set; }

        public string Id => Definition?.Id;

        /// <summary>Utilisable pour une verification : valeur presente (saisie ou validee).</summary>
        public bool IsKnown => Value.HasValue && Status != RuleStatus.Unknown;

        /// <summary>Message a afficher quand la regle manque ou n'est pas validee ; null si validee.</summary>
        public string Warning(Country country, Localizer tr)
        {
            tr = tr ?? Localizer.Empty;
            string label = tr.Language == "en" && !string.IsNullOrWhiteSpace(Definition?.LabelEn) ? Definition.LabelEn : Definition?.LabelFr;
            string name = country?.Name(tr.Language) ?? "?";
            if (!IsKnown) return tr.T("rules.unknown", label, name);
            if (Status == RuleStatus.Entered) return tr.T("rules.not_validated", label, name);
            return null;
        }
    }

    /// <summary>Les regles d'un domaine pour un pays.</summary>
    public sealed class RuleSet
    {
        public string Country { get; set; }
        public string Domain { get; set; }
        public RuleTemplate Template { get; set; }
        public List<RuleEntry> Entries { get; } = new List<RuleEntry>();
        public List<string> Problems { get; } = new List<string>();

        public RuleEntry this[string id] => Entries.FirstOrDefault(e => e.Id == id);

        public IEnumerable<RuleEntry> Missing => Entries.Where(e => !e.IsKnown);
        public IEnumerable<RuleEntry> NotValidated => Entries.Where(e => e.IsKnown && e.Status != RuleStatus.Validated);
    }

    /// <summary>
    /// Regles par pays, MODIFIABLES et jamais codees en dur. Le Studio ne livre AUCUNE valeur officielle : les modeles
    /// listent seulement ce que les outils savent verifier. L'utilisateur saisit la valeur de sa reference (avec sa
    /// source), puis la valide. Une regle inconnue est signalee, jamais devinee.
    ///   Modeles     : &lt;installation&gt;\config\regles\modele\&lt;domaine&gt;.json
    ///   Valeurs     : %AppData%\DanCI\Studio\regles\&lt;PAYS&gt;\&lt;domaine&gt;.json  (ou un dossier partage choisi)
    /// </summary>
    public static class RuleBook
    {
        public static string UserDirectory =>
            Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "DanCI", "Studio", "regles");

        public static RuleTemplate LoadTemplate(string templateDirectory, string domain, List<string> problems) =>
            StudioJson.Read<RuleTemplate>(Path.Combine(templateDirectory ?? string.Empty, domain + ".json"), problems);

        public static string ValuesPath(string userDirectory, string country, string domain) =>
            Path.Combine(userDirectory ?? UserDirectory, (country ?? "XX").ToUpperInvariant(), domain + ".json");

        public static RuleSet Load(string templateDirectory, string userDirectory, string country, string domain)
        {
            var set = new RuleSet { Country = country, Domain = domain };
            set.Template = LoadTemplate(templateDirectory, domain, set.Problems) ?? new RuleTemplate { Domain = domain };
            CountryRuleFile values = null;
            string path = ValuesPath(userDirectory, country, domain);
            if (!string.IsNullOrWhiteSpace(country) && File.Exists(path)) values = StudioJson.Read<CountryRuleFile>(path, set.Problems);
            var byId = (values?.Values ?? new List<RuleValue>()).Where(v => !string.IsNullOrWhiteSpace(v?.Id))
                .GroupBy(v => v.Id, StringComparer.Ordinal).ToDictionary(g => g.Key, g => g.Last(), StringComparer.Ordinal);
            foreach (RuleDefinition d in set.Template.Rules.Where(r => !string.IsNullOrWhiteSpace(r?.Id)))
            {
                var e = new RuleEntry { Definition = d, Status = RuleStatus.Unknown };
                if (byId.TryGetValue(d.Id, out RuleValue v) && v.Value.HasValue)
                {
                    e.Value = v.Value;
                    e.Source = v.Source;
                    e.By = v.By;
                    e.On = v.On;
                    e.Status = string.Equals(v.Status, "validee", StringComparison.OrdinalIgnoreCase) && !string.IsNullOrWhiteSpace(v.Source)
                        ? RuleStatus.Validated : RuleStatus.Entered;
                }
                set.Entries.Add(e);
            }
            foreach (string unknownId in byId.Keys.Where(id => set.Template.Rules.All(r => r.Id != id)))
                set.Problems.Add(Path.GetFileName(path) + " : règle « " + unknownId + " » absente du modèle « " + domain + " » (ignorée).");
            return set;
        }

        /// <summary>Saisit (ou corrige) la valeur d'une regle : statut « saisie ».</summary>
        public static void Enter(RuleSet set, string id, decimal value, string source, string by, DateTime on)
        {
            RuleEntry e = set[id] ?? throw new ArgumentException("Règle inconnue : " + id);
            e.Value = value;
            e.Source = string.IsNullOrWhiteSpace(source) ? null : source.Trim();
            e.By = by;
            e.On = on.Date;
            e.Status = RuleStatus.Entered;
        }

        /// <summary>Valide une regle saisie : refuse sans valeur ou sans source (texte officiel et article).</summary>
        public static bool Validate(RuleSet set, string id, string by, DateTime on, out string why)
        {
            RuleEntry e = set[id] ?? throw new ArgumentException("Règle inconnue : " + id);
            if (!e.Value.HasValue) { why = "Saisissez d'abord la valeur."; return false; }
            if (string.IsNullOrWhiteSpace(e.Source)) { why = "Indiquez la source (texte officiel et article) avant de valider."; return false; }
            if (string.IsNullOrWhiteSpace(by)) { why = "Indiquez qui valide."; return false; }
            e.Status = RuleStatus.Validated;
            e.By = by.Trim();
            e.On = on.Date;
            why = null;
            return true;
        }

        public static void Save(string userDirectory, RuleSet set)
        {
            var file = new CountryRuleFile
            {
                Country = set.Country?.ToUpperInvariant(),
                Domain = set.Domain,
                Values = set.Entries.Where(e => e.Value.HasValue).Select(e => new RuleValue
                {
                    Id = e.Id, Value = e.Value, Source = e.Source, By = e.By, On = e.On,
                    Status = e.Status == RuleStatus.Validated ? "validee" : "saisie"
                }).ToList()
            };
            StudioJson.Write(ValuesPath(userDirectory, set.Country, set.Domain), file);
        }

        /// <summary>Format d'une valeur pour l'affichage (« 90 cm »).</summary>
        public static string Format(RuleEntry e, CultureInfo culture) =>
            e?.Value == null ? "?" : e.Value.Value.ToString("0.###", culture) + (string.IsNullOrWhiteSpace(e.Definition?.Unit) ? string.Empty : " " + e.Definition.Unit);
    }
}

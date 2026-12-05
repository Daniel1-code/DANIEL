using System;
using System.Collections.Generic;
using System.IO;
using System.Text.Json.Serialization;

namespace DanCI.Studio.Common
{
    /// <summary>
    /// Reglages d'un projet, communs a toutes les extensions du Studio : pays, langue, monnaie, reference normative.
    /// Enregistres a cote de la maquette (« &lt;maquette&gt;_DanCI_studio.json ») : ils suivent le projet d'un poste a l'autre.
    /// Rien n'est impose : tant que le pays ou la reference ne sont pas choisis, les outils le disent.
    /// </summary>
    public sealed class StudioProjectSettings
    {
        public const string Suffix = "_DanCI_studio.json";

        [JsonPropertyName("schemaVersion")] public int SchemaVersion { get; set; } = 1;
        /// <summary>Code ISO du pays du projet ; null = pas encore choisi.</summary>
        [JsonPropertyName("pays")] public string Country { get; set; }
        /// <summary>Langue de l'interface et des exports (« fr », « en »).</summary>
        [JsonPropertyName("langue")] public string Language { get; set; } = Localizer.Reference;
        /// <summary>Monnaie du projet (code ISO 4217) ; les montants ne sont jamais convertis automatiquement.</summary>
        [JsonPropertyName("monnaie")] public string Currency { get; set; }
        /// <summary>Reference normative choisie (code de references_normatives.json) ; null = pas encore choisie.</summary>
        [JsonPropertyName("referenceNormative")] public string Standards { get; set; }
        /// <summary>Precision libre : « Eurocodes + annexes nationales francaises », « BS 8110 »...</summary>
        [JsonPropertyName("referencePrecision")] public string StandardsDetail { get; set; }

        /// <summary>Reglages incomplets : ce qu'il reste a choisir (vide si tout est choisi).</summary>
        public List<string> Missing(Localizer tr)
        {
            tr = tr ?? Localizer.Empty;
            var list = new List<string>();
            if (string.IsNullOrWhiteSpace(Country)) list.Add(tr.T("settings.missing.country"));
            if (string.IsNullOrWhiteSpace(Currency)) list.Add(tr.T("settings.missing.currency"));
            if (string.IsNullOrWhiteSpace(Standards)) list.Add(tr.T("settings.missing.standards"));
            return list;
        }

        /// <summary>Choisit un pays et propose sa langue et sa monnaie si elles ne sont pas deja choisies.</summary>
        public void ChooseCountry(Country country, bool keepCurrency = true, bool keepLanguage = true)
        {
            if (country == null) return;
            Country = country.Code;
            if (!keepCurrency || string.IsNullOrWhiteSpace(Currency)) Currency = country.Currency;
            if (!keepLanguage || string.IsNullOrWhiteSpace(Language)) Language = MarketCatalog.DefaultLanguage(country);
        }

        /// <summary>Fichier des reglages d'une maquette ; null si la maquette n'est pas encore enregistree.</summary>
        public static string PathFor(string modelPath)
        {
            if (string.IsNullOrWhiteSpace(modelPath) || !Path.IsPathRooted(modelPath)) return null;
            string dir = Path.GetDirectoryName(modelPath);
            return string.IsNullOrEmpty(dir) ? null : Path.Combine(dir, Path.GetFileNameWithoutExtension(modelPath) + Suffix);
        }

        /// <summary>Reglages par defaut de l'utilisateur (nouvelle maquette, maquette dans le cloud).</summary>
        public static string UserDefaultPath =>
            Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "DanCI", "Studio", "reglages_par_defaut.json");

        /// <summary>Reglages du projet, sinon ceux par defaut de l'utilisateur, sinon vides.</summary>
        public static StudioProjectSettings Load(string projectPath, string userDefaultPath, List<string> problems = null)
        {
            foreach (string p in new[] { projectPath, userDefaultPath })
            {
                if (!string.IsNullOrWhiteSpace(p) && File.Exists(p))
                {
                    StudioProjectSettings s = StudioJson.Read<StudioProjectSettings>(p, problems);
                    if (s != null) return s;
                }
            }
            return new StudioProjectSettings();
        }

        /// <summary>Enregistre pour le projet (si la maquette a un chemin) et comme reglages par defaut de l'utilisateur.</summary>
        public void Save(string projectPath, string userDefaultPath)
        {
            if (!string.IsNullOrWhiteSpace(projectPath)) StudioJson.Write(projectPath, this);
            if (!string.IsNullOrWhiteSpace(userDefaultPath)) StudioJson.Write(userDefaultPath, this);
        }
    }
}

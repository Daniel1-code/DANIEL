using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json.Serialization;

namespace DanCI.Studio.Common
{
    /// <summary>Un pays du marche vise (config\pays.json).</summary>
    public sealed class Country
    {
        /// <summary>Code ISO 3166-1 alpha-2 : « CM », « SN ».</summary>
        [JsonPropertyName("code")] public string Code { get; set; }
        [JsonPropertyName("nom")] public string NameFr { get; set; }
        [JsonPropertyName("nomEn")] public string NameEn { get; set; }
        /// <summary>« afrique-centrale », « afrique-ouest », « sahel » (un pays peut etre dans deux zones).</summary>
        [JsonPropertyName("zones")] public List<string> Zones { get; set; } = new List<string>();
        /// <summary>Langues d'interface proposees par defaut, dans l'ordre (l'utilisateur peut choisir une autre langue).</summary>
        [JsonPropertyName("langues")] public List<string> Languages { get; set; } = new List<string>();
        /// <summary>Monnaie proposee par defaut (code ISO 4217) ; l'utilisateur choisit celle du projet.</summary>
        [JsonPropertyName("monnaie")] public string Currency { get; set; }

        public string Name(string language) => language == "en" && !string.IsNullOrWhiteSpace(NameEn) ? NameEn : NameFr;

        public override string ToString() => NameFr + " (" + Code + ")";
    }

    /// <summary>Une monnaie (config\monnaies.json). Aucun taux de change n'est livre : jamais de conversion inventee.</summary>
    public sealed class CurrencyInfo
    {
        /// <summary>Code ISO 4217 : « XAF », « XOF », « NGN ».</summary>
        [JsonPropertyName("code")] public string Code { get; set; }
        [JsonPropertyName("nom")] public string NameFr { get; set; }
        [JsonPropertyName("nomEn")] public string NameEn { get; set; }
        /// <summary>Symbole usuel affiche apres le montant : « FCFA », « ₦ ».</summary>
        [JsonPropertyName("symbole")] public string Symbol { get; set; }
        /// <summary>Decimales affichees (0 pour le franc CFA, le franc guineen...).</summary>
        [JsonPropertyName("decimales")] public int Decimals { get; set; } = 2;

        public string Name(string language) => language == "en" && !string.IsNullOrWhiteSpace(NameEn) ? NameEn : NameFr;

        public override string ToString() => Code + " — " + NameFr;
    }

    /// <summary>Une reference normative proposee dans les reglages (aucune n'est imposee).</summary>
    public sealed class StandardsReference
    {
        [JsonPropertyName("code")] public string Code { get; set; }
        [JsonPropertyName("libelle")] public string LabelFr { get; set; }
        [JsonPropertyName("libelleEn")] public string LabelEn { get; set; }

        public string Label(string language) => language == "en" && !string.IsNullOrWhiteSpace(LabelEn) ? LabelEn : LabelFr;
    }

    internal sealed class CountryFile
    {
        [JsonPropertyName("schemaVersion")] public int SchemaVersion { get; set; } = 1;
        [JsonPropertyName("pays")] public List<Country> Countries { get; set; } = new List<Country>();
    }

    internal sealed class CurrencyFile
    {
        [JsonPropertyName("schemaVersion")] public int SchemaVersion { get; set; } = 1;
        [JsonPropertyName("monnaies")] public List<CurrencyInfo> Currencies { get; set; } = new List<CurrencyInfo>();
    }

    internal sealed class StandardsFile
    {
        [JsonPropertyName("schemaVersion")] public int SchemaVersion { get; set; } = 1;
        [JsonPropertyName("references")] public List<StandardsReference> References { get; set; } = new List<StandardsReference>();
    }

    /// <summary>
    /// Pays, monnaies et references normatives, lus dans le dossier config du Studio (modifiables, jamais codes en dur).
    /// </summary>
    public sealed class MarketCatalog
    {
        public const string CountriesFile = "pays.json";
        public const string CurrenciesFile = "monnaies.json";
        public const string StandardsFile = "references_normatives.json";

        public IReadOnlyList<Country> Countries { get; private set; } = new Country[0];
        public IReadOnlyList<CurrencyInfo> Currencies { get; private set; } = new CurrencyInfo[0];
        public IReadOnlyList<StandardsReference> Standards { get; private set; } = new StandardsReference[0];
        public List<string> Problems { get; } = new List<string>();

        public static MarketCatalog Load(string configDirectory)
        {
            var c = new MarketCatalog();
            CountryFile countries = StudioJson.Read<CountryFile>(Path.Combine(configDirectory ?? string.Empty, CountriesFile), c.Problems);
            CurrencyFile currencies = StudioJson.Read<CurrencyFile>(Path.Combine(configDirectory ?? string.Empty, CurrenciesFile), c.Problems);
            StandardsFile standards = StudioJson.Read<StandardsFile>(Path.Combine(configDirectory ?? string.Empty, StandardsFile), c.Problems);
            c.Countries = (countries?.Countries ?? new List<Country>()).Where(x => !string.IsNullOrWhiteSpace(x?.Code)).OrderBy(x => x.NameFr, StringComparer.CurrentCulture).ToList();
            c.Currencies = (currencies?.Currencies ?? new List<CurrencyInfo>()).Where(x => !string.IsNullOrWhiteSpace(x?.Code)).ToList();
            c.Standards = standards?.References ?? new List<StandardsReference>();
            foreach (Country k in c.Countries.Where(k => k.Currency != null && c.Currency(k.Currency) == null))
                c.Problems.Add("pays.json : la monnaie « " + k.Currency + " » de " + k.NameFr + " est absente de monnaies.json.");
            foreach (var dup in c.Countries.GroupBy(k => k.Code, StringComparer.OrdinalIgnoreCase).Where(g => g.Count() > 1))
                c.Problems.Add("pays.json : code pays en double « " + dup.Key + " ».");
            return c;
        }

        public Country Country(string code) => Countries.FirstOrDefault(k => string.Equals(k.Code, code, StringComparison.OrdinalIgnoreCase));

        public CurrencyInfo Currency(string code) => Currencies.FirstOrDefault(k => string.Equals(k.Code, code, StringComparison.OrdinalIgnoreCase));

        public IEnumerable<Country> InZone(string zone) => Countries.Where(k => k.Zones.Contains(zone, StringComparer.OrdinalIgnoreCase));

        /// <summary>Langue proposee pour un pays : sa premiere langue d'interface disponible, sinon le francais.</summary>
        public static string DefaultLanguage(Country country) =>
            country?.Languages?.FirstOrDefault(l => Localizer.Languages.Any(x => x.Code == l && !x.Planned)) ?? Localizer.Reference;
    }
}

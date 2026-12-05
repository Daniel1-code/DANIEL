using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;

namespace DanCI.Studio.Common
{
    /// <summary>Une langue d'interface.</summary>
    public sealed class LanguageInfo
    {
        public LanguageInfo(string code, string name, bool planned)
        {
            Code = code;
            Name = name;
            Planned = planned;
        }

        /// <summary>« fr », « en », « pt », « es ».</summary>
        public string Code { get; }
        /// <summary>Nom dans la langue elle-meme : « Français », « English ».</summary>
        public string Name { get; }
        /// <summary>Prevue, pas encore traduite.</summary>
        public bool Planned { get; }
    }

    /// <summary>
    /// Textes de l'interface, par langue : config\langues\&lt;code&gt;.json (cle -&gt; texte). Le francais est la langue
    /// de reference : un texte absent dans une autre langue est affiche en francais (jamais vide), une cle absente
    /// partout est affichee telle quelle (repere visible pour la traduction).
    /// </summary>
    public sealed class Localizer
    {
        public const string Reference = "fr";

        /// <summary>Francais et anglais d'abord ; portugais (Angola, Cap-Vert, Guinee-Bissau, Sao Tome) et espagnol (Guinee equatoriale) prevus.</summary>
        public static IReadOnlyList<LanguageInfo> Languages { get; } = new[]
        {
            new LanguageInfo("fr", "Français", false),
            new LanguageInfo("en", "English", false),
            new LanguageInfo("pt", "Português", true),
            new LanguageInfo("es", "Español", true)
        };

        private readonly Dictionary<string, string> texts;
        private readonly Dictionary<string, string> reference;

        private Localizer(string language, Dictionary<string, string> texts, Dictionary<string, string> reference)
        {
            Language = language;
            this.texts = texts;
            this.reference = reference;
        }

        public string Language { get; }

        public CultureInfo Culture => CultureInfo.GetCultureInfo(Language == "en" ? "en-GB" : Language == "pt" ? "pt-PT" : Language == "es" ? "es-ES" : "fr-FR");

        /// <summary>Langue disponible (fichier present) ; une langue prevue ou inconnue retombe sur le francais.</summary>
        public static Localizer Load(string directory, string language, List<string> problems = null)
        {
            Dictionary<string, string> fr = ReadFile(directory, Reference, problems) ?? new Dictionary<string, string>();
            string code = (language ?? Reference).Trim().ToLowerInvariant();
            if (code == Reference) return new Localizer(Reference, fr, fr);
            Dictionary<string, string> other = ReadFile(directory, code, problems);
            return other == null ? new Localizer(Reference, fr, fr) : new Localizer(code, other, fr);
        }

        /// <summary>Localiseur vide (tests, demarrage sans fichiers) : renvoie les cles.</summary>
        public static Localizer Empty => new Localizer(Reference, new Dictionary<string, string>(), new Dictionary<string, string>());

        public string this[string key] => T(key);

        /// <summary>Texte traduit ; args : remplace {0}, {1}...</summary>
        public string T(string key, params object[] args)
        {
            if (key == null) return string.Empty;
            if (!texts.TryGetValue(key, out string s) || string.IsNullOrEmpty(s))
            {
                if (!reference.TryGetValue(key, out s) || string.IsNullOrEmpty(s)) s = key;
            }
            if (args == null || args.Length == 0) return s;
            try { return string.Format(Culture, s, args); } catch (FormatException) { return s; }
        }

        /// <summary>Cles du francais absentes de cette langue (verification des traductions).</summary>
        public IReadOnlyList<string> MissingKeys() =>
            reference.Keys.Where(k => !texts.ContainsKey(k) || string.IsNullOrWhiteSpace(texts[k])).OrderBy(k => k, StringComparer.Ordinal).ToList();

        public IReadOnlyCollection<string> Keys => reference.Keys;

        private static Dictionary<string, string> ReadFile(string directory, string code, List<string> problems)
        {
            if (string.IsNullOrWhiteSpace(directory)) return null;
            string path = Path.Combine(directory, code + ".json");
            if (!File.Exists(path)) return null;
            var d = StudioJson.Read<Dictionary<string, string>>(path, problems);
            return d == null ? null : new Dictionary<string, string>(d, StringComparer.Ordinal);
        }
    }
}

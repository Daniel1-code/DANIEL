using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using DanCI.Structural.Steel.Configuration;

namespace DanCI.Structural.Steel.Profiles
{
    /// <summary>
    /// Bibliotheque de profils. Le catalogue europeen livre avec le module est embarque dans
    /// l'assembly ; un bureau d'etudes peut le completer par ses propres fichiers JSON
    /// (<see cref="MergeFromFile"/>), au meme format.
    /// <para>
    /// Les noms sont compares sans tenir compte de la casse ni des espaces multiples :
    /// "ipe400", "IPE  400" et "IPE 400" designent le meme profil.
    /// </para>
    /// </summary>
    public sealed class ProfileCatalog
    {
        private const string EmbeddedResource = "DanCI.Structural.Steel.profiles-eu.json";

        private static readonly JsonSerializerOptions Options = new JsonSerializerOptions
        {
            PropertyNamingPolicy = JsonNamingPolicy.SnakeCaseLower,
            ReadCommentHandling = JsonCommentHandling.Skip,
            AllowTrailingCommas = true,
            Converters = { new JsonNamedEnumConverter<ProfileShape>() }
        };

        private static readonly Lazy<ProfileCatalog> Standard = new Lazy<ProfileCatalog>(LoadEmbedded);

        private readonly Dictionary<string, SteelProfile> _profiles = new Dictionary<string, SteelProfile>();

        /// <summary>Catalogue europeen livre avec le module (lecture seule partagee : le cloner avant d'y ajouter).</summary>
        public static ProfileCatalog Default
        {
            get { return Standard.Value; }
        }

        public IReadOnlyCollection<SteelProfile> All
        {
            get { return _profiles.Values; }
        }

        public IEnumerable<string> Families
        {
            get { return _profiles.Values.Select(p => p.Family).Distinct(); }
        }

        public ProfileCatalog Clone()
        {
            var copy = new ProfileCatalog();
            foreach (KeyValuePair<string, SteelProfile> pair in _profiles) copy._profiles[pair.Key] = pair.Value;
            return copy;
        }

        public bool TryGet(string name, out SteelProfile profile)
        {
            profile = null;
            if (string.IsNullOrWhiteSpace(name)) return false;
            return _profiles.TryGetValue(Normalize(name), out profile);
        }

        public SteelProfile Get(string name)
        {
            if (TryGet(name, out SteelProfile profile)) return profile;
            throw new KeyNotFoundException("Profil absent de la bibliotheque : " + name);
        }

        public bool Contains(string name)
        {
            return TryGet(name, out _);
        }

        /// <summary>Ajoute ou remplace un profil. Un profil du bureau d'etudes remplace celui du catalogue.</summary>
        public void Add(SteelProfile profile)
        {
            if (profile == null) throw new ArgumentNullException(nameof(profile));
            if (string.IsNullOrWhiteSpace(profile.Name)) throw new ArgumentException("Profil sans nom.");
            _profiles[Normalize(profile.Name)] = profile;
        }

        /// <summary>Ajoute les profils d'un fichier JSON au format du catalogue. Renvoie le nombre ajoute.</summary>
        public int MergeFromFile(string path)
        {
            return MergeFromJson(File.ReadAllText(path, Encoding.UTF8));
        }

        public int MergeFromJson(string json)
        {
            CatalogFile file = JsonSerializer.Deserialize<CatalogFile>(json, Options);
            if (file == null || file.Profiles == null) return 0;
            foreach (SteelProfile profile in file.Profiles) Add(profile);
            return file.Profiles.Count;
        }

        /// <summary>Forme canonique d'un nom : majuscules, espaces reduits, "IPE400" devient "IPE 400".</summary>
        public static string Normalize(string name)
        {
            string trimmed = string.Join(" ", name.Trim().ToUpperInvariant()
                .Split(new[] { ' ', '\t' }, StringSplitOptions.RemoveEmptyEntries));
            // Insere l'espace entre la famille et la designation : "IPE400" -> "IPE 400".
            int i = 0;
            while (i < trimmed.Length && char.IsLetter(trimmed[i])) i++;
            if (i > 0 && i < trimmed.Length && trimmed[i] != ' ')
                trimmed = trimmed.Substring(0, i) + " " + trimmed.Substring(i);
            return trimmed;
        }

        private static ProfileCatalog LoadEmbedded()
        {
            Assembly assembly = typeof(ProfileCatalog).Assembly;
            using (Stream stream = assembly.GetManifestResourceStream(EmbeddedResource))
            {
                if (stream == null)
                    throw new InvalidOperationException("Catalogue de profils introuvable dans l'assembly : " + EmbeddedResource);
                using (var reader = new StreamReader(stream, Encoding.UTF8))
                {
                    var catalog = new ProfileCatalog();
                    catalog.MergeFromJson(reader.ReadToEnd());
                    return catalog;
                }
            }
        }

        private sealed class CatalogFile
        {
            public string Source { get; set; }

            public double DensityKgPerM3 { get; set; }

            [JsonPropertyName("profiles")]
            public List<SteelProfile> Profiles { get; set; }
        }
    }
}

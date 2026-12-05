using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using DanCI.BOQ.Core.Model;
using DanCI.Studio.Common;

namespace DanCI.ChangeTracker.Core
{
    /// <summary>Nature d'un element suivi.</summary>
    public static class TrackedKinds
    {
        /// <summary>Element place dans la maquette (mur, porte, poteau...).</summary>
        public const string Instance = "instance";
        /// <summary>Type d'element (type de mur, de porte...) : ses parametres agissent sur toutes ses instances.</summary>
        public const string Type = "type";
    }

    /// <summary>
    /// Un element de la maquette tel qu'il etait au moment de l'instantane. Les longueurs sont en millimetres,
    /// arrondies a 0,1 mm ; les parametres sont les valeurs AFFICHEES par Revit (unites du projet).
    /// </summary>
    public sealed class TrackedElement
    {
        /// <summary>Identifiant stable de Revit (UniqueId) : la cle de la comparaison.</summary>
        [JsonPropertyName("uid")] public string UniqueId { get; set; }
        /// <summary>Numero d'element Revit (ElementId) dans cette version.</summary>
        [JsonPropertyName("id")] public long Id { get; set; }
        [JsonPropertyName("nature")] public string Kind { get; set; } = TrackedKinds.Instance;
        /// <summary>Categorie dans la langue de Revit : « Murs ».</summary>
        [JsonPropertyName("categorie")] public string Category { get; set; }
        /// <summary>Categorie interne, independante de la langue : « OST_Walls ».</summary>
        [JsonPropertyName("codeCategorie")] public string CategoryCode { get; set; }
        [JsonPropertyName("famille")] public string Family { get; set; }
        [JsonPropertyName("type")] public string Type { get; set; }
        [JsonPropertyName("niveau")] public string Level { get; set; }
        [JsonPropertyName("sousProjet")] public string Workset { get; set; }
        /// <summary>Position : point (x, y, z) ou courbe (x1, y1, z1, x2, y2, z2), en mm ; null si l'element n'en a pas.</summary>
        [JsonPropertyName("position")] public double[] Location { get; set; }
        /// <summary>Rotation en degres (elements ponctuels) ; null sinon.</summary>
        [JsonPropertyName("rotation")] public double? Rotation { get; set; }
        /// <summary>Boite englobante (xmin, ymin, zmin, xmax, ymax, zmax), en mm ; null si absente.</summary>
        [JsonPropertyName("boite")] public double[] Box { get; set; }
        /// <summary>Parametres (nom affiche -&gt; valeur affichee). Les noms en double recoivent « (2) », « (3) »...</summary>
        [JsonPropertyName("parametres")] public Dictionary<string, string> Parameters { get; set; } = new Dictionary<string, string>();

        /// <summary>Libelle court : « Murs — Mur de base : Parpaing 20 ».</summary>
        [JsonIgnore]
        public string Label => (Category ?? "?") + " — " + (string.IsNullOrWhiteSpace(Family) ? string.Empty : Family + " : ") + (Type ?? "?");
    }

    /// <summary>
    /// Instantane d'une maquette (fichier « .dancisnap » : JSON compresse). Il contient l'inventaire des elements
    /// et, si demande, le metre du BOQ (quantites par element), pour chiffrer l'ecart entre deux versions.
    /// </summary>
    public sealed class ModelSnapshot
    {
        public const int CurrentSchema = 1;
        public const string Extension = ".dancisnap";

        [JsonPropertyName("schemaVersion")] public int SchemaVersion { get; set; } = CurrentSchema;
        [JsonPropertyName("outil")] public string Tool { get; set; } = "DanCI Studio — 06 Change Tracker";
        [JsonPropertyName("versionOutil")] public string ToolVersion { get; set; }
        [JsonPropertyName("versionRevit")] public string RevitVersion { get; set; }
        [JsonPropertyName("date")] public DateTime CreatedAt { get; set; }
        [JsonPropertyName("auteur")] public string Author { get; set; }
        /// <summary>Libelle choisi par l'utilisateur : « Indice B — dossier de consultation ».</summary>
        [JsonPropertyName("libelle")] public string Label { get; set; }
        [JsonPropertyName("maquette")] public string DocumentTitle { get; set; }
        [JsonPropertyName("chemin")] public string DocumentPath { get; set; }
        /// <summary>UniqueId des informations du projet : le meme pour toutes les versions d'un meme fichier.</summary>
        [JsonPropertyName("idProjet")] public string ProjectUniqueId { get; set; }
        [JsonPropertyName("numeroProjet")] public string ProjectNumber { get; set; }
        [JsonPropertyName("nomProjet")] public string ProjectName { get; set; }
        [JsonPropertyName("elements")] public List<TrackedElement> Elements { get; set; } = new List<TrackedElement>();
        /// <summary>Metre du BOQ (quantites par element) ; null si l'instantane a ete pris sans metre.</summary>
        [JsonPropertyName("metre")] public List<ElementQuantity> Quantities { get; set; }
        /// <summary>Remarques de la lecture (elements illisibles, metre partiel...).</summary>
        [JsonPropertyName("remarques")] public List<string> Notes { get; set; } = new List<string>();

        [JsonIgnore] public string FilePath { get; set; }

        [JsonIgnore] public bool HasQuantities => Quantities != null;

        /// <summary>« Indice B — 05/12/2026 14:05 » (ou le titre de la maquette sans libelle).</summary>
        [JsonIgnore]
        public string Caption => (string.IsNullOrWhiteSpace(Label) ? DocumentTitle : Label) + " — " +
                                 CreatedAt.ToString("dd/MM/yyyy HH:mm", System.Globalization.CultureInfo.InvariantCulture);
    }

    /// <summary>Lecture et ecriture des instantanes.</summary>
    public static class SnapshotStore
    {
        private static readonly JsonSerializerOptions Options = new JsonSerializerOptions
        {
            Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
            DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
            NumberHandling = JsonNumberHandling.AllowNamedFloatingPointLiterals,
            // Enumerations ecrites en texte (unites du metre, fiabilite) : un instantane reste lisible si leur ordre change.
            Converters = { new JsonStringEnumConverter() }
        };

        /// <summary>Dossier conseille : « &lt;maquette&gt;_DanCI_instantanes », a cote de la maquette.</summary>
        public static string FolderFor(string modelPath)
        {
            if (string.IsNullOrWhiteSpace(modelPath) || !Path.IsPathRooted(modelPath)) return null;
            return Path.Combine(Path.GetDirectoryName(modelPath) ?? string.Empty, Path.GetFileNameWithoutExtension(modelPath) + "_DanCI_instantanes");
        }

        /// <summary>Nom de fichier : « 20261205-1405_Indice-B.dancisnap ».</summary>
        public static string FileName(ModelSnapshot s)
        {
            string label = string.IsNullOrWhiteSpace(s.Label) ? "instantane" : s.Label.Trim();
            foreach (char c in Path.GetInvalidFileNameChars().Concat(new[] { ' ' })) label = label.Replace(c, '-');
            if (label.Length > 60) label = label.Substring(0, 60);
            return s.CreatedAt.ToString("yyyyMMdd-HHmm", System.Globalization.CultureInfo.InvariantCulture) + "_" + label + ModelSnapshot.Extension;
        }

        public static void Save(string path, ModelSnapshot snapshot)
        {
            Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(path)));
            string temp = path + ".tmp";
            using (var file = File.Create(temp))
            using (var gz = new GZipStream(file, CompressionLevel.Optimal))
            {
                JsonSerializer.Serialize(gz, snapshot, Options);
            }
            if (File.Exists(path)) File.Delete(path);
            File.Move(temp, path);
            snapshot.FilePath = path;
        }

        /// <summary>Lit un instantane (compresse ou JSON en clair). Leve InvalidDataException avec un message clair si illisible.</summary>
        public static ModelSnapshot Load(string path)
        {
            byte[] bytes = File.ReadAllBytes(path);
            ModelSnapshot s;
            try
            {
                bool gzip = bytes.Length > 2 && bytes[0] == 0x1F && bytes[1] == 0x8B;
                using (var ms = new MemoryStream(bytes))
                using (Stream src = gzip ? (Stream)new GZipStream(ms, CompressionMode.Decompress) : ms)
                {
                    s = JsonSerializer.Deserialize<ModelSnapshot>(src, Options);
                }
            }
            catch (Exception ex) when (ex is JsonException || ex is InvalidDataException || ex is IOException)
            {
                throw new InvalidDataException("Instantané illisible : " + Path.GetFileName(path) + " (" + ex.Message + ").", ex);
            }
            if (s == null) throw new InvalidDataException("Instantané vide : " + Path.GetFileName(path) + ".");
            if (s.SchemaVersion > ModelSnapshot.CurrentSchema)
                throw new InvalidDataException("Instantané créé par une version plus récente de Change Tracker (format " + s.SchemaVersion + ") : mettez à jour DanCI Studio.");
            s.Elements = s.Elements ?? new List<TrackedElement>();
            s.Notes = s.Notes ?? new List<string>();
            foreach (TrackedElement e in s.Elements) e.Parameters = e.Parameters ?? new Dictionary<string, string>();
            s.FilePath = path;
            return s;
        }

        /// <summary>Instantanes d'un dossier, du plus recent au plus ancien ; les fichiers illisibles sont signales.</summary>
        public static List<ModelSnapshot> List(string folder, List<string> problems)
        {
            var list = new List<ModelSnapshot>();
            if (string.IsNullOrWhiteSpace(folder) || !Directory.Exists(folder)) return list;
            foreach (string f in Directory.GetFiles(folder, "*" + ModelSnapshot.Extension))
            {
                try { list.Add(Load(f)); }
                catch (InvalidDataException ex) { problems?.Add(ex.Message); }
            }
            return list.OrderByDescending(x => x.CreatedAt).ToList();
        }
    }
}

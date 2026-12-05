using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text.Json.Serialization;

namespace DanCI.ChangeTracker.Core
{
    public enum ChangeKind
    {
        Added,
        Removed,
        Modified
    }

    /// <summary>Ce qui a change sur un element modifie (plusieurs a la fois possibles).</summary>
    [Flags]
    public enum ChangeAspects
    {
        None = 0,
        /// <summary>Famille ou type remplace.</summary>
        Type = 1,
        /// <summary>Niveau de rattachement change.</summary>
        Level = 2,
        /// <summary>Deplace ou tourne.</summary>
        Position = 4,
        /// <summary>Dimensions changees (boite englobante, longueur, surface, volume).</summary>
        Geometry = 8,
        /// <summary>Autres parametres.</summary>
        Parameters = 16,
        /// <summary>Sous-projet change.</summary>
        Workset = 32
    }

    /// <summary>Une valeur changee : « Hauteur non contrainte : 2800 → 3000 ».</summary>
    public sealed class PropertyChange
    {
        public PropertyChange(string name, string before, string after, ChangeAspects aspect, bool builtIn = false)
        {
            BuiltIn = builtIn;
            Name = name;
            Before = before;
            After = after;
            Aspect = aspect;
        }

        /// <summary>Nom du parametre Revit, ou cle de traduction (« prop.type ») si <see cref="BuiltIn"/>.</summary>
        public string Name { get; }
        /// <summary>Propriete lue par Change Tracker (famille, type, niveau, position...) : Name est une cle de traduction.</summary>
        public bool BuiltIn { get; }
        public string Before { get; }
        public string After { get; }
        public ChangeAspects Aspect { get; }

        public string DisplayName(DanCI.Studio.Common.Localizer tr) => BuiltIn && tr != null ? tr.T(Name) : Name;

        public override string ToString() => Name + " : " + (Before ?? "—") + " → " + (After ?? "—");
    }

    /// <summary>Un element ajoute, supprime ou modifie entre la version A (avant) et la version B (apres).</summary>
    public sealed class ElementChange
    {
        public ChangeKind Kind { get; set; }
        public string UniqueId { get; set; }
        /// <summary>Element dans la version A (null s'il a ete ajoute).</summary>
        public TrackedElement Before { get; set; }
        /// <summary>Element dans la version B (null s'il a ete supprime).</summary>
        public TrackedElement After { get; set; }
        public ChangeAspects Aspects { get; set; }
        public List<PropertyChange> Details { get; } = new List<PropertyChange>();
        /// <summary>Ecart de cout attribue a cet element (montant B - montant A), si chiffre.</summary>
        public decimal? CostDelta { get; set; }
        /// <summary>Une partie du metre de cet element n'a pas de prix : son ecart de cout est incomplet.</summary>
        public bool CostIncomplete { get; set; }

        public TrackedElement Current => After ?? Before;
        public string Category => Current?.Category;
        public string Kind2 => Current?.Kind;
        public long? IdBefore => Before?.Id;
        public long? IdAfter => After?.Id;

        /// <summary>Resume des aspects : « Type, Position ».</summary>
        public string AspectsText(Func<ChangeAspects, string> label) =>
            string.Join(", ", Enum.GetValues(typeof(ChangeAspects)).Cast<ChangeAspects>()
                .Where(a => a != ChangeAspects.None && Aspects.HasFlag(a)).Select(label));
    }

    /// <summary>Reglages de la comparaison (config\change_tracker.json).</summary>
    public sealed class CompareOptions
    {
        /// <summary>Deplacement ou ecart de dimension en dessous duquel rien n'est signale (mm).</summary>
        [JsonPropertyName("toleranceMm")] public double LengthToleranceMm { get; set; } = 1.0;
        /// <summary>Rotation en dessous de laquelle rien n'est signale (degres).</summary>
        [JsonPropertyName("toleranceDegres")] public double AngleToleranceDeg { get; set; } = 0.1;
        /// <summary>Parametres ignores (noms affiches, en francais et en anglais) : ceux qui changent sans que l'ouvrage change.</summary>
        [JsonPropertyName("parametresIgnores")] public List<string> IgnoredParameters { get; set; } = new List<string>();
        /// <summary>Parametres consideres comme des dimensions (aspect « Geometrie ») et non comme « autres parametres ».</summary>
        [JsonPropertyName("parametresGeometrie")] public List<string> GeometryParameters { get; set; } = new List<string>();
        /// <summary>Categories ignorees (codes internes, ex. OST_Cameras).</summary>
        [JsonPropertyName("categoriesIgnorees")] public List<string> IgnoredCategories { get; set; } = new List<string>();
        /// <summary>Part minimale d'elements communs en dessous de laquelle on previent que les maquettes semblent differentes.</summary>
        [JsonPropertyName("partCommuneMin")] public double MinimumSharedRatio { get; set; } = 0.2;

        public static CompareOptions Default() => new CompareOptions
        {
            IgnoredParameters = new List<string> { "Modifié par", "Edited by" },
            GeometryParameters = new List<string>
            {
                "Longueur", "Length", "Surface", "Area", "Volume", "Hauteur", "Height", "Largeur", "Width", "Épaisseur", "Thickness",
                "Hauteur non contrainte", "Unconnected Height", "Décalage supérieur", "Top Offset", "Décalage inférieur", "Base Offset",
                "Longueur de coupe", "Cut Length", "Périmètre", "Perimeter"
            },
            IgnoredCategories = new List<string> { "OST_Cameras", "OST_Viewers", "OST_Lines", "OST_SketchLines", "OST_IOSSketchGrid" }
        };
    }

    /// <summary>Resultat de la comparaison de deux instantanes.</summary>
    public sealed class ComparisonResult
    {
        public ModelSnapshot A { get; set; }
        public ModelSnapshot B { get; set; }
        public List<ElementChange> Changes { get; } = new List<ElementChange>();
        public int Unchanged { get; set; }
        /// <summary>Elements presents dans les deux versions (modifies ou non).</summary>
        public int Shared { get; set; }
        /// <summary>Avertissements a afficher en tete du rapport (cles de traduction et arguments).</summary>
        public List<Notice> Warnings { get; } = new List<Notice>();
        /// <summary>Cout de l'ecart (null si non calcule).</summary>
        public CostImpact Cost { get; set; }

        public int Added => Changes.Count(c => c.Kind == ChangeKind.Added);
        public int Removed => Changes.Count(c => c.Kind == ChangeKind.Removed);
        public int Modified => Changes.Count(c => c.Kind == ChangeKind.Modified);
    }

    /// <summary>Message a traduire : cle de config\langues\*.json et arguments.</summary>
    public sealed class Notice
    {
        public Notice(string key, params object[] args)
        {
            Key = key;
            Args = args ?? new object[0];
        }

        public string Key { get; }
        public object[] Args { get; }
    }

    /// <summary>
    /// Compare deux versions d'une maquette, element par element, par leur identifiant stable Revit (UniqueId).
    /// Limite assumee : deux maquettes SANS lien de parente (refaites, ou issues d'un autre fichier) n'ont pas les memes
    /// identifiants : tout apparaitrait supprime puis ajoute. La comparaison le detecte et le dit.
    /// </summary>
    public static class ModelComparer
    {
        public static ComparisonResult Compare(ModelSnapshot a, ModelSnapshot b, CompareOptions options = null)
        {
            if (a == null) throw new ArgumentNullException(nameof(a));
            if (b == null) throw new ArgumentNullException(nameof(b));
            options = options ?? CompareOptions.Default();
            var ignoredCats = new HashSet<string>(options.IgnoredCategories ?? new List<string>(), StringComparer.OrdinalIgnoreCase);
            var result = new ComparisonResult { A = a, B = b };

            Dictionary<string, TrackedElement> mapA = Index(a, ignoredCats, result, "A");
            Dictionary<string, TrackedElement> mapB = Index(b, ignoredCats, result, "B");

            foreach (string uid in mapA.Keys.Union(mapB.Keys).OrderBy(k => k, StringComparer.Ordinal))
            {
                mapA.TryGetValue(uid, out TrackedElement ea);
                mapB.TryGetValue(uid, out TrackedElement eb);
                if (ea == null)
                {
                    result.Changes.Add(new ElementChange { Kind = ChangeKind.Added, UniqueId = uid, After = eb });
                    continue;
                }
                if (eb == null)
                {
                    result.Changes.Add(new ElementChange { Kind = ChangeKind.Removed, UniqueId = uid, Before = ea });
                    continue;
                }
                result.Shared++;
                ElementChange change = Diff(ea, eb, options);
                if (change == null) result.Unchanged++;
                else result.Changes.Add(change);
            }

            // Ordre du rapport : modifications, ajouts, suppressions ; puis categorie, puis type.
            result.Changes.Sort((x, y) =>
            {
                int k = Rank(x.Kind).CompareTo(Rank(y.Kind));
                if (k != 0) return k;
                k = string.Compare(x.Category, y.Category, StringComparison.CurrentCulture);
                return k != 0 ? k : string.Compare(x.Current?.Type, y.Current?.Type, StringComparison.CurrentCulture);
            });

            Warn(a, b, options, result, mapA.Count, mapB.Count);
            return result;
        }

        private static int Rank(ChangeKind k) => k == ChangeKind.Modified ? 0 : k == ChangeKind.Added ? 1 : 2;

        private static Dictionary<string, TrackedElement> Index(ModelSnapshot s, HashSet<string> ignoredCats, ComparisonResult result, string side)
        {
            var map = new Dictionary<string, TrackedElement>(StringComparer.Ordinal);
            int duplicates = 0;
            foreach (TrackedElement e in s.Elements ?? new List<TrackedElement>())
            {
                if (e == null || string.IsNullOrWhiteSpace(e.UniqueId) || (e.CategoryCode != null && ignoredCats.Contains(e.CategoryCode))) continue;
                if (map.ContainsKey(e.UniqueId)) { duplicates++; continue; }
                map.Add(e.UniqueId, e);
            }
            if (duplicates > 0) result.Warnings.Add(new Notice("compare.warn.duplicates", side, duplicates));
            return map;
        }

        private static void Warn(ModelSnapshot a, ModelSnapshot b, CompareOptions options, ComparisonResult result, int countA, int countB)
        {
            if (b.CreatedAt < a.CreatedAt) result.Warnings.Add(new Notice("compare.warn.order"));
            if (!string.IsNullOrWhiteSpace(a.ProjectUniqueId) && !string.IsNullOrWhiteSpace(b.ProjectUniqueId) && a.ProjectUniqueId != b.ProjectUniqueId)
                result.Warnings.Add(new Notice("compare.warn.other_project"));
            int smaller = Math.Min(countA, countB);
            if (smaller > 0)
            {
                double ratio = (double)result.Shared / smaller;
                if (ratio < options.MinimumSharedRatio)
                    result.Warnings.Add(new Notice("compare.warn.few_shared", (ratio * 100).ToString("0", CultureInfo.InvariantCulture)));
            }
        }

        /// <summary>Differences entre deux etats du meme element ; null si rien de significatif n'a change.</summary>
        public static ElementChange Diff(TrackedElement a, TrackedElement b, CompareOptions options)
        {
            var c = new ElementChange { Kind = ChangeKind.Modified, UniqueId = b.UniqueId, Before = a, After = b };
            if (!Same(a.Family, b.Family)) c.Details.Add(new PropertyChange("prop.family", a.Family, b.Family, ChangeAspects.Type, true));
            if (!Same(a.Type, b.Type)) c.Details.Add(new PropertyChange("prop.type", a.Type, b.Type, ChangeAspects.Type, true));
            if (!Same(a.Level, b.Level)) c.Details.Add(new PropertyChange("prop.level", a.Level, b.Level, ChangeAspects.Level, true));
            if (!Same(a.Workset, b.Workset)) c.Details.Add(new PropertyChange("prop.workset", a.Workset, b.Workset, ChangeAspects.Workset, true));

            double tol = Math.Max(0, options.LengthToleranceMm);
            double? moved = MaxDelta(a.Location, b.Location);
            if (moved == null && (a.Location == null) != (b.Location == null))
                c.Details.Add(new PropertyChange("prop.position", Point(a.Location), Point(b.Location), ChangeAspects.Position, true));
            else if (moved > tol)
                c.Details.Add(new PropertyChange("prop.position", Point(a.Location), Point(b.Location), ChangeAspects.Position, true));
            if (a.Rotation.HasValue && b.Rotation.HasValue && AngleDelta(a.Rotation.Value, b.Rotation.Value) > options.AngleToleranceDeg)
                c.Details.Add(new PropertyChange("prop.rotation", Deg(a.Rotation), Deg(b.Rotation), ChangeAspects.Position, true));

            string sizeA = Size(a.Box), sizeB = Size(b.Box);
            double? resized = MaxDelta(Dimensions(a.Box), Dimensions(b.Box));
            if (resized > tol) c.Details.Add(new PropertyChange("prop.size", sizeA, sizeB, ChangeAspects.Geometry, true));

            var ignored = new HashSet<string>(options.IgnoredParameters ?? new List<string>(), StringComparer.OrdinalIgnoreCase);
            var geometry = new HashSet<string>(options.GeometryParameters ?? new List<string>(), StringComparer.OrdinalIgnoreCase);
            foreach (string name in a.Parameters.Keys.Union(b.Parameters.Keys).OrderBy(k => k, StringComparer.CurrentCulture))
            {
                if (ignored.Contains(name)) continue;
                a.Parameters.TryGetValue(name, out string va);
                b.Parameters.TryGetValue(name, out string vb);
                if (Same(va, vb)) continue;
                c.Details.Add(new PropertyChange(name, va, vb, geometry.Contains(BaseName(name)) ? ChangeAspects.Geometry : ChangeAspects.Parameters));
            }

            if (c.Details.Count == 0) return null;
            foreach (PropertyChange d in c.Details) c.Aspects |= d.Aspect;
            return c;
        }

        /// <summary>« Longueur (2) » -&gt; « Longueur ».</summary>
        private static string BaseName(string name)
        {
            int i = name.LastIndexOf(" (", StringComparison.Ordinal);
            return i > 0 && name.EndsWith(")", StringComparison.Ordinal) ? name.Substring(0, i) : name;
        }

        private static bool Same(string x, string y) => string.Equals((x ?? string.Empty).Trim(), (y ?? string.Empty).Trim(), StringComparison.Ordinal);

        private static double? MaxDelta(double[] x, double[] y)
        {
            if (x == null || y == null || x.Length != y.Length) return null;
            double m = 0;
            for (int i = 0; i < x.Length; i++) m = Math.Max(m, Math.Abs(x[i] - y[i]));
            return m;
        }

        private static double[] Dimensions(double[] box) =>
            box == null || box.Length != 6 ? null : new[] { box[3] - box[0], box[4] - box[1], box[5] - box[2] };

        private static double AngleDelta(double x, double y)
        {
            double d = Math.Abs(x - y) % 360.0;
            return d > 180 ? 360 - d : d;
        }

        private static readonly CultureInfo Fr = CultureInfo.GetCultureInfo("fr-FR");

        private static string Point(double[] p) =>
            p == null ? null : "(" + string.Join(" ; ", p.Select(v => Math.Round(v).ToString("0", Fr))) + ") mm";

        private static string Size(double[] box)
        {
            double[] d = Dimensions(box);
            return d == null ? null : string.Join(" × ", d.Select(v => Math.Round(v).ToString("0", Fr))) + " mm";
        }

        private static string Deg(double? v) => v.HasValue ? v.Value.ToString("0.#", Fr) + "°" : null;
    }
}

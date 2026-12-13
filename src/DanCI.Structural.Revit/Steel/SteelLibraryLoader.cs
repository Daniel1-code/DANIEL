using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Autodesk.Revit.ApplicationServices;
using Autodesk.Revit.DB;
using DanCI.Structural.Core.Steel;

namespace DanCI.Structural.Revit.Steel
{
    /// <summary>
    /// Charge depuis la bibliotheque Revit installee les types de profiles qui manquent au
    /// projet : IPE, HEA, HEB en ossature et en poteaux porteurs, ronds de contreventement.
    /// <para>Les familles sont cherchees dans les chemins de bibliotheque de Revit (Options >
    /// Emplacements des fichiers) et dans %ProgramData%\Autodesk\RVT &lt;version&gt;\Libraries. Un
    /// type est retenu s'il figure dans le catalogue de types (.txt) de la famille ; chaque
    /// essai a sa propre transaction, annulee si la famille n'est pas de la categorie attendue.</para>
    /// A appeler HORS transaction.
    /// </summary>
    public sealed class SteelLibraryLoader
    {
        private readonly Document _doc;
        private List<string> _files;

        public SteelLibraryLoader(Document doc)
        {
            _doc = doc;
        }

        public List<string> Loaded { get; } = new List<string>();
        public List<string> Messages { get; } = new List<string>();

        /// <summary>Charge les designations absentes du projet. Rend le nombre de types charges.</summary>
        public int Ensure(IEnumerable<string> framing, IEnumerable<string> columns)
        {
            int count = 0;
            var resolver = new SteelTypeResolver(_doc);
            foreach (string d in framing.Distinct())
                if (resolver.Framing(d) == null && Load(d, BuiltInCategory.OST_StructuralFraming)) count++;
            foreach (string d in columns.Distinct())
                if (resolver.Column(d) == null && Load(d, BuiltInCategory.OST_StructuralColumns)) count++;
            if (_files != null && _files.Count == 0)
                Messages.Add("Aucune bibliotheque de familles Revit trouvee sur ce poste : installer le contenu Revit (bibliotheque francaise " +
                             "ou internationale) ou charger les profiles manuellement.");
            return count;
        }

        private bool Load(string designation, BuiltInCategory category)
        {
            string key = SectionCatalog.Normalize(designation);
            string[] familyKeys = FamilyKeys(key);
            foreach (string file in Candidates(familyKeys, category))
            {
                string typeName = CatalogType(file, key);
                if (typeName == null) continue;
                using (var t = new Transaction(_doc, "DanCI - Charger " + designation))
                {
                    try
                    {
                        t.Start();
                        if (_doc.LoadFamilySymbol(file, typeName, new LoadOptions(), out FamilySymbol symbol) && symbol != null
                            && symbol.Category != null && symbol.Category.Id.Value == (long)category)
                        {
                            t.Commit();
                            Loaded.Add(designation + " (" + Path.GetFileName(file) + ")");
                            return true;
                        }
                        t.RollBack();
                    }
                    catch (Exception)
                    {
                        if (t.HasStarted() && !t.HasEnded()) t.RollBack();
                    }
                }
            }
            return false;
        }

        /// <summary>Noms de famille plausibles : « IPE » pour IPE 360, variantes pour les ronds.</summary>
        private static string[] FamilyKeys(string key)
        {
            if (key.StartsWith("ROND", StringComparison.Ordinal)) return new[] { "ROND", "ROUND", "BARRE", "RB", "TIGE" };
            string letters = new string(key.TakeWhile(char.IsLetter).ToArray());
            return new[] { letters.Length > 0 ? letters : key };
        }

        private IEnumerable<string> Candidates(string[] familyKeys, BuiltInCategory category)
        {
            if (_files == null) _files = LibraryFiles(_doc.Application);
            string[] good = category == BuiltInCategory.OST_StructuralColumns
                ? new[] { "COLUMN", "POTEAU" }
                : new[] { "FRAMING", "OSSATURE", "POUTRE", "CHARPENTE", "BEAM", "CONTREVENT", "BRACE" };
            string[] bad = category == BuiltInCategory.OST_StructuralColumns
                ? new[] { "FRAMING", "OSSATURE", "POUTRE", "BEAM" }
                : new[] { "COLUMN", "POTEAU" };
            return _files
                .Select(f => new
                {
                    File = f,
                    Name = SectionCatalog.Normalize(Path.GetFileNameWithoutExtension(f)),
                    Folder = SectionCatalog.Normalize(Path.GetDirectoryName(f) ?? string.Empty)
                })
                .Where(x => familyKeys.Any(k => x.Name.Contains(k)))
                .OrderBy(x => bad.Any(b => x.Folder.Contains(b) || x.Name.Contains(b)) ? 2 : good.Any(g => x.Folder.Contains(g)) ? 0 : 1)
                .ThenBy(x => familyKeys.Any(k => x.Name == k) ? 0 : 1)
                .ThenBy(x => x.Name.Length)
                .Select(x => x.File)
                .ToList();
        }

        /// <summary>Nom exact du type dans le catalogue de la famille, ou null.</summary>
        private static string CatalogType(string rfa, string key)
        {
            string catalog = Path.ChangeExtension(rfa, ".txt");
            if (!File.Exists(catalog)) return null;
            string family = SectionCatalog.Normalize(Path.GetFileNameWithoutExtension(rfa));
            try
            {
                foreach (string line in File.ReadLines(catalog).Skip(1))
                {
                    string name = FirstField(line);
                    if (string.IsNullOrWhiteSpace(name)) continue;
                    string n = SectionCatalog.Normalize(name);
                    if (n == key || family + n == key || (key.StartsWith(family, StringComparison.Ordinal) && n == key.Substring(family.Length)))
                        return name;
                }
            }
            catch (IOException)
            {
            }
            catch (UnauthorizedAccessException)
            {
            }
            return null;
        }

        private static string FirstField(string line)
        {
            line = line.Trim();
            if (line.StartsWith("\"", StringComparison.Ordinal))
            {
                int end = line.IndexOf('"', 1);
                return end > 0 ? line.Substring(1, end - 1) : line.Trim('"');
            }
            int comma = line.IndexOf(',');
            return (comma >= 0 ? line.Substring(0, comma) : line).Trim();
        }

        private static List<string> LibraryFiles(Application app)
        {
            var roots = new List<string>();
            try
            {
                roots.AddRange(app.GetLibraryPaths().Values);
            }
            catch (Exception)
            {
                // Chemins de bibliotheque illisibles : on garde l'emplacement par defaut.
            }
            roots.Add(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData),
                                   "Autodesk", "RVT " + app.VersionNumber, "Libraries"));
            var files = new List<string>();
            foreach (string root in roots.Where(r => !string.IsNullOrWhiteSpace(r)).Select(r => r.TrimEnd('\\', '/')).Distinct(StringComparer.OrdinalIgnoreCase))
            {
                if (!Directory.Exists(root)) continue;
                try
                {
                    files.AddRange(Directory.EnumerateFiles(root, "*.rfa", new EnumerationOptions { RecurseSubdirectories = true, IgnoreInaccessible = true }));
                }
                catch (Exception)
                {
                    // Dossier inaccessible : ignore.
                }
            }
            return files.Distinct(StringComparer.OrdinalIgnoreCase).ToList();
        }

        private sealed class LoadOptions : IFamilyLoadOptions
        {
            public bool OnFamilyFound(bool familyInUse, out bool overwriteParameterValues)
            {
                overwriteParameterValues = false;
                return true;
            }

            public bool OnSharedFamilyFound(Family sharedFamily, bool familyInUse, out FamilySource source, out bool overwriteParameterValues)
            {
                source = FamilySource.Family;
                overwriteParameterValues = false;
                return true;
            }
        }
    }
}

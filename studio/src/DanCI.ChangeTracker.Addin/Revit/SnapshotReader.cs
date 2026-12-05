using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using Autodesk.Revit.DB;
using DanCI.BOQ.Core.Configuration;
using DanCI.BOQ.Core.Extraction;
using DanCI.BOQ.RevitAdapter.Extraction;
using DanCI.ChangeTracker.Core;

namespace DanCI.ChangeTracker.Addin.Revit
{
    /// <summary>
    /// Lit l'etat de la maquette ouverte pour un instantane. LECTURE SEULE : aucune transaction.
    /// Elements lus : instances des categories de modele (murs, sols, portes, poteaux, equipements...), niveaux et
    /// quadrillages, et les types utilises (leurs parametres agissent sur toutes les instances). Les maquettes liees
    /// ne sont pas lues (seule leur instance de lien l'est).
    /// </summary>
    internal static class SnapshotReader
    {
        private const double MmPerFoot = 304.8;

        public static ModelSnapshot Read(Document doc, string label, bool withQuantities, IProgressSink progress, CompareOptions options)
        {
            var watch = Stopwatch.StartNew();
            var s = new ModelSnapshot
            {
                ToolVersion = Host.Version,
                RevitVersion = doc.Application.VersionNumber + " (" + doc.Application.VersionBuild + ")",
                CreatedAt = DateTime.Now,
                Author = Environment.UserName,
                Label = label,
                DocumentTitle = doc.Title,
                DocumentPath = doc.PathName,
            };
            try
            {
                ProjectInfo info = doc.ProjectInformation;
                s.ProjectUniqueId = info?.UniqueId;
                s.ProjectNumber = info?.Number;
                s.ProjectName = info?.Name;
            }
            catch (Exception) { }

            var ignored = new HashSet<string>(options?.IgnoredCategories ?? new List<string>(), StringComparer.OrdinalIgnoreCase);
            var datums = new HashSet<BuiltInCategory> { BuiltInCategory.OST_Levels, BuiltInCategory.OST_Grids };
            List<Element> elements = new FilteredElementCollector(doc)
                .WhereElementIsNotElementType()
                .WhereElementIsViewIndependent()
                .Where(e => e.Category != null && !e.Category.IsTagCategory &&
                            (e.Category.CategoryType == CategoryType.Model || datums.Contains(e.Category.BuiltInCategory)) &&
                            !ignored.Contains(e.Category.BuiltInCategory.ToString()))
                .ToList();

            var typeIds = new HashSet<ElementId>();
            int done = 0, failed = 0;
            WorksetTable worksets = doc.IsWorkshared ? doc.GetWorksetTable() : null;
            foreach (Element e in elements)
            {
                if (done % 200 == 0)
                {
                    progress?.Report("Lecture des éléments", done, elements.Count);
                    progress?.Cancellation.ThrowIfCancellationRequested();
                }
                done++;
                try
                {
                    s.Elements.Add(Describe(doc, e, worksets));
                    ElementId t = e.GetTypeId();
                    if (t != null && t != ElementId.InvalidElementId) typeIds.Add(t);
                }
                catch (Exception ex)
                {
                    failed++;
                    if (failed <= 20) s.Notes.Add("Élément " + e.Id.Value + " non lu : " + ex.Message);
                }
            }

            progress?.Report("Lecture des types", 0, 0);
            foreach (ElementId id in typeIds)
            {
                try
                {
                    if (doc.GetElement(id) is ElementType type && type.Category != null)
                        s.Elements.Add(DescribeType(type));
                }
                catch (Exception ex)
                {
                    failed++;
                    if (failed <= 20) s.Notes.Add("Type " + id.Value + " non lu : " + ex.Message);
                }
            }
            if (failed > 20) s.Notes.Add((failed - 20) + " autre(s) élément(s) non lu(s).");

            if (withQuantities)
            {
                progress?.Report("Métré du BOQ", 0, 0);
                ReadQuantities(doc, s, progress);
            }
            Host.Log.Info("Instantané lu : " + doc.Title + " — " + s.Elements.Count + " éléments" +
                          (s.HasQuantities ? ", " + s.Quantities.Count + " quantités" : ", sans métré") + ", " + failed + " échec(s), " +
                          watch.Elapsed.TotalSeconds.ToString("0.0", System.Globalization.CultureInfo.InvariantCulture) + " s.");
            return s;
        }

        /// <summary>Metre du BOQ (memes regles d'extraction que DanCI BOQ, reglages livres par defaut).</summary>
        private static void ReadQuantities(Document doc, ModelSnapshot s, IProgressSink progress)
        {
            LoadResult load = ConfigurationLoader.LoadDirectory(Host.BoqConfigFolder);
            if (load.Configuration == null || load.HasErrors)
            {
                s.Notes.Add("Métré non lu : configuration du BOQ invalide (" + string.Join(" ; ", load.Issues.Select(i => i.Message).Take(3)) + ").");
                return;
            }
            var request = new ExtractionRequest { Scope = new AnalysisScope(), CollectAuditFacts = false };
            ExtractionReport report = ModelExtractor.Extract(doc, load.Configuration.Extraction ?? new ExtractionSettings(), load.Configuration.SteelProfiles, request, progress);
            s.Quantities = report.Quantities.ToList();
            s.Notes.Add("Métré : règles d'extraction par défaut du BOQ (les réglages du métré propres à un projet BOQ ne sont pas repris).");
        }

        private static TrackedElement Describe(Document doc, Element e, WorksetTable worksets)
        {
            var t = new TrackedElement
            {
                UniqueId = e.UniqueId,
                Id = e.Id.Value,
                Kind = TrackedKinds.Instance,
                Category = e.Category.Name,
                CategoryCode = e.Category.BuiltInCategory.ToString(),
                Level = LevelName(doc, e)
            };
            ElementType type = doc.GetElement(e.GetTypeId()) as ElementType;
            if (e is FamilyInstance fi && fi.Symbol != null)
            {
                t.Family = fi.Symbol.FamilyName;
                t.Type = fi.Symbol.Name;
            }
            else
            {
                t.Family = type?.FamilyName;
                t.Type = type?.Name ?? e.Name;
            }
            if (worksets != null)
            {
                try { t.Workset = worksets.GetWorkset(e.WorksetId)?.Name; } catch (Exception) { }
            }
            ReadLocation(e, t);
            try
            {
                BoundingBoxXYZ box = e.get_BoundingBox(null);
                if (box != null)
                    t.Box = new[] { Mm(box.Min.X), Mm(box.Min.Y), Mm(box.Min.Z), Mm(box.Max.X), Mm(box.Max.Y), Mm(box.Max.Z) };
            }
            catch (Exception) { }
            t.Parameters = ReadParameters(e);
            return t;
        }

        private static TrackedElement DescribeType(ElementType type) => new TrackedElement
        {
            UniqueId = type.UniqueId,
            Id = type.Id.Value,
            Kind = TrackedKinds.Type,
            Category = type.Category.Name,
            CategoryCode = type.Category.BuiltInCategory.ToString(),
            Family = type.FamilyName,
            Type = type.Name,
            Parameters = ReadParameters(type)
        };

        private static void ReadLocation(Element e, TrackedElement t)
        {
            try
            {
                switch (e.Location)
                {
                    case LocationPoint p:
                        t.Location = new[] { Mm(p.Point.X), Mm(p.Point.Y), Mm(p.Point.Z) };
                        try { t.Rotation = Math.Round(p.Rotation * 180.0 / Math.PI, 2); } catch (Exception) { }
                        break;
                    case LocationCurve c when c.Curve != null && c.Curve.IsBound:
                        XYZ a = c.Curve.GetEndPoint(0), b = c.Curve.GetEndPoint(1);
                        t.Location = new[] { Mm(a.X), Mm(a.Y), Mm(a.Z), Mm(b.X), Mm(b.Y), Mm(b.Z) };
                        break;
                }
            }
            catch (Exception) { }
        }

        private static string LevelName(Document doc, Element e)
        {
            try
            {
                if (e.LevelId != null && e.LevelId != ElementId.InvalidElementId && doc.GetElement(e.LevelId) is Level l) return l.Name;
            }
            catch (Exception) { }
            foreach (BuiltInParameter bip in new[] { BuiltInParameter.SCHEDULE_LEVEL_PARAM, BuiltInParameter.FAMILY_LEVEL_PARAM, BuiltInParameter.INSTANCE_REFERENCE_LEVEL_PARAM, BuiltInParameter.WALL_BASE_CONSTRAINT })
            {
                try
                {
                    Parameter p = e.get_Parameter(bip);
                    if (p != null && p.HasValue && p.AsElementId() != ElementId.InvalidElementId && doc.GetElement(p.AsElementId()) is Level l) return l.Name;
                }
                catch (Exception) { }
            }
            return null;
        }

        /// <summary>Parametres : nom affiche -&gt; valeur affichee (unites du projet). Noms en double : « (2) », « (3) ».</summary>
        private static Dictionary<string, string> ReadParameters(Element e)
        {
            var map = new Dictionary<string, string>(StringComparer.Ordinal);
            var list = new List<Parameter>();
            foreach (Parameter p in e.Parameters) list.Add(p);
            foreach (Parameter p in list.OrderBy(x => x.Definition?.Name, StringComparer.Ordinal).ThenBy(x => x.Id.Value))
            {
                string name = p.Definition?.Name;
                if (string.IsNullOrWhiteSpace(name)) continue;
                string value;
                try
                {
                    if (!p.HasValue) value = null;
                    else if (p.StorageType == StorageType.String) value = p.AsString();
                    else value = p.AsValueString() ?? (p.StorageType == StorageType.ElementId ? p.AsElementId().Value.ToString(System.Globalization.CultureInfo.InvariantCulture) : null);
                }
                catch (Exception) { value = null; }
                string key = name;
                for (int i = 2; map.ContainsKey(key); i++) key = name + " (" + i + ")";
                map[key] = value ?? string.Empty;
            }
            return map;
        }

        private static double Mm(double feet) => Math.Round(feet * MmPerFoot, 1);
    }
}

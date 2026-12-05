using System;
using System.Collections.Generic;
using System.Linq;
using Autodesk.Revit.DB;
using DanCI.BOQ.Core.Extraction;
using DanCI.Planning.Core;

namespace DanCI.Planning.Addin.Revit
{
    /// <summary>Ce que la fenetre propose pour construire les regles : niveaux, categories, phases presents.</summary>
    internal sealed class ModelChoices
    {
        public List<string> Levels { get; } = new List<string>();
        /// <summary>(BuiltInCategory, nom affiche) des categories presentes.</summary>
        public List<(string Code, string Name)> Categories { get; } = new List<(string, string)>();
        public List<string> Phases { get; } = new List<string>();
    }

    /// <summary>Lit les elements de modele (LECTURE SEULE) : categorie, niveau, phase de creation, parametres demandes.</summary>
    internal static class ElementReader
    {
        private static readonly BuiltInParameter[] LevelParameters =
        {
            BuiltInParameter.SCHEDULE_LEVEL_PARAM, BuiltInParameter.FAMILY_LEVEL_PARAM, BuiltInParameter.INSTANCE_REFERENCE_LEVEL_PARAM,
            BuiltInParameter.WALL_BASE_CONSTRAINT, BuiltInParameter.LEVEL_PARAM, BuiltInParameter.STAIRS_BASE_LEVEL_PARAM,
            BuiltInParameter.ROOF_BASE_LEVEL_PARAM, BuiltInParameter.FAMILY_BASE_LEVEL_PARAM
        };

        public static List<ModelElementInfo> Read(Document doc, IEnumerable<string> parameterNames, ModelChoices choices, IProgressSink progress)
        {
            progress = progress ?? NoProgress.Instance;
            var names = (parameterNames ?? Enumerable.Empty<string>()).Where(n => !string.IsNullOrWhiteSpace(n)).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
            var levelNames = new FilteredElementCollector(doc).OfClass(typeof(Level)).Cast<Level>().OrderBy(l => l.Elevation).ToList();
            var phases = new Dictionary<long, string>();
            foreach (Phase p in doc.Phases) phases[p.Id.Value] = p.Name;
            choices?.Levels.AddRange(levelNames.Select(l => l.Name));
            choices?.Phases.AddRange(phases.Values);

            var elements = new FilteredElementCollector(doc).WhereElementIsNotElementType().WhereElementIsViewIndependent()
                .Where(e => e.Category != null && e.Category.CategoryType == CategoryType.Model && !(e is View) && !(e is RevitLinkInstance) && !(e is ImportInstance)
                            && e.Category.BuiltInCategory != BuiltInCategory.OST_Cameras && e.Category.BuiltInCategory != BuiltInCategory.OST_SketchLines
                            && e.Category.BuiltInCategory != BuiltInCategory.OST_Rooms && e.Category.BuiltInCategory != BuiltInCategory.OST_Areas
                            && HasGeometry(e))
                .ToList();
            var result = new List<ModelElementInfo>(elements.Count);
            var categories = new Dictionary<string, string>();
            for (int i = 0; i < elements.Count; i++)
            {
                if (i % 500 == 0)
                {
                    progress.Cancellation.ThrowIfCancellationRequested();
                    progress.Report("Lecture des éléments", i, elements.Count);
                }
                Element e = elements[i];
                string bic = e.Category.BuiltInCategory.ToString();
                categories[bic] = e.Category.Name;
                var info = new ModelElementInfo
                {
                    UniqueId = e.UniqueId,
                    Id = e.Id.Value,
                    Category = bic,
                    CategoryName = e.Category.Name,
                    Level = LevelOf(doc, e),
                    PhaseCreated = e.CreatedPhaseId != null && phases.TryGetValue(e.CreatedPhaseId.Value, out string ph) ? ph : null,
                    Label = Label(doc, e)
                };
                foreach (string n in names)
                {
                    string v = Value(e.LookupParameter(n));
                    if (v == null)
                    {
                        Element type = doc.GetElement(e.GetTypeId());
                        v = Value(type?.LookupParameter(n));
                    }
                    if (v != null) info.Parameters[n] = v;
                }
                result.Add(info);
            }
            choices?.Categories.AddRange(categories.OrderBy(kv => kv.Value).Select(kv => (kv.Key, kv.Value)));
            progress.Report("Terminé", elements.Count, elements.Count);
            return result;
        }

        /// <summary>Elements reellement construits (avec une boite englobante) : pas de lignes de reference, centres de pieces...</summary>
        private static bool HasGeometry(Element e)
        {
            try { return e.get_BoundingBox(null) != null; }
            catch (Exception) { return false; }
        }

        private static string LevelOf(Document doc, Element e)
        {
            ElementId id = e.LevelId;
            if (id == null || id == ElementId.InvalidElementId)
            {
                foreach (BuiltInParameter bip in LevelParameters)
                {
                    Parameter p = e.get_Parameter(bip);
                    if (p != null && p.StorageType == StorageType.ElementId && p.AsElementId() != ElementId.InvalidElementId)
                    {
                        id = p.AsElementId();
                        break;
                    }
                }
            }
            return id == null || id == ElementId.InvalidElementId ? null : doc.GetElement(id)?.Name;
        }

        private static string Label(Document doc, Element e)
        {
            string label = e.Category?.Name ?? e.GetType().Name;
            try
            {
                Element type = doc.GetElement(e.GetTypeId());
                if (type is FamilySymbol fs) label += " : " + fs.FamilyName + " : " + fs.Name;
                else if (type != null) label += " : " + type.Name;
            }
            catch (Exception) { }
            return label;
        }

        private static string Value(Parameter p)
        {
            if (p == null || !p.HasValue) return null;
            try
            {
                string s = p.StorageType == StorageType.String ? p.AsString() : p.AsValueString();
                return string.IsNullOrWhiteSpace(s) ? null : s.Trim();
            }
            catch (Exception)
            {
                return null;
            }
        }
    }
}

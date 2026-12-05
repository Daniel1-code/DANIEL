using System;
using System.Collections.Generic;
using System.Linq;
using Autodesk.Revit.DB;
using Autodesk.Revit.UI;

namespace DanCI.ChangeTracker.Addin.Revit
{
    /// <summary>
    /// Montre les modifications dans Revit : selection, ou couleurs dans la vue active (vert = ajoute, orange = modifie).
    /// Les couleurs sont des remplacements graphiques de la VUE (une transaction, annulable par Ctrl+Z), jamais une
    /// modification des elements. Les elements supprimes n'existent plus dans la maquette : ils ne peuvent pas etre montres.
    /// </summary>
    internal static class ModelHighlighter
    {
        private static readonly Color Added = new Color(46, 189, 107);
        private static readonly Color Modified = new Color(255, 152, 0);

        /// <summary>Elements colores par Change Tracker, par vue (pour les effacer ensuite).</summary>
        private static readonly Dictionary<string, HashSet<long>> Colored = new Dictionary<string, HashSet<long>>();

        /// <summary>Elements de la maquette ouverte correspondant aux UniqueId (ceux qui existent encore).</summary>
        public static List<ElementId> Resolve(Document doc, IEnumerable<string> uniqueIds)
        {
            var ids = new List<ElementId>();
            foreach (string uid in uniqueIds.Where(u => !string.IsNullOrWhiteSpace(u)).Distinct())
            {
                Element e = doc.GetElement(uid);
                if (e != null) ids.Add(e.Id);
            }
            return ids;
        }

        public static int Select(UIDocument uidoc, IEnumerable<string> uniqueIds)
        {
            List<ElementId> ids = Resolve(uidoc.Document, uniqueIds);
            uidoc.Selection.SetElementIds(ids);
            if (ids.Count > 0)
            {
                try { uidoc.ShowElements(ids); } catch (Exception) { }
            }
            return ids.Count;
        }

        /// <summary>Colore dans la vue active ; renvoie le nombre d'elements colores. Leve une exception claire si la vue ne le permet pas.</summary>
        public static int Color(UIDocument uidoc, IEnumerable<string> added, IEnumerable<string> modified)
        {
            Document doc = uidoc.Document;
            View view = doc.ActiveView;
            if (view == null || view.IsTemplate || view is ViewSheet || view is ViewSchedule)
                throw new InvalidOperationException("view");
            ElementId solid = new FilteredElementCollector(doc).OfClass(typeof(FillPatternElement)).Cast<FillPatternElement>()
                .FirstOrDefault(f => f.GetFillPattern().IsSolidFill)?.Id ?? ElementId.InvalidElementId;
            List<ElementId> a = Resolve(doc, added), m = Resolve(doc, modified);
            string key = Key(doc, view);
            if (!Colored.TryGetValue(key, out HashSet<long> set)) Colored[key] = set = new HashSet<long>();
            using (var t = new Transaction(doc, "DanCI Change Tracker — couleurs"))
            {
                t.Start();
                foreach (var (ids, color) in new[] { (a, Added), (m, Modified) })
                {
                    OverrideGraphicSettings ogs = Settings(color, solid);
                    foreach (ElementId id in ids)
                    {
                        view.SetElementOverrides(id, ogs);
                        set.Add(id.Value);
                    }
                }
                t.Commit();
            }
            return a.Count + m.Count;
        }

        /// <summary>Retire les couleurs posees par Change Tracker dans la vue active.</summary>
        public static int Clear(UIDocument uidoc)
        {
            Document doc = uidoc.Document;
            View view = doc.ActiveView;
            string key = Key(doc, view);
            if (view == null || !Colored.TryGetValue(key, out HashSet<long> set) || set.Count == 0) return 0;
            int n = 0;
            using (var t = new Transaction(doc, "DanCI Change Tracker — effacer les couleurs"))
            {
                t.Start();
                foreach (long v in set)
                {
                    var id = new ElementId(v);
                    if (doc.GetElement(id) == null) continue;
                    view.SetElementOverrides(id, new OverrideGraphicSettings());
                    n++;
                }
                t.Commit();
            }
            set.Clear();
            return n;
        }

        private static string Key(Document doc, View view) => (doc.PathName ?? doc.Title) + "|" + view?.UniqueId;

        private static OverrideGraphicSettings Settings(Color c, ElementId solid)
        {
            var o = new OverrideGraphicSettings();
            o.SetProjectionLineColor(c);
            o.SetCutLineColor(c);
            if (solid != ElementId.InvalidElementId)
            {
                o.SetSurfaceForegroundPatternId(solid);
                o.SetSurfaceForegroundPatternColor(c);
                o.SetCutForegroundPatternId(solid);
                o.SetCutForegroundPatternColor(c);
            }
            return o;
        }
    }
}

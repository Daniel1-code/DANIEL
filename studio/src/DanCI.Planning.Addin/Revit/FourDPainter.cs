using System;
using System.Collections.Generic;
using System.Linq;
using Autodesk.Revit.DB;
using Autodesk.Revit.UI;
using DanCI.Planning.Core;

namespace DanCI.Planning.Addin.Revit
{
    /// <summary>
    /// 4D dans la vue active : remplacements graphiques de la VUE (une transaction, annulable par Ctrl+Z), jamais une
    /// modification des elements. Termine = vert, en cours = orange, en retard = rouge, a venir = bleu tres transparent.
    /// Les elements non rattaches gardent leur aspect.
    /// </summary>
    internal static class FourDPainter
    {
        private static readonly Dictionary<FourDState, Color> Colors = new Dictionary<FourDState, Color>
        {
            [FourDState.Done] = new Color(46, 160, 90),
            [FourDState.InProgress] = new Color(255, 152, 0),
            [FourDState.Late] = new Color(220, 50, 90),
            [FourDState.NotStarted] = new Color(120, 160, 220)
        };

        /// <summary>Elements colores par BIM Planning, par vue (pour les effacer ensuite).</summary>
        private static readonly Dictionary<string, HashSet<long>> Painted = new Dictionary<string, HashSet<long>>();

        private static string Key(Document doc, View v) => doc.PathName + "|" + doc.Title + "|" + (v?.Id.Value ?? -1);

        public static bool CanPaint(View view) => view != null && !view.IsTemplate && !(view is ViewSheet) && !(view is ViewSchedule) && view.ViewType != ViewType.Legend
                                                  && view.ViewType != ViewType.DraftingView;

        /// <summary>Colore les elements rattaches selon leur etat ; renvoie le nombre d'elements colores.</summary>
        public static int Paint(UIDocument uidoc, Dictionary<string, FourDState> states)
        {
            Document doc = uidoc.Document;
            View view = doc.ActiveView;
            if (!CanPaint(view)) throw new InvalidOperationException("view");
            ElementId solid = new FilteredElementCollector(doc).OfClass(typeof(FillPatternElement)).Cast<FillPatternElement>()
                .FirstOrDefault(f => f.GetFillPattern().IsSolidFill)?.Id ?? ElementId.InvalidElementId;
            string key = Key(doc, view);
            if (!Painted.TryGetValue(key, out HashSet<long> set)) Painted[key] = set = new HashSet<long>();
            int n = 0;
            using (var t = new Transaction(doc, "DanCI BIM Planning — couleurs 4D"))
            {
                t.Start();
                // Les couleurs d'une date precedente sont d'abord retirees.
                foreach (long id in set) Reset(doc, view, id);
                set.Clear();
                var cache = Colors.ToDictionary(kv => kv.Key, kv => Settings(kv.Key, kv.Value, solid));
                foreach (var kv in states)
                {
                    if (!cache.TryGetValue(kv.Value, out OverrideGraphicSettings ogs)) continue;
                    Element e = doc.GetElement(kv.Key);
                    if (e == null) continue;
                    try
                    {
                        view.SetElementOverrides(e.Id, ogs);
                        set.Add(e.Id.Value);
                        n++;
                    }
                    catch (Exception) { /* element non visible ou non modifiable dans cette vue */ }
                }
                t.Commit();
            }
            return n;
        }

        public static int Clear(UIDocument uidoc)
        {
            Document doc = uidoc.Document;
            View view = doc.ActiveView;
            string key = Key(doc, view);
            if (view == null || !Painted.TryGetValue(key, out HashSet<long> set) || set.Count == 0) return 0;
            int n = set.Count;
            using (var t = new Transaction(doc, "DanCI BIM Planning — effacer les couleurs 4D"))
            {
                t.Start();
                foreach (long id in set) Reset(doc, view, id);
                t.Commit();
            }
            set.Clear();
            return n;
        }

        private static void Reset(Document doc, View view, long id)
        {
            try { view.SetElementOverrides(new ElementId(id), new OverrideGraphicSettings()); }
            catch (Exception) { }
        }

        private static OverrideGraphicSettings Settings(FourDState s, Color c, ElementId solid)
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
            if (s == FourDState.NotStarted) o.SetSurfaceTransparency(85);
            return o;
        }

        public static int Select(UIDocument uidoc, IEnumerable<string> uniqueIds)
        {
            var ids = new List<ElementId>();
            foreach (string u in uniqueIds.Distinct())
            {
                Element e = uidoc.Document.GetElement(u);
                if (e != null) ids.Add(e.Id);
            }
            uidoc.Selection.SetElementIds(ids);
            if (ids.Count > 0)
            {
                try { uidoc.ShowElements(ids); } catch (Exception) { }
            }
            return ids.Count;
        }

        /// <summary>UniqueId des elements selectionnes dans Revit.</summary>
        public static List<string> SelectedUniqueIds(UIDocument uidoc) =>
            uidoc.Selection.GetElementIds().Select(id => uidoc.Document.GetElement(id)).Where(e => e != null).Select(e => e.UniqueId).ToList();
    }
}

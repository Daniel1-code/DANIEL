using System;
using System.Collections.Generic;
using System.Linq;
using Autodesk.Revit.DB;
using Autodesk.Revit.UI;
using DanCI.BimDoctor.Core;

namespace DanCI.BimDoctor.Addin.Revit
{
    /// <summary>Actions demandees par l'utilisateur dans la fenetre : selectionner, epingler (seule modification, annulable).</summary>
    internal static class ModelActions
    {
        public static List<ElementId> Resolve(Document doc, IEnumerable<ElementFact> facts)
        {
            var ids = new List<ElementId>();
            foreach (ElementFact f in facts.Where(x => x != null))
            {
                Element e = !string.IsNullOrWhiteSpace(f.UniqueId) ? doc.GetElement(f.UniqueId) : null;
                e = e ?? doc.GetElement(new ElementId(f.Id));
                if (e != null && !ids.Contains(e.Id)) ids.Add(e.Id);
            }
            return ids;
        }

        public static int Select(UIDocument uidoc, IEnumerable<ElementFact> facts)
        {
            List<ElementId> ids = Resolve(uidoc.Document, facts);
            uidoc.Selection.SetElementIds(ids);
            if (ids.Count > 0)
            {
                try { uidoc.ShowElements(ids); } catch (Exception) { }
            }
            return ids.Count;
        }

        /// <summary>Epingle niveaux, quadrillages et instances de liens non epingles. Une transaction (Ctrl+Z).</summary>
        public static int PinDatumsAndLinks(Document doc)
        {
            var targets = new List<Element>();
            targets.AddRange(new FilteredElementCollector(doc).OfClass(typeof(Level)).Where(e => !e.Pinned));
            targets.AddRange(new FilteredElementCollector(doc).OfClass(typeof(Grid)).Where(e => !e.Pinned));
            targets.AddRange(new FilteredElementCollector(doc).OfClass(typeof(RevitLinkInstance)).Where(e => !e.Pinned));
            if (targets.Count == 0) return 0;
            int n = 0;
            using (var t = new Transaction(doc, "DanCI BIM Doctor — épingler niveaux, quadrillages et liens"))
            {
                t.Start();
                foreach (Element e in targets)
                {
                    try
                    {
                        e.Pinned = true;
                        n++;
                    }
                    catch (Exception ex)
                    {
                        Host.Log.Warn("Épingler " + e.Id + " : " + ex.Message);
                    }
                }
                t.Commit();
            }
            return n;
        }
    }
}

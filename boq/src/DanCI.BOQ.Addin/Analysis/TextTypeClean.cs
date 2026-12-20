using Autodesk.Revit.DB;

namespace DanCI.BOQ.Addin.Analysis
{
    /// <summary>
    /// 0.249.4 : les types de texte DanCI sont copies du type par defaut du projet. Si celui-ci affiche un cadre
    /// (« Afficher la bordure ») et une marge (« Décalage repère/bordure »), chaque texte DanCI herite d'un cadre et glisse
    /// de 2 mm. On les retire sur les types DanCI seulement ; le type d'origine n'est pas touche.
    /// </summary>
    internal static class TextTypeClean
    {
        private const double Mm = 1.0 / 304.8;

        public static void NoBorder(TextNoteType type)
        {
            if (type == null) return;
            Set(type, BuiltInParameter.TEXT_BOX_VISIBILITY, 0);
            Parameter off = type.get_Parameter(BuiltInParameter.LEADER_OFFSET_SHEET);
            if (off != null && !off.IsReadOnly)
            {
                try { off.Set(0.0); }
                catch (Autodesk.Revit.Exceptions.ApplicationException)
                {
                    try { off.Set(0.1 * Mm); } catch (Autodesk.Revit.Exceptions.ApplicationException) { /* marge laissee */ }
                }
            }
            Parameter w = type.get_Parameter(BuiltInParameter.TEXT_WIDTH_SCALE);
            if (w != null && !w.IsReadOnly) { try { w.Set(1.0); } catch (Autodesk.Revit.Exceptions.ApplicationException) { } }
        }

        private static void Set(Element e, BuiltInParameter bip, int v)
        {
            Parameter p = e.get_Parameter(bip);
            if (p == null || p.IsReadOnly) return;
            try { p.Set(v); } catch (Autodesk.Revit.Exceptions.ApplicationException) { }
        }
    }
}

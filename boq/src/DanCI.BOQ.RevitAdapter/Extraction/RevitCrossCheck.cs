using System.Linq;
using Autodesk.Revit.DB;
using DanCI.BOQ.Core.Extraction;
using DanCI.BOQ.Core.Model;

namespace DanCI.BOQ.RevitAdapter.Extraction
{
    /// <summary>
    /// RECOUPEMENT AVEC REVIT : comptages et longueurs faits directement par Revit (sans les regles du metre),
    /// avec les memes filtres de portee, de phase et d'options que l'analyse. Modele hote seulement.
    /// </summary>
    internal static class RevitCrossCheck
    {
        private static readonly BuiltInCategory[] Counted =
        {
            BuiltInCategory.OST_Doors, BuiltInCategory.OST_Windows, BuiltInCategory.OST_StructuralColumns, BuiltInCategory.OST_StructuralFraming,
            BuiltInCategory.OST_StructuralFoundation, BuiltInCategory.OST_PlumbingFixtures
        };

        private static readonly BuiltInCategory[] Linear = { BuiltInCategory.OST_PipeCurves };

        public static void Collect(ElementDescriber describer, ExtractionReport report)
        {
            Document doc = describer.Document;
            foreach (BuiltInCategory c in Counted)
            {
                int n = new FilteredElementCollector(doc).OfCategory(c).WhereElementIsNotElementType()
                    .Where(e => !(e is FamilyInstance fi && fi.SuperComponent != null))
                    .Count(e => Keep(describer, e));
                report.RevitTotals[RevitValues.CountKey(c.ToString())] = n;
            }
            foreach (BuiltInCategory c in Linear)
            {
                double m = new FilteredElementCollector(doc).OfCategory(c).WhereElementIsNotElementType()
                    .Where(e => Keep(describer, e))
                    .Select(e => e.get_Parameter(BuiltInParameter.CURVE_ELEM_LENGTH))
                    .Where(p => p != null && p.HasValue).Sum(p => RevitUnits.ToMeters(p.AsDouble()));
                report.RevitTotals[RevitValues.LengthKey(c.ToString())] = m;
            }
        }

        private static bool Keep(ElementDescriber d, Element e) =>
            !d.ShouldSkip(e, out _) && !(d.PhaseAllows(e, out string status, out _) && status == PhaseStatus.Demolished);
    }
}

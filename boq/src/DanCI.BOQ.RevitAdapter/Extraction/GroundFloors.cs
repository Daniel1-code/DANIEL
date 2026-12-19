using System.Collections.Generic;
using System.Linq;
using Autodesk.Revit.DB;
using DanCI.BOQ.Core.Extraction;
using DanCI.BOQ.Core.Rules;

namespace DanCI.BOQ.RevitAdapter.Extraction
{
    /// <summary>
    /// Sols poses sur le terrain (dallages) : type reconnu (coffrage.typesSurTerrePlein) ou sol du PREMIER niveau
    /// (le plus bas portant des sols, coffrage.solsPremierNiveauSurTerrePlein), hors sols reperes au-dessus du
    /// terrain (GroundReference.ElevatedFloors). Sous-face non coffree (rives seulement) ; pas d'armatures par
    /// ratio si dallages.sansArmatures. Lecture seule.
    /// </summary>
    internal static class GroundFloors
    {
        public static HashSet<long> OnGrade(Document doc, ExtractionSettings settings, ISet<long> elevatedFloors)
        {
            var result = new HashSet<long>();
            if (doc == null || settings == null) return result;
            List<Floor> floors = new FilteredElementCollector(doc).OfCategory(BuiltInCategory.OST_Floors)
                .WhereElementIsNotElementType().OfType<Floor>().ToList();
            PatternList types = settings.Formwork?.SlabOnGradeTypes;
            ElementId lowest = null;
            if (settings.Formwork?.LowestLevelFloorsOnGrade == true)
            {
                lowest = floors.Select(f => f.LevelId).Distinct().Select(id => doc.GetElement(id) as Level)
                    .Where(l => l != null).OrderBy(l => l.Elevation).FirstOrDefault()?.Id;
            }
            foreach (Floor f in floors)
            {
                string typeName = doc.GetElement(f.GetTypeId())?.Name;
                bool byType = types != null && !types.IsEmpty && types.IsMatch(typeName ?? string.Empty);
                bool byLevel = lowest != null && f.LevelId == lowest && (elevatedFloors == null || !elevatedFloors.Contains(f.Id.Value));
                if (byType || byLevel) result.Add(f.Id.Value);
            }
            return result;
        }
    }
}

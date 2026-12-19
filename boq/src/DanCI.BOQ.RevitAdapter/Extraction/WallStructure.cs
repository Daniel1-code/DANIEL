using Autodesk.Revit.DB;
using DanCI.BOQ.Core.Extraction;

namespace DanCI.BOQ.RevitAdapter.Extraction
{
    /// <summary>Mur structurel (pied-droit, voile porteur) ou mur architectural, d'apres Revit.</summary>
    internal static class WallStructure
    {
        public static bool IsStructural(Wall wall, WallSettings s)
        {
            if (wall == null) return false;
            bool flag = (wall.get_Parameter(BuiltInParameter.WALL_STRUCTURAL_SIGNIFICANT)?.AsInteger() ?? 0) == 1;
            bool bearing = false;
            try { bearing = wall.StructuralUsage != Autodesk.Revit.DB.Structure.StructuralWallUsage.NonBearing; }
            catch (Autodesk.Revit.Exceptions.ApplicationException) { bearing = false; }
            return WallRules.IsStructural(flag, bearing, wall.WallType?.Name, s);
        }
    }
}

using System;
using System.Collections.Generic;
using System.Linq;
using Autodesk.Revit.DB;
using DanCI.BOQ.Core.Thermal;

namespace DanCI.BOQ.RevitAdapter.Extraction
{
    /// <summary>
    /// 0.244.0 : parois de l'enveloppe pour les deperditions. LECTURE SEULE (aucune transaction).
    /// - murs de base dont le type a la fonction « Extérieur » : aire calculee par Revit (ouvertures deduites) ;
    /// - murs-rideaux de fonction « Extérieur » : aire calculee ;
    /// - toitures : aire calculee (en pente) ;
    /// - sols du niveau le plus bas portant des sols : aire calculee ;
    /// - fenetres et portes dont l'hote est un mur exterieur : largeur × hauteur.
    /// U = coefficient de transfert thermique du type dans Revit, converti en W/m².K ; null si absent.
    /// Le modele lie, les elements demolis et les variantes secondaires ne sont pas lus.
    /// </summary>
    public static class EnvelopeReader
    {
        public static List<EnvelopeItem> Read(Document doc, List<string> notes)
        {
            var items = new List<EnvelopeItem>();
            if (doc == null) return items;

            foreach (Wall w in new FilteredElementCollector(doc).OfClass(typeof(Wall)).WhereElementIsNotElementType().Cast<Wall>())
            {
                if (Skip(w) || w.WallType == null || w.IsStackedWall) continue;
                if (Function(w.WallType) != WallFunction.Exterior) continue;
                bool curtain = w.WallType.Kind == WallKind.Curtain;
                if (w.WallType.Kind != WallKind.Basic && !curtain) continue;
                double a = Area(w);
                if (a <= 0) continue;
                items.Add(new EnvelopeItem
                {
                    ElementId = w.Id.Value, Kind = curtain ? EnvelopeKind.CurtainWall : EnvelopeKind.Wall, TypeName = w.WallType.Name,
                    Level = LevelName(doc, w.LevelId), AreaM2 = a, URevit = UOf(w.WallType),
                    AreaSource = curtain ? "aire Revit du mur-rideau" : "aire Revit du mur (ouvertures déduites)"
                });
            }

            foreach (Element r in new FilteredElementCollector(doc).OfCategory(BuiltInCategory.OST_Roofs).WhereElementIsNotElementType())
            {
                if (Skip(r) || !(r is RoofBase)) continue;
                double a = Area(r);
                if (a <= 0) continue;
                ElementType t = doc.GetElement(r.GetTypeId()) as ElementType;
                items.Add(new EnvelopeItem
                {
                    ElementId = r.Id.Value, Kind = EnvelopeKind.Roof, TypeName = t?.Name ?? "(sans type)",
                    Level = LevelName(doc, r.LevelId), AreaM2 = a, URevit = UOf(t), AreaSource = "aire Revit de la toiture (en pente)"
                });
            }

            List<Floor> floors = new FilteredElementCollector(doc).OfCategory(BuiltInCategory.OST_Floors).WhereElementIsNotElementType()
                .OfType<Floor>().Where(f => !Skip(f)).ToList();
            ElementId lowest = floors.Select(f => f.LevelId).Distinct().Select(id => doc.GetElement(id) as Level)
                .Where(l => l != null).OrderBy(l => l.Elevation).FirstOrDefault()?.Id;
            foreach (Floor f in floors.Where(f => lowest != null && f.LevelId == lowest))
            {
                double a = Area(f);
                if (a <= 0) continue;
                ElementType t = doc.GetElement(f.GetTypeId()) as ElementType;
                items.Add(new EnvelopeItem
                {
                    ElementId = f.Id.Value, Kind = EnvelopeKind.Floor, TypeName = t?.Name ?? "(sans type)",
                    Level = LevelName(doc, f.LevelId), AreaM2 = a, URevit = UOf(t), AreaSource = "aire Revit du sol du niveau le plus bas"
                });
            }

            Openings(doc, items, BuiltInCategory.OST_Windows, EnvelopeKind.Window, BuiltInParameter.WINDOW_WIDTH, BuiltInParameter.WINDOW_HEIGHT, notes);
            Openings(doc, items, BuiltInCategory.OST_Doors, EnvelopeKind.Door, BuiltInParameter.DOOR_WIDTH, BuiltInParameter.DOOR_HEIGHT, notes);
            return items;
        }

        private static void Openings(Document doc, List<EnvelopeItem> items, BuiltInCategory cat, EnvelopeKind kind,
            BuiltInParameter width, BuiltInParameter height, List<string> notes)
        {
            int noSize = 0;
            foreach (FamilyInstance fi in new FilteredElementCollector(doc).OfCategory(cat).WhereElementIsNotElementType().OfType<FamilyInstance>())
            {
                if (Skip(fi) || !(fi.Host is Wall host) || host.WallType == null) continue;
                if (host.WallType.Kind != WallKind.Basic || Function(host.WallType) != WallFunction.Exterior) continue;
                double? w = Length(fi, width, BuiltInParameter.FAMILY_WIDTH_PARAM, BuiltInParameter.GENERIC_WIDTH);
                double? h = Length(fi, height, BuiltInParameter.FAMILY_HEIGHT_PARAM, BuiltInParameter.GENERIC_HEIGHT);
                if (!w.HasValue || !h.HasValue) { noSize++; continue; }
                FamilySymbol s = fi.Symbol;
                ElementId level = fi.LevelId != ElementId.InvalidElementId ? fi.LevelId : host.LevelId;
                items.Add(new EnvelopeItem
                {
                    ElementId = fi.Id.Value, Kind = kind,
                    TypeName = s == null ? "(sans type)" : s.FamilyName + " : " + s.Name,
                    Level = LevelName(doc, level), AreaM2 = Math.Round(w.Value * h.Value, 4), URevit = UOf(s),
                    AreaSource = "largeur × hauteur de la famille"
                });
            }
            if (noSize > 0) notes?.Add(noSize + " " + (kind == EnvelopeKind.Window ? "fenêtre(s)" : "porte(s)") + " extérieure(s) sans largeur ou hauteur lisible : non comptée(s).");
        }

        private static bool Skip(Element e)
        {
            if (e == null || e.Category == null) return true;
            if (e.DemolishedPhaseId != null && e.DemolishedPhaseId != ElementId.InvalidElementId) return true;
            DesignOption o = e.DesignOption;
            return o != null && !o.IsPrimary;
        }

        private static WallFunction Function(WallType type)
        {
            Parameter p = type.get_Parameter(BuiltInParameter.FUNCTION_PARAM);
            return p != null && p.HasValue && p.StorageType == StorageType.Integer ? (WallFunction)p.AsInteger() : WallFunction.Interior;
        }

        private static double Area(Element e)
        {
            Parameter p = e.get_Parameter(BuiltInParameter.HOST_AREA_COMPUTED);
            if (p == null || !p.HasValue || p.StorageType != StorageType.Double) return 0;
            return Math.Round(RevitUnits.ToSquareMeters(p.AsDouble()), 4);
        }

        /// <summary>Longueur en metres, lue sur l'instance puis sur le type.</summary>
        private static double? Length(Element e, params BuiltInParameter[] candidates)
        {
            Element type = e.Document.GetElement(e.GetTypeId());
            foreach (BuiltInParameter bip in candidates)
            {
                foreach (Element source in new[] { e, type })
                {
                    Parameter p = source?.get_Parameter(bip);
                    if (p != null && p.HasValue && p.StorageType == StorageType.Double && p.AsDouble() > 1e-6) return RevitUnits.ToMeters(p.AsDouble());
                }
            }
            return null;
        }

        /// <summary>
        /// U du type (W/m².K) : proprietes thermiques du type (murs, sols, toits : calculees par Revit a partir des couches ;
        /// fenetres, portes : valeurs de la famille). null si absent ou hors plage.
        /// </summary>
        private static decimal? UOf(Element type)
        {
            double? raw = null;
            try
            {
                if (type is WallType wt) raw = wt.ThermalProperties?.HeatTransferCoefficient;
                else if (type is FloorType ft) raw = ft.ThermalProperties?.HeatTransferCoefficient;
                else if (type is RoofType rt) raw = rt.ThermalProperties?.HeatTransferCoefficient;
                else if (type is FamilySymbol fs) raw = fs.GetThermalProperties()?.HeatTransferCoefficient;
            }
            catch (Autodesk.Revit.Exceptions.ApplicationException)
            {
                raw = null;
            }
            if (!raw.HasValue) return null;
            double u = UnitUtils.ConvertFromInternalUnits(raw.Value, UnitTypeId.WattsPerSquareMeterKelvin);
            if (double.IsNaN(u) || double.IsInfinity(u) || u <= 0.001 || u > 50) return null;
            return Math.Round((decimal)u, 3);
        }

        private static string LevelName(Document doc, ElementId id) =>
            id == null || id == ElementId.InvalidElementId ? string.Empty : (doc.GetElement(id) as Level)?.Name ?? string.Empty;
    }
}

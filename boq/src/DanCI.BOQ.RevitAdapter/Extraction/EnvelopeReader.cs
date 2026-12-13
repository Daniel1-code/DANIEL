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
        public static List<EnvelopeItem> Read(Document doc, List<string> notes) => ReadModel(doc, notes).Items;

        /// <summary>0.245.0 : parois avec couches, orientation, g, et longueurs des liaisons (ponts thermiques).</summary>
        public static EnvelopeModel ReadModel(Document doc, List<string> notes)
        {
            var model = new EnvelopeModel();
            var items = model.Items;
            if (doc == null) return model;
            var layerCache = new Dictionary<long, List<EnvelopeLayer>>();
            var walls = new List<(Wall Wall, double LengthM, double Bottom, double Top, BoundingBoxXYZ Box)>();
            double north = 0;
            try { north = doc.ActiveProjectLocation?.GetProjectPosition(XYZ.Zero)?.Angle ?? 0; }
            catch (Autodesk.Revit.Exceptions.ApplicationException) { north = 0; }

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
                    AreaSource = curtain ? "aire Revit du mur-rideau" : "aire Revit du mur (ouvertures déduites)",
                    Layers = Layers(doc, w.WallType, layerCache)
                });
                if (!curtain)
                {
                    BoundingBoxXYZ box = w.get_BoundingBox(null);
                    double len = (w.Location as LocationCurve)?.Curve?.Length ?? 0;
                    if (box != null && len > 0) walls.Add((w, RevitUnits.ToMeters(len), box.Min.Z, box.Max.Z, box));
                }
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
                    Level = LevelName(doc, r.LevelId), AreaM2 = a, URevit = UOf(t), AreaSource = "aire Revit de la toiture (en pente)",
                    Layers = Layers(doc, t as HostObjAttributes, layerCache)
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
                    Level = LevelName(doc, f.LevelId), AreaM2 = a, URevit = UOf(t), AreaSource = "aire Revit du sol du niveau le plus bas",
                    Layers = Layers(doc, t as HostObjAttributes, layerCache)
                });
            }

            Openings(doc, items, BuiltInCategory.OST_Windows, EnvelopeKind.Window, BuiltInParameter.WINDOW_WIDTH, BuiltInParameter.WINDOW_HEIGHT, notes, north);
            Openings(doc, items, BuiltInCategory.OST_Doors, EnvelopeKind.Door, BuiltInParameter.DOOR_WIDTH, BuiltInParameter.DOOR_HEIGHT, notes, north);
            Junctions(doc, model, walls, floors, lowest);
            if (notes != null) notes.AddRange(model.Notes);
            return model;
        }

        /// <summary>
        /// Longueurs des liaisons, mesurees dans la maquette (lecture seule) :
        /// - tour des fenetres et portes exterieures = 2 × (largeur + hauteur) ;
        /// - plancher bas : murs exterieurs dont le pied est au niveau le plus bas (± 0,5 m) ;
        /// - planchers intermediaires : murs exterieurs traverses par un niveau portant des sols ;
        /// - toiture : murs exterieurs dont le haut est a moins de 1 m du bas d'une toiture qui les recouvre (estimation).
        /// </summary>
        private static void Junctions(Document doc, EnvelopeModel model, List<(Wall Wall, double LengthM, double Bottom, double Top, BoundingBoxXYZ Box)> walls,
            List<Floor> floors, ElementId lowest)
        {
            double perimeter = model.Items.Where(i => i.Kind == EnvelopeKind.Window || i.Kind == EnvelopeKind.Door).Sum(i => 2 * (i.WidthM + i.HeightM));
            if (perimeter > 0) model.Junctions.Add(new ThermalJunction { Kind = JunctionKind.Openings, LengthM = Math.Round(perimeter, 2), Source = "2 × (largeur + hauteur) des fenêtres et portes extérieures" });

            double tol = UnitUtils.ConvertToInternalUnits(0.5, UnitTypeId.Meters);
            double inside = UnitUtils.ConvertToInternalUnits(0.1, UnitTypeId.Meters);
            Level low = lowest != null ? doc.GetElement(lowest) as Level : null;
            if (low != null)
            {
                double z = low.ProjectElevation;
                double l = walls.Where(w => Math.Abs(w.Bottom - z) <= tol).Sum(w => w.LengthM);
                if (l > 0) model.Junctions.Add(new ThermalJunction { Kind = JunctionKind.GroundFloor, LengthM = Math.Round(l, 2), Source = "murs extérieurs posés au niveau « " + low.Name + " »" });
            }
            var floorLevels = floors.Select(f => f.LevelId).Where(id => id != lowest).Distinct().Select(id => doc.GetElement(id) as Level).Where(lv => lv != null).ToList();
            double mid = 0;
            foreach (Level lv in floorLevels)
            {
                double z = lv.ProjectElevation;
                mid += walls.Where(w => w.Bottom < z - inside && w.Top > z + inside).Sum(w => w.LengthM);
            }
            if (mid > 0) model.Junctions.Add(new ThermalJunction { Kind = JunctionKind.IntermediateFloor, LengthM = Math.Round(mid, 2), Source = "murs extérieurs traversés par " + floorLevels.Count + " niveau(x) portant des sols" });

            double near = UnitUtils.ConvertToInternalUnits(1.0, UnitTypeId.Meters);
            var roofs = new FilteredElementCollector(doc).OfCategory(BuiltInCategory.OST_Roofs).WhereElementIsNotElementType()
                .Where(r => r is RoofBase && !Skip(r)).Select(r => r.get_BoundingBox(null)).Where(b => b != null).ToList();
            double top = walls.Where(w => roofs.Any(b => Math.Abs(w.Top - b.Min.Z) <= near &&
                                                          w.Box.Max.X > b.Min.X && w.Box.Min.X < b.Max.X && w.Box.Max.Y > b.Min.Y && w.Box.Min.Y < b.Max.Y))
                              .Sum(w => w.LengthM);
            if (top > 0) model.Junctions.Add(new ThermalJunction { Kind = JunctionKind.Roof, LengthM = Math.Round(top, 2), Source = "murs extérieurs arrêtés sous une toiture (estimation)" });
        }

        /// <summary>Couches du type compose (epaisseur, materiau, λ de l'actif thermique Revit). Cache par type.</summary>
        private static List<EnvelopeLayer> Layers(Document doc, HostObjAttributes type, Dictionary<long, List<EnvelopeLayer>> cache)
        {
            if (type == null) return new List<EnvelopeLayer>();
            if (cache.TryGetValue(type.Id.Value, out List<EnvelopeLayer> done)) return done;
            var result = new List<EnvelopeLayer>();
            try
            {
                CompoundStructure cs = type.GetCompoundStructure();
                if (cs != null)
                {
                    foreach (CompoundStructureLayer layer in cs.GetLayers())
                    {
                        if (layer.Width <= 1e-9) continue;
                        Material m = layer.MaterialId != ElementId.InvalidElementId ? doc.GetElement(layer.MaterialId) as Material : null;
                        result.Add(new EnvelopeLayer { Material = m?.Name ?? string.Empty, ThicknessM = Math.Round(RevitUnits.ToMeters(layer.Width), 4), LambdaRevit = Lambda(doc, m) });
                    }
                }
            }
            catch (Autodesk.Revit.Exceptions.ApplicationException)
            {
                result.Clear();
            }
            cache[type.Id.Value] = result;
            return result;
        }

        /// <summary>Conductivite (W/m.K) de l'actif thermique du materiau ; null si absent.</summary>
        private static decimal? Lambda(Document doc, Material m)
        {
            if (m == null || m.ThermalAssetId == ElementId.InvalidElementId) return null;
            try
            {
                ThermalAsset asset = (doc.GetElement(m.ThermalAssetId) as PropertySetElement)?.GetThermalAsset();
                if (asset == null) return null;
                double k = UnitUtils.ConvertFromInternalUnits(asset.ThermalConductivity, UnitTypeId.WattsPerMeterKelvin);
                if (double.IsNaN(k) || double.IsInfinity(k) || k <= 0.001 || k > 500) return null;
                return Math.Round((decimal)k, 4);
            }
            catch (Autodesk.Revit.Exceptions.ApplicationException)
            {
                return null;
            }
        }

        private static void Openings(Document doc, List<EnvelopeItem> items, BuiltInCategory cat, EnvelopeKind kind,
            BuiltInParameter width, BuiltInParameter height, List<string> notes, double north)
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
                    AreaSource = "largeur × hauteur de la famille",
                    WidthM = Math.Round(w.Value, 3), HeightM = Math.Round(h.Value, 3),
                    AzimuthDeg = Azimuth(host, north), GRevit = GOf(s)
                });
            }
            if (noSize > 0) notes?.Add(noSize + " " + (kind == EnvelopeKind.Window ? "fenêtre(s)" : "porte(s)") + " extérieure(s) sans largeur ou hauteur lisible : non comptée(s).");
        }

        /// <summary>
        /// Orientation de la face exterieure du mur hote : degres depuis le nord GEOGRAPHIQUE (0 = nord, 90 = est),
        /// avec l'angle « nord du projet → nord géographique » de l'emplacement actif.
        /// </summary>
        private static double? Azimuth(Wall host, double north)
        {
            try
            {
                XYZ o = host.Orientation;
                if (o == null || (Math.Abs(o.X) < 1e-9 && Math.Abs(o.Y) < 1e-9)) return null;
                XYZ t = Transform.CreateRotation(XYZ.BasisZ, north).OfVector(o);
                double deg = Math.Atan2(t.X, t.Y) * 180.0 / Math.PI;
                return Math.Round((deg + 360.0) % 360.0, 1);
            }
            catch (Autodesk.Revit.Exceptions.ApplicationException)
            {
                return null;
            }
        }

        /// <summary>Facteur solaire g de la famille (0..1) ; null si absent.</summary>
        private static decimal? GOf(FamilySymbol s)
        {
            if (s == null) return null;
            try
            {
                double? g = s.GetThermalProperties()?.SolarHeatGainCoefficient;
                if (!g.HasValue || double.IsNaN(g.Value) || g.Value <= 0 || g.Value > 1) return null;
                return Math.Round((decimal)g.Value, 3);
            }
            catch (Autodesk.Revit.Exceptions.ApplicationException)
            {
                return null;
            }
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

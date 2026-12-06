using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using DanCI.BOQ.Core.Extraction;
using DanCI.BOQ.Core.Model;

namespace DanCI.BOQ.Core.Ifc
{
    /// <summary>Resultat de la lecture d'un fichier IFC.</summary>
    public sealed class IfcExtraction
    {
        public string FileName { get; set; }
        public string Schema { get; set; }
        public string ProjectName { get; set; }
        public string Application { get; set; }
        public List<ElementQuantity> Quantities { get; } = new List<ElementQuantity>();
        public List<BoqIssue> Notes { get; } = new List<BoqIssue>();
        /// <summary>Niveaux (IfcBuildingStorey) et leur cote en metres.</summary>
        public Dictionary<string, double> LevelElevations { get; } = new Dictionary<string, double>(StringComparer.Ordinal);
        public int ElementCount { get; set; }
        public int WithoutQuantities { get; set; }
    }

    /// <summary>
    /// Metre d'une maquette IFC (ArchiCAD, Tekla, Allplan, Revit…) SANS geometrie : les quantites de base
    /// exportees (Qto_*BaseQuantities, IfcElementQuantity, ou proprietes « Volume / Weight / Area » des
    /// logiciels) sont converties en quantites DanCI (memes categories et natures que l'extraction Revit),
    /// puis le BOQ, l'audit et tous les exports fonctionnent comme pour une maquette Revit.
    /// Un element sans quantite exportee est signale, jamais invente.
    /// </summary>
    public static class IfcQuantityExtractor
    {
        private static readonly CultureInfo Fr = CultureInfo.GetCultureInfo("fr-FR");

        private enum Dim { Length, Area, Volume, Mass, Count }

        private sealed class Units
        {
            public double Length = 1, Area = 1, Volume = 1, Mass = 1;
        }

        private static readonly Dictionary<string, (string Category, string Label)> Categories = new Dictionary<string, (string, string)>(StringComparer.OrdinalIgnoreCase)
        {
            { "IFCWALL", ("OST_Walls", "Murs") }, { "IFCWALLSTANDARDCASE", ("OST_Walls", "Murs") }, { "IFCWALLELEMENTEDCASE", ("OST_Walls", "Murs") },
            { "IFCSLAB", ("OST_Floors", "Sols") }, { "IFCSLABSTANDARDCASE", ("OST_Floors", "Sols") }, { "IFCSLABELEMENTEDCASE", ("OST_Floors", "Sols") },
            { "IFCCOLUMN", ("OST_StructuralColumns", "Poteaux porteurs") }, { "IFCCOLUMNSTANDARDCASE", ("OST_StructuralColumns", "Poteaux porteurs") },
            { "IFCBEAM", ("OST_StructuralFraming", "Ossature") }, { "IFCBEAMSTANDARDCASE", ("OST_StructuralFraming", "Ossature") },
            { "IFCMEMBER", ("OST_StructuralFraming", "Ossature") }, { "IFCMEMBERSTANDARDCASE", ("OST_StructuralFraming", "Ossature") },
            { "IFCFOOTING", ("OST_StructuralFoundation", "Fondations") }, { "IFCPILE", ("OST_StructuralFoundation", "Fondations") },
            { "IFCDOOR", ("OST_Doors", "Portes") }, { "IFCDOORSTANDARDCASE", ("OST_Doors", "Portes") },
            { "IFCWINDOW", ("OST_Windows", "Fenêtres") }, { "IFCWINDOWSTANDARDCASE", ("OST_Windows", "Fenêtres") },
            { "IFCSTAIR", ("OST_Stairs", "Escaliers") }, { "IFCSTAIRFLIGHT", ("OST_StairsRuns", "Volées d'escalier") },
            { "IFCROOF", ("OST_Roofs", "Toits") }, { "IFCCOVERING", ("OST_Ceilings", "Revêtements") }, { "IFCRAILING", ("OST_StairsRailing", "Garde-corps") },
            { "IFCCURTAINWALL", ("OST_Walls", "Murs-rideaux") }, { "IFCPLATE", ("OST_CurtainWallPanels", "Panneaux") },
            { "IFCREINFORCINGBAR", ("OST_Rebar", "Armatures") }, { "IFCREINFORCINGMESH", ("OST_Rebar", "Armatures") },
            { "IFCPIPESEGMENT", ("OST_PipeCurves", "Canalisations") }, { "IFCDUCTSEGMENT", ("OST_DuctCurves", "Gaines") },
            { "IFCCABLECARRIERSEGMENT", ("OST_CableTray", "Chemins de câbles") }, { "IFCFLOWSEGMENT", ("OST_PipeCurves", "Canalisations") },
            { "IFCPIPEFITTING", ("OST_PipeFitting", "Raccords de canalisation") }, { "IFCDUCTFITTING", ("OST_DuctFitting", "Raccords de gaine") },
            { "IFCSANITARYTERMINAL", ("OST_PlumbingFixtures", "Appareils sanitaires") }, { "IFCLIGHTFIXTURE", ("OST_LightingFixtures", "Luminaires") },
            { "IFCLAMP", ("OST_LightingFixtures", "Luminaires") }, { "IFCOUTLET", ("OST_ElectricalFixtures", "Prises") },
            { "IFCSWITCHINGDEVICE", ("OST_ElectricalFixtures", "Interrupteurs") }, { "IFCAIRTERMINAL", ("OST_DuctTerminal", "Bouches d'air") },
            { "IFCVALVE", ("OST_PipeAccessory", "Robinetterie") }, { "IFCFIRESUPPRESSIONTERMINAL", ("OST_Sprinklers", "Sprinkleurs") },
            { "IFCBUILDINGELEMENTPROXY", ("OST_GenericModel", "Modèles génériques") }, { "IFCSPACE", ("OST_Rooms", "Pièces") }
        };

        private static readonly string[] SteelNames = { "*acier*", "*steel*", "*s235*", "*s275*", "*s355*", "*fe360*", "*fe430*", "*metal*", "*métal*" };

        public static IfcExtraction Extract(IfcStepReader ifc, ExtractionSettings settings = null)
        {
            settings = settings ?? new ExtractionSettings();
            var result = new IfcExtraction { FileName = ifc.FileName, Schema = ifc.Schema };
            Units units = ReadUnits(ifc);

            IfcEntity project = ifc.OfType("IFCPROJECT").FirstOrDefault();
            result.ProjectName = project?.Str(5) ?? project?.Str(2); // LongName, sinon Name
            IfcEntity app = ifc.OfType("IFCAPPLICATION").FirstOrDefault();
            result.Application = app == null ? null : (app.Str(2) + " " + app.Str(1)).Trim();

            // Niveaux.
            var storeyName = new Dictionary<int, string>();
            foreach (IfcEntity s in ifc.OfType("IFCBUILDINGSTOREY"))
            {
                string name = s.Str(2) ?? s.Str(7) ?? ("Niveau #" + s.Id);
                storeyName[s.Id] = name;
                double? elev = s.Num(9);
                if (elev.HasValue && !result.LevelElevations.ContainsKey(name)) result.LevelElevations[name] = Math.Round(elev.Value * units.Length, 3);
            }

            // Element -> niveau (contenu direct, puis via l'agregat parent : volee d'escalier dans l'escalier, dalles dans le toit...).
            var level = new Dictionary<int, string>();
            foreach (IfcEntity rel in ifc.OfType("IFCRELCONTAINEDINSPATIALSTRUCTURE"))
            {
                IfcRef? st = rel.Ref(5);
                if (st == null || !storeyName.TryGetValue(st.Value.Id, out string lv)) continue;
                foreach (object o in rel.List(4)) if (o is IfcRef r) level[r.Id] = lv;
            }
            var parent = new Dictionary<int, int>();
            foreach (IfcEntity rel in ifc.OfType("IFCRELAGGREGATES", "IFCRELNESTS"))
            {
                IfcRef? whole = rel.Ref(4);
                if (whole == null) continue;
                foreach (object o in rel.List(5)) if (o is IfcRef r && !parent.ContainsKey(r.Id)) parent[r.Id] = whole.Value.Id;
            }
            string LevelOf(int id)
            {
                for (int guard = 0; guard < 10; guard++)
                {
                    if (level.TryGetValue(id, out string l)) return l;
                    if (!parent.TryGetValue(id, out id)) return null;
                }
                return null;
            }

            // Quantites et proprietes par element.
            var qty = new Dictionary<int, List<(string Name, double Value, Dim Dim, string Source)>>();
            foreach (IfcEntity rel in ifc.OfType("IFCRELDEFINESBYPROPERTIES"))
            {
                IfcEntity def = ifc.Get(rel.Ref(5));
                if (def == null) continue;
                var values = new List<(string Name, double Value, Dim Dim, string Source)>();
                if (def.Type == "IFCELEMENTQUANTITY")
                {
                    foreach (object o in def.List(5))
                    {
                        IfcEntity q = ifc.Get(o);
                        if (q == null) continue;
                        double? v = q.Num(3);
                        if (!v.HasValue) continue;
                        Dim? d = q.Type == "IFCQUANTITYLENGTH" ? Dim.Length : q.Type == "IFCQUANTITYAREA" ? Dim.Area : q.Type == "IFCQUANTITYVOLUME" ? Dim.Volume
                               : q.Type == "IFCQUANTITYWEIGHT" ? Dim.Mass : q.Type == "IFCQUANTITYCOUNT" ? Dim.Count : (Dim?)null;
                        if (d.HasValue) values.Add((q.Str(0), v.Value, d.Value, "Qto " + (def.Str(2) ?? string.Empty)));
                    }
                }
                else if (def.Type == "IFCPROPERTYSET")
                {
                    foreach (object o in def.List(4))
                    {
                        IfcEntity p = ifc.Get(o);
                        if (p == null || p.Type != "IFCPROPERTYSINGLEVALUE" || !(p.Arg(2) is IfcTyped t)) continue;
                        double? v = IfcStepReader.AsNumber(t);
                        if (!v.HasValue) continue;
                        Dim? d = t.Type.Contains("VOLUME") ? Dim.Volume : t.Type.Contains("AREA") ? Dim.Area : t.Type.Contains("MASS") ? Dim.Mass
                               : t.Type.Contains("LENGTH") ? Dim.Length : (Dim?)null;
                        if (d.HasValue) values.Add((p.Str(0), v.Value, d.Value, "Pset " + (def.Str(2) ?? string.Empty)));
                    }
                }
                if (values.Count == 0) continue;
                foreach (object o in rel.List(4))
                {
                    if (!(o is IfcRef r)) continue;
                    if (!qty.TryGetValue(r.Id, out var list)) qty[r.Id] = list = new List<(string Name, double Value, Dim Dim, string Source)>();
                    list.AddRange(values);
                }
            }

            // Materiaux et types.
            var material = new Dictionary<int, string>();
            foreach (IfcEntity rel in ifc.OfType("IFCRELASSOCIATESMATERIAL"))
            {
                string m = MaterialName(ifc, ifc.Get(rel.Ref(5)));
                if (string.IsNullOrWhiteSpace(m)) continue;
                foreach (object o in rel.List(4)) if (o is IfcRef r && !material.ContainsKey(r.Id)) material[r.Id] = m;
            }
            var typeName = new Dictionary<int, (string Name, int TypeId)>();
            foreach (IfcEntity rel in ifc.OfType("IFCRELDEFINESBYTYPE"))
            {
                IfcEntity t = ifc.Get(rel.Ref(5));
                if (t == null) continue;
                foreach (object o in rel.List(4)) if (o is IfcRef r) typeName[r.Id] = (t.Str(2), t.Id);
            }

            bool hasFlooring = ifc.OfType("IFCCOVERING").Any(c => (c.Enum(8) ?? string.Empty).Equals("FLOORING", StringComparison.OrdinalIgnoreCase));
            var missing = new Dictionary<string, int>(StringComparer.Ordinal);

            foreach (IfcEntity e in ifc.Entities.Values.Where(x => Categories.ContainsKey(x.Type)).OrderBy(x => x.Id))
            {
                if (e.Type == "IFCSPACE" && hasFlooring) continue;
                (string category, string label) = Categories[e.Type];
                result.ElementCount++;
                string mat = material.TryGetValue(e.Id, out string mm) ? mm
                           : typeName.TryGetValue(e.Id, out var tn) && material.TryGetValue(tn.TypeId, out string tm) ? tm : null;
                string type = typeName.TryGetValue(e.Id, out var tn2) && !string.IsNullOrWhiteSpace(tn2.Name) ? tn2.Name : e.Str(4) ?? e.Str(2) ?? e.Type;
                List<(string Name, double Value, Dim Dim, string Source)> values = qty.TryGetValue(e.Id, out var vl) ? vl : new List<(string Name, double Value, Dim Dim, string Source)>();
                if (values.Count == 0 && typeName.TryGetValue(e.Id, out var tq) && qty.TryGetValue(tq.TypeId, out var tvl)) values = tvl;

                double? Q(Dim d, params string[] names)
                {
                    foreach (string n in names)
                    {
                        var hit = values.Where(v => v.Dim == d && Same(v.Name, n)).Select(v => (double?)v.Value).FirstOrDefault();
                        if (hit.HasValue) return hit.Value * Factor(units, d);
                    }
                    return null;
                }
                string predefined = e.Enum(8) ?? string.Empty;
                bool concrete = Matches(settings.ConcreteMaterialNames, mat) || Matches(settings.ConcreteMaterialNames, type);
                bool steel = !concrete && (MatchesAny(SteelNames, mat) || MatchesAny(SteelNames, type));

                ElementQuantity Make(string kind, double value, BoqUnit unit, bool measured, string method, string assumption = null, string cat = null) =>
                    new ElementQuantity
                    {
                        SourceDocument = "IFC : " + (string.IsNullOrWhiteSpace(ifc.FileName) ? "maquette" : ifc.FileName),
                        ElementId = e.Id, UniqueId = e.Str(0), Category = cat ?? category, CategoryLabel = label, Family = Pascal(e.Type), TypeName = type,
                        Material = mat, Level = LevelOf(e.Id), Kind = kind, Value = Math.Round(value, 6), Unit = unit,
                        MethodCode = method, MethodDescription = MethodText(method),
                        Reliability = measured ? Reliability.Measured : Reliability.Estimated, Assumption = assumption,
                        Parameters = new Dictionary<string, string> { { "IfcGlobalId", e.Str(0) ?? string.Empty }, { "IfcEntite", Pascal(e.Type) } }
                    };
                var made = new List<ElementQuantity>();
                double? vol = Q(Dim.Volume, "NetVolume", "Net Volume", "GrossVolume", "Gross Volume", "Volume");
                switch (e.Type)
                {
                    case "IFCWALL": case "IFCWALLSTANDARDCASE": case "IFCWALLELEMENTEDCASE":
                    {
                        double? side = Q(Dim.Area, "NetSideArea", "Net Side Area", "GrossSideArea", "Gross Side Area", "Area");
                        if (side == null) { double? l = Q(Dim.Length, "Length"), h = Q(Dim.Length, "Height"); if (l.HasValue && h.HasValue) side = l * h; }
                        if (concrete && vol.HasValue)
                        {
                            made.Add(Make(QuantityKinds.ConcreteVolume, vol.Value, BoqUnit.CubicMeter, true, "IFC_QTO"));
                            if (side.HasValue) made.Add(Make(QuantityKinds.Formwork, 2 * side.Value, BoqUnit.SquareMeter, false, "IFC_DERIVE", "Coffrage des 2 faces = 2 × surface latérale nette (IFC)."));
                        }
                        else if (side.HasValue) made.Add(Make(QuantityKinds.Masonry, side.Value, BoqUnit.SquareMeter, true, "IFC_QTO"));
                        break;
                    }
                    case "IFCSLAB": case "IFCSLABSTANDARDCASE": case "IFCSLABELEMENTEDCASE":
                    {
                        double? area = Q(Dim.Area, "NetArea", "Net Area", "GrossArea", "Gross Area", "Area");
                        if (area == null && vol.HasValue) { double? w = Q(Dim.Length, "Width", "Depth", "Thickness"); if (w > 0) area = vol / w; }
                        bool roof = predefined.Equals("ROOF", StringComparison.OrdinalIgnoreCase);
                        bool baseSlab = predefined.Equals("BASESLAB", StringComparison.OrdinalIgnoreCase);
                        if (concrete && vol.HasValue)
                        {
                            made.Add(Make(QuantityKinds.ConcreteVolume, vol.Value, BoqUnit.CubicMeter, true, "IFC_QTO", null, roof ? "OST_Roofs" : null));
                            if (area.HasValue && !baseSlab)
                                made.Add(Make(QuantityKinds.Formwork, area.Value, BoqUnit.SquareMeter, false, "IFC_DERIVE", "Coffrage de sous-face = surface nette de la dalle (IFC)."));
                        }
                        else if (area.HasValue)
                            made.Add(roof ? Make(QuantityKinds.Roofing, area.Value, BoqUnit.SquareMeter, true, "IFC_QTO", null, "OST_Roofs")
                                          : Make(QuantityKinds.Area, area.Value, BoqUnit.SquareMeter, true, "IFC_QTO"));
                        break;
                    }
                    case "IFCCOLUMN": case "IFCCOLUMNSTANDARDCASE": case "IFCBEAM": case "IFCBEAMSTANDARDCASE":
                    case "IFCMEMBER": case "IFCMEMBERSTANDARDCASE": case "IFCPLATE": case "IFCFOOTING": case "IFCPILE":
                    {
                        double? mass = Q(Dim.Mass, "NetWeight", "Net Weight", "GrossWeight", "Gross Weight", "Weight", "Mass");
                        double? outer = Q(Dim.Area, "OuterSurfaceArea", "Outer Surface Area", "NetSurfaceArea", "GrossSurfaceArea");
                        if (steel)
                        {
                            if (mass.HasValue) made.Add(Make(QuantityKinds.StructuralSteel, mass.Value, BoqUnit.Kilogram, true, "IFC_QTO"));
                            else if (vol.HasValue) made.Add(Make(QuantityKinds.StructuralSteel, vol.Value * 7850, BoqUnit.Kilogram, false, "IFC_DERIVE", "Masse = volume IFC × 7 850 kg/m³."));
                        }
                        else if (concrete || e.Type == "IFCFOOTING" || e.Type == "IFCPILE")
                        {
                            if (vol.HasValue)
                            {
                                made.Add(Make(QuantityKinds.ConcreteVolume, vol.Value, BoqUnit.CubicMeter, true, "IFC_QTO"));
                                if (!concrete) made[made.Count - 1].Assumption = "Matériau non reconnu comme béton : fondation supposée en béton.";
                                if (outer.HasValue && e.Type != "IFCPILE")
                                    made.Add(Make(QuantityKinds.Formwork, outer.Value, BoqUnit.SquareMeter, false, "IFC_DERIVE", "Coffrage = surface extérieure exportée (IFC)."));
                            }
                        }
                        else if (e.Type == "IFCPLATE")
                        {
                            double? a = Q(Dim.Area, "NetArea", "GrossArea", "Area");
                            if (a.HasValue) made.Add(Make(QuantityKinds.Area, a.Value, BoqUnit.SquareMeter, true, "IFC_QTO"));
                        }
                        else if (vol.HasValue) made.Add(Make(QuantityKinds.Volume, vol.Value, BoqUnit.CubicMeter, true, "IFC_QTO"));
                        else
                        {
                            double? l = Q(Dim.Length, "Length");
                            if (l.HasValue) made.Add(Make(QuantityKinds.Length, l.Value, BoqUnit.LinearMeter, true, "IFC_QTO"));
                        }
                        break;
                    }
                    case "IFCSTAIR": case "IFCSTAIRFLIGHT":
                        if (vol.HasValue && (concrete || mat == null)) made.Add(Make(QuantityKinds.ConcreteVolume, vol.Value, BoqUnit.CubicMeter, concrete, "IFC_QTO",
                            concrete ? null : "Matériau non renseigné : escalier supposé en béton."));
                        else made.Add(Make(QuantityKinds.Count, 1, BoqUnit.Each, true, "IFC_COMPTAGE"));
                        break;
                    case "IFCROOF":
                    {
                        double? a = Q(Dim.Area, "NetArea", "GrossArea", "ProjectedArea", "Area");
                        if (a.HasValue) made.Add(Make(QuantityKinds.Roofing, a.Value, BoqUnit.SquareMeter, true, "IFC_QTO"));
                        break;
                    }
                    case "IFCCOVERING":
                    {
                        double? a = Q(Dim.Area, "NetArea", "GrossArea", "Area");
                        if (!a.HasValue) break;
                        string p = predefined.ToUpperInvariant();
                        if (p == "FLOORING") made.Add(Make(QuantityKinds.FloorFinish, a.Value, BoqUnit.SquareMeter, true, "IFC_QTO", null, "OST_Floors"));
                        else if (p == "ROOFING") made.Add(Make(QuantityKinds.Roofing, a.Value, BoqUnit.SquareMeter, true, "IFC_QTO", null, "OST_Roofs"));
                        else if (p == "CLADDING") made.Add(Make(QuantityKinds.Plaster, a.Value, BoqUnit.SquareMeter, true, "IFC_QTO", null, "OST_Walls"));
                        else made.Add(Make(QuantityKinds.Area, a.Value, BoqUnit.SquareMeter, true, "IFC_QTO", null, "OST_Ceilings"));
                        break;
                    }
                    case "IFCRAILING": case "IFCPIPESEGMENT": case "IFCDUCTSEGMENT": case "IFCCABLECARRIERSEGMENT": case "IFCFLOWSEGMENT":
                    {
                        double? l = Q(Dim.Length, "Length", "NetLength", "GrossLength");
                        if (l.HasValue) made.Add(Make(QuantityKinds.Length, l.Value, BoqUnit.LinearMeter, true, "IFC_QTO"));
                        break;
                    }
                    case "IFCREINFORCINGBAR": case "IFCREINFORCINGMESH":
                    {
                        double? m = Q(Dim.Mass, "Weight", "NetWeight", "GrossWeight", "Mass");
                        if (m.HasValue) made.Add(Make(QuantityKinds.Reinforcement, m.Value, BoqUnit.Kilogram, true, "IFC_QTO"));
                        break;
                    }
                    case "IFCSPACE":
                    {
                        double? a = Q(Dim.Area, "NetFloorArea", "Net Floor Area", "GrossFloorArea", "Area");
                        if (a.HasValue) made.Add(Make(QuantityKinds.FloorFinish, a.Value, BoqUnit.SquareMeter, false, "IFC_DERIVE",
                            "Revêtement de sol estimé = surface nette de l'espace IFC (aucun revêtement modélisé)."));
                        break;
                    }
                    case "IFCBUILDINGELEMENTPROXY":
                        if (vol.HasValue) made.Add(Make(QuantityKinds.Volume, vol.Value, BoqUnit.CubicMeter, true, "IFC_QTO"));
                        break;
                    default:
                        // Portes, fenetres, appareils, raccords : comptage (aucune quantite exportee necessaire).
                        made.Add(Make(QuantityKinds.Count, 1, BoqUnit.Each, true, "IFC_COMPTAGE"));
                        break;
                }
                if (made.Count == 0)
                {
                    result.WithoutQuantities++;
                    missing[label] = (missing.TryGetValue(label, out int c) ? c : 0) + 1;
                    continue;
                }
                result.Quantities.AddRange(made.Where(q => q.Value > 0));
            }

            if (missing.Count > 0)
                result.Notes.Add(new BoqIssue(IssueSeverity.Warning, "IFC_SANS_QUANTITES",
                    result.WithoutQuantities + " élément(s) IFC sans quantités exportées, non métrés : " +
                    string.Join(", ", missing.OrderByDescending(kv => kv.Value).Select(kv => kv.Key + " (" + kv.Value + ")")) +
                    ". Réexportez l'IFC avec les « quantités de base » (ArchiCAD : Quantités de base IFC ; Tekla : Base quantities ; Revit : Exporter les quantités de base)."));
            if (result.LevelElevations.Count == 0)
                result.Notes.Add(new BoqIssue(IssueSeverity.Warning, "IFC_SANS_NIVEAUX", "Aucun niveau (IfcBuildingStorey) dans le fichier IFC : BOQ par niveau et planning niveau par niveau impossibles."));
            if (result.Quantities.Any(q => string.IsNullOrWhiteSpace(q.Material) && q.Kind != QuantityKinds.Count))
                result.Notes.Add(new BoqIssue(IssueSeverity.Info, "IFC_SANS_MATERIAU", "Certains éléments IFC n'ont pas de matériau : vérifiez leur classement (béton, maçonnerie…) dans l'onglet BOQ."));
            return result;
        }

        private static Units ReadUnits(IfcStepReader ifc)
        {
            var u = new Units();
            IfcEntity assign = ifc.OfType("IFCUNITASSIGNMENT").FirstOrDefault();
            if (assign == null) return u;
            foreach (object o in assign.List(0))
            {
                IfcEntity unit = ifc.Get(o);
                if (unit == null) continue;
                string kind = unit.Enum(1);
                double f;
                if (unit.Type == "IFCSIUNIT")
                {
                    double p = Prefix(unit.Enum(2));
                    string name = unit.Enum(3) ?? string.Empty;
                    if (kind == "LENGTHUNIT") u.Length = p;
                    else if (kind == "AREAUNIT") u.Area = p * p;
                    else if (kind == "VOLUMEUNIT") u.Volume = p * p * p;
                    else if (kind == "MASSUNIT") u.Mass = name == "GRAM" ? p / 1000.0 : p;
                }
                else if (unit.Type == "IFCCONVERSIONBASEDUNIT")
                {
                    IfcEntity m = ifc.Get(unit.Ref(3));
                    double? v = m?.Num(0);
                    IfcEntity baseUnit = ifc.Get(m?.Ref(1));
                    double bp = baseUnit?.Type == "IFCSIUNIT" ? Prefix(baseUnit.Enum(2)) : 1.0;
                    if (!v.HasValue) continue;
                    f = v.Value;
                    if (kind == "LENGTHUNIT") u.Length = f * bp;
                    else if (kind == "AREAUNIT") u.Area = f * bp * bp;
                    else if (kind == "VOLUMEUNIT") u.Volume = f * bp * bp * bp;
                    else if (kind == "MASSUNIT") u.Mass = f * (baseUnit?.Enum(3) == "GRAM" ? bp / 1000.0 : bp);
                }
            }
            return u;
        }

        private static double Prefix(string p)
        {
            switch ((p ?? string.Empty).ToUpperInvariant())
            {
                case "MILLI": return 0.001;
                case "CENTI": return 0.01;
                case "DECI": return 0.1;
                case "KILO": return 1000;
                default: return 1;
            }
        }

        private static double Factor(Units u, Dim d) => d == Dim.Length ? u.Length : d == Dim.Area ? u.Area : d == Dim.Volume ? u.Volume : d == Dim.Mass ? u.Mass : 1;

        private static bool Same(string a, string b) =>
            string.Equals((a ?? string.Empty).Replace(" ", string.Empty), (b ?? string.Empty).Replace(" ", string.Empty), StringComparison.OrdinalIgnoreCase);

        private static bool Matches(DanCI.BOQ.Core.Rules.PatternList list, string value) =>
            !string.IsNullOrWhiteSpace(value) && list != null && !list.IsEmpty && list.IsMatch(value);

        private static bool MatchesAny(string[] patterns, string value) =>
            !string.IsNullOrWhiteSpace(value) && new DanCI.BOQ.Core.Rules.PatternList(patterns).IsMatch(value);

        /// <summary>Nom du materiau principal (couche la plus epaisse, ou premier materiau).</summary>
        private static string MaterialName(IfcStepReader ifc, IfcEntity m, int depth = 0)
        {
            if (m == null || depth > 5) return null;
            switch (m.Type)
            {
                case "IFCMATERIAL": return m.Str(0);
                case "IFCMATERIALLIST": return MaterialName(ifc, ifc.Get(m.List(0).FirstOrDefault()), depth + 1);
                case "IFCMATERIALLAYERSETUSAGE": return MaterialName(ifc, ifc.Get(m.Ref(0)), depth + 1);
                case "IFCMATERIALLAYERSET":
                {
                    IfcEntity thickest = m.List(0).Select(ifc.Get).Where(x => x != null).OrderByDescending(x => x.Num(1) ?? 0).FirstOrDefault();
                    return MaterialName(ifc, ifc.Get(thickest?.Ref(0)), depth + 1) ?? m.Str(1);
                }
                case "IFCMATERIALLAYER": return MaterialName(ifc, ifc.Get(m.Ref(0)), depth + 1);
                case "IFCMATERIALPROFILESETUSAGE": return MaterialName(ifc, ifc.Get(m.Ref(0)), depth + 1);
                case "IFCMATERIALPROFILESET": return MaterialName(ifc, ifc.Get(m.List(2).FirstOrDefault()), depth + 1) ?? m.Str(0);
                case "IFCMATERIALPROFILE": return MaterialName(ifc, ifc.Get(m.Ref(2)), depth + 1);
                case "IFCMATERIALCONSTITUENTSET": return MaterialName(ifc, ifc.Get(m.List(2).FirstOrDefault()), depth + 1) ?? m.Str(0);
                case "IFCMATERIALCONSTITUENT": return MaterialName(ifc, ifc.Get(m.Ref(2)), depth + 1);
                default: return null;
            }
        }

        private static string MethodText(string method)
        {
            switch (method)
            {
                case "IFC_QTO": return "Quantité de base exportée dans l'IFC par le logiciel de modélisation.";
                case "IFC_DERIVE": return "Déduite des quantités de base de l'IFC (hypothèse indiquée).";
                default: return "Comptage des éléments IFC.";
            }
        }

        /// <summary>IFCWALLSTANDARDCASE -> IfcWallStandardCase (lisible).</summary>
        private static string Pascal(string type)
        {
            if (string.IsNullOrEmpty(type)) return type;
            string[] words = { "STANDARDCASE", "ELEMENTEDCASE", "BUILDINGELEMENTPROXY", "REINFORCINGBAR", "REINFORCINGMESH", "PIPESEGMENT", "DUCTSEGMENT",
                               "CABLECARRIERSEGMENT", "FLOWSEGMENT", "PIPEFITTING", "DUCTFITTING", "SANITARYTERMINAL", "LIGHTFIXTURE", "SWITCHINGDEVICE",
                               "AIRTERMINAL", "FIRESUPPRESSIONTERMINAL", "STAIRFLIGHT", "CURTAINWALL" };
            string t = type.StartsWith("IFC", StringComparison.Ordinal) ? type.Substring(3) : type;
            foreach (string w in words) if (t.Contains(w)) return "Ifc" + Fr.TextInfo.ToTitleCase(t.ToLowerInvariant()).Replace(" ", string.Empty);
            return "Ifc" + Fr.TextInfo.ToTitleCase(t.ToLowerInvariant());
        }
    }
}

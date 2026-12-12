using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Autodesk.Revit.DB;
using DanCI.BOQ.Core.Extraction;
using DanCI.BOQ.Core.Model;

namespace DanCI.BOQ.RevitAdapter.Extraction
{
    /// <summary>
    /// TERRASSEMENT — excavation des volumes enterres : pour chaque element du modele situe (en tout ou
    /// partie) sous le terrain naturel, le volume qu'il occupe sous ce niveau (geometrie reelle coupee au
    /// plan du terrain naturel). Les fondations sont exclues : leurs fouilles sont comptees a part (sous mur,
    /// sous poteau). Necessite le niveau du terrain naturel (Parametres du projet > Reglages du metre).
    /// </summary>
    internal sealed class BuriedVolumeExtractor
    {
        public const string Name = "Volumes enterrés";

        private static readonly BuiltInCategory[] Categories =
        {
            BuiltInCategory.OST_Walls, BuiltInCategory.OST_Floors, BuiltInCategory.OST_StructuralColumns, BuiltInCategory.OST_Columns,
            BuiltInCategory.OST_StructuralFraming, BuiltInCategory.OST_Stairs, BuiltInCategory.OST_StairsRuns, BuiltInCategory.OST_StairsLandings,
            BuiltInCategory.OST_GenericModel, BuiltInCategory.OST_SpecialityEquipment, BuiltInCategory.OST_MechanicalEquipment,
            BuiltInCategory.OST_PlumbingFixtures, BuiltInCategory.OST_PipeCurves, BuiltInCategory.OST_EdgeSlab
        };

        private const double MinVolumeM3 = 0.001;
        private readonly ElementDescriber describer;
        private readonly ExtractionSettings settings;
        private readonly GroundReference ground;
        private readonly IProgressSink progress;

        public BuriedVolumeExtractor(ElementDescriber describer, ExtractionSettings settings, GroundReference ground, IProgressSink progress)
        {
            this.describer = describer;
            this.settings = settings;
            this.ground = ground;
            this.progress = progress ?? NoProgress.Instance;
        }

        public void Extract(ExtractionReport report)
        {
            if (settings.Excavation == null || !settings.Excavation.BuriedVolumes) return;
            if (!ground.NaturalGroundGeometry.HasValue)
            {
                report.Notes.Add(new BoqIssue(IssueSeverity.Warning, "VOLUMES_ENTERRES_NON_CALCULES",
                    "Volumes enterrés non calculés : désignez le niveau du terrain naturel (Paramètres du projet > Réglages du métré)."));
                return;
            }
            Document doc = describer.Document;
            double groundZ = ground.NaturalGroundGeometry.Value;
            List<Element> elements = new FilteredElementCollector(doc).WherePasses(new ElementMulticategoryFilter(Categories))
                .WhereElementIsNotElementType().Where(e => !(e is Part)).ToList();
            var fr = CultureInfo.GetCultureInfo("fr-FR");
            var inv = CultureInfo.InvariantCulture;
            int index = 0;
            foreach (Element e in elements)
            {
                progress.Step(Name, ++index, elements.Count);
                BoundingBoxXYZ box = e.get_BoundingBox(null);
                if (box == null || box.Min.Z >= groundZ - 1e-6) continue; // entierement au-dessus du terrain naturel
                report.Count(report.ElementsScanned, Name);
                if (describer.ShouldSkip(e, out string reason)) { report.Count(report.Skipped, reason); continue; }
                if (describer.PhaseAllows(e, out string status, out _) && status == PhaseStatus.Demolished) continue;
                if (e is Wall w && (w.WallType.Kind == WallKind.Curtain || w.IsStackedWall)) continue;
                double volume;
                bool exact = true;
                try
                {
                    volume = BelowGround(e, box, groundZ, ref exact);
                }
                catch (Autodesk.Revit.Exceptions.ApplicationException ex)
                {
                    report.Note(IssueSeverity.Warning, "VOLUME_ENTERRE_ILLISIBLE", "Volume enterré illisible pour l'élément " + e.Id.Value + " : " + ex.Message, e.Id.Value);
                    continue;
                }
                if (volume < MinVolumeM3) continue;
                ElementQuantity q = describer.Describe(e);
                q.Kind = QuantityKinds.Excavation;
                q.Unit = BoqUnit.CubicMeter;
                q.Value = volume;
                q.Material = string.Empty;
                q.Reliability = Reliability.Estimated;
                q.MethodCode = exact ? "BURIED_SOLID_BELOW_GROUND" : "BURIED_BOX_FRACTION";
                q.MethodDescription = exact
                    ? "Volume de la géométrie de l'élément situé sous le terrain naturel (solide coupé au plan du terrain naturel)."
                    : "Volume de l'élément × part de sa hauteur sous le terrain naturel (découpe du solide impossible).";
                q.Assumption = "ESTIMÉ : excavation = volume occupé par l'élément sous le terrain naturel (« " + settings.Excavation.NaturalGroundLevel +
                               " »), " + volume.ToString("0.###", fr) + " m³" + (exact ? string.Empty : " (approché par la hauteur)") + ".";
                q.Parameters[ExcavationKinds.Parameter] = ExcavationKinds.Buried;
                q.Parameters["ProfondeurM"] = RevitUnits.ToMeters(groundZ - box.Min.Z).ToString("0.###", inv);
                report.Quantities.Add(q);
            }
        }

        private static double BelowGround(Element e, BoundingBoxXYZ box, double groundZ, ref bool exact)
        {
            var options = new Options { DetailLevel = ViewDetailLevel.Fine, ComputeReferences = false, IncludeNonVisibleObjects = false };
            double total = 0;
            foreach (Solid s in Solids(e.get_Geometry(options)))
            {
                if (s.Volume <= 1e-9) continue;
                BoundingBoxXYZ sb = s.GetBoundingBox();
                Transform t = sb.Transform;
                double minZ = Math.Min(t.OfPoint(sb.Min).Z, t.OfPoint(sb.Max).Z), maxZ = Math.Max(t.OfPoint(sb.Min).Z, t.OfPoint(sb.Max).Z);
                if (minZ >= groundZ) continue;
                if (maxZ <= groundZ) { total += s.Volume; continue; }
                try
                {
                    double pad = 1.0;
                    XYZ a = new XYZ(box.Min.X - pad, box.Min.Y - pad, box.Min.Z - pad), b = new XYZ(box.Max.X + pad, box.Max.Y + pad, groundZ);
                    var loop = new CurveLoop();
                    XYZ p0 = new XYZ(a.X, a.Y, a.Z), p1 = new XYZ(b.X, a.Y, a.Z), p2 = new XYZ(b.X, b.Y, a.Z), p3 = new XYZ(a.X, b.Y, a.Z);
                    loop.Append(Line.CreateBound(p0, p1)); loop.Append(Line.CreateBound(p1, p2)); loop.Append(Line.CreateBound(p2, p3)); loop.Append(Line.CreateBound(p3, p0));
                    Solid below = GeometryCreationUtilities.CreateExtrusionGeometry(new List<CurveLoop> { loop }, XYZ.BasisZ, b.Z - a.Z);
                    Solid cut = BooleanOperationsUtils.ExecuteBooleanOperation(s, below, BooleanOperationsType.Intersect);
                    total += cut?.Volume ?? 0;
                }
                catch (Autodesk.Revit.Exceptions.ApplicationException)
                {
                    exact = false;
                    total += s.Volume * Math.Max(0, Math.Min(1, (groundZ - minZ) / Math.Max(1e-9, maxZ - minZ)));
                }
            }
            return RevitUnits.ToCubicMeters(total);
        }

        private static IEnumerable<Solid> Solids(GeometryElement geometry)
        {
            if (geometry == null) yield break;
            foreach (GeometryObject o in geometry)
            {
                if (o is Solid s) yield return s;
                else if (o is GeometryInstance gi)
                    foreach (Solid inner in Solids(gi.GetInstanceGeometry())) yield return inner;
            }
        }
    }
}

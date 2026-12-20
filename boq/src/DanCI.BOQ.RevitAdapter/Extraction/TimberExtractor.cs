using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Autodesk.Revit.DB;
using Autodesk.Revit.DB.Structure;
using DanCI.BOQ.Core.Extraction;
using DanCI.BOQ.Core.Model;

namespace DanCI.BOQ.RevitAdapter.Extraction
{
    /// <summary>
    /// Charpente bois MODELISEE : ossatures (pannes, chevrons, arbaletriers, entraits...), poteaux et
    /// modeles generiques de charpente, en bois. Volume de bois (m³) mesure sur la geometrie de Revit,
    /// longueur et section en parametres. Les couches en bois des toits sont lues par LayerExtractor.
    /// Rien n'est estime : sans bois modelise, pas de ligne de charpente bois.
    /// </summary>
    internal sealed class TimberExtractor
    {
        public const string Name = "Charpente bois";

        private readonly ElementDescriber describer;
        private readonly TimberSettings settings;
        private readonly IProgressSink progress;

        public TimberExtractor(ElementDescriber describer, TimberSettings settings, IProgressSink progress)
        {
            this.describer = describer;
            this.settings = settings ?? new TimberSettings();
            this.progress = progress ?? NoProgress.Instance;
        }

        public void Extract(ExtractionReport report)
        {
            if (!settings.Enabled) return;
            Document doc = describer.Document;
            List<FamilyInstance> elements = new FilteredElementCollector(doc)
                .WherePasses(new ElementMulticategoryFilter(new[]
                {
                    BuiltInCategory.OST_StructuralFraming, BuiltInCategory.OST_StructuralColumns, BuiltInCategory.OST_GenericModel
                }))
                .WhereElementIsNotElementType()
                .OfClass(typeof(FamilyInstance))
                .Cast<FamilyInstance>()
                .ToList();

            int index = 0;
            foreach (FamilyInstance fi in elements)
            {
                progress.Step(Name, ++index, elements.Count);
                try
                {
                    string material = WoodMaterial(fi, out ElementId materialId);
                    if (material == null) continue;
                    report.Count(report.ElementsScanned, Name);
                    if (describer.ShouldSkip(fi, out string reason))
                    {
                        report.Count(report.Skipped, reason);
                        continue;
                    }
                    double volume = RevitUnits.ToCubicMeters(materialId != ElementId.InvalidElementId ? fi.GetMaterialVolume(materialId) : 0);
                    if (volume <= 1e-9) volume = RevitUnits.ToCubicMeters(ConcreteExtractor.SolidVolume(fi));
                    if (volume <= 1e-9)
                    {
                        report.Note(IssueSeverity.Warning, "BOIS_SANS_VOLUME", "Pièce de charpente bois " + fi.Id.Value + " : volume illisible, non comptée.", fi.Id.Value);
                        continue;
                    }
                    ElementQuantity q = describer.Describe(fi);
                    q.Kind = QuantityKinds.Timber;
                    q.Unit = BoqUnit.CubicMeter;
                    q.Value = volume;
                    q.Material = material;
                    q.MethodCode = "TIMBER_VOLUME";
                    q.MethodDescription = "Volume de bois de la pièce modélisée (géométrie Revit, après coupes et assemblages).";
                    q.Reliability = Reliability.Measured;
                    double? length = Length(fi);
                    if (length.HasValue) q.Parameters["LongueurM"] = length.Value.ToString("0.###", CultureInfo.InvariantCulture);
                    report.Quantities.Add(q);
                }
                catch (Autodesk.Revit.Exceptions.ApplicationException ex)
                {
                    report.Note(IssueSeverity.Error, "EXTRACTION_ECHEC", "Pièce de charpente " + fi.Id.Value + " illisible : " + ex.Message, fi.Id.Value);
                }
            }
        }

        /// <summary>Nom du materiau bois de l'element, ou null si ce n'est pas une piece de charpente bois.</summary>
        private string WoodMaterial(FamilyInstance fi, out ElementId materialId)
        {
            materialId = ElementId.InvalidElementId;
            bool generic = ElementDescriber.CategoryName(fi.Category) == nameof(BuiltInCategory.OST_GenericModel);
            if (generic)
            {
                string fam = fi.Symbol?.FamilyName ?? string.Empty, type = fi.Symbol?.Name ?? string.Empty;
                if (settings.GenericPatterns == null || settings.GenericPatterns.IsEmpty ||
                    !(settings.GenericPatterns.IsMatch(fam) || settings.GenericPatterns.IsMatch(type))) return null;
            }
            else if (fi.StructuralMaterialType == StructuralMaterialType.Wood)
            {
                materialId = fi.StructuralMaterialId;
                string n = materialId != ElementId.InvalidElementId ? describer.Name(materialId) : null;
                return string.IsNullOrWhiteSpace(n) ? "Bois" : n;
            }
            else if (fi.StructuralMaterialType == StructuralMaterialType.Steel || fi.StructuralMaterialType == StructuralMaterialType.Concrete ||
                     fi.StructuralMaterialType == StructuralMaterialType.PrecastConcrete)
            {
                return null;
            }

            // Materiau de l'element : le premier materiau en bois (classe ou nom).
            ElementId structural = fi.StructuralMaterialId;
            IEnumerable<ElementId> ids = (structural != null && structural != ElementId.InvalidElementId ? new[] { structural } : new ElementId[0])
                .Concat(fi.GetMaterialIds(false));
            foreach (ElementId id in ids)
            {
                if (describer.Document.GetElement(id) is Material m && settings.IsWood(m.Name, m.MaterialClass))
                {
                    materialId = id;
                    return m.Name;
                }
            }
            return null;
        }

        private static double? Length(FamilyInstance fi)
        {
            foreach (BuiltInParameter bip in new[] { BuiltInParameter.STRUCTURAL_FRAME_CUT_LENGTH, BuiltInParameter.INSTANCE_LENGTH_PARAM })
            {
                Parameter p = fi.get_Parameter(bip);
                if (p != null && p.HasValue && p.StorageType == StorageType.Double && p.AsDouble() > 1e-9) return RevitUnits.ToMeters(p.AsDouble());
            }
            return fi.Location is LocationCurve lc && lc.Curve != null ? RevitUnits.ToMeters(lc.Curve.Length) : (double?)null;
        }
    }
}

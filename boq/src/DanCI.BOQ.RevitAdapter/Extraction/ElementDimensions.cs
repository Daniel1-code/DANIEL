using System;
using System.Globalization;
using Autodesk.Revit.DB;
using DanCI.BOQ.Core.Model;

namespace DanCI.BOQ.RevitAdapter.Extraction
{
    /// <summary>
    /// Dimensions lues dans Revit pour detailler le gros oeuvre : poteaux (section, hauteur), poutres
    /// (section, longueur), murs (epaisseur, longueur, hauteur), sols (epaisseur, surface), fondations
    /// (dimensions). Ecrites dans les parametres de la quantite (cles de StructuralDims).
    /// </summary>
    internal static class ElementDimensions
    {
        private static readonly CultureInfo Inv = CultureInfo.InvariantCulture;

        public static void Fill(Element e, ElementQuantity q, double volumeM3 = 0)
        {
            if (e == null || q == null) return;
            try
            {
                BoundingBoxXYZ box = e.get_BoundingBox(null);
                double bx = box == null ? 0 : RevitUnits.ToMillimeters(box.Max.X - box.Min.X) / 10.0;
                double by = box == null ? 0 : RevitUnits.ToMillimeters(box.Max.Y - box.Min.Y) / 10.0;
                double bz = box == null ? 0 : RevitUnits.ToMillimeters(box.Max.Z - box.Min.Z) / 1000.0;
                string cat = ElementDescriber.CategoryName(e.Category);
                switch (e)
                {
                    case Wall w:
                        Set(q, StructuralDims.ThicknessCm, RevitUnits.ToMillimeters(w.Width) / 10.0, "0.#");
                        double? len = Len(w.get_Parameter(BuiltInParameter.CURVE_ELEM_LENGTH));
                        if (len.HasValue) Set(q, StructuralDims.LengthM, len.Value, "0.###");
                        double? h = Len(w.get_Parameter(BuiltInParameter.WALL_USER_HEIGHT_PARAM));
                        Set(q, StructuralDims.HeightM, h ?? bz, "0.##");
                        break;
                    case Floor f:
                        double? th = Len(f.get_Parameter(BuiltInParameter.FLOOR_ATTR_THICKNESS_PARAM));
                        if (th.HasValue) Set(q, StructuralDims.ThicknessCm, th.Value * 100.0, "0.#");
                        Parameter area = f.get_Parameter(BuiltInParameter.HOST_AREA_COMPUTED);
                        if (area != null && area.HasValue) Set(q, StructuralDims.AreaM2, RevitUnits.ToSquareMeters(area.AsDouble()), "0.##");
                        break;
                    case FamilyInstance fi when cat == "OST_StructuralColumns" || cat == "OST_Columns":
                    {
                        var (b, hh) = TypeSection(fi);
                        if (b == null) { b = Math.Min(bx, by); hh = Math.Max(bx, by); }
                        Section(q, b.Value, hh.Value);
                        Set(q, StructuralDims.HeightM, bz, "0.##");
                        break;
                    }
                    case FamilyInstance fi when cat == "OST_StructuralFraming":
                    {
                        double? cut = Len(fi.get_Parameter(BuiltInParameter.STRUCTURAL_FRAME_CUT_LENGTH))
                                      ?? (fi.Location is LocationCurve lc ? RevitUnits.ToMillimeters(lc.Curve.Length) / 1000.0 : (double?)null);
                        if (cut.HasValue) Set(q, StructuralDims.LengthM, cut.Value, "0.###");
                        var (b, hh) = TypeSection(fi);
                        if (b == null && cut.HasValue && cut.Value > 0 && bz > 0 && volumeM3 > 0)
                        {
                            hh = bz * 100.0;
                            b = volumeM3 / (cut.Value * bz) * 100.0;
                        }
                        if (b != null) Section(q, b.Value, hh.Value);
                        break;
                    }
                    case FamilyInstance fi when cat == "OST_StructuralFoundation":
                        q.Parameters[StructuralDims.SectionCm] = Round(Math.Min(bx, by)) + " × " + Round(Math.Max(bx, by)) + " × " + Round(bz * 100.0);
                        break;
                    case WallFoundation wf:
                        Set(q, StructuralDims.HeightM, bz, "0.##");
                        break;
                }
            }
            catch (Autodesk.Revit.Exceptions.ApplicationException)
            {
                // dimensions facultatives : la quantite reste valable sans elles
            }
        }

        private static string Round(double cm) => Math.Round(cm).ToString(Inv);

        private static void Section(ElementQuantity q, double b, double h) =>
            q.Parameters[StructuralDims.SectionCm] = Round(Math.Min(b, h)) + " × " + Round(Math.Max(b, h));

        private static void Set(ElementQuantity q, string key, double v, string fmt)
        {
            if (v > 0 && !double.IsNaN(v) && !double.IsInfinity(v)) q.Parameters[key] = v.ToString(fmt, Inv);
        }

        private static double? Len(Parameter p) =>
            p != null && p.HasValue && p.StorageType == StorageType.Double && p.AsDouble() > 0 ? RevitUnits.ToMillimeters(p.AsDouble()) / 1000.0 : (double?)null;

        /// <summary>Section du type (parametres b / h, ou Largeur / Hauteur), en cm ; null si absente.</summary>
        private static (double? B, double? H) TypeSection(FamilyInstance fi)
        {
            Element type = fi.Symbol;
            double? Read(params string[] names)
            {
                foreach (string n in names)
                {
                    Parameter p = type?.LookupParameter(n) ?? fi.LookupParameter(n);
                    if (p != null && p.HasValue && p.StorageType == StorageType.Double && p.AsDouble() > 0) return RevitUnits.ToMillimeters(p.AsDouble()) / 10.0;
                }
                return null;
            }
            double? b = Read("b", "B", "Largeur", "Width", "l");
            double? h = Read("h", "H", "Hauteur", "Height", "Depth", "Profondeur");
            return b.HasValue && h.HasValue ? (b, h) : (null, null);
        }
    }
}

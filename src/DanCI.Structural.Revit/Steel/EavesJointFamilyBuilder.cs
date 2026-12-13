using System;
using System.Globalization;
using System.Linq;
using Autodesk.Revit.DB;
using DanCI.Structural.Eurocodes.EC3;
using static DanCI.Structural.Revit.Steel.FamilyBuilderTools;

namespace DanCI.Structural.Revit.Steel
{
    /// <summary>
    /// Genere la famille Revit d'un jarret boulonne calcule par DanCI : platine d'about,
    /// boulons, ame et semelle du jarret, raidisseurs du poteau.
    ///
    /// <para><b>Repere de la famille</b> : origine au HAUT de la platine, sur la face de la
    /// semelle du poteau, au milieu de la largeur. X horizontal vers la traverse, Y selon la
    /// largeur de la platine, Z vers le haut. Le poteau est du cote des X negatifs.</para>
    ///
    /// <para><b>Contrat</b> (parametres de type) : <c>DanCI_Platine_Epaisseur</c>,
    /// <c>DanCI_Semelle_Poteau</c> et <c>DanCI_Ecrou</c> pilotent la platine et la longueur des
    /// boulons ; <c>DanCI_Platine</c>, <c>DanCI_Boulons</c>, <c>DanCI_Soudures</c>,
    /// <c>DanCI_Raidisseurs</c>, <c>DanCI_Mj_Rd</c>, <c>DanCI_Verification</c> et
    /// <c>DanCI_Taux</c> decrivent la configuration verifiee. Une famille par configuration.</para>
    /// </summary>
    public static class EavesJointFamilyBuilder
    {
        public const string FamilyPrefix = "DanCI_Jarret";

        public static string FamilyName(EavesJointGeometry g)
        {
            var ci = CultureInfo.InvariantCulture;
            return string.Format(ci, "{0}_{1}_{2}_{3:0}x{4:0}x{5:0}_{6}M{7:0}_{8}{9}",
                FamilyPrefix, g.Rafter.Name.Replace(" ", string.Empty), g.Column.Name.Replace(" ", string.Empty),
                g.PlateDepthMm, g.PlateWidthMm, g.PlateThicknessMm, g.BoltCount, g.BoltDiameterMm,
                g.BoltGrade == BoltGrade.Grade8_8 ? "88" : "109",
                (g.CompressionStiffener ? "C" : string.Empty) + (g.TensionStiffener ? "T" : string.Empty));
        }

        /// <summary>Type de la famille de ce jarret, genere et charge si besoin. A appeler HORS transaction.</summary>
        public static FamilySymbol Ensure(Document doc, EavesJointResult design, out string message) =>
            CreateAndLoad(doc, FamilyName(design.Geometry), fam => Build(fam, design), out message);

        private static void Build(Document fam, EavesJointResult design)
        {
            var g = design.Geometry;
            var col = g.Column;
            var raf = g.Rafter;
            FamilyManager fm = fam.FamilyManager;
            var ci = CultureInfo.InvariantCulture;

            FamilyParameter tp = Length(fm, "DanCI_Platine_Epaisseur", g.PlateThicknessMm);
            Length(fm, "DanCI_Semelle_Poteau", col.FlangeThicknessMm);
            Length(fm, "DanCI_Ecrou", Math.Ceiling(0.8 * g.BoltDiameterMm + 4));
            FamilyParameter back = Derived(fm, "DanCI_Boulon_Arriere", "-(DanCI_Semelle_Poteau + DanCI_Ecrou)");
            FamilyParameter front = Derived(fm, "DanCI_Boulon_Avant", "DanCI_Platine_Epaisseur + DanCI_Ecrou");

            Text(fm, "DanCI_Platine", string.Format(ci, "{0:0} x {1:0} x {2:0} mm {3}", g.PlateDepthMm, g.PlateWidthMm, g.PlateThicknessMm, g.Grade));
            Text(fm, "DanCI_Boulons", string.Format(ci, "{0} M{1:0} classe {2}, entraxe {3:0} mm, rangees a {4} mm",
                g.BoltCount, g.BoltDiameterMm, g.BoltGrade == BoltGrade.Grade8_8 ? "8.8" : "10.9", g.GaugeMm,
                string.Join(" / ", g.RowsMm.Select(y => y.ToString("0", ci)))));
            Text(fm, "DanCI_Soudures", string.Format(ci, "Semelles a = {0:0} mm, ame a = {1:0} mm", g.FlangeWeldMm, g.WebWeldMm));
            Text(fm, "DanCI_Raidisseurs", string.Format(ci, "{0}, epaisseur {1:0} mm",
                g.CompressionStiffener && g.TensionStiffener ? "compression et traction" : g.CompressionStiffener ? "compression" : g.TensionStiffener ? "traction" : "aucun",
                g.StiffenerThicknessMm));
            Text(fm, "DanCI_Mj_Rd", string.Format(ci, "{0:0.0} kN.m (haut tendu) / {1:0.0} kN.m (moment inverse)", design.MjRdHoggingKNm, design.MjRdSaggingKNm));
            Text(fm, "DanCI_Verification", "EN 1993-1-8 + NF EN 1993-1-8/NA, DanCI Steel Hangar" + (design.IsValid ? "" : " - NON CONFORME"));
            Number(fm, "DanCI_Taux", design.MaxUtilization);

            XYZ o = XYZ.Zero;

            // Platine d'about : plan YZ, epaisseur selon X.
            SketchPlane yz = SketchPlane.Create(fam, Plane.CreateByNormalAndOrigin(XYZ.BasisX, o));
            Extrude(fam, Rectangle(o, XYZ.BasisY, XYZ.BasisZ, 0, -g.PlateDepthMm / 2, g.PlateWidthMm, g.PlateDepthMm), yz,
                    0, g.PlateThicknessMm, null, tp);

            // Boulons : a travers la semelle du poteau et la platine.
            double nut = Math.Ceiling(0.8 * g.BoltDiameterMm + 4);
            foreach (double y in g.RowsMm)
            {
                foreach (double side in new[] { -1.0, 1.0 })
                {
                    Extrude(fam, Circle(o, XYZ.BasisY, XYZ.BasisZ, side * g.GaugeMm / 2, -y, g.BoltDiameterMm), yz,
                            -(col.FlangeThicknessMm + nut), g.PlateThicknessMm + nut, back, front);
                }
            }

            // Jarret : ame triangulaire et semelle inclinee, dans le plan XZ.
            if (g.HaunchDepthMm > 0 && g.HaunchLengthMm > 0)
            {
                SketchPlane xz = SketchPlane.Create(fam, Plane.CreateByNormalAndOrigin(XYZ.BasisY, o));
                double t0 = g.PlateThicknessMm;
                double tan = Math.Tan(g.PitchDeg * Math.PI / 180);
                double zRafterBottom = -(g.TopExtensionMm + g.RafterDepthVerticalMm);
                double zHaunchBottom = -(g.TopExtensionMm + g.DepthAtFaceMm);
                double xTip = t0 + g.HaunchLengthMm;
                double zTip = zRafterBottom + g.HaunchLengthMm * tan;
                double tf = raf.FlangeThicknessMm;
                Extrude(fam, Polygon(o, XYZ.BasisX, XYZ.BasisZ, (t0, zRafterBottom), (xTip, zTip), (t0, zHaunchBottom + tf)), xz,
                        -raf.WebThicknessMm / 2, raf.WebThicknessMm / 2);
                Extrude(fam, Polygon(o, XYZ.BasisX, XYZ.BasisZ, (t0, zHaunchBottom + tf), (xTip, zTip), (xTip, zTip - tf), (t0, zHaunchBottom)), xz,
                        -raf.WidthMm / 2, raf.WidthMm / 2);
            }

            // Raidisseurs du poteau, entre ses semelles (X negatifs), de part et d'autre de l'ame.
            var levels = new System.Collections.Generic.List<double>();
            if (g.CompressionStiffener) levels.Add(g.HaunchFlangeCentreY);
            if (g.TensionStiffener) levels.Add(g.TopFlangeCentreY);
            double xIn = -col.FlangeThicknessMm, xOut = -(col.HeightMm - col.FlangeThicknessMm);
            double width = col.WidthMm / 2 - col.WebThicknessMm / 2 - 5;
            foreach (double ys in levels)
            {
                XYZ at = new XYZ(0, 0, Ft(-ys - g.StiffenerThicknessMm / 2));
                SketchPlane xy = SketchPlane.Create(fam, Plane.CreateByNormalAndOrigin(XYZ.BasisZ, at));
                foreach (double side in new[] { -1.0, 1.0 })
                {
                    double cy = side * (col.WebThicknessMm / 2 + width / 2);
                    Extrude(fam, Rectangle(at, XYZ.BasisX, XYZ.BasisY, (xIn + xOut) / 2, cy, xIn - xOut, width), xy,
                            0, g.StiffenerThicknessMm);
                }
            }
        }
    }
}

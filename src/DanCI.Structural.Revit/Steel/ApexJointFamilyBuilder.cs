using System;
using System.Globalization;
using System.Linq;
using Autodesk.Revit.DB;
using DanCI.Structural.Eurocodes.EC3;
using static DanCI.Structural.Revit.Steel.FamilyBuilderTools;

namespace DanCI.Structural.Revit.Steel
{
    /// <summary>
    /// Genere la famille Revit d'un faitage boulonne calcule par DanCI : deux platines d'about
    /// dos a dos, boulons, et jarret de faitage eventuel sous chaque traverse.
    ///
    /// <para><b>Repere de la famille</b> : origine au HAUT des platines, sur le plan de contact,
    /// au milieu de la largeur. X horizontal, perpendiculaire aux platines (le long des traverses),
    /// Y selon la largeur des platines, Z vers le haut.</para>
    ///
    /// <para><b>Contrat</b> (parametres de type) : <c>DanCI_Platine_Epaisseur</c> et
    /// <c>DanCI_Ecrou</c> pilotent les deux platines et la longueur des boulons ;
    /// <c>DanCI_Platine</c>, <c>DanCI_Boulons</c>, <c>DanCI_Soudures</c>, <c>DanCI_Mj_Rd</c>,
    /// <c>DanCI_Verification</c> et <c>DanCI_Taux</c> decrivent la configuration verifiee.
    /// Une famille par configuration.</para>
    /// </summary>
    public static class ApexJointFamilyBuilder
    {
        public const string FamilyPrefix = "DanCI_Faitage";

        public static string FamilyName(ApexJointGeometry g)
        {
            var ci = CultureInfo.InvariantCulture;
            return string.Format(ci, "{0}_{1}_{2:0}x{3:0}x{4:0}_{5}M{6:0}_{7}{8}",
                FamilyPrefix, g.Rafter.Name.Replace(" ", string.Empty),
                g.PlateDepthMm, g.PlateWidthMm, g.PlateThicknessMm, g.BoltCount, g.BoltDiameterMm,
                g.BoltGrade == BoltGrade.Grade8_8 ? "88" : "109",
                g.HaunchDepthMm > 0 ? string.Format(ci, "_J{0:0}", g.HaunchDepthMm) : string.Empty);
        }

        /// <summary>Type de la famille de ce faitage, genere et charge si besoin. A appeler HORS transaction.</summary>
        public static FamilySymbol Ensure(Document doc, ApexJointResult design, out string message) =>
            CreateAndLoad(doc, FamilyName(design.Geometry), fam => Build(fam, design), out message);

        private static void Build(Document fam, ApexJointResult design)
        {
            var g = design.Geometry;
            var raf = g.Rafter;
            FamilyManager fm = fam.FamilyManager;
            var ci = CultureInfo.InvariantCulture;

            FamilyParameter tp = Length(fm, "DanCI_Platine_Epaisseur", g.PlateThicknessMm);
            Length(fm, "DanCI_Ecrou", Math.Ceiling(0.8 * g.BoltDiameterMm + 4));
            FamilyParameter minusTp = Derived(fm, "DanCI_Platine_Arriere", "-DanCI_Platine_Epaisseur");
            FamilyParameter back = Derived(fm, "DanCI_Boulon_Arriere", "-(DanCI_Platine_Epaisseur + DanCI_Ecrou)");
            FamilyParameter front = Derived(fm, "DanCI_Boulon_Avant", "DanCI_Platine_Epaisseur + DanCI_Ecrou");

            Text(fm, "DanCI_Platine", string.Format(ci, "2 x {0:0} x {1:0} x {2:0} mm {3}", g.PlateDepthMm, g.PlateWidthMm, g.PlateThicknessMm, g.Grade));
            Text(fm, "DanCI_Boulons", string.Format(ci, "{0} M{1:0} classe {2}, entraxe {3:0} mm, rangees a {4} mm du bas",
                g.BoltCount, g.BoltDiameterMm, g.BoltGrade == BoltGrade.Grade8_8 ? "8.8" : "10.9", g.GaugeMm,
                string.Join(" / ", g.RowsMm.Select(y => y.ToString("0", ci)))));
            Text(fm, "DanCI_Soudures", string.Format(ci, "Semelles a = {0:0} mm, ame a = {1:0} mm", g.FlangeWeldMm, g.WebWeldMm));
            Text(fm, "DanCI_Mj_Rd", string.Format(ci, "{0:0.0} kN.m (bas tendu) / {1:0.0} kN.m (moment inverse)", design.MjRdGravityKNm, design.MjRdUpliftKNm));
            Text(fm, "DanCI_Verification", "EN 1993-1-8 + NF EN 1993-1-8/NA, DanCI Steel Hangar" + (design.IsValid ? "" : " - NON CONFORME"));
            Number(fm, "DanCI_Taux", design.MaxUtilization);

            XYZ o = XYZ.Zero;
            double depth = g.PlateDepthMm;

            // Deux platines : plan YZ, l'une de 0 a +tp, l'autre de -tp a 0.
            SketchPlane yz = SketchPlane.Create(fam, Plane.CreateByNormalAndOrigin(XYZ.BasisX, o));
            Extrude(fam, Rectangle(o, XYZ.BasisY, XYZ.BasisZ, 0, -depth / 2, g.PlateWidthMm, depth), yz, 0, g.PlateThicknessMm, null, tp);
            Extrude(fam, Rectangle(o, XYZ.BasisY, XYZ.BasisZ, 0, -depth / 2, g.PlateWidthMm, depth), yz, -g.PlateThicknessMm, 0, minusTp, null);

            // Boulons a travers les deux platines ; y est mesure depuis le bas de la platine.
            double nut = Math.Ceiling(0.8 * g.BoltDiameterMm + 4);
            foreach (double y in g.RowsMm)
            {
                foreach (double side in new[] { -1.0, 1.0 })
                {
                    Extrude(fam, Circle(o, XYZ.BasisY, XYZ.BasisZ, side * g.GaugeMm / 2, -(depth - y), g.BoltDiameterMm), yz,
                            -(g.PlateThicknessMm + nut), g.PlateThicknessMm + nut, back, front);
                }
            }

            // Jarret de faitage : ame et semelle sous chaque traverse, longueur 3 x hauteur.
            if (g.HaunchDepthMm > 0)
            {
                SketchPlane xz = SketchPlane.Create(fam, Plane.CreateByNormalAndOrigin(XYZ.BasisY, o));
                double t0 = g.PlateThicknessMm;
                double tan = Math.Tan(g.PitchDeg * Math.PI / 180);
                double len = 3 * g.HaunchDepthMm;
                double zRafterBottom = -(g.TopExtensionMm + g.RafterDepthVerticalMm);
                double zHaunchBottom = -(g.TopExtensionMm + g.DepthMm);
                double tf = raf.FlangeThicknessMm;
                foreach (double dir in new[] { 1.0, -1.0 })
                {
                    double xTip = dir * (t0 + len);
                    double zTip = zRafterBottom - len * tan;
                    double x0 = dir * t0;
                    Extrude(fam, Polygon(o, XYZ.BasisX, XYZ.BasisZ, (x0, zRafterBottom), (xTip, zTip), (x0, zHaunchBottom + tf)), xz,
                            -raf.WebThicknessMm / 2, raf.WebThicknessMm / 2);
                    Extrude(fam, Polygon(o, XYZ.BasisX, XYZ.BasisZ, (x0, zHaunchBottom + tf), (xTip, zTip), (xTip, zTip - tf), (x0, zHaunchBottom)), xz,
                            -raf.WidthMm / 2, raf.WidthMm / 2);
                }
            }
        }
    }
}

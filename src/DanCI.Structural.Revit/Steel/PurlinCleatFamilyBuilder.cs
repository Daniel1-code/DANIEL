using System;
using System.Globalization;
using System.Linq;
using Autodesk.Revit.DB;
using DanCI.Structural.Eurocodes.EC3;
using static DanCI.Structural.Revit.Steel.FamilyBuilderTools;

namespace DanCI.Structural.Revit.Steel
{
    /// <summary>
    /// Genere la famille Revit d'une echantignolle calculee par DanCI : plat soude sur la
    /// traverse, fourrure et boulons a travers l'ame de la panne.
    ///
    /// <para><b>Repere de la famille</b> : origine sur le dessus de la traverse, dans le plan
    /// moyen de l'ame de la panne, au milieu du plat. X le long des pannes. La geometrie est
    /// dessinee inclinee de la pente <c>a</c> : le bas de pente est vers +Y, la normale au
    /// versant est (0, sin a, cos a). Une instance posee sur un niveau ne pouvant pas etre
    /// basculee, chaque pente a sa famille ; le versant oppose s'obtient par une rotation de
    /// 180 degres autour de Z. Pente 0 : echantignolle de la panne faitiere.</para>
    ///
    /// <para><b>Contrat</b> (parametres de type) : <c>DanCI_Plat_Epaisseur</c> pilote le plat ;
    /// <c>DanCI_Plat</c>, <c>DanCI_Fourrure</c>, <c>DanCI_Boulons</c>, <c>DanCI_Soudures</c>,
    /// <c>DanCI_Verification</c> et <c>DanCI_Taux</c> decrivent la configuration verifiee.</para>
    /// </summary>
    public static class PurlinCleatFamilyBuilder
    {
        public const string FamilyPrefix = "DanCI_Echantignolle";

        public static string FamilyName(PurlinCleatGeometry g, double pitchDeg)
        {
            var ci = CultureInfo.InvariantCulture;
            return string.Format(ci, "{0}_{1}_{2:0}x{3:0}x{4:0}_{5}M{6:0}_{7}_P{8:0.#}",
                FamilyPrefix, g.Purlin.Name.Replace(" ", string.Empty), g.HeightMm, g.WidthMm, g.PlateThicknessMm,
                g.BoltCount, g.BoltDiameterMm, g.BoltGrade == BoltGrade.Grade8_8 ? "88" : "109", pitchDeg);
        }

        /// <summary>Type de la famille pour une pente donnee, genere et charge si besoin. A appeler HORS transaction.</summary>
        public static FamilySymbol Ensure(Document doc, PurlinCleatResult design, double pitchDeg, out string message) =>
            CreateAndLoad(doc, FamilyName(design.Geometry, pitchDeg), fam => Build(fam, design, pitchDeg), out message);

        private static void Build(Document fam, PurlinCleatResult design, double pitchDeg)
        {
            var g = design.Geometry;
            var pu = g.Purlin;
            FamilyManager fm = fam.FamilyManager;
            var ci = CultureInfo.InvariantCulture;

            FamilyParameter tp = Length(fm, "DanCI_Plat_Epaisseur", g.PlateThicknessMm);
            Text(fm, "DanCI_Plat", string.Format(ci, "{0:0} x {1:0} x {2:0} mm {3}", g.HeightMm, g.WidthMm, g.PlateThicknessMm, g.Grade));
            Text(fm, "DanCI_Fourrure", string.Format(ci, "{0:0.#} mm, panne {1}", g.PackingThicknessMm, pu.Name));
            Text(fm, "DanCI_Boulons", string.Format(ci, "{0} M{1:0} classe {2}, a {3} mm du dessus de la traverse",
                g.BoltCount, g.BoltDiameterMm, g.BoltGrade == BoltGrade.Grade8_8 ? "8.8" : "10.9",
                string.Join(" / ", g.BoltHeightsMm.Select(z => z.ToString("0", ci)))));
            Text(fm, "DanCI_Soudures", string.Format(ci, "2 cordons a = {0:0} mm sur la traverse", g.WeldMm));
            Text(fm, "DanCI_Verification", "EN 1993-1-8 + NF EN 1993-1-8/NA, DanCI Steel Hangar" + (design.IsValid ? "" : " - NON CONFORME"));
            Number(fm, "DanCI_Taux", design.MaxUtilization);

            double a = pitchDeg * Math.PI / 180;
            XYZ u = new XYZ(0, Math.Cos(a), -Math.Sin(a));   // vers le bas de pente
            XYZ n = new XYZ(0, Math.Sin(a), Math.Cos(a));    // normale au versant
            Func<double, XYZ> At = s => u.Multiply(Ft(s));

            // Plat : contre l'extremite de la semelle inferieure de la panne, cote aval.
            XYZ o1 = At(pu.WidthMm / 2);
            SketchPlane p1 = SketchPlane.Create(fam, Plane.CreateByNormalAndOrigin(u, o1));
            Extrude(fam, Rectangle(o1, XYZ.BasisX, n, 0, g.HeightMm / 2, g.WidthMm, g.HeightMm), p1, 0, g.PlateThicknessMm, null, tp);

            // Fourrure entre l'ame de la panne et le plat, au-dessus du conge inferieur.
            XYZ o2 = At(pu.WebThicknessMm / 2);
            SketchPlane p2 = SketchPlane.Create(fam, Plane.CreateByNormalAndOrigin(u, o2));
            double hk = g.PackingTopMm - g.PackingBottomMm;
            Extrude(fam, Rectangle(o2, XYZ.BasisX, n, 0, g.PackingBottomMm + hk / 2, g.WidthMm, hk), p2, 0, g.PackingThicknessMm);

            // Boulons : de la tete, cote amont de l'ame, a l'ecrou, cote aval du plat.
            double nut = Math.Ceiling(0.8 * g.BoltDiameterMm + 4);
            XYZ o3 = XYZ.Zero;
            SketchPlane p3 = SketchPlane.Create(fam, Plane.CreateByNormalAndOrigin(u, o3));
            foreach (double z in g.BoltHeightsMm)
            {
                foreach (double side in new[] { -1.0, 1.0 })
                {
                    Extrude(fam, Circle(o3, XYZ.BasisX, n, side * g.BoltOffsetMm, z, g.BoltDiameterMm), p3,
                            -(pu.WebThicknessMm / 2 + nut), pu.WidthMm / 2 + g.PlateThicknessMm + nut);
                }
            }
        }
    }
}

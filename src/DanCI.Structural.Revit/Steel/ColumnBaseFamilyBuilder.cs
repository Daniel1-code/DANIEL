using System;
using System.Globalization;
using Autodesk.Revit.DB;
using DanCI.Structural.Eurocodes.EC3;
using static DanCI.Structural.Revit.Steel.FamilyBuilderTools;

namespace DanCI.Structural.Revit.Steel
{
    /// <summary>
    /// Genere par programme la famille Revit d'un pied de poteau calcule par DanCI : platine,
    /// tiges d'ancrage et plaquettes d'appui, a partir du gabarit « Modele generique metrique ».
    ///
    /// <para><b>Contrat de la famille</b> (parametres de type, prefixe DanCI_) :</para>
    /// <list type="bullet">
    /// <item><c>DanCI_Platine_Epaisseur</c>, <c>DanCI_Calage</c>, <c>DanCI_Tige_Scellement</c>,
    /// <c>DanCI_Tige_Depassement</c>, <c>DanCI_Plaquette_Epaisseur</c> : longueurs qui PILOTENT la
    /// geometrie (bornes des extrusions associees, directement ou par formules) ;</item>
    /// <item><c>DanCI_Platine</c>, <c>DanCI_Tiges</c>, <c>DanCI_Soudure</c>,
    /// <c>DanCI_Verification</c> : textes pour les etiquettes et les nomenclatures ;</item>
    /// <item><c>DanCI_Taux</c> : taux de travail maximal.</item>
    /// </list>
    /// Les dimensions EN PLAN (platine, entraxes) sont figees par la configuration : une famille
    /// par configuration, nommee d'apres elle. Ainsi la geometrie dessinee est toujours celle
    /// qui a ete verifiee.
    ///
    /// Origine : centre du profile, sur la FACE SUPERIEURE de la platine (le pied du poteau).
    /// Axe X local = hauteur du profile (plan du portique).
    /// </summary>
    public static class ColumnBaseFamilyBuilder
    {
        public const string FamilyPrefix = "DanCI_PiedDePoteau";

        /// <summary>Nom de famille unique pour une configuration de pied de poteau.</summary>
        public static string FamilyName(ColumnBaseGeometry g)
        {
            var ci = CultureInfo.InvariantCulture;
            return string.Format(ci, "{0}_{1}_{2:0}x{3:0}x{4:0}_{5}M{6:0}_{7}",
                FamilyPrefix, g.Column.Name.Replace(" ", string.Empty), g.PlateLengthMm, g.PlateWidthMm,
                g.PlateThicknessMm, g.AnchorCount, g.AnchorDiameterMm,
                g.Layout == AnchorLayout.OutsideFlanges ? "E" : "A");
        }

        /// <summary>Type de la famille de ce pied, genere et charge si besoin. A appeler HORS transaction.</summary>
        public static FamilySymbol Ensure(Document doc, ColumnBaseResult design, out string message) =>
            CreateAndLoad(doc, FamilyName(design.Geometry), fam => Build(fam, design), out message);

        private static void Build(Document fam, ColumnBaseResult design)
        {
            var g = design.Geometry;
            FamilyManager fm = fam.FamilyManager;

            Length(fm, "DanCI_Platine_Epaisseur", g.PlateThicknessMm);
            Length(fm, "DanCI_Calage", g.GroutThicknessMm);
            Length(fm, "DanCI_Tige_Diametre", g.AnchorDiameterMm);
            Length(fm, "DanCI_Tige_Scellement", design.AnchorEmbedmentMm);
            FamilyParameter above = Length(fm, "DanCI_Tige_Depassement", Math.Ceiling(1.1 * g.AnchorDiameterMm + 10));
            FamilyParameter washer = Length(fm, "DanCI_Plaquette_Epaisseur", Math.Max(5, Math.Ceiling(0.3 * g.AnchorDiameterMm)));
            FamilyParameter plateBottom = Derived(fm, "DanCI_Platine_Bas", "-DanCI_Platine_Epaisseur");
            FamilyParameter rodBottom = Derived(fm, "DanCI_Tige_Bas", "-(DanCI_Platine_Epaisseur + DanCI_Calage + DanCI_Tige_Scellement)");

            var ci = CultureInfo.InvariantCulture;
            Text(fm, "DanCI_Platine", string.Format(ci, "{0:0} x {1:0} x {2:0} mm {3}", g.PlateLengthMm, g.PlateWidthMm, g.PlateThicknessMm, g.Grade));
            Text(fm, "DanCI_Tiges", string.Format(ci, "{0} M{1:0} classe {2}, scellement {3:0} mm", g.AnchorCount, g.AnchorDiameterMm,
                                                  ColumnBaseDesign.GradeLabel(g.AnchorGrade), design.AnchorEmbedmentMm));
            Text(fm, "DanCI_Soudure", string.Format(ci, "Cordons d'angle a = {0:0} mm, tour complet du profile", g.WeldThroatMm));
            Text(fm, "DanCI_Verification", "EN 1993-1-8 + NF EN 1993-1-8/NA, DanCI Steel Hangar" + (design.IsValid ? "" : " - NON CONFORME"));
            Number(fm, "DanCI_Taux", design.MaxUtilization);

            XYZ o = XYZ.Zero;
            SketchPlane plane = SketchPlane.Create(fam, Plane.CreateByNormalAndOrigin(XYZ.BasisZ, o));
            Extrude(fam, Rectangle(o, XYZ.BasisX, XYZ.BasisY, 0, 0, g.PlateLengthMm, g.PlateWidthMm), plane,
                    -g.PlateThicknessMm, 0, plateBottom, null);

            double washerSide = Math.Ceiling(3 * g.AnchorDiameterMm / 5) * 5;
            foreach (var (x, y) in g.AnchorPositions())
            {
                Extrude(fam, Circle(o, XYZ.BasisX, XYZ.BasisY, x, y, g.AnchorDiameterMm), plane,
                        -(g.PlateThicknessMm + g.GroutThicknessMm + design.AnchorEmbedmentMm), 1.1 * g.AnchorDiameterMm + 10, rodBottom, above);
                Extrude(fam, Rectangle(o, XYZ.BasisX, XYZ.BasisY, x, y, washerSide, washerSide), plane,
                        0, Math.Max(5, Math.Ceiling(0.3 * g.AnchorDiameterMm)), null, washer);
            }
        }
    }
}

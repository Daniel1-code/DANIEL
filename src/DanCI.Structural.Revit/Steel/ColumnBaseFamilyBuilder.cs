using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using Autodesk.Revit.ApplicationServices;
using Autodesk.Revit.DB;
using DanCI.Structural.Core.Units;
using DanCI.Structural.Eurocodes.EC3;

namespace DanCI.Structural.Revit.Steel
{
    /// <summary>
    /// Genere par programme la famille Revit d'un pied de poteau calcule par DanCI : platine,
    /// tiges d'ancrage et plaquettes d'appui, a partir du gabarit « Modele generique metrique ».
    ///
    /// <para><b>Contrat de la famille</b> (parametres de type, prefixe DanCI_) :</para>
    /// <list type="bullet">
    /// <item><c>DanCI_Platine_Epaisseur</c>, <c>DanCI_Calage</c>, <c>DanCI_Tige_Diametre</c>,
    /// <c>DanCI_Tige_Scellement</c>, <c>DanCI_Tige_Depassement</c> : longueurs qui PILOTENT la
    /// geometrie (bornes des extrusions associees par formules) ;</item>
    /// <item><c>DanCI_Platine</c>, <c>DanCI_Tiges</c>, <c>DanCI_Soudure</c>,
    /// <c>DanCI_Verification</c> : textes pour les etiquettes et les nomenclatures ;</item>
    /// <item><c>DanCI_Taux</c> : taux de travail maximal.</item>
    /// </list>
    /// Les dimensions EN PLAN (platine, entraxes) sont figees par la configuration : une famille
    /// par configuration, nommee d'apres elle, que DanCI regenere quand le calcul change. Ainsi
    /// la geometrie dessinee est toujours celle qui a ete verifiee.
    ///
    /// Origine de la famille : centre du profile, sur la FACE SUPERIEURE de la platine (le pied
    /// du poteau). Axe X local = hauteur du profile (plan du portique).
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

        /// <summary>
        /// Rend le type de la famille de ce pied de poteau, en la generant et en la chargeant
        /// dans <paramref name="doc"/> si elle n'y est pas encore. A appeler HORS transaction :
        /// le chargement d'une famille est refuse dans un document en cours de modification.
        /// </summary>
        public static FamilySymbol Ensure(Document doc, ColumnBaseResult design, out string message)
        {
            message = null;
            var g = design.Geometry;
            string name = FamilyName(g);
            Family existing = new FilteredElementCollector(doc).OfClass(typeof(Family)).Cast<Family>()
                .FirstOrDefault(f => f.Name == name);
            if (existing != null) return FirstSymbol(doc, existing);

            Application app = doc.Application;
            string template = FindGenericModelTemplate(app);
            if (template == null)
            {
                message = "Gabarit « Modele generique metrique » introuvable dans " + app.FamilyTemplatePath +
                          " : la famille du pied de poteau n'a pas pu etre generee.";
                return null;
            }

            Document fam = app.NewFamilyDocument(template);
            string path = null;
            try
            {
                using (var t = new Transaction(fam, "DanCI - Pied de poteau"))
                {
                    t.Start();
                    Build(fam, design);
                    t.Commit();
                }
                string folder = Path.Combine(Path.GetTempPath(), "DanCI", "Familles");
                Directory.CreateDirectory(folder);
                path = Path.Combine(folder, name + ".rfa");
                fam.SaveAs(path, new SaveAsOptions { OverwriteExistingFile = true });
            }
            finally
            {
                fam.Close(false);
            }

            if (!doc.LoadFamily(path, new OverwriteFamilyOptions(), out Family loaded) || loaded == null)
            {
                message = "La famille " + name + " n'a pas pu etre chargee.";
                return null;
            }
            return FirstSymbol(doc, loaded);
        }

        private static FamilySymbol FirstSymbol(Document doc, Family family)
        {
            ElementId id = family.GetFamilySymbolIds().FirstOrDefault();
            return id == null ? null : doc.GetElement(id) as FamilySymbol;
        }

        // ------------------------------------------------------------- gabarit

        /// <summary>
        /// Gabarit de modele generique metrique, version anglaise ou francaise, a l'exclusion des
        /// gabarits bases sur une face, une ligne, un mur ou adaptatifs.
        /// </summary>
        public static string FindGenericModelTemplate(Application app)
        {
            string root = app.FamilyTemplatePath;
            if (string.IsNullOrEmpty(root) || !Directory.Exists(root)) return null;
            var files = Directory.GetFiles(root, "*.rft", SearchOption.AllDirectories);
            string[] excluded = { "FACE", "LINE", "LIGNE", "WALL", "MUR", "ADAPT", "PATTERN", "MOTIF", "CEILING", "PLAFOND", "FLOOR", "SOL", "ROOF", "TOIT", "TWO LEVEL", "DEUX NIVEAUX" };
            return files
                .Select(f => new { Path = f, Key = Normalize(System.IO.Path.GetFileNameWithoutExtension(f)) })
                .Where(f => (f.Key.Contains("GENERIC MODEL") || f.Key.Contains("MODELE GENERIQUE"))
                            && !excluded.Any(x => f.Key.Contains(x)))
                .OrderBy(f => f.Key.Contains("METRI") ? 0 : 1)
                .ThenBy(f => f.Key.Length)
                .Select(f => f.Path)
                .FirstOrDefault();
        }

        private static string Normalize(string s)
        {
            string d = s.Normalize(NormalizationForm.FormD);
            var sb = new StringBuilder();
            foreach (char c in d)
            {
                if (CharUnicodeInfo.GetUnicodeCategory(c) != UnicodeCategory.NonSpacingMark) sb.Append(char.ToUpperInvariant(c));
            }
            return sb.ToString().Replace('_', ' ').Replace('-', ' ');
        }

        // ---------------------------------------------------------- geometrie

        private static double Ft(double mm) => UnitConverter.MmToFeet(mm);

        private static void Build(Document fam, ColumnBaseResult design)
        {
            var g = design.Geometry;
            FamilyManager fm = fam.FamilyManager;
            if (fm.CurrentType == null) fm.NewType(FamilyName(g));

            try
            {
                Category connections = fam.Settings.Categories.get_Item(BuiltInCategory.OST_StructConnections);
                if (connections != null) fam.OwnerFamily.FamilyCategory = connections;
            }
            catch (Exception)
            {
                // Le gabarit refuse le changement de categorie : la famille reste un modele generique.
            }

            // Longueurs pilotantes.
            FamilyParameter tp = Length(fm, "DanCI_Platine_Epaisseur", g.PlateThicknessMm);
            FamilyParameter grout = Length(fm, "DanCI_Calage", g.GroutThicknessMm);
            FamilyParameter d = Length(fm, "DanCI_Tige_Diametre", g.AnchorDiameterMm);
            FamilyParameter embed = Length(fm, "DanCI_Tige_Scellement", design.AnchorEmbedmentMm);
            FamilyParameter above = Length(fm, "DanCI_Tige_Depassement", Math.Ceiling(0.8 * g.AnchorDiameterMm + 0.3 * g.AnchorDiameterMm + 10));
            FamilyParameter washer = Length(fm, "DanCI_Plaquette_Epaisseur", Math.Max(5, Math.Ceiling(0.3 * g.AnchorDiameterMm)));

            // Bornes derivees, par formules : modifier une longueur ci-dessus deplace la geometrie.
            FamilyParameter plateBottom = Derived(fm, "DanCI_Platine_Bas", "-DanCI_Platine_Epaisseur");
            FamilyParameter rodBottom = Derived(fm, "DanCI_Tige_Bas", "-(DanCI_Platine_Epaisseur + DanCI_Calage + DanCI_Tige_Scellement)");
            FamilyParameter washerTop = Derived(fm, "DanCI_Plaquette_Haut", "DanCI_Plaquette_Epaisseur");

            // Textes pour etiquettes et nomenclatures.
            var ci = CultureInfo.InvariantCulture;
            Text(fm, "DanCI_Platine", string.Format(ci, "{0:0} x {1:0} x {2:0} mm {3}", g.PlateLengthMm, g.PlateWidthMm, g.PlateThicknessMm, g.Grade));
            Text(fm, "DanCI_Tiges", string.Format(ci, "{0} M{1:0} classe {2}, scellement {3:0} mm", g.AnchorCount, g.AnchorDiameterMm,
                                                  ColumnBaseDesign.GradeLabel(g.AnchorGrade), design.AnchorEmbedmentMm));
            Text(fm, "DanCI_Soudure", string.Format(ci, "Cordons d'angle a = {0:0} mm, tour complet du profile", g.WeldThroatMm));
            Text(fm, "DanCI_Verification", "EN 1993-1-8 + NF EN 1993-1-8/NA, DanCI Steel Hangar" + (design.IsValid ? "" : " - NON CONFORME"));
            FamilyParameter rate = fm.AddParameter("DanCI_Taux", GroupTypeId.Data, SpecTypeId.Number, false);
            fm.Set(rate, design.MaxUtilization);

            SketchPlane plane = SketchPlane.Create(fam, Plane.CreateByNormalAndOrigin(XYZ.BasisZ, XYZ.Zero));

            // Platine : de -t_p a 0.
            Extrusion plate = fam.FamilyCreate.NewExtrusion(true, Rectangle(0, 0, g.PlateLengthMm, g.PlateWidthMm), plane, Ft(1));
            Bind(fm, plate, BuiltInParameter.EXTRUSION_START_PARAM, plateBottom);
            Bind(fm, plate, BuiltInParameter.EXTRUSION_END_PARAM, null);

            // Tiges : du fond du scellement au-dessus de l'ecrou ; plaquettes sur la platine.
            double washerSide = Math.Ceiling(3 * g.AnchorDiameterMm / 5) * 5;
            foreach (var (x, y) in g.AnchorPositions())
            {
                var circle = new CurveArrArray();
                var loop = new CurveArray();
                XYZ c = new XYZ(Ft(x), Ft(y), 0);
                double r = Ft(g.AnchorDiameterMm / 2);
                loop.Append(Arc.Create(c, r, 0, Math.PI, XYZ.BasisX, XYZ.BasisY));
                loop.Append(Arc.Create(c, r, Math.PI, 2 * Math.PI, XYZ.BasisX, XYZ.BasisY));
                circle.Append(loop);
                Extrusion rod = fam.FamilyCreate.NewExtrusion(true, circle, plane, Ft(1));
                Bind(fm, rod, BuiltInParameter.EXTRUSION_START_PARAM, rodBottom);
                Bind(fm, rod, BuiltInParameter.EXTRUSION_END_PARAM, above);

                Extrusion plate2 = fam.FamilyCreate.NewExtrusion(true, Rectangle(x, y, washerSide, washerSide), plane, Ft(1));
                Bind(fm, plate2, BuiltInParameter.EXTRUSION_START_PARAM, null);
                Bind(fm, plate2, BuiltInParameter.EXTRUSION_END_PARAM, washerTop);
            }

            // Materiau : acier, s'il existe dans le gabarit.
            fam.Regenerate();
        }

        private static CurveArrArray Rectangle(double cx, double cy, double lx, double ly)
        {
            XYZ p0 = new XYZ(Ft(cx - lx / 2), Ft(cy - ly / 2), 0);
            XYZ p1 = new XYZ(Ft(cx + lx / 2), Ft(cy - ly / 2), 0);
            XYZ p2 = new XYZ(Ft(cx + lx / 2), Ft(cy + ly / 2), 0);
            XYZ p3 = new XYZ(Ft(cx - lx / 2), Ft(cy + ly / 2), 0);
            var loop = new CurveArray();
            loop.Append(Line.CreateBound(p0, p1));
            loop.Append(Line.CreateBound(p1, p2));
            loop.Append(Line.CreateBound(p2, p3));
            loop.Append(Line.CreateBound(p3, p0));
            var profile = new CurveArrArray();
            profile.Append(loop);
            return profile;
        }

        private static FamilyParameter Length(FamilyManager fm, string name, double mm)
        {
            FamilyParameter p = fm.AddParameter(name, GroupTypeId.Geometry, SpecTypeId.Length, false);
            fm.Set(p, Ft(mm));
            return p;
        }

        private static FamilyParameter Derived(FamilyManager fm, string name, string formula)
        {
            FamilyParameter p = fm.AddParameter(name, GroupTypeId.Geometry, SpecTypeId.Length, false);
            fm.SetFormula(p, formula);
            return p;
        }

        private static void Text(FamilyManager fm, string name, string value)
        {
            FamilyParameter p = fm.AddParameter(name, GroupTypeId.IdentityData, SpecTypeId.String.Text, false);
            fm.Set(p, value);
        }

        /// <summary>Associe une borne d'extrusion a un parametre de famille, ou la met a 0.</summary>
        private static void Bind(FamilyManager fm, Extrusion e, BuiltInParameter which, FamilyParameter driver)
        {
            Parameter p = e.get_Parameter(which);
            if (p == null) return;
            if (driver == null)
            {
                if (!p.IsReadOnly) p.Set(0.0);
                return;
            }
            fm.AssociateElementParameterToFamilyParameter(p, driver);
        }

        /// <summary>Recharge une famille deja presente en ecrasant ses valeurs de parametres.</summary>
        private sealed class OverwriteFamilyOptions : IFamilyLoadOptions
        {
            public bool OnFamilyFound(bool familyInUse, out bool overwriteParameterValues)
            {
                overwriteParameterValues = true;
                return true;
            }

            public bool OnSharedFamilyFound(Family sharedFamily, bool familyInUse, out FamilySource source, out bool overwriteParameterValues)
            {
                source = FamilySource.Family;
                overwriteParameterValues = true;
                return true;
            }
        }
    }
}

using System;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using Autodesk.Revit.ApplicationServices;
using Autodesk.Revit.DB;
using DanCI.Structural.Core.Units;

namespace DanCI.Structural.Revit.Steel
{
    /// <summary>
    /// Outils communs aux familles d'assemblages generees par DanCI : gabarit, creation,
    /// chargement, parametres et extrusions.
    /// </summary>
    internal static class FamilyBuilderTools
    {
        public static double Ft(double mm) => UnitConverter.MmToFeet(mm);

        /// <summary>
        /// Genere une famille a partir du gabarit de modele generique, la sauvegarde dans le dossier
        /// temporaire DanCI et la charge dans <paramref name="doc"/>. A appeler HORS transaction.
        /// Rend le premier type de la famille, ou null avec un message.
        /// </summary>
        public static FamilySymbol CreateAndLoad(Document doc, string name, Action<Document> build, out string message)
        {
            message = null;
            Family existing = new FilteredElementCollector(doc).OfClass(typeof(Family)).Cast<Family>()
                .FirstOrDefault(f => f.Name == name);
            if (existing != null) return FirstSymbol(doc, existing);

            Application app = doc.Application;
            string template = FindGenericModelTemplate(app);
            if (template == null)
            {
                message = "Gabarit « Modele generique metrique » introuvable dans " + app.FamilyTemplatePath +
                          " : la famille " + name + " n'a pas pu etre generee.";
                return null;
            }

            Document fam = app.NewFamilyDocument(template);
            string path = null;
            Family loaded = null;
            var errors = new System.Collections.Generic.List<string>();
            try
            {
                using (var t = new Transaction(fam, "DanCI - " + name))
                {
                    t.Start();
                    FamilyManager fm = fam.FamilyManager;
                    if (fm.CurrentType == null) fm.NewType(name);
                    try
                    {
                        Category connections = fam.Settings.Categories.get_Item(BuiltInCategory.OST_StructConnections);
                        if (connections != null) fam.OwnerFamily.FamilyCategory = connections;
                    }
                    catch (Exception)
                    {
                        // Le gabarit refuse le changement de categorie : la famille reste un modele generique.
                    }
                    build(fam);
                    fam.Regenerate();
                    t.Commit();
                }

                // Copie sur disque, pour que l'utilisateur puisse la reutiliser ; un echec ici n'empeche pas le chargement.
                try
                {
                    string folder = Path.Combine(Path.GetTempPath(), "DanCI", "Familles");
                    Directory.CreateDirectory(folder);
                    path = Path.Combine(folder, name + ".rfa");
                    fam.SaveAs(path, new SaveAsOptions { OverwriteExistingFile = true });
                }
                catch (Exception ex)
                {
                    path = null;
                    errors.Add("enregistrement : " + ex.Message);
                }

                // Chargement direct du document de famille dans le projet (hors transaction du projet).
                try
                {
                    loaded = fam.LoadFamily(doc, new OverwriteFamilyOptions());
                }
                catch (Exception ex)
                {
                    errors.Add("chargement direct : " + ex.Message);
                }
            }
            finally
            {
                fam.Close(false);
            }

            // Repli : chargement du fichier enregistre, dans une transaction du projet.
            if (loaded == null && path != null)
            {
                using (var t = new Transaction(doc, "DanCI - Charger " + name))
                {
                    try
                    {
                        t.Start();
                        if (doc.LoadFamily(path, new OverwriteFamilyOptions(), out Family f) && f != null) loaded = f;
                        if (loaded != null) t.Commit(); else t.RollBack();
                    }
                    catch (Exception ex)
                    {
                        if (t.HasStarted() && !t.HasEnded()) t.RollBack();
                        errors.Add("chargement du fichier : " + ex.Message);
                    }
                }
            }

            loaded = loaded ?? new FilteredElementCollector(doc).OfClass(typeof(Family)).Cast<Family>().FirstOrDefault(f => f.Name == name);
            if (loaded == null)
            {
                message = "La famille " + name + " n'a pas pu etre chargee" + (errors.Count > 0 ? " (" + string.Join(" ; ", errors) + ")." : ".");
                return null;
            }
            return FirstSymbol(doc, loaded);
        }

        private static FamilySymbol FirstSymbol(Document doc, Family family)
        {
            ElementId id = family.GetFamilySymbolIds().FirstOrDefault();
            return id == null ? null : doc.GetElement(id) as FamilySymbol;
        }

        /// <summary>
        /// Gabarit de modele generique metrique, version anglaise ou francaise, a l'exclusion des
        /// gabarits bases sur une face, une ligne, un mur ou adaptatifs.
        /// </summary>
        public static string FindGenericModelTemplate(Application app)
        {
            string root = app.FamilyTemplatePath;
            if (string.IsNullOrEmpty(root) || !Directory.Exists(root)) return null;
            var files = Directory.GetFiles(root, "*.rft", SearchOption.AllDirectories);
            string[] excluded = { "FACE", "LINE", "LIGNE", "WALL", "MUR", "ADAPT", "PATTERN", "MOTIF", "CEILING", "PLAFOND", "FLOOR", "ROOF", "TOIT", "TWO LEVEL", "DEUX NIVEAUX" };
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

        /// <summary>Contour ferme a partir de points (mm) dans un plan donne par deux axes.</summary>
        public static CurveArrArray Polygon(XYZ origin, XYZ u, XYZ v, params (double a, double b)[] points)
        {
            var loop = new CurveArray();
            for (int i = 0; i < points.Length; i++)
            {
                var p0 = points[i];
                var p1 = points[(i + 1) % points.Length];
                XYZ a = origin + u * Ft(p0.a) + v * Ft(p0.b);
                XYZ b = origin + u * Ft(p1.a) + v * Ft(p1.b);
                loop.Append(Line.CreateBound(a, b));
            }
            var profile = new CurveArrArray();
            profile.Append(loop);
            return profile;
        }

        /// <summary>Rectangle centre (cx, cy) de cotes (lx, ly), dans le plan (u, v) passant par origin.</summary>
        public static CurveArrArray Rectangle(XYZ origin, XYZ u, XYZ v, double cx, double cy, double lx, double ly) =>
            Polygon(origin, u, v, (cx - lx / 2, cy - ly / 2), (cx + lx / 2, cy - ly / 2), (cx + lx / 2, cy + ly / 2), (cx - lx / 2, cy + ly / 2));

        /// <summary>Cercle de centre (cx, cy) et de diametre d, dans le plan (u, v).</summary>
        public static CurveArrArray Circle(XYZ origin, XYZ u, XYZ v, double cx, double cy, double d)
        {
            var loop = new CurveArray();
            XYZ c = origin + u * Ft(cx) + v * Ft(cy);
            double r = Ft(d / 2);
            loop.Append(Arc.Create(c, r, 0, Math.PI, u, v));
            loop.Append(Arc.Create(c, r, Math.PI, 2 * Math.PI, u, v));
            var profile = new CurveArrArray();
            profile.Append(loop);
            return profile;
        }

        public static FamilyParameter Length(FamilyManager fm, string name, double mm)
        {
            FamilyParameter p = fm.AddParameter(name, GroupTypeId.Geometry, SpecTypeId.Length, false);
            fm.Set(p, Ft(mm));
            return p;
        }

        public static FamilyParameter Derived(FamilyManager fm, string name, string formula)
        {
            FamilyParameter p = fm.AddParameter(name, GroupTypeId.Geometry, SpecTypeId.Length, false);
            fm.SetFormula(p, formula);
            return p;
        }

        public static void Text(FamilyManager fm, string name, string value)
        {
            FamilyParameter p = fm.AddParameter(name, GroupTypeId.IdentityData, SpecTypeId.String.Text, false);
            fm.Set(p, value);
        }

        public static void Number(FamilyManager fm, string name, double value)
        {
            FamilyParameter p = fm.AddParameter(name, GroupTypeId.Data, SpecTypeId.Number, false);
            fm.Set(p, value);
        }

        /// <summary>Extrusion entre deux bornes, chacune fixe (mm) ou pilotee par un parametre.</summary>
        public static Extrusion Extrude(Document fam, CurveArrArray profile, SketchPlane plane,
                                        double startMm, double endMm, FamilyParameter start = null, FamilyParameter end = null)
        {
            // Creee de 0 a max(fin, 1 mm), puis bornes fixees dans l'ordre debut, fin : chaque etape garde debut < fin.
            Extrusion e = fam.FamilyCreate.NewExtrusion(true, profile, plane, Ft(Math.Max(endMm, 1)));
            FamilyManager fm = fam.FamilyManager;
            Set(fm, e, BuiltInParameter.EXTRUSION_START_PARAM, startMm, start);
            Set(fm, e, BuiltInParameter.EXTRUSION_END_PARAM, endMm, end);
            return e;
        }

        private static void Set(FamilyManager fm, Extrusion e, BuiltInParameter which, double mm, FamilyParameter driver)
        {
            Parameter p = e.get_Parameter(which);
            if (p == null) return;
            if (driver != null) fm.AssociateElementParameterToFamilyParameter(p, driver);
            else if (!p.IsReadOnly) p.Set(Ft(mm));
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

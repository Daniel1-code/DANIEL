using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using Autodesk.Revit.DB;
using Autodesk.Revit.DB.Structure;
using DanCI.BOQ.Core.Diagnostics;
using DanCI.BOQ.Core.Validation;

namespace DanCI.BOQ.Addin.Analysis
{
    /// <summary>Resultat de la construction d'un batiment d'essai dans un projet vierge.</summary>
    internal sealed class BuiltTestBuilding
    {
        public Document Document { get; set; }
        public string Failure { get; set; }
        public List<string> Notes { get; } = new List<string>();
        /// <summary>Largeur et epaisseur reelles des semelles, relues apres construction (m).</summary>
        public (double Width, double Thickness)? Footing { get; set; }
        public int Columns { get; set; }
        public int Beams { get; set; }
        public double SteelVolumeM3 { get; set; }
        public string ColumnFamily { get; set; }
        public string BeamFamily { get; set; }
        public List<ElementId> SteelIds { get; } = new List<ElementId>();
    }

    /// <summary>
    /// Construit un batiment d'essai de DanCI dans un NOUVEAU projet Revit, jamais enregistre :
    /// murs, ouvertures, dalles et semelles avec les familles systeme de Revit ; ossature metallique
    /// avec des profiles de la bibliotheque de Revit s'il en trouve. Le projet de l'utilisateur
    /// n'est pas touche. L'appelant ferme le document (Close(false)).
    /// </summary>
    internal static class TestBuildingBuilder
    {
        private static double Ft(double m) => UnitUtils.ConvertToInternalUnits(m, UnitTypeId.Meters);
        private static double M3(double ft3) => UnitUtils.ConvertFromInternalUnits(ft3, UnitTypeId.CubicMeters);
        private static double M(double ft) => UnitUtils.ConvertFromInternalUnits(ft, UnitTypeId.Meters);

        public static BuiltTestBuilding Build(Autodesk.Revit.ApplicationServices.Application app, TestBuilding b)
        {
            var r = new BuiltTestBuilding();
            Document doc;
            string template = app.DefaultProjectTemplate;
            try
            {
                doc = !string.IsNullOrEmpty(template) && File.Exists(template) ? app.NewProjectDocument(template) : app.NewProjectDocument(UnitSystem.Metric);
                r.Notes.Add("Projet d'essai créé " + (!string.IsNullOrEmpty(template) && File.Exists(template) ? "avec le gabarit « " + Path.GetFileName(template) + " »." : "sans gabarit."));
            }
            catch (Exception ex)
            {
                r.Failure = "Revit n'a pas pu créer de projet vierge (" + ex.Message + ").";
                return r;
            }
            r.Document = doc;

            var warnings = new SortedSet<string>();
            using (var t = new Transaction(doc, "DanCI — bâtiment d'essai " + b.Name))
            {
                FailureHandlingOptions fho = t.GetFailureHandlingOptions();
                fho.SetFailuresPreprocessor(new QuietWarnings(warnings));
                t.SetFailureHandlingOptions(fho);
                t.Start();
                try
                {
                    BuildInside(doc, b, r);
                }
                catch (Exception ex)
                {
                    if (t.HasStarted() && !t.HasEnded()) t.RollBack();
                    r.Failure = "Construction interrompue : " + ex.Message;
                    BoqLog.Error("Auto-contrôle : construction de « " + b.Name + " »", ex);
                    return r;
                }
                if (r.Failure != null) { t.RollBack(); return r; }
                if (t.Commit() != TransactionStatus.Committed)
                {
                    r.Failure = "Revit a refusé la construction du bâtiment d'essai.";
                    return r;
                }
            }
            foreach (string w in warnings.Take(5)) r.Notes.Add("Avertissement de Revit pendant la construction : " + w);
            ReadBack(doc, r);
            return r;
        }

        private sealed class QuietWarnings : IFailuresPreprocessor
        {
            private readonly ISet<string> sink;
            public QuietWarnings(ISet<string> sink) { this.sink = sink; }
            public FailureProcessingResult PreprocessFailures(FailuresAccessor a)
            {
                foreach (FailureMessageAccessor f in a.GetFailureMessages())
                {
                    if (f.GetSeverity() == FailureSeverity.Warning)
                    {
                        sink.Add(f.GetDescriptionText());
                        a.DeleteWarning(f);
                    }
                }
                return FailureProcessingResult.Continue;
            }
        }

        private static void BuildInside(Document doc, TestBuilding b, BuiltTestBuilding r)
        {
            // Niveaux propres a l'essai (noms reconnaissables).
            var levels = new List<Level>();
            foreach (var (name, elevation) in b.Levels)
            {
                Level l = Level.Create(doc, Ft(elevation));
                l.Name = name;
                levels.Add(l);
            }

            // Materiaux : beton (classe « Béton ») et brique (classe « Maçonnerie »).
            Material concrete = NewMaterial(doc, ModelSelfCheck.Prefix + "Béton", "Béton");
            Material brick = NewMaterial(doc, ModelSelfCheck.Prefix + "Brique", "Maçonnerie");

            WallType baseWall = new FilteredElementCollector(doc).OfClass(typeof(WallType)).Cast<WallType>().FirstOrDefault(w => w.Kind == WallKind.Basic);
            var wallTypes = new Dictionary<string, WallType>();
            WallType WallTypeFor(bool isConcrete, double thickness)
            {
                string key = (isConcrete ? "Béton " : "Brique ") + Math.Round(thickness * 100) + " cm";
                if (wallTypes.TryGetValue(key, out WallType wt)) return wt;
                if (baseWall == null) throw new InvalidOperationException("aucun type de mur de base dans le projet vierge");
                wt = (WallType)baseWall.Duplicate(ModelSelfCheck.Prefix + key);
                wt.SetCompoundStructure(CompoundStructure.CreateSingleLayerCompoundStructure(MaterialFunctionAssignment.Structure, Ft(thickness), (isConcrete ? concrete : brick).Id));
                wallTypes[key] = wt;
                return wt;
            }

            // Murs fermes (boucles) et ouvertures.
            var footingWalls = new List<Wall>();
            foreach (TestWallLoop loop in b.Loops)
            {
                Level level = levels[loop.Level];
                double z = level.Elevation;
                TestRect a = loop.Axis;
                XYZ[] c = { new XYZ(Ft(a.X0), Ft(a.Y0), z), new XYZ(Ft(a.X1), Ft(a.Y0), z), new XYZ(Ft(a.X1), Ft(a.Y1), z), new XYZ(Ft(a.X0), Ft(a.Y1), z) };
                WallType wt = WallTypeFor(loop.Concrete, loop.ThicknessM);
                var sides = new Wall[4];
                for (int s = 0; s < 4; s++)
                {
                    sides[s] = Wall.Create(doc, Line.CreateBound(c[s], c[(s + 1) % 4]), wt.Id, level.Id, Ft(loop.HeightM), 0, false, loop.Concrete);
                    if (loop.Footings) footingWalls.Add(sides[s]);
                }
                doc.Regenerate();
                foreach (TestOpening o in loop.Openings)
                    Cut(doc, sides[o.Side], c[o.Side], c[(o.Side + 1) % 4], z, o);
            }
            foreach (TestWall w in b.Walls)
            {
                Level level = levels[w.Level];
                double z = level.Elevation;
                XYZ p1 = new XYZ(Ft(w.X1), Ft(w.Y1), z), p2 = new XYZ(Ft(w.X2), Ft(w.Y2), z);
                Wall wall = Wall.Create(doc, Line.CreateBound(p1, p2), WallTypeFor(w.Concrete, w.ThicknessM).Id, level.Id, Ft(w.HeightM), 0, false, w.Concrete);
                doc.Regenerate();
                foreach (TestOpening o in w.Openings) Cut(doc, wall, p1, p2, z, o);
            }

            // Dalles.
            if (b.Slabs.Count > 0)
            {
                ElementId defaultFloor = Floor.GetDefaultFloorType(doc, false);
                var floorTypes = new Dictionary<double, FloorType>();
                foreach (TestSlab s in b.Slabs)
                {
                    if (!floorTypes.TryGetValue(s.ThicknessM, out FloorType ft))
                    {
                        FloorType source = doc.GetElement(defaultFloor) as FloorType ??
                                           new FilteredElementCollector(doc).OfClass(typeof(FloorType)).Cast<FloorType>().FirstOrDefault(x => !x.IsFoundationSlab);
                        if (source == null) throw new InvalidOperationException("aucun type de sol dans le projet vierge");
                        ft = (FloorType)source.Duplicate(ModelSelfCheck.Prefix + "Dalle béton " + Math.Round(s.ThicknessM * 100) + " cm");
                        ft.SetCompoundStructure(CompoundStructure.CreateSingleLayerCompoundStructure(MaterialFunctionAssignment.Structure, Ft(s.ThicknessM), concrete.Id));
                        floorTypes[s.ThicknessM] = ft;
                    }
                    Level level = levels[s.Level];
                    TestRect o = s.Outline;
                    double z = level.Elevation;
                    XYZ[] c = { new XYZ(Ft(o.X0), Ft(o.Y0), z), new XYZ(Ft(o.X1), Ft(o.Y0), z), new XYZ(Ft(o.X1), Ft(o.Y1), z), new XYZ(Ft(o.X0), Ft(o.Y1), z) };
                    var loop = new CurveLoop();
                    for (int i = 0; i < 4; i++) loop.Append(Line.CreateBound(c[i], c[(i + 1) % 4]));
                    Floor.Create(doc, new List<CurveLoop> { loop }, ft.Id, level.Id, true, null, 0);
                }
            }

            // Semelles filantes.
            if (footingWalls.Count > 0)
            {
                WallFoundationType source = new FilteredElementCollector(doc).OfClass(typeof(WallFoundationType)).Cast<WallFoundationType>().FirstOrDefault();
                if (source == null)
                {
                    r.Notes.Add("Semelles filantes non testées : le projet vierge n'a aucun type de semelle filante.");
                }
                else
                {
                    var ft = (WallFoundationType)source.Duplicate(ModelSelfCheck.Prefix + "Semelle filante");
                    Set(ft, BuiltInParameter.CONTINUOUS_FOOTING_WIDTH, Ft(b.FootingWidthM));
                    Set(ft, BuiltInParameter.STRUCTURAL_FOUNDATION_THICKNESS, Ft(b.FootingThicknessM));
                    Parameter mat = ft.get_Parameter(BuiltInParameter.STRUCTURAL_MATERIAL_PARAM);
                    if (mat != null && !mat.IsReadOnly) mat.Set(concrete.Id);
                    doc.Regenerate();
                    foreach (Wall w in footingWalls) WallFoundation.Create(doc, ft.Id, w.Id);
                }
            }

            if (b.Steel != null) BuildSteel(doc, b.Steel, levels, r);
        }

        private static void Cut(Document doc, Wall wall, XYZ start, XYZ end, double z, TestOpening o)
        {
            XYZ dir = (end - start).Normalize();
            XYZ p = start + dir * Ft(o.OffsetM);
            XYZ q = start + dir * Ft(o.OffsetM + o.WidthM);
            doc.Create.NewOpening(wall, new XYZ(p.X, p.Y, z + Ft(o.SillM)), new XYZ(q.X, q.Y, z + Ft(o.SillM + o.HeightM)));
        }

        private static Material NewMaterial(Document doc, string name, string materialClass)
        {
            var m = (Material)doc.GetElement(Material.Create(doc, name));
            m.MaterialClass = materialClass;
            return m;
        }

        private static void Set(Element e, BuiltInParameter bip, double value)
        {
            Parameter p = e.get_Parameter(bip);
            if (p != null && !p.IsReadOnly && p.StorageType == StorageType.Double) p.Set(value);
        }

        private static void BuildSteel(Document doc, TestSteelFrame frame, List<Level> levels, BuiltTestBuilding r)
        {
            var app = doc.Application;
            List<string> roots = LibraryRoots(app);
            List<string> files = Families(roots);
            var profile = new Regex(@"(?i)(\bHE[ABM]\b|HEA|HEB|IPE|\bUC\b|\bUB\b|W[-_ ]?Wide|W[-_ ]?Shapes|Universal)");
            string column = Pick(files, new Regex(@"(?i)(poteau|column|colonne|stütze)"), profile);
            string beam = Pick(files, new Regex(@"(?i)(ossature|framing|poutre|beam|träger)"), profile);
            if (column == null || beam == null)
            {
                r.Notes.Add("Ossature métallique non testée : aucun profilé acier (HEA, IPE, W…) trouvé dans la bibliothèque de Revit" +
                            (roots.Count == 0 ? " (aucun dossier de bibliothèque déclaré dans Revit)." : " (" + string.Join(" ; ", roots.Take(3)) + ")."));
                return;
            }
            FamilySymbol cs = LoadSymbol(doc, column, BuiltInCategory.OST_StructuralColumns, r);
            FamilySymbol bs = LoadSymbol(doc, beam, BuiltInCategory.OST_StructuralFraming, r);
            if (cs == null || bs == null) return;
            r.ColumnFamily = cs.FamilyName + " " + cs.Name;
            r.BeamFamily = bs.FamilyName + " " + bs.Name;
            Level bottom = levels[frame.BaseLevel], top = levels[frame.TopLevel];
            var placed = new List<FamilyInstance>();
            for (int i = 0; i < frame.ColumnsX; i++)
            for (int j = 0; j < frame.ColumnsY; j++)
            {
                FamilyInstance col = doc.Create.NewFamilyInstance(new XYZ(Ft(i * frame.SpacingXM), Ft(j * frame.SpacingYM), bottom.Elevation), cs, bottom, StructuralType.Column);
                Parameter tl = col.get_Parameter(BuiltInParameter.FAMILY_TOP_LEVEL_PARAM);
                if (tl != null && !tl.IsReadOnly) tl.Set(top.Id);
                Set(col, BuiltInParameter.FAMILY_TOP_LEVEL_OFFSET_PARAM, 0);
                Set(col, BuiltInParameter.FAMILY_BASE_LEVEL_OFFSET_PARAM, 0);
                placed.Add(col);
                r.Columns++;
            }
            double z = top.Elevation;
            XYZ P(int i, int j) => new XYZ(Ft(i * frame.SpacingXM), Ft(j * frame.SpacingYM), z);
            for (int j = 0; j < frame.ColumnsY; j++)
            for (int i = 0; i + 1 < frame.ColumnsX; i++)
            {
                placed.Add(doc.Create.NewFamilyInstance(Line.CreateBound(P(i, j), P(i + 1, j)), bs, top, StructuralType.Beam));
                r.Beams++;
            }
            for (int i = 0; i < frame.ColumnsX; i++)
            for (int j = 0; j + 1 < frame.ColumnsY; j++)
            {
                placed.Add(doc.Create.NewFamilyInstance(Line.CreateBound(P(i, j), P(i, j + 1)), bs, top, StructuralType.Beam));
                r.Beams++;
            }
            r.Notes.Add("Profilés de la bibliothèque de Revit : poteaux « " + r.ColumnFamily + " », poutres « " + r.BeamFamily + " ».");
            r.SteelIds.AddRange(placed.Select(p => p.Id));
        }

        private static FamilySymbol LoadSymbol(Document doc, string path, BuiltInCategory cat, BuiltTestBuilding r)
        {
            if (!doc.LoadFamily(path, out Family family) || family == null)
            {
                r.Notes.Add("Famille non chargée : " + Path.GetFileName(path) + ".");
                return null;
            }
            if (family.FamilyCategory == null || family.FamilyCategory.Id.Value != (long)cat)
            {
                r.Notes.Add("Famille « " + family.Name + " » écartée : catégorie inattendue.");
                return null;
            }
            FamilySymbol s = family.GetFamilySymbolIds().Select(id => doc.GetElement(id) as FamilySymbol).Where(x => x != null).OrderBy(x => x.Name, StringComparer.Ordinal).FirstOrDefault();
            if (s == null) return null;
            if (!s.IsActive) { s.Activate(); doc.Regenerate(); }
            return s;
        }

        private static List<string> LibraryRoots(Autodesk.Revit.ApplicationServices.Application app)
        {
            var roots = new List<string>();
            try { roots.AddRange(app.GetLibraryPaths().Values); } catch (Exception) { }
            roots.Add(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData), "Autodesk", "RVT " + app.VersionNumber, "Libraries"));
            return roots.Where(p => !string.IsNullOrWhiteSpace(p) && Directory.Exists(p)).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
        }

        /// <summary>Fichiers .rfa des dossiers de bibliotheque (parcours borne, dossiers illisibles ignores).</summary>
        private static List<string> Families(IEnumerable<string> roots)
        {
            var files = new List<string>();
            var stack = new Stack<string>(roots);
            int dirs = 0;
            while (stack.Count > 0 && dirs++ < 4000 && files.Count < 40000)
            {
                string d = stack.Pop();
                try
                {
                    files.AddRange(Directory.EnumerateFiles(d, "*.rfa"));
                    foreach (string s in Directory.EnumerateDirectories(d)) stack.Push(s);
                }
                catch (Exception) { }
            }
            return files;
        }

        private static string Pick(IEnumerable<string> files, Regex folder, Regex profile) =>
            files.Where(f => folder.IsMatch(Path.GetDirectoryName(f) ?? string.Empty) && profile.IsMatch(Path.GetFileNameWithoutExtension(f)) &&
                             Regex.IsMatch(Path.GetDirectoryName(f) ?? string.Empty, @"(?i)(acier|steel|metal|métal|stahl)"))
                 .OrderBy(f => Path.GetFileName(f).Length).ThenBy(f => f, StringComparer.OrdinalIgnoreCase).FirstOrDefault()
            ?? files.Where(f => folder.IsMatch(Path.GetDirectoryName(f) ?? string.Empty) && profile.IsMatch(Path.GetFileNameWithoutExtension(f)))
                 .OrderBy(f => Path.GetFileName(f).Length).ThenBy(f => f, StringComparer.OrdinalIgnoreCase).FirstOrDefault();

        /// <summary>Relit dans Revit les dimensions reelles des semelles et le volume des profiles poses.</summary>
        private static void ReadBack(Document doc, BuiltTestBuilding r)
        {
            WallFoundation wf = new FilteredElementCollector(doc).OfClass(typeof(WallFoundation)).Cast<WallFoundation>().FirstOrDefault();
            if (wf != null && doc.GetElement(wf.GetTypeId()) is WallFoundationType ft)
            {
                double w = ft.get_Parameter(BuiltInParameter.CONTINUOUS_FOOTING_WIDTH)?.AsDouble() ?? 0;
                double t = ft.get_Parameter(BuiltInParameter.STRUCTURAL_FOUNDATION_THICKNESS)?.AsDouble() ?? 0;
                if (w > 0 && t > 0) r.Footing = (M(w), M(t));
                else r.Notes.Add("Semelles filantes : largeur ou épaisseur illisible dans Revit, volume non contrôlé.");
            }
            if (r.SteelIds.Count > 0)
            {
                double v = r.SteelIds.Select(id => doc.GetElement(id)).Where(e => e != null)
                    .Sum(e => e.get_Parameter(BuiltInParameter.HOST_VOLUME_COMPUTED)?.AsDouble() ?? 0);
                r.SteelVolumeM3 = M3(v);
            }
        }
    }
}

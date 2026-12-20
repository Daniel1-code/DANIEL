using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using DanCI.BOQ.Core.Model;

namespace DanCI.BOQ.Core.Validation
{
    /// <summary>Rectangle en plan, en metres.</summary>
    public sealed class TestRect
    {
        public TestRect(double x0, double y0, double x1, double y1) { X0 = x0; Y0 = y0; X1 = x1; Y1 = y1; }
        public double X0 { get; }
        public double Y0 { get; }
        public double X1 { get; }
        public double Y1 { get; }
        public double Width => Math.Abs(X1 - X0);
        public double Depth => Math.Abs(Y1 - Y0);
        public double Area => Width * Depth;
        public double Perimeter => 2 * (Width + Depth);
    }

    /// <summary>Ouverture rectangulaire dans un mur (reservation Revit, sans famille).</summary>
    public sealed class TestOpening
    {
        /// <summary>Cote de la boucle de murs (0 : bas, 1 : droite, 2 : haut, 3 : gauche) ; 0 pour un mur seul.</summary>
        public int Side { get; set; }
        /// <summary>Distance depuis le debut du mur jusqu'au bord de l'ouverture.</summary>
        public double OffsetM { get; set; }
        public double WidthM { get; set; }
        public double HeightM { get; set; }
        public double SillM { get; set; }
        public double Area => WidthM * HeightM;
    }

    /// <summary>Quatre murs fermes sur un rectangle (axe des murs), au meme niveau.</summary>
    public sealed class TestWallLoop
    {
        public int Level { get; set; }
        public TestRect Axis { get; set; }
        public double HeightM { get; set; }
        public double ThicknessM { get; set; }
        /// <summary>Beton porteur ; sinon maconnerie non porteuse.</summary>
        public bool Concrete { get; set; }
        /// <summary>Semelles filantes sous les quatre murs.</summary>
        public bool Footings { get; set; }
        public List<TestOpening> Openings { get; } = new List<TestOpening>();
    }

    /// <summary>Un mur isole (ne touche aucun autre mur).</summary>
    public sealed class TestWall
    {
        public int Level { get; set; }
        public double X1 { get; set; }
        public double Y1 { get; set; }
        public double X2 { get; set; }
        public double Y2 { get; set; }
        public double HeightM { get; set; }
        public double ThicknessM { get; set; }
        public bool Concrete { get; set; }
        public List<TestOpening> Openings { get; } = new List<TestOpening>();
        public double Length => Math.Sqrt((X2 - X1) * (X2 - X1) + (Y2 - Y1) * (Y2 - Y1));
    }

    /// <summary>Dalle rectangulaire en beton, dessus au niveau indique.</summary>
    public sealed class TestSlab
    {
        public int Level { get; set; }
        public TestRect Outline { get; set; }
        public double ThicknessM { get; set; }
    }

    /// <summary>Ossature metallique : poteaux sur une trame et poutres qui les relient au niveau haut.</summary>
    public sealed class TestSteelFrame
    {
        public int BaseLevel { get; set; }
        public int TopLevel { get; set; }
        public int ColumnsX { get; set; }
        public int ColumnsY { get; set; }
        public double SpacingXM { get; set; }
        public double SpacingYM { get; set; }
        public int ColumnCount => ColumnsX * ColumnsY;
        /// <summary>Poutres le long de X (chaque file) et le long de Y (chaque colonne).</summary>
        public int BeamCount => ColumnsY * (ColumnsX - 1) + ColumnsX * (ColumnsY - 1);
    }

    /// <summary>Batiment d'essai : construit par DanCI dans un projet Revit vierge, jamais dans le projet de l'utilisateur.</summary>
    public sealed class TestBuilding
    {
        public string Key { get; set; }
        public string Name { get; set; }
        public string Purpose { get; set; }
        public List<(string Name, double ElevationM)> Levels { get; } = new List<(string, double)>();
        public List<TestWallLoop> Loops { get; } = new List<TestWallLoop>();
        public List<TestWall> Walls { get; } = new List<TestWall>();
        public List<TestSlab> Slabs { get; } = new List<TestSlab>();
        public TestSteelFrame Steel { get; set; }
        public double FootingWidthM { get; set; } = 0.60;
        public double FootingThicknessM { get; set; } = 0.30;
    }

    public enum SelfCheckMeasure { Sum, ElementCount }

    /// <summary>Une quantite attendue, calculee a la main a partir des dimensions du batiment d'essai.</summary>
    public sealed class SelfCheckExpectation
    {
        public string Building { get; set; }
        public string Subject { get; set; }
        public string Category { get; set; }
        public string Kind { get; set; }
        /// <summary>Nom du niveau ; null = tous les niveaux.</summary>
        public string Level { get; set; }
        public string Unit { get; set; }
        public double Expected { get; set; }
        public double TolerancePct { get; set; }
        public SelfCheckMeasure Measure { get; set; }
        /// <summary>Le calcul a la main, en clair.</summary>
        public string Formula { get; set; }
    }

    public sealed class SelfCheckLine
    {
        public SelfCheckExpectation Expectation { get; set; }
        public double? Measured { get; set; }
        public string Status { get; set; }
        public string Comment { get; set; }
        public double? GapPct => Measured.HasValue && Math.Abs(Expectation.Expected) > 1e-9
            ? (Measured.Value - Expectation.Expected) / Expectation.Expected * 100.0 : (double?)null;
        public bool Passed => Status == ModelSelfCheck.Ok;
    }

    public sealed class SelfCheckBuildingResult
    {
        public string Name { get; set; }
        public string Purpose { get; set; }
        /// <summary>Rempli si le batiment n'a pas pu etre construit ou analyse.</summary>
        public string NotRun { get; set; }
        public List<SelfCheckLine> Lines { get; } = new List<SelfCheckLine>();
        public List<string> Notes { get; } = new List<string>();
        public double Seconds { get; set; }
        public int Passed => Lines.Count(l => l.Passed);
        public int Failed => Lines.Count(l => !l.Passed);
    }

    /// <summary>Un controle du projet ouvert (stabilite, recoupement, vraisemblance, charte).</summary>
    public sealed class SelfCheckProjectItem
    {
        public string Subject { get; set; }
        public string Value { get; set; }
        public string Status { get; set; }
        public string Advice { get; set; }
    }

    public sealed class SelfCheckReport
    {
        public DateTime Date { get; set; } = DateTime.Now;
        public string Software { get; set; }
        public string RevitVersion { get; set; }
        public List<SelfCheckBuildingResult> Buildings { get; } = new List<SelfCheckBuildingResult>();
        public string ProjectName { get; set; }
        /// <summary>Null : le projet ouvert n'a pas ete controle.</summary>
        public List<SelfCheckProjectItem> Project { get; set; }
        public int Passed => Buildings.Sum(b => b.Passed);
        public int Total => Buildings.Sum(b => b.Lines.Count);
        public int NotRun => Buildings.Count(b => b.NotRun != null);
        public int ProjectWarnings => Project?.Count(p => p.Status != ModelSelfCheck.Ok && p.Status != ModelSelfCheck.Info) ?? 0;
        public bool AllPassed => Total > 0 && Passed == Total && NotRun == 0;

        public string Verdict =>
            Total == 0 ? "Aucun bâtiment d'essai n'a pu être contrôlé"
            : Passed == Total && NotRun == 0 ? "DanCI retrouve toutes les quantités attendues"
            : Passed == Total ? "Quantités retrouvées, mais un bâtiment d'essai n'a pas pu être fait"
            : (Total - Passed) + " quantité(s) différente(s) de l'attendu";
    }

    /// <summary>
    /// AUTO-CONTROLE DE LA MAQUETTE : des batiments d'essai aux dimensions connues (maison, petit immeuble,
    /// parking metallique) sont construits par DanCI dans un projet Revit vierge, metres par la VRAIE chaine
    /// d'extraction, puis compares aux quantites calculees a la main (formule ecrite dans le rapport).
    /// Le projet de l'utilisateur n'est jamais modifie.
    /// </summary>
    public static class ModelSelfCheck
    {
        public const string Ok = "Conforme";
        public const string Gap = "Écart";
        public const string Missing = "Non mesuré";
        public const string Check = "À vérifier";
        public const string Info = "Information";

        public const string Prefix = "DanCI essai — ";
        private static readonly CultureInfo Fr = CultureInfo.GetCultureInfo("fr-FR");

        /// <summary>Les trois batiments d'essai.</summary>
        public static IReadOnlyList<TestBuilding> Buildings()
        {
            // 1. Maison : murs beton sur semelles, une fenetre, une cloison en maconnerie avec une porte
            //    (deduite) et un petit jour (0,30 m², non deduit : regle des ouvertures), dalle de toiture.
            var house = new TestBuilding { Key = "maison", Name = "Maison", Purpose = "Murs en béton sur semelles filantes, cloison en maçonnerie avec une porte et un petit jour, dalle de toiture." };
            house.Levels.Add((Prefix + "Maison RDC", 0.0));
            house.Levels.Add((Prefix + "Maison toiture", 3.0));
            var hl = new TestWallLoop { Level = 0, Axis = new TestRect(0, 0, 10, 8), HeightM = 2.8, ThicknessM = 0.20, Concrete = true, Footings = true };
            hl.Openings.Add(new TestOpening { Side = 0, OffsetM = 3.0, WidthM = 1.2, HeightM = 1.0, SillM = 0.9 });
            house.Loops.Add(hl);
            var partition = new TestWall { Level = 0, X1 = 2, Y1 = 4, X2 = 8, Y2 = 4, HeightM = 2.8, ThicknessM = 0.10, Concrete = false };
            partition.Openings.Add(new TestOpening { OffsetM = 1.0, WidthM = 0.9, HeightM = 2.0, SillM = 0.0 });
            partition.Openings.Add(new TestOpening { OffsetM = 4.0, WidthM = 0.6, HeightM = 0.5, SillM = 1.2 });
            house.Walls.Add(partition);
            house.Slabs.Add(new TestSlab { Level = 1, Outline = new TestRect(-0.1, -0.1, 10.1, 8.1), ThicknessM = 0.20 });

            // 2. Petit immeuble R+2 : memes murs a chaque etage, dalles a chaque plancher ; controle niveau par niveau.
            var block = new TestBuilding { Key = "immeuble", Name = "Petit immeuble R+2", Purpose = "Trois étages identiques : murs en béton, cloison en maçonnerie et dalle à chaque plancher. Contrôle niveau par niveau." };
            for (int i = 0; i <= 3; i++) block.Levels.Add((Prefix + "Immeuble niveau " + i, 3.0 * i));
            for (int i = 0; i < 3; i++)
            {
                block.Loops.Add(new TestWallLoop { Level = i, Axis = new TestRect(0, 0, 20, 12), HeightM = 2.8, ThicknessM = 0.20, Concrete = true, Footings = i == 0 });
                block.Walls.Add(new TestWall { Level = i, X1 = 4, Y1 = 6, X2 = 16, Y2 = 6, HeightM = 2.8, ThicknessM = 0.10, Concrete = false });
                block.Slabs.Add(new TestSlab { Level = i + 1, Outline = new TestRect(-0.1, -0.1, 20.1, 12.1), ThicknessM = 0.20 });
            }

            // 3. Parking metallique : 6 poteaux et 7 poutres en acier (familles de la bibliotheque de Revit), dallage beton.
            var parking = new TestBuilding { Key = "parking", Name = "Parking métallique", Purpose = "Ossature en acier (6 poteaux, 7 poutres) sur un dallage en béton. Les profilés viennent de la bibliothèque de Revit." };
            parking.Levels.Add((Prefix + "Parking sol", 0.0));
            parking.Levels.Add((Prefix + "Parking haut", 3.5));
            parking.Slabs.Add(new TestSlab { Level = 0, Outline = new TestRect(-1, -1, 13, 6), ThicknessM = 0.15 });
            parking.Steel = new TestSteelFrame { BaseLevel = 0, TopLevel = 1, ColumnsX = 3, ColumnsY = 2, SpacingXM = 6, SpacingYM = 5 };
            return new[] { house, block, parking };
        }

        /// <summary>
        /// Quantites attendues, calculees a la main. footing : largeur et epaisseur REELLES des semelles
        /// relues dans Revit apres construction (null : semelles non construites, pas de controle).
        /// </summary>
        public static List<SelfCheckExpectation> Expectations(TestBuilding b, (double Width, double Thickness)? footing)
        {
            var list = new List<SelfCheckExpectation>();
            if (b == null) return list;
            string N(double v) => v.ToString("0.###", Fr);
            string LevelName(int i) => i >= 0 && i < b.Levels.Count ? b.Levels[i].Name : null;
            bool perLevel = b.Levels.Count > 2;

            foreach (IGrouping<int, int> lv in Enumerable.Range(0, b.Levels.Count).GroupBy(i => perLevel ? i : -1))
            {
                string level = lv.Key < 0 ? null : LevelName(lv.Key);
                string at = level == null ? string.Empty : " — " + level.Replace(Prefix, string.Empty);
                Func<int, bool> on = i => lv.Key < 0 || i == lv.Key;

                // Murs en beton : volume = longueur d'axe × epaisseur × hauteur − ouvertures × epaisseur.
                // Exact avec ou sans jonction des angles (les volumes des murs joints s'additionnent pareil).
                var cLoops = b.Loops.Where(l => l.Concrete && on(l.Level)).ToList();
                var cWalls = b.Walls.Where(w => w.Concrete && on(w.Level)).ToList();
                if (cLoops.Count + cWalls.Count > 0)
                {
                    double v = cLoops.Sum(l => l.Axis.Perimeter * l.ThicknessM * l.HeightM - l.Openings.Sum(o => o.Area) * l.ThicknessM)
                             + cWalls.Sum(w => w.Length * w.ThicknessM * w.HeightM - w.Openings.Sum(o => o.Area) * w.ThicknessM);
                    var parts = cLoops.Select(l => "périmètre " + N(l.Axis.Perimeter) + " m × ép. " + N(l.ThicknessM) + " × h " + N(l.HeightM) +
                                                   (l.Openings.Count > 0 ? " − ouverture(s) " + N(l.Openings.Sum(o => o.Area)) + " m² × " + N(l.ThicknessM) : string.Empty))
                        .Concat(cWalls.Select(w => N(w.Length) + " m × " + N(w.ThicknessM) + " × " + N(w.HeightM)));
                    list.Add(new SelfCheckExpectation { Building = b.Name, Subject = "Béton des murs" + at, Category = "OST_Walls", Kind = QuantityKinds.ConcreteVolume,
                        Level = level, Unit = "m³", Expected = v, TolerancePct = 0.5, Formula = string.Join(" + ", parts) });
                    list.Add(new SelfCheckExpectation { Building = b.Name, Subject = "Nombre de murs en béton" + at, Category = "OST_Walls", Kind = QuantityKinds.ConcreteVolume,
                        Level = level, Unit = "U", Expected = cLoops.Count * 4 + cWalls.Count, Measure = SelfCheckMeasure.ElementCount,
                        Formula = cLoops.Count + " boucle(s) de 4 murs" + (cWalls.Count > 0 ? " + " + cWalls.Count + " mur(s)" : string.Empty) });
                }

                // Maconnerie : surface moyenne des deux faces = longueur d'axe × hauteur, ouvertures > 0,5 m² deduites,
                // les petites (≤ 0,5 m²) non deduites (regle des ouvertures de DanCI, reglage par defaut).
                var mLoops = b.Loops.Where(l => !l.Concrete && on(l.Level)).ToList();
                var mWalls = b.Walls.Where(w => !w.Concrete && on(w.Level)).ToList();
                if (mLoops.Count + mWalls.Count > 0)
                {
                    double Deducted(IEnumerable<TestOpening> os) => os.Where(o => o.Area > DeductionThresholdM2 + 1e-9).Sum(o => o.Area);
                    double a = mLoops.Sum(l => l.Axis.Perimeter * l.HeightM - Deducted(l.Openings)) + mWalls.Sum(w => w.Length * w.HeightM - Deducted(w.Openings));
                    var all = mLoops.SelectMany(l => l.Openings).Concat(mWalls.SelectMany(w => w.Openings)).ToList();
                    string formula = string.Join(" + ", mLoops.Select(l => N(l.Axis.Perimeter) + " m × h " + N(l.HeightM)).Concat(mWalls.Select(w => N(w.Length) + " m × h " + N(w.HeightM))));
                    if (all.Count > 0)
                    {
                        formula += " − ouvertures de plus de 0,5 m² (" + N(Deducted(all)) + " m²)";
                        if (all.Any(o => o.Area <= DeductionThresholdM2 + 1e-9))
                            formula += " ; petites ouvertures gardées (" + N(all.Where(o => o.Area <= DeductionThresholdM2 + 1e-9).Sum(o => o.Area)) + " m²)";
                    }
                    list.Add(new SelfCheckExpectation { Building = b.Name, Subject = "Surface de maçonnerie" + at, Category = "OST_Walls", Kind = QuantityKinds.Masonry,
                        Level = level, Unit = "m²", Expected = a, TolerancePct = 1.0, Formula = formula });
                }

                // Dalles : surface × epaisseur.
                var slabs = b.Slabs.Where(s => on(s.Level)).ToList();
                if (slabs.Count > 0)
                    list.Add(new SelfCheckExpectation { Building = b.Name, Subject = "Béton des dalles" + at, Category = "OST_Floors", Kind = QuantityKinds.ConcreteVolume,
                        Level = level, Unit = "m³", Expected = slabs.Sum(s => s.Outline.Area * s.ThicknessM), TolerancePct = 0.5,
                        Formula = string.Join(" + ", slabs.Select(s => N(s.Outline.Width) + " × " + N(s.Outline.Depth) + " m × ép. " + N(s.ThicknessM))) });
            }

            // Semelles filantes : perimetre d'axe × largeur × epaisseur (exact, jointes ou non aux angles).
            var fLoops = b.Loops.Where(l => l.Footings).ToList();
            if (fLoops.Count > 0 && footing.HasValue && footing.Value.Width > 0 && footing.Value.Thickness > 0)
            {
                double w = footing.Value.Width, t = footing.Value.Thickness;
                list.Add(new SelfCheckExpectation { Building = b.Name, Subject = "Béton des semelles filantes", Category = "OST_StructuralFoundation", Kind = QuantityKinds.ConcreteVolume,
                    Unit = "m³", Expected = fLoops.Sum(l => l.Axis.Perimeter) * w * t, TolerancePct = 0.5,
                    Formula = "périmètre " + N(fLoops.Sum(l => l.Axis.Perimeter)) + " m × largeur " + N(w) + " × ép. " + N(t) });
            }
            return list;
        }

        /// <summary>Seuil de deduction des ouvertures impose aux batiments d'essai (reglage par defaut de DanCI).</summary>
        public const double DeductionThresholdM2 = 0.5;

        /// <summary>Attentes de l'ossature metallique : nombres poses et masse = volume calcule par Revit × 7 850 kg/m³.</summary>
        public static List<SelfCheckExpectation> SteelExpectations(TestBuilding b, int columns, int beams, double revitVolumeM3, string columnFamily, string beamFamily)
        {
            var list = new List<SelfCheckExpectation>();
            if (columns > 0)
                list.Add(new SelfCheckExpectation { Building = b.Name, Subject = "Nombre de poteaux en acier", Category = "OST_StructuralColumns", Kind = QuantityKinds.StructuralSteel,
                    Unit = "U", Expected = columns, Measure = SelfCheckMeasure.ElementCount, Formula = columns + " poteaux posés (" + columnFamily + ")" });
            if (beams > 0)
                list.Add(new SelfCheckExpectation { Building = b.Name, Subject = "Nombre de poutres en acier", Category = "OST_StructuralFraming", Kind = QuantityKinds.StructuralSteel,
                    Unit = "U", Expected = beams, Measure = SelfCheckMeasure.ElementCount, Formula = beams + " poutres posées (" + beamFamily + ")" });
            if (revitVolumeM3 > 0)
                list.Add(new SelfCheckExpectation { Building = b.Name, Subject = "Masse d'acier de l'ossature", Category = null, Kind = QuantityKinds.StructuralSteel,
                    Unit = "kg", Expected = revitVolumeM3 * 7850.0, TolerancePct = 5.0,
                    Formula = "volume des profilés calculé par Revit " + revitVolumeM3.ToString("0.0000", Fr) + " m³ × 7 850 kg/m³ (tolérance 5 % : congés et coupes des profilés)" });
            return list;
        }

        /// <summary>Compare les attentes aux quantites mesurees par DanCI (modele hote, elements non exclus).</summary>
        public static List<SelfCheckLine> Compare(IEnumerable<SelfCheckExpectation> expectations, IEnumerable<ElementQuantity> quantities)
        {
            var q = (quantities ?? Enumerable.Empty<ElementQuantity>()).Where(x => string.IsNullOrEmpty(x.SourceDocument) && !x.ExcludedByUser).ToList();
            var lines = new List<SelfCheckLine>();
            foreach (SelfCheckExpectation e in expectations ?? Enumerable.Empty<SelfCheckExpectation>())
            {
                var match = q.Where(x => x.Kind == e.Kind && (e.Category == null || x.Category == e.Category) &&
                                         (e.Level == null || string.Equals(x.Level, e.Level, StringComparison.Ordinal))).ToList();
                var line = new SelfCheckLine { Expectation = e };
                if (match.Count == 0)
                {
                    line.Measured = null;
                    line.Status = Missing;
                    line.Comment = "DanCI n'a trouvé aucune quantité de ce type : l'ouvrage n'est pas reconnu ou pas rattaché à ce niveau.";
                }
                else
                {
                    double m = e.Measure == SelfCheckMeasure.ElementCount ? match.Select(x => x.ElementId).Distinct().Count() : match.Sum(x => x.Value);
                    line.Measured = m;
                    double tol = Math.Max(Math.Abs(e.Expected) * e.TolerancePct / 100.0, e.Measure == SelfCheckMeasure.ElementCount ? 0.0 : 0.0005);
                    bool ok = Math.Abs(m - e.Expected) <= tol + 1e-9;
                    line.Status = ok ? Ok : Gap;
                    line.Comment = ok ? "Retrouvé." : m > e.Expected
                        ? "DanCI compte plus que prévu : double compte possible (jonctions, doublons)."
                        : "DanCI compte moins que prévu : élément ou partie d'élément non relevé.";
                }
                lines.Add(line);
            }
            return lines;
        }

        /// <summary>Resume texte (boite de dialogue de Revit, journal).</summary>
        public static string Summary(SelfCheckReport r)
        {
            var sb = new StringBuilder();
            sb.AppendLine(r.Verdict + " (" + r.Passed + " / " + r.Total + ").");
            foreach (SelfCheckBuildingResult b in r.Buildings)
            {
                sb.AppendLine();
                if (b.NotRun != null) { sb.AppendLine("— " + b.Name + " : non fait. " + b.NotRun); continue; }
                sb.AppendLine("— " + b.Name + " : " + b.Passed + " / " + b.Lines.Count + " conforme(s)");
                foreach (SelfCheckLine l in b.Lines.Where(x => !x.Passed))
                    sb.AppendLine("   ✘ " + l.Expectation.Subject + " : attendu " + Num(l.Expectation.Expected, l.Expectation.Unit) +
                                  ", mesuré " + (l.Measured.HasValue ? Num(l.Measured.Value, l.Expectation.Unit) : "rien"));
            }
            if (r.Project != null)
            {
                sb.AppendLine();
                sb.AppendLine("Projet ouvert « " + r.ProjectName + " » : " + (r.ProjectWarnings == 0 ? "rien à signaler" : r.ProjectWarnings + " point(s) à regarder"));
            }
            return sb.ToString().TrimEnd();
        }

        public static string Num(double v, string unit)
        {
            string fmt = unit == "U" ? "0" : unit == "kg" ? "N0" : "N3";
            return v.ToString(fmt, Fr) + " " + unit;
        }
    }
}

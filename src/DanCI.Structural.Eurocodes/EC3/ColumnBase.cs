using System;
using System.Collections.Generic;
using System.Linq;
using DanCI.Structural.Core.Results;
using DanCI.Structural.Core.Steel;
using DanCI.Structural.Eurocodes.NationalAnnex;

namespace DanCI.Structural.Eurocodes.EC3
{
    /// <summary>Classe de qualite des tiges d'ancrage, EN 1993-1-8 tableau 3.1.</summary>
    public enum AnchorBoltGrade
    {
        Grade4_6,
        Grade5_6,
        Grade8_8
    }

    /// <summary>Disposition des tiges d'ancrage par rapport au profile.</summary>
    public enum AnchorLayout
    {
        /// <summary>Tiges entre les semelles, de part et d'autre de l'ame : pied articule.</summary>
        InsideFlanges,

        /// <summary>Une rangee de tiges a l'exterieur de chaque semelle : pied encastre.</summary>
        OutsideFlanges
    }

    /// <summary>
    /// Geometrie d'un pied de poteau en I sur platine (mm). Repere de la platine : x selon la
    /// hauteur du profile (plan du portique), y selon la largeur des semelles, origine au
    /// centre du profile. Les tiges sont symetriques par rapport aux deux axes.
    /// </summary>
    public sealed class ColumnBaseGeometry
    {
        public SteelSection Column { get; set; }
        public SteelGrade Grade { get; set; } = SteelGrade.S235;

        /// <summary>Longueur de la platine selon x (hauteur du profile).</summary>
        public double PlateLengthMm { get; set; }

        /// <summary>Largeur de la platine selon y (largeur des semelles).</summary>
        public double PlateWidthMm { get; set; }

        public double PlateThicknessMm { get; set; }

        public AnchorLayout Layout { get; set; } = AnchorLayout.InsideFlanges;

        /// <summary>
        /// Nombre de rangees de deux tiges. Entre les semelles : 1 (deux tiges) ou 2 (quatre
        /// tiges). A l'exterieur : rangees par cote, en pratique 1 (quatre tiges en tout).
        /// </summary>
        public int RowsPerSide { get; set; } = 1;

        public double AnchorDiameterMm { get; set; } = 20;
        public AnchorBoltGrade AnchorGrade { get; set; } = AnchorBoltGrade.Grade4_6;

        /// <summary>Entraxe selon y des deux tiges d'une rangee.</summary>
        public double AnchorGaugeMm { get; set; }

        /// <summary>Entre les semelles, 2 rangees : entraxe selon x des rangees.</summary>
        public double AnchorPitchMm { get; set; }

        /// <summary>A l'exterieur : distance de la face exterieure de la semelle a l'axe des tiges.</summary>
        public double AnchorOffsetMm { get; set; }

        /// <summary>Gorge des cordons d'angle profile-platine.</summary>
        public double WeldThroatMm { get; set; } = 5;

        public double ConcreteFckMPa { get; set; } = 25;
        public double GroutThicknessMm { get; set; } = 30;

        /// <summary>Dimensions de la fondation ; 0 = inconnues (pas de diffusion, prudent).</summary>
        public double FoundationLengthMm { get; set; }
        public double FoundationWidthMm { get; set; }
        public double FoundationDepthMm { get; set; }

        /// <summary>Longueur de scellement des tiges ; 0 = calculee.</summary>
        public double AnchorEmbedmentMm { get; set; }

        public int AnchorCount => 2 * RowsPerSide * (Layout == AnchorLayout.OutsideFlanges ? 2 : 1);

        /// <summary>Positions (x, y) des tiges.</summary>
        public IEnumerable<(double x, double y)> AnchorPositions()
        {
            foreach (double x in RowPositionsX())
            {
                yield return (x, -AnchorGaugeMm / 2);
                yield return (x, AnchorGaugeMm / 2);
            }
        }

        public IEnumerable<double> RowPositionsX()
        {
            if (Layout == AnchorLayout.InsideFlanges)
            {
                if (RowsPerSide <= 1) { yield return 0; }
                else { yield return -AnchorPitchMm / 2; yield return AnchorPitchMm / 2; }
            }
            else
            {
                double x = Column.HeightMm / 2 + AnchorOffsetMm;
                yield return -x;
                yield return x;
            }
        }

        public double PlateMassKg => PlateLengthMm * PlateWidthMm * PlateThicknessMm * 1e-9 * StructuralSteel.DensityKgPerM3;

        public string Description =>
            string.Format("Platine {0:0} x {1:0} x {2:0} mm, {3} tiges M{4:0} classe {5}, cordons a = {6:0} mm",
                          PlateLengthMm, PlateWidthMm, PlateThicknessMm, AnchorCount, AnchorDiameterMm,
                          ColumnBaseDesign.GradeLabel(AnchorGrade), WeldThroatMm);

        public ColumnBaseGeometry Clone() => (ColumnBaseGeometry)MemberwiseClone();

        /// <summary>Incoherences geometriques bloquantes (liste vide si la geometrie est exploitable).</summary>
        public List<string> Validate()
        {
            var errors = new List<string>();
            if (Column == null) { errors.Add("Profile du poteau manquant."); return errors; }
            if (PlateThicknessMm <= 0 || PlateThicknessMm > 80) errors.Add("Epaisseur de platine hors de ]0 ; 80] mm.");
            if (PlateLengthMm < Column.HeightMm) errors.Add("La platine est plus courte que le profile.");
            if (PlateWidthMm < Column.WidthMm) errors.Add("La platine est plus etroite que le profile.");
            if (!ColumnBaseDesign.TensileStressAreas.ContainsKey((int)AnchorDiameterMm))
                errors.Add("Diametre de tige non tabule : M" + AnchorDiameterMm);
            if (RowsPerSide < 1 || RowsPerSide > 2) errors.Add("1 ou 2 rangees de tiges.");
            if (WeldThroatMm < 3) errors.Add("Gorge de soudure inferieure a 3 mm (EN 1993-1-8 4.5.2(2)).");
            if (AnchorGaugeMm <= Column.WebThicknessMm + AnchorDiameterMm)
                errors.Add("Entraxe des tiges trop faible : elles coupent l'ame.");
            foreach (var (x, y) in AnchorPositions())
            {
                if (Math.Abs(x) > PlateLengthMm / 2 - AnchorDiameterMm || Math.Abs(y) > PlateWidthMm / 2 - AnchorDiameterMm)
                    errors.Add("Une tige sort de la platine.");
            }
            if (Layout == AnchorLayout.InsideFlanges && RowsPerSide == 2 &&
                AnchorPitchMm / 2 > Column.HeightMm / 2 - Column.FlangeThicknessMm - AnchorDiameterMm)
                errors.Add("Les tiges touchent les semelles : entraxe des rangees trop grand.");
            return errors.Distinct().ToList();
        }
    }

    /// <summary>Sollicitation du pied de poteau sur sa fondation (kN, kN.m).</summary>
    public sealed class ColumnBaseAction
    {
        public string Combination { get; set; }

        /// <summary>Effort normal, positif en compression, negatif en soulevement.</summary>
        public double CompressionKN { get; set; }

        /// <summary>Effort tranchant horizontal dans le plan du portique.</summary>
        public double ShearKN { get; set; }

        /// <summary>Moment dans le plan du portique (pied encastre).</summary>
        public double MomentKNm { get; set; }
    }

    /// <summary>Resultat du calcul d'un pied de poteau.</summary>
    public sealed class ColumnBaseResult
    {
        public ColumnBaseGeometry Geometry { get; set; }
        public List<CheckResult> Checks { get; } = new List<CheckResult>();
        public List<string> Notes { get; } = new List<string>();

        /// <summary>Resistance de calcul du materiau de scellement f_jd (MPa), 6.2.5(7).</summary>
        public double FjdMPa { get; set; }

        /// <summary>Largeur d'appui additionnelle c (mm), 6.2.5(4).</summary>
        public double BearingWidthCMm { get; set; }

        public double EffectiveAreaMm2 { get; set; }

        /// <summary>Resistance a la compression centree N_j,Rd (kN).</summary>
        public double CompressionResistanceKN { get; set; }

        /// <summary>Resistance d'une tige en traction F_t,Rd (kN).</summary>
        public double AnchorTensionResistanceKN { get; set; }

        /// <summary>Resistance en traction de l'ensemble des troncons en T tendus (kN), pour le soulevement.</summary>
        public double UpliftResistanceKN { get; set; }

        /// <summary>Resistance au glissement sans frottement, n F_vb,Rd (kN).</summary>
        public double AnchorShearResistanceKN { get; set; }

        /// <summary>Longueur de scellement retenue (mm).</summary>
        public double AnchorEmbedmentMm { get; set; }

        public bool IsValid => Checks.All(c => c.Status != CheckStatus.Fail);

        public double MaxUtilization => Checks.Where(c => c.Status != CheckStatus.NotApplicable && !double.IsNaN(c.Utilization))
                                              .Select(c => c.Utilization).DefaultIfEmpty(0).Max();
    }

    /// <summary>
    /// Pied de poteau en I sur platine et tiges d'ancrage, EN 1993-1-8:2005 (NF EN 1993-1-8/NA :
    /// gamma_M0 = 1,00, gamma_M2 = 1,25), methode des composantes :
    /// <list type="bullet">
    /// <item>beton et scellement en compression, 6.2.5 et 6.2.6.9 ; f_jd avec beta_j = 2/3 ;</item>
    /// <item>platine en flexion et tiges en traction par troncons en T, 6.2.4 et 6.2.6.11-12 ;</item>
    /// <item>combinaison N + M par le modele a deux forces du tableau 6.7 ;</item>
    /// <item>effort tranchant par frottement et tiges, 6.2.2(6) a (8) ;</item>
    /// <item>cordons d'angle par la methode simplifiee, 4.5.3.3 ;</item>
    /// <item>scellement des tiges selon l'EN 1992-1-1 8.4 (tiges filetees assimilees a des barres HA).</item>
    /// </list>
    /// Efforts internes en N et mm.
    /// </summary>
    public static class ColumnBaseDesign
    {
        public const string Code = "EN 1993-1-8:2005";

        /// <summary>Sections resistantes A_s des tiges filetees (mm2), EN ISO 898-1.</summary>
        public static readonly IReadOnlyDictionary<int, double> TensileStressAreas = new Dictionary<int, double>
        {
            { 12, 84.3 }, { 16, 157 }, { 20, 245 }, { 22, 303 }, { 24, 353 }, { 27, 459 },
            { 30, 561 }, { 33, 694 }, { 36, 817 }, { 39, 976 }, { 42, 1120 }
        };

        /// <summary>beta_j pour un scellement d'epaisseur au plus 0,2 fois la plus petite dimension de la platine, 6.2.5(7).</summary>
        public const double BetaJ = 2.0 / 3.0;

        /// <summary>Coefficient de frottement platine-mortier de calage ciment-sable, 6.2.2(6).</summary>
        public const double FrictionCoefficient = 0.2;

        public static string GradeLabel(AnchorBoltGrade g) =>
            g == AnchorBoltGrade.Grade4_6 ? "4.6" : g == AnchorBoltGrade.Grade5_6 ? "5.6" : "8.8";

        /// <summary>(f_yb, f_ub) en MPa, EN 1993-1-8 tableau 3.1.</summary>
        public static (double fyb, double fub) BoltStrengths(AnchorBoltGrade g)
        {
            switch (g)
            {
                case AnchorBoltGrade.Grade4_6: return (240, 400);
                case AnchorBoltGrade.Grade5_6: return (300, 500);
                default: return (640, 800);
            }
        }

        /// <summary>beta_w de la methode simplifiee des soudures, tableau 4.1.</summary>
        public static double BetaW(SteelGrade g) => g == SteelGrade.S235 ? 0.8 : g == SteelGrade.S275 ? 0.85 : 0.9;

        /// <summary>Diametre de trou : jeu normal 2 mm jusqu'a M24, 3 mm au-dela (EN 1090-2).</summary>
        public static double HoleDiameter(double d) => d + (d <= 24 ? 2 : 3);

        /// <summary>
        /// Resistance de calcul du materiau de scellement f_jd = beta_j alpha f_cd (MPa), 6.2.5(7)
        /// avec F_Rdu de l'EN 1992-1-1 6.7 : alpha = sqrt(A_c1 / A_c0) &lt;= 3.
        /// </summary>
        public static double BearingStrength(ColumnBaseGeometry g, INationalAnnex concreteAnnex, out double alpha)
        {
            double fcd = concreteAnnex.AlphaCc * g.ConcreteFckMPa / concreteAnnex.GammaC;
            double a = g.PlateLengthMm, b = g.PlateWidthMm;
            alpha = 1.0;
            if (g.FoundationLengthMm > 0 && g.FoundationWidthMm > 0 && g.FoundationDepthMm > 0)
            {
                double a1 = Math.Max(a, Math.Min(Math.Min(3 * a, g.FoundationLengthMm), a + g.FoundationDepthMm));
                double b1 = Math.Max(b, Math.Min(Math.Min(3 * b, g.FoundationWidthMm), b + g.FoundationDepthMm));
                alpha = Math.Min(3.0, Math.Sqrt(a1 * b1 / (a * b)));
            }
            return BetaJ * alpha * fcd;
        }

        private static double Clip(double lo, double hi, double limit) =>
            Math.Max(0, Math.Min(hi, limit) - Math.Max(lo, -limit));

        /// <summary>Aire comprimee efficace sous le profile en I, figure 6.4 et 6.2.5(4) (mm2).</summary>
        public static double EffectiveArea(ColumnBaseGeometry g, double c)
        {
            var s = g.Column;
            double h2 = s.HeightMm / 2, tf = s.FlangeThicknessMm, b = s.WidthMm, tw = s.WebThicknessMm;
            double lx = g.PlateLengthMm / 2, ly = g.PlateWidthMm / 2;
            double flangeY = Clip(-b / 2 - c, b / 2 + c, ly);
            if (s.HeightMm - 2 * tf - 2 * c <= 0)
                return Clip(-h2 - c, h2 + c, lx) * flangeY;
            double flange = (Math.Min(h2 + c, lx) - (h2 - tf - c)) * flangeY;
            double web = (2 * (h2 - tf - c)) * Clip(-tw / 2 - c, tw / 2 + c, ly);
            return 2 * flange + web;
        }

        /// <summary>Aire du troncon en T comprime sous une semelle, pour le moment (mm2).</summary>
        public static double FlangeCompressionArea(ColumnBaseGeometry g, double c)
        {
            var s = g.Column;
            double h2 = s.HeightMm / 2, tf = s.FlangeThicknessMm;
            double outer = Math.Min(h2 + c, g.PlateLengthMm / 2);
            double inner = Math.Max(0, h2 - tf - c);
            return (outer - inner) * Clip(-s.WidthMm / 2 - c, s.WidthMm / 2 + c, g.PlateWidthMm / 2);
        }

        /// <summary>Troncon en T tendu de la platine et de ses tiges (une rangee ou un groupe).</summary>
        public sealed class TStub
        {
            public double M { get; set; }
            public double N { get; set; }
            public double Leff1 { get; set; }
            public double Leff2 { get; set; }
            public int Bolts { get; set; }
            public double LbMm { get; set; }
            public double LbStarMm { get; set; }
            public bool Prying => LbMm <= LbStarMm;
            public double Mode1 { get; set; }
            public double Mode2 { get; set; }
            public double Mode3 { get; set; }
            public double Resistance => Math.Min(Math.Min(Mode1, Mode2), Mode3);
        }

        /// <summary>
        /// Troncon en T des tiges d'UN cote (exterieur) ou de l'ensemble des tiges (entre les
        /// semelles), tableaux 6.2, 6.4 et 6.6. Sans effet de levier si L_b &gt; L_b*, 6.2.6.11.
        /// </summary>
        public static TStub TensionTStub(ColumnBaseGeometry g, Ec3Parameters p)
        {
            var s = g.Column;
            double d = g.AnchorDiameterMm, tp = g.PlateThicknessMm;
            double fy = new StructuralSteel(g.Grade).YieldStrength(tp);
            double weld = 0.8 * g.WeldThroatMm * Math.Sqrt(2);
            double edgeY = g.PlateWidthMm / 2 - g.AnchorGaugeMm / 2;
            double m, n, l1, l2;
            int rows;
            if (g.Layout == AnchorLayout.InsideFlanges)
            {
                // Rangee de deux tiges de part et d'autre de l'ame : l'ame est l'ame du troncon.
                m = Math.Max(1, g.AnchorGaugeMm / 2 - s.WebThicknessMm / 2 - weld);
                double e = edgeY;
                double cp = 2 * Math.PI * m, nc = 4 * m + 1.25 * e;
                rows = g.RowsPerSide;
                if (rows == 1) { l1 = Math.Min(cp, nc); l2 = nc; }
                else
                {
                    double pitch = g.AnchorPitchMm;
                    double cpG = Math.Min(2 * cp, 2 * (Math.PI * m + pitch));
                    double ncG = Math.Min(2 * nc, 2 * (2 * m + 0.625 * e + 0.5 * pitch));
                    l1 = Math.Min(cpG, ncG); l2 = ncG;
                }
                n = Math.Min(e, 1.25 * m);
            }
            else
            {
                // Rangee en debord de la semelle tendue, tableau 6.6.
                double mx = Math.Max(1, g.AnchorOffsetMm - weld);
                double ex = g.PlateLengthMm / 2 - (s.HeightMm / 2 + g.AnchorOffsetMm);
                double w = g.AnchorGaugeMm, e = edgeY, bp = g.PlateWidthMm;
                double cp = Math.Min(2 * Math.PI * mx, Math.Min(Math.PI * mx + w, Math.PI * mx + 2 * e));
                double nc = new[] { 4 * mx + 1.25 * ex, e + 2 * mx + 0.625 * ex, 0.5 * bp, 0.5 * w + 2 * mx + 0.625 * ex }.Min();
                rows = 1;
                m = mx; l1 = Math.Min(cp, nc); l2 = nc;
                n = Math.Min(ex, 1.25 * mx);
            }
            int bolts = 2 * rows;
            double As = TensileStressAreas[(int)d];
            double ft = AnchorTension(g, p);
            double mpl1 = 0.25 * l1 * tp * tp * fy / p.GammaM0;
            double mpl2 = 0.25 * l2 * tp * tp * fy / p.GammaM0;
            double lb = 8 * d + g.GroutThicknessMm + tp + 0.2 * d + 0.4 * d;
            double lbStar = 8.8 * Math.Pow(m, 3) * As * rows / (l1 * Math.Pow(tp, 3));
            var t = new TStub { M = m, N = n, Leff1 = l1, Leff2 = l2, Bolts = bolts, LbMm = lb, LbStarMm = lbStar, Mode3 = bolts * ft };
            if (lb > lbStar)
            {
                t.Mode1 = t.Mode2 = 2 * mpl1 / m;
            }
            else
            {
                t.Mode1 = 4 * mpl1 / m;
                t.Mode2 = (2 * mpl2 + n * bolts * ft) / (m + n);
            }
            return t;
        }

        /// <summary>F_t,Rd = k2 f_ub A_s / gamma_M2, k2 = 0,9, tableau 3.4 (N).</summary>
        public static double AnchorTension(ColumnBaseGeometry g, Ec3Parameters p)
        {
            double As = TensileStressAreas[(int)g.AnchorDiameterMm];
            return 0.9 * BoltStrengths(g.AnchorGrade).fub * As / p.GammaM2;
        }

        /// <summary>F_vb,Rd = min(F_1,vb,Rd ; F_2,vb,Rd), 6.2.2(7) (N, par tige).</summary>
        public static double AnchorShear(ColumnBaseGeometry g, Ec3Parameters p, out double bearing, out double shear)
        {
            var (fyb, fub) = BoltStrengths(g.AnchorGrade);
            double d = g.AnchorDiameterMm, d0 = HoleDiameter(d), tp = g.PlateThicknessMm;
            double As = TensileStressAreas[(int)d];
            double fu = new StructuralSteel(g.Grade).UltimateStrength(tp);
            double xMax = g.RowPositionsX().Select(Math.Abs).Max();
            double e1 = g.PlateLengthMm / 2 - xMax;
            double e2 = g.PlateWidthMm / 2 - g.AnchorGaugeMm / 2;
            double alphaB = Math.Min(Math.Min(e1 / (3 * d0), fub / fu), 1.0);
            double k1 = Math.Min(2.8 * e2 / d0 - 1.7, 2.5);
            bearing = Math.Max(0, k1 * alphaB * fu * d * tp / p.GammaM2);
            double alphaBc = 0.44 - 0.0003 * fyb;
            shear = alphaBc * fub * As / p.GammaM2;
            return Math.Min(bearing, shear);
        }

        private static CheckResult New(string clause, string equation, string description, string combo) =>
            new CheckResult { Code = Code, Clause = clause, Equation = equation, Description = description, GoverningCombination = combo };

        private static void Keep(Dictionary<string, CheckResult> worst, CheckResult c)
        {
            string key = c.Clause + "|" + c.Description;
            if (!worst.TryGetValue(key, out var old) || c.Utilization > old.Utilization || double.IsNaN(old.Utilization))
                worst[key] = c;
        }

        /// <summary>Verifie le pied de poteau sous chaque action et garde la plus defavorable par verification.</summary>
        public static ColumnBaseResult Check(ColumnBaseGeometry geometry, IEnumerable<ColumnBaseAction> actions,
                                             Ec3Parameters p = null, INationalAnnex concreteAnnex = null)
        {
            p = p ?? Ec3Parameters.France;
            concreteAnnex = concreteAnnex ?? new FranceAnnex();
            var g = geometry.Clone();
            var r = new ColumnBaseResult { Geometry = g };
            var errors = g.Validate();
            if (errors.Count > 0)
            {
                foreach (string e in errors)
                {
                    r.Checks.Add(new CheckResult
                    {
                        Code = Code, Clause = "-", Description = "Geometrie du pied de poteau : " + e,
                        Status = CheckStatus.Fail, Utilization = double.NaN
                    });
                }
                return r;
            }

            var s = g.Column;
            var steel = new StructuralSteel(g.Grade);
            double tp = g.PlateThicknessMm;
            double fyPlate = steel.YieldStrength(tp);
            double fjd = BearingStrength(g, concreteAnnex, out double alpha);
            double c = tp * Math.Sqrt(fyPlate / (3 * fjd * p.GammaM0));
            double aeff = EffectiveArea(g, c);
            double ncRd = fjd * aeff;

            // Compression sous une semelle : beton (troncon en T) et semelle du poteau, 6.2.6.7.
            double fyCol = steel.YieldStrength(s.FlangeThicknessMm);
            var cls = SectionClassification.Classify(s, fyCol, 0, 1).Section;
            double fcFlange = CrossSectionResistance.BendingY(s, cls, fyCol, p) / (s.HeightMm - s.FlangeThicknessMm);
            double fcSide = Math.Min(fjd * FlangeCompressionArea(g, c), fcFlange);

            var tstub = TensionTStub(g, p);
            double ftRd = AnchorTension(g, p);
            double fvb = AnchorShear(g, p, out double bearing, out double boltShear);
            double ftAll, ftSide, zT;
            if (g.Layout == AnchorLayout.InsideFlanges)
            {
                // Traction transmise par l'ame du poteau, 6.2.6.8.
                double webTension = tstub.Leff2 * s.WebThicknessMm * fyCol / p.GammaM0;
                ftAll = Math.Min(tstub.Resistance, webTension);
                ftSide = ftAll / 2;
                zT = g.RowsPerSide == 1 ? 0 : g.AnchorPitchMm / 2;
            }
            else
            {
                ftSide = tstub.Resistance;
                ftAll = 2 * ftSide;
                zT = s.HeightMm / 2 + g.AnchorOffsetMm;
            }
            double zC = (s.HeightMm - s.FlangeThicknessMm) / 2;

            r.FjdMPa = fjd;
            r.BearingWidthCMm = c;
            r.EffectiveAreaMm2 = aeff;
            r.CompressionResistanceKN = ncRd / 1e3;
            r.AnchorTensionResistanceKN = ftRd / 1e3;
            r.UpliftResistanceKN = ftAll / 1e3;
            r.AnchorShearResistanceKN = g.AnchorCount * fvb / 1e3;

            double fu = steel.UltimateStrength(s.FlangeThicknessMm);
            double fvwd = fu / Math.Sqrt(3) / (BetaW(g.Grade) * p.GammaM2);
            double fwRd = fvwd * g.WeldThroatMm;
            double lWeb = 2 * (s.HeightMm - 2 * s.FlangeThicknessMm - 2 * s.RootRadiusMm);
            double lFlange = 2 * s.WidthMm - s.WebThicknessMm - 2 * s.RootRadiusMm;

            var worst = new Dictionary<string, CheckResult>();
            double maxBoltTension = 0;
            string maxBoltCombo = null;
            var list = actions.ToList();
            foreach (var a in list)
            {
                double nc = a.CompressionKN * 1e3;
                double v = Math.Abs(a.ShearKN) * 1e3;
                double mm = Math.Abs(a.MomentKNm) * 1e6;
                double nt = -nc; // traction positive

                // 1. Compression centree.
                if (nc > 0)
                {
                    Keep(worst, New("6.2.8.2 / 6.2.5", "N_Ed <= N_j,Rd = f_jd A_eff", "Compression du beton sous la platine", a.Combination)
                        .WithInput("f_jd", Quantity.Stress(fjd)).WithInput("c", Quantity.Length(c)).WithInput("A_eff", Quantity.Area(aeff))
                        .Verify(Quantity.Force(nc / 1e3), Quantity.Force(ncRd / 1e3)));
                }

                // 2. Effort normal et moment : modele a deux forces, tableau 6.7.
                double fl, fr;
                double boltForceSide = 0;
                if (mm < 1e-6 && nt > 0)
                {
                    Keep(worst, New("6.2.6.11-12", "N_t,Ed <= min(F_T,Rd ; F_t,wc,Rd)", "Soulevement : platine en flexion et tiges tendues", a.Combination)
                        .WithInput("F_t,Rd par tige", Quantity.Force(ftRd / 1e3))
                        .WithInput("L_b", Quantity.Length(tstub.LbMm)).WithInput("L_b*", Quantity.Length(tstub.LbStarMm))
                        .Verify(Quantity.Force(nt / 1e3), Quantity.Force(ftAll / 1e3)));
                    boltForceSide = nt / 2;
                }
                else if (mm >= 1e-6)
                {
                    if (g.Layout == AnchorLayout.InsideFlanges && g.RowsPerSide == 1)
                    {
                        var hinge = New("6.2.8.3", "M_Ed = 0", "Pied articule : aucun moment ne doit lui etre transmis", a.Combination);
                        hinge.Verify(Quantity.Moment(mm / 1e6), Quantity.Moment(0));
                        Keep(worst, hinge);
                    }
                    else
                    {
                        Forces(nt, mm, zT, zC, out fl, out fr, out bool leftTension, out bool rightTension);
                        double uL = leftTension ? fl / ftSide : -fl / fcSide;
                        double uR = rightTension ? fr / ftSide : -fr / fcSide;
                        double u = Math.Max(uL, uR);
                        double mjRd = u > 0 ? mm / u : double.PositiveInfinity;
                        var chk = New("6.2.8.3, tab. 6.7", "M_Ed <= M_j,Rd (excentricite e = M/N constante)",
                                      "Flexion composee du pied de poteau", a.Combination)
                            .WithInput("F_T,Rd d'un cote", Quantity.Force(ftSide / 1e3))
                            .WithInput("F_C,Rd d'un cote", Quantity.Force(fcSide / 1e3))
                            .WithInput("z_T", Quantity.Length(zT)).WithInput("z_C", Quantity.Length(zC))
                            .Verify(Quantity.Moment(mm / 1e6), Quantity.Moment(mjRd / 1e6));
                        chk.Comment = "N_Ed = " + (a.CompressionKN).ToString("F1") + " kN (compression +)";
                        Keep(worst, chk);
                        boltForceSide = Math.Max(leftTension ? fl : 0, rightTension ? fr : 0);
                    }
                }

                if (boltForceSide > 0)
                {
                    int boltsSide = g.Layout == AnchorLayout.InsideFlanges ? g.AnchorCount / 2 : g.AnchorCount / 2;
                    double perBolt = boltForceSide / Math.Max(1, boltsSide);
                    if (perBolt > maxBoltTension) { maxBoltTension = perBolt; maxBoltCombo = a.Combination; }
                }

                // 3. Effort tranchant : frottement + tiges, 6.2.2(6)-(8).
                double ff = nc > 0 ? FrictionCoefficient * nc : 0;
                double fvRd = ff + g.AnchorCount * fvb;
                Keep(worst, New("6.2.2(8)", "V_Ed <= F_v,Rd = C_f,d N_c,Ed + n F_vb,Rd", "Glissement du pied de poteau", a.Combination)
                    .WithInput("F_f,Rd", Quantity.Force(ff / 1e3))
                    .WithInput("F_1,vb,Rd (pression diametrale)", Quantity.Force(bearing / 1e3))
                    .WithInput("F_2,vb,Rd (cisaillement)", Quantity.Force(boltShear / 1e3))
                    .Verify(Quantity.Force(v / 1e3), Quantity.Force(fvRd / 1e3)));

                // 4. Cordons d'angle profile-platine, methode simplifiee 4.5.3.3.
                double webAxial = nt > 0 ? nt * (s.WebHeightMm * s.WebThicknessMm / s.AreaMm2) : 0;
                double fwWeb = Math.Sqrt(Math.Pow(v / lWeb, 2) + Math.Pow(webAxial / lWeb, 2));
                Keep(worst, New("4.5.3.3", "F_w,Ed <= F_w,Rd = f_vw,d a", "Cordons de l'ame (effort tranchant et soulevement)", a.Combination)
                    .WithInput("a", Quantity.Length(g.WeldThroatMm)).WithInput("f_vw,d", Quantity.Stress(fvwd))
                    .Verify(new Quantity(fwWeb, "N/mm", 0), new Quantity(fwRd, "N/mm", 0)));
                double flangeForce = mm / (s.HeightMm - s.FlangeThicknessMm)
                                     + nt * (s.WidthMm * s.FlangeThicknessMm / s.AreaMm2);
                if (flangeForce > 0)
                {
                    Keep(worst, New("4.5.3.3", "F_w,Ed <= F_w,Rd = f_vw,d a", "Cordons de la semelle tendue", a.Combination)
                        .WithInput("a", Quantity.Length(g.WeldThroatMm))
                        .Verify(new Quantity(flangeForce / lFlange, "N/mm", 0), new Quantity(fwRd, "N/mm", 0)));
                }
            }

            r.Checks.AddRange(worst.Values);

            // 5. Scellement des tiges, EN 1992-1-1 8.4.
            double d = g.AnchorDiameterMm;
            double As = TensileStressAreas[(int)d];
            double fctd = concreteAnnex.AlphaCt * 0.7 * 0.30 * Math.Pow(g.ConcreteFckMPa, 2.0 / 3.0) / concreteAnnex.GammaC;
            double eta2 = d <= 32 ? 1.0 : (132 - d) / 100.0;
            double fbd = 2.25 * 1.0 * eta2 * fctd;
            double sigma = Math.Max(maxBoltTension / As, 0);
            double lbRqd = d / 4 * sigma / fbd;
            double lbMin = Math.Max(Math.Max(0.3 * lbRqd, 10 * d), 100);
            double lbd = Math.Max(lbRqd, lbMin);
            double embed = g.AnchorEmbedmentMm > 0 ? g.AnchorEmbedmentMm : Math.Max(Math.Ceiling(lbd / 50) * 50, 20 * d);
            r.AnchorEmbedmentMm = embed;
            var anchorage = new CheckResult
            {
                Code = "EN 1992-1-1:2004", Clause = "8.4.3 / 8.4.4", Equation = "l_bd = max(l_b,rqd ; l_b,min), l_b,rqd = (d/4) sigma_sd / f_bd",
                Description = "Scellement des tiges dans le beton", GoverningCombination = maxBoltCombo,
                Comment = "Tiges filetees assimilees a des barres a haute adherence ; le cone de beton " +
                          "(EN 1992-4) n'est pas verifie."
            }
            .WithInput("f_bd", Quantity.Stress(fbd)).WithInput("sigma_sd", Quantity.Stress(sigma));
            r.Checks.Add(anchorage.Verify(Quantity.Length(lbd), Quantity.Length(embed)));

            // 6. Dispositions constructives, tableau 3.3.
            double d0 = HoleDiameter(d);
            double xMax = g.RowPositionsX().Select(Math.Abs).Max();
            double e1 = g.PlateLengthMm / 2 - xMax, e2 = g.PlateWidthMm / 2 - g.AnchorGaugeMm / 2;
            double edge = Math.Min(e1, e2);
            var spacing = New("3.5, tab. 3.3", "e_1, e_2 >= 1,2 d_0", "Pinces des tiges dans la platine", null)
                .WithInput("d_0", Quantity.Length(d0));
            r.Checks.Add(spacing.Verify(Quantity.Length(1.2 * d0), Quantity.Length(edge)));
            if (g.Layout == AnchorLayout.InsideFlanges)
            {
                double clear = g.AnchorGaugeMm / 2 - s.WebThicknessMm / 2 - g.WeldThroatMm * Math.Sqrt(2);
                var wrench = New("-", "distance tige - pied du cordon >= 1,5 d", "Place de serrage entre la tige et l'ame", null);
                wrench.Verify(Quantity.Length(1.5 * d), Quantity.Length(clear));
                if (wrench.Status == CheckStatus.Fail) wrench.Status = CheckStatus.Warning;
                r.Checks.Add(wrench);
            }

            r.Notes.Add(string.Format("f_jd = beta_j alpha f_cd = 2/3 x {0:F2} x {1:F2} = {2:F2} MPa ; {3}", alpha,
                                      concreteAnnex.AlphaCc * g.ConcreteFckMPa / concreteAnnex.GammaC, fjd,
                                      alpha > 1 ? "diffusion dans la fondation prise en compte (EN 1992-1-1 6.7)" : "fondation inconnue, sans diffusion (prudent)"));
            r.Notes.Add(string.Format("Troncon en T tendu : m = {0:F0} mm, l_eff,1 = {1:F0} mm, L_b = {2:F0} mm, L_b* = {3:F0} mm : {4}.",
                                      tstub.M, tstub.Leff1, tstub.LbMm, tstub.LbStarMm,
                                      tstub.Prying ? "effet de levier possible, modes 1, 2 et 3 du tableau 6.2" : "pas d'effet de levier (6.2.6.11)"));
            r.Notes.Add("Mortier de calage ciment-sable d'epaisseur au plus 0,2 fois la plus petite dimension de la platine et " +
                        "de resistance au moins 0,2 f_ck (beta_j = 2/3, C_f,d = 0,2).");
            return r;
        }

        /// <summary>
        /// Forces aux deux cotes du pied (positives en traction) sous N (traction +) et M &gt;= 0
        /// qui tend le cote gauche. Choisit la configuration du tableau 6.7 qui convient.
        /// </summary>
        public static void Forces(double n, double m, double zT, double zC,
                                  out double left, out double right, out bool leftTension, out bool rightTension)
        {
            // Gauche tendu, droite comprimee.
            double z = zT + zC;
            left = (n * zC + m) / z;
            right = (n * zT - m) / z;
            if (left >= 0 && right <= 0) { leftTension = true; rightTension = false; return; }
            if (right > 0)
            {
                // Les deux cotes tendus.
                left = (n * zT + m) / (2 * zT);
                right = (n * zT - m) / (2 * zT);
                leftTension = rightTension = true;
                return;
            }
            // Les deux cotes comprimes.
            left = (n * zC + m) / (2 * zC);
            right = (n * zC - m) / (2 * zC);
            leftTension = rightTension = false;
        }

        /// <summary>
        /// Dimensionne le pied : geometrie usuelle deduite du profile, puis le plus petit
        /// diametre et la plus mince platine qui passent toutes les verifications (masse de
        /// la platine et des tiges minimale).
        /// </summary>
        public static ColumnBaseResult Size(SteelSection column, SteelGrade grade, AnchorLayout layout,
                                            AnchorBoltGrade anchorGrade, double fckMPa, IEnumerable<ColumnBaseAction> actions,
                                            Ec3Parameters p = null)
        {
            var list = actions.ToList();
            ColumnBaseResult best = null, fallback = null;
            double bestCost = double.MaxValue;
            // Minimums constructifs retenus : tiges M20, platine de 15 mm.
            foreach (int d in new[] { 20, 24, 27, 30, 36 })
            {
                foreach (int rows in layout == AnchorLayout.InsideFlanges ? new[] { 1, 2 } : new[] { 1 })
                {
                    foreach (double tp in new[] { 15.0, 20, 25, 30, 35, 40, 45, 50 })
                    {
                        var g = Proportion(column, grade, layout, anchorGrade, d, rows, tp, fckMPa);
                        if (g.Validate().Count > 0) continue;
                        var res = Check(g, list, p);
                        fallback = fallback == null || res.MaxUtilization < fallback.MaxUtilization ? res : fallback;
                        if (!res.IsValid) continue;
                        double rod = g.AnchorCount * TensileStressAreas[d] * (res.AnchorEmbedmentMm + 150) * 1e-9 * StructuralSteel.DensityKgPerM3;
                        double cost = g.PlateMassKg + rod;
                        if (cost < bestCost - 1e-9) { bestCost = cost; best = res; }
                        break; // plus epais : plus lourd
                    }
                }
            }
            return best ?? fallback;
        }

        /// <summary>Proportions courantes d'un pied de poteau pour un profile et un diametre donnes.</summary>
        public static ColumnBaseGeometry Proportion(SteelSection column, SteelGrade grade, AnchorLayout layout,
                                                    AnchorBoltGrade anchorGrade, double d, int rows, double tp, double fckMPa)
        {
            double a = Math.Max(4, Math.Ceiling(0.5 * Math.Max(column.FlangeThicknessMm, column.WebThicknessMm)));
            double d0 = HoleDiameter(d);
            double edge = Math.Ceiling(1.5 * d0 / 5) * 5;
            var g = new ColumnBaseGeometry
            {
                Column = column, Grade = grade, Layout = layout, RowsPerSide = rows, AnchorDiameterMm = d,
                AnchorGrade = anchorGrade, PlateThicknessMm = tp, WeldThroatMm = a, ConcreteFckMPa = fckMPa
            };
            if (layout == AnchorLayout.InsideFlanges)
            {
                double gauge = Math.Ceiling((column.WebThicknessMm + 2 * (a * Math.Sqrt(2) + 1.5 * d)) / 10) * 10;
                g.AnchorGaugeMm = gauge;
                g.AnchorPitchMm = rows == 2 ? Math.Floor((column.HeightMm - 2 * column.FlangeThicknessMm - 2 * 1.5 * d) / 10) * 10 : 0;
                g.PlateLengthMm = Math.Ceiling((column.HeightMm + 40) / 10) * 10;
                g.PlateWidthMm = Math.Ceiling(Math.Max(column.WidthMm + 40, gauge + 2 * edge) / 10) * 10;
            }
            else
            {
                g.AnchorOffsetMm = Math.Ceiling((a * Math.Sqrt(2) + 1.5 * d) / 5) * 5;
                g.AnchorGaugeMm = Math.Max(Math.Floor((column.WidthMm - 2 * edge) / 10) * 10, 3 * d0);
                g.PlateLengthMm = Math.Ceiling((column.HeightMm + 2 * (g.AnchorOffsetMm + edge)) / 10) * 10;
                g.PlateWidthMm = Math.Ceiling(Math.Max(column.WidthMm + 40, g.AnchorGaugeMm + 2 * edge) / 10) * 10;
            }
            return g;
        }
    }
}

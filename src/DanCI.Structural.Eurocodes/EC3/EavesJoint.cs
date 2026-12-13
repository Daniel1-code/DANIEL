using System;
using System.Collections.Generic;
using System.Linq;
using DanCI.Structural.Core.Results;
using DanCI.Structural.Core.Steel;

namespace DanCI.Structural.Eurocodes.EC3
{
    /// <summary>Classe des boulons de l'assemblage, EN 1993-1-8 tableau 3.1.</summary>
    public enum BoltGrade
    {
        Grade8_8,
        Grade10_9
    }

    /// <summary>
    /// Assemblage d'angle de portique : traverse avec jarret, platine d'about boulonnee sur la
    /// semelle du poteau. Toutes les cotes en mm. Les rangees de boulons sont reperees par
    /// leur profondeur y mesuree VERTICALEMENT depuis le haut de la platine.
    /// <code>
    ///  y = 0             haut de la platine (debord superieur E)
    ///  y = E             dessus de la semelle superieure de la traverse
    ///  y = E + h_r/cos a dessous de la traverse (semelle inferieure, intermediaire)
    ///  y = E + D         dessous de la semelle du jarret, D = h_r/cos a + d_h
    ///  y = E + D + E_b   bas de la platine
    /// </code>
    /// Le haut du poteau est suppose arase au haut de la platine.
    /// </summary>
    public sealed class EavesJointGeometry
    {
        public SteelSection Column { get; set; }
        public SteelSection Rafter { get; set; }
        public SteelGrade Grade { get; set; } = SteelGrade.S235;
        public double PitchDeg { get; set; } = 10;

        /// <summary>Hauteur verticale du jarret ajoutee sous la traverse au nu du poteau.</summary>
        public double HaunchDepthMm { get; set; }

        /// <summary>Longueur horizontale du jarret (dessin seulement).</summary>
        public double HaunchLengthMm { get; set; }

        public double PlateThicknessMm { get; set; } = 20;
        public double PlateWidthMm { get; set; }
        public double TopExtensionMm { get; set; }
        public double BottomExtensionMm { get; set; } = 20;

        public double BoltDiameterMm { get; set; } = 20;
        public BoltGrade BoltGrade { get; set; } = BoltGrade.Grade8_8;

        /// <summary>Entraxe horizontal des deux boulons d'une rangee.</summary>
        public double GaugeMm { get; set; }

        /// <summary>Profondeurs des rangees (deux boulons chacune), depuis le haut de la platine.</summary>
        public List<double> RowsMm { get; set; } = new List<double>();

        /// <summary>Raidisseurs de poteau au droit de la semelle du jarret (compression) et de la semelle superieure de la traverse.</summary>
        public bool CompressionStiffener { get; set; } = true;
        public bool TensionStiffener { get; set; }
        public double StiffenerThicknessMm { get; set; } = 12;

        public double FlangeWeldMm { get; set; } = 8;
        public double WebWeldMm { get; set; } = 5;

        // --- Grandeurs derivees ---

        public double CosPitch => Math.Cos(PitchDeg * Math.PI / 180);
        public double RafterDepthVerticalMm => Rafter.HeightMm / CosPitch;
        public double RafterFlangeVerticalMm => Rafter.FlangeThicknessMm / CosPitch;
        public double DepthAtFaceMm => RafterDepthVerticalMm + HaunchDepthMm;
        public double PlateDepthMm => TopExtensionMm + DepthAtFaceMm + BottomExtensionMm;

        public double TopFlangeTopY => TopExtensionMm;
        public double TopFlangeBottomY => TopExtensionMm + RafterFlangeVerticalMm;
        public double TopFlangeCentreY => TopExtensionMm + RafterFlangeVerticalMm / 2;
        public double IntermediateFlangeCentreY => TopExtensionMm + RafterDepthVerticalMm - RafterFlangeVerticalMm / 2;
        public double HaunchFlangeTopY => TopExtensionMm + DepthAtFaceMm - Rafter.FlangeThicknessMm;
        public double HaunchFlangeCentreY => TopExtensionMm + DepthAtFaceMm - Rafter.FlangeThicknessMm / 2;

        public int BoltCount => 2 * RowsMm.Count;

        public double PlateMassKg => PlateDepthMm * PlateWidthMm * PlateThicknessMm * 1e-9 * StructuralSteel.DensityKgPerM3;

        public double StiffenerMassKg =>
            ((CompressionStiffener ? 1 : 0) + (TensionStiffener ? 1 : 0)) *
            (Column.WidthMm - Column.WebThicknessMm) * (Column.HeightMm - 2 * Column.FlangeThicknessMm) *
            StiffenerThicknessMm * 1e-9 * StructuralSteel.DensityKgPerM3;

        public string Description =>
            string.Format(System.Globalization.CultureInfo.InvariantCulture,
                "Platine {0:0} x {1:0} x {2:0} mm, {3} boulons M{4:0} classe {5}, jarret {6:0} mm, raidisseurs : {7}",
                PlateDepthMm, PlateWidthMm, PlateThicknessMm, BoltCount, BoltDiameterMm,
                BoltGrade == BoltGrade.Grade8_8 ? "8.8" : "10.9", HaunchDepthMm,
                CompressionStiffener && TensionStiffener ? "compression et traction"
                : CompressionStiffener ? "compression" : TensionStiffener ? "traction" : "aucun");

        public EavesJointGeometry Clone()
        {
            var c = (EavesJointGeometry)MemberwiseClone();
            c.RowsMm = new List<double>(RowsMm);
            return c;
        }

        public List<string> Validate()
        {
            var errors = new List<string>();
            if (Column == null || Rafter == null) { errors.Add("Profiles manquants."); return errors; }
            double d0 = ColumnBaseDesign.HoleDiameter(BoltDiameterMm);
            if (!ColumnBaseDesign.TensileStressAreas.ContainsKey((int)BoltDiameterMm)) errors.Add("Diametre de boulon non tabule.");
            if (PlateThicknessMm <= 0 || PlateThicknessMm > 40) errors.Add("Epaisseur de platine hors de ]0 ; 40] mm.");
            if (PlateWidthMm < Rafter.WidthMm) errors.Add("Platine plus etroite que la traverse.");
            if (HaunchDepthMm < 0) errors.Add("Hauteur de jarret negative.");
            if (RowsMm.Count < 2) errors.Add("Au moins deux rangees de boulons.");
            if (GaugeMm < Math.Max(Rafter.WebThicknessMm, Column.WebThicknessMm) + 2 * BoltDiameterMm)
                errors.Add("Entraxe des boulons trop faible : pas de place pour le serrage le long de l'ame.");
            if ((PlateWidthMm - GaugeMm) / 2 < 1.2 * d0) errors.Add("Pince laterale dans la platine < 1,2 d_0 (tableau 3.3).");
            if ((Column.WidthMm - GaugeMm) / 2 < 1.2 * d0) errors.Add("Pince laterale dans la semelle du poteau < 1,2 d_0 (tableau 3.3).");
            var rows = RowsMm.OrderBy(y => y).ToList();
            for (int i = 1; i < rows.Count; i++)
                if (rows[i] - rows[i - 1] < 2.2 * d0) errors.Add("Pince entre rangees < 2,2 d_0 (tableau 3.3).");
            if (rows.Count > 0 && rows[0] < 1.2 * d0) errors.Add("Pince en haut de la platine < 1,2 d_0.");
            double clear = BoltDiameterMm;
            foreach (double y in rows)
            {
                bool hitsTop = y > TopFlangeTopY - clear && y < TopFlangeBottomY + clear;
                bool hitsHaunch = y > HaunchFlangeTopY - clear;
                bool hitsMiddle = HaunchDepthMm > 0 &&
                                  y > IntermediateFlangeCentreY - RafterFlangeVerticalMm / 2 - clear &&
                                  y < IntermediateFlangeCentreY + RafterFlangeVerticalMm / 2 + clear;
                if (hitsTop || hitsHaunch || hitsMiddle) errors.Add("Une rangee de boulons tombe sur une semelle.");
            }
            return errors.Distinct().ToList();
        }
    }

    /// <summary>Sollicitation de l'assemblage au nu du poteau (kN, kN.m).</summary>
    public sealed class EavesJointAction
    {
        public string Combination { get; set; }

        /// <summary>Moment, positif quand il tend le HAUT de la traverse (cas courant sous gravite).</summary>
        public double MomentKNm { get; set; }

        /// <summary>Effort normal de la traverse, positif en compression.</summary>
        public double AxialKN { get; set; }

        /// <summary>Effort tranchant transmis par la platine.</summary>
        public double ShearKN { get; set; }

        /// <summary>Effort normal du poteau en tete, positif en compression (pour k_wc).</summary>
        public double ColumnAxialKN { get; set; }
    }

    /// <summary>Effort resistant d'une rangee et sa composante determinante.</summary>
    public sealed class BoltRowResistance
    {
        public double DepthMm { get; set; }
        public double LeverMm { get; set; }
        public double ResistanceKN { get; set; }
        public string GoverningComponent { get; set; }
    }

    public sealed class EavesJointResult
    {
        public EavesJointGeometry Geometry { get; set; }
        public List<CheckResult> Checks { get; } = new List<CheckResult>();
        public List<string> Notes { get; } = new List<string>();
        public List<BoltRowResistance> HoggingRows { get; } = new List<BoltRowResistance>();
        public List<BoltRowResistance> SaggingRows { get; } = new List<BoltRowResistance>();
        public double MjRdHoggingKNm { get; set; }
        public double MjRdSaggingKNm { get; set; }
        public double CompressionLimitHoggingKN { get; set; }
        public string CompressionGoverningHogging { get; set; }
        public double PanelShearKN { get; set; }

        public bool IsValid => Checks.All(c => c.Status != CheckStatus.Fail);

        public double MaxUtilization => Checks.Where(c => c.Status != CheckStatus.NotApplicable && !double.IsNaN(c.Utilization))
                                              .Select(c => c.Utilization).DefaultIfEmpty(0).Max();
    }

    /// <summary>
    /// Assemblage poteau-traverse par platine d'about boulonnee avec jarret, EN 1993-1-8:2005
    /// (NF EN 1993-1-8/NA), methode des composantes de 6.2.7.2, assemblage unilateral (beta = 1) :
    /// <list type="bullet">
    /// <item>rangees tendues : semelle du poteau et platine en flexion (troncons en T, tableaux 6.4
    ///   et 6.6, rangees seules et en groupes), ame du poteau en traction (6.2.6.3), ame de la
    ///   traverse en traction (6.2.6.8), boulons en traction et poinconnement (3.6) ;</item>
    /// <item>limitation par la compression : ame du poteau (6.2.6.2) ou raidisseur, semelle du
    ///   jarret (6.2.6.7, ame limitee a 20 % si h &gt; 600 mm), panneau d'ame en cisaillement
    ///   (6.2.6.1) ; reduction en partant de la rangee la plus basse (6.2.7.2(7)) ;</item>
    /// <item>distribution triangulaire si une rangee depasse 1,9 F_t,Rd (6.2.7.2(9)) ;</item>
    /// <item>M_j,Rd = somme h_r F_tr,Rd (6.2.7.2(1)), dans les deux sens de moment ;</item>
    /// <item>effort tranchant par les boulons avec interaction traction (tableau 3.4) ;</item>
    /// <item>cordons : semelle tendue a pleine resistance, ame (4.5.3.3).</item>
    /// </list>
    /// alpha des tableaux 6.4 et 6.6 (rangees voisines d'un raidisseur ou d'une semelle) pris
    /// egal a 4,45, borne inferieure de la figure 6.11 : prudent.
    /// </summary>
    public static class EavesJointDesign
    {
        public const string Code = "EN 1993-1-8:2005";
        public const double Alpha = 4.45;

        /// <summary>Ouverture de cle s (mm) des ecrous, pour le poinconnement (3.6.1).</summary>
        private static readonly Dictionary<int, double> NutAcrossFlats = new Dictionary<int, double>
        {
            { 12, 18 }, { 16, 24 }, { 20, 30 }, { 22, 34 }, { 24, 36 }, { 27, 41 }, { 30, 46 }, { 33, 50 }, { 36, 55 }
        };

        public static (double fyb, double fub) BoltStrengths(BoltGrade g) =>
            g == BoltGrade.Grade8_8 ? (640.0, 800.0) : (900.0, 1000.0);

        internal enum Role { Inner, End, AdjacentStiffener, EndAdjacentStiffener, Outside }

        internal sealed class Component
        {
            public string Name;
            public double M, E, T, Fy, Fu;
            public List<double> Stiffeners;      // profondeurs des raidisseurs ou semelles
            public double FreeEndY = double.NaN;  // extremite libre (haut du poteau), si applicable
            public bool IsPlate;
        }

        internal sealed class Row
        {
            public double Y, H;
        }

        // ------------------------------------------------------------------ T-stubs

        internal static double PunchingShear(double d, double t, double fu, Ec3Parameters p)
        {
            double s = NutAcrossFlats.TryGetValue((int)d, out double v) ? v : 1.5 * d;
            double dm = (s + s / Math.Cos(Math.PI / 6)) / 2;
            return 0.6 * Math.PI * dm * t * fu / p.GammaM2;
        }

        internal static double BoltTension(EavesJointGeometry g, Ec3Parameters p) =>
            0.9 * BoltStrengths(g.BoltGrade).fub * ColumnBaseDesign.TensileStressAreas[(int)g.BoltDiameterMm] / p.GammaM2;

        /// <summary>Tableau 6.2, modes 1 (methode 1), 2 et 3, avec effet de levier.</summary>
        internal static double TStub(double l1, double l2, double m, double e, double t, double fy, int bolts, double ft, Ec3Parameters p)
        {
            double n = Math.Min(e, 1.25 * m);
            double mpl1 = 0.25 * l1 * t * t * fy / p.GammaM0;
            double mpl2 = 0.25 * l2 * t * t * fy / p.GammaM0;
            double f1 = 4 * mpl1 / m;
            double f2 = (2 * mpl2 + n * bolts * ft) / (m + n);
            double f3 = bolts * ft;
            return Math.Min(f1, Math.Min(f2, f3));
        }

        /// <summary>
        /// Longueurs efficaces (cp, nc) d'une rangee seule, tableaux 6.4 et 6.6. Un raidisseur ne
        /// pouvant qu'augmenter la resistance, la valeur avec alpha = 4,45 n'est jamais retenue
        /// en dessous de celle de la rangee non raidie.
        /// </summary>
        internal static (double cp, double nc) Individual(Role role, double m, double e, double e1)
        {
            double cpFree = 2 * Math.PI * m, ncFree = 4 * m + 1.25 * e;
            double cpEnd = Math.Min(cpFree, Math.PI * m + 2 * e1), ncEnd = Math.Min(ncFree, 2 * m + 0.625 * e + e1);
            switch (role)
            {
                case Role.End:
                    return (cpEnd, ncEnd);
                case Role.AdjacentStiffener:
                    return (cpFree, Math.Max(Alpha * m, ncFree));
                case Role.EndAdjacentStiffener:
                    return (cpEnd, Math.Max(e1 + Alpha * m - (2 * m + 0.625 * e), ncEnd));
                default:
                    return (cpFree, ncFree);
            }
        }

        /// <summary>Contribution (cp, nc) d'une rangee de bord de groupe, p = entraxe avec sa voisine.</summary>
        internal static (double cp, double nc) GroupEnd(Role role, double m, double e, double e1, double p)
        {
            double cpOther = Math.PI * m + p, ncOther = 2 * m + 0.625 * e + 0.5 * p;
            switch (role)
            {
                case Role.AdjacentStiffener:
                case Role.EndAdjacentStiffener:
                    return (cpOther, Math.Max(0.5 * p + Alpha * m - (2 * m + 0.625 * e), ncOther));
                case Role.End:
                    return (Math.Min(cpOther, 2 * e1 + p), Math.Min(ncOther, e1 + 0.5 * p));
                default:
                    return (cpOther, ncOther);
            }
        }

        /// <summary>Ce qui borne une rangee d'un cote : une autre rangee, un raidisseur, l'extremite libre, ou rien.</summary>
        internal enum Bound { Row, Stiffener, FreeEnd, None }

        internal static Bound Side(Component c, List<Row> byY, Row r, bool above)
        {
            double y = r.Y;
            var rowsSide = byY.Where(x => x != r && (above ? x.Y < y : x.Y > y)).Select(x => x.Y).ToList();
            var stiffSide = c.Stiffeners.Where(s => above ? s < y : s > y).ToList();
            double nearestRow = rowsSide.Count == 0 ? double.NaN : (above ? rowsSide.Max() : rowsSide.Min());
            double nearestStiff = stiffSide.Count == 0 ? double.NaN : (above ? stiffSide.Max() : stiffSide.Min());
            if (!double.IsNaN(nearestStiff) && (double.IsNaN(nearestRow) || Math.Abs(nearestStiff - y) < Math.Abs(nearestRow - y)))
                return Bound.Stiffener;
            if (!double.IsNaN(nearestRow)) return Bound.Row;
            if (above && !double.IsNaN(c.FreeEndY)) return Bound.FreeEnd;
            return Bound.None;
        }

        /// <summary>Role physique d'une rangee seule pour une composante.</summary>
        internal static Role RoleOf(Component c, List<Row> byY, int i)
        {
            Row r = byY[i];
            Bound up = Side(c, byY, r, true), down = Side(c, byY, r, false);
            bool adjacent = up == Bound.Stiffener || down == Bound.Stiffener;
            bool freeEnd = up == Bound.FreeEnd;
            if (adjacent && freeEnd) return Role.EndAdjacentStiffener;
            if (adjacent) return Role.AdjacentStiffener;
            if (freeEnd) return Role.End;
            return Role.Inner;
        }

        internal static bool SameZone(Component c, double y1, double y2) =>
            !c.Stiffeners.Any(s => s > Math.Min(y1, y2) && s < Math.Max(y1, y2));

        // -------------------------------------------------------- distribution

        /// <summary>
        /// Efforts resistants des rangees tendues, sans la limitation par la compression.
        /// <paramref name="rows"/> sont triees de la plus eloignee a la plus proche du centre de compression.
        /// </summary>
        private static List<BoltRowResistance> TensionRows(EavesJointGeometry g, List<Row> rows, Component cf, Component ep,
                                                           Func<Row, bool> isOutside, Func<Row, double> outsideLeff1,
                                                           Func<Row, double> outsideLeff2, Func<Row, double> outsideM, Func<Row, double> outsideE,
                                                           Ec3Parameters p)
        {
            var s = g.Column;
            double ft = BoltTension(g, p);
            double ftCol = Math.Min(ft, PunchingShear(g.BoltDiameterMm, cf.T, cf.Fu, p));
            double ftPlate = Math.Min(ft, PunchingShear(g.BoltDiameterMm, ep.T, ep.Fu, p));
            double fyCol = cf.Fy;
            double avc = s.ShearAreaZMm2;
            Func<double, double> omega = beff => 1 / Math.Sqrt(1 + 1.3 * Math.Pow(beff * s.WebThicknessMm / avc, 2));
            var result = new List<BoltRowResistance>();
            var ftUsed = new List<double>();
            // Les listes de profondeurs, pour les roles, sont triees selon y.
            var byY = rows.OrderBy(r => r.Y).ToList();
            var plateRows = byY.Where(r => !isOutside(r)).ToList();

            for (int k = 0; k < rows.Count; k++)
            {
                Row r = rows[k];
                var candidates = new List<(double f, string name)>();

                // Semelle du poteau et ame du poteau en traction, rangee seule.
                Role rc = RoleOf(cf, byY, byY.IndexOf(r));
                double e1 = double.IsNaN(cf.FreeEndY) ? double.PositiveInfinity : r.Y - cf.FreeEndY;
                var (cpc, ncc) = Individual(rc, cf.M, cf.E, e1);
                double l1c = Math.Min(cpc, ncc);
                candidates.Add((TStub(l1c, ncc, cf.M, cf.E, cf.T, fyCol, 2, ftCol, p), "semelle du poteau en flexion"));
                candidates.Add((omega(l1c) * l1c * s.WebThicknessMm * fyCol / p.GammaM0, "ame du poteau en traction"));

                // Platine et ame de la traverse, rangee seule.
                if (isOutside(r))
                {
                    candidates.Add((TStub(outsideLeff1(r), outsideLeff2(r), outsideM(r), outsideE(r), ep.T, ep.Fy, 2, ftPlate, p), "platine en flexion (debord)"));
                }
                else
                {
                    Role rp = RoleOf(ep, plateRows, plateRows.IndexOf(r));
                    var (cpp, ncp) = Individual(rp, ep.M, ep.E, double.PositiveInfinity);
                    double l1p = Math.Min(cpp, ncp);
                    candidates.Add((TStub(l1p, ncp, ep.M, ep.E, ep.T, ep.Fy, 2, ftPlate, p), "platine en flexion"));
                    candidates.Add((l1p * g.Rafter.WebThicknessMm * ep.Fy / p.GammaM0, "ame de la traverse en traction"));
                }

                // Groupes : rangees j..k consecutives (dans l'ordre d'eloignement), sans raidisseur entre elles.
                for (int j = k - 1; j >= 0; j--)
                {
                    var group = rows.Skip(j).Take(k - j + 1).ToList();
                    double previous = ftUsed.Skip(j).Take(k - j).Sum();
                    if (group.Zip(group.Skip(1), (a, b) => SameZone(cf, a.Y, b.Y)).All(x => x))
                    {
                        var (cp, nc) = GroupLeff(cf, byY, group);
                        double l1 = Math.Min(cp, nc);
                        candidates.Add((TStub(l1, nc, cf.M, cf.E, cf.T, fyCol, 2 * group.Count, ftCol, p) - previous, "semelle du poteau (groupe de " + group.Count + " rangees)"));
                        candidates.Add((omega(l1) * l1 * s.WebThicknessMm * fyCol / p.GammaM0 - previous, "ame du poteau en traction (groupe)"));
                    }
                    if (!group.Any(isOutside) && group.Zip(group.Skip(1), (a, b) => SameZone(ep, a.Y, b.Y)).All(x => x))
                    {
                        var (cp, nc) = GroupLeff(ep, plateRows, group);
                        double l1 = Math.Min(cp, nc);
                        candidates.Add((TStub(l1, nc, ep.M, ep.E, ep.T, ep.Fy, 2 * group.Count, ftPlate, p) - previous, "platine (groupe de " + group.Count + " rangees)"));
                        candidates.Add((l1 * g.Rafter.WebThicknessMm * ep.Fy / p.GammaM0 - previous, "ame de la traverse en traction (groupe)"));
                    }
                }

                var min = candidates.OrderBy(c => c.f).First();
                double f = Math.Max(0, min.f);
                ftUsed.Add(f);
                result.Add(new BoltRowResistance { DepthMm = r.Y, LeverMm = r.H, ResistanceKN = f / 1e3, GoverningComponent = min.name });
            }
            return result;
        }

        internal static (double cp, double nc) GroupLeff(Component c, List<Row> byY, List<Row> group)
        {
            var sorted = group.OrderBy(r => r.Y).ToList();
            double cp = 0, nc = 0;
            for (int i = 0; i < sorted.Count; i++)
            {
                Row r = sorted[i];
                double e1 = double.IsNaN(c.FreeEndY) ? double.PositiveInfinity : r.Y - c.FreeEndY;
                if (i > 0 && i < sorted.Count - 1)
                {
                    double pm = (sorted[i + 1].Y - sorted[i - 1].Y) / 2;
                    cp += 2 * pm; nc += pm;
                    continue;
                }
                double pn = i == 0 ? sorted[1].Y - r.Y : r.Y - sorted[i - 1].Y;
                // Le cote exterieur du groupe fixe le role de la rangee de bord.
                Bound outer = Side(c, byY, r, i == 0);
                Role role = outer == Bound.Stiffener ? Role.AdjacentStiffener
                          : outer == Bound.FreeEnd ? Role.End
                          : Role.Inner;
                var (a, b) = GroupEnd(role, c.M, c.E, e1, pn);
                cp += a; nc += b;
            }
            return (cp, nc);
        }

        /// <summary>Moment resistant et efforts des rangees pour un sens de moment.</summary>
        private static double Distribute(EavesJointGeometry g, bool hogging, Ec3Parameters p, double columnSigma,
                                         List<BoltRowResistance> rowsOut, out double fcLimit, out string fcName, out double vwp)
        {
            var s = g.Column;
            var steel = new StructuralSteel(g.Grade);
            double fyCol = steel.YieldStrength(s.FlangeThicknessMm);
            double fyPlate = steel.YieldStrength(g.PlateThicknessMm);
            double fuPlate = steel.UltimateStrength(g.PlateThicknessMm);
            double fuCol = steel.UltimateStrength(s.FlangeThicknessMm);
            double weldF = 0.8 * g.FlangeWeldMm * Math.Sqrt(2);
            double weldW = 0.8 * g.WebWeldMm * Math.Sqrt(2);

            double yc = hogging ? g.HaunchFlangeCentreY : g.TopFlangeCentreY;
            var rows = g.RowsMm.Select(y => new Row { Y = y, H = hogging ? yc - y : y - yc })
                                .Where(r => r.H > 0).OrderByDescending(r => r.H).ToList();

            var colStiff = new List<double>();
            if (g.TensionStiffener) colStiff.Add(g.TopFlangeCentreY);
            if (g.CompressionStiffener) colStiff.Add(g.HaunchFlangeCentreY);
            var cf = new Component
            {
                Name = "semelle du poteau", T = s.FlangeThicknessMm, Fy = fyCol, Fu = fuCol,
                M = (g.GaugeMm - s.WebThicknessMm) / 2 - 0.8 * s.RootRadiusMm,
                E = (s.WidthMm - g.GaugeMm) / 2, Stiffeners = colStiff, FreeEndY = 0
            };
            var plateFlanges = new List<double> { g.TopFlangeCentreY, g.HaunchFlangeCentreY };
            if (g.HaunchDepthMm > 0) plateFlanges.Add(g.IntermediateFlangeCentreY);
            var ep = new Component
            {
                Name = "platine", T = g.PlateThicknessMm, Fy = fyPlate, Fu = fuPlate, IsPlate = true,
                M = (g.GaugeMm - g.Rafter.WebThicknessMm) / 2 - weldW,
                E = (g.PlateWidthMm - g.GaugeMm) / 2, Stiffeners = plateFlanges
            };

            // Rangees en debord, au-dessus de la semelle superieure (moment negatif seulement).
            Func<Row, bool> isOutside = r => r.Y < g.TopFlangeTopY;
            Func<Row, double> mx = r => g.TopFlangeTopY - r.Y - weldF;
            Func<Row, double> ex = r => r.Y;
            Func<Row, (double cp, double nc)> outside = r =>
            {
                double m = mx(r), e = ep.E, w = g.GaugeMm, bp = g.PlateWidthMm, exr = ex(r);
                double cp = Math.Min(2 * Math.PI * m, Math.Min(Math.PI * m + w, Math.PI * m + 2 * e));
                double nc = new[] { 4 * m + 1.25 * exr, e + 2 * m + 0.625 * exr, 0.5 * bp, 0.5 * w + 2 * m + 0.625 * exr }.Min();
                return (cp, nc);
            };

            var tension = TensionRows(g, rows, cf, ep, isOutside,
                r => Math.Min(outside(r).cp, outside(r).nc), r => outside(r).nc, mx, ex, p);

            // Limitation par la compression.
            double fcWeb = ColumnWebCompression(g, hogging, columnSigma, p, out string webName);
            double fcBeam = HaunchedBeamCompression(g, p);
            vwp = PanelShear(g, p);
            fcLimit = Math.Min(fcWeb, Math.Min(fcBeam, vwp));
            fcName = fcLimit == vwp ? "panneau d'ame du poteau en cisaillement (6.2.6.1)"
                   : fcLimit == fcBeam ? "semelle comprimee " + (hogging ? "du jarret" : "de la traverse") + " (6.2.6.7)"
                   : webName;

            double total = tension.Sum(t => t.ResistanceKN) * 1e3;
            double excess = total - fcLimit;
            for (int i = tension.Count - 1; i >= 0 && excess > 0; i--)
            {
                double cut = Math.Min(excess, tension[i].ResistanceKN * 1e3);
                tension[i].ResistanceKN -= cut / 1e3;
                tension[i].GoverningComponent = "limitee par " + fcName;
                excess -= cut;
            }

            // 6.2.7.2(9) : distribution triangulaire sous une rangee qui depasse 1,9 F_t,Rd.
            double ft = BoltTension(g, p);
            for (int x = 0; x < tension.Count; x++)
            {
                if (tension[x].ResistanceKN * 1e3 <= 1.9 * ft) continue;
                for (int r = x + 1; r < tension.Count; r++)
                {
                    double cap = tension[x].ResistanceKN * tension[r].LeverMm / tension[x].LeverMm;
                    if (tension[r].ResistanceKN > cap)
                    {
                        tension[r].ResistanceKN = cap;
                        tension[r].GoverningComponent = "distribution triangulaire (6.2.7.2(9))";
                    }
                }
            }
            rowsOut.AddRange(tension);
            return tension.Sum(t => t.ResistanceKN * t.LeverMm) / 1e3; // kN.m
        }

        /// <summary>Ame du poteau en compression transversale, 6.2.6.2, ou raidisseur.</summary>
        private static double ColumnWebCompression(EavesJointGeometry g, bool hogging, double sigma, Ec3Parameters p, out string name)
        {
            var s = g.Column;
            var steel = new StructuralSteel(g.Grade);
            double fy = steel.YieldStrength(s.FlangeThicknessMm);
            double tfb = hogging ? g.Rafter.FlangeThicknessMm : g.RafterFlangeVerticalMm;
            double extension = hogging ? g.BottomExtensionMm : g.TopExtensionMm;
            double sp = g.PlateThicknessMm + Math.Min(g.PlateThicknessMm, extension);
            double beff = tfb + 2 * Math.Sqrt(2) * g.FlangeWeldMm + 5 * (s.FlangeThicknessMm + s.RootRadiusMm) + sp;
            double dwc = s.HeightMm - 2 * (s.FlangeThicknessMm + s.RootRadiusMm);
            double lambda = 0.932 * Math.Sqrt(beff * dwc * fy / (StructuralSteel.ElasticModulusMPa * s.WebThicknessMm * s.WebThicknessMm));
            double rho = lambda <= 0.72 ? 1 : (lambda - 0.2) / (lambda * lambda);
            double omega = 1 / Math.Sqrt(1 + 1.3 * Math.Pow(beff * s.WebThicknessMm / s.ShearAreaZMm2, 2));
            double kwc = sigma <= 0.7 * fy ? 1 : Math.Max(0, 1.7 - sigma / fy);
            double web = Math.Min(omega * kwc * beff * s.WebThicknessMm * fy / p.GammaM0,
                                  omega * kwc * rho * beff * s.WebThicknessMm * fy / p.GammaM1);
            bool stiffened = hogging ? g.CompressionStiffener : g.TensionStiffener;
            if (!stiffened)
            {
                name = "ame du poteau en compression (6.2.6.2)";
                return web;
            }
            double eps = StructuralSteel.Epsilon(fy);
            double ts = g.StiffenerThicknessMm;
            double bs = Math.Min((s.WidthMm - s.WebThicknessMm) / 2 - 15, 14 * eps * ts);
            double cruciform = (2 * bs * ts + (30 * eps * s.WebThicknessMm + ts) * s.WebThicknessMm) * fy / p.GammaM0;
            name = "raidisseur de poteau et ame en compression";
            return Math.Max(web, cruciform);
        }

        /// <summary>Semelle et ame de la poutre a jarret en compression, 6.2.6.7 (N).</summary>
        public static double HaunchedBeamCompression(EavesJointGeometry g, Ec3Parameters p)
        {
            var r = g.Rafter;
            double fy = new StructuralSteel(g.Grade).YieldStrength(r.FlangeThicknessMm);
            double e = g.TopExtensionMm;
            // Section verticale au nu du poteau : (haut, bas, largeur).
            var rects = new List<(double y0, double y1, double b)>
            {
                (e, g.TopFlangeBottomY, r.WidthMm),
                (g.TopFlangeBottomY, g.HaunchFlangeTopY, r.WebThicknessMm),
                (g.HaunchFlangeTopY, e + g.DepthAtFaceMm, r.WidthMm)
            };
            if (g.HaunchDepthMm > 0)
                rects.Add((g.IntermediateFlangeCentreY - g.RafterFlangeVerticalMm / 2, g.IntermediateFlangeCentreY + g.RafterFlangeVerticalMm / 2,
                           r.WidthMm - r.WebThicknessMm));
            double area = rects.Sum(x => (x.y1 - x.y0) * x.b);
            double lo = e, hi = e + g.DepthAtFaceMm;
            for (int i = 0; i < 60; i++)
            {
                double mid = (lo + hi) / 2;
                double above = rects.Sum(x => Math.Max(0, Math.Min(x.y1, mid) - x.y0) * x.b);
                if (above < area / 2) lo = mid; else hi = mid;
            }
            double pna = (lo + hi) / 2;
            double wpl = 0;
            foreach (var x in rects)
            {
                double a1 = Math.Max(0, Math.Min(x.y1, pna) - x.y0);
                double a2 = Math.Max(0, x.y1 - Math.Max(x.y0, pna));
                if (a1 > 0) wpl += a1 * x.b * (pna - (x.y0 + a1 / 2));
                if (a2 > 0) wpl += a2 * x.b * ((Math.Max(x.y0, pna) + a2 / 2) - pna);
            }
            double h = g.DepthAtFaceMm;
            double fc = wpl * fy / p.GammaM0 / (h - r.FlangeThicknessMm);
            if (h > 600) fc = Math.Min(fc, r.WidthMm * r.FlangeThicknessMm * fy / p.GammaM0 / 0.8);
            return fc;
        }

        /// <summary>Panneau d'ame du poteau en cisaillement, 6.2.6.1, beta = 1 (N).</summary>
        public static double PanelShear(EavesJointGeometry g, Ec3Parameters p)
        {
            var s = g.Column;
            double fy = new StructuralSteel(g.Grade).YieldStrength(s.FlangeThicknessMm);
            double v = 0.9 * fy * s.ShearAreaZMm2 / (Math.Sqrt(3) * p.GammaM0);
            if (g.CompressionStiffener && g.TensionStiffener)
            {
                double ds = g.HaunchFlangeCentreY - g.TopFlangeCentreY;
                double mplFc = 0.25 * s.WidthMm * Math.Pow(s.FlangeThicknessMm, 2) * fy / p.GammaM0;
                double mplSt = 0.25 * s.WidthMm * Math.Pow(g.StiffenerThicknessMm, 2) * fy / p.GammaM0;
                v += Math.Min(4 * mplFc, 2 * mplFc + 2 * mplSt) / ds;
            }
            return v;
        }

        // ------------------------------------------------------------- verification

        private static CheckResult New(string clause, string equation, string description, string combo) =>
            new CheckResult { Code = Code, Clause = clause, Equation = equation, Description = description, GoverningCombination = combo };

        private static void Keep(Dictionary<string, CheckResult> worst, CheckResult c)
        {
            string key = c.Clause + "|" + c.Description;
            if (!worst.TryGetValue(key, out var old) || c.Utilization > old.Utilization)
                worst[key] = c;
        }

        public static EavesJointResult Check(EavesJointGeometry geometry, IEnumerable<EavesJointAction> actions, Ec3Parameters p = null)
        {
            p = p ?? Ec3Parameters.France;
            var g = geometry.Clone();
            g.RowsMm = g.RowsMm.OrderBy(y => y).ToList();
            var r = new EavesJointResult { Geometry = g };
            var errors = g.Validate();
            if (errors.Count > 0)
            {
                foreach (string e in errors)
                    r.Checks.Add(new CheckResult { Code = Code, Clause = "-", Description = "Geometrie du jarret : " + e, Status = CheckStatus.Fail, Utilization = double.NaN });
                return r;
            }

            var list = actions.ToList();
            var s = g.Column;
            var steel = new StructuralSteel(g.Grade);
            double fyCol = steel.YieldStrength(s.FlangeThicknessMm);
            double eps = StructuralSteel.Epsilon(fyCol);

            // Contrainte de compression dans l'ame du poteau (k_wc), sous l'action la plus defavorable.
            double sigma = list.Select(a => Math.Max(0, a.ColumnAxialKN) * 1e3 / s.AreaMm2
                                            + Math.Abs(a.MomentKNm) * 1e6 * (s.HeightMm / 2 - s.FlangeThicknessMm - s.RootRadiusMm) / s.IyMm4)
                               .DefaultIfEmpty(0).Max();

            double mjHog = Distribute(g, true, p, sigma, r.HoggingRows, out double fcHog, out string fcHogName, out double vwp);
            double mjSag = Distribute(g, false, p, sigma, r.SaggingRows, out _, out _, out _);
            r.MjRdHoggingKNm = mjHog;
            r.MjRdSaggingKNm = mjSag;
            r.CompressionLimitHoggingKN = fcHog / 1e3;
            r.CompressionGoverningHogging = fcHogName;
            r.PanelShearKN = vwp / 1e3;

            // Resistances pour l'effort normal et l'effort tranchant.
            double ft = BoltTension(g, p);
            var (_, fub) = BoltStrengths(g.BoltGrade);
            double d = g.BoltDiameterMm, d0 = ColumnBaseDesign.HoleDiameter(d);
            double As = ColumnBaseDesign.TensileStressAreas[(int)d];
            double alphaV = g.BoltGrade == BoltGrade.Grade8_8 ? 0.6 : 0.5;
            double fv = alphaV * fub * As / p.GammaM2;
            double t = Math.Min(g.PlateThicknessMm, s.FlangeThicknessMm);
            double fu = Math.Min(steel.UltimateStrength(g.PlateThicknessMm), steel.UltimateStrength(s.FlangeThicknessMm));
            double pMin = g.RowsMm.Zip(g.RowsMm.Skip(1), (a, b) => b - a).DefaultIfEmpty(3 * d0).Min();
            double e2 = Math.Min((g.PlateWidthMm - g.GaugeMm) / 2, (s.WidthMm - g.GaugeMm) / 2);
            double k1 = Math.Min(Math.Min(2.8 * e2 / d0 - 1.7, 1.4 * g.GaugeMm / d0 - 1.7), 2.5);
            double alphaB = Math.Min(Math.Min(fub / fu, 1.0), Math.Min(pMin / (3 * d0) - 0.25, g.RowsMm[0] / (3 * d0)));
            double fb = Math.Max(0, k1 * alphaB * fu * d * t / p.GammaM2);

            double npl = g.Rafter.AreaMm2 * steel.YieldStrength(g.Rafter.FlangeThicknessMm) / p.GammaM0;
            double njTension = r.HoggingRows.Sum(x => x.ResistanceKN) * 1e3;
            double njCompression = 2 * fcHog;

            double fvwd = steel.UltimateStrength(g.Rafter.FlangeThicknessMm) / Math.Sqrt(3) / (ColumnBaseDesign.BetaW(g.Grade) * p.GammaM2);
            var worst = new Dictionary<string, CheckResult>();
            foreach (var a in list)
            {
                bool hog = a.MomentKNm >= 0;
                double m = Math.Abs(a.MomentKNm);
                double mj = hog ? mjHog : mjSag;
                var bending = New("6.2.7.2", "M_j,Ed <= M_j,Rd = somme h_r F_tr,Rd",
                                  hog ? "Moment resistant de l'assemblage (haut de la traverse tendu)" : "Moment resistant de l'assemblage (moment inverse, jarret tendu)", a.Combination)
                    .WithInput("Effort de compression limite", Quantity.Force((hog ? fcHog : 0) / 1e3))
                    .Verify(Quantity.Moment(m), Quantity.Moment(mj));
                Keep(worst, bending);

                double n = a.AxialKN * 1e3;
                if (Math.Abs(n) > 0.05 * npl)
                {
                    double nj = n > 0 ? njCompression : njTension;
                    var inter = New("6.2.7.1(3)", "M_j,Ed / M_j,Rd + N_j,Ed / N_j,Rd <= 1", "Interaction moment - effort normal de l'assemblage", a.Combination);
                    inter.Demand = Quantity.Ratio(m / mj + Math.Abs(n) / nj);
                    inter.Resistance = Quantity.Ratio(1);
                    inter.Utilization = inter.Demand.Value;
                    inter.Status = inter.Utilization <= 1 ? CheckStatus.Pass : CheckStatus.Fail;
                    inter.Comment = "N_j,Rd pris egal a " + (n > 0 ? "2 F_c,Rd (contact des deux semelles)" : "la somme des rangees tendues") + " : simplification prudente.";
                    Keep(worst, inter);
                }

                // Effort tranchant : chaque boulon, avec la traction qu'il porte (tableau 3.4).
                double ratio = mj > 0 ? Math.Min(1, m / mj) : 1;
                var rowsUsed = hog ? r.HoggingRows : r.SaggingRows;
                double shearCapacity = 0;
                foreach (double y in g.RowsMm)
                {
                    var used = rowsUsed.FirstOrDefault(x => Math.Abs(x.DepthMm - y) < 1e-6);
                    double ftBolt = used == null ? 0 : used.ResistanceKN * 1e3 * ratio / 2;
                    double fvAvail = fv * Math.Max(0, 1 - ftBolt / (1.4 * ft));
                    shearCapacity += 2 * Math.Min(fvAvail, fb);
                }
                Keep(worst, New("3.6.1, tab. 3.4", "V_Ed <= somme min(F_v,Rd (1 - F_t,Ed / 1,4 F_t,Rd) ; F_b,Rd)", "Effort tranchant repris par les boulons", a.Combination)
                    .WithInput("F_v,Rd par boulon", Quantity.Force(fv / 1e3)).WithInput("F_b,Rd par boulon", Quantity.Force(fb / 1e3))
                    .Verify(Quantity.Force(Math.Abs(a.ShearKN)), Quantity.Force(shearCapacity / 1e3)));

                // Cordons de l'ame : traction des rangees dans l'ame et effort tranchant.
                double webLength = 2 * (g.DepthAtFaceMm - 2 * g.Rafter.FlangeThicknessMm);
                double webTension = rowsUsed.Where(x => x.DepthMm > g.TopFlangeBottomY).Select(x => x.ResistanceKN * 1e3 * ratio / (2 * Math.Max(1, PitchAround(g, x.DepthMm)))).DefaultIfEmpty(0).Max();
                double vw = Math.Abs(a.ShearKN) * 1e3 / webLength;
                Keep(worst, New("4.5.3.3", "F_w,Ed <= f_vw,d a", "Cordons de l'ame de la traverse et du jarret", a.Combination)
                    .WithInput("a", Quantity.Length(g.WebWeldMm))
                    .Verify(new Quantity(Math.Sqrt(webTension * webTension + vw * vw), "N/mm", 0), new Quantity(fvwd * g.WebWeldMm, "N/mm", 0)));
            }
            r.Checks.AddRange(worst.Values);

            // Cordons des semelles a pleine resistance.
            var rf = g.Rafter;
            double flangeForce = rf.WidthMm * rf.FlangeThicknessMm * steel.YieldStrength(rf.FlangeThicknessMm) / p.GammaM0;
            double flangeLength = 2 * rf.WidthMm - rf.WebThicknessMm - 2 * rf.RootRadiusMm;
            r.Checks.Add(New("4.5.3.3", "b t_f f_y / L_w <= f_vw,d a (pleine resistance)", "Cordons des semelles sur la platine", null)
                .WithInput("a", Quantity.Length(g.FlangeWeldMm))
                .Verify(new Quantity(flangeForce / flangeLength, "N/mm", 0), new Quantity(fvwd * g.FlangeWeldMm, "N/mm", 0)));

            // Elancement du panneau d'ame, 6.2.6.1(1).
            double dc = s.HeightMm - 2 * (s.FlangeThicknessMm + s.RootRadiusMm);
            r.Checks.Add(New("6.2.6.1(1)", "d_c / t_w <= 69 epsilon", "Elancement du panneau d'ame du poteau", null)
                .Verify(Quantity.Ratio(dc / s.WebThicknessMm), Quantity.Ratio(69 * eps)));

            r.Notes.Add(string.Format(System.Globalization.CultureInfo.InvariantCulture,
                "Moment negatif : compression limitee a {0:F0} kN par {1} ; panneau d'ame V_wp,Rd = {2:F0} kN.", fcHog / 1e3, fcHogName, vwp / 1e3));
            r.Notes.Add("alpha des tableaux 6.4 et 6.6 pris egal a 4,45 (borne inferieure de la figure 6.11) : prudent.");
            r.Notes.Add("Boulons non precontraints, categorie A en cisaillement et E en traction ; trous a jeu normal.");
            return r;
        }

        private static double PitchAround(EavesJointGeometry g, double y)
        {
            var rows = g.RowsMm;
            int i = rows.FindIndex(v => Math.Abs(v - y) < 1e-6);
            double above = i > 0 ? y - rows[i - 1] : 2 * g.BoltDiameterMm;
            double below = i < rows.Count - 1 ? rows[i + 1] - y : 2 * g.BoltDiameterMm;
            return (above + below) / 2;
        }

        // -------------------------------------------------------- dimensionnement

        /// <summary>Proportions courantes d'un jarret pour un diametre, un nombre de rangees et une epaisseur.</summary>
        public static EavesJointGeometry Proportion(SteelSection column, SteelSection rafter, SteelGrade grade, double pitchDeg,
                                                    double haunchDepth, double haunchLength, BoltGrade boltGrade,
                                                    double d, int innerRows, double tp, bool tensionStiffener)
        {
            double d0 = ColumnBaseDesign.HoleDiameter(d);
            // Cordons de semelle a pleine resistance (methode simplifiee 4.5.3.3).
            var st = new StructuralSteel(grade);
            double fvwd = st.UltimateStrength(rafter.FlangeThicknessMm) / Math.Sqrt(3) / (ColumnBaseDesign.BetaW(grade) * 1.25);
            double flangeLength = 2 * rafter.WidthMm - rafter.WebThicknessMm - 2 * rafter.RootRadiusMm;
            double af = Math.Max(5, Math.Ceiling(rafter.WidthMm * rafter.FlangeThicknessMm * st.YieldStrength(rafter.FlangeThicknessMm) / (flangeLength * fvwd)));
            double aw = Math.Max(4, Math.Ceiling(0.5 * rafter.WebThicknessMm));
            double gauge = Math.Ceiling((Math.Max(rafter.WebThicknessMm, column.WebThicknessMm) + 2 * (aw * Math.Sqrt(2) + 1.3 * d + 5)) / 10) * 10;
            double clear = Math.Ceiling((af * Math.Sqrt(2) + 1.5 * d) / 5) * 5;
            double ex = Math.Ceiling(1.5 * d0 / 5) * 5;
            double pitch = Math.Ceiling(3 * d0 / 5) * 5;
            double ts = new[] { 8.0, 10, 12, 15, 20, 25 }.First(x => x >= Math.Min(rafter.FlangeThicknessMm, 25));
            var g = new EavesJointGeometry
            {
                Column = column, Rafter = rafter, Grade = grade, PitchDeg = pitchDeg,
                HaunchDepthMm = haunchDepth, HaunchLengthMm = haunchLength,
                PlateThicknessMm = tp, BoltDiameterMm = d, BoltGrade = boltGrade, GaugeMm = gauge,
                PlateWidthMm = Math.Ceiling(Math.Max(rafter.WidthMm, gauge + 2 * 1.5 * d0) / 10) * 10,
                TopExtensionMm = ex + clear, BottomExtensionMm = 20,
                CompressionStiffener = true, TensionStiffener = tensionStiffener, StiffenerThicknessMm = ts,
                FlangeWeldMm = af, WebWeldMm = aw
            };
            g.RowsMm.Add(ex);
            // Cotes de fabrication au millimetre, arrondies en s'eloignant des semelles.
            double y = Math.Ceiling(g.TopFlangeBottomY + clear);
            for (int i = 0; i < innerRows; i++) { g.RowsMm.Add(y); y += pitch; }
            // Rangee basse, au-dessus de la semelle du jarret : effort tranchant et moment inverse.
            double bottom = Math.Floor(g.HaunchFlangeTopY - clear);
            if (bottom - g.RowsMm.Last() >= 2.2 * d0) g.RowsMm.Add(bottom);
            // Les rangees ne doivent pas tomber sur la semelle intermediaire : on les decale sous elle.
            if (haunchDepth > 0)
            {
                double top = g.IntermediateFlangeCentreY - g.RafterFlangeVerticalMm / 2 - d;
                double low = g.IntermediateFlangeCentreY + g.RafterFlangeVerticalMm / 2 + d;
                for (int i = 0; i < g.RowsMm.Count; i++)
                    if (g.RowsMm[i] > top && g.RowsMm[i] < low) g.RowsMm[i] = Math.Ceiling(low + 5);
            }
            g.RowsMm = g.RowsMm.Distinct().OrderBy(v => v).ToList();
            return g;
        }

        /// <summary>
        /// Dimensionne le jarret : plus petit diametre, moins de rangees, platine la plus mince,
        /// raidisseur tendu seulement s'il est necessaire. Rend la meilleure solution valable ou,
        /// a defaut, la moins sollicitee.
        /// </summary>
        public static EavesJointResult Size(SteelSection column, SteelSection rafter, SteelGrade grade, double pitchDeg,
                                            double haunchDepth, double haunchLength, BoltGrade boltGrade,
                                            IEnumerable<EavesJointAction> actions, Ec3Parameters p = null)
        {
            var list = actions.ToList();
            EavesJointResult best = null, fallback = null;
            double bestCost = double.MaxValue;
            // Minimums constructifs : boulons M20, platine de 15 mm.
            foreach (int d in new[] { 20, 24, 27, 30 })
            foreach (int rows in new[] { 1, 2, 3 })
            foreach (bool stiff in new[] { false, true })
            foreach (double tp in new[] { 15.0, 20, 25, 30, 35, 40 })
            {
                var g = Proportion(column, rafter, grade, pitchDeg, haunchDepth, haunchLength, boltGrade, d, rows, tp, stiff);
                if (g.Validate().Count > 0) continue;
                var res = Check(g, list, p);
                if (fallback == null || res.MaxUtilization < fallback.MaxUtilization) fallback = res;
                if (!res.IsValid) continue;
                double cost = g.PlateMassKg + g.StiffenerMassKg + g.BoltCount * 0.4 * Math.Pow(d / 20.0, 2);
                if (cost < bestCost - 1e-9) { bestCost = cost; best = res; }
                break;
            }
            return best ?? fallback;
        }
    }
}

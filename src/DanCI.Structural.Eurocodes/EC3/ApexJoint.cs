using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using DanCI.Structural.Core.Results;
using DanCI.Structural.Core.Steel;
using static DanCI.Structural.Eurocodes.EC3.EavesJointDesign;

namespace DanCI.Structural.Eurocodes.EC3
{
    /// <summary>
    /// Assemblage de faitage : les deux traverses, coupees verticalement, portent chacune une
    /// platine d'about ; les deux platines identiques sont boulonnees l'une contre l'autre.
    /// Les cotes y sont mesurees VERTICALEMENT depuis le BAS de la platine, cote tendu sous
    /// les charges de gravite :
    /// <code>
    ///  y = 0              bas de la platine (debord inferieur E)
    ///  y = E              dessous de la semelle inferieure (du jarret de faitage s'il existe)
    ///  y = E + D          dessus de la semelle superieure, D = h_r / cos a + d_h
    ///  y = E + D + E_t    haut de la platine
    /// </code>
    /// </summary>
    public sealed class ApexJointGeometry
    {
        public SteelSection Rafter { get; set; }
        public SteelGrade Grade { get; set; } = SteelGrade.S235;
        public double PitchDeg { get; set; } = 10;

        /// <summary>Jarret de faitage : hauteur verticale ajoutee sous les traverses (0 = aucun).</summary>
        public double HaunchDepthMm { get; set; }

        public double PlateThicknessMm { get; set; } = 15;
        public double PlateWidthMm { get; set; }
        public double BottomExtensionMm { get; set; }
        public double TopExtensionMm { get; set; } = 15;

        public double BoltDiameterMm { get; set; } = 20;
        public BoltGrade BoltGrade { get; set; } = BoltGrade.Grade8_8;
        public double GaugeMm { get; set; }

        /// <summary>Hauteurs des rangees (deux boulons chacune) depuis le bas de la platine.</summary>
        public List<double> RowsMm { get; set; } = new List<double>();

        public double FlangeWeldMm { get; set; } = 8;
        public double WebWeldMm { get; set; } = 5;

        // --- Grandeurs derivees ---

        public double CosPitch => Math.Cos(PitchDeg * Math.PI / 180);
        public double RafterDepthVerticalMm => Rafter.HeightMm / CosPitch;
        public double RafterFlangeVerticalMm => Rafter.FlangeThicknessMm / CosPitch;
        public double DepthMm => RafterDepthVerticalMm + HaunchDepthMm;
        public double PlateDepthMm => BottomExtensionMm + DepthMm + TopExtensionMm;
        public double BottomFlangeThicknessMm => HaunchDepthMm > 0 ? Rafter.FlangeThicknessMm : RafterFlangeVerticalMm;
        public double BottomFlangeInnerY => BottomExtensionMm + BottomFlangeThicknessMm;
        public double BottomFlangeCentreY => BottomExtensionMm + BottomFlangeThicknessMm / 2;
        public double TopFlangeInnerY => BottomExtensionMm + DepthMm - RafterFlangeVerticalMm;
        public double TopFlangeCentreY => BottomExtensionMm + DepthMm - RafterFlangeVerticalMm / 2;
        public double IntermediateFlangeCentreY => BottomExtensionMm + HaunchDepthMm + RafterFlangeVerticalMm / 2;

        public int BoltCount => 2 * RowsMm.Count;

        /// <summary>Masse des deux platines (kg).</summary>
        public double PlatesMassKg => 2 * PlateDepthMm * PlateWidthMm * PlateThicknessMm * 1e-9 * StructuralSteel.DensityKgPerM3;

        public string Description =>
            string.Format(CultureInfo.InvariantCulture,
                "2 platines {0:0} x {1:0} x {2:0} mm, {3} boulons M{4:0} classe {5}{6}",
                PlateDepthMm, PlateWidthMm, PlateThicknessMm, BoltCount, BoltDiameterMm,
                BoltGrade == BoltGrade.Grade8_8 ? "8.8" : "10.9",
                HaunchDepthMm > 0 ? string.Format(CultureInfo.InvariantCulture, ", jarret de faitage {0:0} mm", HaunchDepthMm) : string.Empty);

        public ApexJointGeometry Clone()
        {
            var c = (ApexJointGeometry)MemberwiseClone();
            c.RowsMm = new List<double>(RowsMm);
            return c;
        }

        public List<string> Validate()
        {
            var errors = new List<string>();
            if (Rafter == null) { errors.Add("Profile de traverse manquant."); return errors; }
            double d0 = ColumnBaseDesign.HoleDiameter(BoltDiameterMm);
            if (!ColumnBaseDesign.TensileStressAreas.ContainsKey((int)BoltDiameterMm)) errors.Add("Diametre de boulon non tabule.");
            if (PlateThicknessMm <= 0 || PlateThicknessMm > 40) errors.Add("Epaisseur de platine hors de ]0 ; 40] mm.");
            if (PlateWidthMm < Rafter.WidthMm) errors.Add("Platine plus etroite que la traverse.");
            if (RowsMm.Count < 2) errors.Add("Au moins deux rangees de boulons.");
            if (GaugeMm < Rafter.WebThicknessMm + 2 * BoltDiameterMm) errors.Add("Entraxe des boulons trop faible : pas de place pour le serrage le long de l'ame.");
            if ((PlateWidthMm - GaugeMm) / 2 < 1.2 * d0) errors.Add("Pince laterale < 1,2 d_0 (tableau 3.3).");
            var rows = RowsMm.OrderBy(y => y).ToList();
            for (int i = 1; i < rows.Count; i++)
                if (rows[i] - rows[i - 1] < 2.2 * d0) errors.Add("Pince entre rangees < 2,2 d_0 (tableau 3.3).");
            if (rows.Count > 0 && (rows[0] < 1.2 * d0 || PlateDepthMm - rows.Last() < 1.2 * d0)) errors.Add("Pince en bord de platine < 1,2 d_0.");
            double clear = BoltDiameterMm;
            foreach (double y in rows)
            {
                bool hitsBottom = y > BottomExtensionMm - clear && y < BottomFlangeInnerY + clear;
                bool hitsTop = y > TopFlangeInnerY - clear && y < BottomExtensionMm + DepthMm + clear;
                bool hitsMiddle = HaunchDepthMm > 0 && Math.Abs(y - IntermediateFlangeCentreY) < RafterFlangeVerticalMm / 2 + clear;
                if (hitsBottom || hitsTop || hitsMiddle) errors.Add("Une rangee de boulons tombe sur une semelle.");
            }
            return errors.Distinct().ToList();
        }
    }

    /// <summary>Sollicitation du faitage (kN, kN.m).</summary>
    public sealed class ApexJointAction
    {
        public string Combination { get; set; }

        /// <summary>Moment, positif quand il tend le BAS des traverses (cas courant sous gravite).</summary>
        public double MomentKNm { get; set; }

        /// <summary>Effort normal des traverses, positif en compression.</summary>
        public double AxialKN { get; set; }

        public double ShearKN { get; set; }
    }

    public sealed class ApexJointResult
    {
        public ApexJointGeometry Geometry { get; set; }
        public List<CheckResult> Checks { get; } = new List<CheckResult>();
        public List<string> Notes { get; } = new List<string>();
        public List<BoltRowResistance> GravityRows { get; } = new List<BoltRowResistance>();
        public List<BoltRowResistance> UpliftRows { get; } = new List<BoltRowResistance>();
        public double MjRdGravityKNm { get; set; }
        public double MjRdUpliftKNm { get; set; }
        public double CompressionLimitKN { get; set; }

        public bool IsValid => Checks.All(c => c.Status != CheckStatus.Fail);

        public double MaxUtilization => Checks.Where(c => c.Status != CheckStatus.NotApplicable && !double.IsNaN(c.Utilization))
                                              .Select(c => c.Utilization).DefaultIfEmpty(0).Max();
    }

    /// <summary>
    /// Faitage boulonne par platines d'about, EN 1993-1-8:2005 (NF EN 1993-1-8/NA), 6.2.7.2.
    /// Les deux platines etant identiques, chaque rangee est limitee par la platine en flexion
    /// (troncon en T, tableau 6.6, rangees seules et en groupes), les boulons et le
    /// poinconnement, et l'ame de la traverse en traction (6.2.6.8) ; la compression par la
    /// semelle comprimee et l'ame de la traverse (6.2.6.7). Moment resistant dans les deux sens.
    /// </summary>
    public static class ApexJointDesign
    {
        public const string Code = EavesJointDesign.Code;

        private static double Ft(ApexJointGeometry g, Ec3Parameters p) =>
            0.9 * BoltStrengths(g.BoltGrade).fub * ColumnBaseDesign.TensileStressAreas[(int)g.BoltDiameterMm] / p.GammaM2;

        /// <summary>Semelle et ame comprimees de la traverse (eventuellement a jarret), 6.2.6.7 (N).</summary>
        public static double BeamCompression(ApexJointGeometry g, bool gravity, Ec3Parameters p)
        {
            var r = g.Rafter;
            double fy = new StructuralSteel(g.Grade).YieldStrength(r.FlangeThicknessMm);
            double e = g.BottomExtensionMm;
            var rects = new List<(double y0, double y1, double b)>
            {
                (e, g.BottomFlangeInnerY, r.WidthMm),
                (g.BottomFlangeInnerY, g.TopFlangeInnerY, r.WebThicknessMm),
                (g.TopFlangeInnerY, e + g.DepthMm, r.WidthMm)
            };
            if (g.HaunchDepthMm > 0)
                rects.Add((g.IntermediateFlangeCentreY - g.RafterFlangeVerticalMm / 2, g.IntermediateFlangeCentreY + g.RafterFlangeVerticalMm / 2,
                           r.WidthMm - r.WebThicknessMm));
            double area = rects.Sum(x => (x.y1 - x.y0) * x.b);
            double lo = e, hi = e + g.DepthMm;
            for (int i = 0; i < 60; i++)
            {
                double mid = (lo + hi) / 2;
                double below = rects.Sum(x => Math.Max(0, Math.Min(x.y1, mid) - x.y0) * x.b);
                if (below < area / 2) lo = mid; else hi = mid;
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
            double tfc = gravity ? g.RafterFlangeVerticalMm : g.BottomFlangeThicknessMm;
            double fc = wpl * fy / p.GammaM0 / (g.DepthMm - tfc);
            if (g.DepthMm > 600) fc = Math.Min(fc, r.WidthMm * r.FlangeThicknessMm * fy / p.GammaM0 / 0.8);
            return fc;
        }

        /// <summary>Moment resistant (kN.m) et efforts des rangees ; gravity = bas tendu.</summary>
        private static double Distribute(ApexJointGeometry g, bool gravity, Ec3Parameters p, List<BoltRowResistance> output, out double fcLimit)
        {
            var steel = new StructuralSteel(g.Grade);
            double fy = steel.YieldStrength(g.PlateThicknessMm), fu = steel.UltimateStrength(g.PlateThicknessMm);
            double weldF = 0.8 * g.FlangeWeldMm * Math.Sqrt(2), weldW = 0.8 * g.WebWeldMm * Math.Sqrt(2);
            double top = g.BottomExtensionMm + g.DepthMm;
            double yc = gravity ? g.TopFlangeCentreY : g.BottomFlangeCentreY;
            var rows = g.RowsMm.Select(y => new Row { Y = y, H = gravity ? yc - y : y - yc })
                               .Where(r => r.H > 0).OrderByDescending(r => r.H).ToList();

            var flanges = new List<double> { g.BottomFlangeCentreY, g.TopFlangeCentreY };
            if (g.HaunchDepthMm > 0) flanges.Add(g.IntermediateFlangeCentreY);
            var ep = new Component
            {
                Name = "platine", T = g.PlateThicknessMm, Fy = fy, Fu = fu, IsPlate = true,
                M = (g.GaugeMm - g.Rafter.WebThicknessMm) / 2 - weldW,
                E = (g.PlateWidthMm - g.GaugeMm) / 2, Stiffeners = flanges
            };
            Func<Row, bool> outside = r => gravity ? r.Y < g.BottomExtensionMm : r.Y > top;
            double ftEff = Math.Min(Ft(g, p), PunchingShear(g.BoltDiameterMm, g.PlateThicknessMm, fu, p));
            var plateRows = rows.Where(r => !outside(r)).OrderBy(r => r.Y).ToList();

            var used = new List<double>();
            var result = new List<BoltRowResistance>();
            for (int k = 0; k < rows.Count; k++)
            {
                Row r = rows[k];
                var cand = new List<(double f, string name)>();
                if (outside(r))
                {
                    double mx = (gravity ? g.BottomExtensionMm - r.Y : r.Y - top) - weldF;
                    double ex = gravity ? r.Y : g.PlateDepthMm - r.Y;
                    double w = g.GaugeMm, e = ep.E, bp = g.PlateWidthMm;
                    double cp = Math.Min(2 * Math.PI * mx, Math.Min(Math.PI * mx + w, Math.PI * mx + 2 * e));
                    double nc = new[] { 4 * mx + 1.25 * ex, e + 2 * mx + 0.625 * ex, 0.5 * bp, 0.5 * w + 2 * mx + 0.625 * ex }.Min();
                    cand.Add((TStub(Math.Min(cp, nc), nc, mx, ex, ep.T, fy, 2, ftEff, p), "platine en flexion (debord)"));
                }
                else
                {
                    Role role = RoleOf(ep, plateRows, plateRows.IndexOf(r));
                    var (cp, nc) = Individual(role, ep.M, ep.E, double.PositiveInfinity);
                    double l1 = Math.Min(cp, nc);
                    cand.Add((TStub(l1, nc, ep.M, ep.E, ep.T, fy, 2, ftEff, p), "platine en flexion"));
                    cand.Add((l1 * g.Rafter.WebThicknessMm * fy / p.GammaM0, "ame de la traverse en traction"));
                }
                for (int j = k - 1; j >= 0; j--)
                {
                    var group = rows.Skip(j).Take(k - j + 1).ToList();
                    if (group.Any(outside) || !group.Zip(group.Skip(1), (a, b) => SameZone(ep, a.Y, b.Y)).All(x => x)) continue;
                    double previous = used.Skip(j).Take(k - j).Sum();
                    var (cp, nc) = GroupLeff(ep, plateRows, group);
                    double l1 = Math.Min(cp, nc);
                    cand.Add((TStub(l1, nc, ep.M, ep.E, ep.T, fy, 2 * group.Count, ftEff, p) - previous, "platine (groupe de " + group.Count + " rangees)"));
                    cand.Add((l1 * g.Rafter.WebThicknessMm * fy / p.GammaM0 - previous, "ame de la traverse en traction (groupe)"));
                }
                var min = cand.OrderBy(c => c.f).First();
                double f = Math.Max(0, min.f);
                used.Add(f);
                result.Add(new BoltRowResistance { DepthMm = r.Y, LeverMm = r.H, ResistanceKN = f / 1e3, GoverningComponent = min.name });
            }

            fcLimit = BeamCompression(g, gravity, p);
            double excess = result.Sum(x => x.ResistanceKN) * 1e3 - fcLimit;
            for (int i = result.Count - 1; i >= 0 && excess > 0; i--)
            {
                double cut = Math.Min(excess, result[i].ResistanceKN * 1e3);
                result[i].ResistanceKN -= cut / 1e3;
                result[i].GoverningComponent = "limitee par la semelle comprimee de la traverse (6.2.6.7)";
                excess -= cut;
            }
            double ft = Ft(g, p);
            for (int x = 0; x < result.Count; x++)
            {
                if (result[x].ResistanceKN * 1e3 <= 1.9 * ft) continue;
                for (int r = x + 1; r < result.Count; r++)
                {
                    double cap = result[x].ResistanceKN * result[r].LeverMm / result[x].LeverMm;
                    if (result[r].ResistanceKN > cap)
                    {
                        result[r].ResistanceKN = cap;
                        result[r].GoverningComponent = "distribution triangulaire (6.2.7.2(9))";
                    }
                }
            }
            output.AddRange(result);
            return result.Sum(x => x.ResistanceKN * x.LeverMm) / 1e3;
        }

        private static CheckResult New(string clause, string equation, string description, string combo) =>
            new CheckResult { Code = Code, Clause = clause, Equation = equation, Description = description, GoverningCombination = combo };

        public static ApexJointResult Check(ApexJointGeometry geometry, IEnumerable<ApexJointAction> actions, Ec3Parameters p = null)
        {
            p = p ?? Ec3Parameters.France;
            var g = geometry.Clone();
            g.RowsMm = g.RowsMm.OrderBy(y => y).ToList();
            var r = new ApexJointResult { Geometry = g };
            var errors = g.Validate();
            if (errors.Count > 0)
            {
                foreach (string e in errors)
                    r.Checks.Add(new CheckResult { Code = Code, Clause = "-", Description = "Geometrie du faitage : " + e, Status = CheckStatus.Fail, Utilization = double.NaN });
                return r;
            }

            double mjG = Distribute(g, true, p, r.GravityRows, out double fcG);
            double mjU = Distribute(g, false, p, r.UpliftRows, out _);
            r.MjRdGravityKNm = mjG;
            r.MjRdUpliftKNm = mjU;
            r.CompressionLimitKN = fcG / 1e3;

            var steel = new StructuralSteel(g.Grade);
            double ft = Ft(g, p);
            var (_, fub) = BoltStrengths(g.BoltGrade);
            double d = g.BoltDiameterMm, d0 = ColumnBaseDesign.HoleDiameter(d);
            double As = ColumnBaseDesign.TensileStressAreas[(int)d];
            double fv = (g.BoltGrade == BoltGrade.Grade8_8 ? 0.6 : 0.5) * fub * As / p.GammaM2;
            double fu = steel.UltimateStrength(g.PlateThicknessMm);
            double pMin = g.RowsMm.Zip(g.RowsMm.Skip(1), (a, b) => b - a).DefaultIfEmpty(3 * d0).Min();
            double e2 = (g.PlateWidthMm - g.GaugeMm) / 2;
            double k1 = Math.Min(Math.Min(2.8 * e2 / d0 - 1.7, 1.4 * g.GaugeMm / d0 - 1.7), 2.5);
            double alphaB = Math.Min(Math.Min(fub / fu, 1.0), Math.Min(pMin / (3 * d0) - 0.25, Math.Min(g.RowsMm[0], g.PlateDepthMm - g.RowsMm.Last()) / (3 * d0)));
            double fb = Math.Max(0, k1 * alphaB * fu * d * g.PlateThicknessMm / p.GammaM2);
            double npl = g.Rafter.AreaMm2 * steel.YieldStrength(g.Rafter.FlangeThicknessMm) / p.GammaM0;
            double fvwd = steel.UltimateStrength(g.Rafter.FlangeThicknessMm) / Math.Sqrt(3) / (ColumnBaseDesign.BetaW(g.Grade) * p.GammaM2);

            var worst = new Dictionary<string, CheckResult>();
            void Keep(CheckResult c)
            {
                string key = c.Clause + "|" + c.Description;
                if (!worst.TryGetValue(key, out var old) || c.Utilization > old.Utilization) worst[key] = c;
            }

            foreach (var a in actions)
            {
                bool gravity = a.MomentKNm >= 0;
                double m = Math.Abs(a.MomentKNm);
                double mj = gravity ? mjG : mjU;
                Keep(New("6.2.7.2", "M_j,Ed <= M_j,Rd = somme h_r F_tr,Rd",
                         gravity ? "Moment resistant du faitage (bas des traverses tendu)" : "Moment resistant du faitage (moment inverse, haut tendu)", a.Combination)
                    .Verify(Quantity.Moment(m), Quantity.Moment(mj)));

                double n = a.AxialKN * 1e3;
                if (Math.Abs(n) > 0.05 * npl)
                {
                    double nj = n > 0 ? 2 * fcG : (r.GravityRows.Concat(r.UpliftRows).GroupBy(x => x.DepthMm).Sum(x => x.Min(y => y.ResistanceKN)) * 1e3);
                    var inter = New("6.2.7.1(3)", "M_j,Ed / M_j,Rd + N_j,Ed / N_j,Rd <= 1", "Interaction moment - effort normal du faitage", a.Combination);
                    inter.Demand = Quantity.Ratio(m / mj + Math.Abs(n) / nj);
                    inter.Resistance = Quantity.Ratio(1);
                    inter.Utilization = inter.Demand.Value;
                    inter.Status = inter.Utilization <= 1 ? CheckStatus.Pass : CheckStatus.Fail;
                    inter.Comment = "N_j,Rd pris egal a " + (n > 0 ? "2 F_c,Rd" : "la somme des rangees") + " : simplification prudente.";
                    Keep(inter);
                }

                double ratio = mj > 0 ? Math.Min(1, m / mj) : 1;
                var rowsUsed = gravity ? r.GravityRows : r.UpliftRows;
                double capacity = 0;
                foreach (double y in g.RowsMm)
                {
                    var u = rowsUsed.FirstOrDefault(x => Math.Abs(x.DepthMm - y) < 1e-6);
                    double ftBolt = u == null ? 0 : u.ResistanceKN * 1e3 * ratio / 2;
                    capacity += 2 * Math.Min(fv * Math.Max(0, 1 - ftBolt / (1.4 * ft)), fb);
                }
                Keep(New("3.6.1, tab. 3.4", "V_Ed <= somme min(F_v,Rd (1 - F_t,Ed / 1,4 F_t,Rd) ; F_b,Rd)", "Effort tranchant repris par les boulons du faitage", a.Combination)
                    .WithInput("F_v,Rd par boulon", Quantity.Force(fv / 1e3)).WithInput("F_b,Rd par boulon", Quantity.Force(fb / 1e3))
                    .Verify(Quantity.Force(Math.Abs(a.ShearKN)), Quantity.Force(capacity / 1e3)));

                double webLength = 2 * (g.DepthMm - 2 * g.Rafter.FlangeThicknessMm);
                double webTension = rowsUsed.Where(x => x.DepthMm > g.BottomFlangeInnerY && x.DepthMm < g.TopFlangeInnerY)
                    .Select(x => x.ResistanceKN * 1e3 * ratio / (2 * Tributary(g, x.DepthMm))).DefaultIfEmpty(0).Max();
                double vw = Math.Abs(a.ShearKN) * 1e3 / webLength;
                Keep(New("4.5.3.3", "F_w,Ed <= f_vw,d a", "Cordons de l'ame sur les platines de faitage", a.Combination)
                    .WithInput("a", Quantity.Length(g.WebWeldMm))
                    .Verify(new Quantity(Math.Sqrt(webTension * webTension + vw * vw), "N/mm", 0), new Quantity(fvwd * g.WebWeldMm, "N/mm", 0)));
            }
            r.Checks.AddRange(worst.Values);

            var rf = g.Rafter;
            double flangeForce = rf.WidthMm * rf.FlangeThicknessMm * steel.YieldStrength(rf.FlangeThicknessMm) / p.GammaM0;
            double flangeLength = 2 * rf.WidthMm - rf.WebThicknessMm - 2 * rf.RootRadiusMm;
            r.Checks.Add(New("4.5.3.3", "b t_f f_y / L_w <= f_vw,d a (pleine resistance)", "Cordons des semelles sur les platines de faitage", null)
                .WithInput("a", Quantity.Length(g.FlangeWeldMm))
                .Verify(new Quantity(flangeForce / flangeLength, "N/mm", 0), new Quantity(fvwd * g.FlangeWeldMm, "N/mm", 0)));

            r.Notes.Add(string.Format(CultureInfo.InvariantCulture,
                "Deux platines identiques : chaque rangee est limitee par une platine, ses boulons et l'ame tendue ; compression limitee a {0:F0} kN par la semelle comprimee (6.2.6.7).", fcG / 1e3));
            r.Notes.Add("alpha des tableaux 6.6 pris egal a 4,45 (borne inferieure de la figure 6.11) : prudent.");
            r.Notes.Add("Boulons non precontraints, categorie A en cisaillement et E en traction ; trous a jeu normal.");
            return r;
        }

        /// <summary>Longueur de cordon d'ame affectee a une rangee : demi-distances aux rangees voisines, bornees par les semelles.</summary>
        private static double Tributary(ApexJointGeometry g, double y)
        {
            double lo = g.BottomFlangeInnerY, hi = g.TopFlangeInnerY;
            double below = g.RowsMm.Where(v => v < y - 1e-6).Select(v => Math.Max(v, lo)).DefaultIfEmpty(lo).Max();
            double above = g.RowsMm.Where(v => v > y + 1e-6).Select(v => Math.Min(v, hi)).DefaultIfEmpty(hi).Min();
            return Math.Max(2 * g.BoltDiameterMm, (Math.Min(above, hi) - Math.Max(below, lo)) / 2);
        }

        /// <summary>Proportions courantes : debord inferieur avec une rangee, rangees au-dessus de la semelle tendue, rangee haute.</summary>
        public static ApexJointGeometry Proportion(SteelSection rafter, SteelGrade grade, double pitchDeg, double haunchDepth,
                                                   BoltGrade boltGrade, double d, int innerRows, double tp)
        {
            var st = new StructuralSteel(grade);
            double fvwd = st.UltimateStrength(rafter.FlangeThicknessMm) / Math.Sqrt(3) / (ColumnBaseDesign.BetaW(grade) * 1.25);
            double flangeLength = 2 * rafter.WidthMm - rafter.WebThicknessMm - 2 * rafter.RootRadiusMm;
            double af = Math.Max(5, Math.Ceiling(rafter.WidthMm * rafter.FlangeThicknessMm * st.YieldStrength(rafter.FlangeThicknessMm) / (flangeLength * fvwd)));
            double aw = Math.Max(4, Math.Ceiling(rafter.WebThicknessMm * st.YieldStrength(rafter.FlangeThicknessMm) / (2 * fvwd)));
            double d0 = ColumnBaseDesign.HoleDiameter(d);
            double gauge = Math.Ceiling((rafter.WebThicknessMm + 2 * (aw * Math.Sqrt(2) + 1.3 * d + 5)) / 10) * 10;
            double clear = Math.Ceiling((af * Math.Sqrt(2) + 1.5 * d) / 5) * 5;
            double ex = Math.Ceiling(1.5 * d0 / 5) * 5;
            double pitch = Math.Ceiling(3 * d0 / 5) * 5;
            var g = new ApexJointGeometry
            {
                Rafter = rafter, Grade = grade, PitchDeg = pitchDeg, HaunchDepthMm = haunchDepth,
                PlateThicknessMm = tp, BoltDiameterMm = d, BoltGrade = boltGrade, GaugeMm = gauge,
                PlateWidthMm = Math.Ceiling(Math.Max(rafter.WidthMm, gauge + 2 * 1.5 * d0) / 10) * 10,
                BottomExtensionMm = ex + clear, TopExtensionMm = 15, FlangeWeldMm = af, WebWeldMm = aw
            };
            g.RowsMm.Add(ex);
            double y = Math.Ceiling(g.BottomFlangeInnerY + clear);
            for (int i = 0; i < innerRows; i++) { g.RowsMm.Add(y); y += pitch; }
            double topRow = Math.Floor(g.TopFlangeInnerY - clear);
            if (topRow - g.RowsMm.Last() >= 2.2 * d0) g.RowsMm.Add(topRow);
            if (haunchDepth > 0)
            {
                double lo = g.IntermediateFlangeCentreY - g.RafterFlangeVerticalMm / 2 - d;
                double hi = g.IntermediateFlangeCentreY + g.RafterFlangeVerticalMm / 2 + d;
                for (int i = 0; i < g.RowsMm.Count; i++)
                    if (g.RowsMm[i] > lo && g.RowsMm[i] < hi) g.RowsMm[i] = Math.Ceiling(hi + 5);
            }
            g.RowsMm = g.RowsMm.Distinct().OrderBy(v => v).ToList();
            return g;
        }

        /// <summary>Plus petit diametre (M20 minimum), moins de rangees, platine la plus mince (15 mm minimum).</summary>
        public static ApexJointResult Size(SteelSection rafter, SteelGrade grade, double pitchDeg, double haunchDepth, BoltGrade boltGrade,
                                           IEnumerable<ApexJointAction> actions, Ec3Parameters p = null)
        {
            var list = actions.ToList();
            ApexJointResult best = null, fallback = null;
            double bestCost = double.MaxValue;
            foreach (int d in new[] { 20, 24, 27, 30 })
            foreach (int rows in new[] { 1, 2, 3 })
            foreach (double tp in new[] { 15.0, 20, 25, 30, 35, 40 })
            {
                var g = Proportion(rafter, grade, pitchDeg, haunchDepth, boltGrade, d, rows, tp);
                if (g.Validate().Count > 0) continue;
                var res = Check(g, list, p);
                if (fallback == null || res.MaxUtilization < fallback.MaxUtilization) fallback = res;
                if (!res.IsValid) continue;
                double cost = g.PlatesMassKg + g.BoltCount * 0.4 * Math.Pow(d / 20.0, 2);
                if (cost < bestCost - 1e-9) { bestCost = cost; best = res; }
                break;
            }
            return best ?? fallback;
        }
    }
}

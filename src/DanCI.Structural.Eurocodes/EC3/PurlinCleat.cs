using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using DanCI.Structural.Core.Results;
using DanCI.Structural.Core.Steel;

namespace DanCI.Structural.Eurocodes.EC3
{
    /// <summary>
    /// Echantignolle : plat soude sur la semelle superieure de la traverse, perpendiculaire au
    /// versant, contre l'extremite de la semelle inferieure de la panne. Une fourrure comble
    /// le debord de semelle de la panne ; les boulons traversent l'ame de la panne, la
    /// fourrure et le plat. Les deux pannes qui se rejoignent sur la traverse sont fixees au
    /// meme plat, chacune par une ou deux rangees de boulons.
    /// <para>Reperes : x le long des pannes (origine au milieu du plat), z perpendiculaire au
    /// versant depuis le dessus de la traverse.</para>
    /// </summary>
    public sealed class PurlinCleatGeometry
    {
        public SteelSection Purlin { get; set; }
        public SteelSection Rafter { get; set; }
        public SteelGrade Grade { get; set; } = SteelGrade.S235;
        public double PitchDeg { get; set; } = 10;

        public double PlateThicknessMm { get; set; } = 8;
        /// <summary>Largeur du plat, le long des pannes.</summary>
        public double WidthMm { get; set; }
        /// <summary>Hauteur du plat, perpendiculaire au versant.</summary>
        public double HeightMm { get; set; }
        public double WeldMm { get; set; } = 4;

        public double BoltDiameterMm { get; set; } = 12;
        public BoltGrade BoltGrade { get; set; } = BoltGrade.Grade8_8;
        /// <summary>Hauteurs des rangees au-dessus de la traverse (une rangee = un boulon par panne).</summary>
        public List<double> BoltHeightsMm { get; set; } = new List<double>();
        /// <summary>Distance des boulons au milieu du plat (un boulon de chaque cote).</summary>
        public double BoltOffsetMm { get; set; }
        /// <summary>Jeu entre les abouts des deux pannes.</summary>
        public double GapMm { get; set; } = 10;

        // --- Grandeurs derivees ---

        public int BoltCount => 2 * BoltHeightsMm.Count;
        public double PackingThicknessMm => (Purlin.WidthMm - Purlin.WebThicknessMm) / 2;
        public double PackingBottomMm => Purlin.FlangeThicknessMm + Purlin.RootRadiusMm;
        public double PackingTopMm => Math.Min(HeightMm, Purlin.HeightMm - Purlin.FlangeThicknessMm - Purlin.RootRadiusMm);
        public double EdgeToPurlinEndMm => BoltOffsetMm - GapMm / 2;
        public double EdgeToPlateSideMm => WidthMm / 2 - BoltOffsetMm;
        public double LeverMm => BoltHeightsMm.Count == 0 ? 0 : BoltHeightsMm.Average();
        public double GripMm => Purlin.WebThicknessMm + PackingThicknessMm + PlateThicknessMm;

        public double MassKg => (WidthMm * HeightMm * PlateThicknessMm + WidthMm * (PackingTopMm - PackingBottomMm) * PackingThicknessMm)
                                * 1e-9 * StructuralSteel.DensityKgPerM3;

        public string Description =>
            string.Format(CultureInfo.InvariantCulture,
                "Plat {0:0} x {1:0} x {2:0} mm, fourrure {3:0.#} mm, {4} boulons M{5:0} classe {6}, cordons a = {7:0} mm",
                HeightMm, WidthMm, PlateThicknessMm, PackingThicknessMm, BoltCount, BoltDiameterMm,
                BoltGrade == BoltGrade.Grade8_8 ? "8.8" : "10.9", WeldMm);

        public PurlinCleatGeometry Clone()
        {
            var c = (PurlinCleatGeometry)MemberwiseClone();
            c.BoltHeightsMm = new List<double>(BoltHeightsMm);
            return c;
        }

        public List<string> Validate()
        {
            var errors = new List<string>();
            if (Purlin == null || Rafter == null) { errors.Add("Profile de panne ou de traverse manquant."); return errors; }
            if (!ColumnBaseDesign.TensileStressAreas.ContainsKey((int)BoltDiameterMm)) errors.Add("Diametre de boulon non tabule.");
            double d0 = ColumnBaseDesign.HoleDiameter(BoltDiameterMm);
            if (BoltHeightsMm.Count < 1 || BoltHeightsMm.Count > 2) errors.Add("Une ou deux rangees de boulons par panne.");
            if (PlateThicknessMm <= 0) errors.Add("Epaisseur de plat nulle.");
            if (WeldMm < 3) errors.Add("Gorge de soudure inferieure a 3 mm (4.5.2(2)).");
            if (WidthMm > Rafter.WidthMm) errors.Add("Plat plus large que la semelle de la traverse.");
            if (HeightMm > Purlin.HeightMm) errors.Add("Plat plus haut que la panne : il generait la couverture.");
            if (EdgeToPurlinEndMm < 1.2 * d0) errors.Add("Pince au bout de la panne < 1,2 d_0 (tableau 3.3).");
            if (EdgeToPlateSideMm < 1.2 * d0) errors.Add("Pince laterale du plat < 1,2 d_0 (tableau 3.3).");
            var z = BoltHeightsMm.OrderBy(v => v).ToList();
            if (z.Count > 0)
            {
                if (z[0] - PackingBottomMm < 1.2 * d0) errors.Add("Boulon trop pres du conge inferieur de la panne.");
                if (Purlin.HeightMm - Purlin.FlangeThicknessMm - Purlin.RootRadiusMm - z.Last() < BoltDiameterMm)
                    errors.Add("Pas de place pour la tete du boulon sous la semelle superieure de la panne.");
                if (HeightMm - z.Last() < 1.2 * d0) errors.Add("Pince en haut du plat < 1,2 d_0.");
            }
            for (int i = 1; i < z.Count; i++)
                if (z[i] - z[i - 1] < 2.2 * d0) errors.Add("Pince entre rangees < 2,2 d_0.");
            return errors;
        }
    }

    /// <summary>Reaction des deux pannes sur une traverse intermediaire (kN).</summary>
    public sealed class PurlinCleatAction
    {
        public string Combination { get; set; }
        /// <summary>Composante perpendiculaire au versant, positive vers la traverse (negative en soulevement).</summary>
        public double NormalKN { get; set; }
        /// <summary>Composante parallele au versant, positive vers le bas de la pente.</summary>
        public double SlopeKN { get; set; }
    }

    public sealed class PurlinCleatResult
    {
        public PurlinCleatGeometry Geometry { get; set; }
        public List<CheckResult> Checks { get; } = new List<CheckResult>();
        public List<string> Notes { get; } = new List<string>();
        public bool IsValid => Checks.All(c => c.Status != CheckStatus.Fail);
        public double MaxUtilization => Checks.Where(c => c.Status != CheckStatus.NotApplicable && !double.IsNaN(c.Utilization))
                                              .Select(c => c.Utilization).DefaultIfEmpty(0).Max();
    }

    /// <summary>
    /// Echantignolle boulonnee, EN 1993-1-8 (NF EN 1993-1-8/NA) et EN 1993-1-1 pour le plat.
    /// La composante perpendiculaire au versant descendante passe par contact de la panne sur
    /// la traverse ; le soulevement cisaille les boulons. La composante parallele au versant
    /// est prise, de facon prudente, comme une traction des boulons (echantignolle cote amont
    /// possible), et elle flechit le plat en console depuis la soudure.
    /// </summary>
    public static class PurlinCleatDesign
    {
        public const string Code = "EN 1993-1-8:2005";

        private static CheckResult New(string clause, string equation, string description, string combo) =>
            new CheckResult { Code = Code, Clause = clause, Equation = equation, Description = description, GoverningCombination = combo };

        /// <summary>Coefficient de fourrure beta_p = 9d / (8d + 3 t_p) &lt;= 1, 3.6.1(12).</summary>
        public static double PackingFactor(double d, double tp) => tp > d / 3 ? Math.Min(1, 9 * d / (8 * d + 3 * tp)) : 1;

        public static PurlinCleatResult Check(PurlinCleatGeometry geometry, IEnumerable<PurlinCleatAction> actions, Ec3Parameters p = null)
        {
            p = p ?? Ec3Parameters.France;
            var g = geometry.Clone();
            g.BoltHeightsMm = g.BoltHeightsMm.OrderBy(v => v).ToList();
            var r = new PurlinCleatResult { Geometry = g };
            var errors = g.Validate();
            if (errors.Count > 0)
            {
                foreach (string e in errors)
                    r.Checks.Add(new CheckResult { Code = Code, Clause = "-", Description = "Geometrie de l'echantignolle : " + e, Status = CheckStatus.Fail, Utilization = double.NaN });
                return r;
            }

            var steel = new StructuralSteel(g.Grade);
            double t = g.PlateThicknessMm, b = g.WidthMm, a = g.WeldMm;
            double fy = steel.YieldStrength(t), fu = steel.UltimateStrength(t);
            double fuPurlin = steel.UltimateStrength(g.Purlin.WebThicknessMm);
            double d = g.BoltDiameterMm, d0 = ColumnBaseDesign.HoleDiameter(d);
            double As = ColumnBaseDesign.TensileStressAreas[(int)d];
            var (_, fub) = EavesJointDesign.BoltStrengths(g.BoltGrade);
            int n = g.BoltCount;

            double betaP = PackingFactor(d, g.PackingThicknessMm);
            double fv = 0.6 * fub * As / p.GammaM2 * betaP;
            double ft = 0.9 * fub * As / p.GammaM2;
            double bp = EavesJointDesign.PunchingShear(d, t, fu, p);
            double ftRd = Math.Min(ft, bp);

            // Pression diametrale, effort vers le haut (soulevement).
            var z = g.BoltHeightsMm;
            double pitch = z.Count > 1 ? z[1] - z[0] : double.PositiveInfinity;
            double alphaTop = Math.Min(Math.Min(fub / fu, 1), (g.HeightMm - z.Last()) / (3 * d0));
            double alphaInner = z.Count > 1 ? Math.Min(Math.Min(fub / fu, 1), pitch / (3 * d0) - 0.25) : alphaTop;
            double alphaPlate = Math.Min(alphaTop, alphaInner);
            double k1Plate = Math.Min(2.8 * g.EdgeToPlateSideMm / d0 - 1.7, 2.5);
            double fbPlate = k1Plate * alphaPlate * fu * d * t / p.GammaM2;
            double alphaWeb = Math.Min(Math.Min(fub / fuPurlin, 1), z.Count > 1 ? pitch / (3 * d0) - 0.25 : 1);
            double k1Web = Math.Min(2.8 * g.EdgeToPurlinEndMm / d0 - 1.7, 2.5);
            double fbWeb = k1Web * alphaWeb * fuPurlin * d * g.Purlin.WebThicknessMm / p.GammaM2;
            double fb = Math.Max(0, Math.Min(fbPlate, fbWeb));

            double mRd = b * t * t * fy / 4 / p.GammaM0;
            double nRd = b * t * fy / p.GammaM0;
            double vRd = b * t * fy / Math.Sqrt(3) / p.GammaM0;
            double lw = b - 2 * a;
            double fvwd = fu / Math.Sqrt(3) / (ColumnBaseDesign.BetaW(g.Grade) * p.GammaM2);

            var worst = new Dictionary<string, CheckResult>();
            void Keep(CheckResult c)
            {
                string key = c.Clause + "|" + c.Description;
                if (!worst.TryGetValue(key, out var old) || c.Utilization > old.Utilization) worst[key] = c;
            }

            foreach (var act in actions)
            {
                double up = Math.Max(0, -act.NormalKN) * 1e3;
                double slope = Math.Abs(act.SlopeKN) * 1e3;
                double fvEd = up / n, ftEd = slope / n;

                Keep(New("3.6.1, tab. 3.4", "F_v,Ed <= beta_p F_v,Rd", "Boulons de l'echantignolle au cisaillement (soulevement)", act.Combination)
                    .WithInput("beta_p (fourrure)", Quantity.Ratio(betaP))
                    .Verify(Quantity.Force(fvEd / 1e3), Quantity.Force(fv / 1e3)));
                Keep(New("3.6.1, tab. 3.4", "F_t,Ed <= min(F_t,Rd ; B_p,Rd)", "Boulons de l'echantignolle en traction (composante de versant)", act.Combination)
                    .Verify(Quantity.Force(ftEd / 1e3), Quantity.Force(ftRd / 1e3)));
                var inter = New("3.6.1, tab. 3.4", "F_v,Ed / F_v,Rd + F_t,Ed / (1,4 F_t,Rd) <= 1", "Boulons de l'echantignolle : cisaillement et traction", act.Combination);
                inter.Demand = Quantity.Ratio(fvEd / fv + ftEd / (1.4 * ft));
                inter.Resistance = Quantity.Ratio(1);
                inter.Utilization = inter.Demand.Value;
                inter.Status = inter.Utilization <= 1 ? CheckStatus.Pass : CheckStatus.Fail;
                Keep(inter);
                Keep(New("3.6.1, tab. 3.4", "F_v,Ed <= F_b,Rd (plat et ame de la panne)", "Pression diametrale de l'echantignolle", act.Combination)
                    .WithInput("F_b,Rd plat", Quantity.Force(fbPlate / 1e3)).WithInput("F_b,Rd ame de panne", Quantity.Force(fbWeb / 1e3))
                    .Verify(Quantity.Force(fvEd / 1e3), Quantity.Force(fb / 1e3)));

                double m = slope * g.LeverMm;
                var plate = New("EN 1993-1-1 6.2.1(7)", "M_Ed / M_pl,Rd + N_Ed / N_pl,Rd <= 1", "Plat d'echantignolle en flexion a la soudure", act.Combination)
                    .WithInput("bras", Quantity.Length(g.LeverMm)).WithInput("M_Ed", Quantity.Moment(m / 1e6)).WithInput("M_pl,Rd", Quantity.Moment(mRd / 1e6));
                plate.Demand = Quantity.Ratio(m / mRd + up / nRd);
                plate.Resistance = Quantity.Ratio(1);
                plate.Utilization = plate.Demand.Value;
                plate.Status = plate.Utilization <= 1 ? CheckStatus.Pass : CheckStatus.Fail;
                Keep(plate);
                Keep(New("EN 1993-1-1 6.2.6", "V_Ed <= b t f_y / (sqrt 3 gamma_M0)", "Plat d'echantignolle a l'effort tranchant", act.Combination)
                    .Verify(Quantity.Force(slope / 1e3), Quantity.Force(vRd / 1e3)));

                double fM = m / ((t + a) * lw), fN = up / (2 * lw), fV = slope / (2 * lw);
                Keep(New("4.5.3.3", "F_w,Ed <= f_vw,d a", "Cordons de l'echantignolle sur la traverse", act.Combination)
                    .WithInput("a", Quantity.Length(a))
                    .Verify(new Quantity(Math.Sqrt((fM + fN) * (fM + fN) + fV * fV), "N/mm", 0), new Quantity(fvwd * a, "N/mm", 0)));
            }
            r.Checks.AddRange(worst.Values);

            r.Notes.Add("Composante descendante perpendiculaire au versant : contact de la panne sur la traverse.");
            r.Notes.Add("Composante de versant prise en traction des boulons (echantignolle cote amont possible) et en flexion du plat, bras = hauteur moyenne des boulons : prudent.");
            r.Notes.Add(string.Format(CultureInfo.InvariantCulture,
                "Fourrure de {0:0.#} mm : beta_p = {1:0.000} applique a la resistance au cisaillement (3.6.1(12)).", g.PackingThicknessMm, betaP));
            r.Notes.Add("Couple des deux cordons pris avec le bras t + a ; ecrasement local de l'ame de la panne non verifie (charges faibles).");
            return r;
        }

        /// <summary>Proportions courantes pour un diametre, un nombre de rangees, une epaisseur et une gorge.</summary>
        public static PurlinCleatGeometry Proportion(SteelSection purlin, SteelSection rafter, SteelGrade grade, double pitchDeg,
                                                     BoltGrade boltGrade, double d, int rows, double t, double a)
        {
            double d0 = ColumnBaseDesign.HoleDiameter(d);
            double e = Math.Ceiling(1.5 * d0 / 5) * 5;
            double pitch = Math.Ceiling(2.4 * d0 / 5) * 5;
            var g = new PurlinCleatGeometry
            {
                Purlin = purlin, Rafter = rafter, Grade = grade, PitchDeg = pitchDeg,
                PlateThicknessMm = t, WeldMm = a, BoltDiameterMm = d, BoltGrade = boltGrade, GapMm = 10
            };
            g.BoltOffsetMm = g.GapMm / 2 + e;
            g.WidthMm = 2 * (g.BoltOffsetMm + e);
            double z0 = Math.Ceiling(g.PackingBottomMm + e);
            for (int i = 0; i < rows; i++) g.BoltHeightsMm.Add(z0 + i * pitch);
            g.HeightMm = Math.Min(purlin.HeightMm, Math.Ceiling((g.BoltHeightsMm.Last() + e) / 5) * 5);
            return g;
        }

        /// <summary>Echantignolle la plus legere qui satisfait toutes les verifications.</summary>
        public static PurlinCleatResult Size(SteelSection purlin, SteelSection rafter, SteelGrade grade, double pitchDeg, BoltGrade boltGrade,
                                             IEnumerable<PurlinCleatAction> actions, Ec3Parameters p = null)
        {
            var list = actions.ToList();
            PurlinCleatResult best = null, fallback = null;
            double bestCost = double.MaxValue;
            foreach (int d in new[] { 12, 16, 20 })
            foreach (int rows in new[] { 1, 2 })
            foreach (double t in new[] { 6.0, 8, 10, 12, 15 })
            foreach (double a in new[] { 3.0, 4, 5, 6 })
            {
                if (a > 0.7 * t) continue;
                var g = Proportion(purlin, rafter, grade, pitchDeg, boltGrade, d, rows, t, a);
                if (g.Validate().Count > 0) continue;
                var res = Check(g, list, p);
                if (fallback == null || res.MaxUtilization < fallback.MaxUtilization) fallback = res;
                if (!res.IsValid) continue;
                double cost = g.MassKg + g.BoltCount * 0.1 * Math.Pow(d / 12.0, 2) + 0.05 * a;
                if (cost < bestCost - 1e-9) { bestCost = cost; best = res; }
            }
            return best ?? fallback;
        }
    }
}

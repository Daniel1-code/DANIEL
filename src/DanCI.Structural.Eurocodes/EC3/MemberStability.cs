using System;
using System.Collections.Generic;
using DanCI.Structural.Core.Results;
using DanCI.Structural.Core.Steel;

namespace DanCI.Structural.Eurocodes.EC3
{
    /// <summary>Courbes de flambement de l'EN 1993-1-1 tableau 6.1.</summary>
    public enum BucklingCurve
    {
        A0,
        A,
        B,
        C,
        D
    }

    /// <summary>
    /// Donnees de stabilite d'une barre : longueurs de flambement et de deversement et
    /// parametres du moment critique.
    /// </summary>
    public sealed class StabilityInput
    {
        /// <summary>Longueur de flambement dans le plan de l'ame (autour de y-y), mm.</summary>
        public double BucklingLengthYMm { get; set; }

        /// <summary>Longueur de flambement hors plan (autour de z-z), mm : distance entre maintiens.</summary>
        public double BucklingLengthZMm { get; set; }

        /// <summary>Longueur entre maintiens lateraux de la semelle comprimee, mm.</summary>
        public double LateralRestraintSpacingMm { get; set; }

        /// <summary>Coefficient C1 de forme du diagramme de moment (1,0 = moment uniforme, le plus defavorable).</summary>
        public double C1 { get; set; } = 1.0;

        /// <summary>Coefficient C2 lie au point d'application de la charge.</summary>
        public double C2 { get; set; } = 0.0;

        /// <summary>Position du point d'application de la charge par rapport au centre de cisaillement, mm
        /// (negative au-dessus : charge destabilisante).</summary>
        public double LoadPositionZgMm { get; set; } = 0.0;

        /// <summary>Coefficient de moment uniforme equivalent C_my (annexe B, tableau B.3).</summary>
        public double Cmy { get; set; } = 1.0;

        /// <summary>Coefficient de moment uniforme equivalent C_mLT (annexe B, tableau B.3).</summary>
        public double CmLT { get; set; } = 1.0;
    }

    /// <summary>
    /// Instabilites des barres, EN 1993-1-1 article 6.3 : flambement par flexion (6.3.1),
    /// deversement par le cas general (6.3.2.2), et interaction flexion-compression (6.3.3)
    /// par l'annexe B (methode 2), pour des sections en I de classe 1 a 3 sensibles aux
    /// deformations de torsion.
    /// </summary>
    public static class MemberStability
    {
        public const string Code = "EN 1993-1-1:2005";

        public static double Imperfection(BucklingCurve curve)
        {
            switch (curve)
            {
                case BucklingCurve.A0: return 0.13;
                case BucklingCurve.A: return 0.21;
                case BucklingCurve.B: return 0.34;
                case BucklingCurve.C: return 0.49;
                default: return 0.76;
            }
        }

        /// <summary>Courbe de flambement des profiles lamines en I, tableau 6.2 (S235 a S420).</summary>
        public static BucklingCurve FlexuralCurve(SteelSection s, bool aboutMajorAxis)
        {
            double tf = s.FlangeThicknessMm;
            if (s.HeightMm / s.WidthMm > 1.2)
            {
                if (tf <= 40) return aboutMajorAxis ? BucklingCurve.A : BucklingCurve.B;
                return aboutMajorAxis ? BucklingCurve.B : BucklingCurve.C;
            }
            if (tf <= 100) return aboutMajorAxis ? BucklingCurve.B : BucklingCurve.C;
            return BucklingCurve.D;
        }

        /// <summary>Courbe de deversement du cas general, tableau 6.4 : profile lamine en I.</summary>
        public static BucklingCurve LateralTorsionalCurve(SteelSection s)
        {
            return s.HeightMm / s.WidthMm <= 2.0 ? BucklingCurve.A : BucklingCurve.B;
        }

        /// <summary>Coefficient de reduction chi, equations 6.49 et 6.56.</summary>
        public static double Reduction(double slenderness, BucklingCurve curve, double plateau = 0.2)
        {
            if (slenderness <= plateau) return 1.0;
            double alpha = Imperfection(curve);
            double phi = 0.5 * (1.0 + alpha * (slenderness - 0.2) + slenderness * slenderness);
            double chi = 1.0 / (phi + Math.Sqrt(phi * phi - slenderness * slenderness));
            return Math.Min(chi, 1.0);
        }

        /// <summary>Effort critique d'Euler N_cr = pi^2 E I / L^2 (N).</summary>
        public static double EulerLoad(double inertiaMm4, double lengthMm)
        {
            return Math.PI * Math.PI * StructuralSteel.ElasticModulusMPa * inertiaMm4 / (lengthMm * lengthMm);
        }

        /// <summary>
        /// Moment critique de deversement M_cr (N.mm) d'une section bisymetrique, formule
        /// de l'annexe MB de la NF EN 1993-1-1/NA (k = k_w = 1) :
        /// M_cr = C1 pi^2 E I_z / L^2 { sqrt[ I_w/I_z + L^2 G I_t / (pi^2 E I_z) + (C2 z_g)^2 ] - C2 z_g }.
        /// </summary>
        public static double CriticalMoment(SteelSection s, double lengthMm, double c1, double c2, double zg)
        {
            double e = StructuralSteel.ElasticModulusMPa;
            double g = StructuralSteel.ShearModulusMPa;
            double l2 = lengthMm * lengthMm;
            double baseTerm = Math.PI * Math.PI * e * s.IzMm4 / l2;
            double root = Math.Sqrt(s.IwMm6 / s.IzMm4
                                    + l2 * g * s.ItMm4 / (Math.PI * Math.PI * e * s.IzMm4)
                                    + Math.Pow(c2 * zg, 2));
            return c1 * baseTerm * (root - c2 * zg);
        }

        /// <summary>C_m pour un diagramme de moment lineaire, tableau B.3 : 0,6 + 0,4 psi >= 0,4.</summary>
        public static double EquivalentMomentFactor(double psi)
        {
            return Math.Max(0.6 + 0.4 * psi, 0.4);
        }

        /// <summary>
        /// C1 approche pour un diagramme lineaire de rapport psi = M_min / M_max :
        /// 1,88 - 1,40 psi + 0,52 psi^2 <= 2,70.
        /// </summary>
        public static double C1Linear(double psi)
        {
            return Math.Min(1.88 - 1.40 * psi + 0.52 * psi * psi, 2.70);
        }

        /// <summary>Verifications de stabilite de la barre. Sections de classe 1 a 3.</summary>
        public static List<CheckResult> Check(SteelSection s, StructuralSteel steel, SteelForces f,
                                              StabilityInput input, SectionClass cls, Ec3Parameters p)
        {
            var checks = new List<CheckResult>();
            if (cls == SectionClass.Class4) return checks;

            double fy = steel.YieldStrength(s.FlangeThicknessMm);
            double nRk = s.AreaMm2 * fy;
            double w = cls <= SectionClass.Class2 ? s.WplyMm3 : s.WelyMm3;
            double myRk = w * fy;
            double n = Math.Max(f.AxialN, 0.0);
            double m = Math.Abs(f.MomentYNmm);

            // --- Flambement par flexion, 6.3.1 ---
            double ncrY = EulerLoad(s.IyMm4, input.BucklingLengthYMm);
            double ncrZ = EulerLoad(s.IzMm4, input.BucklingLengthZMm);
            double lambdaY = Math.Sqrt(nRk / ncrY);
            double lambdaZ = Math.Sqrt(nRk / ncrZ);
            BucklingCurve curveY = FlexuralCurve(s, true);
            BucklingCurve curveZ = FlexuralCurve(s, false);
            double chiY = Reduction(lambdaY, curveY);
            double chiZ = Reduction(lambdaZ, curveZ);

            if (n > 0)
            {
                checks.Add(Buckling("y-y", n, chiY, lambdaY, curveY, input.BucklingLengthYMm, nRk, p, f));
                checks.Add(Buckling("z-z", n, chiZ, lambdaZ, curveZ, input.BucklingLengthZMm, nRk, p, f));
            }

            // --- Deversement, 6.3.2.2 ---
            double chiLT = 1.0;
            if (m > 0)
            {
                double mcr = CriticalMoment(s, input.LateralRestraintSpacingMm, input.C1, input.C2,
                                            input.LoadPositionZgMm);
                double lambdaLT = Math.Sqrt(w * fy / mcr);
                BucklingCurve curveLT = LateralTorsionalCurve(s);
                bool negligible = lambdaLT <= p.LtbPlateauSlenderness
                                  || m / mcr <= p.LtbPlateauSlenderness * p.LtbPlateauSlenderness;
                chiLT = negligible ? 1.0 : Reduction(lambdaLT, curveLT, p.LtbPlateauSlenderness);
                double mbRd = chiLT * myRk / p.GammaM1;
                checks.Add(new CheckResult
                {
                    Code = Code,
                    Clause = "6.3.2.2",
                    Equation = "M_Ed <= M_b,Rd = chi_LT W_y f_y / gamma_M1",
                    Description = "Deversement",
                    GoverningCombination = f.Combination,
                    Comment = string.Format(
                        "L = {0:F0} mm, C1 = {1:F2}, M_cr = {2:F1} kN.m, lambda_LT = {3:F3}, " +
                        "courbe {4}, chi_LT = {5:F3}{6}",
                        input.LateralRestraintSpacingMm, input.C1, mcr / 1e6, lambdaLT, curveLT,
                        chiLT, negligible ? " (deversement negligeable, 6.3.2.2(4))." : ".")
                }.WithInput("M_cr", Quantity.Moment(mcr / 1e6))
                 .Verify(Quantity.Moment(m / 1e6), Quantity.Moment(mbRd / 1e6)));
            }

            // --- Interaction flexion-compression, 6.3.3, annexe B ---
            if (n > 0 && m > 0)
            {
                double ny = n / (chiY * nRk / p.GammaM1);
                double nz = n / (chiZ * nRk / p.GammaM1);
                double kyy, kzy;
                bool compact = cls <= SectionClass.Class2;
                if (compact)
                {
                    kyy = input.Cmy * Math.Min(1.0 + (lambdaY - 0.2) * ny, 1.0 + 0.8 * ny);
                    double floor = 1.0 - 0.1 * nz / (input.CmLT - 0.25);
                    kzy = lambdaZ < 0.4
                        ? Math.Min(0.6 + lambdaZ, 1.0 - 0.1 * lambdaZ * nz / (input.CmLT - 0.25))
                        : Math.Max(1.0 - 0.1 * lambdaZ * nz / (input.CmLT - 0.25), floor);
                }
                else
                {
                    kyy = input.Cmy * Math.Min(1.0 + 0.6 * lambdaY * ny, 1.0 + 0.6 * ny);
                    kzy = Math.Max(1.0 - 0.05 * lambdaZ * nz / (input.CmLT - 0.25),
                                   1.0 - 0.05 * nz / (input.CmLT - 0.25));
                }
                double bendingTerm = m / (chiLT * myRk / p.GammaM1);
                double eq661 = ny + kyy * bendingTerm;
                double eq662 = nz + kzy * bendingTerm;
                string coefficients = string.Format(
                    "chi_y = {0:F3}, chi_z = {1:F3}, chi_LT = {2:F3}, C_my = {3:F2}, C_mLT = {4:F2}, " +
                    "k_yy = {5:F3}, k_zy = {6:F3}.", chiY, chiZ, chiLT, input.Cmy, input.CmLT, kyy, kzy);
                checks.Add(new CheckResult
                {
                    Code = Code,
                    Clause = "6.3.3(4), eq. 6.61, annexe B",
                    Equation = "N_Ed/(chi_y N_Rk/gamma_M1) + k_yy M_y,Ed/(chi_LT M_y,Rk/gamma_M1) <= 1",
                    Description = "Flexion-compression, flambement dans le plan",
                    GoverningCombination = f.Combination,
                    Comment = coefficients
                }.Verify(Quantity.Ratio(eq661), Quantity.Ratio(1.0)));
                checks.Add(new CheckResult
                {
                    Code = Code,
                    Clause = "6.3.3(4), eq. 6.62, annexe B",
                    Equation = "N_Ed/(chi_z N_Rk/gamma_M1) + k_zy M_y,Ed/(chi_LT M_y,Rk/gamma_M1) <= 1",
                    Description = "Flexion-compression, flambement hors plan et deversement",
                    GoverningCombination = f.Combination,
                    Comment = coefficients
                }.Verify(Quantity.Ratio(eq662), Quantity.Ratio(1.0)));
            }
            return checks;
        }

        private static CheckResult Buckling(string axis, double n, double chi, double lambda,
                                            BucklingCurve curve, double length, double nRk,
                                            Ec3Parameters p, SteelForces f)
        {
            double nbRd = chi * nRk / p.GammaM1;
            return new CheckResult
            {
                Code = Code,
                Clause = "6.3.1",
                Equation = "N_Ed <= N_b,Rd = chi A f_y / gamma_M1",
                Description = "Flambement par flexion autour de " + axis,
                GoverningCombination = f.Combination,
                Comment = string.Format("L_cr = {0:F0} mm, lambda = {1:F3}, courbe {2}, chi = {3:F3}.",
                                        length, lambda, curve, chi)
            }.WithInput("L_cr", Quantity.Length(length))
             .Verify(Quantity.Force(n / 1e3), Quantity.Force(nbRd / 1e3));
        }
    }
}

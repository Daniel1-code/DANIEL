using System;
using DanCI.Structural.Core.Results;
using DanCI.Structural.Core.Steel;

namespace DanCI.Structural.Eurocodes.EC3
{
    /// <summary>
    /// Resistance des sections transversales en I, EN 1993-1-1 article 6.2 : traction,
    /// compression, flexion autour de l'axe fort, effort tranchant, et leurs interactions
    /// (6.2.8 flexion + tranchant, 6.2.9 flexion + effort normal).
    /// Sections de classe 1 a 3 ; une section de classe 4 est signalee, jamais calculee
    /// comme si elle etait compacte.
    /// </summary>
    public static class CrossSectionResistance
    {
        public const string Code = "EN 1993-1-1:2005";

        /// <summary>N_pl,Rd = A f_y / gamma_M0 (N), 6.2.3(2)a et 6.2.4(2).</summary>
        public static double PlasticAxial(SteelSection s, double fy, Ec3Parameters p)
        {
            return s.AreaMm2 * fy / p.GammaM0;
        }

        /// <summary>M_c,y,Rd (N.mm), 6.2.5(2) : W_pl pour les classes 1 et 2, W_el pour la classe 3.</summary>
        public static double BendingY(SteelSection s, SectionClass cls, double fy, Ec3Parameters p)
        {
            double w = cls <= SectionClass.Class2 ? s.WplyMm3 : s.WelyMm3;
            return w * fy / p.GammaM0;
        }

        /// <summary>V_pl,z,Rd = A_v (f_y / sqrt 3) / gamma_M0 (N), 6.2.6(2).</summary>
        public static double PlasticShearZ(SteelSection s, double fy, Ec3Parameters p)
        {
            return s.ShearAreaZMm2 * fy / Math.Sqrt(3.0) / p.GammaM0;
        }

        /// <summary>
        /// Verifications de section sous (N, M_y, V_z). La liste rendue contient toujours le
        /// classement, puis une ligne par verification applicable.
        /// </summary>
        public static System.Collections.Generic.List<CheckResult> Check(
            SteelSection s, StructuralSteel steel, SteelForces f, Ec3Parameters p,
            out ClassificationResult classification)
        {
            var checks = new System.Collections.Generic.List<CheckResult>();
            double fy = steel.YieldStrength(s.FlangeThicknessMm);
            double n = f.AxialN;
            double m = Math.Abs(f.MomentYNmm);
            double v = Math.Abs(f.ShearZN);

            classification = SectionClassification.Classify(s, fy, n, m);
            SectionClass cls = classification.Section;

            var classCheck = new CheckResult
            {
                Code = Code,
                Clause = "5.5.2, tableau 5.2",
                Equation = "c/t compare a 72 eps, 83 eps, 124 eps (ame) et 9 eps, 10 eps, 14 eps (semelle)",
                Description = "Classe de la section " + s.Name,
                Comment = classification.Justification,
                GoverningCombination = f.Combination,
                Status = cls == SectionClass.Class4 ? CheckStatus.Fail : CheckStatus.Pass
            };
            classCheck.Demand = new Quantity((int)cls, "classe", 0);
            classCheck.Resistance = new Quantity(3, "classe", 0);
            // Le classement n'est pas un taux de travail : il ne compte pas dans le taux maximal.
            classCheck.Utilization = 0;
            if (cls == SectionClass.Class4)
            {
                classCheck.Comment += " Section de classe 4 : sections efficaces EN 1993-1-5 " +
                                      "non traitees par le moteur, choisir un profile plus compact.";
            }
            checks.Add(classCheck);
            if (cls == SectionClass.Class4) return checks;

            double npl = PlasticAxial(s, fy, p);
            if (Math.Abs(n) > 0)
            {
                checks.Add(new CheckResult
                {
                    Code = Code,
                    Clause = n > 0 ? "6.2.4" : "6.2.3",
                    Equation = n > 0 ? "N_Ed <= N_c,Rd = A f_y / gamma_M0" : "N_Ed <= N_pl,Rd = A f_y / gamma_M0",
                    Description = n > 0 ? "Compression de la section" : "Traction de la section (section brute)",
                    GoverningCombination = f.Combination
                }.WithInput("A", Quantity.Area(s.AreaMm2))
                 .WithInput("f_y", Quantity.Stress(fy))
                 .Verify(Quantity.Force(Math.Abs(n) / 1e3), Quantity.Force(npl / 1e3)));
            }

            double vpl = PlasticShearZ(s, fy, p);
            if (v > 0)
            {
                checks.Add(new CheckResult
                {
                    Code = Code,
                    Clause = "6.2.6",
                    Equation = "V_Ed <= V_pl,Rd = A_v (f_y / sqrt 3) / gamma_M0",
                    Description = "Effort tranchant dans le plan de l'ame",
                    GoverningCombination = f.Combination
                }.WithInput("A_v", Quantity.Area(s.ShearAreaZMm2))
                 .Verify(Quantity.Force(v / 1e3), Quantity.Force(vpl / 1e3)));

                // Voilement par cisaillement, 6.2.6(6) : h_w / t_w <= 72 eps / eta.
                double ratio = s.WebHeightMm / s.WebThicknessMm;
                double limit = 72.0 * classification.Epsilon / SteelSection.ShearAreaEta;
                var buckling = new CheckResult
                {
                    Code = Code,
                    Clause = "6.2.6(6)",
                    Equation = "h_w / t_w <= 72 eps / eta",
                    Description = "Voilement de l'ame par cisaillement non a verifier",
                    GoverningCombination = f.Combination
                }.Verify(Quantity.Ratio(ratio), Quantity.Ratio(limit));
                if (buckling.Status == CheckStatus.Fail)
                {
                    buckling.Status = CheckStatus.Warning;
                    buckling.Comment = "Ame elancee : verifier le voilement selon l'EN 1993-1-5.";
                }
                checks.Add(buckling);
            }

            // Moment resistant de base, reduit par l'effort tranchant si V_Ed > 0,5 V_pl,Rd.
            double mc = BendingY(s, cls, fy, p);
            string shearNote = null;
            if (v > 0.5 * vpl)
            {
                double rho = Math.Pow(2.0 * v / vpl - 1.0, 2);
                double aw = s.WebHeightMm * s.WebThicknessMm;
                double w = cls <= SectionClass.Class2 ? s.WplyMm3 : s.WelyMm3;
                double mv = (w - rho * aw * aw / (4.0 * s.WebThicknessMm)) * fy / p.GammaM0;
                mc = Math.Min(mc, mv);
                shearNote = string.Format("Moment reduit par l'effort tranchant (6.2.8), rho = {0:F3}.", rho);
            }

            if (m > 0)
            {
                bool hasN = Math.Abs(n) > 0;
                if (cls <= SectionClass.Class2)
                {
                    // 6.2.9.1(4) : pas de reduction tant que N_Ed <= 0,25 N_pl,Rd et
                    // N_Ed <= 0,5 h_w t_w f_y / gamma_M0.
                    double nAbs = Math.Abs(n);
                    double webLimit = 0.5 * s.WebHeightMm * s.WebThicknessMm * fy / p.GammaM0;
                    double mn = mc;
                    string clause = "6.2.5";
                    string equation = "M_Ed <= M_c,Rd = W_pl f_y / gamma_M0";
                    string note = shearNote;
                    if (hasN && (nAbs > 0.25 * npl || nAbs > webLimit))
                    {
                        double ratio = nAbs / npl;
                        double a = Math.Min((s.AreaMm2 - 2.0 * s.WidthMm * s.FlangeThicknessMm) / s.AreaMm2, 0.5);
                        mn = Math.Min(mc, mc * (1.0 - ratio) / (1.0 - 0.5 * a));
                        clause = "6.2.9.1(5)";
                        equation = "M_Ed <= M_N,y,Rd = M_pl,y,Rd (1 - n) / (1 - 0,5 a)";
                        note = (note == null ? string.Empty : note + " ") +
                               string.Format("n = {0:F3}, a = {1:F3}.", ratio, a);
                    }
                    checks.Add(new CheckResult
                    {
                        Code = Code,
                        Clause = clause,
                        Equation = equation,
                        Description = "Flexion autour de l'axe fort" + (clause == "6.2.5" ? string.Empty : " avec effort normal"),
                        GoverningCombination = f.Combination,
                        Comment = note
                    }.WithInput("W_pl,y", new Quantity(s.WplyMm3 / 1e3, "cm3", 1))
                     .Verify(Quantity.Moment(m / 1e6), Quantity.Moment(mn / 1e6)));
                }
                else
                {
                    // Classe 3 : critere elastique 6.2.9.2, sigma = N/A + M/W_el <= f_y / gamma_M0.
                    double sigma = Math.Abs(n) / s.AreaMm2 + m / s.WelyMm3;
                    double limit = fy / p.GammaM0;
                    if (shearNote != null) limit *= mc / BendingY(s, cls, fy, p);
                    checks.Add(new CheckResult
                    {
                        Code = Code,
                        Clause = hasN ? "6.2.9.2" : "6.2.5",
                        Equation = "sigma_x,Ed = N/A + M/W_el,y <= f_y / gamma_M0",
                        Description = "Flexion (section de classe 3, critere elastique)",
                        GoverningCombination = f.Combination,
                        Comment = shearNote
                    }.Verify(Quantity.Stress(sigma), Quantity.Stress(limit)));
                }
            }
            return checks;
        }
    }
}

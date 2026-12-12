using System.Collections.Generic;
using System.Linq;
using DanCI.Structural.Core.Results;
using DanCI.Structural.Core.Steel;
using DanCI.Structural.Eurocodes.EC3;
using Xunit;

namespace DanCI.Structural.Tests.Steel
{
    /// <summary>
    /// Verifications EN 1993-1-1 confrontees au calcul manuel de la fiche STEEL-01
    /// (IPE 300, S235, NF EN 1993-1-1/NA : gamma_M0 = gamma_M1 = 1,0).
    /// </summary>
    public class Ec3MemberTests
    {
        private static readonly SteelSection Ipe300 = SectionCatalog.Get("IPE 300");
        private static readonly StructuralSteel S235 = new StructuralSteel(SteelGrade.S235);
        private static readonly Ec3Parameters Fr = Ec3Parameters.France;

        [Fact]
        public void Resistances_De_Section()
        {
            // N_pl = 5 381 x 235 = 1 264,5 kN ; M_pl = 628,4e3 x 235 = 147,7 kN.m ;
            // V_pl = 2 568 x 235 / sqrt 3 = 348,4 kN.
            Assert.InRange(CrossSectionResistance.PlasticAxial(Ipe300, 235, Fr) / 1e3, 1258, 1271);
            Assert.InRange(CrossSectionResistance.BendingY(Ipe300, SectionClass.Class1, 235, Fr) / 1e6, 146.9, 148.4);
            Assert.InRange(CrossSectionResistance.PlasticShearZ(Ipe300, 235, Fr) / 1e3, 346.6, 350.2);
        }

        [Fact]
        public void IPE300_En_Flexion_Simple_Est_De_Classe_1()
        {
            // Ame : c/t = 248,6 / 7,1 = 35,0 <= 72 ; semelle : 56,45 / 10,7 = 5,28 <= 9.
            ClassificationResult c = SectionClassification.Classify(Ipe300, 235, 0, 100e6);
            Assert.Equal(SectionClass.Class1, c.Section);
            Assert.InRange(c.WebSlenderness, 34.9, 35.1);
            Assert.InRange(c.FlangeSlenderness, 5.27, 5.29);
        }

        [Fact]
        public void IPE600_S355_En_Compression_Pure_A_Une_Ame_De_Classe_4()
        {
            // Ame : c/t = (600 - 38 - 48) / 12 = 42,8 > 42 eps = 34,2 (eps = 0,814).
            ClassificationResult c = SectionClassification.Classify(SectionCatalog.Get("IPE 600"), 355, 1e6, 0);
            Assert.Equal(SectionClass.Class4, c.Web);
        }

        [Fact]
        public void Flambement_Autour_De_z_Sur_3_m()
        {
            // N_cr = pi^2 E I_z / L^2 = 1 390 kN ; lambda = 0,954 ; courbe b ;
            // phi = 1,083 ; chi = 0,627 ; N_b,Rd = 0,627 x 1 264,5 = 792 kN.
            List<CheckResult> checks = MemberStability.Check(Ipe300, S235,
                new SteelForces { AxialN = 500e3 },
                new StabilityInput { BucklingLengthYMm = 3000, BucklingLengthZMm = 3000, LateralRestraintSpacingMm = 3000 },
                SectionClass.Class1, Fr);
            CheckResult z = checks.Single(c => c.Description.EndsWith("z-z"));
            Assert.InRange(z.Resistance.Value, 785, 800);
            Assert.Equal(CheckStatus.Pass, z.Status);
        }

        [Fact]
        public void Moment_Critique_Et_Deversement_Sur_6_m()
        {
            // M_cr (C1 = 1, z_g = 0) = 347,6 kN x 259,5 mm = 90,2 kN.m ;
            // lambda_LT = 1,280 ; courbe a (h/b = 2) ; chi_LT = 0,482 ; M_b,Rd = 71,2 kN.m.
            double mcr = MemberStability.CriticalMoment(Ipe300, 6000, 1.0, 0.0, 0.0);
            Assert.InRange(mcr / 1e6, 88.5, 92.0);

            List<CheckResult> checks = MemberStability.Check(Ipe300, S235,
                new SteelForces { MomentYNmm = 50e6 },
                new StabilityInput { BucklingLengthYMm = 6000, BucklingLengthZMm = 6000, LateralRestraintSpacingMm = 6000 },
                SectionClass.Class1, Fr);
            CheckResult ltb = checks.Single(c => c.Clause == "6.3.2.2");
            Assert.InRange(ltb.Resistance.Value, 70.0, 72.5);
        }

        [Fact]
        public void Deversement_Negligeable_Si_Maintiens_Rapproches()
        {
            List<CheckResult> checks = MemberStability.Check(Ipe300, S235,
                new SteelForces { MomentYNmm = 100e6 },
                new StabilityInput { BucklingLengthYMm = 6000, BucklingLengthZMm = 300, LateralRestraintSpacingMm = 300 },
                SectionClass.Class1, Fr);
            CheckResult ltb = checks.Single(c => c.Clause == "6.3.2.2");
            Assert.InRange(ltb.Resistance.Value, 146.9, 148.4);
        }

        [Fact]
        public void Interaction_Annexe_B_Produit_Les_Deux_Equations()
        {
            List<CheckResult> checks = MemberStability.Check(Ipe300, S235,
                new SteelForces { AxialN = 200e3, MomentYNmm = 60e6 },
                new StabilityInput { BucklingLengthYMm = 6000, BucklingLengthZMm = 3000, LateralRestraintSpacingMm = 3000 },
                SectionClass.Class1, Fr);
            Assert.Contains(checks, c => c.Clause.Contains("6.61"));
            Assert.Contains(checks, c => c.Clause.Contains("6.62"));
            // Avec C_my = 1 (prudent) les deux taux depassent la somme des taux separes ponderes.
            Assert.All(checks.Where(c => c.Clause.Contains("6.6")), c => Assert.True(c.Utilization > 0.4));
        }

        [Fact]
        public void Effort_Tranchant_Eleve_Reduit_Le_Moment()
        {
            var forces = new SteelForces { MomentYNmm = 100e6, ShearZN = 300e3 };
            List<CheckResult> checks = CrossSectionResistance.Check(Ipe300, S235, forces, Fr, out _);
            CheckResult bending = checks.Single(c => c.Description.StartsWith("Flexion"));
            // V/V_pl = 0,86 > 0,5 : rho = (2 x 0,861 - 1)^2 = 0,52, M_V,Rd < M_pl.
            Assert.True(bending.Resistance.Value < 147.0);
            Assert.Contains("rho", bending.Comment);
        }

        [Fact]
        public void Effort_Normal_Eleve_Reduit_Le_Moment_Selon_6_36()
        {
            // n = 600 / 1 264,5 = 0,474 ; a = (5 381 - 3 210) / 5 381 = 0,403 ;
            // M_N = 147,7 x (1 - 0,474) / (1 - 0,2015) = 97,3 kN.m.
            var forces = new SteelForces { AxialN = 600e3, MomentYNmm = 50e6 };
            List<CheckResult> checks = CrossSectionResistance.Check(Ipe300, S235, forces, Fr, out _);
            CheckResult bending = checks.Single(c => c.Clause == "6.2.9.1(5)");
            Assert.InRange(bending.Resistance.Value, 96.0, 98.5);
        }
    }
}

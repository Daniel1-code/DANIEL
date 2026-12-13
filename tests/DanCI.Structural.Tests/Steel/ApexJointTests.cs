using System.Linq;
using DanCI.Structural.Core.Steel;
using DanCI.Structural.Engine.Steel;
using DanCI.Structural.Eurocodes.EC3;
using Xunit;

namespace DanCI.Structural.Tests.Steel
{
    /// <summary>Faitage boulonne EN 1993-1-8 confronte au calcul manuel de la fiche STEEL-05.</summary>
    public class ApexJointTests
    {
        private static readonly Ec3Parameters Fr = Ec3Parameters.France;

        /// <summary>IPE 360, pente 10 degres, sans jarret de faitage, 2 platines 15 mm, 6 M20 8.8.</summary>
        private static ApexJointGeometry Joint(double haunch = 0) =>
            ApexJointDesign.Proportion(SectionCatalog.Get("IPE 360"), SteelGrade.S235, 10, haunch, BoltGrade.Grade8_8, 20, 1, 15);

        private static ApexJointResult Run(params ApexJointAction[] actions) => ApexJointDesign.Check(Joint(), actions, Fr);

        [Fact]
        public void Proportions_are_the_ones_of_the_validation_sheet()
        {
            var g = Joint();
            Assert.Equal(new[] { 35.0, 138, 387 }, g.RowsMm);
            Assert.Equal(90, g.GaugeMm);
            Assert.Equal(170, g.PlateWidthMm);
            Assert.Equal(80, g.BottomExtensionMm);
            Assert.Equal(9, g.FlangeWeldMm);
            Assert.Equal(5, g.WebWeldMm);
            Assert.Equal(365.55, g.DepthMm, 2);
            Assert.Equal(460.55, g.PlateDepthMm, 2);
            Assert.Empty(g.Validate());
        }

        [Fact]
        public void Bolt_row_resistances_match_hand_calculation()
        {
            var r = Run(new ApexJointAction { Combination = "ELU", MomentKNm = 80, ShearKN = 10 });
            var rows = r.GravityRows.OrderBy(x => x.DepthMm).ToList();
            Assert.Equal(129.1, rows[0].ResistanceKN, 1);   // debord, mode 1
            Assert.Equal(217.0, rows[1].ResistanceKN, 1);   // voisine de la semelle tendue, mode 2
            Assert.Equal(217.0, rows[2].ResistanceKN, 1);   // voisine de la semelle comprimee, mode 2
            Assert.Equal(669.0, r.CompressionLimitKN, 1);    // W_pl f_y / (D - t_f')
            Assert.Equal(128.8, r.MjRdGravityKNm, 1);       // 129,1 x 0,404 + 217,0 x 0,301 + 217,0 x 0,052
            Assert.Equal(76.4, r.MjRdUpliftKNm, 1);         // 217,0 x (0,301 + 0,052)
            Assert.True(r.IsValid);
        }

        [Fact]
        public void Moment_check_uses_the_right_direction()
        {
            var down = Run(new ApexJointAction { Combination = "g", MomentKNm = 100 });
            var up = Run(new ApexJointAction { Combination = "w", MomentKNm = -50 });
            Assert.Equal(100 / down.MjRdGravityKNm, down.Checks.Single(c => c.Clause == "6.2.7.2").Utilization, 3);
            var u = up.Checks.Single(c => c.Clause == "6.2.7.2");
            Assert.Equal(50 / up.MjRdUpliftKNm, u.Utilization, 3);
            Assert.Contains("inverse", u.Description);
        }

        [Fact]
        public void Apex_haunch_increases_the_moment_resistance()
        {
            var a = new[] { new ApexJointAction { MomentKNm = 50 } };
            var plain = ApexJointDesign.Check(Joint(), a, Fr);
            var haunched = ApexJointDesign.Check(Joint(200), a, Fr);
            Assert.Empty(Joint(200).Validate());
            Assert.True(haunched.MjRdGravityKNm > 1.4 * plain.MjRdGravityKNm);
        }

        [Fact]
        public void Large_axial_force_triggers_interaction()
        {
            var r = Run(new ApexJointAction { MomentKNm = 60, AxialKN = 200 });
            var c = r.Checks.Single(x => x.Clause == "6.2.7.1(3)");
            Assert.Equal(60 / r.MjRdGravityKNm + 200 / (2 * r.CompressionLimitKN), c.Utilization, 3);
            Assert.DoesNotContain(Run(new ApexJointAction { MomentKNm = 60, AxialKN = 20 }).Checks, x => x.Clause == "6.2.7.1(3)");
        }

        [Fact]
        public void Invalid_geometry_is_reported()
        {
            var g = Joint();
            g.GaugeMm = 30;
            Assert.False(ApexJointDesign.Check(g, new[] { new ApexJointAction { MomentKNm = 10 } }, Fr).IsValid);
        }

        [Fact]
        public void Sizing_returns_the_lightest_valid_joint()
        {
            var a = new[] { new ApexJointAction { MomentKNm = 150, ShearKN = 20 } };
            var r = ApexJointDesign.Size(SectionCatalog.Get("IPE 360"), SteelGrade.S235, 10, 0, BoltGrade.Grade8_8, a, Fr);
            Assert.True(r.IsValid);
            Assert.True(r.MjRdGravityKNm >= 150);
        }

        [Fact]
        public void Hangar_designs_its_apex_joint()
        {
            var r = HangarDesignModule.Optimize(new HangarSettings());
            Assert.NotNull(r.ApexJoint);
            Assert.True(r.ApexJoint.IsValid);
            Assert.True(r.IsValid);
            Assert.Equal(r.EavesActions.Count / 2, r.ApexActions.Count);
            Assert.Contains(r.ApexActions, a => a.MomentKNm > 0);
            Assert.True(r.ApexJoint.MjRdGravityKNm >= r.ApexActions.Max(a => a.MomentKNm));
            Assert.True(r.ApexJoint.MjRdUpliftKNm >= -r.ApexActions.Min(a => System.Math.Min(0, a.MomentKNm)));

            var haunched = HangarDesignModule.Optimize(new HangarSettings { ApexHaunchDepthMm = 150 });
            Assert.True(haunched.ApexJoint.IsValid);
            Assert.Equal(150, haunched.ApexJoint.Geometry.HaunchDepthMm);
        }
    }
}

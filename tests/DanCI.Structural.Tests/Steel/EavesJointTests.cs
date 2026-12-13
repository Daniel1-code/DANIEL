using System.Linq;
using DanCI.Structural.Core.Results;
using DanCI.Structural.Core.Steel;
using DanCI.Structural.Engine.Analysis;
using DanCI.Structural.Engine.Steel;
using DanCI.Structural.Eurocodes.EC3;
using Xunit;

namespace DanCI.Structural.Tests.Steel
{
    /// <summary>Jarret boulonne EN 1993-1-8 confronte au calcul manuel de la fiche STEEL-04.</summary>
    public class EavesJointTests
    {
        private static readonly Ec3Parameters Fr = Ec3Parameters.France;

        /// <summary>IPE 450 / IPE 360, pente 10 degres, jarret 360 mm, platine 15 mm, 6 M20 8.8.</summary>
        private static EavesJointGeometry Joint() =>
            EavesJointDesign.Proportion(SectionCatalog.Get("IPE 450"), SectionCatalog.Get("IPE 360"), SteelGrade.S235, 10,
                                        360, 2000, BoltGrade.Grade8_8, 20, 1, 15, tensionStiffener: false);

        private static EavesJointResult Run(params EavesJointAction[] actions) => EavesJointDesign.Check(Joint(), actions, Fr);

        [Fact]
        public void Proportions_are_the_ones_of_the_validation_sheet()
        {
            var g = Joint();
            Assert.Equal(new[] { 35.0, 138, 747 }, g.RowsMm);
            Assert.Equal(90, g.GaugeMm);
            Assert.Equal(170, g.PlateWidthMm);
            Assert.Equal(80, g.TopExtensionMm);
            Assert.Equal(9, g.FlangeWeldMm);
            Assert.Equal(725.55, g.DepthAtFaceMm, 2);
            Assert.Empty(g.Validate());
        }

        [Fact]
        public void Bolt_row_resistances_match_hand_calculation()
        {
            var r = Run(new EavesJointAction { Combination = "ELU", MomentKNm = 170, ShearKN = 55 });
            var rows = r.HoggingRows.OrderBy(x => x.DepthMm).ToList();
            Assert.Equal(129.1, rows[0].ResistanceKN, 1);   // platine en debord, mode 1 : 4 M_pl / m_x
            Assert.Equal(215.3, rows[1].ResistanceKN, 1);   // platine, rangee sous la semelle, mode 2
            Assert.Equal(215.3, rows[2].ResistanceKN, 1);   // platine, rangee au-dessus du jarret
            Assert.Contains("debord", rows[0].GoverningComponent);
            Assert.Equal(620.9, r.PanelShearKN, 1);          // 0,9 x 235 x 5085 / sqrt 3
            Assert.Equal(252.3, r.MjRdHoggingKNm, 1);       // 129,1 x 0,764 + 215,3 x 0,661 + 215,3 x 0,052
        }

        [Fact]
        public void Moment_check_uses_the_right_direction()
        {
            var hog = Run(new EavesJointAction { Combination = "g", MomentKNm = 200 });
            var sag = Run(new EavesJointAction { Combination = "s", MomentKNm = -100 });
            var h = hog.Checks.Single(c => c.Clause == "6.2.7.2");
            var s = sag.Checks.Single(c => c.Clause == "6.2.7.2");
            Assert.Equal(200 / hog.MjRdHoggingKNm, h.Utilization, 3);
            Assert.Equal(100 / sag.MjRdSaggingKNm, s.Utilization, 3);
            Assert.Contains("inverse", s.Description);
        }

        [Fact]
        public void Compression_limit_reduces_the_lowest_row_first()
        {
            // Poteau HEA 260 : panneau d'ame faible, 351 kN.
            var g = EavesJointDesign.Proportion(SectionCatalog.Get("HEA 260"), SectionCatalog.Get("IPE 360"), SteelGrade.S235, 10,
                                                360, 2000, BoltGrade.Grade8_8, 20, 1, 15, false);
            var r = EavesJointDesign.Check(g, new[] { new EavesJointAction { MomentKNm = 100 } }, Fr);
            var rows = r.HoggingRows.OrderBy(x => x.DepthMm).ToList();
            Assert.Equal(r.CompressionLimitHoggingKN, rows.Sum(x => x.ResistanceKN), 1);
            Assert.Contains("limitee", rows.Last().GoverningComponent);
            Assert.DoesNotContain("limitee", rows.First().GoverningComponent);
        }

        [Fact]
        public void Stiffeners_never_reduce_the_resistance()
        {
            var plain = Joint();
            var stiff = Joint();
            stiff.TensionStiffener = true;
            var a = new EavesJointAction { MomentKNm = 100 };
            Assert.True(EavesJointDesign.Check(stiff, new[] { a }, Fr).MjRdHoggingKNm >=
                        EavesJointDesign.Check(plain, new[] { a }, Fr).MjRdHoggingKNm - 1e-6);
        }

        [Fact]
        public void Thicker_plate_and_bigger_bolts_increase_the_moment_resistance()
        {
            var a = new[] { new EavesJointAction { MomentKNm = 100 } };
            double m15 = EavesJointDesign.Check(Joint(), a, Fr).MjRdHoggingKNm;
            var g = EavesJointDesign.Proportion(SectionCatalog.Get("IPE 450"), SectionCatalog.Get("IPE 360"), SteelGrade.S235, 10,
                                                360, 2000, BoltGrade.Grade8_8, 24, 1, 25, false);
            Assert.True(EavesJointDesign.Check(g, a, Fr).MjRdHoggingKNm > m15);
        }

        [Fact]
        public void Invalid_geometry_is_reported()
        {
            var g = Joint();
            g.GaugeMm = 30;
            var r = EavesJointDesign.Check(g, new[] { new EavesJointAction { MomentKNm = 10 } }, Fr);
            Assert.False(r.IsValid);
        }

        [Fact]
        public void Hangar_designs_its_eaves_joint_in_both_moment_directions()
        {
            var r = HangarDesignModule.Optimize(new HangarSettings());
            Assert.NotNull(r.EavesJoint);
            Assert.True(r.EavesJoint.IsValid);
            Assert.True(r.IsValid);
            Assert.Equal(10, r.EavesActions.Count);   // 5 combinaisons x 2 angles
            Assert.Contains(r.EavesActions, a => a.MomentKNm < 0); // soulevement : moment inverse
            Assert.True(r.EavesJoint.MjRdHoggingKNm >= r.EavesActions.Max(a => a.MomentKNm));
            Assert.True(r.EavesJoint.MjRdSaggingKNm >= -r.EavesActions.Min(a => a.MomentKNm));
            Assert.True(r.EavesJoint.Geometry.BoltDiameterMm >= 20);

            var fixedBase = HangarDesignModule.Optimize(new HangarSettings { BaseKind = SupportKind.Fixed });
            Assert.True(fixedBase.EavesJoint.IsValid);
        }
    }
}

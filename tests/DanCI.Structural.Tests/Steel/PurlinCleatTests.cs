using System.Linq;
using DanCI.Structural.Core.Results;
using DanCI.Structural.Core.Steel;
using DanCI.Structural.Engine.Steel;
using DanCI.Structural.Eurocodes.EC3;
using Xunit;

namespace DanCI.Structural.Tests.Steel
{
    /// <summary>Echantignolle EN 1993-1-8 confrontee au calcul manuel de la fiche STEEL-06.</summary>
    public class PurlinCleatTests
    {
        private static readonly Ec3Parameters Fr = Ec3Parameters.France;

        /// <summary>Panne IPE 120 sur traverse IPE 360, plat 8 mm, 2 M12 8.8, gorge 4 mm.</summary>
        private static PurlinCleatGeometry Cleat(int rows = 1) =>
            PurlinCleatDesign.Proportion(SectionCatalog.Get("IPE 120"), SectionCatalog.Get("IPE 360"), SteelGrade.S235, 10,
                                         BoltGrade.Grade8_8, 12, rows, 8, 4);

        private static readonly PurlinCleatAction Uplift = new PurlinCleatAction { Combination = "W", NormalKN = -10, SlopeKN = 3 };

        private static double U(PurlinCleatResult r, string description) =>
            r.Checks.Single(c => c.Description.Contains(description)).Utilization;

        [Fact]
        public void Proportions_are_the_ones_of_the_validation_sheet()
        {
            var g = Cleat();
            Assert.Equal(110, g.WidthMm);
            Assert.Equal(65, g.HeightMm);
            Assert.Equal(new[] { 39.0 }, g.BoltHeightsMm);
            Assert.Equal(30, g.BoltOffsetMm);
            Assert.Equal(29.8, g.PackingThicknessMm, 2);
            Assert.Equal(2, g.BoltCount);
            Assert.Empty(g.Validate());
        }

        [Fact]
        public void Checks_match_hand_calculation()
        {
            var r = PurlinCleatDesign.Check(Cleat(), new[] { Uplift }, Fr);
            Assert.True(r.IsValid);
            Assert.Equal(0.5825, PurlinCleatDesign.PackingFactor(12, 29.8), 4);
            Assert.Equal(0.2651, U(r, "au cisaillement"), 3);           // 5,0 / (32,37 x 0,5825)
            Assert.Equal(0.2872, U(r, "cisaillement et traction"), 3);  // + 1,5 / (1,4 x 48,56)
            Assert.Equal(0.1315, U(r, "Pression diametrale"), 3);       // 5,0 / 38,02 (ame de la panne)
            Assert.Equal(0.3312, U(r, "en flexion"), 3);                // 117 / 413,6 + 10 / 206,8
            Assert.Equal(0.1748, U(r, "Cordons"), 3);                   // 145,4 / 831,4
        }

        [Fact]
        public void Downward_load_alone_does_not_load_the_bolts_in_shear()
        {
            var r = PurlinCleatDesign.Check(Cleat(), new[] { new PurlinCleatAction { NormalKN = 20, SlopeKN = 0 } }, Fr);
            Assert.Equal(0, U(r, "au cisaillement"), 6);
        }

        [Fact]
        public void Thin_packing_has_no_reduction()
        {
            Assert.Equal(1.0, PurlinCleatDesign.PackingFactor(12, 4));
            Assert.True(PurlinCleatDesign.PackingFactor(12, 30) < 1);
        }

        [Fact]
        public void Two_rows_fit_in_an_ipe_200_but_not_in_an_ipe_80()
        {
            var big = PurlinCleatDesign.Proportion(SectionCatalog.Get("IPE 200"), SectionCatalog.Get("IPE 360"), SteelGrade.S235, 10,
                                                   BoltGrade.Grade8_8, 12, 2, 8, 4);
            Assert.Empty(big.Validate());
            var small = PurlinCleatDesign.Proportion(SectionCatalog.Get("IPE 80"), SectionCatalog.Get("IPE 360"), SteelGrade.S235, 10,
                                                     BoltGrade.Grade8_8, 12, 2, 8, 4);
            Assert.NotEmpty(small.Validate());
        }

        [Fact]
        public void Sizing_picks_a_valid_cleat_for_a_large_uplift()
        {
            var r = PurlinCleatDesign.Size(SectionCatalog.Get("IPE 160"), SectionCatalog.Get("IPE 360"), SteelGrade.S235, 10, BoltGrade.Grade8_8,
                                           new[] { new PurlinCleatAction { NormalKN = -40, SlopeKN = 8 } }, Fr);
            Assert.True(r.IsValid);
            Assert.True(r.Geometry.BoltDiameterMm > 12 || r.Geometry.BoltCount > 2);
        }

        [Fact]
        public void Hangar_designs_its_purlin_cleat()
        {
            var r = HangarDesignModule.Optimize(new HangarSettings());
            Assert.Equal(2, r.PurlinCleatActions.Count);
            var down = r.PurlinCleatActions[0];
            var up = r.PurlinCleatActions[1];
            Assert.Equal(9.50, down.NormalKN, 1);   // (1,35 x 0,517 + 1,5 x 0,591) x 6
            Assert.Equal(1.68, down.SlopeKN, 1);    // (1,35 x 0,091 + 1,5 x 0,104) x 6
            Assert.True(up.NormalKN < 0);
            Assert.NotNull(r.PurlinCleat);
            Assert.True(r.PurlinCleat.IsValid);
            Assert.Contains(r.AllChecks, c => c.Description.Contains("echantignolle"));
            Assert.True(r.IsValid);
        }
    }
}

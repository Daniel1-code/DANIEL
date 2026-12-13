using System.Linq;
using DanCI.Structural.Core.Results;
using DanCI.Structural.Core.Steel;
using DanCI.Structural.Engine.Analysis;
using DanCI.Structural.Engine.Steel;
using DanCI.Structural.Eurocodes.EC3;
using Xunit;

namespace DanCI.Structural.Tests.Steel
{
    /// <summary>Pieds de poteaux EN 1993-1-8 confrontes au calcul manuel de la fiche STEEL-03.</summary>
    public class ColumnBaseTests
    {
        private static readonly Ec3Parameters Fr = Ec3Parameters.France;

        private static ColumnBaseGeometry Pinned() => new ColumnBaseGeometry
        {
            Column = SectionCatalog.Get("IPE 450"), PlateLengthMm = 490, PlateWidthMm = 250, PlateThicknessMm = 20,
            Layout = AnchorLayout.InsideFlanges, RowsPerSide = 1, AnchorDiameterMm = 24, AnchorGaugeMm = 120, WeldThroatMm = 8
        };

        private static ColumnBaseGeometry Fixed() => new ColumnBaseGeometry
        {
            Column = SectionCatalog.Get("HEA 260"), PlateLengthMm = 460, PlateWidthMm = 300, PlateThicknessMm = 30,
            Layout = AnchorLayout.OutsideFlanges, AnchorOffsetMm = 55, AnchorDiameterMm = 30, AnchorGaugeMm = 160, WeldThroatMm = 7
        };

        private static CheckResult Find(ColumnBaseResult r, string description) =>
            r.Checks.Single(c => c.Description.StartsWith(description));

        [Fact]
        public void Bearing_strength_and_effective_area_match_hand_calculation()
        {
            var r = ColumnBaseDesign.Check(Pinned(), new[] { new ColumnBaseAction { Combination = "c", CompressionKN = 500 } }, Fr);
            Assert.Equal(11.111, r.FjdMPa, 3);          // 2/3 x 25 / 1,5
            Assert.Equal(53.1, r.BearingWidthCMm, 1);   // 20 sqrt(235 / (3 x 11,11))
            Assert.InRange(r.EffectiveAreaMm2, 80150, 80300);
            Assert.Equal(891.4, r.CompressionResistanceKN, 0);
            Assert.Equal(0.561, Find(r, "Compression du beton").Utilization, 2);
        }

        [Fact]
        public void Uplift_is_limited_by_the_anchor_bolts_without_prying()
        {
            var t = ColumnBaseDesign.TensionTStub(Pinned(), Fr);
            Assert.Equal(46.25, t.M, 2);
            Assert.Equal(266.25, t.Leff1, 2);           // 4 m + 1,25 e < 2 pi m
            Assert.False(t.Prying);                     // L_b = 256 > L_b* = 144
            Assert.Equal(270.6, t.Mode1 / 1e3, 1);
            Assert.Equal(203.3, t.Mode3 / 1e3, 1);      // 2 x 0,9 x 400 x 353 / 1,25

            var r = ColumnBaseDesign.Check(Pinned(), new[] { new ColumnBaseAction { Combination = "u", CompressionKN = -150, ShearKN = 40 } }, Fr);
            Assert.Equal(203.3, r.UpliftResistanceKN, 1);
            Assert.Equal(150 / 203.3, Find(r, "Soulevement").Utilization, 3);
        }

        [Fact]
        public void Shear_without_compression_is_carried_by_the_rods_alone()
        {
            var r = ColumnBaseDesign.Check(Pinned(), new[] { new ColumnBaseAction { Combination = "u", CompressionKN = -150, ShearKN = 40 } }, Fr);
            Assert.Equal(83.14, r.AnchorShearResistanceKN, 1);   // 2 x 0,368 x 400 x 353 / 1,25
            Assert.Equal(40 / 83.14, Find(r, "Glissement").Utilization, 3);

            var c = ColumnBaseDesign.Check(Pinned(), new[] { new ColumnBaseAction { Combination = "c", CompressionKN = 500, ShearKN = 40 } }, Fr);
            Assert.Equal(40 / (0.2 * 500 + 83.14), Find(c, "Glissement").Utilization, 3);
        }

        [Fact]
        public void Anchorage_length_follows_ec2_bond_stress()
        {
            var r = ColumnBaseDesign.Check(Pinned(), new[] { new ColumnBaseAction { Combination = "u", CompressionKN = -150 } }, Fr);
            var a = Find(r, "Scellement");
            Assert.Equal(473, a.Demand.Value, 0);       // (24/4) x 212,5 / 2,69
            Assert.Equal(500, r.AnchorEmbedmentMm);
        }

        [Fact]
        public void Fixed_base_moment_resistance_matches_table_6_7()
        {
            var r = ColumnBaseDesign.Check(Fixed(), new[] { new ColumnBaseAction { Combination = "m", CompressionKN = 66.1, MomentKNm = 101.4 } }, Fr);
            var m = Find(r, "Flexion composee");
            Assert.Equal(104.6, m.Resistance.Value, 1);
            Assert.Equal(0.969, m.Utilization, 3);
            var t = ColumnBaseDesign.TensionTStub(Fixed(), Fr);
            Assert.Equal(150, t.Leff1, 1);              // 0,5 b_p
            Assert.Equal(323.1, t.Resistance / 1e3, 1);
        }

        [Theory]
        [InlineData(100.0, 50.0)]
        [InlineData(-100.0, 50.0)]
        [InlineData(-400.0, 10.0)]
        [InlineData(400.0, 10.0)]
        public void Two_force_model_is_in_equilibrium(double n, double mKNm)
        {
            double zT = 180, zC = 118.75;
            ColumnBaseDesign.Forces(n * 1e3, mKNm * 1e6, zT, zC, out double l, out double r, out bool lt, out bool rt);
            Assert.Equal(n * 1e3, l + r, 3);
            double zl = lt ? zT : zC, zr = rt ? zT : zC;
            Assert.Equal(mKNm * 1e6, l * zl - r * zr, 0);
        }

        [Fact]
        public void Pinned_base_refuses_a_moment()
        {
            var r = ColumnBaseDesign.Check(Pinned(), new[] { new ColumnBaseAction { Combination = "m", CompressionKN = 100, MomentKNm = 5 } }, Fr);
            Assert.False(r.IsValid);
        }

        [Fact]
        public void Invalid_geometry_is_reported_not_computed()
        {
            var g = Pinned();
            g.AnchorGaugeMm = 20;
            var r = ColumnBaseDesign.Check(g, new[] { new ColumnBaseAction { CompressionKN = 100 } }, Fr);
            Assert.False(r.IsValid);
            Assert.Contains(r.Checks, c => c.Description.Contains("coupent l'ame"));
        }

        [Fact]
        public void Hangar_sizes_its_column_bases()
        {
            var pinned = HangarDesignModule.Optimize(new HangarSettings());
            Assert.NotNull(pinned.ColumnBase);
            Assert.True(pinned.ColumnBase.IsValid);
            Assert.Equal(AnchorLayout.InsideFlanges, pinned.ColumnBase.Geometry.Layout);
            Assert.True(pinned.ColumnBase.Geometry.AnchorDiameterMm >= 20);
            Assert.True(pinned.ColumnBase.Geometry.PlateThicknessMm >= 15);
            Assert.True(pinned.IsValid);

            var fixedBase = HangarDesignModule.Optimize(new HangarSettings { BaseKind = SupportKind.Fixed });
            Assert.Equal(AnchorLayout.OutsideFlanges, fixedBase.ColumnBase.Geometry.Layout);
            Assert.True(fixedBase.ColumnBase.IsValid);
            Assert.Contains(fixedBase.ColumnBase.Checks, c => c.Description.StartsWith("Flexion composee"));
        }
    }
}

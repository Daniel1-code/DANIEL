using System.Linq;
using DanCI.Structural.Core.Results;
using DanCI.Structural.Core.Steel;
using DanCI.Structural.Engine.Steel;
using DanCI.Structural.Eurocodes.EC3;
using Xunit;

namespace DanCI.Structural.Tests.Steel
{
    /// <summary>Structure secondaire du hangar confrontee au calcul manuel de la fiche STEEL-07.</summary>
    public class HangarSecondaryTests
    {
        private static readonly Ec3Parameters Fr = Ec3Parameters.France;
        private static readonly HangarSettings S = new HangarSettings();

        private static CheckResult Find(MemberDesign m, string text) => m.Checks.First(c => c.Description.StartsWith(text));

        [Fact]
        public void Wall_wind_uses_the_worst_internal_pressure()
        {
            var (p, s) = HangarSecondaryDesign.WallWind(S);
            Assert.Equal(0.60, p, 3);    // (0,7 + 0,3) x 0,6
            Assert.Equal(-0.30, s, 3);   // (-0,3 - 0,2) x 0,6
        }

        [Fact]
        public void Side_rail_matches_hand_calculation()
        {
            var m = HangarSecondaryDesign.SideRails(S, SectionCatalog.Get("IPE 120"), Fr);
            Assert.Equal(8.1, Find(m, "Flexion autour de l'axe fort (pression)").Demand.Value, 2);   // 1,5 x 0,6 x 2 x 6^2 / 8
            Assert.Equal(30.3, Find(m, "Fleche").Demand.Value, 1);                                   // 5 x 1,2 x 6000^4 / (384 E I)
            Assert.Equal(40, Find(m, "Fleche").Resistance.Value, 6);
            Assert.True(m.IsValid);
        }

        [Fact]
        public void Gable_post_matches_hand_calculation()
        {
            var m = HangarSecondaryDesign.GablePosts(S, SectionCatalog.Get("IPE 200"), Fr);
            Assert.Equal(33.9, Find(m, "Flexion autour de l'axe fort (pression)").Demand.Value, 1);  // 4,5 x 7,763^2 / 8
            Assert.Equal(7763.3, HangarSecondaryDesign.PostHeightMm(S, 10000), 1);
            // En depression la semelle interieure libre sur 7,76 m fait deverser l'IPE 200.
            Assert.False(m.IsValid);
            Assert.True(HangarSecondaryDesign.GablePosts(S, SectionCatalog.Get("IPE 220"), Fr).IsValid);
        }

        [Fact]
        public void Bracing_forces_match_hand_calculation()
        {
            var f = HangarSecondaryDesign.Forces(S, HangarLayout.Build(S));
            Assert.Equal(new[] { 15.48, 17.47, 15.48 }, f.PostTopReactionsKN.Select(x => System.Math.Round(x, 2)));
            Assert.Equal(24.22, f.GirderShearKN, 2);
            Assert.Equal(31.72, f.RoofDiagonalKN, 2);   // 24,22 / cos 40,2
            Assert.Equal(30.97, f.WallHeadKN, 2);       // + 1,5 x 0,6 x 2,5 x 3
            Assert.Equal(43.79, f.WallDiagonalKN, 2);   // 30,97 x sqrt 2
        }

        [Fact]
        public void Stabilising_forces_follow_5_3_3()
        {
            // Plus grand moment de traverse IPE 360 : 170,11 kN.m.
            var f = HangarSecondaryDesign.Forces(S, HangarLayout.Build(S), 170.11);
            Assert.Equal(489.8, f.FlangeForceKN, 1);          // 170,11 / (360 - 12,7)
            Assert.Equal(3, f.RestrainedFrames);              // 6 portiques, 2 poutres au vent
            Assert.Equal(20308.5, f.GirderSpanMm, 1);         // 2 x 10 154,3
            Assert.Equal(33.16, f.ImperfectionMm, 2);         // sqrt(0,5 (1 + 1/3)) x L / 500
            Assert.Equal(1.177, f.StabilisingLoadKNm, 3);     // 3 x 489,8 x 8 (33,16 + 8,12) / L^2
            Assert.Equal(11.95, f.StabilisingShearKN, 2);
            Assert.Equal(36.17, f.GirderShearKN, 2);          // 24,22 + 11,95
            Assert.Equal(60.69, f.WallDiagonalKN, 2);         // (36,17 + 6,75) x sqrt 2
        }

        [Fact]
        public void Rod_resistance_is_governed_by_the_thread()
        {
            double n = HangarSecondaryDesign.RodTension(20, SteelGrade.S235, Fr, out double gross, out double threaded);
            Assert.Equal(73.8, gross / 1e3, 1);
            Assert.Equal(63.5, threaded / 1e3, 1);
            Assert.Equal(threaded, n);
        }

        [Fact]
        public void Optimized_hangar_has_a_valid_secondary_structure()
        {
            var r = HangarDesignModule.Optimize(new HangarSettings());
            Assert.True(r.IsValid);
            Assert.Equal(4, r.SecondaryMembers.Count());
            Assert.All(r.SecondaryMembers, m => Assert.True(m.IsValid, m.Role));
            Assert.Equal(20, r.Settings.BracingRodDiameterMm);   // M16 : 0,9 x 157 x 360 / 1,25 = 40,7 kN < 43,8 kN
            Assert.Equal("IPE 220", r.Settings.GablePostSection);
        }
    }
}

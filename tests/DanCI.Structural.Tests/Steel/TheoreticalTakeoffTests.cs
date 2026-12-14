using System.Linq;
using DanCI.Structural.Steel.Configuration;
using DanCI.Structural.Steel.Generation;
using DanCI.Structural.Steel.Model;
using DanCI.Structural.Steel.Takeoff;
using Xunit;

namespace DanCI.Structural.Tests.Steel
{
    public class TheoreticalTakeoffTests
    {
        [Fact]
        public void Le_Quantitatif_Des_Poteaux_Se_Verifie_A_La_Main()
        {
            SteelStructureModel model = SteelStructureGenerator.Generate(SteelProjectConfig.CreateDemoHangar()).Model;
            var lines = TheoreticalTakeoff.Compute(model);

            TakeoffLine columns = lines.Single(l => l.Role == MemberRole.Column);
            Assert.Equal(18, columns.Count);
            Assert.Equal(108.0, columns.TotalLengthM, 6);       // 18 x 6 m
            Assert.Equal(108.0 * 117.0, columns.MassKg, 6);      // HEB 300 : 117 kg/m

            TakeoffLine chords = lines.Single(l => l.Role == MemberRole.TopChord);
            Assert.Equal(18 * System.Math.Sqrt(109.0), chords.TotalLengthM, 6); // 18 rampants de 10,44 m
            Assert.Equal(chords.TotalLengthM * 66.3, chords.MassKg, 6);        // IPE 400
        }

        [Fact]
        public void Le_Quantitatif_Couvre_Toutes_Les_Barres()
        {
            SteelStructureModel model = SteelStructureGenerator.Generate(SteelProjectConfig.CreateDemoHangar()).Model;
            var lines = TheoreticalTakeoff.Compute(model);

            Assert.Equal(model.Members.Count, lines.Sum(l => l.Count));
            Assert.Equal(model.Members.Sum(m => m.Length) / 1000.0, lines.Sum(l => l.TotalLengthM), 6);
            Assert.True(TheoreticalTakeoff.TotalMassKg(lines) > 0);
        }
    }
}

using System.Collections.Generic;
using System.Linq;
using DanCI.BOQ.Core.Configuration;
using DanCI.BOQ.Core.Engine;
using DanCI.BOQ.Core.Model;
using DanCI.BOQ.Core.Validation;
using Xunit;

namespace DanCI.BOQ.Tests
{
    public class PlausibilityChecksTests
    {
        private static ElementQuantity Q(long id, string cat, string kind, BoqUnit unit, double v, string host = null)
        {
            var q = new ElementQuantity
            {
                ElementId = id, Category = cat, Kind = kind, Unit = unit, Value = v, Material = "Béton C25/30", Family = "F", TypeName = "T",
                Level = "RDC", MethodCode = "T", Parameters = new Dictionary<string, string>()
            };
            if (host != null) { q.Parameters["HoteCategorie"] = host; q.Reliability = Reliability.Estimated; q.Assumption = "ratio"; }
            return q;
        }

        [Fact]
        public void Ratios_dans_ou_hors_fourchette_et_completude()
        {
            BoqConfiguration c = ConfigurationLoader.LoadDirectory(TestData.ConfigDirectory()).Configuration;
            BoqResult boq = new BoqEngine().Build(new[]
            {
                Q(1, "OST_StructuralColumns", QuantityKinds.ConcreteVolume, BoqUnit.CubicMeter, 10),
                Q(2, "OST_StructuralColumns", QuantityKinds.Reinforcement, BoqUnit.Kilogram, 1500, "OST_StructuralColumns"),   // 150 kg/m3 : conforme
                Q(3, "OST_StructuralFraming", QuantityKinds.ConcreteVolume, BoqUnit.CubicMeter, 10),
                Q(4, "OST_StructuralFraming", QuantityKinds.Reinforcement, BoqUnit.Kilogram, 3000, "OST_StructuralFraming"),   // 300 kg/m3 : a verifier
                Q(5, "OST_StructuralColumns", QuantityKinds.Formwork, BoqUnit.SquareMeter, 120)
            }, c);
            var checks = PlausibilityChecks.Build(boq);
            Assert.Equal(PlausibilityChecks.Ok, checks.Single(x => x.Subject == "Armatures / béton — poteaux").Status);
            Assert.Equal(PlausibilityChecks.Check, checks.Single(x => x.Subject == "Armatures / béton — poutres").Status);
            Assert.Equal("225,0 kg/m³", checks.Single(x => x.Subject == "Armatures / béton armé (ensemble)").Value);
            Assert.Equal(PlausibilityChecks.Ok, checks.Single(x => x.Subject == "Coffrage / béton de superstructure").Status);   // 6 m2/m3
            Assert.Equal(PlausibilityChecks.Check, checks.Single(x => x.Subject == "Lignes sans prix unitaire").Status);
            Assert.All(checks, x => Assert.False(string.IsNullOrWhiteSpace(x.Advice)));
        }
    }
}

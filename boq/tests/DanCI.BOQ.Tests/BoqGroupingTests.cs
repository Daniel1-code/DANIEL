using System.Collections.Generic;
using System.Linq;
using DanCI.BOQ.Core.Engine;
using DanCI.BOQ.Core.Model;
using Xunit;

namespace DanCI.BOQ.Tests
{
    /// <summary>Organisation du BOQ : corps d'etat > lot > categorie Revit (ou nature) > types.</summary>
    public class BoqGroupingTests
    {
        private static BoqLine Line(string code, string kind, string category, string label)
        {
            var l = new BoqLine { Code = code, Designation = code };
            l.Contributions.Add(new LineContribution(new ElementQuantity { Kind = kind, Category = category, CategoryLabel = label }, "R"));
            return l;
        }

        [Fact]
        public void Les_lignes_sont_regroupees_par_categorie_Revit_puis_par_nature()
        {
            var lines = new List<BoqLine>
            {
                Line("03.01", QuantityKinds.ConcreteVolume, "OST_StructuralColumns", "Poteaux porteurs"),
                Line("03.02", QuantityKinds.ConcreteVolume, "OST_StructuralFraming", "Ossature"),
                Line("03.03", QuantityKinds.Formwork, "OST_StructuralColumns", "Poteaux porteurs"),
                Line("03.04", QuantityKinds.ConcreteVolume, "OST_StructuralColumns", "Poteaux porteurs"),
                Line("03.05", QuantityKinds.Reinforcement, "OST_StructuralFraming", "Ossature")
            };
            var grouped = BoqEngine.GroupLines(lines);
            Assert.Equal(new[] { "03.01", "03.04", "03.02", "03.03", "03.05" }, grouped.Select(l => l.Code));
            Assert.Equal(new[] { "Poteaux porteurs", "Poteaux porteurs", "Ossature", "Coffrages", "Armatures" }, grouped.Select(l => l.Group));
        }

        [Fact]
        public void Le_BOQ_descriptif_se_decoupe_niveau_par_niveau()
        {
            var line = new BoqLine { Code = "03.01", LotCode = "03", Designation = "Poteaux", Unit = BoqUnit.CubicMeter, NetQuantity = 3m, Quantity = 3m, UnitPrice = 100m, Amount = 300m };
            line.Contributions.Add(new LineContribution(new ElementQuantity { ElementId = 1, Kind = QuantityKinds.ConcreteVolume, Category = "OST_StructuralColumns", CategoryLabel = "Poteaux", Level = "RDC", Value = 1, Unit = BoqUnit.CubicMeter }, "R"));
            line.Contributions.Add(new LineContribution(new ElementQuantity { ElementId = 2, Kind = QuantityKinds.ConcreteVolume, Category = "OST_StructuralColumns", CategoryLabel = "Poteaux", Level = "R+1", Value = 2, Unit = BoqUnit.CubicMeter }, "R"));
            var boq = new BoqResult();
            var lot = new BoqLotResult { Code = "03", Designation = "Superstructure", Trade = Trades.Structure, Total = 300m };
            lot.Lines.Add(line);
            boq.Lots.Add(lot);
            var rows = DanCI.BOQ.Core.Pricing.DescriptiveBoq.BuildByLevel(boq, null, new[] { "RDC", "R+1" });
            Assert.Equal(2, rows.Count);
            Assert.StartsWith("NIVEAU 1", rows[0].LevelHeader);
            Assert.Equal("RDC", rows[0].Level);
            Assert.Equal(1m, rows[0].Quantity);
            Assert.Equal(2m, rows[1].Quantity);
            Assert.Contains("RDC", rows[0].Composition);
            Assert.DoesNotContain("R+1", rows[0].Composition);
        }

        [Fact]
        public void Le_BPU_se_decoupe_niveau_par_niveau_avec_le_meme_prix()
        {
            var line = new BoqLine { Code = "03.01", ArticleCode = "03.01", LotCode = "03", Designation = "Poteaux", Unit = BoqUnit.CubicMeter, NetQuantity = 3m, Quantity = 3m, UnitPrice = 100m, Amount = 300m };
            line.Contributions.Add(new LineContribution(new ElementQuantity { ElementId = 1, Kind = QuantityKinds.ConcreteVolume, Category = "OST_StructuralColumns", Level = "RDC", Value = 1, Unit = BoqUnit.CubicMeter }, "R"));
            line.Contributions.Add(new LineContribution(new ElementQuantity { ElementId = 2, Kind = QuantityKinds.ConcreteVolume, Category = "OST_StructuralColumns", Level = "R+1", Value = 2, Unit = BoqUnit.CubicMeter }, "R"));
            var boq = new BoqResult();
            var lot = new BoqLotResult { Code = "03", Designation = "Superstructure", Trade = Trades.Structure, Total = 300m };
            lot.Lines.Add(line);
            boq.Lots.Add(lot);
            var rows = DanCI.BOQ.Core.Pricing.UnitPriceSchedule.BuildByLevel(boq, null, new[] { "RDC", "R+1" }).Where(r => !r.IsVariant).ToList();
            Assert.Equal(2, rows.Count);
            Assert.StartsWith("NIVEAU 1", rows[0].LevelHeader);
            Assert.Equal(1m, rows[0].Quantity);
            Assert.Equal(2m, rows[1].Quantity);
            Assert.All(rows, r => Assert.Equal(100m, r.UnitPrice));
            Assert.Equal(rows[0].PriceKey, rows[1].PriceKey);
        }

        [Fact]
        public void Plomberie_et_electricite_sont_des_lots_techniques()
        {
            Assert.Equal(Trades.Technical, Trades.Of("09"));
            Assert.Equal(Trades.Technical, Trades.Of("10"));
            Assert.True(Trades.Order(Trades.Finishing) < Trades.Order(Trades.Technical));
            Assert.True(Trades.Order(Trades.Technical) < Trades.Order(Trades.External));
        }
    }
}

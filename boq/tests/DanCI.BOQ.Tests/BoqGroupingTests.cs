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
        public void Plomberie_et_electricite_sont_des_lots_techniques()
        {
            Assert.Equal(Trades.Technical, Trades.Of("09"));
            Assert.Equal(Trades.Technical, Trades.Of("10"));
            Assert.True(Trades.Order(Trades.Finishing) < Trades.Order(Trades.Technical));
            Assert.True(Trades.Order(Trades.Technical) < Trades.Order(Trades.External));
        }
    }
}

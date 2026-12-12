using System.Linq;
using DanCI.BOQ.Core.Dashboard;
using DanCI.BOQ.Core.Model;
using DanCI.BOQ.Export;
using Xunit;

namespace DanCI.BOQ.Tests
{
    /// <summary>0.230.0 : prix ecrits dans Revit et vue 3D par cout.</summary>
    public class ElementCostTests
    {
        [Fact]
        public void Parts_des_elements_retombent_sur_les_lignes()
        {
            ExportContext ctx = ExportTests.Context();
            var costs = ElementCosts.Build(ctx.Boq);
            Assert.NotEmpty(costs);
            foreach (BoqLine line in ctx.Boq.AllLines.Where(l => l.Contributions.Count > 0))
            {
                var parts = costs.SelectMany(c => c.Parts).Where(p => p.Code == line.Code).ToList();
                Assert.Equal(line.Quantity, parts.Sum(p => p.Quantity));
                if (line.Amount.HasValue)
                {
                    Assert.Equal(line.Amount.Value, parts.Sum(p => p.Amount.Value));
                    Assert.All(parts, p => Assert.Equal(line.UnitPrice, p.UnitPrice));
                }
                else
                {
                    Assert.All(parts, p => { Assert.Null(p.Amount); Assert.Null(p.UnitPrice); }); // jamais de prix invente
                }
            }
            // Total des elements entierement chiffres + parts chiffrees des autres = total du devis chiffre.
            decimal priced = ctx.Boq.AllLines.Where(l => l.Contributions.Count > 0).Sum(l => l.Amount ?? 0m);
            Assert.Equal(priced, costs.Sum(c => c.Amount));

            ElementCost rebarHost = costs.First(c => c.Parts.Any(p => p.Code == "03.08"));
            Assert.True(rebarHost.MissingPrice);
            Assert.Contains("sans prix", rebarHost.Detail);
            ElementCost first = costs.First(c => !c.MissingPrice);
            Assert.Contains(" × ", first.Detail);
            Assert.NotNull(first.Main.UnitPrice);
        }

        [Fact]
        public void Seuils_par_quantiles()
        {
            var t = ElementCosts.Thresholds(new[] { 1m, 2m, 3m, 4m, 5m, 6m, 7m, 8m, 9m, 10m }, 5);
            Assert.Equal(new[] { 2m, 4m, 6m, 8m }, t);
            Assert.Empty(ElementCosts.Thresholds(new[] { 5m }, 5));
            Assert.Empty(ElementCosts.Thresholds(new[] { 5m, 5m, 5m }, 5));   // tous egaux : une seule classe
            Assert.Equal(new[] { 1m }, ElementCosts.Thresholds(new[] { 1m, 1m, 1m, 9m }, 5));
        }

        [Fact]
        public void Coloration_par_cout_rouge_cher_violet_sans_prix()
        {
            ExportContext ctx = ExportTests.Context();
            ColoringResult cost = ModelColoring.Build(ctx.Boq, ColoringMode.Cost);
            var costs = ElementCosts.Build(ctx.Boq).Where(c => !c.Ref.IsLinked).ToList();
            Assert.Equal(costs.Count, cost.Colors.Count);
            Assert.Equal(cost.Colors.Count, cost.Legend.Sum(l => l.Count));
            foreach (ElementCost c in costs.Where(c => c.MissingPrice))
            {
                Assert.Equal(ModelColoring.NoPriceColor, cost.Colors[c.Ref.ElementId]);
            }
            var priced = costs.Where(c => !c.MissingPrice).OrderBy(c => c.Amount).ToList();
            if (priced.Count >= 2 && priced[0].Amount < priced[priced.Count - 1].Amount)
            {
                Assert.Equal(Palette.Green, cost.Colors[priced[0].Ref.ElementId]);
                Assert.Equal(Palette.Red, cost.Colors[priced[priced.Count - 1].Ref.ElementId]);
            }
            Assert.Equal("Sans prix", cost.Legend.Last().Label);
        }
    }
}

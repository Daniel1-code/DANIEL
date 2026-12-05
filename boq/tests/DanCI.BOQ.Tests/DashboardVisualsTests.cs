using System.Collections.Generic;
using System.Linq;
using DanCI.BOQ.Core.Dashboard;
using DanCI.BOQ.Core.Engine;
using DanCI.BOQ.Core.Model;
using DanCI.BOQ.Export;
using Xunit;

namespace DanCI.BOQ.Tests
{
    /// <summary>Visuels du tableau de bord (0.121.0) : tout vient du BOQ par niveau, rien n'est invente.</summary>
    public class DashboardVisualsTests
    {
        private static readonly string[] Levels = { "Fondation", "RDC", "Étage 1", "Toiture" };

        private static (ExportContext Ctx, List<LevelBlock> Blocks) Data()
        {
            ExportContext ctx = LevelBreakdownTests.Context();
            return (ctx, LevelBreakdown.Build(ctx.Boq, Levels));
        }

        [Fact]
        public void Les_etages_suivent_les_altitudes_et_la_somme_redonne_le_devis()
        {
            var (ctx, blocks) = Data();
            var elev = new Dictionary<string, double> { ["Toiture"] = 9.6, ["Fondation"] = -1.5, ["RDC"] = 0, ["Étage 1"] = 3.2 };
            DashboardVisuals v = DashboardVisuals.Build(blocks, elev, null, null, null, "USD");
            Assert.Equal(new[] { "Fondation", "RDC", "Étage 1", "Toiture" }, v.Levels.Select(l => l.Level));
            Assert.Equal("RDC (± 0,00 m)", v.Levels[1].Label);
            decimal sum = v.Levels.Sum(l => l.Amount) + (v.Unassigned?.Amount ?? 0m);
            Assert.Equal(ctx.Boq.Lots.Sum(l => l.Total), sum);
            Assert.Equal(1m, v.Levels.Sum(l => l.Share) + (v.Unassigned?.Share ?? 0m), 6);
        }

        [Fact]
        public void Le_beton_est_la_somme_des_m3_nets_des_lots_02_et_03_du_niveau()
        {
            var (_, blocks) = Data();
            DashboardVisuals v = DashboardVisuals.Build(blocks, null, null, null, null, "USD");
            foreach (LevelSlab s in v.Levels)
            {
                LevelBlock b = blocks.First(x => x.Level == s.Level);
                decimal expected = b.Lots.Where(l => l.Code == "02" || l.Code == "03").SelectMany(l => l.Articles)
                    .Where(a => a.Unit == BoqUnit.CubicMeter).Sum(a => a.NetQuantity);
                Assert.Equal(expected, s.ConcreteM3);
            }
        }

        [Fact]
        public void Corps_d_etat_montants_et_parts_coherents()
        {
            var (_, blocks) = Data();
            DashboardVisuals v = DashboardVisuals.Build(blocks, null, null, null, null, "USD");
            Assert.True(v.HasTrades);
            Assert.Equal(blocks.Sum(b => b.Total), v.Trades.Sum(t => t.Amount));
            Assert.All(v.Trades, t => Assert.True(t.ArticleCount > 0));
            Assert.Equal(v.Trades.OrderByDescending(t => t.Amount).Select(t => t.Trade), v.Trades.Select(t => t.Trade));
        }

        [Fact]
        public void Sans_planning_ni_tableau_de_bord_rien_n_est_invente()
        {
            var (_, blocks) = Data();
            DashboardVisuals v = DashboardVisuals.Build(blocks, null, null, null, null, "USD");
            Assert.False(v.HasSCurve);
            Assert.Empty(v.SCurve);
            Assert.Empty(v.Health);
            DashboardVisuals empty = DashboardVisuals.Build(null, null, null, null, null, "USD");
            Assert.False(empty.HasLevels);
            Assert.False(empty.HasConcrete);
            Assert.Null(empty.Unassigned);
        }

        [Fact]
        public void Radar_de_sante_reprend_les_chiffres_du_tableau_de_bord()
        {
            var (ctx, blocks) = Data();
            BoqDashboard d = BoqDashboard.Build(ctx.Boq, ctx.Audit, ctx.Quantities, ctx.Project);
            DashboardVisuals v = DashboardVisuals.Build(blocks, null, d, null, null, "USD");
            Assert.Equal(5, v.Health.Count);
            Assert.Equal((double)d.PriceCoverage, v.Health.First(h => h.Label == "Prix").Value);
            Assert.Null(v.Health.First(h => h.Label == "Charte").Value);
            Assert.All(v.Health.Where(h => h.Value.HasValue), h => Assert.InRange(h.Value.Value, 0.0, 1.0));
            DashboardVisuals withCharter = DashboardVisuals.Build(blocks, null, d, null, 72, "USD");
            Assert.Equal(0.72, withCharter.Health.First(h => h.Label == "Charte").Value.Value, 6);
        }
    }
}

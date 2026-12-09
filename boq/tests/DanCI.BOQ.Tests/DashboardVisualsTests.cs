using System;
using System.Collections.Generic;
using System.Linq;
using DanCI.BOQ.Core.Dashboard;
using DanCI.BOQ.Core.Engine;
using DanCI.BOQ.Core.Model;
using DanCI.BOQ.Core.Planning;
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
        [Fact]
        public void Cartes_materiaux_suivent_la_maquette_acier_et_bois_sans_beton()
        {
            // 0.199.0 : une maquette sans beton n'affiche ni beton, ni armatures, ni coffrage ;
            // elle affiche ses vrais materiaux (acier, bois) avec les noms des materiaux Revit.
            ElementQuantity Q(long id, string kind, double value, BoqUnit unit, string material) => new ElementQuantity
            { ElementId = id, Kind = kind, Value = value, Unit = unit, Material = material, Level = "RDC", Reliability = Reliability.Measured };
            var block = new LevelBlock { Level = "RDC" };
            var steel = new LevelLot { Code = "04", Designation = "Charpente métallique" };
            var a1 = new LevelArticle { Code = "04.01", Unit = BoqUnit.Kilogram, NetQuantity = 2500m };
            a1.Elements.Add(Q(1, QuantityKinds.StructuralSteel, 1500, BoqUnit.Kilogram, "Acier S355"));
            a1.Elements.Add(Q(2, QuantityKinds.StructuralSteel, 1000, BoqUnit.Kilogram, "Acier S235"));
            steel.Articles.Add(a1);
            var wood = new LevelLot { Code = "06", Designation = "Charpente bois" };
            var a2 = new LevelArticle { Code = "06.01", Unit = BoqUnit.CubicMeter, NetQuantity = 3.5m };
            a2.Elements.Add(Q(3, QuantityKinds.Timber, 3.5, BoqUnit.CubicMeter, "Bois lamellé-collé GL24h"));
            wood.Articles.Add(a2);
            block.Lots.Add(steel);
            block.Lots.Add(wood);
            DashboardVisuals v = DashboardVisuals.Build(new List<LevelBlock> { block }, null, null, null, null, "USD");
            Assert.DoesNotContain(v.Kpis, k => k.Label == "Béton" || k.Label == "Armatures" || k.Label == "Coffrage");
            KpiTile acier = Assert.Single(v.Kpis, k => k.Label == "Acier de charpente");
            Assert.Equal(2.5m, acier.Value);
            Assert.Equal("t", acier.Unit);
            Assert.Equal("Acier S355 · Acier S235", acier.Materials);
            KpiTile bois = Assert.Single(v.Kpis, k => k.Label == "Bois");
            Assert.Equal(3.5m, bois.Value);
            Assert.Equal("m³", bois.Unit);
            Assert.Equal("Bois lamellé-collé GL24h", bois.Materials);
            Assert.Equal("Éléments lus dans la maquette", v.Kpis.Last().Label);
            Assert.Equal(3, v.Kpis.Count);
        }

        [Fact]
        public void Cartes_MEP_plomberie_et_electricite_suivent_la_maquette()
        {
            // 0.200.0 : canalisations (longueur), appareils sanitaires (nombre, noms des types), luminaires ;
            // chaque carte porte sa discipline. Pas de beton : pas de carte beton.
            ElementQuantity Q(long id, string kind, string cat, double value, BoqUnit unit, string material, string type) => new ElementQuantity
            { ElementId = id, Kind = kind, Category = cat, Value = value, Unit = unit, Material = material, TypeName = type, Level = "RDC", Reliability = Reliability.Measured };
            var block = new LevelBlock { Level = "RDC" };
            var plb = new LevelLot { Code = "09", Designation = "Plomberie" };
            var pipes = new LevelArticle { Code = "09.01", Unit = BoqUnit.LinearMeter, NetQuantity = 42m };
            pipes.Elements.Add(Q(1, QuantityKinds.Length, "OST_PipeCurves", 30, BoqUnit.LinearMeter, "PVC", "Eaux usées"));
            pipes.Elements.Add(Q(2, QuantityKinds.Length, "OST_PipeCurves", 12, BoqUnit.LinearMeter, "Cuivre", "Eau froide"));
            plb.Articles.Add(pipes);
            var wc = new LevelArticle { Code = "09.02", Unit = BoqUnit.Each, NetQuantity = 3m };
            for (int i = 0; i < 2; i++) wc.Elements.Add(Q(10 + i, QuantityKinds.Count, "OST_PlumbingFixtures", 1, BoqUnit.Each, null, "WC suspendu"));
            wc.Elements.Add(Q(12, QuantityKinds.Count, "OST_PlumbingFixtures", 1, BoqUnit.Each, null, "Lavabo"));
            plb.Articles.Add(wc);
            var ele = new LevelLot { Code = "10", Designation = "Électricité" };
            var lum = new LevelArticle { Code = "10.02", Unit = BoqUnit.Each, NetQuantity = 4m };
            for (int i = 0; i < 4; i++) lum.Elements.Add(Q(20 + i, QuantityKinds.Count, "OST_LightingFixtures", 1, BoqUnit.Each, null, "Plafonnier LED"));
            ele.Articles.Add(lum);
            block.Lots.Add(plb);
            block.Lots.Add(ele);
            DashboardVisuals v = DashboardVisuals.Build(new List<LevelBlock> { block }, null, null, null, null, "USD");
            Assert.DoesNotContain(v.Kpis, k => k.Label == "Béton");
            KpiTile can = Assert.Single(v.Kpis, k => k.Label == "Canalisations");
            Assert.Equal(42m, can.Value);
            Assert.Equal(DashboardVisuals.Plumbing, can.Discipline);
            Assert.Equal("PVC · Cuivre", can.Materials);
            KpiTile san = Assert.Single(v.Kpis, k => k.Label == "Appareils sanitaires");
            Assert.Equal(3m, san.Value);
            Assert.Equal("WC suspendu · Lavabo", san.Materials);
            KpiTile lux = Assert.Single(v.Kpis, k => k.Label == "Luminaires");
            Assert.Equal(4m, lux.Value);
            Assert.Equal(DashboardVisuals.Electrical, lux.Discipline);
            Assert.DoesNotContain(v.Kpis, k => k.Label == "Appareillage et tableaux");
            Assert.Equal("Éléments lus dans la maquette", v.Kpis.Last().Label);
        }

            [Fact]
        public void Cartes_chiffres_et_fiche_des_niveaux_viennent_du_metre()
        {
            var (ctx, blocks) = Data();
            BoqDashboard d = BoqDashboard.Build(ctx.Boq, ctx.Audit, ctx.Quantities, ctx.Project);
            DashboardVisuals v = DashboardVisuals.Build(blocks, null, d, null, null, "USD");
            KpiTile beton = v.Kpis.FirstOrDefault(k => k.Label == "Béton");
            KeyQuantity key = d.KeyQuantities.FirstOrDefault(k => k.Kind == QuantityKinds.ConcreteVolume && k.Unit == BoqUnit.CubicMeter);
            if (key != null)
            {
                Assert.NotNull(beton);
                Assert.Equal(key.Value, beton.Value);
                Assert.Equal(v.Levels.Count, beton.PerLevel.Count);
            }
            KpiTile count = v.Kpis.Last();
            Assert.Equal("Éléments lus dans la maquette", count.Label);
            Assert.Equal(d.ElementCount > 0 ? d.ElementCount : count.PerLevel.Sum(), count.Value);
            foreach (LevelSlab s in v.Levels)
            {
                Assert.InRange(s.Items.Count, 0, 5);
                Assert.All(s.Items, i => Assert.InRange(i.Bar, 0.0, 1.0));
                Assert.All(s.Items, i => Assert.Contains(i.Origin, new[] { OriginText.Model, OriginText.Estimated, OriginText.Manual, "manquant" }));
            }
            Assert.InRange(v.Extract.Count, 1, DashboardVisuals.ExtractSize);
            Assert.Equal(v.Extract.Select(e => e.Code).OrderBy(c => c, StringComparer.Ordinal), v.Extract.Select(e => e.Code));
            Assert.Equal(d.HealthScore, v.HealthScore);
        }

        [Fact]
        public void Origine_en_clair()
        {
            Assert.Equal("modèle", OriginText.OfShare(1m));
            Assert.Equal("estimé", OriginText.OfShare(0m));
            Assert.Equal("64 % modèle", OriginText.OfShare(0.64m));
            Assert.Equal("estimé", OriginText.Of(Reliability.Estimated));
        }

        [Fact]
        public void Simulation_4D_semaine_par_semaine_et_reel_seulement_si_saisi()
        {
            BoqResult boq = WorkPlanTests.RealisticBoqPublic();
            WorkPlan plan = WorkPlanner.Build(boq, WorkPlanTests.LevelsPublic, "RDC", WorkPlanTests.SettingsPublic(), new DateTime(2027, 1, 4));
            List<LevelBlock> blocks = LevelBreakdown.Build(boq, WorkPlanTests.LevelsPublic);
            DashboardVisuals v = DashboardVisuals.Build(blocks, null, null, plan, null, "USD", new DateTime(2027, 2, 10));
            Assert.True(v.HasWeeks);
            Assert.Null(v.ActualProgress);
            Assert.True(v.TodayWeek >= 0);
            for (int w = 1; w < v.Weeks.Count; w++)
            {
                Assert.True(v.Weeks[w].Planned >= v.Weeks[w - 1].Planned);
                for (int i = 0; i < v.Levels.Count; i++) Assert.True(v.Weeks[w].LevelProgress[i] >= v.Weeks[w - 1].LevelProgress[i] - 1e-9);
            }
            Assert.Equal(1.0, v.Weeks.Last().Planned, 6);
            Assert.All(v.Weeks.Last().LevelProgress.Where((p, i) => plan.Tasks.Any(t => t.Level == v.Levels[i].Level)), p => Assert.Equal(1.0, p, 6));
            plan.Tasks[0].ActualPercent = 100;
            DashboardVisuals withActual = DashboardVisuals.Build(blocks, null, null, plan, null, "USD", new DateTime(2027, 2, 10));
            Assert.NotNull(withActual.ActualProgress);
            Assert.InRange(withActual.ActualProgress.Value, 0.0, 1.0);
            Assert.Equal(-1, DashboardVisuals.Build(blocks, null, null, plan, null, "USD", new DateTime(2030, 1, 1)).TodayWeek);
        }
    }
}

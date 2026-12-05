using System.Collections.Generic;
using System.Linq;
using DanCI.BOQ.Core.Configuration;
using DanCI.BOQ.Core.Engine;
using DanCI.BOQ.Core.Model;
using DanCI.BOQ.Core.Planning;
using DanCI.BOQ.Core.Pricing;
using DanCI.BOQ.Core.Rules;
using Xunit;

namespace DanCI.BOQ.Tests
{
    public class SubDetailTests
    {
        private static ElementQuantity Concrete(long id, double m3) => new ElementQuantity
        {
            ElementId = id, Category = "OST_StructuralColumns", Kind = QuantityKinds.ConcreteVolume, Unit = BoqUnit.CubicMeter,
            Value = m3, Material = "Béton C25/30", Family = "Poteau béton", TypeName = "Poteau 30x30", Level = "RDC", MethodCode = "T",
            Parameters = new Dictionary<string, string> { ["ClasseBeton"] = "C25/30" }
        };

        private static (BoqResult Boq, BoqConfiguration Config) Model()
        {
            BoqConfiguration c = ConfigurationLoader.LoadDirectory(TestData.ConfigDirectory()).Configuration;
            c.Prices = new PriceLibrary
            {
                SchemaVersion = 1, Name = "t",
                Prices = { new PriceEntry { Code = "03.01", UnitPrice = 200m, Currency = Currency.USD, Unit = BoqUnit.CubicMeter, Source = "t" } }
            };
            BoqResult boq = new BoqEngine().Build(new[] { Concrete(1, 10), Concrete(2, 6) }, c);
            return (boq, c);
        }

        [Fact]
        public void Configuration_livree_sans_aucun_prix_invente()
        {
            BoqConfiguration c = ConfigurationLoader.LoadDirectory(TestData.ConfigDirectory()).Configuration;
            Assert.NotNull(c.SubDetail);
            Assert.Null(c.SubDetail.HourlyRate);
            Assert.NotEmpty(c.SubDetail.MaterialPrices);
            Assert.All(c.SubDetail.MaterialPrices, m => Assert.Null(m.Price));
            Assert.Equal(1m, c.SubDetail.SaleCoefficient);
            var (boq, cfg) = Model();
            var rows = PriceSubDetail.Build(boq, cfg.Materials, cfg.Planning, c.SubDetail, cfg.Prices);
            Assert.NotEmpty(rows);
            Assert.All(rows, r =>
            {
                Assert.False(r.IsComplete);
                Assert.Null(r.SalePrice);
                Assert.Contains(r.Missing, m => m.Contains("taux horaire"));
            });
        }

        [Fact]
        public void Deboursé_sec_beton_main_oeuvre_materiaux_materiel_et_coefficient_K()
        {
            var (boq, c) = Model();
            var s = new SubDetailSettings
            {
                HourlyRate = 5m, SiteCostsPct = 10m, OverheadPct = 10m, RiskPct = 0m, ProfitPct = 0m,
                EquipmentPctOfLabour = new Dictionary<string, decimal> { ["*"] = 10m }
            };
            foreach (var m in s.MaterialPrices) m.Price = 0m;
            s.Price(SubDetailMaterials.Cement).Price = 0.2m;    // par kg
            s.Price(SubDetailMaterials.Sand).Price = 20m;       // par m3
            s.Price(SubDetailMaterials.Gravel).Price = 30m;
            s.Price(SubDetailMaterials.Water).Price = 0.01m;    // par litre
            Assert.Equal(1.21m, s.SaleCoefficient);
            var planning = new PlanningSettings();              // 03.* m3 : 6/j, equipe 6, 8 h -> 8 h.h/m3
            var rows = PriceSubDetail.Build(boq, c.Materials, planning, s, c.Prices).Where(r => r.ArticleCode == "03.01").ToList();
            Assert.NotEmpty(rows);
            SubDetailRow r0 = rows[0];
            Assert.True(r0.HasComposition);
            Assert.Equal(8.0, r0.UnitHours, 6);
            Assert.Equal(40m, r0.Labour);                       // 8 h x 5
            Assert.Equal(4m, r0.Equipment);                     // 10 % MO
            // Quantites par m3 du dosage C25/30 (pertes de coefficients.json si le PU porte sur la quantite nette).
            decimal f = boq.PricedQuantity == PricedQuantity.Nette ? boq.AllLines.First(l => l.Code == r0.Code).CoefficientFactor : 1m;
            decimal expectedMat = 350m * f * 0.2m + 0.43m * f * 20m + 0.83m * f * 30m + 175m * f * 0.01m; // dose a 350 kg/m3
            Assert.Equal(expectedMat, r0.Materials.Value, 2);
            Assert.Equal(System.Math.Round(40m + 4m + r0.Materials.Value, 2), r0.DryCost);
            Assert.Equal(System.Math.Round(r0.DryCost.Value * 1.21m, 2), r0.SalePrice);
            Assert.True(r0.IsComplete);
            Assert.Empty(r0.Missing);
            // Comparaison avec le PU du devis (200).
            Assert.Equal(System.Math.Round((200m - r0.SalePrice.Value) / r0.SalePrice.Value * 100m, 1), r0.GapPct);
        }

        [Fact]
        public void Prix_achat_manquant_signale_et_composition_du_projet()
        {
            var (boq, c) = Model();
            var s = new SubDetailSettings { HourlyRate = 5m };
            s.Price(SubDetailMaterials.Cement).Price = 0.2m;     // les autres restent vides
            SubDetailRow r = PriceSubDetail.Build(boq, c.Materials, new PlanningSettings(), s).First(x => x.ArticleCode == "03.01");
            Assert.Null(r.Materials);
            Assert.Null(r.DryCost);
            Assert.Contains(r.Missing, m => m.Contains("Sable"));
            Assert.DoesNotContain(r.Missing, m => m.Contains("Ciment"));
            // Composition du projet : remplace la composition type.
            s.Compositions.Add(new CompositionRule { Articles = new PatternList(new[] { "03.01*" }), Items = { new CompositionItem { Material = "Béton prêt à l'emploi", PerUnit = 1m } } });
            s.MaterialPrices.Add(new MaterialPrice { Material = "Béton prêt à l'emploi", Unit = "m³", Price = 90m });
            r = PriceSubDetail.Build(boq, c.Materials, new PlanningSettings(), s).First(x => x.ArticleCode == "03.01");
            Assert.Single(r.Components);
            Assert.True(r.IsComplete);
            Assert.Equal(r.Components[0].PerUnit * 90m, r.Materials.Value, 4);
        }

        [Fact]
        public void Taux_horaire_et_materiel_par_lot()
        {
            var s = new SubDetailSettings { HourlyRate = 4m, HourlyRateByLot = { ["05"] = 6m }, EquipmentPctOfLabour = { ["03"] = 15m, ["*"] = 5m } };
            Assert.Equal(6m, s.RateFor("05"));
            Assert.Equal(4m, s.RateFor("03"));
            Assert.Equal(15m, s.EquipmentPctFor("03"));
            Assert.Equal(5m, s.EquipmentPctFor("08"));
        }

        [Fact]
        public void Feuille_Excel_les_formules_retrouvent_le_deboursé_sec_et_le_prix_de_vente()
        {
            var (boq, c) = Model();
            var s = new SubDetailSettings { HourlyRate = 5m, SiteCostsPct = 10m, ProfitPct = 10m };
            foreach (var m in s.MaterialPrices) m.Price = 1m;
            var ctx = new DanCI.BOQ.Export.ExportContext { Project = new ProjectInfo { Name = "t" }, Boq = boq, Configuration = c, SubDetail = s };
            using (var wb = new ClosedXML.Excel.XLWorkbook())
            {
                DanCI.BOQ.Export.Excel.BoqWorkbookWriter.Build(wb, ctx);
                var ws = wb.Worksheet(DanCI.BOQ.Export.Excel.BoqWorkbookWriter.SubDetailSheetName);
                Assert.Equal(1.21, ws.Cell(8, 3).GetDouble(), 6);
                var rows = PriceSubDetail.Build(boq, c.Materials, c.Planning, s, c.Prices).Where(x => x.IsComplete).ToList();
                Assert.NotEmpty(rows);
                foreach (var x in rows)
                {
                    var cell = ws.Column(1).CellsUsed().First(k => k.GetString() == x.Code && k.Address.RowNumber < 200);
                    int r = cell.Address.RowNumber;
                    Assert.Equal((double)x.Materials.Value, ws.Cell(r, 8).GetDouble(), 2);
                    Assert.Equal((double)x.DryCost.Value, ws.Cell(r, 11).GetDouble(), 1);
                    Assert.Equal((double)x.SalePrice.Value, ws.Cell(r, 13).GetDouble(), 1);
                }
            }
        }

        private static ElementQuantity Door(long id, string type) => new ElementQuantity
        {
            ElementId = id, Category = "OST_Doors", Kind = QuantityKinds.Count, Unit = BoqUnit.Each, Value = 1,
            Family = "Porte simple", TypeName = type, Level = "RDC", MethodCode = "T"
        };

        private static ElementQuantity Floor(long id, string material, double m2, string finish = null) => new ElementQuantity
        {
            ElementId = id, Category = "OST_Floors", Kind = QuantityKinds.FloorFinish, Unit = BoqUnit.SquareMeter, Value = m2,
            Material = material, Family = "Sol", TypeName = "Finition", Level = "RDC", MethodCode = "T",
            Parameters = finish == null ? new Dictionary<string, string>() : new Dictionary<string, string> { ["FinitionEstimee"] = finish }
        };

        [Fact]
        public void Portes_un_bloc_porte_par_type_Revit_et_carrelage_colle_sans_prix_invente()
        {
            BoqConfiguration c = ConfigurationLoader.LoadDirectory(TestData.ConfigDirectory()).Configuration;
            BoqResult boq = new BoqEngine().Build(new[]
            {
                Door(1, "90x210"), Door(2, "90x210"), Door(3, "80x210"),
                Floor(10, "Carrelage grès 60x60", 40, "Sol"), Floor(11, "Parquet chêne", 25)
            }, c);
            SubDetailSettings s = c.SubDetail;
            Assert.NotEmpty(s.Compositions);
            Assert.All(s.MaterialPrices, m => Assert.Null(m.Price));
            var rows = PriceSubDetail.Build(boq, c.Materials, c.Planning, s);
            var doors = rows.Where(r => r.ArticleCode == "07.01").ToList();
            Assert.Equal(2, doors.Count);
            Assert.Contains(doors, r => r.Components.Any(k => k.Material == "Bloc-porte — Porte simple : 90x210" && k.PerUnit == 1m && k.Unit == "U"));
            Assert.Contains(doors, r => r.Components.Any(k => k.Material == "Bloc-porte — Porte simple : 80x210"));
            Assert.All(doors, r => Assert.Contains(r.Components, k => k.Material.StartsWith("Quincaillerie")));
            Assert.All(doors, r => Assert.Contains(r.Missing, m => m.Contains("Bloc-porte")));
            SubDetailRow tile = rows.Single(r => r.ArticleCode == "08.14");
            Assert.Contains(tile.Components, k => k.Material == "Carreau de sol — Carrelage grès 60x60");
            Assert.Contains(tile.Components, k => k.Material == "Mortier-colle");
            Assert.Contains(tile.Components, k => k.Material == "Joint de carrelage");
            // Revetement de sol generique : composition carrelage seulement si le materiau Revit est un carrelage.
            SubDetailRow parquet = rows.Single(r => r.ArticleCode == "08.03");
            Assert.False(parquet.HasComposition);
            // Avec des prix saisis, le sous-detail de la porte est complet.
            s = SubDetailSettings.Merge(new SubDetailSettings { HourlyRate = 5m }, c.SubDetail);
            foreach (var m in s.MaterialPrices) m.Price = 2m;
            s.MaterialPrices.Add(new MaterialPrice { Material = "Bloc-porte — Porte simple : 90x210", Unit = "U", Price = 150m });
            SubDetailRow d90 = PriceSubDetail.Build(boq, c.Materials, c.Planning, s).First(r => r.Components.Any(k => k.Material.EndsWith("90x210")));
            Assert.True(d90.IsComplete);
            Assert.Equal(d90.Components.Sum(k => k.Amount.Value), d90.Materials.Value);
            Assert.Contains(d90.Components, k => k.Amount == 150m * k.PerUnit);
        }

        [Fact]
        public void Fusion_projet_installation_ne_modifie_pas_le_projet()
        {
            var inst = new SubDetailSettings { Compositions = { new CompositionRule { Articles = new PatternList(new[] { "07.01*" }) } } };
            inst.MaterialPrices.Add(new MaterialPrice { Material = "Mortier-colle", Unit = "kg" });
            var project = new SubDetailSettings { HourlyRate = 3m, MaterialPrices = new List<MaterialPrice> { new MaterialPrice { Material = "Ciment", Unit = "kg", Price = 0.3m } } };
            SubDetailSettings m = SubDetailSettings.Merge(project, inst);
            Assert.Single(m.Compositions);
            Assert.Equal(0.3m, m.Price("Ciment").Price);
            Assert.Null(m.Price("Mortier-colle").Price);
            Assert.Empty(project.Compositions);
            Assert.Single(project.MaterialPrices);
            Assert.Equal("Carreau", PriceSubDetail.Fill("Carreau — {materiau}", null, null));
        }
    }
}

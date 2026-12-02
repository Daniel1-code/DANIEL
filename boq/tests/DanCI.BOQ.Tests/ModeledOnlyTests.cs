using System.Linq;
using DanCI.BOQ.Core.Configuration;
using DanCI.BOQ.Core.Engine;
using DanCI.BOQ.Core.Extraction;
using DanCI.BOQ.Core.Model;
using Xunit;

namespace DanCI.BOQ.Tests
{
    /// <summary>Metre « modelise seulement » : couches des murs, plinthes, dallages, lots.</summary>
    public class ModeledOnlyTests
    {
        private static BoqConfiguration Config() => ConfigurationLoader.LoadDirectory(TestData.ConfigDirectory()).Configuration;

        [Fact]
        public void Couches_de_mur_au_devis_sauf_ame_finitions_isolants()
        {
            var s = Config().Extraction;
            Assert.True(s.Layers.WallLayersToBoq);
            Assert.Equal(QuantityKinds.WallLayer, LayerToBoq.KindFor("OST_Walls", LayerFunctions.Finish1, "Pierre de parement", false, s));
            Assert.Equal(QuantityKinds.WallLayer, LayerToBoq.KindFor("OST_Walls", LayerFunctions.Substrate, "Plaque de ciment", false, s));
            Assert.Null(LayerToBoq.KindFor("OST_Walls", LayerFunctions.Structure, "Parpaing 20", false, s));
            Assert.Null(LayerToBoq.KindFor("OST_Walls", LayerFunctions.Finish1, "Enduit ciment", false, s));
            Assert.Null(LayerToBoq.KindFor("OST_Walls", LayerFunctions.Finish2, "Peinture acrylique", false, s));
            Assert.Null(LayerToBoq.KindFor("OST_Walls", LayerFunctions.Insulation, "Laine de roche", false, s));
            Assert.Null(LayerToBoq.KindFor("OST_Walls", LayerFunctions.Substrate, "Béton", true, s));
            Assert.Null(LayerToBoq.KindFor("OST_Walls", LayerFunctions.Finish1, "(sans matériau)", false, s));
            Assert.Equal("Pierre de parement — 30 mm", LayerToBoq.Label("Pierre de parement", 30.2));

            s.Layers.WallLayersToBoq = false;
            Assert.Null(LayerToBoq.KindFor("OST_Walls", LayerFunctions.Finish1, "Pierre de parement", false, s));
        }

        [Fact]
        public void Herisson_et_polyane_seulement_en_couches_du_sol()
        {
            var s = Config().Extraction;
            Assert.False(s.SlabsOnGrade.Hardcore);
            Assert.False(s.SlabsOnGrade.Polythene);
            Assert.True(s.SlabsOnGrade.NoRebarRatio);
            Assert.Equal(QuantityKinds.Hardcore, LayerToBoq.KindFor("OST_Floors", LayerFunctions.Substrate, "Hérisson en pierres cassées", false, s));
            Assert.Equal(QuantityKinds.Polythene, LayerToBoq.KindFor("OST_Floors", LayerFunctions.Membrane, "Film polyane 200 µ", false, s));
            Assert.Null(LayerToBoq.KindFor("OST_Floors", LayerFunctions.Finish1, "Carrelage", false, s));
        }

        [Fact]
        public void Rien_d_estime_par_defaut()
        {
            var s = Config().Extraction;
            Assert.False(s.EstimatedFinishes.Enabled);
            Assert.False(s.SecondWork.Skirtings);
            Assert.True(s.SecondWork.ModeledSkirtings);
            Assert.True(s.Formwork.LowestLevelFloorsOnGrade);
            Assert.False(new ExtractionSettings().EstimatedFinishes.Enabled);
        }

        [Fact]
        public void Couches_et_plinthes_modelisees_vers_leurs_articles()
        {
            var c = Config();
            var q = new[]
            {
                new ElementQuantity { ElementId = 1, Category = "OST_Walls", Kind = QuantityKinds.WallLayer, Unit = BoqUnit.SquareMeter, Value = 25, Material = "Pierre de parement",
                    Parameters = new System.Collections.Generic.Dictionary<string, string> { [LayerToBoq.Parameter] = "Pierre de parement — 30 mm" } },
                new ElementQuantity { ElementId = 2, Category = "OST_Cornices", TypeName = "Plinthe carrelage 10 cm", Kind = QuantityKinds.Length, Unit = BoqUnit.LinearMeter, Value = 14,
                    Parameters = new System.Collections.Generic.Dictionary<string, string> { [SkirtingRule.Parameter] = SkirtingRule.Value } },
                new ElementQuantity { ElementId = 3, Category = "OST_Floors", Kind = QuantityKinds.Hardcore, Unit = BoqUnit.CubicMeter, Value = 6, Material = "Hérisson" },
            };
            BoqResult boq = new BoqEngine().Build(q, c);
            Assert.Equal(25m, boq.AllLines.Where(l => l.ArticleCode == "08.16").Sum(l => l.NetQuantity));
            Assert.Contains(boq.AllLines, l => l.ArticleCode == "08.16" && l.Designation.Contains("Pierre de parement — 30 mm"));
            Assert.Equal(14m, boq.AllLines.Where(l => l.ArticleCode == "08.04").Sum(l => l.NetQuantity));
            Assert.Equal(6m, boq.AllLines.Where(l => l.ArticleCode == "02.09").Sum(l => l.NetQuantity));
            Assert.DoesNotContain(boq.AllLines, l => l.IsUnclassified);
        }

        [Fact]
        public void Toiture_couverture_en_gros_oeuvre()
        {
            Assert.Equal(Trades.Structure, Trades.Of("06"));
            Assert.Equal(Trades.Structure, Trades.Of(Config().Mapping.Lots.Single(l => l.Code == "06")));
            Assert.Equal(Trades.Finishing, Trades.Of("08"));
        }
    }
}

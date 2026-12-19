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

namespace DanCI.BOQ.Tests
{
    using System.Collections.Generic;
    using System.Linq;
    using DanCI.BOQ.Core.Configuration;
    using DanCI.BOQ.Core.Engine;
    using DanCI.BOQ.Core.Extraction;
    using DanCI.BOQ.Core.Model;
    using Xunit;

    /// <summary>Classement 0.116.0 : huisserie separee, charpente bois, carrelage par piece, elements par corps d'etat.</summary>
    public class TradeClassificationTests
    {
        private static BoqConfiguration Config() => ConfigurationLoader.LoadDirectory(TestData.ConfigDirectory()).Configuration;

        private static ElementQuantity Q(long id, string cat, string kind, BoqUnit unit, double v, string type = "T", Dictionary<string, string> p = null) =>
            new ElementQuantity { ElementId = id, Category = cat, Kind = kind, Unit = unit, Value = v, TypeName = type, Level = "RDC", Parameters = p ?? new Dictionary<string, string>() };

        [Fact]
        public void Huisserie_separee_de_la_menuiserie()
        {
            var c = Config();
            Assert.True(c.Extraction.Joinery.DoorFrames);
            Assert.False(c.Extraction.Joinery.WindowFrames);
            var q = new[]
            {
                Q(1, "OST_Doors", QuantityKinds.Count, BoqUnit.Each, 1, "Porte 90x210"),
                Q(1, "OST_Doors", QuantityKinds.DoorFrame, BoqUnit.Each, 1, "Porte 90x210"),
                Q(2, "OST_Windows", QuantityKinds.Count, BoqUnit.Each, 1, "Fenêtre 120x120"),
                Q(2, "OST_Windows", QuantityKinds.DoorFrame, BoqUnit.Each, 1, "Fenêtre 120x120"),
            };
            BoqResult boq = new BoqEngine().Build(q, c);
            decimal Qty(string a) => boq.AllLines.Where(l => l.ArticleCode == a).Sum(l => l.NetQuantity);
            Assert.Equal(1m, Qty("07.01"));
            Assert.Equal(1m, Qty("13.01"));
            Assert.Equal(1m, Qty("07.02"));
            Assert.Equal(1m, Qty("13.02"));
            Assert.Equal(Trades.Finishing, boq.Lots.Single(l => l.Code == "13").Trade);
            // Lot Huisserie juste apres Menuiseries dans le devis.
            var codes = boq.Lots.Select(l => l.Code).ToList();
            Assert.Equal(codes.IndexOf("07") + 1, codes.IndexOf("13"));
        }

        [Fact]
        public void Huisserie_d_un_ouvrage_demoli_hors_devis()
        {
            var p = new Dictionary<string, string> { [PhaseStatus.Parameter] = PhaseStatus.Demolished };
            BoqResult boq = new BoqEngine().Build(new[] { Q(1, "OST_Doors", QuantityKinds.DoorFrame, BoqUnit.Each, 1, "P", p) }, Config());
            Assert.DoesNotContain(boq.AllLines, l => l.ArticleCode == "13.01");
        }

        [Fact]
        public void Charpente_bois_et_couches_bois_des_toits()
        {
            var s = Config().Extraction;
            Assert.True(s.Timber.IsWood("Bois - Sapin traité"));
            Assert.True(s.Timber.IsWood("Matériau X", "Bois"));
            Assert.True(s.Timber.IsWood("Iroko"));
            Assert.False(s.Timber.IsWood("Acier S235"));
            Assert.Equal(QuantityKinds.Timber, LayerToBoq.KindFor("OST_Roofs", LayerFunctions.Substrate, "Liteaux bois", false, s));
            Assert.Null(LayerToBoq.KindFor("OST_Roofs", LayerFunctions.Finish1, "Tôle bac alu", false, s));
            BoqResult boq = new BoqEngine().Build(new[] { Q(5, "OST_StructuralFraming", QuantityKinds.Timber, BoqUnit.CubicMeter, 0.36, "Chevron 8x8") }, Config());
            Assert.Equal(0.36m, boq.AllLines.Where(l => l.ArticleCode == "06.05").Sum(l => l.NetQuantity));
            Assert.Equal(Trades.Structure, boq.Lots.Single(l => l.Code == "06").Trade);
        }

        [Fact]
        public void Carrelage_de_sol_par_piece()
        {
            Assert.True(Config().Extraction.Finishes.FloorFinishByRoom);
            Assert.Equal("Salon 01", FloorFinishByRoom.RoomLabel("Salon", "01"));
            Assert.Equal("Pièce 3", FloorFinishByRoom.RoomLabel("", "3"));
            ElementQuantity Room(long id, string label, double a) =>
                FloorFinishByRoom.Fill(new ElementQuantity { ElementId = id, Category = "OST_Rooms", Level = "RDC", Parameters = new Dictionary<string, string>() }, label, a, "Carrelage 40x40", 77);
            var q = new[] { Room(10, "Salon 01", 24.5), Room(11, "Chambre 02", 12.25) };
            Assert.Equal(Reliability.Measured, q[0].Reliability);
            BoqResult boq = new BoqEngine().Build(q, Config());
            var lines = boq.AllLines.Where(l => l.ArticleCode == "08.17").ToList();
            Assert.Equal(36.75m, lines.Sum(l => l.NetQuantity));
            Assert.Contains(lines, l => l.Designation.Contains("Salon 01 — Carrelage 40x40"));
            Assert.Contains(lines, l => l.Designation.Contains("Chambre 02 — Carrelage 40x40"));
        }

        [Fact]
        public void Elements_du_niveau_ranges_par_corps_d_etat()
        {
            var c = Config();
            var q = new List<ElementQuantity>
            {
                Q(1, "OST_Walls", QuantityKinds.Plaster, BoqUnit.SquareMeter, 10, "Mur 20"),
                Q(2, "OST_Doors", QuantityKinds.Count, BoqUnit.Each, 1, "Porte"),
                Q(3, "OST_Walls", QuantityKinds.Masonry, BoqUnit.SquareMeter, 10, "Mur 20"),
                Q(3, "OST_Walls", QuantityKinds.Plaster, BoqUnit.SquareMeter, 20, "Mur 20"),
            };
            q[2].Parameters["EpaisseurMm"] = "200";
            BoqResult boq = new BoqEngine().Build(q, c);
            LevelBlock block = LevelBreakdown.Build(boq).Single(b => b.Level == "RDC");
            var list = LevelElements.Build(block);
            Assert.Equal(3L, list.First().Ref.ElementId);              // mur maçonné : gros œuvre d'abord
            Assert.Equal(Trades.Structure, list.First().Trade);
            Assert.Contains(Trades.Finishing, list.First().Trades);     // et son enduit en second œuvre
            Assert.All(list.Skip(1), e => Assert.Equal(Trades.Finishing, e.Trade));
        }
    }
}

namespace DanCI.BOQ.Tests
{
    using DanCI.BOQ.Core.Configuration;
    using Xunit;

    public class OnlyFormworkAndRebarEstimatedTests
    {
        [Fact]
        public void Seuls_coffrage_et_armatures_sont_estimes_par_defaut()
        {
            var s = ConfigurationLoader.LoadDirectory(TestData.ConfigDirectory()).Configuration.Extraction;
            Assert.False(s.EstimatedFinishes.Enabled);          // enduits, peinture, carrelage, faience, plafonds
            Assert.False(s.SecondWork.Skirtings);               // plinthes par perimetre
            Assert.False(s.SlabsOnGrade.Hardcore);
            Assert.False(s.SlabsOnGrade.Polythene);
            Assert.False(s.Excavation.FoundationPits);
            Assert.False(s.Excavation.BuriedVolumes);
            Assert.False(s.Blinding.Enabled);
            Assert.False(s.WallTrenches.Enabled);
            Assert.False(s.GeneralEarthworks.Stripping);
            Assert.False(s.GeneralEarthworks.BulkExcavation);
            Assert.False(s.GeneralEarthworks.Backfill);
            Assert.False(s.GeneralEarthworks.SpoilRemoval);
            // Memes valeurs sans fichier de reglages.
            var d = new DanCI.BOQ.Core.Extraction.ExtractionSettings();
            Assert.False(d.Excavation.FoundationPits || d.Excavation.BuriedVolumes || d.Blinding.Enabled || d.WallTrenches.Enabled ||
                         d.GeneralEarthworks.BulkExcavation || d.GeneralEarthworks.Backfill || d.GeneralEarthworks.SpoilRemoval);
        }
    }
}

namespace DanCI.BOQ.Tests
{
    using DanCI.BOQ.Core.Extraction;
    using Xunit;

    public class LegacyProjectSettingsTests
    {
        [Fact]
        public void Anciens_reglages_du_projet_ne_rallument_pas_les_estimations()
        {
            // Enregistrement d'avant 0.117.0 : toutes les cases « estimer » recopiees cochees, sans version.
            var old = System.Text.Json.JsonSerializer.Deserialize<ProjectExtraction>(
                "{\"finitionsEstimees\":true,\"plinthes\":true,\"fouillesSousMurs\":true,\"volumesEnterres\":true,\"pleineMasse\":true,\"decapage\":true," +
                "\"niveauTerrainNaturel\":\"TN\",\"gardeCorps\":false}");
            var s = new ExtractionSettings();
            old.ApplyTo(s);
            Assert.True(old.LegacyEstimatesIgnored);
            Assert.False(s.EstimatedFinishes.Enabled);
            Assert.False(s.SecondWork.Skirtings);
            Assert.False(s.WallTrenches.Enabled);
            Assert.False(s.Excavation.BuriedVolumes);
            Assert.False(s.GeneralEarthworks.BulkExcavation);
            Assert.False(s.GeneralEarthworks.Stripping);
            // Les autres reglages du projet restent appliques.
            Assert.Equal("TN", s.Excavation.NaturalGroundLevel);
            Assert.False(s.SecondWork.Railings);
        }

        [Fact]
        public void Choix_enregistre_avec_la_nouvelle_version_respecte()
        {
            var now = ProjectExtraction.From(new ExtractionSettings());
            Assert.Equal(ProjectExtraction.CurrentVersion, now.Version);
            Assert.False(now.EstimatedFinishes);
            Assert.False(now.WallTrenches);
            now.EstimatedFinishes = true;   // l'utilisateur coche explicitement
            var json = System.Text.Json.JsonSerializer.Serialize(now);
            var back = System.Text.Json.JsonSerializer.Deserialize<ProjectExtraction>(json);
            var s = new ExtractionSettings();
            back.ApplyTo(s);
            Assert.True(s.EstimatedFinishes.Enabled);
            Assert.False(back.LegacyEstimatesIgnored);
        }
    }
}

namespace DanCI.BOQ.Tests
{
    using System.Collections.Generic;
    using System.Linq;
    using DanCI.BOQ.Core.Configuration;
    using DanCI.BOQ.Core.Engine;
    using DanCI.BOQ.Core.Model;
    using Xunit;

    public class ModelMaterialWallTests
    {
        [Fact]
        public void Mur_non_structurel_ame_beton_garde_le_materiau_du_modele()
        {
            var q = new ElementQuantity
            {
                ElementId = 1, Category = "OST_Walls", Kind = QuantityKinds.Masonry, Unit = BoqUnit.SquareMeter, Value = 337.319,
                Family = "Mur de base", TypeName = "Mur ext 20cm avec enduit", Material = "Béton", Level = "RDC", Reliability = Reliability.Measured,
                Parameters = new Dictionary<string, string> { ["AmeBeton"] = "oui", ["EpaisseurMm"] = "190" }
            };
            BoqResult boq = new BoqEngine().Build(new[] { q }, ConfigurationLoader.LoadDirectory(TestData.ConfigDirectory()).Configuration);
            BoqLine line = boq.AllLines.Single();
            Assert.Equal("05.04", line.ArticleCode);                 // pas « blocs de 20 » malgré « 20 » dans le nom du type
            Assert.Equal(Reliability.Measured, line.Reliability);   // rien d'estimé
            Assert.DoesNotContain("Blocs", line.Designation);
        }
    }
}

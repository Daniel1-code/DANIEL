using System.Collections.Generic;
using System.Linq;
using DanCI.BOQ.Core.Configuration;
using DanCI.BOQ.Core.Extraction;
using Xunit;

namespace DanCI.BOQ.Tests
{
    public class FormworkScopeTests
    {
        [Fact]
        public void Coffrage_seulement_sur_ossature_et_elements_structurels()
        {
            FormworkSettings s = ConfigurationLoader.LoadDirectory(TestData.ConfigDirectory()).Configuration.Extraction.Formwork;
            Assert.True(s.FrameworkOnly);
            Assert.True(FormworkScope.IsFramework("OST_StructuralColumns", false, s));
            Assert.True(FormworkScope.IsFramework("OST_StructuralFraming", false, s));
            Assert.True(FormworkScope.IsFramework("OST_Floors", false, s));
            Assert.True(FormworkScope.IsFramework("OST_EdgeSlab", false, s));
            // Ossature en beton : fondations, escaliers, toitures-terrasses, et tout element declare structurel.
            Assert.True(FormworkScope.IsFramework("OST_StructuralFoundation", false, s));
            Assert.True(FormworkScope.IsFramework("OST_Stairs", false, s));
            Assert.True(FormworkScope.IsFramework("OST_StairsRuns", false, s));
            Assert.True(FormworkScope.IsFramework("OST_Roofs", false, s));
            Assert.True(FormworkScope.IsFramework("OST_GenericModel", true, s));     // element generique declare structurel
            Assert.False(FormworkScope.IsFramework("OST_Columns", false, s));        // poteau architectural non structurel
            Assert.False(FormworkScope.IsFramework("OST_Walls", false, s));          // mur architectural
            Assert.True(FormworkScope.IsFramework("OST_Walls", true, s));            // pied-droit / voile porteur
            Assert.False(FormworkScope.IsFramework("OST_GenericModel", false, s));
            s.FrameworkOnly = false;
            Assert.True(FormworkScope.IsFramework("OST_Walls", false, s));
        }

        [Fact]
        public void Ratios_d_armatures_du_projet_appliques()
        {
            ExtractionSettings s = ConfigurationLoader.LoadDirectory(TestData.ConfigDirectory()).Configuration.Extraction;
            Assert.Contains(s.RebarRatios, r => r.Designation == "rives de dalle");
            var p = new ProjectExtraction { RebarRatios = new Dictionary<string, decimal> { ["poteaux"] = 180m }, FormworkFrameworkOnly = false };
            p.ApplyTo(s);
            Assert.Equal(180m, s.RebarRatios.Single(r => r.Designation == "poteaux").KgPerM3);
            Assert.False(s.Formwork.FrameworkOnly);
            ProjectExtraction back = ProjectExtraction.From(s);
            Assert.Equal(180m, back.RebarRatios["poteaux"]);
            Assert.False(back.FormworkFrameworkOnly);
        }

        [Fact]
        public void Murs_structurels_ou_architecturaux_en_blocs_de_15_ou_20()
        {
            WallSettings w = ConfigurationLoader.LoadDirectory(TestData.ConfigDirectory()).Configuration.Extraction.Walls;
            Assert.True(w.NonStructuralAsMasonry);
            Assert.True(WallRules.IsStructural(true, false, "Mur générique 20 cm", w));           // case Structurel
            Assert.True(WallRules.IsStructural(false, true, "Mur béton 20", w));                  // usage porteur
            Assert.True(WallRules.IsStructural(false, false, "Pied-droit BA 25", w));            // type reconnu
            Assert.True(WallRules.IsStructural(false, false, "Voile BA 20", w));
            Assert.False(WallRules.IsStructural(false, false, "Mur béton 20 cm", w));            // architectural
            Assert.Equal(15, WallRules.BlockCm(150, w));
            Assert.Equal(15, WallRules.BlockCm(175, w));
            Assert.Equal(20, WallRules.BlockCm(200, w));
            Assert.Equal(20, WallRules.BlockCm(250, w));
        }

        [Fact]
        public void Mur_architectural_classe_par_l_epaisseur_des_blocs()
        {
            var c = ConfigurationLoader.LoadDirectory(TestData.ConfigDirectory()).Configuration;
            DanCI.BOQ.Core.Model.ElementQuantity Wall(long id, string type, string bloc) => new DanCI.BOQ.Core.Model.ElementQuantity
            {
                ElementId = id, Category = "OST_Walls", Kind = DanCI.BOQ.Core.Model.QuantityKinds.Masonry, Unit = DanCI.BOQ.Core.Model.BoqUnit.SquareMeter,
                Value = 10, Family = "Mur de base", TypeName = type, Level = "RDC", MethodCode = "T",
                Parameters = new Dictionary<string, string> { ["BlocCm"] = bloc }
            };
            var boq = new DanCI.BOQ.Core.Engine.BoqEngine().Build(new[] { Wall(1, "Mur béton 20 cm", "15"), Wall(2, "Cloison", "20") }, c);
            var lines = boq.AllLines.ToList();
            Assert.Contains(lines, l => (l.ArticleCode ?? l.Code).StartsWith("05.02") && l.Contributions.Any(x => x.Element.ElementId == 1));
            Assert.Contains(lines, l => (l.ArticleCode ?? l.Code).StartsWith("05.01") && l.Contributions.Any(x => x.Element.ElementId == 2));
        }
    }
}

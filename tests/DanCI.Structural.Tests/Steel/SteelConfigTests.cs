using System.Linq;
using DanCI.Structural.Steel.Configuration;
using DanCI.Structural.Steel.Profiles;
using Xunit;

namespace DanCI.Structural.Tests.Steel
{
    public class SteelConfigTests
    {
        /// <summary>L'exemple du cahier des charges, §7, recopie tel quel.</summary>
        private const string SpecificationExample = @"{
  ""project"": {
    ""name"": ""Hangar Industriel"",
    ""length"": 43.0,
    ""span"": 20.0,
    ""eave_height"": 6.0,
    ""roof_rise"": 3.0,
    ""bay_spacing"": 5.5
  },
  ""structure"": {
    ""system"": ""steel_truss"",
    ""truss_type"": ""Pratt"",
    ""column_profile"": ""HEB 300"",
    ""rafter_profile"": ""IPE 400""
  },
  ""components"": {
    ""purlins"": true,
    ""bracing"": true,
    ""side_girts"": true,
    ""base_plates"": true,
    ""connections"": true
  }
}";

        [Fact]
        public void L_Exemple_Du_Cahier_Des_Charges_Se_Lit_Et_Se_Valide()
        {
            ConfigReadResult read = SteelConfigSerializer.Deserialize(SpecificationExample);

            Assert.True(read.Success, read.Error == null ? "" : read.Error.ToString());
            SteelProjectConfig c = read.Config;
            Assert.Equal(43.0, c.Project.Length);
            Assert.Equal(3.0, c.Project.RoofRise);
            Assert.Equal(StructuralSystem.SteelTruss, c.Structure.System);
            Assert.Equal(TrussType.Pratt, c.Structure.TrussType);
            Assert.Equal("m", c.Units);
            Assert.False(SteelConfigValidator.HasErrors(SteelConfigValidator.Validate(c, ProfileCatalog.Default)));
        }

        [Fact]
        public void Le_Fichier_D_Exemple_Livre_Genere_Le_Hangar_De_Demonstration()
        {
            string path = System.IO.Path.Combine(System.AppContext.BaseDirectory, "Steel", "Samples", "hangar-demo.json");
            ConfigReadResult read = SteelConfigSerializer.Load(path);

            Assert.True(read.Success, read.Error == null ? "" : read.Error.ToString());
            Assert.Equal(SteelConfigSerializer.Serialize(SteelProjectConfig.CreateDemoHangar()),
                         SteelConfigSerializer.Serialize(read.Config));
            var result = DanCI.Structural.Steel.Generation.SteelStructureGenerator.Generate(read.Config);
            Assert.Equal(426, result.Model.Members.Count);
        }

        [Fact]
        public void Ecrire_Puis_Relire_Redonne_La_Meme_Configuration()
        {
            SteelProjectConfig demo = SteelProjectConfig.CreateDemoHangar();
            demo.Bracing.BracedBays = new System.Collections.Generic.List<int> { 0, 3, 7 };
            string json = SteelConfigSerializer.Serialize(demo);

            ConfigReadResult read = SteelConfigSerializer.Deserialize(json);

            Assert.True(read.Success);
            Assert.Equal(json, SteelConfigSerializer.Serialize(read.Config));
            Assert.Contains("\"eave_height\": 6", json);
            Assert.Contains("\"system\": \"steel_truss\"", json);
            Assert.Contains("\"bay_layout\": \"equal\"", json);
        }

        [Fact]
        public void Une_Cle_Mal_Orthographiee_Est_Refusee_Et_Nommee()
        {
            string json = SpecificationExample.Replace("\"bay_spacing\"", "\"bay_spacnig\"");

            ConfigReadResult read = SteelConfigSerializer.Deserialize(json);

            Assert.False(read.Success);
            Assert.Contains("bay_spacnig", read.Error.Text);
        }

        [Fact]
        public void Une_Valeur_D_Enumeration_Inconnue_Liste_Les_Valeurs_Admises()
        {
            ConfigReadResult read = SteelConfigSerializer.Deserialize(
                SpecificationExample.Replace("\"Pratt\"", "\"Fink\""));

            Assert.False(read.Success);
            Assert.Contains("Fink", read.Error.Text);
            Assert.Contains("Warren", read.Error.Text);
            Assert.Equal("structure.truss_type", read.Error.Path);
        }

        [Fact]
        public void Un_JSON_Mal_Forme_Ne_Fait_Pas_Planter_La_Lecture()
        {
            ConfigReadResult read = SteelConfigSerializer.Deserialize("{ \"project\": { \"length\": 43.0, ");
            Assert.False(read.Success);
            Assert.Equal(MessageSeverity.Error, read.Error.Severity);
        }

        [Fact]
        public void Les_Enumerations_Ignorent_La_Casse()
        {
            ConfigReadResult read = SteelConfigSerializer.Deserialize(
                SpecificationExample.Replace("\"steel_truss\"", "\"STEEL_TRUSS\"").Replace("\"Pratt\"", "\"warren\""));
            Assert.True(read.Success);
            Assert.Equal(TrussType.Warren, read.Config.Structure.TrussType);
        }

        // ------------------------------------------------------------------ validation

        private static System.Collections.Generic.List<ConfigMessage> Validate(SteelProjectConfig c)
        {
            return SteelConfigValidator.Validate(c, ProfileCatalog.Default);
        }

        private static bool HasError(System.Collections.Generic.List<ConfigMessage> messages, string path)
        {
            return messages.Any(m => m.Severity == MessageSeverity.Error && m.Path == path);
        }

        [Fact]
        public void Le_Hangar_De_Demonstration_Est_Valide_Et_Rappelle_Que_Les_Profils_Sont_Des_Hypotheses()
        {
            var messages = Validate(SteelProjectConfig.CreateDemoHangar());

            Assert.False(SteelConfigValidator.HasErrors(messages));
            Assert.Contains(messages, m => m.Severity == MessageSeverity.Info && m.Text.Contains("hypotheses"));
            Assert.Contains(messages, m => m.Path == "components" && m.Text.Contains("hors perimetre"));
        }

        [Fact]
        public void Une_Hauteur_Saisie_En_Millimetres_Dans_Un_Fichier_En_Metres_Est_Arretee()
        {
            SteelProjectConfig c = SteelProjectConfig.CreateDemoHangar();
            c.Project.EaveHeight = 6000;
            Assert.True(HasError(Validate(c), "project.eave_height"));
        }

        [Fact]
        public void Le_Meme_Projet_En_Millimetres_Est_Valide()
        {
            SteelProjectConfig c = SteelProjectConfig.CreateDemoHangar();
            c.Units = "mm";
            c.Project.Length = 43000; c.Project.Span = 20000; c.Project.EaveHeight = 6000;
            c.Project.RoofRise = 3000; c.Project.BaySpacing = 5500;
            c.Purlins.MaxSpacing = 2000; c.SideGirts.MaxSpacing = 2000;
            Assert.False(SteelConfigValidator.HasErrors(Validate(c)));
        }

        [Fact]
        public void Pente_Et_Releve_Sont_Exclusifs()
        {
            SteelProjectConfig c = SteelProjectConfig.CreateDemoHangar();
            c.Project.RoofPitchDeg = 15;
            Assert.True(HasError(Validate(c), "project.roof_rise"));
        }

        [Fact]
        public void Une_Ferme_Sans_Pente_Est_Refusee_Mais_Pas_Un_Portique()
        {
            SteelProjectConfig c = SteelProjectConfig.CreateDemoHangar();
            c.Project.RoofRise = 0;
            Assert.True(HasError(Validate(c), "project.roof_rise"));

            c.Structure.System = StructuralSystem.PortalFrame;
            Assert.False(SteelConfigValidator.HasErrors(Validate(c)));
        }

        [Fact]
        public void Un_Profil_Inconnu_Est_Refuse_Avec_Les_Familles_Disponibles()
        {
            SteelProjectConfig c = SteelProjectConfig.CreateDemoHangar();
            c.Structure.ColumnProfile = "HEB 310";
            ConfigMessage error = Validate(c).Single(m => m.Path == "structure.column_profile");
            Assert.Equal(MessageSeverity.Error, error.Severity);
            Assert.Contains("HEB", error.Text);
        }

        [Theory]
        [InlineData(StructuralSystem.SpaceFrame)]
        [InlineData(StructuralSystem.Composite)]
        [InlineData(StructuralSystem.CustomTruss)]
        public void Les_Systemes_Prevus_Mais_Non_Generes_Sont_Annonces_Comme_Tels(StructuralSystem system)
        {
            SteelProjectConfig c = SteelProjectConfig.CreateDemoHangar();
            c.Structure.System = system;
            ConfigMessage error = Validate(c).Single(m => m.Path == "structure.system");
            Assert.Contains("pas encore genere", error.Text);
        }

        [Fact]
        public void Une_Nuance_Inconnue_Est_Refusee()
        {
            SteelProjectConfig c = SteelProjectConfig.CreateDemoHangar();
            c.Structure.SteelGrade = "S500";
            Assert.True(HasError(Validate(c), "structure.steel_grade"));
        }

        [Fact]
        public void Sans_Entraxe_Ni_Nombre_De_Travees_La_Configuration_Est_Incomplete()
        {
            SteelProjectConfig c = SteelProjectConfig.CreateDemoHangar();
            c.Project.BaySpacing = null;
            Assert.True(HasError(Validate(c), "project.bay_spacing"));

            c.Project.BayCount = 8;
            Assert.False(SteelConfigValidator.HasErrors(Validate(c)));
        }
    }
}

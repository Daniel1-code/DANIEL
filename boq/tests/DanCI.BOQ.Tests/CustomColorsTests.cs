using System.Collections.Generic;
using System.IO;
using DanCI.BOQ.Core.Model;
using Xunit;

namespace DanCI.BOQ.Tests
{
    /// <summary>0.233.0 : couleurs libres des icones, du ruban, des ecritures et des titres.</summary>
    public class CustomColorsTests
    {
        [Theory]
        [InlineData("", "")]
        [InlineData("   ", "")]
        [InlineData("#ff8a00", "#FF8A00")]
        [InlineData("ff8a00", "#FF8A00")]
        [InlineData("#f80", "#FF8800")]
        [InlineData("#80FF8A00", "#FF8A00")]
        public void Code_couleur_remis_en_forme(string input, string expected)
        {
            Assert.True(CustomColors.TryClean(input, out string clean));
            Assert.Equal(expected, clean);
        }

        [Theory]
        [InlineData("rouge")]
        [InlineData("#12345")]
        [InlineData("#GGGGGG")]
        public void Code_illisible_refuse_et_remplace_par_l_origine(string input)
        {
            Assert.False(CustomColors.TryClean(input, out _));
            Assert.Equal(string.Empty, CustomColors.Clean(input));
        }

        [Fact]
        public void Toutes_les_teintes_sont_acceptees_meme_claires_ou_sombres()
        {
            foreach (string c in new[] { "#FFFFFF", "#000000", "#FFE14D", "#0E2A55" })
            {
                Assert.True(CustomColors.TryClean(c, out string clean));
                Assert.Equal(c, clean);
            }
            foreach (ColorPreset p in CustomColors.Presets) Assert.True(CustomColors.TryClean(p.Color, out _), p.Name);
            Assert.Equal(24, CustomColors.Presets.Count);
        }

        [Fact]
        public void Lisibilite_signalee_seulement_si_le_contraste_est_faible()
        {
            Assert.Null(CustomColors.Readability("Texte", "#FFFFFF", "#070D1A"));
            Assert.Contains("se lit mal", CustomColors.Readability("Texte", "#0E1A30", "#070D1A"));
            Assert.Null(CustomColors.Readability("Texte", string.Empty, "#070D1A"));
            Assert.Equal(21.0, CustomColors.Contrast("#000000", "#FFFFFF"), 1);
        }

        [Fact]
        public void Melange_et_pictogramme_lisible()
        {
            Assert.Equal("#FFFFFF", CustomColors.Mix("#FFFFFF", "#000000", 0));
            Assert.Equal("#000000", CustomColors.Mix("#FFFFFF", "#000000", 1));
            Assert.Equal("#808080", CustomColors.Mix("#FFFFFF", "#000000", 0.5 - 1.0 / 510));
            Assert.Equal("#1A1A1A", CustomColors.GlyphFor("#FFE14D"));
            Assert.Equal("#FFFFFF", CustomColors.GlyphFor("#0E2A55"));
        }

        [Fact]
        public void Couleurs_libres_enregistrees_et_relues_les_anciens_fichiers_gardent_l_origine()
        {
            string dir = Path.Combine(Path.GetTempPath(), "danci-colors-" + System.Guid.NewGuid().ToString("N"));
            string path = Path.Combine(dir, InterfaceSettingsStore.FileName);
            try
            {
                var s = InterfaceSettings.Default();
                s.IconColor = "#FF5CA8";
                s.GlyphColor = "#000000";
                s.TextColor = "#E8D9B5";
                s.TitleColor = "nope";
                InterfaceSettingsStore.Save(path, s);
                InterfaceSettings back = InterfaceSettingsStore.Load(path, new List<BoqIssue>());
                Assert.Equal("#FF5CA8", back.IconColor);
                Assert.Equal("#000000", back.GlyphColor);
                Assert.Equal("#E8D9B5", back.TextColor);
                Assert.Equal(string.Empty, back.TitleColor);

                // Fichier d'une version precedente (sans ces champs) : couleurs d'origine.
                File.WriteAllText(path, "{ \"Background\": \"#070D1A\", \"Style\": \"futuriste\" }");
                InterfaceSettings old = InterfaceSettingsStore.Load(path, new List<BoqIssue>());
                Assert.Equal(string.Empty, old.IconColor);
                Assert.Equal(string.Empty, old.TextColor);
                Assert.Equal("#070D1A", old.Background);
            }
            finally
            {
                if (Directory.Exists(dir)) Directory.Delete(dir, true);
            }
        }

        [Fact]
        public void Theme_de_Revit_desactive_par_defaut_puis_enregistre_et_relu()
        {
            Assert.False(InterfaceSettings.Default().RevitThemeOn);
            string dir = Path.Combine(Path.GetTempPath(), "danci-revit-" + System.Guid.NewGuid().ToString("N"));
            string path = Path.Combine(dir, InterfaceSettingsStore.FileName);
            try
            {
                var s = InterfaceSettings.Default();
                s.RevitThemeOn = true;
                s.RevitBackground = "0b1426";
                s.RevitText = "#E6F1FF";
                s.RevitAccent = "pas une couleur";
                s.RevitIcons = "#bfefff";
                s.RevitFont = "Bahnschrift";
                InterfaceSettingsStore.Save(path, s);
                InterfaceSettings back = InterfaceSettingsStore.Load(path, new List<BoqIssue>());
                Assert.True(back.RevitThemeOn);
                Assert.Equal("#0B1426", back.RevitBackground);
                Assert.Equal("#E6F1FF", back.RevitText);
                Assert.Equal(string.Empty, back.RevitAccent);
                Assert.Equal("#BFEFFF", back.RevitIcons);
                Assert.Equal("Bahnschrift", back.RevitFont);
            }
            finally
            {
                if (Directory.Exists(dir)) Directory.Delete(dir, true);
            }
        }

        [Fact]
        public void Copie_independante()
        {
            var s = InterfaceSettings.Default();
            InterfaceSettings c = s.Clone();
            c.IconColor = "#FFFFFF";
            Assert.Equal(string.Empty, s.IconColor);
        }
    }
}

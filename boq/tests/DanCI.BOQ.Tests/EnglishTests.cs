using System.IO;
using System.Linq;
using DanCI.BOQ.Core.Configuration;
using DanCI.BOQ.Core.Localization;
using DanCI.BOQ.Core.Model;
using DanCI.BOQ.Core.Pricing;
using Xunit;

namespace DanCI.BOQ.Tests
{
    /// <summary>0.238.0 : documents en anglais.</summary>
    public class EnglishTests
    {
        [Theory]
        [InlineData(0, "zero")]
        [InlineData(5, "five")]
        [InlineData(21, "twenty-one")]
        [InlineData(105, "one hundred and five")]
        [InlineData(1005, "one thousand and five")]
        [InlineData(120500, "one hundred and twenty thousand five hundred")]
        [InlineData(2000000, "two million")]
        [InlineData(1234567, "one million two hundred and thirty-four thousand five hundred and sixty-seven")]
        public void Nombres_en_lettres(long n, string words) => Assert.Equal(words, English.Number(n));

        [Fact]
        public void Montant_en_lettres_avec_devise()
        {
            Assert.Equal("one United States dollar", English.AmountInWords(1m, Currency.USD));
            Assert.Equal("nine thousand seven hundred and nine United States dollars and eleven cents", English.AmountInWords(9709.11m, Currency.USD));
            Assert.Equal("two hundred Congolese francs and one centime", English.AmountInWords(200.01m, Currency.CDF));
            Assert.Equal("ten MAD", English.AmountInWords(10m, Currency.MAD).Replace("Moroccan dirhams", "MAD"));
            Assert.StartsWith("Total amount of this estimate, all taxes included: Twelve", English.AmountSentence(12m, Currency.EUR));
        }

        [Fact]
        public void Tous_les_lots_et_articles_du_catalogue_sont_traduits()
        {
            BoqConfiguration cfg = ConfigurationLoader.LoadDirectory(TestData.ConfigDirectory()).Configuration;
            EnglishGlossary g = EnglishGlossary.Load(null, out string problem);
            Assert.Null(problem);
            foreach (var lot in cfg.Mapping.Lots) Assert.True(g.Knows(lot.Designation), "Lot non traduit : " + lot.Designation);
            foreach (var a in cfg.Mapping.Articles) Assert.True(g.Knows(a.Designation), "Article non traduit : " + a.Code + " " + a.Designation);
            foreach (string t in new[] { Trades.Structure, Trades.Finishing, Trades.Technical, Trades.External, Trades.Demolition })
                Assert.True(g.Knows(t), t);
            Assert.Empty(g.Missing);
        }

        [Fact]
        public void Traduction_par_morceaux_et_textes_manquants()
        {
            EnglishGlossary g = EnglishGlossary.Load(null, out _);
            Assert.Equal("Painting to soffits (primer + 2 coats) — ESTIMATED", g.T("Peinture sous plafond (impression + 2 couches) — ESTIMÉ"));
            Assert.Equal("Door — P90 — 900 x 2100", g.T("Porte — P90 — 900 x 2100"));
            Assert.Equal("Walls", g.T("  MURS "));
            Assert.Equal("Door — Porte bois isoplane", g.T("Porte — Porte bois isoplane"));
            Assert.Equal(new[] { "Porte bois isoplane" }, g.Missing);
            Assert.Equal("m", English.Unit(BoqUnit.LinearMeter));
            Assert.Equal("No.", English.Unit(BoqUnit.Each));
            Assert.Equal("LS", English.Unit(BoqUnit.LumpSum));
            Assert.Equal("m³", English.Unit(BoqUnit.CubicMeter));
        }

        [Fact]
        public void Glossaire_utilisateur_prioritaire_et_modele()
        {
            string dir = Path.Combine(Path.GetTempPath(), "danci-en-" + System.Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(dir);
            try
            {
                string f = Path.Combine(dir, EnglishGlossary.UserFileName);
                File.WriteAllText(f, "{ // mes termes\n \"Porte\": \"Doorset\", \"Porte bois isoplane\": \"Flush timber door\", \"vide\": \"\", }");
                EnglishGlossary g = EnglishGlossary.Load(f, out string problem);
                Assert.Null(problem);
                Assert.Equal("Doorset — Flush timber door", g.T("Porte — Porte bois isoplane"));
                Assert.Equal("vide", g.T("vide"));

                string tpl = EnglishGlossary.UserTemplate(new[] { "Mur béton 20", "Porte" }, File.ReadAllText(f));
                Assert.Contains("\"Mur b\\u00E9ton 20\": \"\"", tpl);
                Assert.Equal(1, tpl.Split("\"Porte\"").Length - 1); // deja present : pas de doublon
                EnglishGlossary.Load(Path.Combine(dir, "x.json"), out problem);
                File.WriteAllText(f, "{ pas du json");
                EnglishGlossary.Load(f, out problem);
                Assert.Contains("illisible", problem);
            }
            finally { Directory.Delete(dir, true); }
        }

        [Fact]
        public void Niveaux()
        {
            EnglishGlossary g = EnglishGlossary.Load(null, out _);
            var z = new System.Collections.Generic.Dictionary<string, double> { { "RDC", 0 }, { "R+1", 3.2 } };
            Assert.Equal("Ground floor (± 0.00 m)", English.LevelLabel("RDC", z, g));
            Assert.Equal("R+1 (+3.20 m)", English.LevelLabel("R+1", z, g));
            Assert.Equal("(no level / lump sums)", English.LevelLabel(null, z, g));
            Assert.Empty(g.Missing);
        }
    }
}

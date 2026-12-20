using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using DanCI.BOQ.Core.Configuration;
using DanCI.BOQ.Core.Model;
using DanCI.BOQ.Core.Pricing;
using Xunit;

namespace DanCI.BOQ.Tests
{
    /// <summary>0.207.0 : toutes les devises, thèmes de couleurs, polices.</summary>
    public class CurrenciesThemesTests
    {
        [Fact]
        public void Catalogue_couvre_toutes_les_devises_de_l_enum_avec_USD_et_CDF_en_tete()
        {
            var all = CurrencyCatalog.All;
            Assert.Equal(Enum.GetValues(typeof(Currency)).Length, all.Count);
            Assert.True(all.Count >= 150);
            Assert.Equal(Currency.USD, all[0].Code);
            Assert.Equal(Currency.CDF, all[1].Code);
            Assert.All(all, c => Assert.False(string.IsNullOrWhiteSpace(c.Name)));
            Assert.Equal("EUR — euro", CurrencyCatalog.Get(Currency.EUR).Label);
            Assert.Equal("FCFA", CurrencyCatalog.Get(Currency.XAF).Symbol);
            Assert.Equal("$", CurrencyCatalog.Symbol("USD"));
            Assert.Equal("FC", CurrencyCatalog.Symbol("CDF"));
        }

        [Theory]
        [InlineData("eur", Currency.EUR)]
        [InlineData(" XAF ", Currency.XAF)]
        [InlineData("ZAR — rand sud-africain", Currency.ZAR)]
        [InlineData("CDF", Currency.CDF)]
        public void Code_texte_reconnu(string text, Currency expected)
        {
            Assert.True(CurrencyCatalog.TryParse(text, out Currency c));
            Assert.Equal(expected, c);
        }

        [Theory]
        [InlineData("")]
        [InlineData("XX")]
        [InlineData("ABC")]
        [InlineData("12A")]
        public void Code_inconnu_refuse(string text) => Assert.False(CurrencyCatalog.TryParse(text, out _));

        [Fact]
        public void Pluriels_des_noms_de_devises()
        {
            Assert.Equal("dollars australiens", CurrencyCatalog.Pluralize("dollar australien"));
            Assert.Equal("livres égyptiennes", CurrencyCatalog.Pluralize("livre égyptienne"));
            Assert.Equal("dollars de Hong Kong", CurrencyCatalog.Pluralize("dollar de Hong Kong"));
            Assert.Equal("yens japonais", CurrencyCatalog.Pluralize("yen japonais"));
            Assert.Equal("francs CFA (BEAC)", CurrencyCatalog.Get(Currency.XAF).Plural);
        }

        [Fact]
        public void Montant_en_lettres_dans_d_autres_devises_sans_changer_USD_et_CDF()
        {
            Assert.Equal("neuf mille sept cent neuf dollars américains et onze cents", AmountInWords.Format(9709.11m, Currency.USD));
            Assert.Equal("un million de francs congolais", AmountInWords.Format(1000000m, Currency.CDF));
            Assert.Equal("deux cents euros et cinquante centimes", AmountInWords.Format(200.50m, Currency.EUR));
            Assert.Equal("un million d'euros", AmountInWords.Format(1000000m, Currency.EUR));
            Assert.Equal("mille francs CFA (BCEAO)", AmountInWords.Format(1000m, Currency.XOF));
        }

        [Fact]
        public void Taux_sans_devises_precisees_reste_USD_vers_CDF()
        {
            var rate = new ExchangeRate { CdfPerUsd = 2850m };
            Assert.Equal(Currency.USD, rate.Base);
            Assert.Equal(Currency.CDF, rate.Quote);
            Assert.Equal(2850m, rate.Convert(1m, Currency.USD, Currency.CDF));
            Assert.Equal(2m, rate.Convert(5700m, Currency.CDF, Currency.USD));
            Assert.False(rate.CanConvert(Currency.EUR, Currency.USD));
            Assert.Throws<InvalidOperationException>(() => rate.Convert(1m, Currency.EUR, Currency.USD));
        }

        [Fact]
        public void Taux_entre_deux_devises_quelconques_dans_les_deux_sens()
        {
            var rate = new ExchangeRate { CdfPerUsd = 655.957m, From = Currency.EUR, To = Currency.XAF };
            Assert.True(rate.CanConvert(Currency.EUR, Currency.XAF));
            Assert.True(rate.CanConvert(Currency.XAF, Currency.EUR));
            Assert.Equal(655.957m, rate.Convert(1m, Currency.EUR, Currency.XAF));
            Assert.Equal(1m, rate.Convert(655.957m, Currency.XAF, Currency.EUR));
            Assert.Equal("1 EUR = 655,9570 XAF", rate.Describe(System.Globalization.CultureInfo.GetCultureInfo("fr-FR")).Replace(' ', ' ').Replace(' ', ' '));
        }

        [Fact]
        public void Taux_USD_CDF_enregistre_comme_avant_et_autres_devises_relues()
        {
            string old = JsonSerializer.Serialize(new ExchangeRate { CdfPerUsd = 2850m, Source = "BCC" }, BoqJson.Options);
            Assert.DoesNotContain("deviseDeBase", old);
            Assert.DoesNotContain("deviseCotee", old);

            string json = JsonSerializer.Serialize(new ExchangeRate { CdfPerUsd = 0.92m, From = Currency.USD, To = Currency.EUR }, BoqJson.Options);
            Assert.Contains("\"deviseCotee\": \"EUR\"", json);
            ExchangeRate back = JsonSerializer.Deserialize<ExchangeRate>(json, BoqJson.Options);
            Assert.Equal(Currency.USD, back.Base);
            Assert.Equal(Currency.EUR, back.Quote);
        }

        [Fact]
        public void Devise_enregistree_en_texte()
        {
            string json = JsonSerializer.Serialize(new EstimateSettings { Currency = Currency.EUR, SecondaryCurrency = Currency.XAF }, BoqJson.Options);
            Assert.Contains("\"devise\": \"EUR\"", json);
            Assert.Contains("\"deviseSecondaire\": \"XAF\"", json);
            EstimateSettings back = JsonSerializer.Deserialize<EstimateSettings>(json, BoqJson.Options);
            Assert.Equal(Currency.EUR, back.Currency);
            Assert.Equal(Currency.XAF, back.SecondaryCurrency);
        }

        [Fact]
        public void Accent_par_defaut_redonne_les_couleurs_d_origine()
        {
            AccentShades a = AccentShades.Derive(null);
            Assert.True(a.IsDefault);
            Assert.Equal("#00E5FF", a.Main);
            Assert.Equal("#6FD3E6", a.Label);
            Assert.Equal("#BFEFFF", a.Soft);
        }

        [Fact]
        public void Accents_et_themes_proposes_tous_valides()
        {
            Assert.True(AccentShades.Presets.Count >= 10);
            Assert.True(AccentShades.Themes.Count >= 10);
            foreach (AccentPreset p in AccentShades.Presets) Assert.Null(AccentShades.Validate(p.Color));
            foreach (ThemePreset t in AccentShades.Themes)
            {
                Assert.Null(AccentShades.Validate(t.Accent));
                Assert.Null(BackgroundShades.Validate(t.Background));
            }
            foreach (BackgroundPreset b in BackgroundShades.Presets) Assert.Null(BackgroundShades.Validate(b.Color));
            Assert.NotNull(AccentShades.Validate("#101010"));
            Assert.NotNull(AccentShades.Validate("rouge"));
            AccentShades gold = AccentShades.Derive("#FFC233");
            Assert.False(gold.IsDefault);
            Assert.Equal("#FFC233", gold.Main);
        }

        [Fact]
        public void Police_par_defaut_identique_et_police_choisie_avec_repli()
        {
            FontSet d = FontSet.For(null);
            Assert.Equal("Bahnschrift SemiBold, Bahnschrift, Segoe UI", d.Title);
            Assert.Equal("Bahnschrift Light, Bahnschrift, Segoe UI Light", d.Light);
            Assert.Equal("Bahnschrift, Segoe UI", d.Body);
            Assert.Null(d.Base);
            FontSet c = FontSet.For("Calibri");
            Assert.EndsWith("Segoe UI", c.Title);
            Assert.StartsWith("Calibri", c.Body);
            Assert.Equal("Arial Black", FontSet.Clean(" Arial, Black ")?.Replace("  ", " "));
            Assert.Null(FontSet.Clean("  "));
        }

        [Fact]
        public void Interface_accent_et_police_enregistres_et_relus()
        {
            string dir = Path.Combine(Path.GetTempPath(), "danci-iface-" + Guid.NewGuid().ToString("N"));
            try
            {
                string path = Path.Combine(dir, InterfaceSettingsStore.FileName);
                InterfaceSettingsStore.Save(path, new InterfaceSettings { Background = "#0E0F33", Accent = "#ff4fd8", Font = "Calibri" });
                InterfaceSettings back = InterfaceSettingsStore.Load(path, new List<BoqIssue>());
                Assert.Equal("#0E0F33", back.Background);
                Assert.Equal("#FF4FD8", back.Accent);
                Assert.Equal("Calibri", back.Font);

                // Ancien fichier (sans accent ni police) : valeurs d'origine.
                File.WriteAllText(path, "{ \"Background\": \"#0A1F3D\", \"Style\": \"futuriste\" }");
                back = InterfaceSettingsStore.Load(path, new List<BoqIssue>());
                Assert.Equal(InterfaceSettings.DefaultAccent, back.Accent);
                Assert.Equal(InterfaceSettings.DefaultFont, back.Font);

                // Accent illisible : remplace par le cyan d'origine.
                File.WriteAllText(path, "{ \"Background\": \"#0A1F3D\", \"Style\": \"futuriste\", \"Accent\": \"#050505\", \"Font\": \"\" }");
                back = InterfaceSettingsStore.Load(path, new List<BoqIssue>());
                Assert.Equal(InterfaceSettings.DefaultAccent, back.Accent);
                Assert.Equal(InterfaceSettings.DefaultFont, back.Font);
            }
            finally
            {
                if (Directory.Exists(dir)) Directory.Delete(dir, true);
            }
        }
    }
}

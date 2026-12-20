using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net;
using System.Text.RegularExpressions;
using DanCI.BOQ.Core.Localization;
using DanCI.BOQ.Core.Model;
using Xunit;

namespace DanCI.BOQ.Tests
{
    /// <summary>0.239.0 : interface en anglais (traduction a l'affichage seulement).</summary>
    public class UiDictionaryTests
    {
        private static UiDictionary Small() => UiDictionary.FromJson(@"{
            ""_lisez-moi"": ""ignore"",
            ""Prix unitaires"": ""Unit rates"",
            ""Vide"": """",
            ""12 article(s)"": ""12 item(s)"",
            ""Mercuriale lue"": ""Price list read"",
            ""ligne(s) rapprochée(s)"": ""matched line(s)"",
            ""Total HT"": ""Total excl. tax"",
            ""Audit de la\nmaquette"": ""Model\naudit""
        }");

        [Fact]
        public void Texte_entier_espaces_ignores()
        {
            UiDictionary d = Small();
            Assert.Equal("Unit rates", d.Translate("Prix unitaires"));
            Assert.Equal("  Unit rates ", d.Translate("  Prix   unitaires ")); // espaces autour gardes
            Assert.Equal("Model\naudit", d.Translate("Audit de la\nmaquette"));
        }

        [Fact]
        public void Cles_techniques_et_valeurs_vides_ignorees()
        {
            UiDictionary d = Small();
            Assert.Null(d.Translate("_lisez-moi"));
            Assert.Null(d.Translate("Vide"));
            Assert.Null(d.Translate("Rien de connu ici"));
            Assert.Null(d.Translate(string.Empty));
        }

        [Fact]
        public void Autres_nombres_gardes_dans_l_ordre()
        {
            UiDictionary d = Small();
            Assert.Equal("3 item(s)", d.Translate("3 article(s)"));
            Assert.Equal("1 250 item(s)", d.Translate("1 250 article(s)"));
        }

        [Fact]
        public void Message_assemble_traduit_par_morceaux_sans_couper_les_mots()
        {
            UiDictionary d = Small();
            Assert.Equal("Price list read : 14 matched line(s)", d.Translate("Mercuriale lue : 14 ligne(s) rapprochée(s)"));
            // « Total HT » est connu, mais « Total HTML » n'est pas un mot connu : rien n'est coupe.
            Assert.Null(d.Translate("Total HTML"));
        }

        [Fact]
        public void Plusieurs_lignes_traduites_une_par_une()
        {
            UiDictionary d = Small();
            Assert.Equal("Unit rates\nTotal excl. tax", d.Translate("Prix unitaires\nTotal HT"));
        }

        [Fact]
        public void Dictionnaire_integre_charge_et_termes_du_metier()
        {
            UiDictionary d = UiDictionary.English;
            Assert.True(d.Count > 3000, "Dictionnaire integre trop petit : " + d.Count);
            Assert.Equal("Interface language", d.Translate("Langue de l'interface"));
            Assert.Equal("Takeoff & BOQ", d.Translate("Métré & BOQ"));
            Assert.Same(d, UiDictionary.English);
        }

        /// <summary>
        /// Chaque texte ecrit en dur dans les fenetres XAML a une traduction : un nouveau bouton oublie fait echouer ce test.
        /// Meme filtre que l'outil d'extraction (textes avec au moins un mot de deux lettres).
        /// </summary>
        [Fact]
        public void Tous_les_textes_des_fenetres_sont_traduits()
        {
            string ui = FindRepoDirectory(Path.Combine("src", "DanCI.BOQ.UI"));
            var attr = new Regex(@"\b(Text|Content|Header|ToolTip|Title)=""([^""{][^""]*)""");
            var inner = new Regex(@"<(?:Run|TextBlock|Hyperlink|Bold|Italic|Span)\b[^>]*?(?<!/)>([^<]+)<");
            var word = new Regex(@"[A-Za-zÀ-ÿœŒ]{2,}");
            var technical = new Regex(@"^[#\w.:/\\-]+$");
            var texts = new HashSet<string>();
            foreach (string f in Directory.GetFiles(ui, "*.xaml", SearchOption.AllDirectories))
            {
                string s = File.ReadAllText(f);
                foreach (Match m in attr.Matches(s)) texts.Add(WebUtility.HtmlDecode(m.Groups[2].Value).Trim());
                foreach (Match m in inner.Matches(s))
                {
                    string v = WebUtility.HtmlDecode(m.Groups[1].Value).Trim();
                    if (!v.Contains("{")) texts.Add(v);
                }
            }
            UiDictionary d = UiDictionary.English;
            var missing = texts
                .Where(v => word.IsMatch(v))
                .Where(v => !(technical.IsMatch(v) && !Regex.IsMatch(v, "[À-ÿ]") && v.Length < 4))
                .Where(v => !d.Knows(v))
                .OrderBy(v => v, StringComparer.Ordinal)
                .ToList();
            Assert.True(missing.Count == 0, "Textes sans traduction anglaise (" + missing.Count + ") :\n" + string.Join("\n", missing.Take(40)));
        }

        [Fact]
        public void Langue_enregistree_et_relue()
        {
            string dir = Path.Combine(Path.GetTempPath(), "danci-lang-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(dir);
            try
            {
                string path = Path.Combine(dir, "interface.json");
                var s = new InterfaceSettings { Language = "EN" };
                Assert.True(s.IsEnglish);
                InterfaceSettingsStore.Save(path, s);
                InterfaceSettings back = InterfaceSettingsStore.Load(path, new List<BoqIssue>());
                Assert.True(back.IsEnglish);
                Assert.Equal(InterfaceSettings.English, back.Language);

                InterfaceSettingsStore.Save(path, new InterfaceSettings { Language = "klingon" });
                Assert.Equal(InterfaceSettings.French, InterfaceSettingsStore.Load(path, new List<BoqIssue>()).Language);
                Assert.False(new InterfaceSettings().IsEnglish);
            }
            finally
            {
                Directory.Delete(dir, true);
            }
        }

        private static string FindRepoDirectory(string relative)
        {
            var dir = new DirectoryInfo(AppContext.BaseDirectory);
            while (dir != null)
            {
                string candidate = Path.Combine(dir.FullName, relative);
                if (Directory.Exists(candidate)) return candidate;
                dir = dir.Parent;
            }
            throw new DirectoryNotFoundException(relative);
        }
    }
}

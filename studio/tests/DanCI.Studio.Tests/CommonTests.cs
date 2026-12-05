using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using DanCI.BOQ.Core.Licensing;
using DanCI.Studio.Common;
using Xunit;

namespace DanCI.Studio.Tests
{
    public class CatalogTests
    {
        [Fact]
        public void Dix_extensions_numerotees_et_ordre_de_developpement_complet()
        {
            Assert.Equal(10, StudioCatalog.All.Count);
            Assert.Equal(Enumerable.Range(1, 10).Select(i => i.ToString("00")), StudioCatalog.All.Select(m => m.Number));
            Assert.Equal(10, StudioCatalog.All.Select(m => m.Product).Distinct().Count());
            Assert.Equal(10, StudioCatalog.All.Select(m => m.Folder).Distinct().Count());
            Assert.Equal(StudioCatalog.All.OrderBy(m => m.Number), StudioCatalog.DevelopmentOrder.OrderBy(m => m.Number));
            Assert.Equal(new[] { "06", "01" }, StudioCatalog.DevelopmentOrder.Take(2).Select(m => m.Number));
            Assert.Equal("DanCI Studio — 06 Change Tracker", StudioCatalog.ChangeTracker.Product);
            Assert.Contains(LicenseProducts.StudioPack, StudioCatalog.ChangeTracker.AcceptedProducts);
            Assert.DoesNotContain(LicenseProducts.Boq, StudioCatalog.ChangeTracker.AcceptedProducts);
            Assert.Same(StudioCatalog.ChangeTracker, StudioCatalog.ByNumber("6"));
            Assert.Same(StudioCatalog.RegulatoryChecker, StudioCatalog.ByProduct("DanCI Studio — 10 Regulatory Checker"));
        }
    }

    public class MarketTests
    {
        private static MarketCatalog Load() => MarketCatalog.Load(Paths.Config);

        [Fact]
        public void Pays_du_marche_vise_avec_leur_monnaie()
        {
            MarketCatalog m = Load();
            Assert.Empty(m.Problems);
            Assert.Equal(27, m.Countries.Count);
            Assert.Equal(11, m.InZone("afrique-centrale").Count());
            Assert.Equal(15, m.InZone("afrique-ouest").Count());
            Assert.Equal(new[] { "BF", "ML", "MR", "NE", "SN", "TD" }, m.InZone("sahel").Select(c => c.Code).OrderBy(c => c));
            Assert.Equal("XAF", m.Country("cm").Currency);
            Assert.Equal("XOF", m.Country("SN").Currency);
            Assert.Equal("NGN", m.Country("NG").Currency);
            Assert.Equal("GHS", m.Country("GH").Currency);
            Assert.Equal("GNF", m.Country("GN").Currency);
            Assert.Equal(0, m.Currency("XAF").Decimals);
            Assert.All(m.Countries, c => Assert.NotNull(m.Currency(c.Currency)));
            Assert.Contains(m.Standards, s => s.Code == "eurocodes");
            Assert.Contains(m.Standards, s => s.Code == "bs");
        }

        [Fact]
        public void Langue_proposee_par_pays_portugais_et_espagnol_prevus()
        {
            MarketCatalog m = Load();
            Assert.Equal("fr", MarketCatalog.DefaultLanguage(m.Country("CM")));
            Assert.Equal("en", MarketCatalog.DefaultLanguage(m.Country("NG")));
            Assert.Equal("en", MarketCatalog.DefaultLanguage(m.Country("RW")));
            // Portugais et espagnol prevus, pas encore traduits : francais en attendant.
            Assert.Equal("fr", MarketCatalog.DefaultLanguage(m.Country("AO")));
            Assert.Equal("fr", MarketCatalog.DefaultLanguage(m.Country("GQ")));
            Assert.True(Localizer.Languages.Single(l => l.Code == "pt").Planned);
            Assert.True(Localizer.Languages.Single(l => l.Code == "es").Planned);
        }

        [Fact]
        public void Reglages_projet_rien_d_impose()
        {
            MarketCatalog m = Load();
            var s = new StudioProjectSettings();
            Localizer fr = Localizer.Load(Paths.Languages, "fr");
            Assert.Equal(3, s.Missing(fr).Count);
            s.ChooseCountry(m.Country("NG"));
            Assert.Equal("NG", s.Country);
            Assert.Equal("NGN", s.Currency);
            Assert.Equal("fr", s.Language); // la langue deja choisie est gardee
            s.ChooseCountry(m.Country("CM"));
            Assert.Equal("NGN", s.Currency); // la monnaie choisie n'est pas changee en douce
            s.ChooseCountry(m.Country("CM"), keepCurrency: false);
            Assert.Equal("XAF", s.Currency);
            Assert.Single(s.Missing(fr)); // reste la reference normative
            Assert.Contains("référence normative", s.Missing(fr)[0]);

            string dir = Paths.Temp();
            string model = Path.Combine(dir, "Immeuble R+4.rvt");
            string project = StudioProjectSettings.PathFor(model);
            Assert.Equal(Path.Combine(dir, "Immeuble R+4_DanCI_studio.json"), project);
            s.Standards = "eurocodes";
            s.Save(project, Path.Combine(dir, "defaut.json"));
            StudioProjectSettings back = StudioProjectSettings.Load(project, null);
            Assert.Equal("CM", back.Country);
            Assert.Equal("eurocodes", back.Standards);
            Assert.Empty(back.Missing(fr));
            Assert.Null(StudioProjectSettings.PathFor("Modele cloud"));
        }
    }

    public class LocalizationTests
    {
        [Fact]
        public void Anglais_complet_et_repli_sur_le_francais()
        {
            Localizer en = Localizer.Load(Paths.Languages, "en");
            Assert.Equal("en", en.Language);
            Assert.Empty(en.MissingKeys());
            Assert.Equal("Added", en["kind.added"]);
            Localizer fr = Localizer.Load(Paths.Languages, "fr");
            Assert.Equal("Ajouté", fr["kind.added"]);
            Assert.Equal("cle.inconnue", fr["cle.inconnue"]);
            Assert.Contains("12 %", fr.T("compare.warn.few_shared", "12"));
            // Langue prevue sans fichier : francais.
            Assert.Equal("fr", Localizer.Load(Paths.Languages, "pt").Language);
        }

        [Fact]
        public void Aucun_texte_vide_dans_les_fichiers_de_langue()
        {
            foreach (string code in new[] { "fr", "en" })
            {
                var problems = new List<string>();
                var d = StudioJson.Read<Dictionary<string, string>>(Path.Combine(Paths.Languages, code + ".json"), problems);
                Assert.Empty(problems);
                Assert.All(d, kv => Assert.False(string.IsNullOrWhiteSpace(kv.Value), code + " : " + kv.Key));
            }
        }
    }

    public class RuleBookTests
    {
        [Fact]
        public void Les_modeles_livres_ne_contiennent_aucune_valeur_reglementaire()
        {
            foreach (string f in Directory.GetFiles(Paths.RuleTemplates, "*.json"))
            {
                string text = File.ReadAllText(f);
                Assert.DoesNotContain("\"valeur\"", text);
                var problems = new List<string>();
                RuleTemplate t = StudioJson.Read<RuleTemplate>(f, problems);
                Assert.Empty(problems);
                Assert.NotEmpty(t.Rules);
                Assert.All(t.Rules, r => Assert.False(string.IsNullOrWhiteSpace(r.LabelEn), r.Id));
            }
            Assert.Equal(RuleDomains.All.OrderBy(d => d), Directory.GetFiles(Paths.RuleTemplates, "*.json").Select(Path.GetFileNameWithoutExtension).OrderBy(d => d));
        }

        [Fact]
        public void Regle_inconnue_signalee_puis_saisie_puis_validee_avec_source()
        {
            string user = Paths.Temp();
            var market = MarketCatalog.Load(Paths.Config);
            Localizer fr = Localizer.Load(Paths.Languages, "fr");
            RuleSet set = RuleBook.Load(Paths.RuleTemplates, user, "CM", RuleDomains.Accessibility);
            Assert.Empty(set.Problems);
            Assert.All(set.Entries, e => Assert.Equal(RuleStatus.Unknown, e.Status));
            RuleEntry door = set["porte.passage_utile_min"];
            Assert.False(door.IsKnown);
            string w = door.Warning(market.Country("CM"), fr);
            Assert.Contains("Cameroun", w);
            Assert.Contains("ne l'invente pas", w);

            RuleBook.Enter(set, "porte.passage_utile_min", 90m, null, "Bureau d'études", new DateTime(2026, 12, 5));
            Assert.True(door.IsKnown);
            Assert.Equal(RuleStatus.Entered, door.Status);
            Assert.Contains("non validée", door.Warning(market.Country("CM"), fr));
            Assert.False(RuleBook.Validate(set, "porte.passage_utile_min", "Ing. X", DateTime.Today, out string why));
            Assert.Contains("source", why);

            RuleBook.Enter(set, "porte.passage_utile_min", 90m, "Texte national, article à citer", "Bureau d'études", new DateTime(2026, 12, 5));
            Assert.True(RuleBook.Validate(set, "porte.passage_utile_min", "Ing. X", new DateTime(2026, 12, 6), out _));
            Assert.Null(door.Warning(market.Country("CM"), fr));
            RuleBook.Save(user, set);

            RuleSet back = RuleBook.Load(Paths.RuleTemplates, user, "CM", RuleDomains.Accessibility);
            Assert.Equal(RuleStatus.Validated, back["porte.passage_utile_min"].Status);
            Assert.Equal(90m, back["porte.passage_utile_min"].Value);
            Assert.Equal("Ing. X", back["porte.passage_utile_min"].By);
            Assert.Equal(set.Entries.Count - 1, back.Missing.Count());
            // Un autre pays n'herite pas de la valeur.
            Assert.False(RuleBook.Load(Paths.RuleTemplates, user, "SN", RuleDomains.Accessibility)["porte.passage_utile_min"].IsKnown);
        }
    }

    public class ModuleLicenseTests
    {
        private static (string priv, string pub) Keys()
        {
            using (var rsa = System.Security.Cryptography.RSA.Create(2048))
                return (new string(System.Security.Cryptography.PemEncoding.Write("PRIVATE KEY", rsa.ExportPkcs8PrivateKey())), Convert.ToBase64String(rsa.ExportSubjectPublicKeyInfo()));
        }

        private const string Pc = "AAAA-BBBB-CCCC-DDDD";
        private static readonly DateTime Today = new DateTime(2027, 3, 1);

        private static string Key(string priv, string product, string pc = Pc)
        {
            var l = new LicenseInfo
            {
                Product = product, Id = "DANCI-T", Licensee = "Bureau Test", Email = "test@example.com", Format = 2,
                Type = LicenseTypes.Workstation, MachineCodes = new List<string> { pc }, IssuedAt = new DateTime(2027, 1, 1), Expires = new DateTime(2027, 12, 31)
            };
            LicenseManager.Sign(l, priv);
            return LicenseManager.EncodeKey(l);
        }

        [Fact]
        public void Essai_par_extension_puis_activation_de_l_extension()
        {
            var (priv, pub) = Keys();
            LicenseFolders folders = LicenseFolders.Under(Paths.Temp());
            var tracker = new ModuleLicense(StudioCatalog.ChangeTracker, Pc, folders, null, pub);
            var doctor = new ModuleLicense(StudioCatalog.BimDoctor, Pc, folders, null, pub);

            LicenseStatus t0 = tracker.Evaluate(Today);
            Assert.Equal(LicenseState.Trial, t0.State);
            Assert.Equal(LicenseManager.TrialDays, t0.DaysLeft);
            Assert.Contains("Change Tracker", ModuleLicense.ExportNotice(t0, StudioCatalog.ChangeTracker));
            // L'essai d'une extension ne consomme pas celui d'une autre.
            Assert.Equal(LicenseState.TrialExpired, tracker.Evaluate(Today.AddDays(20)).State);
            Assert.Equal(LicenseState.Trial, doctor.Evaluate(Today.AddDays(20)).State);

            // Cle d'une autre extension : refusee, rien n'est enregistre.
            LicenseStatus wrong = tracker.Activate(Key(priv, StudioCatalog.BimDoctor.Product), "Bureau Test", "test@example.com", Today.AddDays(20));
            Assert.Equal(LicenseState.WrongProduct, wrong.State);
            Assert.False(File.Exists(Path.Combine(tracker.ModuleFolder, "licence.danci-licence")));
            // Cle du BOQ : refusee aussi.
            Assert.Equal(LicenseState.WrongProduct, tracker.Activate(Key(priv, LicenseProducts.Boq), "Bureau Test", "test@example.com", Today.AddDays(20)).State);

            LicenseStatus ok = tracker.Activate(Key(priv, StudioCatalog.ChangeTracker.Product), "Bureau Test", "test@example.com", Today.AddDays(20));
            Assert.Equal(LicenseState.Licensed, ok.State);
            Assert.Equal(LicenseState.Licensed, tracker.Evaluate(Today.AddDays(20)).State);
            Assert.Null(ModuleLicense.ExportNotice(tracker.Evaluate(Today.AddDays(20)), StudioCatalog.ChangeTracker));
            // La licence Change Tracker n'ouvre pas BIM Doctor.
            Assert.NotEqual(LicenseState.Licensed, doctor.Evaluate(Today.AddDays(20)).State);
        }

        [Fact]
        public void Le_pack_ouvre_toutes_les_extensions()
        {
            var (priv, pub) = Keys();
            LicenseFolders folders = LicenseFolders.Under(Paths.Temp());
            var tracker = new ModuleLicense(StudioCatalog.ChangeTracker, Pc, folders, null, pub);
            LicenseStatus ok = tracker.Activate(Key(priv, LicenseProducts.StudioPack), "Bureau Test", "test@example.com", Today);
            Assert.Equal(LicenseState.Licensed, ok.State);
            Assert.True(File.Exists(Path.Combine(tracker.PackFolder, "licence.danci-licence")));
            foreach (StudioModule m in StudioCatalog.All)
                Assert.Equal(LicenseState.Licensed, new ModuleLicense(m, Pc, folders, null, pub).Evaluate(Today).State);
            // Sur un autre PC, la licence « poste » ne s'applique pas.
            Assert.Equal(LicenseState.WrongMachine, new ModuleLicense(StudioCatalog.BimDoctor, "FFFF-0000-1111-2222", folders, null, pub).Evaluate(Today).State);
        }

        [Fact]
        public void Nom_ou_e_mail_differents_refuses_et_horloge_reculee_detectee()
        {
            var (priv, pub) = Keys();
            LicenseFolders folders = LicenseFolders.Under(Paths.Temp());
            var tracker = new ModuleLicense(StudioCatalog.ChangeTracker, Pc, folders, null, pub);
            Assert.Equal(LicenseState.IdentityMismatch, tracker.Activate(Key(priv, StudioCatalog.ChangeTracker.Product), "Autre Nom", "test@example.com", Today).State);
            tracker.Evaluate(Today.AddDays(10));
            Assert.Equal(LicenseState.ClockBack, tracker.Evaluate(Today).State);
        }

        [Fact]
        public void Demande_d_activation_nomme_l_extension()
        {
            var tracker = new ModuleLicense(StudioCatalog.ChangeTracker, Pc, LicenseFolders.Under(Paths.Temp()));
            string r = tracker.RequestText("Bureau Test", "test@example.com", "0.1.0");
            Assert.Contains("Produit : DanCI Studio — 06 Change Tracker", r);
            Assert.Contains(Pc, r);
            Assert.Contains("Version : 0.1.0", r);
        }

        [Fact]
        public void Journal_par_extension_sans_jamais_echouer()
        {
            string dir = Paths.Temp();
            var log = new StudioLog("ChangeTracker", dir);
            log.Info("bonjour");
            log.Error("aie", new InvalidOperationException("x"));
            string text = File.ReadAllText(log.CurrentFile);
            Assert.Contains("INFO  bonjour", text);
            Assert.Contains("InvalidOperationException", text);
            Assert.StartsWith("changetracker-", Path.GetFileName(log.CurrentFile));
            new StudioLog("X", "\0invalide").Info("ne leve pas");
        }
    }
}

using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using DanCI.BOQ.Core.Model;
using DanCI.BOQ.Core.Pricing;
using Xunit;

namespace DanCI.BOQ.Tests
{
    /// <summary>Bibliotheque de prix partagee : copie locale, regions, gestionnaires, publication controlee, ecarts.</summary>
    public class SharedPriceLibraryTests : IDisposable
    {
        private readonly string dir = Path.Combine(Path.GetTempPath(), "danci-shared-" + Guid.NewGuid().ToString("N"));

        public SharedPriceLibraryTests() => Directory.CreateDirectory(dir);

        public void Dispose()
        {
            try { Directory.Delete(dir, true); } catch (IOException) { }
        }

        private static PriceLibrary Company() => new PriceLibrary
        {
            SchemaVersion = 1, Name = "Prix entreprise", Version = 3, Managers = new List<string> { "DOMAINE\\Daniel" },
            Regions = new Dictionary<string, decimal> { { "Kinshasa", 1m }, { "Lubumbashi", 1.12m } },
            Prices = new List<PriceEntry>
            {
                new PriceEntry { Code = "03.01", Designation = "Béton poteaux", Unit = BoqUnit.CubicMeter, UnitPrice = 200m, Currency = Currency.USD },
                new PriceEntry { Code = "05.01", Designation = "Maçonnerie", Unit = BoqUnit.SquareMeter, UnitPrice = 20m, Currency = Currency.USD }
            }
        };

        [Fact]
        public void Copie_locale_quand_le_dossier_partage_est_inaccessible()
        {
            string shared = Path.Combine(dir, "partage", "prix.json");
            string cache = Path.Combine(dir, "copie.json");
            Directory.CreateDirectory(Path.GetDirectoryName(shared));
            PriceLibraryStore.Save(shared, Company());
            SharedLibraryState ok = SharedPriceLibrary.Load(shared, cache);
            Assert.True(ok.IsAvailable);
            Assert.False(ok.FromCache);
            Assert.True(File.Exists(cache));
            File.Delete(shared); // reseau coupe
            SharedLibraryState offline = SharedPriceLibrary.Load(shared, cache);
            Assert.True(offline.IsAvailable);
            Assert.True(offline.FromCache);
            Assert.Contains("COPIE LOCALE", SharedPriceLibrary.Describe(offline));
        }

        [Fact]
        public void Coefficient_de_region_sans_toucher_a_l_original()
        {
            PriceLibrary lib = Company();
            PriceLibrary lub = SharedPriceLibrary.ForRegion(lib, "lubumbashi", out decimal k);
            Assert.Equal(1.12m, k);
            Assert.Equal(224m, lub.Prices.First(p => p.Code == "03.01").UnitPrice);
            Assert.Equal(200m, lib.Prices.First(p => p.Code == "03.01").UnitPrice);
            Assert.Same(lib, SharedPriceLibrary.ForRegion(lib, "Kinshasa", out decimal k1));
            Assert.Equal(1m, k1);
        }

        [Fact]
        public void Seuls_les_gestionnaires_publient_et_jamais_sur_une_version_perimee()
        {
            string shared = Path.Combine(dir, "prix.json");
            PriceLibraryStore.Save(shared, Company());
            var newPrice = new[] { new PriceEntry { Code = "03.01", Designation = "Béton poteaux", Unit = BoqUnit.CubicMeter, UnitPrice = 210m, Currency = Currency.USD } };
            var now = new DateTime(2026, 12, 1, 10, 0, 0);

            Assert.Contains("n'est pas gestionnaire", SharedPriceLibrary.Publish(shared, newPrice, "Paul", 3, null, now));
            Assert.Contains("publiée entre-temps", SharedPriceLibrary.Publish(shared, newPrice, "daniel", 2, null, now));
            Assert.Null(SharedPriceLibrary.Publish(shared, newPrice, "daniel", 3, "prix ciment", now));

            PriceLibrary after = PriceLibraryStore.Load(shared, new List<BoqIssue>());
            Assert.Equal(4, after.Version);
            Assert.Equal("daniel", after.UpdatedBy);
            Assert.Equal(210m, after.Prices.Single(p => p.Code == "03.01").UnitPrice);
            Assert.Equal(2, after.Prices.Count);
            Assert.Contains("prix ciment", after.Log[0]);
            Assert.Single(Directory.GetFiles(dir, "prix.json.*.bak"));
            Assert.Contains("aucun prix", SharedPriceLibrary.Publish(shared, newPrice, "daniel", 4, null, now));
        }

        [Fact]
        public void Ecarts_entre_projet_et_entreprise()
        {
            PriceLibrary company = Company();
            var project = new PriceLibrary { Prices = new List<PriceEntry>
            {
                new PriceEntry { Code = "03.01", UnitPrice = 240m, Currency = Currency.USD },
                new PriceEntry { Code = "05.01", UnitPrice = 20m, Currency = Currency.USD },
                new PriceEntry { Code = "09.99", UnitPrice = 5m, Currency = Currency.USD }
            } };
            List<PriceGap> gaps = SharedPriceLibrary.Compare(project, company);
            PriceGap g = Assert.Single(gaps);
            Assert.Equal("03.01", g.Code);
            Assert.Equal(0.2m, g.Gap);
        }

        [Fact]
        public void Reglage_du_poste_et_fichier_projet()
        {
            string settings = Path.Combine(dir, "reglage.json");
            SharedPriceLibrary.SaveSettings(new SharedLibrarySettings { Path = @"\\serveur\prix\entreprise.json" }, settings);
            Assert.Equal(@"\\serveur\prix\entreprise.json", SharedPriceLibrary.LoadSettings(settings).Path);
            var pf = new ProjectFile { PriceRegion = "Lubumbashi" };
            var back = System.Text.Json.JsonSerializer.Deserialize<ProjectFile>(System.Text.Json.JsonSerializer.Serialize(pf));
            Assert.Equal("Lubumbashi", back.PriceRegion);
        }
    }
}

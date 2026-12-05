using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using ClosedXML.Excel;
using DanCI.BimDoctor.Core;
using DanCI.BimDoctor.Export;
using DanCI.Studio.Common;
using Xunit;

namespace DanCI.Studio.Tests
{
    internal static class Sample
    {
        private static long next = 1000;

        public static ElementFact E(string label) => new ElementFact(++next, Guid.NewGuid().ToString(), label);

        /// <summary>Maquette propre : 1000 elements, rien a signaler.</summary>
        public static ModelFacts Clean()
        {
            var f = new ModelFacts { ModelName = "Propre", ModelPath = @"C:\p\Propre.rvt", FileSizeBytes = 50L * 1048576, ElementCount = 1000, PurgeableCount = 10 };
            f.CountByCategory["OST_Walls"] = 990;
            f.CountByCategory["OST_GenericModel"] = 10;
            f.Families.Add(new FamilyFact { Name = "Porte", Category = "Portes", Instances = 12 });
            f.Views.Add(new ViewFact { Element = E("v1"), Name = "RDC", Kind = ViewKind.Plan, HasTemplate = true, OnSheet = true });
            f.Views.Add(new ViewFact { Element = E("v2"), Name = "Coupe A", Kind = ViewKind.Section, HasTemplate = true, OnSheet = true });
            f.Sheets.Add(new SheetFact { Element = E("s"), Number = "A-101", Name = "Plan RDC", Views = 1 });
            f.Rooms.Add(new RoomFact { Element = E("r1"), Number = "1", Name = "Séjour", Level = "RDC", Placed = true, AreaM2 = 20 });
            f.Levels.Add(new DatumFact { Element = E("l1"), Name = "RDC", ElevationM = 0, Pinned = true });
            f.Levels.Add(new DatumFact { Element = E("l2"), Name = "Étage 1", ElevationM = 3, Pinned = true });
            f.Grids.Add(new DatumFact { Element = E("g"), Name = "A", Pinned = true });
            f.ProjectInfo["name"] = "Immeuble R+4";
            f.ProjectInfo["number"] = "2026-014";
            f.ProjectInfo["client"] = "SCI Lumière";
            f.ProjectInfo["address"] = "Kinshasa, Gombe";
            return f;
        }
    }

    public class HealthCheckerTests
    {
        [Fact]
        public void Maquette_propre_note_100_et_verdict_bonne_sante()
        {
            HealthReport r = HealthChecker.Check(Sample.Clean(), HealthConfig.Default());
            Assert.Equal(100, r.Score);
            Assert.Equal("good", r.Verdict);
            Assert.Equal(0, r.Count(HealthStatus.Failed));
            Assert.Equal(0, r.Count(HealthStatus.Warning));
            // Non partagee et sans convention de nommage : hors note, jamais devine.
            Assert.Equal(HealthStatus.NotAvailable, r[HealthChecks.Worksets].Status);
            Assert.Equal(HealthStatus.NotConfigured, r[HealthChecks.Naming].Status);
        }

        [Fact]
        public void Seuils_avertir_et_corriger()
        {
            var t = new CheckThreshold(5, 1, 5);
            Assert.Equal(HealthStatus.Ok, HealthChecker.Grade(0, t));
            Assert.Equal(HealthStatus.Warning, HealthChecker.Grade(1, t));
            Assert.Equal(HealthStatus.Failed, HealthChecker.Grade(5, t));
            Assert.Equal(HealthStatus.NotAvailable, HealthChecker.Grade(null, t));
        }

        [Fact]
        public void Avertissements_rapportes_a_100_elements_et_groupes_par_type()
        {
            ModelFacts f = Sample.Clean();
            for (int i = 0; i < 30; i++)
                f.Warnings.Add(new WarningFact { Description = i < 20 ? "Éléments identiques au même endroit" : "Murs qui se chevauchent", Elements = { Sample.E("mur " + i) } });
            HealthReport r = HealthChecker.Check(f, HealthConfig.Default());
            HealthCheck w = r[HealthChecks.Warnings];
            Assert.Equal(3.0, w.Value);
            Assert.Equal(HealthStatus.Warning, w.Status);
            Assert.Equal(30, w.Elements.Count);
            Assert.Equal(20, w.Details.First().Args[0]);
            Assert.True(r.Score < 100);
        }

        [Fact]
        public void Imports_dao_familles_in_situ_et_liens_decharges()
        {
            ModelFacts f = Sample.Clean();
            for (int i = 0; i < 6; i++) f.CadFiles.Add(new CadFact { Element = Sample.E("dwg"), Name = "plan" + i + ".dwg", IsLinked = false });
            f.CadFiles.Add(new CadFact { Element = Sample.E("dwg lié"), Name = "géomètre.dwg", IsLinked = true, OwnerView = "Site" });
            f.Families.Add(new FamilyFact { Name = "Escalier in situ", Category = "Escaliers", InPlace = true, Instances = 1, Elements = { Sample.E("esc") } });
            f.RevitLinks.Add(new LinkFact { Name = "Structure.rvt", Loaded = false, UnpinnedInstances = 1, Instances = { Sample.E("lien") } });
            HealthReport r = HealthChecker.Check(f, HealthConfig.Default());
            Assert.Equal(6, r[HealthChecks.CadImports].Value);
            Assert.Equal(HealthStatus.Failed, r[HealthChecks.CadImports].Status);
            Assert.Equal(HealthStatus.Ok, r[HealthChecks.InPlace].Status);
            Assert.Single(r[HealthChecks.InPlace].Elements);
            Assert.Equal(HealthStatus.Failed, r[HealthChecks.Links].Status);
            Assert.Equal(1, r[HealthChecks.Pinned].Value);
        }

        [Fact]
        public void Pieces_non_placees_non_fermees_et_en_double()
        {
            ModelFacts f = Sample.Clean();
            f.Rooms.Add(new RoomFact { Element = Sample.E("r2"), Number = "2", Name = "Chambre", Level = "RDC", Placed = false });
            f.Rooms.Add(new RoomFact { Element = Sample.E("r3"), Number = "3", Name = "Cuisine", Level = "RDC", Placed = true, AreaM2 = 0 });
            f.Rooms.Add(new RoomFact { Element = Sample.E("r4"), Number = "1", Name = "Séjour bis", Level = "RDC", Placed = true, AreaM2 = 8 });
            HealthCheck c = HealthChecker.Check(f, HealthConfig.Default())[HealthChecks.Rooms];
            Assert.Equal(4, c.Value); // 1 non placee + 1 non fermee + 2 pieces numero 1 au RDC
            Assert.Equal(HealthStatus.Warning, c.Status);
        }

        [Fact]
        public void Niveaux_a_la_meme_altitude_detectes()
        {
            ModelFacts f = Sample.Clean();
            f.Levels.Add(new DatumFact { Element = Sample.E("l3"), Name = "Niveau 1 copie", ElevationM = 3.001, Pinned = true });
            HealthCheck c = HealthChecker.Check(f, HealthConfig.Default())[HealthChecks.Levels];
            Assert.Equal(1, c.Value);
            Assert.Equal(HealthStatus.Warning, c.Status);
            Assert.Equal(2, c.Elements.Count);
        }

        [Fact]
        public void Infos_projet_du_gabarit_comptees_manquantes()
        {
            ModelFacts f = Sample.Clean();
            f.ProjectInfo["name"] = "Project Name";
            f.ProjectInfo["client"] = "  ";
            HealthCheck c = HealthChecker.Check(f, HealthConfig.Default())[HealthChecks.ProjectInfo];
            Assert.Equal(2, c.Value);
            Assert.Equal(HealthStatus.Warning, c.Status);
        }

        [Fact]
        public void Information_absente_jamais_devinee()
        {
            ModelFacts f = Sample.Clean();
            f.FileSizeBytes = null;
            f.PurgeableCount = null;
            f.Rooms.Clear();
            HealthReport r = HealthChecker.Check(f, HealthConfig.Default());
            Assert.Equal(HealthStatus.NotAvailable, r[HealthChecks.FileSize].Status);
            Assert.Equal(HealthStatus.NotAvailable, r[HealthChecks.Purgeable].Status);
            Assert.Equal(HealthStatus.NotAvailable, r[HealthChecks.Rooms].Status);
            Assert.Null(r[HealthChecks.FileSize].Value);
            Assert.Equal(100, r.Score);
        }

        [Fact]
        public void Nommage_controle_seulement_si_l_entreprise_le_definit()
        {
            ModelFacts f = Sample.Clean();
            f.Sheets.Add(new SheetFact { Element = Sample.E("s2"), Number = "12", Name = "vrac", Views = 0 });
            HealthConfig c = HealthConfig.Default();
            c.Naming.Sheets = @"^[A-Z]-\d{3} - .+$";
            HealthCheck n = HealthChecker.Check(f, c)[HealthChecks.Naming];
            Assert.Equal(1, n.Value);
            Assert.Equal(HealthStatus.Warning, n.Status);

            c.Naming.Sheets = "([";
            Assert.Equal(HealthStatus.NotConfigured, HealthChecker.Check(f, c)[HealthChecks.Naming].Status);
        }

        [Fact]
        public void Controle_desactive_hors_note()
        {
            ModelFacts f = Sample.Clean();
            for (int i = 0; i < 10; i++) f.CadFiles.Add(new CadFact { Element = Sample.E("dwg"), Name = "x.dwg" });
            HealthConfig c = HealthConfig.Default();
            c.Checks[HealthChecks.CadImports].Enabled = false;
            HealthReport r = HealthChecker.Check(f, c);
            Assert.Equal(HealthStatus.NotConfigured, r[HealthChecks.CadImports].Status);
            Assert.Equal(100, r.Score);
        }

        [Fact]
        public void Maquette_partagee_avec_un_seul_sous_projet_utilise()
        {
            ModelFacts f = Sample.Clean();
            f.IsWorkshared = true;
            f.Worksets.Add(new WorksetFact { Name = "Sous-projet1", Elements = 1000 });
            f.Worksets.Add(new WorksetFact { Name = "Niveaux et quadrillages", Elements = 0 });
            Assert.Equal(HealthStatus.Warning, HealthChecker.Check(f, HealthConfig.Default())[HealthChecks.Worksets].Status);
        }
    }

    public class HealthConfigFileTests
    {
        [Fact]
        public void Fichier_livre_lisible_et_complet()
        {
            var problems = new List<string>();
            HealthConfig c = HealthConfig.Load(Paths.Config, problems);
            Assert.Empty(problems);
            foreach (var (id, _) in HealthChecks.All)
            {
                Assert.True(c.Checks.ContainsKey(id), "seuil manquant : " + id);
                Assert.True(c.Checks[id].Enabled);
            }
            Assert.Equal(15, c.Checks[HealthChecks.Warnings].Weight);
            Assert.False(c.Naming.Any); // aucune convention imposee
            Assert.Contains("Project Name", c.ProjectInfoPlaceholders);
            // Le fichier livre et les valeurs par defaut du code disent la meme chose.
            HealthConfig d = HealthConfig.Default();
            foreach (var (id, _) in HealthChecks.All)
            {
                Assert.Equal(d.Checks[id].Weight, c.Checks[id].Weight);
                Assert.Equal(d.Checks[id].Warn, c.Checks[id].Warn);
                Assert.Equal(d.Checks[id].Fail, c.Checks[id].Fail);
            }
        }

        [Fact]
        public void Fichier_absent_valeurs_par_defaut()
        {
            HealthConfig c = HealthConfig.Load(Paths.Temp());
            Assert.Equal(HealthChecks.All.Count, c.Checks.Count);
        }

        [Fact]
        public void Seuil_manquant_dans_le_fichier_complete_par_defaut()
        {
            string dir = Paths.Temp();
            File.WriteAllText(Path.Combine(dir, HealthConfig.FileName), "{ \"checks\": { \"avertissements\": { \"weight\": 30, \"warn\": 2, \"fail\": 8 } } }");
            HealthConfig c = HealthConfig.Load(dir);
            Assert.Equal(30, c.Checks[HealthChecks.Warnings].Weight);
            Assert.Equal(HealthConfig.Default().Checks[HealthChecks.Rooms].Weight, c.Checks[HealthChecks.Rooms].Weight);
        }
    }

    public class HealthHistoryTests
    {
        [Fact]
        public void Historique_a_cote_de_la_maquette_et_diagnostic_precedent()
        {
            string dir = Paths.Temp();
            string model = Path.Combine(dir, "Immeuble.rvt");
            string path = HealthHistory.PathFor(model);
            Assert.Equal(Path.Combine(dir, "Immeuble_DanCI_bimdoctor", "historique.json"), path);
            Assert.Null(HealthHistory.PathFor(null));
            Assert.Null(HealthHistory.PathFor("cloud://projet/Immeuble.rvt"));

            ModelFacts f1 = Sample.Clean();
            f1.CollectedAt = new DateTime(2026, 11, 1, 9, 0, 0);
            for (int i = 0; i < 6; i++) f1.CadFiles.Add(new CadFact { Element = Sample.E("dwg"), Name = "x.dwg" });
            var h = new HealthHistory();
            h.Add(HealthChecker.Check(f1, HealthConfig.Default()));
            h.Save(path);

            ModelFacts f2 = Sample.Clean();
            f2.CollectedAt = new DateTime(2026, 12, 1, 9, 0, 0);
            HealthReport r2 = HealthChecker.Check(f2, HealthConfig.Default());
            HealthHistory loaded = HealthHistory.Load(path);
            HistoryEntry before = loaded.Before(r2.Date);
            Assert.NotNull(before);
            Assert.True(before.Score < r2.Score);
            Assert.Equal(6, before.Values[HealthChecks.CadImports]);
            Assert.Equal(HealthStatus.Failed, before.Statuses[HealthChecks.CadImports]);
            Localizer fr = Localizer.Load(Paths.Languages, "fr");
            Assert.Equal("−6", HealthText.Trend(before.Values[HealthChecks.CadImports], r2[HealthChecks.CadImports].Value, fr));
        }
    }

    public class HealthTextTests
    {
        [Theory]
        [InlineData("fr")]
        [InlineData("en")]
        public void Chaque_controle_a_titre_pourquoi_et_correction(string lang)
        {
            Localizer tr = Localizer.Load(Paths.Languages, lang);
            foreach (var (id, theme) in HealthChecks.All)
            {
                foreach (string part in new[] { "title", "why", "fix" })
                    Assert.NotEqual("bd.check." + id + "." + part, tr.T("bd.check." + id + "." + part));
                Assert.NotEqual("bd.theme." + theme, HealthText.Theme(theme, tr));
            }
            foreach (HealthStatus s in Enum.GetValues(typeof(HealthStatus)))
                Assert.DoesNotContain("bd.status", HealthText.Status(s, tr));
        }

        [Theory]
        [InlineData("fr")]
        [InlineData("en")]
        public void Toutes_les_mesures_se_traduisent(string lang)
        {
            Localizer tr = Localizer.Load(Paths.Languages, lang);
            ModelFacts f = Sample.Clean();
            f.IsWorkshared = true;
            f.Worksets.Add(new WorksetFact { Name = "A", Elements = 5 });
            f.Warnings.Add(new WarningFact { Description = "x", Elements = { Sample.E("m") } });
            f.ProjectInfo.Remove("client");
            HealthConfig c = HealthConfig.Default();
            c.Naming.Levels = "^N";
            HealthReport r = HealthChecker.Check(f, c);
            foreach (HealthCheck chk in r.Checks)
            {
                string m = HealthText.Render(chk.Measure, tr);
                Assert.DoesNotContain("bd.", m);
                foreach (LocalText d in chk.Details) Assert.DoesNotContain("bd.", HealthText.Render(d, tr));
            }
            Assert.DoesNotContain("bd.", HealthText.Verdict(r, tr));
        }
    }

    public class HealthReportTests
    {
        [Theory]
        [InlineData("fr")]
        [InlineData("en")]
        public void Classeur_excel_cinq_feuilles_et_csv(string lang)
        {
            string dir = Paths.Temp();
            ModelFacts f = Sample.Clean();
            f.Warnings.Add(new WarningFact { Description = "Éléments identiques au même endroit", Elements = { Sample.E("mur") } });
            HealthReport r = HealthChecker.Check(f, HealthConfig.Default());
            var h = new HealthHistory();
            h.Add(r);
            var ctx = new ReportContext { Tr = Localizer.Load(Paths.Languages, lang), LicenseNotice = "Version d'évaluation", ToolVersion = "0.2.0", CountryName = "Cameroun" };
            string xlsx = Path.Combine(dir, "bd.xlsx");
            HealthWorkbook.WriteExcel(xlsx, r, f, h, ctx);
            using (var wb = new XLWorkbook(xlsx))
            {
                Assert.Equal(5, wb.Worksheets.Count);
                IXLWorksheet checks = wb.Worksheet(2);
                Assert.Equal(HealthChecks.All.Count + 1, checks.LastRowUsed().RowNumber());
                Assert.Contains(wb.Worksheet(1).CellsUsed(), c => c.GetString() == "Version d'évaluation");
                Assert.Equal(1, wb.Worksheet(4).Cell(2, 3).GetValue<int>());
            }
            string csv = Path.Combine(dir, "bd.csv");
            HealthWorkbook.WriteCsv(csv, r, ctx.Tr);
            string[] lines = File.ReadAllLines(csv);
            Assert.Equal(HealthChecks.All.Count + 1, lines.Length);
            Assert.DoesNotContain(lines, l => l.Contains("bd."));
        }
    }
}

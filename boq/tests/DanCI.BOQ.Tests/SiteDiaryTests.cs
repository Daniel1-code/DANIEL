using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using ClosedXML.Excel;
using DanCI.BOQ.Core.Model;
using DanCI.BOQ.Core.Planning;
using DanCI.BOQ.Export.Planning;
using Xunit;

namespace DanCI.BOQ.Tests
{
    /// <summary>Journal de chantier (0.136.0).</summary>
    public class SiteDiaryTests
    {
        private static SiteDiary Sample()
        {
            var d = new SiteDiary();
            DiaryEntry a = SiteDiaryBook.Open(d, new DateTime(2027, 3, 1), true);
            a.Weather = "Ensoleillé";
            a.Crews.Add(new DiaryCrew { Company = "Entreprise A", Trade = "Maçons", Count = 6 });
            a.Crews.Add(new DiaryCrew { Company = "Entreprise A", Trade = "Manœuvres", Count = 4 });
            a.WorkDone = "Coulage des poteaux du RDC";
            DiaryEntry b = SiteDiaryBook.Open(d, new DateTime(2027, 3, 3), true);
            b.Weather = "Forte pluie";
            b.LostHours = 4m;
            b.StopCause = "Pluie";
            return d;
        }

        [Fact]
        public void Nouvelle_page_reprend_l_effectif_de_la_veille()
        {
            SiteDiary d = Sample();
            DiaryEntry b = d.On(new DateTime(2027, 3, 3));
            Assert.Equal(10, b.Workforce);
            b.Crews[0].Count = 3;
            Assert.Equal(6, d.On(new DateTime(2027, 3, 1)).Crews[0].Count);     // copie, pas partage
            Assert.Same(b, SiteDiaryBook.Open(d, new DateTime(2027, 3, 3), true)); // pas de doublon
            DiaryEntry c = SiteDiaryBook.Open(d, new DateTime(2027, 2, 27), false);
            Assert.Empty(c.Crews);
            Assert.Equal(new DateTime(2027, 2, 27), d.Entries.First().Date);
        }

        [Fact]
        public void Recapitulatif_intemperies_et_jours_manquants()
        {
            SiteDiary d = Sample();
            var plan = new WorkPlan { StartDate = new DateTime(2027, 3, 1), WorkingDaysPerWeek = 6 };
            DiarySummary s = SiteDiaryBook.Summarize(d, plan);
            Assert.Equal(2, s.Pages);
            Assert.Equal(4m, s.LostHours);
            Assert.Equal(0.5m, s.LostDays);
            Assert.Equal(1, s.StoppedDays);
            Assert.Equal(10, s.PeakWorkforce);
            Assert.Equal(new DateTime(2027, 3, 2), s.MissingDays.Single());
        }

        [Fact]
        public void Page_visee_ni_modifiable_ni_supprimable()
        {
            SiteDiary d = Sample();
            DiaryEntry a = d.On(new DateTime(2027, 3, 1));
            Assert.NotNull(SiteDiaryBook.Validate(a, " ", DateTime.Today));
            Assert.Null(SiteDiaryBook.Validate(a, "MOE", DateTime.Today));
            Assert.True(a.IsValidated);
            Assert.NotNull(SiteDiaryBook.Validate(a, "MOE", DateTime.Today));
            Assert.NotNull(SiteDiaryBook.Delete(d, a));
            Assert.Null(SiteDiaryBook.Delete(d, d.On(new DateTime(2027, 3, 3))));
            Assert.Single(d.Entries);
        }

        [Fact]
        public void Taches_prevues_ce_jour()
        {
            var plan = new WorkPlan { StartDate = new DateTime(2027, 3, 1) };
            plan.Tasks.Add(new PlanTask { Id = "a", Start = new DateTime(2027, 3, 1), Finish = new DateTime(2027, 3, 5) });
            plan.Tasks.Add(new PlanTask { Id = "b", Start = new DateTime(2027, 3, 8), Finish = new DateTime(2027, 3, 9) });
            Assert.Equal("a", SiteDiaryBook.PlannedOn(plan, new DateTime(2027, 3, 3)).Single().Id);
            Assert.Empty(SiteDiaryBook.PlannedOn(null, DateTime.Today));
        }

        [Fact]
        public void Enregistrer_relire_et_exporter()
        {
            string dir = Path.Combine(Path.GetTempPath(), "danci-jr-" + Guid.NewGuid().ToString("N"));
            try
            {
                string proj = Path.Combine(dir, "Immeuble" + ProjectFile.Extension);
                string path = SiteDiaryStore.PathFor(proj);
                Assert.EndsWith("Immeuble_DanCI_journal.json", path);
                SiteDiary d = Sample();
                SiteDiaryStore.Save(path, d);
                SiteDiaryStore.Save(path, d);
                var issues = new List<BoqIssue>();
                SiteDiary back = SiteDiaryStore.Load(path, issues);
                Assert.Empty(issues);
                Assert.Equal(2, back.Entries.Count);
                Assert.Equal(10, back.Entries[0].Workforce);
                Assert.Equal(4m, back.Entries[1].LostHours);

                var (pdf, xlsx) = SiteDiaryDocuments.Write(dir, new DiaryExportRequest { ProjectFilePath = proj, ProjectTitle = "Immeuble", Diary = back });
                Assert.EndsWith("Immeuble_Journal_de_chantier.pdf", pdf);
                Assert.True(new FileInfo(pdf).Length > 1000);
                using (var wb = new XLWorkbook(xlsx))
                {
                    Assert.Equal(4d, wb.Worksheet("Journal").Cell(6, 4).GetDouble());   // total des heures perdues
                    Assert.Equal(5, wb.Worksheet("Effectifs").RowsUsed().Count());       // en-tete + 2 equipes x 2 jours
                }
                File.WriteAllText(path, "{ pas du json");
                Assert.Null(SiteDiaryStore.Load(path, issues));
            }
            finally
            {
                if (Directory.Exists(dir)) Directory.Delete(dir, true);
            }
        }
    }
}

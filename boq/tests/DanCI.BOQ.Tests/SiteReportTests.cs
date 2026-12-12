using System;
using System.IO;
using System.Linq;
using DanCI.BOQ.Core.Contract;
using DanCI.BOQ.Core.Model;
using DanCI.BOQ.Core.Planning;
using DanCI.BOQ.Export.Planning;
using Xunit;

namespace DanCI.BOQ.Tests
{
    /// <summary>Rapport de chantier (0.141.0) : relit les onglets, n'invente rien.</summary>
    public class SiteReportTests
    {
        private static WorkPlan Plan()
        {
            var p = new WorkPlan { StartDate = new DateTime(2027, 3, 1), FinishDate = new DateTime(2027, 4, 16), WorkingDaysPerWeek = 5 };
            p.Tasks.Add(new PlanTask { Id = "03|RDC", Lot = "03", Level = "RDC", Name = "RDC · Gros œuvre", Start = new DateTime(2027, 3, 1), Finish = new DateTime(2027, 3, 26), StartDay = 0, DurationDays = 20, Amount = 1000m, ActualPercent = 10 });
            p.Tasks.Add(new PlanTask { Id = "03|R+1", Lot = "03", Level = "R+1", Name = "R+1 · Gros œuvre", Start = new DateTime(2027, 3, 29), Finish = new DateTime(2027, 4, 16), StartDay = 20, DurationDays = 15, Amount = 1000m });
            return p;
        }

        [Fact]
        public void Rapport_relit_les_onglets_sans_rien_inventer()
        {
            string dir = Path.Combine(Path.GetTempPath(), "danci-rc-" + Guid.NewGuid().ToString("N"));
            try
            {
                Directory.CreateDirectory(dir);
                string proj = Path.Combine(dir, "Immeuble" + ProjectFile.Extension);
                var diary = new SiteDiary();
                diary.Entries.Add(new DiaryEntry { Date = new DateTime(2027, 3, 8), LostHours = 4m, StopCause = "Pluie" });
                diary.Entries.Add(new DiaryEntry { Date = new DateTime(2027, 3, 9), Events = "Visite du bureau de contrôle" });
                diary.Entries.Add(new DiaryEntry { Date = new DateTime(2027, 2, 1), Events = "Hors période" });
                SiteDiaryStore.Save(SiteDiaryStore.PathFor(proj), diary);
                var reserves = new ReserveRegister();
                reserves.Reserves.Add(new ReserveRecord { Number = 1, Date = new DateTime(2027, 3, 2), Company = "Gros œuvre BTP", DueDate = new DateTime(2027, 3, 5), Description = "Fissure" });
                ReserveRegisterStore.Save(ReserveRegisterStore.PathFor(proj), reserves);
                File.WriteAllText(SubcontractStore.PathFor(proj), "{ pas du json");

                var req = new SiteReportRequest { ProjectFilePath = proj, ProjectTitle = "Immeuble", Currency = "FCFA", From = new DateTime(2027, 3, 12), To = new DateTime(2027, 3, 6), Plan = Plan() };
                SiteReport r = SiteReportBuilder.Build(req);
                Assert.Equal(new DateTime(2027, 3, 6), r.From);                     // periode remise dans l'ordre
                Assert.Equal(7, r.Sections.Count);

                ReportSection planning = r.Sections[0];
                Assert.True(planning.HasData);
                Assert.Equal("25 %", planning.Figures[0].Value);                   // RDC a moitie prevu au 12/03, R+1 pas commence
                Assert.Contains(planning.Figures, f => f.Label.StartsWith("Tâches en retard") && f.Value == "1" && f.Alert);

                ReportSection journal = r.Sections[1];
                Assert.Equal("2 (0 visée(s))", journal.Figures[0].Value);            // la page de fevrier n'est pas comptee
                Assert.Contains(journal.Lines, l => l.Contains("arrêt 4 h : Pluie"));
                Assert.DoesNotContain(journal.Lines, l => l.Contains("Hors période"));

                Assert.Equal("Onglet pas encore utilisé pour ce projet.", r.Sections[2].Empty);
                Assert.Contains(r.Sections[3].Figures, f => f.Label == "En retard" && f.Value == "1");
                Assert.Contains("illisible", r.Sections[4].Empty);
                Assert.Equal("Onglet pas encore utilisé pour ce projet.", r.Sections[5].Empty);
                Assert.Equal("Onglet pas encore utilisé pour ce projet.", r.Sections[6].Empty);   // plans et documents (0.143.0)
                Assert.Contains(r.Highlights, h => h.StartsWith("Réserves — "));
                Assert.Equal("Immeuble_Rapport_chantier_2027-03-12", req.FileStem);
                Assert.Equal("{ pas du json", File.ReadAllText(SubcontractStore.PathFor(proj)));   // jamais reecrit

                req.Author = "K. Yao"; req.Comment = "Semaine pluvieuse.";
                string pdf = SiteReportDocuments.Write(dir, req);
                Assert.EndsWith("Immeuble_Rapport_chantier_2027-03-12.pdf", pdf);
                Assert.True(new FileInfo(pdf).Length > 1000);
                string keep = Environment.GetEnvironmentVariable("DANCI_KEEP_REPORT");
                if (!string.IsNullOrEmpty(keep)) File.Copy(pdf, keep, true);
            }
            finally
            {
                if (Directory.Exists(dir)) Directory.Delete(dir, true);
            }
        }

        [Fact]
        public void Sans_projet_ni_planning()
        {
            SiteReport r = SiteReportBuilder.Build(new SiteReportRequest { From = new DateTime(2027, 3, 1), To = new DateTime(2027, 3, 7) });
            Assert.All(r.Sections, s => Assert.False(s.HasData));
            Assert.Empty(r.Highlights);
        }
    }
}

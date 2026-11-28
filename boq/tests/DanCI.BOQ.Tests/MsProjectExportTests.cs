using System;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Xml.Linq;
using DanCI.BOQ.Core.Planning;
using DanCI.BOQ.Export.Planning;
using Xunit;

namespace DanCI.BOQ.Tests
{
    public class MsProjectExportTests
    {
        private static readonly XNamespace Ns = "http://schemas.microsoft.com/project";

        [Fact]
        public void XML_MS_Project_complet_et_ordonnancement_reproduit_par_les_liens()
        {
            PlanningSettings s = WorkPlanTests.SettingsPublic();
            s.Holidays.Add(new DateTime(2027, 1, 15));
            WorkPlan plan = WorkPlanner.Build(WorkPlanTests.RealisticBoqPublic(), WorkPlanTests.LevelsPublic, "RDC", s, new DateTime(2027, 1, 4));
            byte[] bytes = MsProjectXmlWriter.Generate(plan, s, "Villa R+1 — Kinshasa", "USD");
            string keep = Environment.GetEnvironmentVariable("DANCI_KEEP_MSP");
            if (!string.IsNullOrEmpty(keep)) File.WriteAllBytes(keep, bytes);
            XDocument doc = XDocument.Load(new MemoryStream(bytes));
            XElement project = doc.Root;
            Assert.Equal(Ns + "Project", project.Name);
            Assert.Equal("Villa R+1 — Kinshasa", (string)project.Element(Ns + "Title"));
            var tasks = project.Element(Ns + "Tasks").Elements(Ns + "Task").ToList();
            var leaves = tasks.Where(t => (string)t.Element(Ns + "Summary") == "0" && (string)t.Element(Ns + "Milestone") != "1").ToList();
            Assert.Equal(plan.Tasks.Count, leaves.Count);
            Assert.Equal(plan.Milestones.Count, tasks.Count(t => (string)t.Element(Ns + "Milestone") == "1"));
            // UID uniques, liens vers des taches existantes.
            var uids = tasks.Select(t => (int)t.Element(Ns + "UID")).ToList();
            Assert.Equal(uids.Count, uids.Distinct().Count());
            var links = tasks.SelectMany(t => t.Elements(Ns + "PredecessorLink")).ToList();
            Assert.NotEmpty(links);
            Assert.All(links, l => Assert.Contains((int)l.Element(Ns + "PredecessorUID"), uids));
            // Calendrier : jours ouvres et ferie.
            var weekDays = project.Descendants(Ns + "WeekDay").ToList();
            Assert.Equal(s.WorkingDaysPerWeek, weekDays.Count(d => (string)d.Element(Ns + "DayType") != "0" && (string)d.Element(Ns + "DayWorking") == "1"));
            Assert.Contains(weekDays, d => (string)d.Element(Ns + "DayType") == "0" && ((string)d.Descendants(Ns + "FromDate").First()).StartsWith("2027-01-15"));
            // Ordonnancement : chaque tache commence au plus tot apres ses predecesseurs (+ decalage), comme dans DanCI.
            var cal = new WorkCalendar(plan.StartDate, plan.WorkingDaysPerWeek, s.Holidays);
            var byUid = leaves.ToDictionary(t => (int)t.Element(Ns + "UID"));
            int Day(XElement t, string field) => cal.IndexOf(DateTime.Parse(((string)t.Element(Ns + field)).Substring(0, 10), CultureInfo.InvariantCulture));
            int Dur(XElement t) => (int)(System.Xml.XmlConvert.ToTimeSpan((string)t.Element(Ns + "Duration")).TotalHours / 8);
            foreach (XElement t in leaves)
            {
                Assert.Equal(Day(t, "Finish") - Day(t, "Start") + 1, Dur(t));
                var preds = t.Elements(Ns + "PredecessorLink").ToList();
                if ((string)t.Element(Ns + "ConstraintType") != "0") continue;
                int earliest = preds.Select(l => byUid[(int)l.Element(Ns + "PredecessorUID")])
                    .Zip(preds, (p, l) => Day(p, "Start") + Dur(p) + (int)l.Element(Ns + "LinkLag") / 4800).DefaultIfEmpty(0).Max();
                Assert.Equal(earliest, Day(t, "Start"));
            }
            Assert.Contains(tasks, t => ((string)t.Element(Ns + "Name")).StartsWith("Lot 03"));
            Assert.Contains(leaves, t => ((string)t.Element(Ns + "Notes") ?? string.Empty).Contains("Montant HT"));
        }
    }
}

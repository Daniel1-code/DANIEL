using System;
using System.IO;
using System.Linq;
using DanCI.BOQ.Core.Planning;
using DanCI.BOQ.Export;
using Xunit;

namespace DanCI.BOQ.Tests
{
    /// <summary>Images reelles du logiciel pour la video de presentation (seulement si DANCI_VIDEO_ASSETS est defini).</summary>
    public class VideoAssetsTests
    {
        [Fact]
        public void Images_pour_la_video()
        {
            string dir = Environment.GetEnvironmentVariable("DANCI_VIDEO_ASSETS");
            if (string.IsNullOrEmpty(dir)) return;
            Directory.CreateDirectory(dir);
            ExportContext ctx = ExportTests.Context();
            File.WriteAllText(Path.Combine(dir, "dashboard.svg"), DanCI.BOQ.Export.Pdf.DashboardBoard.Svg(ctx));
            File.WriteAllBytes(Path.Combine(dir, "dashboard.png"), DanCI.BOQ.Export.Pdf.DashboardBoard.Png(ctx, null, 2.4));
            var g = ExportTests.Context();
            g.Boq = WorkPlanTests.RealisticBoq();
            g.LevelOrder = WorkPlanTests.LevelsPublic;
            g.Schedule = new ProjectSchedule { StartDate = new DateTime(2027, 1, 4) };
            var pages = DanCI.BOQ.Export.Pdf.GanttChart.Pages(g.WorkPlan, "Immeuble R+3", true, g.LevelElevations);
            File.WriteAllText(Path.Combine(dir, "gantt.svg"), pages.First());
            var mock = typeof(DanCI.BOQ.Export.Pdf.GanttChart).Assembly.GetType("DanCI.BOQ.Export.Pdf.GuideMockups");
            foreach (string m in new[] { "MainWindow", "BoqTab", "AuditTab", "PlanningTab", "Studio", "BpuTab", "SubDetailTab" })
                File.WriteAllText(Path.Combine(dir, "ui_" + m + ".svg"), (string)mock.GetMethod(m).Invoke(null, null));
            using (var st = typeof(DanCI.BOQ.Export.Pdf.GanttChart).Assembly.GetManifestResourceStream("DanCI.BOQ.Export.author.png"))
            using (var f = File.Create(Path.Combine(dir, "author.png"))) st.CopyTo(f);
        }
    }
}

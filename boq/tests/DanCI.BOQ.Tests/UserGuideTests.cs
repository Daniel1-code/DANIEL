using System;
using System.IO;
using DanCI.BOQ.Core.Planning;
using DanCI.BOQ.Export.Pdf;
using Xunit;

namespace DanCI.BOQ.Tests
{
    public class UserGuideTests
    {
        [Fact]
        public void Guide_utilisateur_PDF_avec_illustrations_du_projet_exemple()
        {
            var ctx = ExportTests.Context();
            string board = DashboardBoard.Svg(ctx);
            WorkPlan plan = WorkPlanner.Build(WorkPlanTests.RealisticBoqPublic(), WorkPlanTests.LevelsPublic, "RDC", WorkPlanTests.SettingsPublic(), new DateTime(2027, 1, 4));
            byte[] pdf = UserGuidePdf.Generate(board, GanttChart.Pages(plan, "Villa R+1 — projet exemple"));
            Assert.True(pdf.Length > 20000);
            Assert.Equal("%PDF", System.Text.Encoding.ASCII.GetString(pdf, 0, 4));
            // Avec de vraies captures (PNG) : inserees apres les maquettes.
            byte[] png = System.Convert.FromBase64String("iVBORw0KGgoAAAANSUhEUgAAAAIAAAACCAYAAABytg0kAAAAFklEQVR42mNk+M9QzwAEjDAGNzYAAB2MA/0SVWQ8AAAAAElFTkSuQmCC");
            var shots = new System.Collections.Generic.Dictionary<string, byte[]> { ["boq"] = png, ["planning"] = png, ["temps"] = png };
            byte[] withShots = UserGuidePdf.Generate(board, null, shots);
            Assert.True(withShots.Length > 20000);
            string keep = Environment.GetEnvironmentVariable("DANCI_KEEP_GUIDE");
            if (!string.IsNullOrEmpty(keep)) File.WriteAllBytes(keep, pdf);
        }
    }
}

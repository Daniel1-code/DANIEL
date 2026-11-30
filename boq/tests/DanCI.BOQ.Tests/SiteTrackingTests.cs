using System;
using System.Linq;
using DanCI.BOQ.Core.Model;
using DanCI.BOQ.Core.Planning;
using Xunit;

namespace DanCI.BOQ.Tests
{
    /// <summary>Suivi d'execution : releve par element, valeur planifiee / acquise, etats compares.</summary>
    public class SiteTrackingTests
    {
        private static (WorkPlan plan, BoqResult boq) Sample()
        {
            var boq = new BoqResult();
            var lot = new BoqLotResult { Code = "03", Designation = "Superstructure", Trade = Trades.Structure };
            var line = new BoqLine { Code = "03.01", LotCode = "03", Designation = "Poteaux", Unit = BoqUnit.CubicMeter, NetQuantity = 4m, Quantity = 4m, UnitPrice = 100m, Amount = 400m };
            for (int i = 1; i <= 4; i++)
                line.Contributions.Add(new LineContribution(new ElementQuantity { ElementId = i, Kind = QuantityKinds.ConcreteVolume, Level = "RDC", Value = 1, Unit = BoqUnit.CubicMeter }, "R"));
            lot.Lines.Add(line);
            lot.Total = 400m;
            boq.Lots.Add(lot);
            var plan = new WorkPlan { StartDate = new DateTime(2027, 1, 4), WorkingDaysPerWeek = 5, TotalDays = 10, FinishDate = new DateTime(2027, 1, 15) };
            var t = new PlanTask { Id = "03@RDC", Lot = "03", LotDesignation = "Superstructure", Level = "RDC", Name = "RDC · Superstructure", StartDay = 0, DurationDays = 10, Amount = 400m,
                                   Start = new DateTime(2027, 1, 4), Finish = new DateTime(2027, 1, 15) };
            for (int i = 1; i <= 4; i++) t.Elements.Add(new ElementRef(i));
            plan.Tasks.Add(t);
            plan.Levels.Add("RDC");
            return (plan, boq);
        }

        [Fact]
        public void Valeur_acquise_et_planifiee_a_mi_parcours()
        {
            var (plan, boq) = Sample();
            var data = new SiteProgressData();
            data.Mark(new[] { new ElementRef(1) }, ElementProgressState.Done, new DateTime(2027, 1, 6));
            data.Mark(new[] { new ElementRef(2) }, ElementProgressState.InProgress, new DateTime(2027, 1, 8));
            var r = SiteTracking.Build(plan, boq, data, new DateTime(2027, 1, 8)); // 5 jours ouvres sur 10
            Assert.Equal(400m, r.Project.Budget);
            Assert.Equal(200m, r.Project.Planned);
            Assert.Equal(150m, r.Project.Earned); // 100 realise + 50 % de 100
            Assert.Equal(0.75, r.Project.Spi.Value, 3);
            Assert.Equal(TrackingState.Done, r.States[new ElementRef(1)]);
            Assert.Equal(TrackingState.InProgress, r.States[new ElementRef(2)]);
            Assert.Equal(TrackingState.Late, r.States[new ElementRef(3)]);
            Assert.Equal(37.5, r.TaskActualPercent["03@RDC"], 1);
        }

        [Fact]
        public void Releve_posterieur_a_la_date_d_etat_non_compte_et_effacement()
        {
            var (plan, boq) = Sample();
            var data = new SiteProgressData();
            data.Mark(new[] { new ElementRef(1) }, ElementProgressState.Done, new DateTime(2027, 1, 12));
            var r = SiteTracking.Build(plan, boq, data, new DateTime(2027, 1, 5));
            Assert.Equal(0m, r.Project.Earned);
            Assert.Equal(1, data.Mark(new[] { new ElementRef(1) }, ElementProgressState.NotStarted, DateTime.Today));
            Assert.Empty(data.Elements);
        }

        [Fact]
        public void Realise_avant_le_planning_et_depenses_reelles()
        {
            var (plan, boq) = Sample();
            plan.Tasks[0].StartDay = 5;
            var data = new SiteProgressData();
            data.Mark(plan.Tasks[0].Elements, ElementProgressState.Done, new DateTime(2027, 1, 4));
            data.ActualCosts["03"] = 500m;
            var r = SiteTracking.Build(plan, boq, data, new DateTime(2027, 1, 4));
            Assert.Equal(TrackingState.DoneAhead, r.States[new ElementRef(1)]);
            Assert.Equal(-100m, r.Lots[0].CostVariance);
            Assert.Equal(0.8, r.Project.Cpi.Value, 3);
            Assert.Equal(500m, r.EstimateAtCompletion.Value);
        }
    
        [Fact]
        public void Suivi_par_tache_le_pourcentage_saisi_fait_foi()
        {
            var (plan, boq) = Sample();
            plan.Tasks[0].ActualPercent = 30; // saisi par l'utilisateur
            var r = SiteTracking.Build(plan, boq, new SiteProgressData(), new DateTime(2027, 1, 8)); // prevu 50 %
            Assert.Equal(120m, r.Project.Earned);
            Assert.Equal(TrackingState.Late, r.TaskStates["03@RDC"]);
            Assert.All(plan.Tasks[0].Elements, e => Assert.Equal(TrackingState.Late, r.States[e]));
            plan.Tasks[0].ActualPercent = 100;
            r = SiteTracking.Build(plan, boq, new SiteProgressData(), new DateTime(2027, 1, 8));
            Assert.Equal(TrackingState.Done, r.TaskStates["03@RDC"]);
        }

        [Theory]
        [InlineData(100, 50, true, false, TrackingState.Done)]
        [InlineData(100, 0, false, false, TrackingState.DoneAhead)]
        [InlineData(40, 50, true, false, TrackingState.Late)]
        [InlineData(48, 50, true, false, TrackingState.InProgress)]
        [InlineData(0, 0, false, false, TrackingState.Upcoming)]
        [InlineData(0, 30, true, false, TrackingState.Late)]
        [InlineData(80, 100, true, true, TrackingState.NotDone)]
        public void Etat_d_une_tache(double actual, double planned, bool started, bool ended, TrackingState expected)
        {
            Assert.Equal(expected, TrackingReport.StateOf(actual, planned, started, ended));
        }

        [Fact]
        public void PDF_et_Excel_du_suivi_de_chantier()
        {
            var ctx = ExportTests.Context();
            ctx.Boq = WorkPlanTests.RealisticBoq();
            ctx.LevelOrder = WorkPlanTests.LevelsPublic;
            ctx.Schedule = new ProjectSchedule { StartDate = new DateTime(2027, 1, 4) };
            WorkPlan plan = ctx.WorkPlan;
            var data = new SiteProgressData { StatusDate = plan.StartDate.AddDays(60) };
            var first = plan.Tasks.OrderBy(t => t.StartDay).Take(3).SelectMany(t => t.Elements).ToList();
            data.Mark(first, ElementProgressState.Done, plan.StartDate.AddDays(30));
            data.ActualCosts["01"] = 1000m;
            ctx.SiteProgress = data;
            Assert.True(ctx.HasTracking);
            Assert.NotNull(ctx.Tracking);
            byte[] pdf = DanCI.BOQ.Export.Pdf.BoqPdfWriter.Generate(ctx);
            Assert.True(pdf.Length > 1000);
            string xlsx = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "danci_suivi_" + Guid.NewGuid().ToString("N") + ".xlsx");
            DanCI.BOQ.Export.Excel.BoqWorkbookWriter.Write(ctx, xlsx);
            using (var wb = new ClosedXML.Excel.XLWorkbook(xlsx))
            {
                var ws = wb.Worksheet(DanCI.BOQ.Export.Excel.BoqWorkbookWriter.TrackingSheetName);
                string all = string.Join("|", ws.CellsUsed().Select(c => c.GetString()));
                Assert.Contains("PAR NIVEAU", all);
                Assert.Contains("Valeur acquise (EV)", all);
            }
            string keep = Environment.GetEnvironmentVariable("DANCI_KEEP_SUIVI");
            if (!string.IsNullOrEmpty(keep)) { System.IO.File.WriteAllBytes(keep + ".pdf", pdf); System.IO.File.Copy(xlsx, keep + ".xlsx", true); }
            System.IO.File.Delete(xlsx);
        }
    }
}

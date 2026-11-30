using System;
using System.Linq;
using DanCI.BOQ.Core.Model;
using DanCI.BOQ.Core.Planning;
using Xunit;

namespace DanCI.BOQ.Tests
{
    /// <summary>Situations de travaux : cumul par article depuis le suivi, decompte, situations successives.</summary>
    public class WorkSituationsTests
    {
        private static (WorkPlan plan, BoqResult boq) Sample()
        {
            var boq = new BoqResult { WorksTotal = 1000m, TotalExcludingVat = 1100m, VatPercent = 16m };
            var lot = new BoqLotResult { Code = "03", Designation = "Superstructure", Trade = Trades.Structure };
            var line = new BoqLine { Code = "03.01", LotCode = "03", Designation = "Poteaux", Unit = BoqUnit.CubicMeter, NetQuantity = 10m, Quantity = 10m, UnitPrice = 100m, Amount = 1000m };
            for (int i = 1; i <= 10; i++)
                line.Contributions.Add(new LineContribution(new ElementQuantity { ElementId = i, Kind = QuantityKinds.ConcreteVolume, Level = i <= 5 ? "RDC" : "R+1", Value = 1, Unit = BoqUnit.CubicMeter }, "R"));
            lot.Lines.Add(line);
            lot.Total = 1000m;
            boq.Lots.Add(lot);
            var plan = new WorkPlan { StartDate = new DateTime(2027, 1, 4) };
            plan.Tasks.Add(new PlanTask { Id = "03@RDC", Lot = "03", Level = "RDC", Amount = 500m });
            plan.Tasks.Add(new PlanTask { Id = "03@R+1", Lot = "03", Level = "R+1", Amount = 500m });
            return (plan, boq);
        }

        [Fact]
        public void Cumul_par_article_depuis_le_pourcentage_des_taches()
        {
            var (plan, boq) = Sample();
            plan.Tasks[0].ActualPercent = 100;
            plan.Tasks[1].ActualPercent = 20;
            SituationReport r = WorkSituations.Build(boq, plan, new SituationData(), new DateTime(2027, 2, 28));
            SituationLine l = r.Lines.Single();
            Assert.Equal(60m, l.CumulativePercent);          // (500 × 100 % + 500 × 20 %) / 1000
            Assert.Equal(600m, l.CumulativeAmount);
            Assert.Equal(6m, l.CumulativeQuantity);
            Assert.Equal(1, r.Number);
            Assert.Equal(660m, r.CumulativeHT);              // majorations 1100 / 1000
            Assert.Equal(33m, r.Retention);                  // 5 %
            Assert.Equal(627m, r.NetHT);
            Assert.Equal(100.32m, r.Vat);
            Assert.Equal(727.32m, r.DueTTC);
        }

        [Fact]
        public void Deuxieme_situation_deduit_la_premiere_et_applique_avance_revision_penalites()
        {
            var (plan, boq) = Sample();
            var data = new SituationData { Settings = new SituationSettings { RetentionPercent = 5m, AdvancePercent = 10m, AdvanceRepayStart = 0m, AdvanceRepayEnd = 80m } };
            plan.Tasks[0].ActualPercent = 40;
            plan.Tasks[1].ActualPercent = 0;
            SituationReport s1 = WorkSituations.Build(boq, plan, data, new DateTime(2027, 1, 31));
            Assert.Equal(220m, s1.CumulativeHT);              // 20 % de 1100
            Assert.Equal(110m, s1.Advance);
            Assert.Equal(27.5m, s1.AdvanceRepaid);            // 20 / 80 × 110
            data.History.Add(s1.ToRecord());

            plan.Tasks[0].ActualPercent = 100;
            plan.Tasks[1].ActualPercent = 60;
            data.RevisionCoefficient = 1.02m;
            data.Penalties = 10m;
            SituationReport s2 = WorkSituations.Build(boq, plan, data, new DateTime(2027, 2, 28));
            Assert.Equal(2, s2.Number);
            Assert.Equal(880m, s2.CumulativeHT);              // 80 %
            Assert.Equal(660m, s2.PeriodHT);
            Assert.Equal(13.2m, s2.RevisionPeriod);           // 660 × 2 %
            Assert.Equal(110m, s2.AdvanceRepaid);             // 80 % : avance entierement remboursee
            Assert.Equal(200m, s2.Lines.Single().PreviousAmount);
            Assert.Equal(600m, s2.Lines.Single().PeriodAmount);
            Assert.Equal(s1.NetTTC, s2.PreviousNetTTC);
            Assert.Equal(s2.NetTTC - s1.NetTTC, s2.DueTTC);
        }

        [Fact]
        public void Correction_manuelle_d_un_article()
        {
            var (plan, boq) = Sample();
            plan.Tasks[0].ActualPercent = 100;
            var data = new SituationData();
            data.Overrides["03.01"] = 75m;
            SituationLine l = WorkSituations.Build(boq, plan, data, DateTime.Today).Lines.Single();
            Assert.True(l.IsOverridden);
            Assert.Equal(50m, l.PlannedFromTracking);
            Assert.Equal(750m, l.CumulativeAmount);
        }

        [Fact]
        public void Enregistrer_puis_rouvrir_la_meme_situation()
        {
            var (plan, boq) = Sample();
            plan.Tasks[0].ActualPercent = 100;
            var data = new SituationData { Penalties = 5m };
            data.Overrides["03.01"] = 70m;
            var date = new DateTime(2027, 1, 31);
            SituationReport s1 = WorkSituations.Build(boq, plan, data, date);
            Assert.True(WorkSituations.Save(data, s1));
            Assert.Empty(data.Overrides);
            // Meme date : la situation n° 1 est rouverte avec ses saisies, pas une n° 2 vide.
            SituationReport again = WorkSituations.Build(boq, plan, data, date);
            Assert.Equal(1, again.Number);
            Assert.True(again.IsSaved);
            Assert.Equal(700m, again.Lines.Single().CumulativeAmount);
            Assert.Equal(s1.DueTTC, again.DueTTC);
            // Mois suivant : n° 2, la n° 1 est deduite.
            SituationReport next = WorkSituations.Build(boq, plan, data, date.AddMonths(1));
            Assert.Equal(2, next.Number);
            Assert.Equal(700m, next.Lines.Single().PreviousAmount);
            // Revenir avant la n° 2 enregistree est refuse.
            Assert.True(WorkSituations.Save(data, next));
            Assert.False(WorkSituations.Save(data, WorkSituations.Build(boq, plan, data, date.AddDays(3))));
        }

        [Fact]
        public void Remboursement_de_l_avance_lineaire()
        {
            var s = new SituationSettings { AdvanceRepayStart = 20m, AdvanceRepayEnd = 80m };
            Assert.Equal(0m, WorkSituations.RepayShare(10m, s));
            Assert.Equal(0.5m, WorkSituations.RepayShare(50m, s));
            Assert.Equal(1m, WorkSituations.RepayShare(95m, s));
        }

        [Fact]
        public void PDF_et_Excel_de_la_situation_avec_formules()
        {
            var ctx = ExportTests.Context();
            ctx.Boq = WorkPlanTests.RealisticBoq();
            ctx.LevelOrder = WorkPlanTests.LevelsPublic;
            ctx.Schedule = new ProjectSchedule { StartDate = new DateTime(2027, 1, 4) };
            WorkPlan plan = ctx.WorkPlan;
            foreach (PlanTask t in plan.Tasks.OrderBy(t => t.StartDay).Take(4)) t.ActualPercent = 100;
            plan.Tasks.OrderBy(t => t.StartDay).Skip(4).First().ActualPercent = 40;
            ctx.SiteProgress = new SiteProgressData { StatusDate = new DateTime(2027, 3, 31) };
            ctx.Situations = new SituationData { Settings = new SituationSettings { AdvancePercent = 10m }, RevisionCoefficient = 1.01m, Penalties = 50m };
            Assert.True(ctx.HasSituation);
            SituationReport r = ctx.Situation;
            Assert.True(r.CumulativeHT > 0m);
            byte[] pdf = DanCI.BOQ.Export.Pdf.BoqPdfWriter.Generate(ctx);
            Assert.True(pdf.Length > 1000);
            string xlsx = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "danci_situation_" + Guid.NewGuid().ToString("N") + ".xlsx");
            try
            {
                DanCI.BOQ.Export.Excel.BoqWorkbookWriter.Write(ctx, xlsx);
                using (var wb = new ClosedXML.Excel.XLWorkbook(xlsx))
                {
                    var ws = wb.Worksheet(DanCI.BOQ.Export.Excel.BoqWorkbookWriter.SituationSheetName);
                    var due = ws.CellsUsed().First(c => c.GetString().StartsWith("MONTANT À PAYER TTC"));
                    double excel = ws.Cell(due.Address.RowNumber, 11).GetDouble();
                    Assert.Equal((double)r.DueTTC, excel, 1);   // les formules Excel retrouvent le decompte de DanCI
                }
            }
            finally
            {
                System.IO.File.Delete(xlsx);
            }
        }

        [Fact]
        public void Fichier_projet_conserve_les_situations()
        {
            var (plan, boq) = Sample();
            plan.Tasks[0].ActualPercent = 50;
            var data = new SituationData();
            data.History.Add(WorkSituations.Build(boq, plan, data, new DateTime(2027, 1, 31)).ToRecord());
            var pf = new ProjectFile { Situations = data };
            string json = System.Text.Json.JsonSerializer.Serialize(pf);
            var back = System.Text.Json.JsonSerializer.Deserialize<ProjectFile>(json);
            Assert.Single(back.Situations.History);
            Assert.Equal(250m, back.Situations.History[0].Lines["03.01"]);
        }
    }
}

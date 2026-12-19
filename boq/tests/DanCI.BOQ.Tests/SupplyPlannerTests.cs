using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using DanCI.BOQ.Core.Model;
using DanCI.BOQ.Core.Planning;
using Xunit;

namespace DanCI.BOQ.Tests
{
    /// <summary>Approvisionnements (0.135.0).</summary>
    public class SupplyPlannerTests
    {
        private static WorkPlan Plan()
        {
            var p = new WorkPlan { StartDate = new DateTime(2027, 3, 1) };
            var t1 = new PlanTask { Id = "03|RDC", Lot = "03", Level = "RDC", Name = "RDC · Gros œuvre", Start = new DateTime(2027, 3, 15), Finish = new DateTime(2027, 4, 2) };
            t1.Needs.Add(new PlanNeed { Code = "03.01", Designation = "Béton poteaux", Unit = BoqUnit.CubicMeter, Quantity = 10m });
            t1.Needs.Add(new PlanNeed { Code = "03.02", Designation = "Agglos", Unit = BoqUnit.SquareMeter, Quantity = 200m });
            t1.SubTasks.Add(new PlanSubTask { Code = "03.02", Start = new DateTime(2027, 3, 25) });
            var t2 = new PlanTask { Id = "03|R+1", Lot = "03", Level = "R+1", Name = "R+1 · Gros œuvre", Start = new DateTime(2027, 4, 12), Finish = new DateTime(2027, 4, 30) };
            t2.Needs.Add(new PlanNeed { Code = "03.01", Designation = "Béton poteaux", Unit = BoqUnit.CubicMeter, Quantity = 8m });
            t2.Needs.Add(new PlanNeed { Code = "03.09", Designation = "Vide", Unit = BoqUnit.Each, Quantity = 0m });
            p.Tasks.Add(t1);
            p.Tasks.Add(t2);
            return p;
        }

        [Fact]
        public void Sans_delai_ni_perte_rien_n_est_suppose()
        {
            SupplyPlan r = SupplyPlanner.Build(Plan(), new SupplyBook(), new DateTime(2027, 1, 1));
            Assert.Equal(3, r.Lines.Count);                                   // quantite nulle ignoree
            Assert.All(r.Lines, l => Assert.Null(l.OrderBy));
            Assert.All(r.Lines, l => Assert.Equal(SupplyStatus.NoLeadTime, l.Status));
            Assert.All(r.Lines, l => Assert.Equal(l.Quantity, l.OrderQuantity));
            SupplyArticle beton = r.Articles.Single(a => a.Code == "03.01");
            Assert.Equal(18m, beton.Quantity);
            Assert.Equal(2, beton.Deliveries);
        }

        [Fact]
        public void Date_de_commande_et_pertes()
        {
            var b = new SupplyBook { SafetyDays = 2 };
            b.ItemOrNew("03.02").LeadDays = 10;
            b.ItemOrNew("03.02").WastePercent = 5m;
            SupplyPlan r = SupplyPlanner.Build(Plan(), b, new DateTime(2027, 1, 1));
            SupplyLine agglos = r.Lines.Single(l => l.Code == "03.02");
            Assert.Equal(new DateTime(2027, 3, 25), agglos.WorkStart);        // debut de la sous-tache
            Assert.Equal(new DateTime(2027, 3, 23), agglos.NeedDate);
            Assert.Equal(new DateTime(2027, 3, 13), agglos.OrderBy);
            Assert.Equal(210m, agglos.OrderQuantity);
            Assert.Equal(SupplyStatus.ToOrder, agglos.Status);
            Assert.Equal(new DateTime(2027, 3, 15), r.Lines.First(l => l.Code == "03.01").WorkStart);   // tache
        }

        [Fact]
        public void Statuts_retard_commande_livraison()
        {
            var b = new SupplyBook();
            b.ItemOrNew("03.01").LeadDays = 20;     // RDC : commande au plus tard le 23/02
            SupplyLine L(SupplyBook book, DateTime today) => SupplyPlanner.Build(Plan(), book, today).Lines.Single(l => l.Key == "03|RDC|03.01");
            Assert.Equal(SupplyStatus.OrderSoon, L(b, new DateTime(2027, 2, 18)).Status);
            Assert.Equal(SupplyStatus.Late, L(b, new DateTime(2027, 2, 24)).Status);
            b.OrderOrNew("03|RDC|03.01").OrderedOn = new DateTime(2027, 2, 24);
            Assert.Equal(SupplyStatus.Ordered, L(b, new DateTime(2027, 3, 1)).Status);
            Assert.Equal(SupplyStatus.DeliveryLate, L(b, new DateTime(2027, 3, 16)).Status);
            b.Order("03|RDC|03.01").DeliveredOn = new DateTime(2027, 3, 14);
            Assert.Equal(SupplyStatus.Delivered, L(b, new DateTime(2027, 3, 16)).Status);
        }

        [Fact]
        public void Sans_planning_une_note()
        {
            SupplyPlan r = SupplyPlanner.Build(null, null, DateTime.Today);
            Assert.Empty(r.Lines);
            Assert.NotEmpty(r.Notes);
        }

        [Fact]
        public void Enregistrer_et_relire_le_carnet()
        {
            string dir = Path.Combine(Path.GetTempPath(), "danci-ap-" + Guid.NewGuid().ToString("N"));
            try
            {
                string path = SupplyBookStore.PathFor(Path.Combine(dir, "Immeuble" + ProjectFile.Extension));
                Assert.EndsWith("Immeuble_DanCI_approvisionnements.json", path);
                var b = new SupplyBook { SafetyDays = 3 };
                b.ItemOrNew("03.01").Supplier = "Cimaf";
                b.OrderOrNew("03|RDC|03.01").OrderedOn = new DateTime(2027, 2, 20);
                SupplyBookStore.Save(path, b);
                SupplyBookStore.Save(path, b);
                var issues = new List<BoqIssue>();
                SupplyBook back = SupplyBookStore.Load(path, issues);
                Assert.Empty(issues);
                Assert.Equal(3, back.SafetyDays);
                Assert.Equal("Cimaf", back.Item("03.01").Supplier);
                Assert.Equal(new DateTime(2027, 2, 20), back.Order("03|RDC|03.01").OrderedOn);
                File.WriteAllText(path, "{ pas du json");
                Assert.Null(SupplyBookStore.Load(path, issues));
            }
            finally
            {
                if (Directory.Exists(dir)) Directory.Delete(dir, true);
            }
        }
        [Fact]
        public void Classeur_excel_des_commandes()
        {
            string dir = Path.Combine(Path.GetTempPath(), "danci-apx-" + Guid.NewGuid().ToString("N"));
            try
            {
                var b = new SupplyBook();
                b.ItemOrNew("03.02").WastePercent = 5m;
                SupplyPlan plan = SupplyPlanner.Build(Plan(), b, new DateTime(2027, 1, 1));
                string path = DanCI.BOQ.Export.Planning.SupplyWorkbook.Write(dir, new SupplyExportRequest
                {
                    ProjectFilePath = Path.Combine(dir, "Immeuble" + ProjectFile.Extension), ProjectTitle = "Immeuble", Today = new DateTime(2027, 1, 1), Plan = plan
                });
                Assert.EndsWith("Immeuble_Approvisionnements.xlsx", path);
                using (var wb = new ClosedXML.Excel.XLWorkbook(path))
                {
                    var ws = wb.Worksheet("Commandes");
                    int row = Enumerable.Range(5, 3).Single(r => ws.Cell(r, 3).GetString() == "03.02");
                    Assert.Equal(210d, ws.Cell(row, 10).GetDouble(), 3);
                    Assert.Equal(2, wb.Worksheets.Count);
                }
            }
            finally
            {
                if (Directory.Exists(dir)) Directory.Delete(dir, true);
            }
        }
        [Fact]
        public void Planning_reel_toutes_les_quantites_du_devis()
        {
            var c = DanCI.BOQ.Core.Configuration.ConfigurationLoader.LoadDirectory(TestData.ConfigDirectory()).Configuration;
            var boq = WorkPlanTests.RealisticBoqPublic();
            WorkPlan plan = WorkPlanner.Build(boq, WorkPlanTests.LevelsPublic, "RDC", c.Planning, new DateTime(2027, 1, 4));
            SupplyPlan r = SupplyPlanner.Build(plan, new SupplyBook(), new DateTime(2027, 1, 1));
            Assert.NotEmpty(r.Lines);
            Assert.All(r.Lines, l => Assert.True(l.WorkStart >= plan.StartDate));
            foreach (var g in boq.AllLines.Where(l => l.Quantity > 0m).GroupBy(l => l.Code))
            {
                SupplyArticle a = r.Articles.SingleOrDefault(x => x.Code == g.Key);
                if (a != null) Assert.Equal(g.Sum(l => l.Quantity), a.Quantity);
            }
        }
    }
}

using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using DanCI.BOQ.Core.Contract;
using DanCI.BOQ.Core.Model;
using DanCI.BOQ.Core.Planning;
using Xunit;

namespace DanCI.BOQ.Tests
{
    /// <summary>Tresorerie previsionnelle (0.134.0).</summary>
    public class CashflowForecastTests
    {
        private static List<CashMonth> Plan(params decimal[] amounts) =>
            amounts.Select((a, i) => new CashMonth { Month = new DateTime(2027, 1 + i, 1), Amount = a }).ToList();

        private static readonly SituationSettings NoClause = new SituationSettings { RetentionPercent = 0m, AdvancePercent = 0m };

        [Fact]
        public void Sans_planning_rien_n_est_calcule()
        {
            CashflowForecastResult r = CashflowForecast.Build(new List<CashMonth>(), 1000m, 1000m, "XAF", null, null);
            Assert.Empty(r.Months);
            Assert.NotEmpty(r.Notes);
        }

        [Fact]
        public void Sans_cout_de_revient_pas_de_depenses_inventees()
        {
            CashflowForecastResult r = CashflowForecast.Build(Plan(400m, 600m), 1000m, 1000m, "XAF", NoClause, new CashflowSettings());
            Assert.False(r.HasExpenses);
            Assert.All(r.Months, m => Assert.Null(m.Spent));
            Assert.Null(r.Lowest);
            Assert.Equal(1000m, r.TotalReceived);
        }

        [Fact]
        public void Majorations_retenue_et_restitution()
        {
            var clauses = new SituationSettings { RetentionPercent = 5m, AdvancePercent = 0m };
            var s = new CashflowSettings { RetentionReleaseMonths = 2 };
            // devis : travaux 1000, total HT 1200 (majorations)
            CashflowForecastResult r = CashflowForecast.Build(Plan(500m, 500m), 1000m, 1200m, "XAF", clauses, s);
            Assert.Equal(1200m, r.MarketHT);
            Assert.Equal(600m, r.Months[0].PlannedWorks);
            Assert.Equal(570m, r.Months[0].Billed);           // 600 - 5 %
            Assert.Equal(60m, r.RetentionTotal);
            CashflowMonth release = r.Months.Single(m => m.RetentionReleased > 0m);
            Assert.Equal(new DateTime(2027, 4, 1), release.Month); // fin fevrier + 2 mois
            Assert.Equal(1200m, r.TotalReceived);
        }

        [Fact]
        public void Avance_encaissee_puis_remboursee()
        {
            var clauses = new SituationSettings { RetentionPercent = 0m, AdvancePercent = 10m, AdvanceRepayStart = 0m, AdvanceRepayEnd = 100m };
            CashflowForecastResult r = CashflowForecast.Build(Plan(500m, 500m), 1000m, 1000m, "XAF", clauses, new CashflowSettings());
            Assert.Equal(100m, r.Advance);
            Assert.Equal(100m, r.Months[0].AdvanceReceived);
            Assert.Equal(1000m, r.TotalReceived);                     // avance remboursee en totalite
            Assert.Equal(1000m - 100m, r.Months.Sum(m => m.Billed));
        }

        [Fact]
        public void Delais_et_besoin_de_tresorerie()
        {
            var s = new CashflowSettings { ClientDelayDays = 60, CostPercent = 80m, SupplierDelayDays = 0, StartingCash = 0m };
            CashflowForecastResult r = CashflowForecast.Build(Plan(1000m, 1000m), 2000m, 2000m, "XAF", NoClause, s);
            Assert.True(r.HasExpenses);
            Assert.Equal(0m, r.Months[0].Received);                   // payee 60 jours plus tard
            Assert.Equal(-800m, r.Months[0].Cash);
            Assert.Equal(-1600m, r.Lowest.Cash);
            Assert.Equal(new DateTime(2027, 2, 1), r.Lowest.Month);
            Assert.Equal(400m, r.FinalCash);                          // 2000 - 1600
        }

        [Fact]
        public void Avenants_valides_augmentent_le_marche()
        {
            CashflowForecastResult r = CashflowForecast.Build(Plan(500m, 500m), 1000m, 1100m, "XAF", NoClause, new CashflowSettings(), 100m);
            Assert.Equal(1210m, r.MarketHT);
            Assert.Equal(1210m, r.Months.Sum(m => m.PlannedWorks));
        }

        [Fact]
        public void Enregistrer_et_relire_les_hypotheses()
        {
            string dir = Path.Combine(Path.GetTempPath(), "danci-tr-" + Guid.NewGuid().ToString("N"));
            try
            {
                string path = CashflowSettingsStore.PathFor(Path.Combine(dir, "Immeuble" + ProjectFile.Extension));
                Assert.EndsWith("Immeuble_DanCI_tresorerie.json", path);
                var s = new CashflowSettings { ClientDelayDays = 45, CostPercent = 82.5m, RetentionReleaseMonths = 12 };
                CashflowSettingsStore.Save(path, s);
                CashflowSettingsStore.Save(path, s);
                var issues = new List<BoqIssue>();
                CashflowSettings back = CashflowSettingsStore.Load(path, issues);
                Assert.Empty(issues);
                Assert.Equal(45, back.ClientDelayDays);
                Assert.Equal(82.5m, back.CostPercent);
                Assert.Null(CashflowSettingsStore.Load(Path.Combine(dir, "absent.json"), issues).CostPercent);
            }
            finally
            {
                if (Directory.Exists(dir)) Directory.Delete(dir, true);
            }
        }
        [Fact]
        public void Classeur_excel_avec_formules()
        {
            string dir = Path.Combine(Path.GetTempPath(), "danci-trx-" + Guid.NewGuid().ToString("N"));
            try
            {
                var s = new CashflowSettings { CostPercent = 80m, StartingCash = 100m };
                CashflowForecastResult f = CashflowForecast.Build(Plan(1000m, 1000m), 2000m, 2000m, "XAF", NoClause, s);
                string path = DanCI.BOQ.Export.Contract.CashflowWorkbook.Write(dir, new CashflowExportRequest
                {
                    ProjectFilePath = Path.Combine(dir, "Immeuble" + ProjectFile.Extension), ProjectTitle = "Immeuble", Settings = s, Forecast = f
                });
                Assert.EndsWith("Immeuble_Tresorerie.xlsx", path);
                using (var wb = new ClosedXML.Excel.XLWorkbook(path))
                {
                    var ws = wb.Worksheet(1);
                    var cells = ws.CellsUsed(c => c.HasFormula).ToList();
                    Assert.NotEmpty(cells);
                    var lastCash = ws.Column(9).CellsUsed().Where(c => c.HasFormula && c.FormulaA1.StartsWith("I")).Last();
                    Assert.Equal((double)f.FinalCash.Value, lastCash.GetDouble(), 2);
                }
            }
            finally
            {
                if (Directory.Exists(dir)) Directory.Delete(dir, true);
            }
        }
    }
}

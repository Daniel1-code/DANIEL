using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using ClosedXML.Excel;
using DanCI.BOQ.Core.Contract;
using DanCI.BOQ.Core.Model;
using DanCI.BOQ.Export.Contract;
using Xunit;

namespace DanCI.BOQ.Tests
{
    /// <summary>Sous-traitants (0.138.0).</summary>
    public class SubcontractTests
    {
        private static SubcontractRegister Sample(out Subcontract a)
        {
            var reg = new SubcontractRegister();
            a = SubcontractBook.Create(reg, " Plomberie Sahel ");
            a.Trade = "Plomberie"; a.ContractAmount = 90_000m; a.AmendmentsAmount = 10_000m; a.RetentionPercent = 5m; a.AdvanceAmount = 10_000m;
            a.PaymentDelayDays = 30; a.Status = SubcontractStatus.Active; a.ApprovedOn = new DateTime(2027, 1, 5); a.InsuranceUntil = new DateTime(2027, 12, 31);
            a.Lots.Add("05");
            SubcontractBook.Create(reg, null);
            return reg;
        }

        [Fact]
        public void Decomptes_retenue_avance_et_net()
        {
            SubcontractRegister reg = Sample(out Subcontract a);
            Assert.Equal("Plomberie Sahel", a.Company);
            Assert.Equal(new[] { 1, 2 }, reg.Contracts.Select(c => c.Number));
            Assert.Equal(100_000m, a.UpdatedAmount);

            Assert.Null(SubcontractBook.AddStatement(a, new DateTime(2027, 2, 28), 40_000m, out SubcontractStatement s1));
            Assert.Equal(2_000m, s1.CumulativeRetention);        // 5 % de 40 000
            Assert.Equal(4_000m, s1.CumulativeAdvanceRepaid);    // 40 % de l'avance
            Assert.Equal(34_000m, s1.NetDue);

            Assert.Null(SubcontractBook.AddStatement(a, new DateTime(2027, 3, 31), 100_000m, out SubcontractStatement s2));
            Assert.Equal(2, s2.Number);
            Assert.Equal(5_000m, s2.CumulativeRetention);
            Assert.Equal(10_000m, s2.CumulativeAdvanceRepaid);
            Assert.Equal(85_000m - 34_000m, s2.NetDue);
            Assert.Equal(1m, a.ExecutedShare);
            Assert.Equal(5_000m, a.RetentionHeld);
            // avance + decomptes = travaux - retenue
            Assert.Equal(95_000m, a.TotalDue);

            Assert.NotNull(SubcontractBook.AddStatement(a, new DateTime(2027, 3, 1), 100_000m, out _));    // date anterieure
            Assert.NotNull(SubcontractBook.AddStatement(a, new DateTime(2027, 4, 30), 99_000m, out _));    // cumul en baisse
            Assert.NotNull(SubcontractBook.AddStatement(a, new DateTime(2027, 4, 30), 100_001m, out _));   // depasse le contrat
            Assert.NotNull(SubcontractBook.AddStatement(reg.Contracts[1], DateTime.Today, 10m, out _));     // sans montant
        }

        [Fact]
        public void Paiement_suppression_et_alertes()
        {
            SubcontractRegister reg = Sample(out Subcontract a);
            SubcontractBook.AddStatement(a, new DateTime(2027, 2, 28), 40_000m, out SubcontractStatement s1);
            SubcontractBook.AddStatement(a, new DateTime(2027, 3, 31), 60_000m, out SubcontractStatement s2);
            var today = new DateTime(2027, 4, 15);
            Assert.True(a.IsLate(s1, today));                     // echu le 30/03
            Assert.False(a.IsLate(s2, today));
            Assert.Contains(SubcontractBook.Alerts(a, today), x => x.IsSerious && x.Text.Contains("n° 1"));

            Assert.Null(SubcontractBook.MarkPaid(s1, new DateTime(2027, 4, 2), null));
            Assert.Equal(s1.NetDue, a.TotalPaid);
            Assert.Equal(s2.NetDue, a.Unpaid);
            Assert.Empty(SubcontractBook.Alerts(a, today));

            Assert.Null(SubcontractBook.DeleteLastStatement(a));
            Assert.Single(a.Statements);
            Assert.NotNull(SubcontractBook.DeleteLastStatement(a));     // deja paye
            Assert.NotNull(SubcontractBook.Delete(reg, a));              // a des decomptes
            Assert.Null(SubcontractBook.Delete(reg, reg.Contracts[1]));

            a.InsuranceUntil = new DateTime(2027, 4, 1);
            a.ApprovedOn = null;
            List<SubcontractAlert> al = SubcontractBook.Alerts(a, today);
            Assert.Contains(al, x => x.IsSerious && x.Text.Contains("EXPIRÉE"));
            Assert.Contains(al, x => x.IsSerious && x.Text.Contains("agrément"));
            a.InsuranceUntil = new DateTime(2027, 5, 1);
            Assert.Contains(SubcontractBook.Alerts(a, today), x => !x.IsSerious && x.Text.Contains("expire le"));
            a.Status = SubcontractStatus.Terminated;
            Assert.Empty(SubcontractBook.Alerts(a, today));

            SubcontractSummary sum = SubcontractBook.Summarize(new[] { a, new Subcontract { Company = "X" } }, today);
            Assert.Equal(2, sum.Count);
            Assert.Equal(1, sum.WithoutAmount);
            Assert.Equal(100_000m, sum.Contracted);
        }

        [Fact]
        public void Enregistrer_et_exporter()
        {
            string dir = Path.Combine(Path.GetTempPath(), "danci-st-" + Guid.NewGuid().ToString("N"));
            try
            {
                Directory.CreateDirectory(dir);
                string proj = Path.Combine(dir, "Immeuble" + ProjectFile.Extension);
                string path = SubcontractStore.PathFor(proj);
                Assert.EndsWith("Immeuble_DanCI_soustraitants.json", path);
                SubcontractRegister reg = Sample(out Subcontract a);
                SubcontractBook.AddStatement(a, new DateTime(2027, 2, 28), 40_000m, out _);
                SubcontractStore.Save(path, reg);
                SubcontractStore.Save(path, reg);
                var issues = new List<BoqIssue>();
                SubcontractRegister back = SubcontractStore.Load(path, issues);
                Assert.Empty(issues);
                Assert.Equal(34_000m, back.Contracts[0].Statements.Single().NetDue);
                Assert.Contains("\"Active\"", File.ReadAllText(path));
                Assert.Null(back.Contracts[1].ContractAmount);

                var req = new SubcontractExportRequest { ProjectFilePath = proj, ProjectTitle = "Immeuble", Currency = "FCFA", Today = new DateTime(2027, 4, 15), Register = back };
                var (pdf, xlsx) = SubcontractDocuments.Write(dir, req);
                Assert.EndsWith("Immeuble_Sous-traitants.pdf", pdf);
                Assert.True(new FileInfo(pdf).Length > 1000);
                using (var wb = new XLWorkbook(xlsx))
                {
                    Assert.Equal("Plomberie Sahel", wb.Worksheet("Contrats").Cell(5, 2).GetString());
                    Assert.Equal(34_000d, wb.Worksheet("Décomptes").Cell(4, 8).GetDouble());
                    Assert.Equal("oui", wb.Worksheet("Décomptes").Cell(4, 12).GetString());
                }

                File.WriteAllText(path, "{ pas du json");
                Assert.Null(SubcontractStore.Load(path, issues));
                Assert.NotNull(SubcontractStore.Load(Path.Combine(dir, "absent.json"), issues));
            }
            finally
            {
                if (Directory.Exists(dir)) Directory.Delete(dir, true);
            }
        }
    }
}

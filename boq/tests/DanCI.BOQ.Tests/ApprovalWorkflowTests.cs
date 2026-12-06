using System;
using System.Collections.Generic;
using System.Linq;
using DanCI.BOQ.Core.Model;
using DanCI.BOQ.Core.Validation;
using Xunit;

namespace DanCI.BOQ.Tests
{
    /// <summary>Roles et circuit de validation : visas lies aux empreintes, peremption, roles, quatre yeux, corrections.</summary>
    public class ApprovalWorkflowTests
    {
        private static readonly DateTime Now = new DateTime(2027, 2, 1, 10, 0, 0);

        private static string Do(ApprovalData d, ApprovalStep s, string user, string fp = "M1", string ph = "P1", bool reject = false, string comment = null) =>
            ApprovalWorkflow.Record(d, s, user, reject, comment, fp, ph, 1000m, 1160m, "A", Now);

        [Fact]
        public void Circuit_libre_dans_l_ordre_puis_valide()
        {
            var d = new ApprovalData();
            Assert.Null(ApprovalWorkflow.Evaluate(d, "M1", "P1").ExportNotice);         // circuit non utilise : rien sur les exports
            Assert.Contains("doit d'abord", Do(d, ApprovalStep.Prices, "eco"));         // ordre impose
            Assert.Null(Do(d, ApprovalStep.Takeoff, "metreur"));
            Assert.Null(Do(d, ApprovalStep.Prices, "eco"));
            Assert.Contains("non validé", ApprovalWorkflow.Evaluate(d, "M1", "P1").ExportNotice);
            Assert.Null(Do(d, ApprovalStep.Approval, "chef"));
            ApprovalState s = ApprovalWorkflow.Evaluate(d, "M1", "P1");
            Assert.True(s.IsApproved);
            Assert.Contains("VALIDÉ par chef", s.ExportNotice);
            Assert.Equal(3, d.Events.Count);
        }

        [Fact]
        public void Visas_perimes_quand_le_metre_ou_les_prix_changent()
        {
            var d = new ApprovalData();
            Do(d, ApprovalStep.Takeoff, "metreur"); Do(d, ApprovalStep.Prices, "eco"); Do(d, ApprovalStep.Approval, "chef");
            ApprovalState prices = ApprovalWorkflow.Evaluate(d, "M1", "P2");
            Assert.Equal(StepStatus.Done, prices.Of(ApprovalStep.Takeoff).Status);
            Assert.Equal(StepStatus.Stale, prices.Of(ApprovalStep.Prices).Status);
            Assert.Equal(StepStatus.Stale, prices.Of(ApprovalStep.Approval).Status);
            Assert.False(prices.IsApproved);
            ApprovalState qty = ApprovalWorkflow.Evaluate(d, "M2", "P1");
            Assert.All(qty.Steps, x => Assert.Equal(StepStatus.Stale, x.Status));
            Assert.Contains("métré a changé", qty.Of(ApprovalStep.Takeoff).Text);
        }

        [Fact]
        public void Roles_de_l_equipe_et_quatre_yeux()
        {
            var d = new ApprovalData { Team = new ProjectTeam
            {
                Preparers = new List<string> { "paul" }, Economists = new List<string> { "awa", "daniel" }, Approvers = new List<string> { "daniel", "chef" }
            } };
            Assert.Contains("n'a pas le rôle", Do(d, ApprovalStep.Takeoff, "awa"));
            Assert.Null(Do(d, ApprovalStep.Takeoff, "DOMAINE\\Paul"));
            Assert.Null(Do(d, ApprovalStep.Prices, "daniel"));
            Assert.Contains("quatre yeux", Do(d, ApprovalStep.Approval, "daniel"));
            Assert.Null(Do(d, ApprovalStep.Approval, "chef"));
            Assert.True(ApprovalWorkflow.Evaluate(d, "M1", "P1").IsApproved);
        }

        [Fact]
        public void Demande_de_correction_avec_commentaire()
        {
            var d = new ApprovalData();
            Do(d, ApprovalStep.Takeoff, "metreur");
            Assert.Contains("commentaire obligatoire", Do(d, ApprovalStep.Takeoff, "chef", reject: true));
            Assert.Null(Do(d, ApprovalStep.Takeoff, "chef", reject: true, comment: "dalle R+1 en double"));
            ApprovalState s = ApprovalWorkflow.Evaluate(d, "M1", "P1");
            Assert.Equal(StepStatus.Rejected, s.Of(ApprovalStep.Takeoff).Status);
            Assert.Contains("dalle R+1", s.Of(ApprovalStep.Takeoff).Text);
            Assert.Contains("doit d'abord", Do(d, ApprovalStep.Prices, "eco"));
            Assert.Null(Do(d, ApprovalStep.Takeoff, "metreur", fp: "M2"));     // corrige puis revise
            Assert.Equal(StepStatus.Done, ApprovalWorkflow.Evaluate(d, "M2", "P1").Of(ApprovalStep.Takeoff).Status);
            Assert.Equal(3, d.Events.Count);                                      // journal conserve
        }

        [Fact]
        public void Empreinte_des_prix_ignore_les_quantites()
        {
            BoqResult a = ExportTests.Context().Boq;
            string h = ApprovalWorkflow.PriceHash(a);
            Assert.Equal(16, h.Length);
            foreach (BoqLine l in a.AllLines) l.Quantity *= 2;
            Assert.Equal(h, ApprovalWorkflow.PriceHash(a));
            a.AllLines.First(l => l.UnitPrice.HasValue).UnitPrice += 1m;
            Assert.NotEqual(h, ApprovalWorkflow.PriceHash(a));
        }

        [Fact]
        public void Fichier_projet_conserve_equipe_et_journal()
        {
            var d = new ApprovalData { Team = new ProjectTeam { Approvers = new List<string> { "chef" } } };
            Do(d, ApprovalStep.Takeoff, "x");
            var back = System.Text.Json.JsonSerializer.Deserialize<ProjectFile>(System.Text.Json.JsonSerializer.Serialize(new ProjectFile { Approval = d }));
            Assert.Equal("chef", back.Approval.Team.Approvers.Single());
            Assert.Equal(ApprovalStep.Takeoff, back.Approval.Events.Single().Step);
        }
    

        [Fact]
        public void Exports_avec_visas_puis_perimes()
        {
            var ctx = ExportTests.Context();
            Assert.Null(ctx.ApprovalState);                                   // circuit non utilise : exports inchanges
            var d = new ApprovalData();
            string fp = ctx.Fingerprint, ph = ApprovalWorkflow.PriceHash(ctx.Boq);
            foreach (var step in new[] { ApprovalStep.Takeoff, ApprovalStep.Prices, ApprovalStep.Approval })
                Assert.Null(ApprovalWorkflow.Record(d, step, "u" + (int)step, false, null, fp, ph, ctx.Boq.TotalExcludingVat, ctx.Boq.TotalIncludingVat, "B", Now));
            ctx.Approval = d;
            Assert.True(ctx.ApprovalState.IsApproved);
            Assert.True(DanCI.BOQ.Export.Pdf.BoqPdfWriter.Generate(ctx).Length > 1000);
            string xlsx = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "danci_visas_" + Guid.NewGuid().ToString("N") + ".xlsx");
            try
            {
                DanCI.BOQ.Export.Excel.BoqWorkbookWriter.Write(ctx, xlsx);
                using (var wb = new ClosedXML.Excel.XLWorkbook(xlsx))
                {
                    var ws = wb.Worksheet(DanCI.BOQ.Export.Excel.BoqWorkbookWriter.ApprovalSheetName);
                    Assert.StartsWith("Devis VALIDÉ par u3", ws.Cell(2, 1).GetString());
                }
            }
            finally
            {
                System.IO.File.Delete(xlsx);
            }
            ctx.Boq.AllLines.First(l => l.UnitPrice.HasValue).UnitPrice += 1m;  // prix modifie apres validation
            Assert.False(ctx.ApprovalState.IsApproved);
            Assert.Contains("non validé", ctx.ApprovalState.ExportNotice);
        }
    }
}

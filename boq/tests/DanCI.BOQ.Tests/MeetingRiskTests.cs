using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using ClosedXML.Excel;
using DanCI.BOQ.Core.Model;
using DanCI.BOQ.Core.Planning;
using DanCI.BOQ.Export.Planning;
using Xunit;

namespace DanCI.BOQ.Tests
{
    /// <summary>Risques et reunions (0.139.0).</summary>
    public class MeetingRiskTests
    {
        private static MeetingRiskRegister Sample()
        {
            var reg = new MeetingRiskRegister();
            RiskItem k = MeetingRiskBook.CreateRisk(reg, new DateTime(2027, 3, 1));
            k.Title = "Retard de livraison des aciers"; k.Probability = 3; k.Impact = 4; k.CostImpact = 1_500_000m; k.DueDate = new DateTime(2027, 3, 10);
            RiskItem k2 = MeetingRiskBook.CreateRisk(reg, new DateTime(2027, 3, 1));
            k2.Title = "Pluies"; k2.Probability = 2; k2.Impact = 2;

            Meeting m1 = MeetingRiskBook.CreateMeeting(reg, new DateTime(2027, 3, 2), copyAttendees: true);
            m1.Attendees.Add(new MeetingAttendee { Name = "A. Kouassi", Company = "MOE", Role = "Maître d'œuvre" });
            m1.Attendees.Add(new MeetingAttendee { Name = "B. Traoré", Company = "Gros œuvre BTP", Present = false });
            MeetingRiskBook.AddAction(reg, "Relancer le fournisseur d'aciers", m1, k, DateTime.Today, out ActionItem a1);
            a1.DueDate = new DateTime(2027, 3, 5); a1.Owner = "B. Traoré";
            MeetingRiskBook.AddAction(reg, "Plan d'installation de chantier", m1, null, DateTime.Today, out ActionItem a2);
            a2.DueDate = new DateTime(2027, 3, 8);
            return reg;
        }

        [Fact]
        public void Notes_risques_et_resume()
        {
            MeetingRiskRegister reg = Sample();
            Assert.Equal(12, reg.Risks[0].Score);
            Assert.Equal("Critique", reg.Risks[0].LevelText);
            Assert.Equal("Moyen", reg.Risks[1].LevelText);
            Assert.Equal("Faible", RiskItem.LevelName(3));
            Assert.Equal("Élevé", RiskItem.LevelName(9));
            reg.Risks[1].Probability = 9;                                   // borne a 4
            Assert.Equal(8, reg.Risks[1].Score);

            MeetingRiskSummary s = MeetingRiskBook.Summarize(reg, new DateTime(2027, 3, 12));
            Assert.Equal(2, s.RisksOpen);
            Assert.Equal(1, s.RisksCritical);
            Assert.Equal(1, s.RisksHigh);
            Assert.Equal(1, s.RisksOverdue);
            Assert.Equal(1_500_000m, s.OpenRiskCost);
            Assert.Equal(1, s.OpenRisksWithoutCost);
            Assert.Equal(2, s.ActionsOverdue);

            Assert.NotNull(MeetingRiskBook.DeleteRisk(reg, reg.Risks[0]));   // action liee
            Assert.Null(MeetingRiskBook.SetRiskStatus(reg.Risks[0], RiskStatus.Closed, new DateTime(2027, 3, 20)));
            Assert.Equal(new DateTime(2027, 3, 20), reg.Risks[0].ClosedOn);
            Assert.Null(MeetingRiskBook.DeleteRisk(reg, reg.Risks[1]));
        }

        [Fact]
        public void Reunions_actions_reprises_et_diffusion()
        {
            MeetingRiskRegister reg = Sample();
            Meeting m1 = reg.Meetings[0];
            ActionItem a1 = reg.Actions[0], a2 = reg.Actions[1];
            Assert.Equal(1, a1.RiskNumber);
            Assert.NotNull(MeetingRiskBook.AddAction(reg, "  ", m1, null, DateTime.Today, out _));

            Assert.NotNull(MeetingRiskBook.ValidateMeeting(m1, " ", DateTime.Today));
            Assert.Null(MeetingRiskBook.ValidateMeeting(m1, "A. Kouassi", new DateTime(2027, 3, 3)));
            Assert.NotNull(MeetingRiskBook.AddAction(reg, "Trop tard", m1, null, DateTime.Today, out _));
            Assert.NotNull(MeetingRiskBook.DeleteMeeting(reg, m1));
            Assert.NotNull(MeetingRiskBook.DeleteAction(reg, a1));

            Meeting m2 = MeetingRiskBook.CreateMeeting(reg, new DateTime(2027, 3, 9), copyAttendees: true);
            Assert.Equal(2, m2.Number);
            Assert.Equal(2, m2.Attendees.Count);
            Assert.True(m2.Attendees.All(a => a.Present));
            Assert.Null(MeetingRiskBook.SetActionStatus(a1, ActionStatus.Done, new DateTime(2027, 3, 6)));
            MeetingRiskBook.AddAction(reg, "Réceptionner les fonds de fouille", m2, null, DateTime.Today, out ActionItem a3);
            // a1 faite avant la reunion 2 : pas reprise ; a2 encore ouverte : reprise ; a3 decidee en reunion 2
            Assert.Equal(new[] { a2.Number, a3.Number }, MeetingRiskBook.ActionsFor(reg, m2).Select(a => a.Number));
            // pour la reunion 1 : a1 et a2 decidees ce jour-la
            Assert.Equal(new[] { a1.Number, a2.Number }, MeetingRiskBook.ActionsFor(reg, m1).Select(a => a.Number));
            Assert.Null(MeetingRiskBook.DeleteAction(reg, a3));
            Assert.Null(MeetingRiskBook.DeleteMeeting(reg, m2));
            Assert.Single(reg.Meetings);
        }

        [Fact]
        public void Enregistrer_et_exporter()
        {
            string dir = Path.Combine(Path.GetTempPath(), "danci-rr-" + Guid.NewGuid().ToString("N"));
            try
            {
                Directory.CreateDirectory(dir);
                string proj = Path.Combine(dir, "Immeuble" + ProjectFile.Extension);
                string path = MeetingRiskStore.PathFor(proj);
                Assert.EndsWith("Immeuble_DanCI_risques_reunions.json", path);
                MeetingRiskRegister reg = Sample();
                MeetingRiskStore.Save(path, reg);
                MeetingRiskStore.Save(path, reg);
                var issues = new List<BoqIssue>();
                MeetingRiskRegister back = MeetingRiskStore.Load(path, issues);
                Assert.Empty(issues);
                Assert.Equal(2, back.Actions.Count);
                Assert.False(back.Meetings[0].Attendees[1].Present);
                Assert.Contains("\"Open\"", File.ReadAllText(path));

                var req = new MeetingRiskExportRequest { ProjectFilePath = proj, ProjectTitle = "Immeuble", Currency = "FCFA", Today = new DateTime(2027, 3, 12), Register = back };
                var (pdf, xlsx) = MeetingRiskDocuments.Write(dir, req);
                Assert.EndsWith("Immeuble_Risques_et_actions.pdf", pdf);
                Assert.True(new FileInfo(pdf).Length > 1000);
                using (var wb = new XLWorkbook(xlsx))
                {
                    Assert.Equal("Critique", wb.Worksheet("Risques").Cell(4, 11).GetString());
                    Assert.Equal("oui", wb.Worksheet("Actions").Cell(4, 11).GetString());
                    Assert.Equal("R01", wb.Worksheet("Réunions").Cell(4, 1).GetString());
                }

                req.MeetingNumber = 1;
                var cr = MeetingRiskDocuments.Write(dir, req);
                Assert.EndsWith("Immeuble_Compte_rendu_01.pdf", cr.Pdf);
                Assert.Null(cr.Excel);
                Assert.True(new FileInfo(cr.Pdf).Length > 1000);

                File.WriteAllText(path, "{ pas du json");
                Assert.Null(MeetingRiskStore.Load(path, issues));
            }
            finally
            {
                if (Directory.Exists(dir)) Directory.Delete(dir, true);
            }
        }
    }
}

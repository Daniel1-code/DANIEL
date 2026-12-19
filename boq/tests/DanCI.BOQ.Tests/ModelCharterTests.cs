using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using DanCI.BOQ.Core.Audit;
using DanCI.BOQ.Core.Model;
using DanCI.BOQ.Export;
using Xunit;

namespace DanCI.BOQ.Tests
{
    /// <summary>Charte de modelisation : regles, controle note de la maquette, PDF et feuille Excel.</summary>
    public class ModelCharterTests
    {
        private static List<ElementQuantity> CleanModel()
        {
            var q = new List<ElementQuantity>();
            for (int i = 1; i <= 50; i++)
            {
                var e = TestData.Concrete(i, 1.0, i % 2 == 0 ? "OST_StructuralColumns" : "OST_StructuralFraming");
                e.Level = i <= 25 ? "RDC" : "Étage 1";
                q.Add(e);
            }
            q.Add(new ElementQuantity { ElementId = 900, Category = "OST_Rooms", Kind = "SurfaceSol", Level = "RDC", Value = 20, Unit = BoqUnit.SquareMeter });
            return q;
        }

        private static readonly Dictionary<string, double> Levels = new Dictionary<string, double> { { "RDC", 0 }, { "Étage 1", 3.2 } };

        [Fact]
        public void Charte_complete_et_ponderee()
        {
            Assert.Equal(14, ModelCharter.Rules.Count);
            Assert.All(ModelCharter.Rules, r =>
            {
                Assert.False(string.IsNullOrWhiteSpace(r.Requirement));
                Assert.False(string.IsNullOrWhiteSpace(r.Why));
                Assert.False(string.IsNullOrWhiteSpace(r.HowToFix));
                Assert.True(r.Weight > 0);
            });
            Assert.Equal(ModelCharter.Rules.Count, ModelCharter.Rules.Select(r => r.Id).Distinct().Count());
        }

        [Fact]
        public void Maquette_propre_prete_pour_le_metre()
        {
            ModelCheckReport r = ModelCharter.Check(CleanModel(), new AuditReport { ReliabilityIndex = 0.95m }, Levels);
            Assert.Equal(51, r.ElementCount);
            Assert.Equal(100, r.Score);
            Assert.Equal("Maquette prête pour le métré", r.Verdict);
            Assert.All(r.Checks, c => Assert.Equal(CharterStatus.Ok, c.Status));
        }

        [Fact]
        public void Elements_sans_niveau_doublons_et_lien_decharge_font_baisser_la_note()
        {
            var q = CleanModel();
            foreach (var e in q.Take(10)) e.Level = null;                  // 20 % sans niveau
            var audit = new AuditReport { ReliabilityIndex = 0.5m };
            var dup = new AuditFinding { Code = "DOUBLON_REVIT", Section = AuditSection.Doublons, Severity = IssueSeverity.Error };
            dup.ElementIds.AddRange(new long[] { 30, 31 });
            audit.Findings.Add(dup);
            audit.Findings.Add(new AuditFinding { Code = "LIEN_DECHARGE", Section = AuditSection.Liens, Severity = IssueSeverity.Error });
            ModelCheckReport r = ModelCharter.Check(q, audit, Levels);
            CharterCheck Of(string id) => r.Checks.Single(c => c.Rule.Id == id);
            Assert.Equal(CharterStatus.Failed, Of("NIVEAUX").Status);
            Assert.Equal(10, Of("NIVEAUX").Elements.Count);
            Assert.Equal(CharterStatus.Failed, Of("DOUBLONS").Status);   // 2 / 51 > 1 %
            Assert.Equal(new[] { 30L, 31L }, Of("DOUBLONS").Elements.Select(e => e.ElementId).OrderBy(x => x));
            Assert.Equal(CharterStatus.Failed, Of("LIENS").Status);
            Assert.Equal(CharterStatus.Failed, Of("FIABILITE").Status);
            Assert.True(r.Score < 85);
        }

        [Fact]
        public void Armatures_par_ratio_a_verifier_pas_a_corriger()
        {
            var audit = new AuditReport { ReliabilityIndex = 0.9m };
            var f = new AuditFinding { Code = "ARMATURES_PAR_RATIO", Section = AuditSection.Armatures, Severity = IssueSeverity.Warning };
            f.ElementIds.AddRange(Enumerable.Range(1, 30).Select(i => (long)i));
            audit.Findings.Add(f);
            CharterCheck c = ModelCharter.Check(CleanModel(), audit, Levels).Checks.Single(x => x.Rule.Id == "ARMATURES");
            Assert.Equal(CharterStatus.Warning, c.Status);
            Assert.Contains("ratio", c.Measure);
        }

        [Fact]
        public void Charte_PDF_et_controle_dans_les_exports()
        {
            ExportContext ctx = ExportTests.Context();
            Assert.NotNull(ctx.ModelCheck);
            byte[] charter = DanCI.BOQ.Export.Pdf.CharterPdf.Generate(ctx.ModelCheck, ctx.ProjectTitle);
            Assert.Equal("%PDF", System.Text.Encoding.ASCII.GetString(charter, 0, 4));
            string keep = Environment.GetEnvironmentVariable("DANCI_KEEP_CHARTER");
            if (!string.IsNullOrEmpty(keep)) File.WriteAllBytes(keep, DanCI.BOQ.Export.Pdf.CharterPdf.Generate());
            Assert.True(DanCI.BOQ.Export.Pdf.BoqPdfWriter.Generate(ctx).Length > 1000);
            string xlsx = Path.Combine(Path.GetTempPath(), "danci_charte_" + Guid.NewGuid().ToString("N") + ".xlsx");
            try
            {
                DanCI.BOQ.Export.Excel.BoqWorkbookWriter.Write(ctx, xlsx);
                using (var wb = new ClosedXML.Excel.XLWorkbook(xlsx))
                {
                    var ws = wb.Worksheet(DanCI.BOQ.Export.Excel.BoqWorkbookWriter.ModelCheckSheetName);
                    Assert.StartsWith("Note : " + ctx.ModelCheck.Score + " / 100", ws.Cell(2, 1).GetString());
                    Assert.Equal(14, ws.Range(5, 1, 18, 1).CellsUsed().Count());
                }
            }
            finally
            {
                File.Delete(xlsx);
            }
        }
    

        [Fact]
        public void Fiche_commerciale_recto_verso()
        {
            ExportContext ctx = ExportTests.Context();
            byte[] pdf = DanCI.BOQ.Export.Pdf.BrochurePdf.Generate(DanCI.BOQ.Export.Pdf.DashboardBoard.Svg(ctx));
            Assert.Equal("%PDF", System.Text.Encoding.ASCII.GetString(pdf, 0, 4));
            string keep = Environment.GetEnvironmentVariable("DANCI_KEEP_BROCHURE");
            if (!string.IsNullOrEmpty(keep)) File.WriteAllBytes(keep, pdf);
        }
    }
}

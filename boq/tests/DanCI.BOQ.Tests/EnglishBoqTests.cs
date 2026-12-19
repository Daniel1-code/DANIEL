using System.IO;
using System.Linq;
using ClosedXML.Excel;
using DanCI.BOQ.Core.Localization;
using DanCI.BOQ.Core.Pricing;
using DanCI.BOQ.Export;
using DanCI.BOQ.Export.Excel;
using DanCI.BOQ.Export.Pdf;
using Xunit;

namespace DanCI.BOQ.Tests
{
    /// <summary>0.238.0 : bordereau en anglais (Excel + PDF), montants identiques au devis francais.</summary>
    public class EnglishBoqTests
    {
        private static readonly string[] Levels = { "Fondation", "RDC", "Étage 1", "Toiture" };

        private static (ExportContext, EnglishBoq) Data(bool byLevel)
        {
            ExportContext ctx = LevelBreakdownTests.Context();
            ctx.LevelOrder = Levels;
            ctx.Configuration.Settings.Presentation = byLevel ? BoqPresentation.ByLevel : BoqPresentation.ByLot;
            EnglishGlossary g = EnglishGlossary.Load(null, out _);
            return (ctx, EnglishBoq.Build(ctx.Boq, ctx.Configuration.Settings, g, ctx.LevelOrder, ctx.LevelElevations, ctx.Configuration.Extraction));
        }

        [Theory]
        [InlineData(true)]
        [InlineData(false)]
        public void Memes_montants_que_le_devis_francais(bool byLevel)
        {
            var (ctx, en) = Data(byLevel);
            Assert.Equal(ctx.Boq.Lots.Sum(l => l.Total), en.Bills.Sum(b => b.Total));
            Assert.Equal(ctx.Boq.TotalIncludingVat, en.TotalIncludingVat);
            Assert.Equal(byLevel ? 5 : ctx.Boq.Lots.Count, en.Bills.Count); // 4 niveaux + « sans niveau »
            Assert.Equal(ctx.Boq.AllLines.Count(), en.Rates.Count);
            Assert.Equal(new[] { "Contingencies (on works total)", "Overheads (on cumulative total)" }, en.Adjustments.Select(a => a.Description));
            Assert.StartsWith("Total amount of this estimate, all taxes included: ", en.AmountInWords);
            if (byLevel)
            {
                Assert.Equal("Foundation", en.Bills[0].Title);
                Assert.Equal("Ground floor", en.Bills[1].Title);
                Assert.Equal("(no level / lump sums)", en.Bills.Last().Title);
            }
            // Designations du modele (noms de types Revit) : gardees, nombre d'elements en anglais, listees a traduire.
            var concrete = en.Rates.First(r => r.Ref.StartsWith("03.01"));
            Assert.Equal("Poteau 30x30 — Béton C25/30 — 20 No.", concrete.Description);
            Assert.Equal("m³", concrete.UnitText);
            Assert.Contains("Poteau 30x30", en.Untranslated);
            Assert.DoesNotContain("20 U", en.Untranslated);
        }

        [Theory]
        [InlineData(true)]
        [InlineData(false)]
        public void Classeur_et_PDF_en_anglais(bool byLevel)
        {
            var (ctx, en) = Data(byLevel);
            string dir = Path.Combine(Path.GetTempPath(), "danci-en-boq-" + System.Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(dir);
            try
            {
                string xlsx = Path.Combine(dir, "BOQ_EN.xlsx");
                BoqWorkbookEnglish.Write(ctx, en, xlsx);
                using (var wb = new XLWorkbook(xlsx))
                {
                    Assert.True(wb.TryGetWorksheet(BoqWorkbookEnglish.SummarySheet, out IXLWorksheet s));
                    Assert.True(wb.TryGetWorksheet(BoqWorkbookEnglish.BillSheet, out _));
                    Assert.True(wb.TryGetWorksheet(BoqWorkbookEnglish.RatesSheet, out _));
                    IXLRow total = s.RowsUsed().First(r => r.Cell(2).GetString().StartsWith("TOTAL INCLUDING VAT"));
                    Assert.Equal((double)ctx.Boq.TotalIncludingVat, total.Cell(6).GetDouble(), 2);
                    IXLRow works = s.RowsUsed().First(r => r.Cell(2).GetString().StartsWith("TOTAL OF WORKS"));
                    Assert.Equal((double)ctx.Boq.WorksTotal, works.Cell(6).GetDouble(), 2);
                    // Aucun texte francais de structure dans la feuille principale.
                    string all = string.Join("\n", wb.Worksheet(BoqWorkbookEnglish.BillSheet).CellsUsed().Select(c => c.GetString()));
                    Assert.DoesNotContain("Sous-total", all);
                    Assert.DoesNotContain("Désignation", all);
                    Assert.Contains("CARRIED TO GRAND SUMMARY", all);
                }
                byte[] pdf = BoqPdfEnglish.Generate(ctx, en);
                Assert.True(pdf.Length > 5000);
                Assert.Equal("%PDF", System.Text.Encoding.ASCII.GetString(pdf, 0, 4));
                if (byLevel && System.Environment.GetEnvironmentVariable("DANCI_KEEP_EN") is string keep)
                {
                    File.Copy(xlsx, Path.Combine(keep, "BOQ_anglais_exemple.xlsx"), true);
                    File.WriteAllBytes(Path.Combine(keep, "BOQ_anglais_exemple.pdf"), pdf);
                }
            }
            finally { Directory.Delete(dir, true); }
        }
    }
}

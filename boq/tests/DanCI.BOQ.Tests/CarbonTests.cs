using System.Linq;
using DanCI.BOQ.Core.Carbon;
using DanCI.BOQ.Core.Materials;
using DanCI.BOQ.Core.Model;
using DanCI.BOQ.Export;
using Xunit;
using Xunit.Abstractions;

namespace DanCI.BOQ.Tests
{
    /// <summary>0.231.0 : bilan carbone des materiaux (A1-A3).</summary>
    public class CarbonTests
    {
        private readonly ITestOutputHelper output;
        public CarbonTests(ITestOutputHelper output) { this.output = output; }

        [Fact]
        public void Facteurs_de_depart_traces_et_non_verifies()
        {
            var f = CarbonDefaults.Build(new MaterialSettings());
            Assert.Equal(f.Count, f.Select(x => x.Key).Distinct().Count());
            Assert.All(f, x => Assert.False(x.Verified));
            Assert.All(f, x => Assert.False(string.IsNullOrWhiteSpace(x.Calculation)));
            Assert.All(f.Where(x => !x.OutOfScope), x => Assert.True(x.KgPerUnit > 0m));
            // Beton dose a 350 kg : 350 × 0,912 + (0,43 + 0,83) × 1 600 × 0,0052 = 319,2 + 10,483 = 329,683
            Assert.Equal(329.683m, f.Single(x => x.Key == "BETON").KgPerUnit);
            Assert.Equal(1.99m, f.Single(x => x.Key == "ACIER_HA").KgPerUnit);
        }

        [Fact]
        public void Bilan_quantite_fois_facteur_sans_rien_inventer()
        {
            ExportContext ctx = ExportTests.Context();
            var factors = CarbonDefaults.Build(new MaterialSettings());
            CarbonResult r = CarbonBalance.Build(ctx.Boq, factors, 250);
            foreach (var l in r.Lines) output.WriteLine(l.Line.Code + " " + l.Nature + " " + l.Quantity + " " + l.Line.Unit.Symbol() + " → " + l.StateText + " " + l.Kg);
            Assert.True(r.TotalKg > 0m);
            Assert.Equal(r.Lines.Where(l => l.Kg.HasValue).Sum(l => l.Kg.Value), r.TotalKg);
            foreach (var l in r.Lines.Where(l => l.State == CarbonState.Counted))
            {
                Assert.Equal(System.Math.Round(l.Quantity * l.Factor.KgPerUnit.Value, 2, System.MidpointRounding.AwayFromZero), l.Kg);
            }
            Assert.All(r.Lines.Where(l => l.State != CarbonState.Counted), l => Assert.Null(l.Kg));
            Assert.Equal(r.TotalKg, r.ByLot.Sum(g => g.Kg));
            Assert.Equal(r.TotalKg, r.ByLevel.Sum(g => g.Kg));
            Assert.Equal(r.TotalKg, r.ByFactor.Sum(g => g.Kg));
            Assert.Equal(r.TotalKg, r.UnverifiedKg);                       // facteurs de depart : tous a verifier
            Assert.Equal(System.Math.Round(r.TotalKg / 250m, 1), r.KgPerM2);
            Assert.True(r.Top.Count <= 10);
            Assert.Contains(r.Lines, l => l.Factor?.Key == "BETON" && l.State == CarbonState.Counted);
            Assert.Contains(r.Lines, l => l.Factor?.Key == "ACIER_HA" && l.State == CarbonState.Counted);
        }

        [Fact]
        public void Code_article_prioritaire_et_facteur_vide_sans_facteur()
        {
            ExportContext ctx = ExportTests.Context();
            var factors = CarbonDefaults.Build(new MaterialSettings());
            BoqLine concrete = CarbonBalance.Build(ctx.Boq, factors).Lines.First(l => l.Factor?.Key == "BETON").Line;
            factors.Insert(0, new CarbonFactor { Key = "MON_BETON", Designation = "Béton bas carbone (FDES fournisseur)", Articles = concrete.Code, Unit = "m³", KgPerUnit = 200m, Verified = true });
            factors.Add(new CarbonFactor { Key = "VIDE", Articles = "ZZZ" });
            CarbonResult r = CarbonBalance.Build(ctx.Boq, factors);
            CarbonLine mine = r.Lines.Single(l => l.Line == concrete);
            Assert.Equal("MON_BETON", mine.Factor.Key);
            Assert.Equal(System.Math.Round(concrete.Quantity * 200m, 2), mine.Kg);
            Assert.True(r.UnverifiedKg < r.TotalKg);

            factors[0].KgPerUnit = null;                                   // facteur a renseigner
            r = CarbonBalance.Build(ctx.Boq, factors);
            Assert.Equal(CarbonState.NoFactor, r.Lines.Single(l => l.Line == concrete).State);
            Assert.Contains(concrete.Contributions.Select(c => ElementRef.Of(c.Element)).First(), r.NoFactorElements);
        }

        [Fact]
        public void Modele_Excel_des_facteurs_aller_retour_et_rapport()
        {
            string dir = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "danci_carbon_" + System.Guid.NewGuid().ToString("N"));
            System.IO.Directory.CreateDirectory(dir);
            try
            {
                var defaults = CarbonDefaults.Build(new MaterialSettings());
                string path = System.IO.Path.Combine(dir, DanCI.BOQ.Export.Excel.CarbonWorkbook.FactorsFileName);
                DanCI.BOQ.Export.Excel.CarbonWorkbook.WriteFactors(path, defaults);
                var problems = new System.Collections.Generic.List<string>();
                var back = DanCI.BOQ.Export.Excel.CarbonWorkbook.ReadFactors(path, problems);
                Assert.Empty(problems);
                Assert.Equal(defaults.Count, back.Count);
                for (int i = 0; i < defaults.Count; i++)
                {
                    Assert.Equal(defaults[i].Key, back[i].Key);
                    Assert.Equal(defaults[i].KgPerUnit, back[i].KgPerUnit);
                    Assert.Equal(defaults[i].OutOfScope, back[i].OutOfScope);
                    Assert.Equal(defaults[i].Natures, back[i].Natures);
                }

                // L'utilisateur saisit sa FDES en texte « 210,5 », coche Vérifié, et laisse une valeur illisible.
                using (var wb = new ClosedXML.Excel.XLWorkbook(path))
                {
                    var ws = wb.Worksheet("Facteurs");
                    ws.Cell(4, 7).SetValue("210,5");
                    ws.Cell(4, 11).SetValue("Oui");
                    ws.Cell(5, 7).SetValue("beaucoup");
                    wb.Save();
                }
                problems.Clear();
                back = DanCI.BOQ.Export.Excel.CarbonWorkbook.LoadFactors(new MaterialSettings(), problems, path);
                Assert.Equal(210.5m, back[0].KgPerUnit);
                Assert.True(back[0].Verified);
                Assert.Null(back[1].KgPerUnit);
                Assert.Single(problems);

                ExportContext ctx = ExportTests.Context();
                CarbonResult r = CarbonBalance.Build(ctx.Boq, back, 120);
                string report = System.IO.Path.Combine(dir, "x_Carbone.xlsx");
                DanCI.BOQ.Export.Excel.CarbonWorkbook.WriteReport(report, r, "Projet test", "modèle de l'utilisateur");
                using (var wb = new ClosedXML.Excel.XLWorkbook(report))
                {
                    Assert.Equal(DanCI.BOQ.Export.Excel.CarbonWorkbook.ReportSheets, wb.Worksheets.Select(w => w.Name).ToArray());
                    Assert.Contains("t CO2e", wb.Worksheet("Lisez-moi").Cell(3, 2).GetString());
                }

                // Fichier absent : facteurs de depart.
                Assert.Equal(defaults.Count, DanCI.BOQ.Export.Excel.CarbonWorkbook.LoadFactors(new MaterialSettings(), null, System.IO.Path.Combine(dir, "absent.xlsx")).Count);
            }
            finally
            {
                System.IO.Directory.Delete(dir, true);
            }
        }

        [Fact]
        public void Vue_3D_carbone_vert_a_rouge_violet_sans_facteur()
        {
            ExportContext ctx = ExportTests.Context();
            CarbonResult r = CarbonBalance.Build(ctx.Boq, CarbonDefaults.Build(new MaterialSettings()));
            var c = DanCI.BOQ.Core.Dashboard.ModelColoring.BuildCarbon(r);
            Assert.Equal(c.Colors.Count, c.Legend.Sum(l => l.Count));
            foreach (ElementRef e in r.NoFactorElements.Where(x => !x.IsLinked))
                Assert.Equal(DanCI.BOQ.Core.Dashboard.ModelColoring.NoPriceColor, c.Colors[e.ElementId]);
            var counted = r.PerElement.Where(kv => !kv.Key.IsLinked && !r.NoFactorElements.Contains(kv.Key)).OrderBy(kv => kv.Value).ToList();
            if (counted.Count >= 2 && counted[0].Value < counted[counted.Count - 1].Value)
            {
                Assert.Equal(DanCI.BOQ.Core.Dashboard.Palette.Green, c.Colors[counted[0].Key.ElementId]);
                Assert.Equal(DanCI.BOQ.Core.Dashboard.Palette.Red, c.Colors[counted[counted.Count - 1].Key.ElementId]);
            }
        }
    }
}

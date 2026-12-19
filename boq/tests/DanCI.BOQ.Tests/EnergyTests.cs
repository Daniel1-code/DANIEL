using System.Linq;
using DanCI.BOQ.Core.Carbon;
using DanCI.BOQ.Core.Dashboard;
using DanCI.BOQ.Core.Materials;
using DanCI.BOQ.Export;
using Xunit;

namespace DanCI.BOQ.Tests
{
    /// <summary>0.243.0 : energie grise des materiaux (meme logique que le carbone, aucune valeur de depart).</summary>
    public class EnergyTests
    {
        [Fact]
        public void Aucune_valeur_de_depart_donc_rien_compte()
        {
            ExportContext ctx = ExportTests.Context();
            var factors = CarbonDefaults.Build(new MaterialSettings());
            Assert.All(factors, f => Assert.Null(f.MjPerUnit));
            Assert.Equal(0, EnergyBalance.Filled(factors));
            CarbonResult e = EnergyBalance.Build(ctx.Boq, factors, 100);
            Assert.Equal(0m, e.TotalKg);
            Assert.DoesNotContain(e.Lines, l => l.State == CarbonState.Counted);
            Assert.Contains(e.Lines, l => l.State == CarbonState.NoFactor);
        }

        [Fact]
        public void Quantite_fois_MJ_et_conversions()
        {
            ExportContext ctx = ExportTests.Context();
            var factors = CarbonDefaults.Build(new MaterialSettings());
            var beton = factors.Single(f => f.Key == "BETON");
            beton.MjPerUnit = 1000m; beton.EnergySource = "FDES test"; beton.EnergyVerified = true;
            Assert.Equal(1, EnergyBalance.Filled(factors));

            CarbonResult e = EnergyBalance.Build(ctx.Boq, factors, 200);
            var counted = e.Lines.Where(l => l.State == CarbonState.Counted).ToList();
            Assert.NotEmpty(counted);
            Assert.All(counted, l => Assert.Equal("BETON", l.Factor.Key));
            Assert.All(counted, l => Assert.Equal(System.Math.Round(l.Quantity * 1000m, 2, System.MidpointRounding.AwayFromZero), l.Kg));
            Assert.Equal(counted.Sum(l => l.Kg.Value), e.TotalKg);
            Assert.Equal(0m, e.UnverifiedKg);                               // valeur cochee « vérifiée »

            Assert.Equal(1000m, EnergyBalance.KWh(3600m));
            Assert.Equal(1m, EnergyBalance.MWh(3600m));
            Assert.Equal(System.Math.Round(e.TotalKg / 3.6m / 200m, 1), EnergyBalance.KWhPerM2(e));
            Assert.Null(EnergyBalance.KWhPerM2(EnergyBalance.Build(ctx.Boq, factors)));

            // Le carbone ne change pas.
            CarbonResult c1 = CarbonBalance.Build(ctx.Boq, CarbonDefaults.Build(new MaterialSettings()), 200);
            CarbonResult c2 = CarbonBalance.Build(ctx.Boq, factors, 200);
            Assert.Equal(c1.TotalKg, c2.TotalKg);

            var coloring = ModelColoring.BuildEnergy(e);
            Assert.Contains(coloring.Legend, l => l.Label == "Sans valeur");
            Assert.Equal(coloring.Colors.Count, coloring.Legend.Sum(l => l.Count));
        }

        [Fact]
        public void Modele_Excel_colonnes_energie_et_rapport()
        {
            string dir = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "danci_energy_" + System.Guid.NewGuid().ToString("N"));
            System.IO.Directory.CreateDirectory(dir);
            try
            {
                var defaults = CarbonDefaults.Build(new MaterialSettings());
                string path = System.IO.Path.Combine(dir, DanCI.BOQ.Export.Excel.CarbonWorkbook.FactorsFileName);
                DanCI.BOQ.Export.Excel.CarbonWorkbook.WriteFactors(path, defaults);
                Assert.False(DanCI.BOQ.Export.Excel.CarbonWorkbook.AddEnergyColumns(path));   // deja la

                int row = 0;
                using (var wb = new ClosedXML.Excel.XLWorkbook(path))
                {
                    var ws = wb.Worksheet("Facteurs");
                    for (int r = 1; r <= 10 && row == 0; r++) if (ws.Cell(r, 1).GetString() == "Clé") row = r;
                    Assert.Equal("MJ / unité (énergie grise)", ws.Cell(row, 12).GetString());
                    ws.Cell(row + 1, 12).SetValue("1 250,5");
                    ws.Cell(row + 1, 13).SetValue("FDES fournisseur");
                    ws.Cell(row + 1, 14).SetValue("Oui");
                    wb.Save();
                }
                var problems = new System.Collections.Generic.List<string>();
                var back = DanCI.BOQ.Export.Excel.CarbonWorkbook.ReadFactors(path, problems);
                Assert.Empty(problems);
                Assert.Equal(1250.5m, back[0].MjPerUnit);
                Assert.Equal("FDES fournisseur", back[0].EnergySource);
                Assert.True(back[0].EnergyVerified);
                Assert.Equal(defaults[0].KgPerUnit, back[0].KgPerUnit);       // le carbone n'a pas bouge
                Assert.All(back.Skip(1), f => Assert.Null(f.MjPerUnit));

                // Ancien modele (sans colonnes L-N) : seuls les en-tetes sont ajoutes.
                using (var wb = new ClosedXML.Excel.XLWorkbook(path))
                {
                    wb.Worksheet("Facteurs").Columns(12, 14).Delete();
                    wb.Save();
                }
                Assert.True(DanCI.BOQ.Export.Excel.CarbonWorkbook.AddEnergyColumns(path));
                problems.Clear();
                back = DanCI.BOQ.Export.Excel.CarbonWorkbook.ReadFactors(path, problems);
                Assert.Empty(problems);
                Assert.All(back, f => Assert.Null(f.MjPerUnit));
                Assert.Equal(defaults.Select(f => f.KgPerUnit), back.Select(f => f.KgPerUnit));

                ExportContext ctx = ExportTests.Context();
                back.Single(f => f.Key == "BETON").MjPerUnit = 1000m;
                CarbonResult e = EnergyBalance.Build(ctx.Boq, back, 120);
                string report = System.IO.Path.Combine(dir, "x_Energie_grise.xlsx");
                DanCI.BOQ.Export.Excel.EnergyWorkbook.WriteReport(report, e, "Projet test", "modèle de l'utilisateur");
                using (var wb = new ClosedXML.Excel.XLWorkbook(report))
                {
                    Assert.Equal(DanCI.BOQ.Export.Excel.EnergyWorkbook.ReportSheets, wb.Worksheets.Select(w => w.Name).ToArray());
                    Assert.Contains("MWh", wb.Worksheet("Lisez-moi").Cell(3, 2).GetString());
                }
            }
            finally
            {
                System.IO.Directory.Delete(dir, true);
            }
        }

        [Fact]
        public void Legende_3D_en_unites_energie()
        {
            var r = new CarbonResult { TotalKg = 36000m, FloorAreaM2 = 100 };
            r.ByLot.Add(new CarbonGroup { Key = "L1", Label = "Gros œuvre", Kg = 36000m });
            var c = new ColoringResult();
            c.Legend.Add(("≤ 500 MJ", "#22C55E", 3));
            c.Legend.Add(("Sans valeur", "#8B5CF6", 1));
            CarbonLegendDrawing d = CarbonLegend.Build(r, c, "Projet test", CarbonLegend.EnergyUnits);
            Assert.Contains(d.Texts, t => t.Style == LegendTextStyle.Title && t.Text == "Énergie grise");
            Assert.Contains(d.Texts, t => t.Text.Contains("MWh"));
            Assert.DoesNotContain(d.Texts, t => t.Text.Contains("CO2"));
        }
    }
}

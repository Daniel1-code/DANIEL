using System.Collections.Generic;
using System.Linq;
using DanCI.BOQ.Core.Carbon;
using DanCI.BOQ.Core.Dashboard;
using DanCI.BOQ.Core.Thermal;
using Xunit;

namespace DanCI.BOQ.Tests
{
    /// <summary>0.244.0 : deperditions de l'enveloppe (U × surface), aucune valeur inventee.</summary>
    public class HeatLossTests
    {
        private static List<EnvelopeItem> Items() => new List<EnvelopeItem>
        {
            new EnvelopeItem { ElementId = 1, Kind = EnvelopeKind.Wall, TypeName = "Parpaing 20", Level = "RDC", AreaM2 = 100, URevit = 2.5m },
            new EnvelopeItem { ElementId = 2, Kind = EnvelopeKind.Wall, TypeName = "Parpaing 20", Level = "R+1", AreaM2 = 50, URevit = 2.5m },
            new EnvelopeItem { ElementId = 3, Kind = EnvelopeKind.Roof, TypeName = "Bac acier", Level = "R+1", AreaM2 = 80 },
            new EnvelopeItem { ElementId = 4, Kind = EnvelopeKind.Window, TypeName = "Fenêtre : 120x135", Level = "RDC", AreaM2 = 1.62, URevit = 5.8m },
            new EnvelopeItem { ElementId = 5, Kind = EnvelopeKind.Floor, TypeName = "Dallage 12", Level = "RDC", AreaM2 = 90 }
        };

        [Fact]
        public void H_egale_somme_U_fois_surface_et_sans_U_non_compte()
        {
            HeatLossResult r = HeatLoss.Build(Items(), null, null, 120);
            // 100×2,5 + 50×2,5 + 1,62×5,8 = 250 + 125 + 9,396 = 384,396 → 9,40 arrondi par paroi
            Assert.Equal(250m + 125m + 9.40m, r.TotalWPerK);
            Assert.Equal(2, r.NoULines);
            Assert.Equal(170m, r.NoUAreaM2);
            Assert.All(r.Lines.Where(l => l.State == HeatLossState.NoU), l => Assert.Null(l.WPerK));
            Assert.Null(r.KWhPerYear);                 // pas de climat : rien d'invente
            Assert.Null(r.PeakW);
            Assert.Equal(r.TotalWPerK, r.ByKind.Sum(g => g.WPerK));
            Assert.Equal(r.TotalWPerK, r.ByLevel.Sum(g => g.WPerK));
            Assert.Equal(new[] { "Murs extérieurs", "Toitures", "Planchers bas", "Fenêtres" }, r.ByKind.Select(g => g.Label));
            Assert.Equal(r.TotalWPerK, r.UnverifiedWPerK);  // U de Revit : a verifier
        }

        [Fact]
        public void U_saisi_prioritaire_et_climat_saisi()
        {
            var user = new List<UValue>
            {
                new UValue { Key = HeatLoss.TypeKey(EnvelopeKind.Wall, "Parpaing 20"), UUser = 0.5m, Verified = true },
                new UValue { Key = HeatLoss.TypeKey(EnvelopeKind.Roof, "Bac acier"), UUser = 0.3m },
                new UValue { Key = HeatLoss.TypeKey(EnvelopeKind.Floor, "Dallage 12"), UUser = null }
            };
            var climate = new ClimateInput { DegreeDays = 2000m, IndoorC = 19m, OutdoorBaseC = -5m };
            HeatLossResult r = HeatLoss.Build(Items(), user, climate, 120);
            HeatLossLine wall = r.Lines.First(l => l.Item.ElementId == 1);
            Assert.Equal(0.5m, wall.U);
            Assert.Equal(HeatLoss.FromUser, wall.UOrigin);
            // 150×0,5 + 80×0,3 + 1,62×5,8 = 75 + 24 + 9,40
            Assert.Equal(108.40m, r.TotalWPerK);
            Assert.Equal(1, r.NoULines);                         // dallage toujours sans U
            Assert.Equal(System.Math.Round(108.40m * 2000m * 24m / 1000m, 0), r.KWhPerYear);
            Assert.Equal(System.Math.Round(108.40m * 24m, 0), r.PeakW);
            Assert.Equal(System.Math.Round(r.KWhPerYear.Value / 120m, 1), r.KWhPerM2);
            Assert.Equal(108.40m - 75m, r.UnverifiedWPerK);
        }

        [Fact]
        public void Types_gardent_les_valeurs_saisies()
        {
            var old = new List<UValue>
            {
                new UValue { Key = HeatLoss.TypeKey(EnvelopeKind.Roof, "Bac acier"), Kind = EnvelopeKind.Roof, TypeName = "Bac acier", UUser = 0.3m, Source = "Fiche", Verified = true },
                new UValue { Key = HeatLoss.TypeKey(EnvelopeKind.Door, "Ancienne porte"), Kind = EnvelopeKind.Door, TypeName = "Ancienne porte", UUser = 2m }
            };
            List<UValue> t = HeatLoss.Types(Items(), old);
            Assert.Equal(5, t.Count);                            // 4 types du modele + 1 ancien garde
            UValue roof = t.Single(u => u.TypeName == "Bac acier");
            Assert.Equal(0.3m, roof.UUser);
            Assert.True(roof.Verified);
            Assert.Equal(150, t.Single(u => u.TypeName == "Parpaing 20").AreaM2);
            Assert.Equal(2.5m, t.Single(u => u.TypeName == "Parpaing 20").URevit);
        }

        [Fact]
        public void Vue_3D_et_legende_des_deperditions()
        {
            HeatLossResult r = HeatLoss.Build(Items(), null, new ClimateInput { DegreeDays = 1000m }, null);
            CarbonResult b = HeatLoss.AsBalance(r);
            Assert.Equal(r.TotalWPerK, b.TotalKg);
            Assert.Equal(new long[] { 3, 5 }, b.NoFactorElements.Select(e => e.ElementId).OrderBy(x => x));
            ColoringResult c = ModelColoring.BuildHeatLoss(b);
            Assert.Equal(5, c.Colors.Count);
            Assert.Equal(ModelColoring.NoPriceColor, c.Colors[3]);
            Assert.Contains(c.Legend, l => l.Label == "Sans U");
            CarbonLegendDrawing d = CarbonLegend.Build(b, c, "Projet test", CarbonLegend.HeatLossUnits(r));
            Assert.Contains(d.Texts, t => t.Style == LegendTextStyle.Title && t.Text == "Déperditions de l'enveloppe");
            Assert.Contains(d.Texts, t => t.Text.Contains("W/K") && t.Text.Contains("kWh/an"));
            Assert.Contains(d.Texts, t => t.Text == "Par type de paroi");
            Assert.DoesNotContain(d.Texts, t => t.Text.Contains("CO2"));
        }

        [Fact]
        public void Modele_des_U_aller_retour_et_rapport()
        {
            string dir = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "danci_heat_" + System.Guid.NewGuid().ToString("N"));
            System.IO.Directory.CreateDirectory(dir);
            try
            {
                string path = System.IO.Path.Combine(dir, "x_DanCI_Coefficients_U.xlsx");
                DanCI.BOQ.Export.Excel.ThermalWorkbook.WriteUValues(path, HeatLoss.Types(Items(), null), null);
                var problems = new List<string>();
                List<UValue> back = DanCI.BOQ.Export.Excel.ThermalWorkbook.ReadUValues(path, problems, out ClimateInput climate);
                Assert.Empty(problems);
                Assert.Equal(4, back.Count);
                Assert.All(back, u => Assert.Null(u.UUser));       // rien d'invente
                Assert.False(climate.HasDegreeDays);
                Assert.Equal(2.5m, back.Single(u => u.TypeName == "Parpaing 20").URevit);

                using (var wb = new ClosedXML.Excel.XLWorkbook(path))
                {
                    var ws = wb.Worksheet(DanCI.BOQ.Export.Excel.ThermalWorkbook.USheet);
                    int row = 4;
                    while (ws.Cell(row, 3).GetString() != "Bac acier") row++;
                    ws.Cell(row, 6).SetValue("0,35");
                    ws.Cell(row, 7).SetValue("Fiche fabricant");
                    ws.Cell(row, 8).SetValue("Oui");
                    var c = wb.Worksheet(DanCI.BOQ.Export.Excel.ThermalWorkbook.ClimateSheet);
                    c.Cell(4, 2).SetValue("Yaoundé");
                    c.Cell(5, 2).SetValue(1500);
                    c.Cell(6, 2).SetValue(26);
                    c.Cell(7, 2).SetValue("beaucoup");
                    wb.Save();
                }
                problems.Clear();
                back = DanCI.BOQ.Export.Excel.ThermalWorkbook.ReadUValues(path, problems, out climate);
                Assert.Single(problems);                           // temperature illisible
                Assert.Equal(0.35m, back.Single(u => u.TypeName == "Bac acier").UUser);
                Assert.True(back.Single(u => u.TypeName == "Bac acier").Verified);
                Assert.Equal(1500m, climate.DegreeDays);
                Assert.Equal("Yaoundé", climate.Site);
                Assert.Null(climate.OutdoorBaseC);

                // Reecriture : la valeur saisie et le climat sont gardes.
                DanCI.BOQ.Export.Excel.ThermalWorkbook.WriteUValues(path, HeatLoss.Types(Items(), back), climate);
                back = DanCI.BOQ.Export.Excel.ThermalWorkbook.ReadUValues(path, null, out climate);
                Assert.Equal(0.35m, back.Single(u => u.TypeName == "Bac acier").UUser);
                Assert.Equal(1500m, climate.DegreeDays);

                HeatLossResult r = HeatLoss.Build(Items(), back, climate, 120);
                string report = System.IO.Path.Combine(dir, "x_Deperditions.xlsx");
                DanCI.BOQ.Export.Excel.ThermalWorkbook.WriteReport(report, r, "Projet test", "test");
                using (var wb = new ClosedXML.Excel.XLWorkbook(report))
                {
                    Assert.Equal(DanCI.BOQ.Export.Excel.ThermalWorkbook.ReportSheets, wb.Worksheets.Select(w => w.Name).ToArray());
                    Assert.Contains("W/K", wb.Worksheet("Lisez-moi").Cell(3, 2).GetString());
                    Assert.Contains(Enumerable.Range(3, 14), r => wb.Worksheet("Lisez-moi").Cell(r, 2).GetString().Contains("kWh/an"));
                }
            }
            finally
            {
                System.IO.Directory.Delete(dir, true);
            }
        }
    }
}

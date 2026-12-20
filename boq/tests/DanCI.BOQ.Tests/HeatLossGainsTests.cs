using System.Collections.Generic;
using System.Linq;
using DanCI.BOQ.Core.Thermal;
using Xunit;

namespace DanCI.BOQ.Tests
{
    /// <summary>0.246.0 : apports internes, inertie et taux d'utilisation des apports (EN ISO 13790).</summary>
    public class HeatLossGainsTests
    {
        private static EnvelopeModel Model()
        {
            var m = new EnvelopeModel();
            m.Items.Add(new EnvelopeItem { ElementId = 1, Kind = EnvelopeKind.Wall, TypeName = "M1", AreaM2 = 100, URevit = 1m });
            m.Items.Add(new EnvelopeItem { ElementId = 2, Kind = EnvelopeKind.Window, TypeName = "F1", AreaM2 = 10, AzimuthDeg = 180, GRevit = 0.5m, URevit = 2m });
            return m;   // H = 100 + 20 = 120 W/K
        }

        private static ClimateInput Climate() => new ClimateInput { DegreeDays = 2000m, Irradiation = { ["Sud"] = 400m } };

        [Fact]
        public void Classes_d_inertie_normalisees()
        {
            Assert.Equal(165000m, HeatLoss.InertiaCmOf("Moyenne"));
            Assert.Equal(370000m, HeatLoss.InertiaCmOf("tres lourde"));
            Assert.Null(HeatLoss.InertiaCmOf(""));
            Assert.Null(HeatLoss.InertiaCmOf("Granit"));
            Assert.Equal(1m, HeatLoss.UtilizationFactor(0, 2));
            Assert.Equal(System.Math.Round((decimal)(2.0 / 3.0), 3), HeatLoss.UtilizationFactor(1, 2));
            Assert.True(HeatLoss.UtilizationFactor(0.2, 3) > 0.99m);
            Assert.True(HeatLoss.UtilizationFactor(3, 3) < 0.34m);
        }

        [Fact]
        public void Sans_saisie_le_besoin_ne_change_pas()
        {
            HeatLossResult r = HeatLoss.Build(Model(), null, null, null, Climate(), 100);
            Assert.Equal(120m, r.TotalWPerK);
            Assert.Equal(5760m, r.KWhPerYear);              // 120 × 2000 × 24 / 1000
            Assert.Equal(2000m, r.SolarKWh);                // 10 × 0,5 × 400
            Assert.Null(r.InternalKWh);
            Assert.Null(r.Utilization);
            Assert.Equal(3760m, r.NeedKWh);                 // comme en 0.245.0
            Assert.Contains("non saisis", r.InternalMissing);
        }

        [Fact]
        public void Apports_internes_et_inertie()
        {
            ClimateInput c = Climate();
            c.InternalGainsWPerM2 = 5m; c.SeasonDays = 200m; c.InertiaClass = "Moyenne";
            HeatLossResult r = HeatLoss.Build(Model(), null, null, null, c, 100);
            Assert.Equal(2400m, r.InternalKWh);             // 5 × 100 × 200 × 24 / 1000
            Assert.Equal(4400m, r.GainsKWh);
            Assert.Equal(38.2m, r.TimeConstantH);           // 165000 × 100 / 3600 / 120
            decimal eta = HeatLoss.UtilizationFactor(4400.0 / 5760.0, 1.0 + 38.2 / 15.0);
            Assert.Equal(eta, r.Utilization);
            Assert.True(eta < 1m && eta > 0.5m);
            Assert.Equal(System.Math.Max(0m, System.Math.Round(5760m - eta * 4400m, 0)), r.NeedKWh);

            c.Cooling = true;
            HeatLossResult cool = HeatLoss.Build(Model(), null, null, null, c, 100);
            Assert.Null(cool.Utilization);
            Assert.Equal(5760m + 4400m, cool.NeedKWh);
        }

        [Fact]
        public void Classeur_climat_apports_internes_aller_retour()
        {
            string dir = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "danci_heat3_" + System.Guid.NewGuid().ToString("N"));
            System.IO.Directory.CreateDirectory(dir);
            try
            {
                EnvelopeModel model = Model();
                string path = System.IO.Path.Combine(dir, "x_DanCI_Coefficients_U.xlsx");
                ClimateInput c = Climate();
                c.InternalGainsWPerM2 = 4m; c.SeasonDays = 180m; c.InertiaClass = "Lourde";
                DanCI.BOQ.Export.Excel.ThermalWorkbook.WriteUValues(path, HeatLoss.Types(model.Items, null), null, model.Junctions, null, c);
                var problems = new List<string>();
                DanCI.BOQ.Export.Excel.ThermalWorkbook.ReadUValues(path, problems, out ClimateInput back, out _, out _);
                Assert.Empty(problems);
                Assert.Equal(4m, back.InternalGainsWPerM2);
                Assert.Equal(180m, back.SeasonDays);
                Assert.Equal("Lourde", back.InertiaClass);
                Assert.Equal(400m, back.Irradiation["Sud"]);

                using (var wb = new ClosedXML.Excel.XLWorkbook(path))
                {
                    var ws = wb.Worksheet(DanCI.BOQ.Export.Excel.ThermalWorkbook.ClimateSheet);
                    for (int r = 4; r <= 30; r++) if (ws.Cell(r, 1).GetString().StartsWith("Inertie")) ws.Cell(r, 2).SetValue("Béton");
                    wb.Save();
                }
                DanCI.BOQ.Export.Excel.ThermalWorkbook.ReadUValues(path, problems, out back, out _, out _);
                Assert.Single(problems);
                Assert.Equal(string.Empty, back.InertiaClass);

                HeatLossResult r2 = HeatLoss.Build(model, null, null, null, c, 100);
                string report = System.IO.Path.Combine(dir, "x_Deperditions.xlsx");
                DanCI.BOQ.Export.Excel.ThermalWorkbook.WriteReport(report, r2, "Projet test", "test");
                using (var wb = new ClosedXML.Excel.XLWorkbook(report))
                {
                    var ws = wb.Worksheet(DanCI.BOQ.Export.Excel.ThermalWorkbook.ReportSheets[0]);
                    var labels = Enumerable.Range(3, 20).Select(i => ws.Cell(i, 1).GetString()).ToList();
                    Assert.Contains("Apports internes", labels);
                    Assert.Contains("Taux d'utilisation des apports η", labels);
                }
            }
            finally
            {
                System.IO.Directory.Delete(dir, true);
            }
        }
    }
}

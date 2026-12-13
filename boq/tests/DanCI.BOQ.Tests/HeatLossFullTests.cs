using System.Collections.Generic;
using System.Linq;
using DanCI.BOQ.Core.Thermal;
using Xunit;

namespace DanCI.BOQ.Tests
{
    /// <summary>0.245.0 : U par les couches, ponts thermiques, renouvellement d'air, apports solaires.</summary>
    public class HeatLossFullTests
    {
        private static EnvelopeModel Model()
        {
            var m = new EnvelopeModel { VolumeM3 = 300, VolumeSource = "test" };
            m.Items.Add(new EnvelopeItem
            {
                ElementId = 1, Kind = EnvelopeKind.Wall, TypeName = "Parpaing enduit", Level = "RDC", AreaM2 = 100,
                Layers = new List<EnvelopeLayer>
                {
                    new EnvelopeLayer { Material = "Enduit ciment", ThicknessM = 0.015 },
                    new EnvelopeLayer { Material = "Parpaing creux", ThicknessM = 0.20 },
                    new EnvelopeLayer { Material = "Enduit ciment", ThicknessM = 0.015 }
                }
            });
            m.Items.Add(new EnvelopeItem
            {
                ElementId = 2, Kind = EnvelopeKind.Roof, TypeName = "Dalle mystère", Level = "R+1", AreaM2 = 50,
                Layers = new List<EnvelopeLayer> { new EnvelopeLayer { Material = "Matériau XYZ", ThicknessM = 0.2 } }
            });
            m.Items.Add(new EnvelopeItem { ElementId = 3, Kind = EnvelopeKind.Window, TypeName = "F1", AreaM2 = 2, WidthM = 1, HeightM = 2, AzimuthDeg = 182, GRevit = 0.6m, URevit = 5.8m });
            m.Items.Add(new EnvelopeItem { ElementId = 4, Kind = EnvelopeKind.Window, TypeName = "F2", AreaM2 = 1, WidthM = 1, HeightM = 1, AzimuthDeg = 3, URevit = 5.8m });
            m.Junctions.Add(new ThermalJunction { Kind = JunctionKind.Openings, LengthM = 10, Source = "test" });
            m.Junctions.Add(new ThermalJunction { Kind = JunctionKind.GroundFloor, LengthM = 40, Source = "test" });
            return m;
        }

        [Fact]
        public void Valeurs_normalisees_reconnues_par_le_nom()
        {
            Assert.Equal(0.90m, ThermalLambdas.Default("Parpaing creux 20").Value.Lambda);
            Assert.Equal(1.0m, ThermalLambdas.Default("Enduit ciment").Value.Lambda);
            Assert.Equal(0.16m, ThermalLambdas.Default("Béton cellulaire").Value.Lambda);   // avant « béton »
            Assert.Equal(2.5m, ThermalLambdas.Default("Béton armé").Value.Lambda);
            Assert.Equal(0.035m, ThermalLambdas.Default("Isolant XPS").Value.Lambda);
            Assert.Null(ThermalLambdas.Default("Matériau XYZ"));
            Assert.True(ThermalLambdas.IsAirGap("Lame d'air"));
            Assert.Null(ThermalLambdas.Default("Purple"));                                 // « pur » seulement en mot entier
        }

        [Fact]
        public void U_par_les_couches_EN_ISO_6946()
        {
            HeatLossResult r = HeatLoss.Build(Model(), null, null, null, null);
            HeatLossLine wall = r.Lines.Single(l => l.Item.ElementId == 1);
            // R = 0,13 + 0,015/1 + 0,20/0,90 + 0,015/1 + 0,04 = 0,4222… → U = 2,368
            Assert.Equal(HeatLoss.FromLayers, wall.UOrigin);
            Assert.Equal(System.Math.Round(1m / (0.13m + 0.015m + 0.20m / 0.90m + 0.015m + 0.04m), 3), wall.U);
            Assert.False(wall.Verified);
            HeatLossLine roof = r.Lines.Single(l => l.Item.ElementId == 2);
            Assert.Equal(HeatLossState.NoU, roof.State);                    // λ inconnu : rien d'invente
            Assert.Contains("Matériau XYZ", roof.UDetail);

            // λ saisi par l'utilisateur : passe avant tout, et rend la paroi comptable.
            var lambdas = new List<MaterialLambda> { new MaterialLambda { Name = "Matériau XYZ", LambdaUser = 2.0m, Verified = true } };
            r = HeatLoss.Build(Model(), null, lambdas, null, null);
            roof = r.Lines.Single(l => l.Item.ElementId == 2);
            Assert.Equal(System.Math.Round(1m / (0.10m + 0.2m / 2.0m + 0.04m), 3), roof.U);
            Assert.True(roof.Verified);
        }

        [Fact]
        public void Ponts_thermiques_air_et_soleil()
        {
            var climate = new ClimateInput { DegreeDays = 1000m, AirChangesPerHour = 0.5m, ShadingFactor = 0.8m };
            climate.Irradiation["Sud"] = 400m;
            var psis = new List<JunctionPsi> { new JunctionPsi { Kind = JunctionKind.GroundFloor, PsiUser = 0.6m } };
            HeatLossResult r = HeatLoss.Build(Model(), null, null, psis, climate, 100);
            Assert.Equal(24m, r.BridgesWPerK);                               // 40 × 0,6 ; tour des fenêtres sans ψ
            Assert.Equal(1, r.MissingPsi);
            Assert.Equal(System.Math.Round(0.34m * 0.5m * 300m, 2), r.AirWPerK);
            Assert.Equal(r.TransmissionWPerK + 24m + r.AirWPerK.Value, r.TotalWPerK);
            Assert.Equal(System.Math.Round(r.TotalWPerK * 1000m * 24m / 1000m, 0), r.KWhPerYear);

            SolarLine south = r.Solar.Single(s => s.Item.ElementId == 3);
            Assert.Equal("Sud", south.Orientation);
            Assert.Equal(System.Math.Round(2m * 0.6m * 0.8m * 400m, 1), south.KWh);
            SolarLine north = r.Solar.Single(s => s.Item.ElementId == 4);
            Assert.Equal("Nord", north.Orientation);
            Assert.Null(north.KWh);                                          // pas de g
            Assert.Equal(384m, r.SolarKWh);
            Assert.Equal(r.KWhPerYear.Value - 384m, r.NeedKWh);              // chauffage

            climate.Cooling = true;
            r = HeatLoss.Build(Model(), null, null, psis, climate, 100);
            Assert.Equal(r.KWhPerYear.Value + 384m, r.NeedKWh);              // climatisation
            Assert.Equal("Est", HeatLoss.OrientationOf(95));
            Assert.Equal("Nord-Ouest", HeatLoss.OrientationOf(-40));
        }

        [Fact]
        public void Classeur_thermique_complet_aller_retour()
        {
            string dir = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "danci_heat2_" + System.Guid.NewGuid().ToString("N"));
            System.IO.Directory.CreateDirectory(dir);
            try
            {
                EnvelopeModel model = Model();
                List<MaterialLambda> lambdas = ThermalLambdas.Materials(model.Items, null);
                Assert.Equal(3, lambdas.Count);
                Assert.Equal(0.90m, lambdas.Single(l => l.Name == "Parpaing creux").LambdaDefault);
                Assert.Null(lambdas.Single(l => l.Name == "Matériau XYZ").LambdaDefault);
                var byName = lambdas.ToDictionary(m => m.Name, m => m);
                string path = System.IO.Path.Combine(dir, "x_DanCI_Coefficients_U.xlsx");
                DanCI.BOQ.Export.Excel.ThermalWorkbook.WriteUValues(path, HeatLoss.Types(model.Items, null, byName), lambdas, model.Junctions, null, null);

                using (var wb = new ClosedXML.Excel.XLWorkbook(path))
                {
                    var lw = wb.Worksheet(DanCI.BOQ.Export.Excel.ThermalWorkbook.LambdaSheet);
                    int row = 4; while (lw.Cell(row, 1).GetString() != "Matériau XYZ") row++;
                    lw.Cell(row, 6).SetValue(1.5);
                    var pw = wb.Worksheet(DanCI.BOQ.Export.Excel.ThermalWorkbook.PsiSheet);
                    row = 4; while (pw.Cell(row, 1).GetString() != HeatLoss.JunctionLabel(JunctionKind.Openings)) row++;
                    Assert.Equal(10.0, pw.Cell(row, 2).GetDouble());
                    pw.Cell(row, 4).SetValue("0,1");
                    var c = wb.Worksheet(DanCI.BOQ.Export.Excel.ThermalWorkbook.ClimateSheet);
                    for (int r = 4; r <= 30; r++)
                    {
                        string label = c.Cell(r, 1).GetString();
                        if (label.StartsWith("Mode")) c.Cell(r, 2).SetValue("Climatisation");
                        if (label.StartsWith("Renouvellement")) c.Cell(r, 2).SetValue(1);
                        if (label.StartsWith("Ensoleillement Sud (")) c.Cell(r, 2).SetValue(500);
                        if (label.StartsWith("Degrés-jours")) c.Cell(r, 2).SetValue(800);
                    }
                    var uw = wb.Worksheet(DanCI.BOQ.Export.Excel.ThermalWorkbook.USheet);
                    row = 4; while (uw.Cell(row, 3).GetString() != "F2") row++;
                    uw.Cell(row, DanCI.BOQ.Export.Excel.ThermalWorkbook.GUserColumn).SetValue(0.5);
                    wb.Save();
                }
                var problems = new List<string>();
                var values = DanCI.BOQ.Export.Excel.ThermalWorkbook.ReadUValues(path, problems, out ClimateInput climate, out List<MaterialLambda> back, out List<JunctionPsi> psis);
                Assert.Empty(problems);
                Assert.Equal(1.5m, back.Single(l => l.Name == "Matériau XYZ").LambdaUser);
                Assert.Equal(0.1m, psis.Single(p => p.Kind == JunctionKind.Openings).PsiUser);
                Assert.True(climate.Cooling);
                Assert.Equal(1m, climate.AirChangesPerHour);
                Assert.Equal(500m, climate.Irradiation["Sud"]);
                Assert.Equal(0.5m, values.Single(v => v.TypeName == "F2").GUser);

                HeatLossResult r2 = HeatLoss.Build(model, values, ThermalLambdas.Materials(model.Items, back), psis, climate, 100);
                Assert.Equal(0, r2.NoULines);
                Assert.Equal(1m, r2.BridgesWPerK);
                Assert.Equal(2, r2.Solar.Count(s => s.KWh.HasValue) + r2.Solar.Count(s => s.Orientation == "Nord" && !s.KWh.HasValue));

                // Reecriture : les saisies sont gardees.
                DanCI.BOQ.Export.Excel.ThermalWorkbook.WriteUValues(path, HeatLoss.Types(model.Items, values, byName),
                    ThermalLambdas.Materials(model.Items, back), model.Junctions, psis, climate);
                DanCI.BOQ.Export.Excel.ThermalWorkbook.ReadUValues(path, null, out climate, out back, out psis);
                Assert.Equal(1.5m, back.Single(l => l.Name == "Matériau XYZ").LambdaUser);
                Assert.Equal(0.1m, psis.Single(p => p.Kind == JunctionKind.Openings).PsiUser);
                Assert.Equal(500m, climate.Irradiation["Sud"]);

                string report = System.IO.Path.Combine(dir, "x_Deperditions.xlsx");
                DanCI.BOQ.Export.Excel.ThermalWorkbook.WriteReport(report, r2, "Projet test", "test");
                using (var wb = new ClosedXML.Excel.XLWorkbook(report))
                    Assert.Equal(DanCI.BOQ.Export.Excel.ThermalWorkbook.ReportSheets, wb.Worksheets.Select(w => w.Name).ToArray());
            }
            finally
            {
                System.IO.Directory.Delete(dir, true);
            }
        }
    }
}

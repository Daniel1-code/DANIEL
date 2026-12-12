using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using ClosedXML.Excel;
using DanCI.BOQ.Core.Extraction;
using DanCI.BOQ.Core.Model;
using DanCI.BOQ.Core.Reinforcement;
using DanCI.BOQ.Export;
using DanCI.BOQ.Export.Excel;
using Xunit;

namespace DanCI.BOQ.Tests
{
    /// <summary>0.228.0 : ferraillage reel (nomenclature d'aciers faconnes).</summary>
    public class BarScheduleTests
    {
        private static ElementQuantity Bar(long id, long host, string mark, int dia, int count, double barLength, string level = "RDC",
            double? min = null, double? max = null)
        {
            double total = barLength * count;
            var q = new ElementQuantity
            {
                ElementId = id,
                Category = "OST_Rebar",
                Kind = QuantityKinds.Reinforcement,
                Unit = BoqUnit.Kilogram,
                Level = level,
                MethodCode = "TOTAL_LENGTH_X_HA_MASS",
                Value = total * BarSchedule.KgPerMeter(dia)
            };
            q.Parameters["DiametreMm"] = dia.ToString();
            q.Parameters["NbBarres"] = count.ToString();
            q.Parameters["LongueurTotaleM"] = total.ToString(System.Globalization.CultureInfo.InvariantCulture);
            q.Parameters["LongueurBarreM"] = barLength.ToString(System.Globalization.CultureInfo.InvariantCulture);
            if (min.HasValue) q.Parameters["LongueurMinM"] = min.Value.ToString(System.Globalization.CultureInfo.InvariantCulture);
            if (max.HasValue) q.Parameters["LongueurMaxM"] = max.Value.ToString(System.Globalization.CultureInfo.InvariantCulture);
            q.Parameters["HoteId"] = host.ToString();
            q.Parameters["HoteCategorie"] = "Poteaux porteurs";
            q.Parameters["HoteLibelle"] = "Poteau 30x30 (P" + host + ")";
            if (mark != null) q.Parameters["Repere"] = mark;
            q.Parameters["Forme"] = "M_00";
            q.Parameters["Cotes"] = "A=" + (int)(barLength * 1000);
            q.Parameters["Trace"] = "0,0 " + (int)(barLength * 1000) + ",0";
            return q;
        }

        private static ElementQuantity Concrete(long id, double m3) => new ElementQuantity
        {
            ElementId = id, Category = "OST_StructuralColumns", Kind = QuantityKinds.ConcreteVolume, Unit = BoqUnit.CubicMeter, Value = m3, Level = "RDC"
        };

        [Fact]
        public void Nomenclature_par_element_recap_par_diametre_et_ratio_reel()
        {
            var q = new List<ElementQuantity>
            {
                Concrete(1, 0.27),
                Bar(10, 1, "2", 12, 4, 3.2),
                Bar(11, 1, "10", 12, 4, 3.2),
                Bar(12, 1, "1", 8, 20, 1.1),
                Bar(20, 2, null, 10, 6, 4.0, "Étage 1"),
                new ElementQuantity { ElementId = 3, Kind = QuantityKinds.Reinforcement, MethodCode = RebarRatioRule.MethodCode, Value = 50, Category = "OST_Floors" }
            };
            BarScheduleResult r = BarSchedule.Build(q, new[] { "RDC", "Étage 1" });

            Assert.Equal(2, r.Hosts.Count);
            BarHost p1 = r.Hosts[0];
            Assert.Equal("RDC", p1.Level);
            Assert.Equal(new[] { "1", "2", "10" }, p1.Bars.Select(b => b.Mark).ToArray());   // tri naturel
            double kg1 = 8 * 3.2 * 0.888 + 20 * 1.1 * 0.395;
            Assert.Equal(kg1, p1.MassKg, 6);
            Assert.Equal(kg1 / 0.27, p1.RatioKgM3.Value, 6);
            Assert.Null(r.Hosts[1].RatioKgM3);                                                 // beton non metre

            Assert.Equal(new[] { 8, 10, 12 }, r.ByDiameter.Select(d => d.DiameterMm).ToArray());
            Assert.Equal(8, r.ByDiameter.Single(d => d.DiameterMm == 12).Bars);
            Assert.Equal(1, r.EstimatedHosts);
            Assert.Equal(50, r.EstimatedMassKg, 6);
            Assert.Contains(r.Items, i => i.Problems.Contains("Sans repère"));
            Assert.Equal(new[] { "RDC", "Étage 1" }, r.ByLevel.Select(l => l.Level).ToArray());
            // Memes masses que le metre.
            Assert.Equal(q.Where(BarSchedule.IsModelled).Sum(x => x.Value), r.BarMassKg, 6);
        }

        [Fact]
        public void Commande_en_barres_de_12_m_decoupe_optimisee()
        {
            // 3 barres de 8 m + 3 barres de 4 m : 3 barres de 12 m, zero chute.
            var items = new List<BarItem>
            {
                new BarItem { DiameterMm = 12, Count = 3, BarLengthM = 8 },
                new BarItem { DiameterMm = 12, Count = 3, BarLengthM = 4 }
            };
            BarSchedule.Order(items, 12, out int stock, out double cut, out int longBars);
            Assert.Equal(3, stock);
            Assert.Equal(36, cut, 6);
            Assert.Equal(0, longBars);

            // Une barre de 14 m : 1 barre entiere + 2 m dans une autre ; signalee (recouvrement).
            BarSchedule.Order(new List<BarItem> { new BarItem { DiameterMm = 16, Count = 1, BarLengthM = 14 } }, 12, out stock, out cut, out longBars);
            Assert.Equal(2, stock);
            Assert.Equal(1, longBars);
        }

        [Fact]
        public void Croquis_cadre_et_barre_coudee()
        {
            // Cadre 240 x 240 (lu debout) : quatre parties de 240 mm, toutes cotees.
            BarShape frame = BarShape.Parse("0,0 0,240 240,240 240,0 0,0");
            Assert.Equal(4, frame.Segments.Count);
            Assert.All(frame.Segments, x => Assert.Equal(240, x.LengthMm, 6));
            Assert.All(frame.Segments, x => Assert.True(x.Labelled));
            // Barre en U lue a la verticale : remise a l'horizontale, longueurs inchangees, points alignes fusionnes.
            BarShape u = BarShape.Parse("0,0 300,0 300,4500 300,9000 0,9000");
            Assert.Equal(3, u.Segments.Count);
            Assert.Equal(9300 + 300, u.DevelopedMm, 6);
            Assert.True(u.MaxX - u.MinX > u.MaxY - u.MinY);
            Assert.Null(BarShape.Parse("pas une forme"));
            Assert.Null(BarShape.Parse("0,0"));
            // Image PNG valide (signature et dimensions).
            byte[] png = BarShapeImage.Png(u, 440, 132);
            Assert.Equal(new byte[] { 137, 80, 78, 71, 13, 10, 26, 10 }, png.Take(8).ToArray());
            Assert.Equal(440, (png[16] << 24) | (png[17] << 16) | (png[18] << 8) | png[19]);
        }

        [Fact]
        public void Longueur_variable_moyenne_et_signalee()
        {
            BarScheduleResult r = BarSchedule.Build(new[] { Bar(1, 5, "3", 10, 10, 2.0, min: 1.5, max: 2.5) });
            BarItem b = r.Items.Single();
            Assert.True(b.VariableLength);
            Assert.Equal(2.0, b.BarLengthM, 6);
            Assert.Contains("Longueur variable (moyenne utilisée)", b.Problems);
        }

        [Fact]
        public void Classeur_ferraillage_feuilles_et_totaux()
        {
            ExportContext ctx = ExportTests.Context();
            ctx.LevelOrder = new[] { "RDC" };
            ctx.Quantities = new[] { Concrete(1, 0.27), Bar(10, 1, "1", 12, 4, 3.2), Bar(11, 1, "2", 8, 20, 1.1) };
            Assert.True(BarScheduleWorkbook.CanWrite(ctx));
            string path = Path.Combine(Path.GetTempPath(), "danci-ferraillage-" + Guid.NewGuid().ToString("N") + ".xlsx");
            try
            {
                BarScheduleWorkbook.Write(ctx, path);
                using (var wb = new XLWorkbook(path))
                {
                    Assert.Equal(BarScheduleWorkbook.SheetNames, wb.Worksheets.Select(w => w.Name).ToArray());
                    IXLWorksheet n = wb.Worksheet("Nomenclature");
                    Assert.Contains(n.RowsUsed(), row => row.Cell(1).GetString().Contains("Poteau 30x30 (P1)"));
                    Assert.Contains(n.RowsUsed(), row => row.Cell(1).GetString() == "1" && row.Cell(4).GetDouble() == 12 && row.Cell(5).GetDouble() == 4);
                    Assert.True(n.Pictures.Count >= 1);   // croquis de faconnage (0.229.0)
                    IXLWorksheet d = wb.Worksheet("Récap par diamètre");
                    Assert.Contains(d.RowsUsed(), row => row.Cell(1).GetString() == "HA12" && Math.Abs(row.Cell(5).GetDouble() - 4 * 3.2 * 0.888) < 1e-6);
                }
            }
            finally
            {
                if (File.Exists(path)) File.Delete(path);
            }
            ctx.Quantities = new[] { Concrete(1, 0.27) };
            Assert.False(BarScheduleWorkbook.CanWrite(ctx));
        }
    }
}

using System;
using System.IO;
using System.Linq;
using System.Text.Json;
using ClosedXML.Excel;
using DanCI.BOQ.Core.Model;
using DanCI.BOQ.Export;
using DanCI.BOQ.Export.Viewer3D;
using Xunit;

namespace DanCI.BOQ.Tests
{
    public class Viewer3DTests
    {
        private static readonly string[] Levels = { "Fondation", "RDC", "Étage 1", "Toiture" };

        /// <summary>Devis d'essai + formes : chaque element est une boite rangee par niveau (l'element 6000 n'a pas de forme).</summary>
        internal static ExportContext Context()
        {
            ExportContext ctx = LevelBreakdownTests.Context();
            ctx.LevelOrder = Levels;
            ctx.LevelElevations = new System.Collections.Generic.Dictionary<string, double> { ["Fondation"] = -1.5, ["RDC"] = 0, ["Étage 1"] = 3.2, ["Toiture"] = 6.4 };
            var geo = new ModelGeometry();
            int n = 0;
            foreach (ElementQuantity q in ctx.Quantities)
            {
                if (q.ElementId == 6000) continue;
                int lv = Math.Max(0, Array.IndexOf(Levels, q.Level));
                double z = lv * 3.2 - 1.5;
                double x = (n % 8) * 2.5, y = (n / 8 % 4) * 3.0;
                var g = new ElementGeometry { Key = ModelGeometry.KeyOf(q), Color = q.ElementId >= 1000 && q.ElementId < 2000 ? "#B04A3A" : "#B4B4B4" };
                if (q.Category == "OST_Walls") g.AddBox(0, -0.1, z, 18, 0.1, z + 3);
                else if (q.ElementId >= 1000 && q.ElementId < 2000) g.AddBox(x + 0.1, y + 0.1, z + 0.2, x + 0.15, y + 0.15, z + 2.8);
                else g.AddBox(x, y, z, x + 0.3, y + 0.3, z + 3.0);
                geo.Add(g);
                n++;
            }
            ctx.Geometry = geo;
            return ctx;
        }

        /// <summary>Petit immeuble R+2 de demonstration (fichier d'exemple) : poteaux, poutres, dalles, murs.</summary>
        internal static ExportContext Demo()
        {
            ExportContext baseCtx = ExportTests.Context(false);
            string[] lv = { "RDC", "Étage 1", "Étage 2" };
            var q = new System.Collections.Generic.List<ElementQuantity>();
            var geo = new ModelGeometry();
            long id = 1;
            void Add(ElementQuantity e, string color, double x0, double y0, double z0, double x1, double y1, double z1)
            {
                e.ElementId = id++;
                q.Add(e);
                var g = new ElementGeometry { Key = ModelGeometry.KeyOf(e), Color = color };
                g.AddBox(x0, y0, z0, x1, y1, z1);
                geo.Add(g);
            }
            for (int l = 0; l < 3; l++)
            {
                double z = l * 3.2;
                for (int i = 0; i < 4; i++)
                for (int j = 0; j < 3; j++)
                {
                    double x = i * 5.0, y = j * 4.5;
                    var c = TestData.Concrete(0, 0.3 * 0.3 * 2.95); c.Level = lv[l]; c.CategoryLabel = "Poteaux"; c.Family = "Poteau béton"; c.TypeName = "30x30";
                    Add(c, "#B9B4AA", x - 0.15, y - 0.15, z, x + 0.15, y + 0.15, z + 2.95);
                }
                for (int j = 0; j < 3; j++)
                {
                    var b = TestData.Concrete(0, 0.2 * 0.4 * 15, "OST_StructuralFraming"); b.Level = lv[l]; b.CategoryLabel = "Poutres"; b.TypeName = "Poutre 20x40";
                    Add(b, "#A8A39A", -0.15, j * 4.5 - 0.1, z + 2.75, 15.15, j * 4.5 + 0.1, z + 3.15);
                }
                var s2 = TestData.Concrete(0, 15.3 * 9.3 * 0.15, "OST_StructuralFraming"); s2.Level = lv[l]; s2.CategoryLabel = "Sols"; s2.TypeName = "Dalle 15 cm";
                Add(s2, "#CFCBC2", -0.3, -0.3, z + 3.0, 15.3, 9.3, z + 3.15);
                var w1 = new ElementQuantity { Kind = "Maconnerie", Category = "OST_Walls", CategoryLabel = "Murs", TypeName = "Bloc 20", Value = 15 * 2.75, Unit = BoqUnit.SquareMeter, Level = lv[l] };
                Add(w1, "#E3D9C6", 0.15, -0.1, z, 4.85, 0.1, z + 2.75);
                var w2 = new ElementQuantity { Kind = "Maconnerie", Category = "OST_Walls", CategoryLabel = "Murs", TypeName = "Bloc 20", Value = 9 * 2.75, Unit = BoqUnit.SquareMeter, Level = lv[l] };
                Add(w2, "#E3D9C6", 14.9, 0.15, z, 15.1, 8.85, z + 2.75);
                var w3 = new ElementQuantity { Kind = "Maconnerie", Category = "OST_Walls", CategoryLabel = "Murs", TypeName = "Bloc 20", Value = 9 * 2.75, Unit = BoqUnit.SquareMeter, Level = lv[l] };
                Add(w3, "#E3D9C6", 5.15, 8.9, z, 9.85, 9.1, z + 2.75);
            }
            BoqResult boq = new DanCI.BOQ.Core.Engine.BoqEngine().Build(q, baseCtx.Configuration);
            return new ExportContext
            {
                Project = new ProjectInfo { Name = "Immeuble R+2 — démonstration", Client = "Exemple", Location = "Kinshasa" },
                Boq = boq, Configuration = baseCtx.Configuration, Quantities = q, Geometry = geo,
                LevelOrder = lv, LevelElevations = new System.Collections.Generic.Dictionary<string, double> { ["RDC"] = 0, ["Étage 1"] = 3.2, ["Étage 2"] = 6.4 }
            };
        }

        private static JsonDocument Payload(ExportContext ctx) => JsonDocument.Parse(BoqViewer3DWriter.PayloadJson(ctx));

        [Fact]
        public void Chaque_ligne_renvoie_exactement_aux_elements_dessines()
        {
            ExportContext ctx = Context();
            using (JsonDocument doc = Payload(ctx))
            {
                JsonElement root = doc.RootElement;
                JsonElement[] el = root.GetProperty("el").EnumerateArray().ToArray();
                JsonElement[] lines = root.GetProperty("lines").EnumerateArray().ToArray();
                Assert.Equal(ctx.Boq.AllLines.Count(), lines.Length);
                foreach (JsonElement l in lines)
                {
                    BoqLine line = ctx.Boq.AllLines.Single(x => x.Code == l.GetProperty("c").GetString());
                    var expected = line.Contributions.Where(c => ctx.Geometry.Elements.ContainsKey(ModelGeometry.KeyOf(c.Element)))
                        .Select(c => c.Element.ElementId).Distinct().OrderBy(x => x).ToArray();
                    var actual = l.GetProperty("e").EnumerateArray().Select(i => el[i.GetInt32()][8].GetInt64()).OrderBy(x => x).ToArray();
                    Assert.Equal(expected, actual);
                }
                // L'element sans forme (6000) n'est pas dans la maquette, et il est compte comme tel.
                Assert.DoesNotContain(el, e => e[8].GetInt64() == 6000);
                Assert.True(root.GetProperty("noShape").GetInt32() >= 1);
            }
        }

        [Fact]
        public void Formes_restituees_a_la_precision_de_la_quantification()
        {
            ExportContext ctx = Context();
            using (JsonDocument doc = Payload(ctx))
            {
                JsonElement root = doc.RootElement;
                double[] box = root.GetProperty("box").EnumerateArray().Select(x => x.GetDouble()).ToArray();
                ushort[] v = ToU16(root.GetProperty("verts").GetString());
                ushort[] idx = ToU16(root.GetProperty("idx").GetString());
                JsonElement[] el = root.GetProperty("el").EnumerateArray().ToArray();
                int triangles = 0;
                foreach (JsonElement e in el)
                {
                    int v0 = e[0].GetInt32(), vn = e[1].GetInt32(), i0 = e[2].GetInt32(), inn = e[3].GetInt32();
                    Assert.Equal(8, vn);   // une boite : 8 sommets dedoublonnes
                    Assert.Equal(36, inn); // 12 triangles
                    triangles += inn / 3;
                    for (int k = 0; k < inn; k++) Assert.InRange(idx[i0 + k], 0, vn - 1);
                    ElementQuantity q = ctx.Quantities.First(x => x.ElementId == e[8].GetInt64());
                    ElementGeometry g = ctx.Geometry.Elements[ModelGeometry.KeyOf(q)];
                    for (int t = 0; t < 3; t++)
                    {
                        double min = g.Positions.Where((p, i) => i % 3 == t).Min();
                        double back = Enumerable.Range(v0, vn).Select(i => box[t] + v[i * 3 + t] / 65535.0 * box[3 + t]).Min();
                        Assert.InRange(Math.Abs(back - min), 0, box[3 + t] / 65535.0 + 1e-9);
                    }
                }
                Assert.Equal(ctx.Geometry.TriangleCount, triangles);
            }
        }

        private static ushort[] ToU16(string b64)
        {
            byte[] b = Convert.FromBase64String(b64);
            var r = new ushort[b.Length / 2];
            Buffer.BlockCopy(b, 0, r, 0, b.Length);
            return r;
        }

        [Fact]
        public void Page_autonome_sans_ressource_externe_et_script_non_coupe()
        {
            ExportContext ctx = Context();
            ctx.Boq.Lots[0].Lines[0].Designation = "Béton </script><b>test";
            string html = BoqViewer3DWriter.Build(ctx);
            Assert.DoesNotContain("/*__DANCI_DATA__*/", html);
            Assert.DoesNotContain("http://", html);
            Assert.DoesNotContain("https://", html);
            Assert.DoesNotContain("<script src", html);
            Assert.Equal(1, html.Split("</script>").Length - 1); // une seule fermeture : la designation est echappee
            string keep = Environment.GetEnvironmentVariable("DANCI_KEEP_3D");
            if (!string.IsNullOrEmpty(keep)) File.WriteAllText(keep, BoqViewer3DWriter.Build(Demo()));
        }

        [Fact]
        public void Export_complet_avec_maquette_et_liens_Voir_en_3D_dans_Excel()
        {
            ExportContext ctx = Context();
            ctx.Configuration.Settings.Presentation = DanCI.BOQ.Core.Pricing.BoqPresentation.ByLot;
            string dir = Path.Combine(Path.GetTempPath(), "danci3d_" + Guid.NewGuid().ToString("N"));
            try
            {
                ExportResult r = BoqExporter.ExportAll(ctx, dir, "Projet");
                string viewer = Path.Combine(dir, "Projet_BOQ_3D.html");
                Assert.Contains(viewer, r.Files);
                Assert.True(File.Exists(viewer));
                using (var wb = new XLWorkbook(Path.Combine(dir, "Projet_BOQ.xlsx")))
                {
                    IXLWorksheet ws = wb.Worksheet("BOQ");
                    Assert.Equal("Maquette 3D", ws.Cell(5, 8).GetString());
                    var links = ws.Column(8).CellsUsed().Where(c => c.HasHyperlink).ToList();
                    Assert.NotEmpty(links);
                    foreach (IXLCell c in links)
                    {
                        Assert.True(c.GetHyperlink().IsExternal);
                        string target = c.GetHyperlink().ExternalAddress.OriginalString;
                        Assert.StartsWith("Projet_BOQ_3D.html#L=", target);
                        string code = Uri.UnescapeDataString(target.Substring("Projet_BOQ_3D.html#L=".Length).Split('&')[0]);
                        Assert.Equal(code, ws.Cell(c.Address.RowNumber, 1).GetString());
                    }
                    // Une ligne dont tous les elements sont sans forme n'a pas de lien.
                    BoqLine noShape = ctx.Boq.AllLines.FirstOrDefault(l => l.Contributions.All(x => x.Element.ElementId == 6000));
                    if (noShape != null)
                    {
                        IXLCell row = ws.Column(1).CellsUsed().First(c => c.GetString() == noShape.Code);
                        Assert.False(ws.Cell(row.Address.RowNumber, 8).HasHyperlink);
                    }
                }
            }
            finally
            {
                try { Directory.Delete(dir, true); } catch (IOException) { }
            }
        }

        [Fact]
        public void BOQ_par_niveau_lien_avec_le_niveau()
        {
            ExportContext ctx = Context();
            ctx.Configuration.Settings.Presentation = DanCI.BOQ.Core.Pricing.BoqPresentation.ByLevel;
            ctx.Viewer3DFileName = "P_BOQ_3D.html";
            using (var wb = new XLWorkbook())
            {
                BoqWorkbookWriterProxy.Build(wb, ctx);
                IXLWorksheet ws = wb.Worksheet("BOQ");
                var targets = ws.Column(8).CellsUsed().Where(c => c.HasHyperlink).Select(c => c.GetHyperlink().ExternalAddress.OriginalString).ToList();
                Assert.Contains(targets, t => t.Contains("&N=" + Uri.EscapeDataString("Étage 1")));
            }
        }

        [Fact]
        public void Sans_formes_ni_maquette_ni_colonne()
        {
            ExportContext ctx = ExportTests.Context();
            Assert.False(BoqViewer3DWriter.CanWrite(ctx));
            string dir = Path.Combine(Path.GetTempPath(), "danci3d_" + Guid.NewGuid().ToString("N"));
            try
            {
                ExportResult r = BoqExporter.ExportAll(ctx, dir, "P");
                Assert.DoesNotContain(r.Files, f => f.EndsWith("_BOQ_3D.html", StringComparison.Ordinal));
                using (var wb = new XLWorkbook(Path.Combine(dir, "P_BOQ.xlsx")))
                {
                    Assert.True(wb.Worksheet("BOQ").Cell(5, 8).IsEmpty());
                }
            }
            finally
            {
                try { Directory.Delete(dir, true); } catch (IOException) { }
            }
        }
    }

    internal static class BoqWorkbookWriterProxy
    {
        public static void Build(XLWorkbook wb, ExportContext ctx) => DanCI.BOQ.Export.Excel.BoqWorkbookWriter.Build(wb, ctx);
    }
}

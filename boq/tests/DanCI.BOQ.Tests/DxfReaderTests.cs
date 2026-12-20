using System;
using System.IO;
using System.Linq;
using System.Text;
using DanCI.BOQ.Core.Takeoff;
using Xunit;

namespace DanCI.BOQ.Tests
{
    /// <summary>Lecture DXF sans Revit (0.253.0) : unites, calques, polylignes, arcs, blocs, calques caches, espace papier.</summary>
    public class DxfReaderTests
    {
        /// <summary>Construit un DXF ASCII (paires code / valeur).</summary>
        private static string Dxf(int? insUnits, string layers, string blocks, string entities)
        {
            var sb = new StringBuilder();
            sb.Append("0\nSECTION\n2\nHEADER\n9\n$ACADVER\n1\nAC1027\n");
            if (insUnits.HasValue) sb.Append("9\n$INSUNITS\n70\n" + insUnits.Value + "\n");
            sb.Append("0\nENDSEC\n");
            sb.Append("0\nSECTION\n2\nTABLES\n0\nTABLE\n2\nLAYER\n" + layers + "0\nENDTAB\n0\nENDSEC\n");
            sb.Append("0\nSECTION\n2\nBLOCKS\n" + blocks + "0\nENDSEC\n");
            sb.Append("0\nSECTION\n2\nENTITIES\n" + entities + "0\nENDSEC\n0\nEOF\n");
            return sb.ToString().Replace("\n", "\r\n");
        }

        private static string Layer(string name, int flags = 0, int color = 7) => "0\nLAYER\n2\n" + name + "\n70\n" + flags + "\n62\n" + color + "\n";

        private static string Line(string layer, double x0, double y0, double x1, double y1) =>
            FormattableString.Invariant($"0\nLINE\n8\n{layer}\n10\n{x0}\n20\n{y0}\n30\n0\n11\n{x1}\n21\n{y1}\n31\n0\n");

        private static string Rect(string layer, double w, double h, string extra = "") =>
            FormattableString.Invariant($"0\nLWPOLYLINE\n8\n{layer}\n{extra}90\n4\n70\n1\n10\n0\n20\n0\n10\n{w}\n20\n0\n10\n{w}\n20\n{h}\n10\n0\n20\n{h}\n");

        private static PlanDrawing Read(string text, double? unit = null)
        {
            DxfDocument doc = DxfReader.Parse(text, "plan.dxf", out string problem);
            Assert.True(doc != null, problem);
            return DxfReader.ToDrawing(doc, unit ?? doc.UnitToMeters ?? throw new InvalidOperationException("unite"));
        }

        [Fact]
        public void Plan_en_mm_converti_en_metres_par_calque()
        {
            PlanDrawing d = Read(Dxf(4, Layer("MURS") + Layer("SOLS"), "", Line("MURS", 0, 0, 5000, 0) + Rect("SOLS", 4000, 3000)));
            var totals = d.Totals();
            Assert.Equal(5.0, totals.Single(t => t.Layer == "MURS").LengthM, 6);
            PlanLayerTotal sols = totals.Single(t => t.Layer == "SOLS");
            Assert.Equal(12.0, sols.AreaM2, 6);
            Assert.Equal(14.0, sols.LengthM, 6);
            Assert.Equal(1, sols.ClosedShapes);
        }

        [Fact]
        public void Unite_absente_demandee_jamais_supposee()
        {
            DxfDocument doc = DxfReader.Parse(Dxf(null, Layer("A"), "", Line("A", 0, 0, 2500, 0)), "plan.dxf", out _);
            Assert.Null(doc.UnitToMeters);
            Assert.Equal("non précisée", doc.UnitName);
            Assert.Equal(2500, DxfReader.Extent(doc).Width, 6);
            // L'utilisateur choisit le centimetre : 25 m.
            Assert.Equal(25.0, DxfReader.ToDrawing(doc, 0.01).Totals().Single().LengthM, 6);
        }

        [Fact]
        public void Arcs_des_polylignes_bulge_cercles_et_arcs()
        {
            // Disque de rayon 1 m fait de deux demi-cercles (bulge 1), cercle de rayon 2 m, quart d'arc de rayon 1 m.
            string disc = "0\nLWPOLYLINE\n8\nC\n90\n2\n70\n1\n10\n-1\n20\n0\n42\n1\n10\n1\n20\n0\n42\n1\n";
            string circle = "0\nCIRCLE\n8\nD\n10\n10\n20\n10\n40\n2\n";
            string arc = "0\nARC\n8\nE\n10\n0\n20\n0\n40\n1\n50\n0\n51\n90\n";
            PlanDrawing d = Read(Dxf(6, Layer("C") + Layer("D") + Layer("E"), "", disc + circle + arc));
            var t = d.Totals();
            Assert.InRange(t.Single(x => x.Layer == "C").AreaM2, Math.PI * 0.999, Math.PI);
            Assert.InRange(t.Single(x => x.Layer == "D").AreaM2, Math.PI * 4 * 0.999, Math.PI * 4);
            Assert.Equal(Math.PI / 2, t.Single(x => x.Layer == "E").LengthM, 2);
        }

        [Fact]
        public void Blocs_inseres_comptes_tournes_et_calque_0_herite()
        {
            string block = "0\nBLOCK\n8\n0\n2\nPORTE\n70\n0\n10\n0\n20\n0\n" + Line("0", 0, 0, 900, 0) + "0\nENDBLK\n";
            string ins1 = "0\nINSERT\n8\nMENUISERIES\n2\nPORTE\n10\n1000\n20\n0\n";
            string ins2 = "0\nINSERT\n8\nMENUISERIES\n2\nPORTE\n10\n0\n20\n2000\n50\n90\n";
            PlanDrawing d = Read(Dxf(4, Layer("MENUISERIES"), block, ins1 + ins2));
            Assert.Equal(2, d.Blocks.Count);
            Assert.All(d.Blocks, b => Assert.Equal("PORTE", b.Name));
            Assert.Equal("MENUISERIES", d.Layers[d.Blocks[0].Layer]);
            PlanLayerTotal m = d.Totals().Single(x => x.Layer == "MENUISERIES");
            Assert.Equal(2, m.Blocks);
            Assert.Equal(1.8, m.LengthM, 6);
            // Le second bloc tourne de 90 degres : sa ligne part vers le haut.
            PlanPolyline rotated = d.Polylines[1];
            Assert.Equal(0.0, rotated.Points[2], 6);
            Assert.Equal(2.9, rotated.Points[3], 6);
        }

        [Fact]
        public void Calques_geles_ou_eteints_et_espace_papier_ignores()
        {
            string paper = "0\nLINE\n8\nCARTOUCHE\n67\n1\n10\n0\n20\n0\n11\n100\n21\n0\n";
            DxfDocument doc = DxfReader.Parse(Dxf(6, Layer("VU") + Layer("GELE", 1) + Layer("ETEINT", 0, -7) + Layer("CARTOUCHE"), "",
                Line("VU", 0, 0, 1, 0) + Line("GELE", 0, 0, 5, 0) + Line("ETEINT", 0, 0, 7, 0) + paper), "p.dxf", out _);
            PlanDrawing d = DxfReader.ToDrawing(doc, 1);
            Assert.Equal(new[] { "VU" }, d.Layers);
            Assert.Equal(1.0, d.Totals().Single().LengthM, 6);
            Assert.Equal(1, doc.PaperSpaceEntities);
            Assert.Equal(2, doc.HiddenLayerEntities);
        }

        [Fact]
        public void Ancienne_polyligne_avec_sommets()
        {
            string poly = "0\nPOLYLINE\n8\nA\n66\n1\n70\n1\n" +
                          "0\nVERTEX\n8\nA\n10\n0\n20\n0\n0\nVERTEX\n8\nA\n10\n2\n20\n0\n0\nVERTEX\n8\nA\n10\n2\n20\n2\n0\nSEQEND\n8\nA\n";
            PlanDrawing d = Read(Dxf(6, Layer("A"), "", poly + Line("A", 0, 0, 0, 1)));
            Assert.Equal(2, d.Polylines.Count);
            Assert.Equal(2.0, d.Totals().Single().AreaM2, 6);
        }

        [Fact]
        public void Spline_evaluee_par_ses_noeuds()
        {
            // B-spline de degre 1 = polyligne de controle : (0,0) -> (3,0) -> (3,4), longueur 7.
            string spline = "0\nSPLINE\n8\nS\n70\n8\n71\n1\n72\n5\n73\n3\n40\n0\n40\n0\n40\n1\n40\n2\n40\n2\n" +
                            "10\n0\n20\n0\n10\n3\n20\n0\n10\n3\n20\n4\n";
            PlanDrawing d = Read(Dxf(6, Layer("S"), "", spline));
            Assert.Equal(7.0, d.Totals().Single().LengthM, 3);
        }

        [Fact]
        public void Spline_par_points_de_passage_courbe_lisse()
        {
            // Sans noeuds : la courbe passe par les points de passage (codes 11/21).
            string Fit(string layer, params (double X, double Y)[] p) =>
                "0\nSPLINE\n8\n" + layer + "\n70\n8\n71\n3\n74\n" + p.Length + "\n" + string.Concat(p.Select(q => "11\n" + q.X + "\n21\n" + q.Y + "\n"));
            PlanDrawing d = Read(Dxf(6, Layer("DROITE") + Layer("COURBE"), "",
                Fit("DROITE", (0, 0), (1, 0), (3, 0)) + Fit("COURBE", (0, 10), (3, 12), (6, 9), (9, 11))));
            var t = d.Totals().ToDictionary(x => x.Layer);
            Assert.Equal(3.0, t["DROITE"].LengthM, 3);                 // points alignes : reste droite
            Assert.InRange(t["COURBE"].LengthM, 11.80, 11.90);        // lignes brisees = 11,45 ; courbe lisse ~ 11,84
        }

        [Fact]
        public void DWG_et_DXF_binaire_signales_clairement()
        {
            string dir = Path.Combine(Path.GetTempPath(), "danci_dxf_" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(dir);
            try
            {
                string dwg = Path.Combine(dir, "plan.dwg");
                File.WriteAllBytes(dwg, Encoding.ASCII.GetBytes("AC1032\0\0\0\0binaire"));
                Assert.Null(DxfReader.Load(dwg, out string p1));
                Assert.Contains("DWG", p1);
                Assert.Contains("DXF", p1);
                string bin = Path.Combine(dir, "plan.dxf");
                File.WriteAllBytes(bin, Encoding.ASCII.GetBytes("AutoCAD Binary DXF\r\n\u001a\0"));
                Assert.Null(DxfReader.Load(bin, out string p2));
                Assert.Contains("binaire", p2);
                string ok = Path.Combine(dir, "ok.dxf");
                File.WriteAllText(ok, Dxf(4, Layer("Cloisons é"), "", Line("Cloisons é", 0, 0, 1000, 0)), new UTF8Encoding(false));
                DxfDocument doc = DxfReader.Load(ok, out string p3);
                Assert.Null(p3);
                Assert.Equal("Cloisons é", DxfReader.ToDrawing(doc, doc.UnitToMeters.Value).Layers.Single());
            }
            finally { Directory.Delete(dir, true); }
        }

        [Fact]
        public void Pas_de_section_pas_de_dessin()
        {
            Assert.Null(DxfReader.Parse("bonjour", "x.dxf", out string problem));
            Assert.Contains("DXF", problem);
        }
    }
}

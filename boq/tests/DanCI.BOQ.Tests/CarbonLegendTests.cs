using System.Linq;
using DanCI.BOQ.Core.Carbon;
using DanCI.BOQ.Core.Dashboard;
using Xunit;

namespace DanCI.BOQ.Tests
{
    /// <summary>0.240.0 : legende + diagramme du bilan carbone dessines dans Revit (mise en page seulement).</summary>
    public class CarbonLegendTests
    {
        private static CarbonResult Carbon(int lots)
        {
            var r = new CarbonResult { TotalKg = 0m, FloorAreaM2 = 100 };
            for (int i = 1; i <= lots; i++)
            {
                r.ByLot.Add(new CarbonGroup { Key = "L" + i, Label = "Lot " + i, Kg = 1000m * i });
                r.TotalKg += 1000m * i;
            }
            r.ByLevel.Add(new CarbonGroup { Key = "RDC", Label = "RDC", Kg = r.TotalKg });
            return r;
        }

        private static ColoringResult Coloring()
        {
            var c = new ColoringResult();
            c.Legend.Add(("≤ 120 kg", "#22C55E", 10));
            c.Legend.Add(("> 120 kg", "#EF4444", 4));
            c.Legend.Add(("Sans facteur", "#8B5CF6", 2));
            return c;
        }

        [Fact]
        public void Une_pastille_par_classe_avec_la_couleur_de_la_vue_3D()
        {
            CarbonLegendDrawing d = CarbonLegend.Build(Carbon(3), Coloring(), "Projet test");
            var swatches = d.Boxes.Where(b => b.Width == CarbonLegend.SwatchWidth && b.X == 0).ToList();
            Assert.Equal(new[] { "#22C55E", "#EF4444", "#8B5CF6" }, swatches.Select(s => s.Color));
            Assert.Contains(d.Texts, t => t.Text == "Sans facteur");
            Assert.Contains(d.Texts, t => t.Text == "4 élément(s)");
            Assert.Contains(d.Texts, t => t.Style == LegendTextStyle.Title && t.Text == "Bilan carbone");
            Assert.Contains(d.Texts, t => t.Text.StartsWith("Total : 6,0 t CO2e") && t.Text.Contains("kg CO2e/m²"));
        }

        [Fact]
        public void Barres_proportionnelles_la_plus_grande_en_tete()
        {
            CarbonLegendDrawing d = CarbonLegend.Build(Carbon(3), Coloring(), null);
            var bars = d.Boxes.Where(b => b.Color == CarbonLegend.BarColor).ToList();
            Assert.Equal(4, bars.Count); // 3 lots + 1 niveau
            Assert.Equal(CarbonLegend.BarMax, bars[0].Width, 6);
            Assert.Equal(CarbonLegend.BarMax / 3, bars[2].Width, 6);
            Assert.True(bars[0].Y < bars[1].Y && bars[1].Y < bars[2].Y);
            Assert.Contains(d.Texts, t => t.Text == "3,0 t — 50 %");
        }

        [Fact]
        public void Au_dela_de_huit_lots_le_reste_est_regroupe()
        {
            var rows = CarbonLegend.Rows(Carbon(12).ByLot);
            Assert.Equal(CarbonLegend.MaxBars, rows.Count);
            Assert.Equal(CarbonLegend.OtherLabel, rows.Last().Label);
            Assert.Equal(Carbon(12).TotalKg, rows.Sum(r => r.Kg));
        }

        [Fact]
        public void Rien_ne_se_chevauche_verticalement()
        {
            CarbonLegendDrawing d = CarbonLegend.Build(Carbon(12), Coloring(), "P");
            var ys = d.Texts.Where(t => t.X == 0).Select(t => t.Y).ToList();
            Assert.Equal(ys.Count, ys.Distinct().Count());
            Assert.True(d.Height > ys.Max());
        }

        /// <summary>Apercu SVG de la legende (seulement si DANCI_KEEP_LEGEND donne un chemin de fichier).</summary>
        [Fact]
        public void Apercu_svg_si_demande()
        {
            string path = System.Environment.GetEnvironmentVariable("DANCI_KEEP_LEGEND");
            CarbonLegendDrawing d = CarbonLegend.Build(Carbon(5), Coloring(), "Résidence exemple (données de test)");
            var inv = System.Globalization.CultureInfo.InvariantCulture;
            var sb = new System.Text.StringBuilder();
            sb.Append("<svg xmlns='http://www.w3.org/2000/svg' viewBox='-5 -5 ").Append((d.Width + 10).ToString(inv)).Append(' ').Append((d.Height + 10).ToString(inv)).Append("' width='").Append(((d.Width + 10) * 6).ToString(inv)).Append("'><rect x='-5' y='-5' width='100%' height='100%' fill='white'/>");
            foreach (LegendBox b in d.Boxes)
                sb.Append("<rect x='").Append(b.X.ToString(inv)).Append("' y='").Append(b.Y.ToString(inv)).Append("' width='").Append(b.Width.ToString(inv)).Append("' height='").Append(b.Height.ToString(inv)).Append("' fill='").Append(b.Color).Append("' stroke='black' stroke-width='0.15'/>");
            foreach (LegendText t in d.Texts)
            {
                double size = t.Style == LegendTextStyle.Title ? 5 : t.Style == LegendTextStyle.Heading ? 3 : t.Style == LegendTextStyle.Note ? 1.8 : 2.5;
                sb.Append("<text font-family='Arial' font-size='").Append(size.ToString(inv)).Append("' font-weight='").Append(t.Style == LegendTextStyle.Title || t.Style == LegendTextStyle.Heading ? "bold" : "normal")
                  .Append("' x='").Append(t.X.ToString(inv)).Append("' y='").Append((t.Y + size * 0.8).ToString(inv)).Append("'>").Append(System.Net.WebUtility.HtmlEncode(t.Text)).Append("</text>");
            }
            sb.Append("</svg>");
            Assert.StartsWith("<svg", sb.ToString());
            if (!string.IsNullOrEmpty(path)) System.IO.File.WriteAllText(path, sb.ToString());
        }

        [Theory]
        [InlineData(20000, 150, 125)]   // batiment de 20 m, legende de 150 mm : 1:125
        [InlineData(3000, 150, 20)]     // petit batiment : 1:20 au minimum
        [InlineData(500000, 150, 500)]  // tres grand : 1:500 au maximum
        [InlineData(0, 150, 100)]       // hauteur inconnue : 1:100
        public void Echelle_de_la_legende_dans_la_3D(double buildingMm, double legendMm, int expected)
        {
            Assert.Equal(expected, CarbonLegend.LegendScale(buildingMm, legendMm));
        }

        [Fact]
        public void Barres_en_caracteres_pleins_proportionnelles()
        {
            Assert.Equal(new string('\u2588', 39), CarbonLegend.Blocks(70, 2.5));
            Assert.Equal(1, CarbonLegend.Blocks(0.1, 2.5).Length);
            Assert.True(CarbonLegend.Blocks(35, 2.5).Length * 2 - CarbonLegend.Blocks(70, 2.5).Length <= 1);
        }

        [Fact]
        public void Nom_de_projet_par_defaut_de_Revit_non_affiche()
        {
            CarbonLegendDrawing d = CarbonLegend.Build(Carbon(2), Coloring(), "Nom du projet");
            Assert.DoesNotContain(d.Texts, t => t.Text == "Nom du projet");
        }

        [Fact]
        public void Masses_en_kg_ou_en_tonnes()
        {
            Assert.Equal("850 kg", CarbonLegend.Tonnes(850m));
            Assert.Equal("12,5 t", CarbonLegend.Tonnes(12500m));
        }
    }
}

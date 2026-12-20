using System.Collections.Generic;
using System.Linq;
using DanCI.BOQ.Core.Model;
using DanCI.BOQ.Core.Pricing;
using DanCI.BOQ.Core.Takeoff;
using Xunit;

namespace DanCI.BOQ.Tests
{
    /// <summary>0.237.0 : metre sur plans PDF ou DWG.</summary>
    public class PlanTakeoffTests
    {
        [Fact]
        public void Polyligne_longueur_surface_et_totaux_par_calque()
        {
            var d = new PlanDrawing { Name = "RDC.dwg" };
            int murs = d.LayerIndex("A-MURS"), portes = d.LayerIndex("A-PORTES");
            Assert.Equal(murs, d.LayerIndex("A-MURS"));
            d.Polylines.Add(new PlanPolyline { Layer = murs, Closed = true, Points = { 0, 0, 10, 0, 10, 8, 0, 8 } });
            d.Polylines.Add(new PlanPolyline { Layer = murs, Points = { 2, 4, 8, 4 } });
            d.Blocks.Add(new PlanBlock { Layer = portes, Name = "P90", X = 3, Y = 0 });
            d.Blocks.Add(new PlanBlock { Layer = portes, Name = "P90", X = 5, Y = 4 });
            var t = d.Totals();
            Assert.Equal(42.0, t[murs].LengthM, 9);   // 36 m de contour + 6 m de cloison
            Assert.Equal(80.0, t[murs].AreaM2, 9);
            Assert.Equal(1, t[murs].ClosedShapes);
            Assert.Equal(2, t[portes].Blocks);
            Assert.Equal(0.0, new PlanPolyline { Points = { 0, 0, 10, 0, 10, 8 } }.Area());
        }

        private static PlanTakeoffReturn Sample() => new PlanTakeoffReturn
        {
            Format = PlanTakeoff.ReturnFormat, Version = 1, Plan = "RDC.pdf",
            Items =
            {
                new PlanTakeoffItem { ArticleCode = "04.01", Designation = "Maçonnerie", Unit = "m²", Quantity = 100.8m, Detail = "36 ml × 2,80 m" },
                new PlanTakeoffItem { ArticleCode = "99.99", Designation = "Article disparu", Lot = "07", Unit = "U", Quantity = 3m },
                new PlanTakeoffItem { Designation = "Clôture", Lot = "09", Unit = "ml", Quantity = 42.5m, UnitPrice = 12m },
                new PlanTakeoffItem { Designation = "Rien", Unit = "ml", Quantity = 0m },
                new PlanTakeoffItem { Designation = "Bizarre", Unit = "brouette", Quantity = 2m }
            }
        };

        [Fact]
        public void Ouvrages_importes_en_lignes_saisies_au_prix_de_l_article()
        {
            var catalog = new List<PlanArticle> { new PlanArticle { Code = "04.01", Lot = "04", Designation = "Maçonnerie d'agglos de 15", Unit = "m²", UnitPrice = 18.5m } };
            PlanImportResult r = PlanTakeoff.ToManualLines(Sample(), catalog, Currency.EUR);
            Assert.Equal(3, r.Lines.Count);
            ManualLine m = r.Lines[0];
            Assert.Equal("04", m.Lot);
            Assert.Equal(BoqUnit.SquareMeter, m.Unit);
            Assert.Equal(100.8m, m.Quantity);
            Assert.Equal(18.5m, m.UnitPrice);
            Assert.Equal(Currency.EUR, m.Currency);
            Assert.Null(m.Code);
            Assert.StartsWith("Maçonnerie d'agglos de 15", m.Designation);
            Assert.True(PlanTakeoff.FromPlan(m, "RDC.pdf"));
            Assert.False(PlanTakeoff.FromPlan(m, "R+1.pdf"));
            Assert.Contains("article 04.01", m.Justification);
            // Article inconnu : garde, sans prix invente.
            Assert.Equal("07", r.Lines[1].Lot);
            Assert.Null(r.Lines[1].UnitPrice);
            Assert.Equal(12m, r.Lines[2].UnitPrice);
            Assert.Equal(2, r.Warnings.Count);
        }

        [Fact]
        public void Lecture_du_fichier_et_page_html()
        {
            string json = PlanTakeoff.ToJson(Sample());
            Assert.NotNull(PlanTakeoff.Read(json, out string p1));
            Assert.Null(PlanTakeoff.Read("{\"format\":\"autre\"}", out string p2));
            Assert.NotNull(p2);
            Assert.Null(PlanTakeoff.Read("pas du json", out string p3));
            Assert.NotNull(p3);

            var d = new PlanDrawing { Name = "a</script>.dwg" };
            d.Polylines.Add(new PlanPolyline { Layer = d.LayerIndex("0"), Points = { 0, 0, 1, 0 } });
            string html = PlanTakeoffPage.Build(new PlanTakeoffPackage { Project = "Essai", Currency = "USD", Drawing = d });
            Assert.DoesNotContain("/*__DANCI_DATA__*/null", html);
            Assert.DoesNotContain("__PDFJS_B64__", html);
            Assert.DoesNotContain("__PDFJS_WORKER_B64__", html);
            Assert.DoesNotContain("a</script>", html);
            Assert.True(html.Length > 1_500_000);
        }
    }
}

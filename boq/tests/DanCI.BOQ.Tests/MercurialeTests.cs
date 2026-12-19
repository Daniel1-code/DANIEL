using System.Linq;
using DanCI.BOQ.Core.Pricing;
using Xunit;

namespace DanCI.BOQ.Tests
{
    /// <summary>0.238.0 : import des mercuriales officielles de prix.</summary>
    public class MercurialeTests
    {
        // Exemple fabrique pour les tests (prix fictifs), au format courant : titre, chapitres, deux villes.
        private const string Csv =
            "MERCURIALE DES PRIX — EXEMPLE;;;;\n" +
            ";;;;\n" +
            "N°;Désignation;Unité;Kinshasa (FC);Lubumbashi (FC)\n" +
            ";MATÉRIAUX DE CONSTRUCTION;;;\n" +
            "1.01;Ciment gris CPJ 42,5;sac de 50 kg;\"18 500\";19 750,50\n" +
            "1.02;Fer à béton HA 12;tonne;2.450.000;2 600 000\n" +
            "1.03;Sable de rivière;m³;45 000;\n" +
            "1.04;Parpaings creux de 15;pièce;1 200;1 350\n" +
            ";OUVRAGES;;;\n" +
            "2.01;Carrelage grès cérame 60x60 posé;m²;95 000;99 000\n" +
            "2.02;Peinture vinylique 2 couches;m²;8 500;9 000\n";

        private static MercurialeTable Table()
        {
            MercurialeTable t = Mercuriale.ReadCsv(Csv, "Exemple 2026", out string problem);
            Assert.Null(problem);
            return t;
        }

        [Fact]
        public void Lecture_colonnes_chapitres_et_nombres()
        {
            MercurialeTable t = Table();
            Assert.Equal(new[] { "Kinshasa (FC)", "Lubumbashi (FC)" }, t.PriceColumns);
            Assert.Equal(6, t.Lines.Count);
            MercurialeLine ciment = t.Lines[0];
            Assert.Equal("1.01", ciment.Code);
            Assert.Equal("sac de 50 kg", ciment.Unit);
            Assert.Equal("MATÉRIAUX DE CONSTRUCTION", ciment.Section);
            Assert.Equal(18500m, ciment.Prices["Kinshasa (FC)"]);
            Assert.Equal(19750.50m, ciment.Prices["Lubumbashi (FC)"]);
            Assert.Equal(2450000m, t.Lines[1].Prices["Kinshasa (FC)"]);
            Assert.False(t.Lines[2].Prices.ContainsKey("Lubumbashi (FC)"));
            Assert.Equal("OUVRAGES", t.Lines[4].Section);
            Assert.Equal("ligne 5", ciment.Where);
        }

        [Theory]
        [InlineData("12 500,50", 12500.50)]
        [InlineData("12.500", 12500)]
        [InlineData("1,250,000", 1250000)]
        [InlineData("1,250,000.75", 1250000.75)]
        [InlineData("$ 12.5", 12.5)]
        [InlineData("4 500 FC", 4500)]
        [InlineData("2,5", 2.5)]
        public void Nombres_francais_et_anglais(string text, double expected)
        {
            Assert.True(Mercuriale.TryNumber(text, out decimal d));
            Assert.Equal((decimal)expected, d);
        }

        [Fact]
        public void Unites_sac_tonne_et_incompatibles()
        {
            Assert.True(Mercuriale.Convert("sac de 50 kg", "kg", out decimal f, out string note));
            Assert.Equal(50m, f);
            Assert.Contains("÷ 50", note);
            Assert.True(Mercuriale.Convert("tonne", "kg", out f, out _));
            Assert.Equal(1000m, f);
            Assert.True(Mercuriale.Convert("pièce", "U", out f, out _));
            Assert.Equal(1m, f);
            Assert.True(Mercuriale.Convert("m2", "m²", out _, out _));
            Assert.False(Mercuriale.Convert("m²", "m³", out _, out _));
            Assert.False(Mercuriale.Convert("barre de 12 m", "kg", out _, out _));
        }

        [Fact]
        public void Rapprochement_materiaux_et_articles()
        {
            MercurialeTable t = Table();
            var targets = new[]
            {
                new MercurialeTarget { Kind = MercurialeTargetKind.Material, Key = "Ciment", Designation = "Ciment", Unit = "kg" },
                new MercurialeTarget { Kind = MercurialeTargetKind.Material, Key = "Acier HA", Designation = "Acier HA", Unit = "kg" },
                new MercurialeTarget { Kind = MercurialeTargetKind.Material, Key = "Bloc de ciment", Designation = "Bloc de ciment", Unit = "U" },
                new MercurialeTarget { Kind = MercurialeTargetKind.Article, Key = "06.02", Designation = "Carrelage grès cérame 60×60", Unit = "m²" },
                new MercurialeTarget { Kind = MercurialeTargetKind.Article, Key = "02.01", Designation = "Béton de propreté dosé à 150 kg/m³", Unit = "m³" },
            };
            var p = Mercuriale.Match(t, "Kinshasa (FC)", targets);

            Assert.Equal("1.01", p[0].Best.Line.Code);
            Assert.Equal(370m, p[0].Best.Price);          // 18 500 FC le sac de 50 kg
            Assert.Equal("1.02", p[1].Best.Line.Code);
            Assert.Equal(2450m, p[1].Best.Price);         // 2 450 000 FC la tonne
            Assert.Equal("1.04", p[2].Best.Line.Code);    // parpaings = blocs
            Assert.Equal(1200m, p[2].Best.Price);
            Assert.Equal("2.01", p[3].Best.Line.Code);
            Assert.True(p[3].Confident);
            Assert.Equal(95000m, p[3].Best.Price);
            Assert.Null(p[4].Best);                       // rien de ressemblant : aucun prix invente

            string source = Mercuriale.SourceText(t, "Kinshasa (FC)", p[0].Best);
            Assert.Contains("Exemple 2026", source);
            Assert.Contains("ligne 5", source);
            Assert.Contains("÷ 50", source);
        }

        [Fact]
        public void Lecture_Excel_plusieurs_feuilles()
        {
            string dir = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "danci-merc-" + System.Guid.NewGuid().ToString("N"));
            System.IO.Directory.CreateDirectory(dir);
            try
            {
                string path = System.IO.Path.Combine(dir, "Mercuriale 2026.xlsx");
                using (var wb = new ClosedXML.Excel.XLWorkbook())
                {
                    var a = wb.AddWorksheet("Matériaux");
                    a.Cell(1, 1).Value = "Liste officielle"; a.Range(1, 1, 1, 4).Merge();
                    a.Cell(3, 1).Value = "Code"; a.Cell(3, 2).Value = "Libellé"; a.Cell(3, 3).Value = "Unité"; a.Cell(3, 4).Value = "Prix unitaire";
                    a.Cell(4, 1).Value = "M1"; a.Cell(4, 2).Value = "Ciment portland"; a.Cell(4, 3).Value = "sac de 50 kg"; a.Cell(4, 4).Value = 18.125;
                    var b = wb.AddWorksheet("Vide");
                    b.Cell(1, 1).Value = "rien";
                    wb.SaveAs(path);
                }
                MercurialeTable t = DanCI.BOQ.Export.Excel.MercurialeWorkbook.Read(path, out string problem);
                Assert.Null(problem);
                Assert.Equal("Mercuriale 2026", t.Name);
                Assert.Single(t.Lines);
                Assert.Equal(18.125m, t.Lines[0].Prices["Prix unitaire"]); // 3 decimales : pas lu comme des milliers
                Assert.Equal("Matériaux / ligne 4", t.Lines[0].Where);
                Assert.Contains(t.Notes, n => n.StartsWith("Vide"));
            }
            finally { System.IO.Directory.Delete(dir, true); }
        }

        [Fact]
        public void Sans_titres_rien_n_est_lu()
        {
            Assert.Null(Mercuriale.ReadCsv("a;b;c\n1;2;3\n", "x", out string problem));
            Assert.Contains("Désignation", problem);
        }
    }
}

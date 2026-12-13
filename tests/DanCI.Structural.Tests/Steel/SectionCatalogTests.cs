using DanCI.Structural.Core.Steel;
using Xunit;

namespace DanCI.Structural.Tests.Steel
{
    /// <summary>
    /// Les caracteristiques calculees a partir des dimensions nominales sont confrontees
    /// aux tables publiees des producteurs (unites des tables : cm2, cm3, cm4, cm6).
    /// Tolerance : 1 % pour A, I et W, 3 % pour I_t et I_w (formules approchees des
    /// raccordements).
    /// </summary>
    public class SectionCatalogTests
    {
        [Theory]
        //           nom        A      Iy      Iz     Wpl,y   It     Av,z
        [InlineData("IPE 200", 28.48, 1943, 142.4, 220.6, 6.98, 14.00)]
        [InlineData("IPE 300", 53.81, 8356, 603.8, 628.4, 20.12, 25.68)]
        [InlineData("IPE 600", 156.0, 92080, 3387, 3512, 165.4, 83.78)]
        [InlineData("HEA 200", 53.83, 3692, 1336, 429.5, 20.98, 18.08)]
        [InlineData("HEB 300", 149.1, 25170, 8563, 1869, 185.0, 47.43)]
        public void Caracteristiques_Conformes_Aux_Tables(string name, double a, double iy,
                                                          double iz, double wply, double it, double avz)
        {
            SteelSection s = SectionCatalog.Get(name);
            AssertClose(a, s.AreaMm2 / 1e2, 0.01);
            AssertClose(iy, s.IyMm4 / 1e4, 0.01);
            AssertClose(iz, s.IzMm4 / 1e4, 0.01);
            AssertClose(wply, s.WplyMm3 / 1e3, 0.01);
            AssertClose(it, s.ItMm4 / 1e4, 0.03);
            AssertClose(avz, s.ShearAreaZMm2 / 1e2, 0.01);
        }

        [Fact]
        public void Inertie_De_Gauchissement_IPE300()
        {
            AssertClose(125.9e3, SectionCatalog.Get("IPE 300").IwMm6 / 1e6, 0.03);
        }

        [Fact]
        public void Masse_Lineique_IPE300_42_2_kg_par_m()
        {
            AssertClose(42.2, SectionCatalog.Get("IPE 300").MassKgPerM, 0.01);
        }

        [Theory]
        [InlineData("IPE300")]
        [InlineData("ipe 300")]
        [InlineData("IPE-300")]
        public void Designation_Tolerante(string designation)
        {
            Assert.Equal("IPE 300", SectionCatalog.Find(designation).Name);
        }

        [Fact]
        public void Designation_Inconnue_Rend_Null()
        {
            Assert.Null(SectionCatalog.Find("IPE 310"));
        }

        [Fact]
        public void Catalogue_Complet_Et_Trie()
        {
            Assert.Equal(18, System.Linq.Enumerable.Count(SectionCatalog.OfFamily(SectionFamily.IPE)));
            Assert.Equal(19, System.Linq.Enumerable.Count(SectionCatalog.OfFamily(SectionFamily.HEA)));
            Assert.Equal(19, System.Linq.Enumerable.Count(SectionCatalog.OfFamily(SectionFamily.HEB)));
        }

        [Theory]
        [InlineData(SteelGrade.S235, 16, 235)]
        [InlineData(SteelGrade.S235, 50, 215)]
        [InlineData(SteelGrade.S355, 40, 355)]
        [InlineData(SteelGrade.S355, 41, 335)]
        public void Limite_Elastique_Selon_Epaisseur(SteelGrade grade, double t, double fy)
        {
            Assert.Equal(fy, new StructuralSteel(grade).YieldStrength(t));
        }

        private static void AssertClose(double expected, double actual, double tolerance)
        {
            Assert.InRange(actual, expected * (1 - tolerance), expected * (1 + tolerance));
        }
    }
}

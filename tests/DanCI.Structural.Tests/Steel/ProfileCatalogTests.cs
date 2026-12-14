using System;
using System.Linq;
using DanCI.Structural.Steel.Profiles;
using Xunit;

namespace DanCI.Structural.Tests.Steel
{
    public class ProfileCatalogTests
    {
        public static TheoryData<string> AllProfiles()
        {
            var data = new TheoryData<string>();
            foreach (SteelProfile p in ProfileCatalog.Default.All) data.Add(p.Name);
            return data;
        }

        [Theory]
        [MemberData(nameof(AllProfiles))]
        public void L_Aire_Tabulee_Est_Recoupee_Par_Les_Dimensions(string name)
        {
            // Une coquille dans h, b, tw, tf, r ou t, ou dans l'aire tabulee, ecarte les deux
            // valeurs de bien plus que l'arrondi des catalogues (< 1 %).
            SteelProfile p = ProfileCatalog.Default.Get(name);
            Assert.True(p.AreaCm2.HasValue, name + " : aire tabulee absente");
            double tabulated = p.AreaCm2.Value * 100.0;
            double ecart = Math.Abs(p.ComputedAreaMm2 - tabulated) / tabulated;
            Assert.True(ecart < 0.01, string.Format("{0} : aire calculee {1:0} mm2, tabulee {2:0} mm2 ({3:P2})",
                name, p.ComputedAreaMm2, tabulated, ecart));
        }

        [Theory]
        [MemberData(nameof(AllProfiles))]
        public void La_Masse_Tabulee_Vaut_L_Aire_Fois_7850(string name)
        {
            SteelProfile p = ProfileCatalog.Default.Get(name);
            Assert.True(p.MassKgPerM.HasValue, name + " : masse tabulee absente");
            double fromArea = p.AreaCm2.Value * 1e-4 * SteelProfile.SteelDensityKgPerM3;
            double ecart = Math.Abs(fromArea - p.MassKgPerM.Value) / p.MassKgPerM.Value;
            Assert.True(ecart < 0.01, string.Format("{0} : {1:0.00} kg/m tabule, {2:0.00} kg/m par l'aire", name, p.MassKgPerM, fromArea));
        }

        [Fact]
        public void Les_Profils_Du_Hangar_De_Demonstration_Sont_Au_Catalogue()
        {
            SteelProfile heb300 = ProfileCatalog.Default.Get("HEB 300");
            Assert.Equal(300, heb300.H);
            Assert.Equal(117, heb300.MassPerMetre, 1);

            SteelProfile ipe400 = ProfileCatalog.Default.Get("IPE 400");
            Assert.Equal(180, ipe400.B);
            Assert.Equal(66.3, ipe400.MassPerMetre, 1);
        }

        [Theory]
        [InlineData("ipe400")]
        [InlineData("IPE  400")]
        [InlineData(" Ipe 400 ")]
        public void Les_Noms_Sont_Normalises(string written)
        {
            Assert.True(ProfileCatalog.Default.TryGet(written, out SteelProfile p));
            Assert.Equal("IPE 400", p.Name);
        }

        [Fact]
        public void Le_Catalogue_Couvre_Les_Familles_Livrees()
        {
            var families = ProfileCatalog.Default.Families.ToList();
            foreach (string f in new[] { "IPE", "HEA", "HEB", "CHS", "SHS", "RHS" }) Assert.Contains(f, families);
        }

        [Fact]
        public void Un_Bureau_D_Etudes_Peut_Ajouter_Ses_Profils_Sans_Toucher_Le_Catalogue_Partage()
        {
            ProfileCatalog own = ProfileCatalog.Default.Clone();
            int added = own.MergeFromJson(@"{ ""profiles"": [
                { ""name"": ""PRS 600x250"", ""family"": ""PRS"", ""shape"": ""i_section"",
                  ""h"": 600, ""b"": 250, ""tw"": 8, ""tf"": 15, ""r"": 0 } ] }");

            Assert.Equal(1, added);
            SteelProfile prs = own.Get("PRS 600x250");
            // Sans valeur tabulee, l'aire est calculee : 2 x 250 x 15 + 570 x 8 = 12 060 mm2.
            Assert.Equal(12060, prs.AreaMm2, 6);
            Assert.Equal(12060 * 1e-6 * 7850, prs.MassPerMetre, 6);
            Assert.False(ProfileCatalog.Default.Contains("PRS 600x250"));
        }

        [Fact]
        public void Un_Tube_Rond_N_A_Pas_D_Axe_Fort()
        {
            Assert.False(ProfileCatalog.Default.Get("CHS 60.3x3.2").HasStrongAxis);
            Assert.False(ProfileCatalog.Default.Get("SHS 100x100x6").HasStrongAxis);
            Assert.True(ProfileCatalog.Default.Get("RHS 150x100x6").HasStrongAxis);
            Assert.True(ProfileCatalog.Default.Get("HEB 300").HasStrongAxis);
        }
    }
}

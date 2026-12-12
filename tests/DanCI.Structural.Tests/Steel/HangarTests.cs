using System;
using System.Linq;
using DanCI.Structural.Core.Results;
using DanCI.Structural.Core.Steel;
using DanCI.Structural.Engine.Analysis;
using DanCI.Structural.Engine.Steel;
using Xunit;

namespace DanCI.Structural.Tests.Steel
{
    /// <summary>
    /// Hangar par defaut de la fiche STEEL-02 : portee 20 m, 5 travees de 6 m, poteaux de
    /// 6 m, pente 10 degres, pieds articules, G = 0,25 kN/m2, s_k = 0,45 kN/m2,
    /// q_p = 0,60 kN/m2.
    /// </summary>
    public class HangarTests
    {
        private static HangarSettings Default() => new HangarSettings();

        [Fact]
        public void Geometrie_Du_Hangar_Par_Defaut()
        {
            HangarLayout l = HangarLayout.Build(Default());
            Assert.Equal(30000, l.Settings.LengthMm);
            Assert.Equal(12, l.OfRole(HangarMemberRole.Column).Count());          // 6 portiques x 2
            Assert.Equal(12, l.OfRole(HangarMemberRole.Rafter).Count());
            // Traverse 10 154 mm, pannes <= 1 800 mm : 6 intervalles de 1 692 mm,
            // 6 pannes par versant dont une faitiere commune : 11 files x 5 travees.
            Assert.InRange(l.PurlinSpacingMm, 1691, 1693);
            Assert.Equal(55, l.OfRole(HangarMemberRole.Purlin).Count());
            // Pignons : 20 m / 6 m -> 4 intervalles, 3 potelets par pignon.
            Assert.Equal(6, l.OfRole(HangarMemberRole.GablePost).Count());
            Assert.Equal(12 + 6, l.Footings.Count);
            Assert.Equal(6, l.Connections.Count(c => c.Kind == ConnectionKind.Apex));
            Assert.Equal(12, l.Connections.Count(c => c.Kind == ConnectionKind.Eaves));
            // Contreventements uniquement dans les deux travees de rive.
            Assert.All(l.OfRole(HangarMemberRole.WallBracing), m => Assert.True(m.Index == 0 || m.Index == 4));
            Assert.All(l.OfRole(HangarMemberRole.RoofBracing), m => Assert.True(m.Index == 0 || m.Index == 4));
        }

        [Fact]
        public void Les_Barres_De_Toiture_Sont_Sur_Le_Versant()
        {
            HangarSettings s = Default();
            HangarLayout l = HangarLayout.Build(s);
            double tan = Math.Tan(s.PitchRad);
            foreach (HangarMember m in l.OfRole(HangarMemberRole.Purlin).Concat(l.OfRole(HangarMemberRole.RoofBracing)))
            {
                foreach (Point3 pt in new[] { m.Start, m.End })
                {
                    double expectedZ = s.EavesHeightMm + tan * Math.Min(pt.Y, s.SpanMm - pt.Y);
                    Assert.InRange(pt.Z, expectedZ - 1e-6, expectedZ + 1e-6);
                }
            }
        }

        [Fact]
        public void Reactions_Sous_G_Egales_A_La_Moitie_Du_Poids()
        {
            HangarSettings s = Default();
            HangarDesignResult r = HangarDesignModule.Design(s);
            SteelSection col = SectionCatalog.Get(s.ColumnSection), raf = SectionCatalog.Get(s.RafterSection);
            double total = (0.25 * 6 + raf.MassKgPerM * 9.81e-3) * 2 * s.RafterLengthMm
                           + col.MassKgPerM * 9.81e-3 * 2 * s.EavesHeightMm;
            foreach (BaseReaction b in r.BaseReactions.Where(b => b.Case == "G"))
            {
                Assert.InRange(b.VerticalKN, total / 2e3 * 0.999, total / 2e3 * 1.001);
                Assert.True(b.HorizontalKN > 0, "Sous gravite, le portique pousse vers l'exterieur.");
            }
        }

        [Fact]
        public void Reactions_Sous_Neige_Projection_Horizontale()
        {
            // 0,8 x 0,45 x 6 x 20 m / 2 = 21,6 kN par pied.
            HangarDesignResult r = HangarDesignModule.Design(Default());
            Assert.All(r.BaseReactions.Where(b => b.Case == "S"), b => Assert.InRange(b.VerticalKN, 21.55, 21.65));
        }

        [Fact]
        public void Le_Vent_Souleve_Le_Hangar()
        {
            HangarDesignResult r = HangarDesignModule.Design(Default());
            Assert.All(r.BaseReactions.Where(b => b.Case.StartsWith("W (c_pi = +")), b => Assert.True(b.VerticalKN < 0));
        }

        [Fact]
        public void Pieds_Encastres_Moments_Symetriques_Sous_G()
        {
            HangarSettings s = Default();
            s.BaseKind = SupportKind.Fixed;
            HangarDesignResult r = HangarDesignModule.Design(s);
            var g = r.BaseReactions.Where(b => b.Case == "G").ToList();
            Assert.Equal(g[0].MomentKNm, g[1].MomentKNm, 3);
            Assert.NotEqual(0, g[0].MomentKNm, 1);
            // Un portique encastre est plus raide : alpha_cr augmente.
            Assert.True(r.AlphaCr > HangarDesignModule.Design(Default()).AlphaCr);
        }

        [Fact]
        public void Poteau_Sans_Maintien_Interieur_Ne_Passe_Pas_En_IPE400()
        {
            HangarDesignResult r = HangarDesignModule.Design(Default());
            Assert.False(r.Columns.IsValid);
            Assert.Contains(r.Columns.Checks, c => c.Status == CheckStatus.Fail && c.Clause == "6.3.2.2");
        }

        [Fact]
        public void Optimisation_Donne_Une_Solution_Valide_Et_Minimale()
        {
            HangarDesignResult best = HangarDesignModule.Optimize(Default());
            Assert.True(best.IsValid);
            Assert.True(best.MaxUtilization <= 1.0);

            // Le profile de poteau immediatement plus leger de la meme famille ne passe pas.
            var family = SectionCatalog.OfFamily(SectionCatalog.Get(best.Settings.ColumnSection).Family)
                                       .OrderBy(x => x.MassKgPerM).ToList();
            int index = family.FindIndex(x => x.Name == best.Settings.ColumnSection);
            if (index > 0)
            {
                HangarSettings lighter = best.Settings.Clone();
                lighter.ColumnSection = family[index - 1].Name;
                Assert.False(HangarDesignModule.Design(lighter).Columns.IsValid);
            }
        }

        [Fact]
        public void Parametres_Hors_Domaine_Refuses()
        {
            HangarSettings s = Default();
            s.RoofPitchDeg = 45;
            Assert.NotNull(s.Validate());
            s = Default();
            s.ColumnSection = "IPE 999";
            Assert.Throws<ArgumentException>(() => HangarLayout.Build(s));
        }

        [Fact]
        public void Toutes_Les_Verifications_Sont_Tracables()
        {
            HangarDesignResult r = HangarDesignModule.Design(Default());
            Assert.All(r.AllChecks, c =>
            {
                Assert.False(string.IsNullOrEmpty(c.Code));
                Assert.False(string.IsNullOrEmpty(c.Clause));
                Assert.False(string.IsNullOrEmpty(c.Description));
            });
        }
    }
}

namespace DanCI.Structural.Tests.Steel
{
    public class HangarReportTests
    {
        [Fact]
        public void La_Note_Contient_Hypotheses_Verifications_Et_Reactions()
        {
            HangarDesignResult r = HangarDesignModule.Optimize(new HangarSettings());
            string note = DanCI.Structural.Documentation.Reports.HangarReport.Build(
                new DanCI.Structural.Documentation.Reports.ReportHeader(), r);
            Assert.Contains("HANGAR A PORTIQUES", note);
            Assert.Contains("NF EN 1993-1-1/NA", note);
            Assert.Contains("alpha_cr", note);
            Assert.Contains("6.3.2.2", note);
            Assert.Contains("ACTIONS DES PIEDS DE POTEAUX", note);
            Assert.Contains("toutes les verifications sont satisfaites", note);
            Assert.DoesNotContain("NON CONFORME", note);
        }
    }
}

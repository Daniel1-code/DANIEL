using System;
using System.Collections.Generic;
using System.Linq;
using DanCI.BOQ.Core.Model;
using DanCI.BOQ.Core.Sheets;
using Xunit;

namespace DanCI.BOQ.Tests
{
    /// <summary>0.247.0 : mise en feuille des vues et cartouche DanCI.</summary>
    public class SheetPlannerTests
    {
        private static SheetViewInput V(string name, SheetViewKind k, double w, double h, double order = 0) =>
            new SheetViewInput { Key = name, Name = name, Kind = k, WidthMm = w, HeightMm = h, Order = order };

        private static bool Inside(PlannedSheet s, PaperFormat f)
        {
            PaperRect fr = SheetPlanner.Frame(f), tb = SheetPlanner.TitleBlock(f);
            foreach (ViewPlacement p in s.Views)
            {
                double l = p.CenterXMm - p.WidthMm / 2, r = p.CenterXMm + p.WidthMm / 2, t = p.CenterYMm + p.HeightMm / 2, b = p.CenterYMm - p.HeightMm / 2 - SheetPlanner.TitleSpace;
                if (l < fr.X || r > fr.Right || b < fr.Y || t > fr.Top) return false;
                if (r > tb.X && b < tb.Top) return false;                       // jamais sur le cartouche
            }
            for (int i = 0; i < s.Views.Count; i++)
                for (int j = i + 1; j < s.Views.Count; j++)
                {
                    ViewPlacement a = s.Views[i], c = s.Views[j];
                    bool apart = Math.Abs(a.CenterXMm - c.CenterXMm) >= (a.WidthMm + c.WidthMm) / 2 ||
                                 Math.Abs(a.CenterYMm - c.CenterYMm) >= (a.HeightMm + c.HeightMm) / 2;
                    if (!apart) return false;
                }
            return true;
        }

        [Fact]
        public void Echelle_automatique_la_plus_grande_qui_tient()
        {
            PaperFormat a3 = PaperFormat.Find("a3");
            Assert.Equal(420, a3.WidthMm);
            // Maison 15 m × 10 m : au 1:50 = 300 × 200 mm, ne tient pas au-dessus du cartouche (hauteur) ni a sa gauche (largeur) ; 1:75 tient.
            Assert.Equal(75, SheetPlanner.BestScale(V("RDC", SheetViewKind.Plan, 15000, 10000), a3));
            Assert.Equal(20, SheetPlanner.BestScale(V("Petit", SheetViewKind.Plan, 3000, 2000), a3));
            Assert.Null(SheetPlanner.BestScale(V("Ville", SheetViewKind.Plan, 5e7, 5e7), a3));
        }

        [Fact]
        public void Plans_un_par_feuille_meme_echelle_numeros_libres()
        {
            var views = new[] { V("R+1", SheetViewKind.Plan, 15000, 10000, 3), V("RDC", SheetViewKind.Plan, 12000, 9000, 0), V("Vue 3D", SheetViewKind.ThreeD, 20000, 14000) };
            SheetPlan plan = SheetPlanner.Plan(views, new SheetOptions(), new[] { "P01" });
            Assert.Equal(3, plan.Sheets.Count);
            Assert.Equal("P02", plan.Sheets[0].Number);                     // P01 deja pris
            Assert.Equal("Plan — RDC", plan.Sheets[0].Name);                // trie par altitude
            Assert.Equal(plan.Sheets[0].Scale, plan.Sheets[1].Scale);        // meme echelle pour tous les plans
            Assert.Equal("3D01", plan.Sheets[2].Number);
            Assert.All(plan.Sheets, s => Assert.True(Inside(s, plan.Format)));
            Assert.Empty(plan.Problems);
        }

        [Fact]
        public void Coupes_rangees_sans_chevauchement_ni_cartouche()
        {
            var views = Enumerable.Range(1, 6).Select(i => V("Coupe " + i, SheetViewKind.Section, 14000, 7000)).ToList();
            SheetPlan plan = SheetPlanner.Plan(views, new SheetOptions { Format = "A1", Scale = 100 }, null);
            Assert.All(plan.Sheets, s => Assert.Equal(100, s.Scale));
            Assert.Equal(6, plan.Sheets.Sum(s => s.Views.Count));
            Assert.True(plan.Sheets.Count < 6);                              // plusieurs coupes par feuille
            Assert.All(plan.Sheets, s => Assert.True(Inside(s, plan.Format)));
            Assert.StartsWith("Coupes", plan.Sheets[0].Name);
        }

        [Fact]
        public void Echelle_imposee_trop_petite_signalee()
        {
            SheetPlan plan = SheetPlanner.Plan(new[] { V("RDC", SheetViewKind.Plan, 40000, 30000), V("Rien", SheetViewKind.Plan, 0, 0) },
                new SheetOptions { Format = "A4", Scale = 50 }, null);
            Assert.Empty(plan.Sheets);
            Assert.Equal(2, plan.Problems.Count);
        }

        [Fact]
        public void Cartouche_avec_identites_et_logos()
        {
            var info = new ProjectInfo
            {
                Name = "Immeuble R+2", Location = "Kinshasa, Gombe", Client = "M. Kabila", Architect = "Atelier X", Revision = "B", Author = "D. Amisi",
                Company = new PartyInfo { ShortName = "DanCI", Name = "Dan Consult Intelligence", Activity = "Bureau d'études", Logo = @"C:\logo.png" },
                ClientParty = new PartyInfo { Name = "Société Y", Logo = @"C:\client.png" }
            };
            TitleBlockContent c = TitleBlockLayout.Build(info, "P01", "Plan — RDC", "1:100", "A3", new DateTime(2026, 12, 13));
            Assert.Equal(2, c.Logos.Count);
            Assert.Contains(c.Logos, l => l.Role == TitleBlockLayout.RoleCompany && l.Path == @"C:\logo.png");
            var preview = TitleBlockLayout.Preview(c);
            Assert.Contains(preview, p => p.Field == "Projet" && p.Value.StartsWith("Immeuble R+2"));
            Assert.Contains(preview, p => p.Field == "Maître d'ouvrage" && p.Value.StartsWith("Société Y"));
            Assert.Contains(preview, p => p.Field == "Bureau d'études / entreprise" && p.Value.StartsWith("DanCI"));
            Assert.Contains(preview, p => p.Field == "Date" && p.Value == "13/12/2026");
            Assert.Contains("Vérifié par", c.Missing);                     // vide : « — », rien d'invente
            Assert.Contains(preview, p => p.Field == "Vérifié" && p.Value == TitleBlockLayout.Empty);
            foreach (TitleCell cell in c.Cells)
            {
                Assert.True(cell.X >= 0 && cell.X + cell.W <= TitleBlockLayout.WidthMm + 0.01);
                Assert.True(cell.Y >= 0 && cell.Y + cell.H <= TitleBlockLayout.HeightMm + 0.01);
                foreach (var t in TitleBlockLayout.Texts(cell)) Assert.True(t.YTop - t.SizeMm >= cell.Y);
            }
            Assert.EndsWith("…", TitleBlockLayout.Fit(new string('x', 200), 40, TitleTextSize.Value));
            var segs = TitleBlockLayout.Segments(c, true);
            // Aucun recouvrement : deux traits sur le meme alignement ne se touchent pas.
            foreach (var g in segs.Where(z => z.Y1 == z.Y2).GroupBy(z => z.Y1))
            {
                var o = g.OrderBy(z => z.X1).ToList();
                for (int i = 1; i < o.Count; i++) Assert.True(o[i].X1 > o[i - 1].X2);
            }
            Assert.DoesNotContain(segs, z => z.Y1 == 0 && z.Y2 == 0);                 // bord bas = cadre
            Assert.DoesNotContain(segs, z => z.X1 == TitleBlockLayout.WidthMm && z.X2 == TitleBlockLayout.WidthMm);
            Assert.Contains(segs, z => z.Y1 == TitleBlockLayout.HeightMm && z.X1 == 0 && z.X2 == TitleBlockLayout.WidthMm);
        }
    }
}

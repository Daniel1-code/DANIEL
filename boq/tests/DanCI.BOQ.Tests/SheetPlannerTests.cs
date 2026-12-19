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
        public void Noms_sans_caracteres_interdits_par_Revit()
        {
            Assert.Equal("DanCI — 3D", SheetPlanner.SafeName("DanCI — {3D}"));
            Assert.Equal("Coupe A-A niveau 1", SheetPlanner.SafeName("Coupe [A-A] : niveau 1"));
            Assert.Equal("Vue", SheetPlanner.SafeName("{}"));
            foreach (char c in "{}[]:;|<>?`~\\") Assert.DoesNotContain(c, SheetPlanner.SafeName("a" + c + "b"));
        }

        [Fact]
        public void Cinquante_vues_3D_toutes_en_feuille_au_moins_deux_par_feuille()
        {
            var views = Enumerable.Range(1, 50).Select(i => V("3D " + i, SheetViewKind.ThreeD, 30000 + 100 * i, 20000)).ToList();
            SheetPlan plan = SheetPlanner.Plan(views, new SheetOptions(), null);
            var placed = plan.Sheets.SelectMany(s => s.Views).Select(p => p.View.Key).ToList();
            Assert.Equal(50, placed.Distinct().Count());
            Assert.True(plan.Sheets.Count <= 25, "au moins deux vues 3D par feuille : " + plan.Sheets.Count);
            Assert.All(plan.Sheets, s => Assert.True(Inside(s, plan.Format)));
            Assert.All(plan.Sheets.SelectMany(s => s.Views), p => Assert.True(p.Scale > 0));
        }

        [Fact]
        public void Types_melanges_sur_une_meme_feuille_et_details_a_leur_echelle()
        {
            var detail = V("Détail acrotère", SheetViewKind.Detail, 1500, 1200);
            detail.FixedScale = 20;
            var views = new List<SheetViewInput>
            {
                V("Coupe AA", SheetViewKind.Section, 25000, 9000),
                V("3D", SheetViewKind.ThreeD, 30000, 20000),
                detail
            };
            SheetPlan plan = SheetPlanner.Plan(views, new SheetOptions { MixKinds = true }, null);
            Assert.All(plan.Sheets, s => Assert.Equal(SheetViewKind.Mixed, s.Kind));
            Assert.Equal(3, plan.Sheets.Sum(s => s.Views.Count));
            Assert.Contains(plan.Sheets, s => s.Views.Count >= 2);
            Assert.Equal(20, plan.Sheets.SelectMany(s => s.Views).Single(p => p.View.Name == "Détail acrotère").Scale);
            Assert.All(plan.Sheets, s => Assert.True(Inside(s, plan.Format)));
        }

        [Fact]
        public void Echelle_automatique_la_plus_grande_qui_tient()
        {
            PaperFormat a3 = PaperFormat.Find("a3");
            Assert.Equal(420, a3.WidthMm);
            // Maison 15 m × 10 m : au 1:50 = 300 × 200 mm, tient a gauche de la bande du cartouche (316 × 265 mm).
            Assert.Equal(50, SheetPlanner.BestScale(V("RDC", SheetViewKind.Plan, 15000, 10000), a3));
            Assert.Equal(10, SheetPlanner.BestScale(V("Petit", SheetViewKind.Plan, 3000, 2000), a3));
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
        public void Disposition_plusieurs_vues_par_feuille_reduit_les_feuilles()
        {
            var plans = new[] { V("RDC", SheetViewKind.Plan, 12000, 8000, 0), V("R+1", SheetViewKind.Plan, 12000, 8000, 3), V("Toiture", SheetViewKind.Plan, 12000, 8000, 6) };
            SheetPlan auto = SheetPlanner.Plan(plans, new SheetOptions { Format = "A1" }, null);
            SheetPlan grouped = SheetPlanner.Plan(plans, new SheetOptions { Format = "A1", Layout = SheetLayout.Grouped }, null);
            Assert.Equal(3, auto.Sheets.Count);                              // Auto : un plan par feuille
            Assert.True(grouped.Sheets.Count < 3);                           // Regroupes : moins de feuilles
            Assert.Equal(3, grouped.Sheets.Sum(s => s.Views.Count));
            Assert.All(grouped.Sheets, s => Assert.True(Inside(s, grouped.Format)));
            Assert.StartsWith("Plans", grouped.Sheets[0].Name);
            // 12 × 8 m : seul au 1:20 ; a trois sur un A1, la plus grande echelle qui tient est le 1:50.
            Assert.Equal(20, auto.Sheets[0].Scale);
            Assert.Single(grouped.Sheets);
            Assert.Equal(50, grouped.Sheets[0].Scale);
            Assert.Equal("Plans — RDC, R+1, Toiture", grouped.Sheets[0].Name);
            Assert.InRange(SheetPlanner.FillRatio(grouped.Sheets.Select(s => s.Views.ToList()), grouped.Format), 0.2, 1);
        }

        [Fact]
        public void Disposition_vue_seule_chaque_vue_a_sa_plus_grande_echelle()
        {
            var views = new[] { V("Coupe AA", SheetViewKind.Section, 20000, 8000), V("Coupe BB", SheetViewKind.Section, 6000, 4000) };
            SheetPlan plan = SheetPlanner.Plan(views, new SheetOptions { Layout = SheetLayout.Single }, null);
            Assert.Equal(2, plan.Sheets.Count);
            Assert.All(plan.Sheets, s => Assert.Single(s.Views));
            Assert.Equal("Coupe AA", plan.Sheets[0].Name);
            Assert.True(plan.Sheets[1].Scale < plan.Sheets[0].Scale);          // la petite coupe est dessinee plus grand
            Assert.All(plan.Sheets, s => Assert.True(Inside(s, plan.Format)));
            // Centree dans la zone a gauche du cartouche.
            PaperRect area = SheetPlanner.DrawingAreas(plan.Format).First();
            Assert.Equal(area.X + area.W / 2, plan.Sheets[0].Views[0].CenterXMm, 3);
        }

        [Fact]
        public void Vues_regroupees_espace_libre_reparti()
        {
            var views = new[] { V("C1", SheetViewKind.Section, 9000, 5000), V("C2", SheetViewKind.Section, 9000, 5000) };
            SheetPlan plan = SheetPlanner.Plan(views, new SheetOptions { Format = "A3", Scale = 100 }, null);
            PlannedSheet s = Assert.Single(plan.Sheets);
            PaperRect area = SheetPlanner.DrawingAreas(plan.Format).First();
            // Le bloc des vues est centre (ni colle en haut, ni a gauche).
            double l = s.Views.Min(v => v.CenterXMm - v.WidthMm / 2), r = s.Views.Max(v => v.CenterXMm + v.WidthMm / 2);
            Assert.Equal(area.X + area.W / 2, (l + r) / 2, 1);
            double top = s.Views.Max(v => v.CenterYMm + v.HeightMm / 2);
            Assert.True(top < area.Top - 10);
            Assert.True(Inside(s, plan.Format));
        }

        [Fact]
        public void Echelle_imposee_trop_petite_signalee()
        {
            SheetPlan plan = SheetPlanner.Plan(new[] { V("RDC", SheetViewKind.Plan, 40000, 30000), V("Rien", SheetViewKind.Plan, 0, 0) },
                new SheetOptions { Format = "A4", Scale = 50 }, null);
            Assert.Empty(plan.Sheets);
            Assert.Equal(2, plan.Problems.Count);
        }

        private static ProjectInfo Info() => new ProjectInfo
        {
            Name = "Immeuble de bureaux R+2 avenue du Commerce", Purpose = "Construction neuve", Location = "Kinshasa, Gombe", Number = "2026-014",
            Client = "M. Kabila", Architect = "Atelier X", Revision = "B", Author = "D. Amisi", Status = "APD",
            Company = new PartyInfo { ShortName = "DanCI", Name = "Dan Consult Intelligence", Activity = "Bureau d'études", City = "Kinshasa", Phone = "+243 000", Logo = @"C:\logo.png" },
            ClientParty = new PartyInfo { Name = "Société Y", Address = "12 avenue X", Logo = @"C:\client.png" }
        };

        [Fact]
        public void Cartouche_bande_droite_du_haut_au_bas()
        {
            foreach (PaperFormat f in PaperFormat.All)
            {
                PaperRect fr = SheetPlanner.Frame(f), st = SheetPlanner.TitleBlock(f);
                Assert.Equal(fr.Top, st.Top, 6);                                   // touche le haut du cadre
                Assert.Equal(fr.Y, st.Y, 6);                                       // touche le bas du cadre
                Assert.Equal(fr.Right, st.Right, 6);                               // colle au bord droit
                Assert.All(SheetPlanner.DrawingAreas(f), a => Assert.True(a.Right <= st.X));
            }
        }

        [Fact]
        public void Modeles_dessines_dans_la_bande_sans_chevauchement()
        {
            foreach (SheetModel m in new[] { SheetModel.Holo, SheetModel.Signal, SheetModel.Epure })
                foreach (PaperFormat f in PaperFormat.All)
                {
                    SheetDrawing d = SheetDesign.Build(Info(), "P01", "Plan du rez-de-chaussée et des abords", "1:100", f, m, new DateTime(2026, 12, 13));
                    PaperRect st = SheetPlanner.TitleBlock(f);
                    Assert.NotEmpty(d.Texts);
                    foreach (DrawText t in d.Texts)
                    {
                        Assert.True(t.X >= st.X - 0.01 && t.X + t.Text.Length * SheetDesign.CharWidth * t.SizeMm <= st.Right + 0.5, m + " " + f.Name + " : « " + t.Text + " » déborde à droite");
                        Assert.True(t.YTop <= st.Top + 0.5 && t.YTop - t.SizeMm >= st.Y - 0.01, m + " " + f.Name + " : « " + t.Text + " » sort en hauteur");
                    }
                    // Aucune paire de textes ne se recouvre.
                    var boxes = d.Texts.Select(t => (L: t.X, R: t.X + t.Text.Length * 0.55 * t.SizeMm, T: t.YTop, B: t.YTop - t.SizeMm, S: t.Text)).ToList();
                    for (int i = 0; i < boxes.Count; i++)
                        for (int j = i + 1; j < boxes.Count; j++)
                        {
                            var a = boxes[i]; var b = boxes[j];
                            bool overlap = a.L < b.R - 0.2 && b.L < a.R - 0.2 && a.B < b.T - 0.2 && b.B < a.T - 0.2;
                            Assert.False(overlap, m + " " + f.Name + " : « " + a.S + " » / « " + b.S + " »");
                        }
                    Assert.All(d.Fills, x => Assert.All(x.Points, pt => Assert.True(pt.X >= 0 && pt.X <= f.WidthMm && pt.Y >= 0 && pt.Y <= f.HeightMm)));
                    Assert.Equal(4, d.Lines.Count(l => l.PaperEdge));
                    if (f.Name != "A4") Assert.Empty(d.Dropped);
                    if (m == SheetModel.Epure) Assert.DoesNotContain(d.Fills, x => x.Color == "#0E2236" || x.Color == "#1E1F24");   // modele clair : pas d'aplat sombre
                    else Assert.Contains(d.Fills, x => x.Color == SheetDesign.Mix(SheetDesign.Palettes[m].Dark, SheetDesign.Mix(SheetDesign.Palettes[m].Dark, SheetDesign.Palettes[m].Accent, 0.38), 0.5 / 8));
                    // Case « Vue 3D » dans la bande, sous l'en-tete, au-dessus de la grille.
                    if (f.Name != "A4")
                    {
                        Assert.True(d.View3DSlot.HasValue, m + " " + f.Name);
                        PaperRect v = d.View3DSlot.Value;
                        Assert.True(v.X >= st.X && v.Right <= st.Right && v.Y > st.Y + 40 && v.Top < st.Top - 30 && v.W > 30 && v.H > 18, m + " " + f.Name);
                        Assert.DoesNotContain(d.Texts, t => t.X >= v.X && t.X <= v.Right && t.YTop <= v.Top && t.YTop >= v.Y);
                    }
                }
        }

        [Fact]
        public void Aucun_trait_ni_bord_trop_court_pour_Revit()
        {
            // Revit refuse les courbes de moins de ~0,8 mm (ShortCurveTolerance) : toute la mise en feuille etait annulee.
            void Check(IEnumerable<DrawLine> lines, IEnumerable<DrawFill> fills, string what)
            {
                foreach (DrawLine l in lines)
                    Assert.True(Math.Sqrt((l.X2 - l.X1) * (l.X2 - l.X1) + (l.Y2 - l.Y1) * (l.Y2 - l.Y1)) >= SheetDesign.MinEdgeMm, what + " : trait trop court");
                foreach (DrawFill f in fills)
                    for (int i = 0; i < f.Points.Count; i++)
                    {
                        var a = f.Points[i]; var b = f.Points[(i + 1) % f.Points.Count];
                        Assert.True(Math.Sqrt((a.X - b.X) * (a.X - b.X) + (a.Y - b.Y) * (a.Y - b.Y)) >= SheetDesign.MinEdgeMm, what + " : bord d'aplat trop court " + f.Color);
                    }
            }
            foreach (SheetModel m in new[] { SheetModel.Holo, SheetModel.Signal, SheetModel.Epure })
                foreach (PaperFormat f in PaperFormat.All)
                    foreach (bool g in new[] { true, false })
                    {
                        SheetDrawing d = SheetDesign.Build(Info(), "P01", "Plan du rez-de-chaussée", "1:100", f, new SheetLook { Model = m, Gradient = g }, new DateTime(2026, 12, 13));
                        Check(d.Lines, d.Fills, m + " " + f.Name + (g ? " dégradé" : string.Empty));
                    }
            var s = new DanCI.BOQ.Core.Reinforcement.BarScheduleResult();
            var host = new DanCI.BOQ.Core.Reinforcement.BarHost { Key = "H", Label = "Poutre" };
            var bar = new DanCI.BOQ.Core.Reinforcement.BarItem { Mark = "1", DiameterMm = 8, Count = 2, MassKg = 1, Sketch = DanCI.BOQ.Core.Reinforcement.BarShape.Parse("0,0 250,0 250,400 0,400 0,0 5,5") };
            host.Bars.Add(bar); s.Items.Add(bar); s.Hosts.Add(host);
            foreach (PaperFormat f in PaperFormat.All)
                foreach (var page in BarSheetTable.Build(s, f, SheetDesign.Resolve(null)))
                    Check(page.Lines, page.Fills, "aciers " + f.Name);
            Assert.Null(SheetDesign.CleanPolygon(new[] { (0.0, 0.0), (0.5, 0.0), (0.5, 0.4) }));
            Assert.Equal(4, SheetDesign.CleanPolygon(new[] { (0.0, 0.0), (10.0, 0.0), (10.0, 10.0), (10.3, 10.0), (0.0, 10.0) }).Count);
        }

        [Fact]
        public void Couleurs_choisies_et_degrades()
        {
            var look = new SheetLook { Model = SheetModel.Holo, Accent = "#7b5cff", Dark = "10302A" };
            SheetPalette p = SheetDesign.Resolve(look);
            Assert.Equal("#7B5CFF", p.Accent);
            Assert.Equal("#10302A", p.Dark);
            Assert.Equal("#10302A", p.Text);
            Assert.Equal("#0E2236", SheetDesign.Palettes[SheetModel.Holo].Dark);       // le modele n'est pas modifie
            Assert.Null(SheetDesign.NormalizeHex("bleu"));
            Assert.Equal("#00B4D8", SheetDesign.Resolve(new SheetLook { Accent = "pas une couleur" }).Accent);
            Assert.Equal("#808080", SheetDesign.Mix("#000000", "#FFFFFF", 0.5));

            SheetDrawing withG = SheetDesign.Build(Info(), "P01", "Plan", "1:100", PaperFormat.Find("A3"), look, new DateTime(2026, 12, 13));
            SheetDrawing flat = SheetDesign.Build(Info(), "P01", "Plan", "1:100", PaperFormat.Find("A3"), new SheetLook { Model = SheetModel.Holo, Accent = "#7B5CFF", Dark = "#10302A", Gradient = false }, new DateTime(2026, 12, 13));
            Assert.True(withG.Fills.Select(x => x.Color).Distinct().Count() > flat.Fills.Select(x => x.Color).Distinct().Count() + 10);
            Assert.Contains(withG.Lines, l => l.Color == "#7B5CFF");                    // coins de visee a l'accent choisi
            Assert.DoesNotContain(withG.Fills, x => x.Color == "#0E2236");             // couleur foncee du modele remplacee
            // Les bandes d'un degrade recouvrent exactement le bloc : aire totale = aire du polygone.
            var square = new List<(double X, double Y)> { (0, 0), (10, 0), (10, 10), (2, 10), (0, 8) };
            double area = 0;
            for (int i = 0; i < 5; i++)
            {
                var part = SheetDesign.ClipY(square, i * 2, i * 2 + 2);
                double a = 0;
                for (int j = 0; j < part.Count; j++) a += part[j].X * part[(j + 1) % part.Count].Y - part[(j + 1) % part.Count].X * part[j].Y;
                area += Math.Abs(a) / 2;
            }
            Assert.Equal(98, area, 6);
            SheetDrawing noBox = SheetDesign.Build(Info(), "P01", "Plan", "1:100", PaperFormat.Find("A3"), new SheetLook { View3DBox = false }, new DateTime(2026, 12, 13));
            Assert.Null(noBox.View3DSlot);
        }

        [Fact]
        public void Nomenclature_aciers_dessinee_sur_feuilles()
        {
            var s = new DanCI.BOQ.Core.Reinforcement.BarScheduleResult();
            for (int h = 0; h < 12; h++)
            {
                var host = new DanCI.BOQ.Core.Reinforcement.BarHost { Key = "H" + h, Label = "Poutre " + h, Category = "Ossature", Level = "RDC", ConcreteM3 = 0.5 };
                for (int b = 0; b < 4; b++)
                {
                    var bar = new DanCI.BOQ.Core.Reinforcement.BarItem
                    {
                        Mark = (b + 1).ToString(), Shape = "21", DiameterMm = 12, Count = 4, BarLengthM = 3.2, TotalLengthM = 12.8, MassKg = 11.37, KgPerM = 0.888, Dimensions = "A=3000 · B=100",
                        Sketch = DanCI.BOQ.Core.Reinforcement.BarShape.Parse("0,100 0,0 3000,0 3000,100")
                    };
                    host.Bars.Add(bar);
                    s.Items.Add(bar);
                }
                s.Hosts.Add(host);
            }
            s.ByDiameter.Add(new DanCI.BOQ.Core.Reinforcement.DiameterTotal { DiameterMm = 12, KgPerM = 0.888, Bars = 192, TotalLengthM = 614.4, MassKg = 545.8, StockBars = 52, StockLengthM = 12 });
            PaperFormat a3 = PaperFormat.Find("A3");
            var pages = BarSheetTable.Build(s, a3, SheetDesign.Resolve(new SheetLook()), "Immeuble");
            Assert.True(pages.Count >= 2);                                     // 12 elements × 4 barres : plusieurs feuilles A3
            Assert.Equal(48, pages.Sum(p => p.BarRows));
            PaperRect area = SheetPlanner.DrawingAreas(a3).First();
            foreach (var p in pages)
            {
                Assert.All(p.Lines, l => Assert.True(Math.Min(l.X1, l.X2) >= area.X - 0.01 && Math.Max(l.X1, l.X2) <= area.Right + 0.01 && Math.Min(l.Y1, l.Y2) >= area.Y - 0.01 && Math.Max(l.Y1, l.Y2) <= area.Top + 0.01));
                Assert.All(p.Texts, t => Assert.True(t.YTop <= area.Top + 0.01 && t.YTop - t.SizeMm >= area.Y - 0.01));
                Assert.Contains(p.Texts, t => t.Text == "Repère");               // en-tete repete sur chaque feuille
            }
            Assert.Contains(pages.Last().Texts, t => t.Text == "Total barres");
            Assert.Contains(pages.Last().Texts, t => t.Text == "Récapitulatif par diamètre");
            Assert.Contains(pages[0].Lines, l => l.Color == SheetDesign.Palettes[SheetModel.Holo].Accent && l.Weight == 4);   // croquis
            Assert.Empty(BarSheetTable.Build(new DanCI.BOQ.Core.Reinforcement.BarScheduleResult(), a3, SheetDesign.Resolve(null)));
        }

        [Fact]
        public void Cartouche_identites_logos_et_champs_vides()
        {
            SheetDrawing d = SheetDesign.Build(Info(), "P01", "Plan — RDC", "1:100", PaperFormat.Find("A1"), SheetModel.Holo, new DateTime(2026, 12, 13));
            Assert.Single(d.Logos);                                           // 0.249.0 : seulement le logo du bureau d'etudes / de l'entreprise
            PaperRect st = SheetPlanner.TitleBlock(d.Format);
            Assert.All(d.Logos, l => Assert.True(l.X >= st.X && l.X + l.W <= st.Right && l.Y >= st.Y && l.Y + l.H <= st.Top));
            Assert.Contains(d.Logos, l => l.Role == SheetDesign.RoleCompany && l.Path == @"C:\logo.png");
            Assert.DoesNotContain(d.Logos, l => l.Path == @"C:\client.png");     // plus de logo du maitre d'ouvrage
            Assert.Contains(d.Fields, x => x.Field == "Projet" && x.Value.StartsWith("Immeuble"));
            Assert.Contains(d.Fields, x => x.Field == "Maître d'ouvrage" && x.Value == "Société Y");
            Assert.Contains(d.Fields, x => x.Field == "Bureau d'études / entreprise" && x.Value == "DanCI");
            Assert.Contains(d.Fields, x => x.Field == "Date" && x.Value == "13/12/2026");
            Assert.Contains("Vérifié par", d.Missing);                         // vide : « — », rien d'invente
            Assert.Contains(d.Texts, t => t.Text == "INDICES");
            Assert.Contains(d.Texts, t => t.Text == "P01" && t.SizeMm > 8);   // grand numero
            Assert.EndsWith("…", SheetDesign.Fit(new string('x', 200), 40, 2.5));
            Assert.Equal(2, SheetDesign.Wrap("un deux trois quatre cinq six sept huit neuf dix onze douze", 20, 2.5, 2).Count);
            Assert.Equal(SheetModel.Epure, SheetDesign.ParseModel("épure"));
        }
    }
}

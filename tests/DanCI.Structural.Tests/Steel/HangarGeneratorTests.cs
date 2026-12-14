using System;
using System.Collections.Generic;
using System.Linq;
using DanCI.Structural.Steel.Configuration;
using DanCI.Structural.Steel.Generation;
using DanCI.Structural.Steel.Geometry;
using DanCI.Structural.Steel.Model;
using Xunit;

namespace DanCI.Structural.Tests.Steel
{
    /// <summary>
    /// Le hangar de demonstration du cahier des charges (§13) : 43 x 20 m, egout 6 m,
    /// faitage releve de 3 m, entraxe 5,5 m, fermes Pratt. Fiche STEEL-01.
    /// </summary>
    public class HangarGeneratorTests
    {
        private static SteelStructureModel Demo()
        {
            GenerationResult result = SteelStructureGenerator.Generate(SteelProjectConfig.CreateDemoHangar());
            Assert.True(result.Success, string.Join("\n", result.Messages));
            return result.Model;
        }

        [Fact]
        public void La_Longueur_De_43_M_Donne_Huit_Travees_Egales_De_5_375_M_Et_Le_Dit()
        {
            GenerationResult result = SteelStructureGenerator.Generate(SteelProjectConfig.CreateDemoHangar());
            HangarGeometry g = result.Model.Geometry;

            // 43 / 5,5 = 7,82 : sept travees ne couvrent pas la longueur, huit travees egales oui.
            Assert.Equal(8, g.BayCount);
            Assert.Equal(9, g.FrameCount);
            for (int b = 0; b < g.BayCount; b++) Assert.Equal(5375.0, g.BayWidth(b), 6);
            Assert.Equal(43000.0, g.FrameX.Last(), 6);
            Assert.Contains(result.Messages, m => m.Severity == MessageSeverity.Warning && m.Text.Contains("5.375"));
        }

        [Fact]
        public void Le_Reliquat_Peut_Etre_Reporte_Sur_La_Derniere_Travee()
        {
            SteelProjectConfig c = SteelProjectConfig.CreateDemoHangar();
            c.Project.BayLayout = BayLayoutMode.FixedWithEndRemainder;
            HangarGeometry g = SteelStructureGenerator.Generate(c).Model.Geometry;

            // 7 x 5,5 = 38,5 m, reliquat 4,5 m.
            Assert.Equal(8, g.BayCount);
            for (int b = 0; b < 7; b++) Assert.Equal(5500.0, g.BayWidth(b), 6);
            Assert.Equal(4500.0, g.BayWidth(7), 6);
        }

        [Fact]
        public void Une_Longueur_Multiple_De_L_Entraxe_Ne_Produit_Aucun_Avertissement_De_Travee()
        {
            SteelProjectConfig c = SteelProjectConfig.CreateDemoHangar();
            c.Project.Length = 44.0;
            GenerationResult r = SteelStructureGenerator.Generate(c);
            Assert.Equal(8, r.Model.Geometry.BayCount);
            Assert.DoesNotContain(r.Messages, m => m.Path == "project.bay_spacing");
        }

        [Fact]
        public void La_Geometrie_Du_Toit_Est_Celle_Demandee()
        {
            HangarGeometry g = Demo().Geometry;
            Assert.Equal(9000.0, g.RidgeHeightMm, 6);
            Assert.Equal(Math.Atan(3.0 / 10.0) * 180 / Math.PI, g.RoofPitchDeg, 9); // 16,70 degres
            Assert.Equal(Math.Sqrt(100.0 + 9.0) * 1000.0, g.SlopeLengthMm, 6);    // 10,44 m
            // 10,44 m de rampant, pannes a 2 m au plus : 6 panneaux de 1,74 m.
            Assert.Equal(6, g.PanelsPerHalf);
            Assert.Equal(new[] { 2000.0, 4000.0 }, g.GirtLevels);
        }

        [Fact]
        public void Le_Hangar_Compte_Exactement_Les_Barres_Attendues()
        {
            SteelStructureModel m = Demo();

            Assert.Equal(18, m.Count(MemberRole.Column));          // 9 portiques x 2
            Assert.Equal(18, m.Count(MemberRole.TopChord));        // 9 x 2 versants
            Assert.Equal(9, m.Count(MemberRole.BottomChord));
            Assert.Equal(9 * 11, m.Count(MemberRole.TrussVertical)); // 2 x 5 montants + poincon
            Assert.Equal(9 * 10, m.Count(MemberRole.TrussDiagonal)); // 2 x 5 diagonales
            Assert.Equal(16, m.Count(MemberRole.EavePurlin));      // 8 travees x 2 versants
            Assert.Equal(8 * 2 * 5, m.Count(MemberRole.Purlin));
            Assert.Equal(8, m.Count(MemberRole.RidgePurlin));
            Assert.Equal(8 * 2 * 2, m.Count(MemberRole.SideGirt)); // 2 files x 2 longs pans
            Assert.Equal(2 * 2 * 6 * 2, m.Count(MemberRole.RoofBracing)); // 2 travees x 2 versants x 6 panneaux x croix
            Assert.Equal(2 * 2 * 2, m.Count(MemberRole.WallBracing));
            Assert.Equal(426, m.Members.Count);
            Assert.Equal(0, m.Count(MemberRole.Rafter));
        }

        [Fact]
        public void Les_Profils_Du_Cahier_Des_Charges_Sont_Affectes()
        {
            SteelStructureModel m = Demo();
            Assert.All(m.OfRole(MemberRole.Column), c => Assert.Equal("HEB 300", c.ProfileName));
            Assert.All(m.OfRole(MemberRole.TopChord), c => Assert.Equal("IPE 400", c.ProfileName));
        }

        [Fact]
        public void Les_Cles_Sont_Uniques_Et_Les_Signatures_Aussi()
        {
            SteelStructureModel m = Demo();
            Assert.Equal(m.Members.Count, m.Members.Select(x => x.Key).Distinct().Count());
            // Deux barres de meme signature seraient deux objets superposes dans Revit.
            Assert.Equal(m.Members.Count, m.Members.Select(x => x.Signature).Distinct().Count());
        }

        [Fact]
        public void L_Ame_De_Chaque_Barre_Est_Perpendiculaire_A_Son_Axe()
        {
            foreach (StructuralMember member in Demo().Members)
            {
                Assert.True(Math.Abs(member.WebDirection.Dot(member.Direction)) < 1e-9, member.Key);
                Assert.Equal(1.0, member.WebDirection.Length, 9);
            }
        }

        [Fact]
        public void Les_Poteaux_Ont_L_Ame_Dans_Le_Plan_Du_Portique()
        {
            StructuralMember col = Demo().Find("COL/F03/R");
            Assert.Equal(new Point3(3 * 5375.0, 20000, 0), col.Start);
            Assert.Equal(new Point3(3 * 5375.0, 20000, 6000), col.End);
            Assert.Equal(1.0, col.WebDirection.Y, 9);
        }

        [Fact]
        public void Les_Pannes_Ont_L_Ame_Perpendiculaire_Au_Versant()
        {
            SteelStructureModel m = Demo();
            Vector3 left = m.Find("PURLIN/L/03/B02").WebDirection;
            Vector3 right = m.Find("PURLIN/R/03/B02").WebDirection;
            double slope = Math.Atan(0.3);
            Assert.Equal(-Math.Sin(slope), left.Y, 9);
            Assert.Equal(Math.Cos(slope), left.Z, 9);
            Assert.Equal(Math.Sin(slope), right.Y, 9);
            // Lisses : ame horizontale, tournee vers l'exterieur.
            Assert.Equal(-1.0, m.Find("GIRT/L/01/B00").WebDirection.Y, 9);
        }

        /// <summary>Distance d'un point a une droite.</summary>
        private static double DistanceToLine(Point3 p, Point3 a, Point3 b)
        {
            Vector3 ab = b - a;
            return (p - a).Cross(ab).Length / ab.Length;
        }

        [Fact]
        public void Chaque_Barre_D_Ame_Relie_Les_Deux_Membrures()
        {
            SteelStructureModel m = Demo();
            foreach (StructuralMember web in m.Members.Where(x => x.Role == MemberRole.TrussVertical || x.Role == MemberRole.TrussDiagonal))
            {
                string frame = web.Key.Split('/')[1];
                StructuralMember bottom = m.Find("BCHORD/" + frame);
                StructuralMember topL = m.Find("TCHORD/" + frame + "/L");
                StructuralMember topR = m.Find("TCHORD/" + frame + "/R");

                foreach (Point3 end in new[] { web.Start, web.End })
                {
                    bool onBottom = DistanceToLine(end, bottom.Start, bottom.End) < 0.01;
                    bool onTop = DistanceToLine(end, topL.Start, topL.End) < 0.01 || DistanceToLine(end, topR.Start, topR.End) < 0.01;
                    Assert.True(onBottom || onTop, web.Key + " : extremite " + end + " hors des membrures");
                }
                // Une extremite sur chaque membrure, jamais deux sur la meme.
                bool startTop = web.Start.Z > web.End.Z;
                Point3 high = startTop ? web.Start : web.End;
                Point3 low = startTop ? web.End : web.Start;
                Assert.Equal(6000.0, low.Z, 6);
                Assert.True(high.Z > 6000.0 + 1.0, web.Key);
            }
        }

        [Fact]
        public void Les_Diagonales_Pratt_Descendent_Vers_Le_Milieu_De_La_Portee()
        {
            SteelStructureModel m = Demo();
            foreach (StructuralMember d in m.OfRole(MemberRole.TrussDiagonal))
            {
                Point3 high = d.Start.Z > d.End.Z ? d.Start : d.End;
                Point3 low = d.Start.Z > d.End.Z ? d.End : d.Start;
                Assert.True(Math.Abs(low.Y - 10000.0) < Math.Abs(high.Y - 10000.0), d.Key);
            }
        }

        [Fact]
        public void Les_Diagonales_Howe_Montent_Vers_Le_Milieu_De_La_Portee()
        {
            SteelProjectConfig c = SteelProjectConfig.CreateDemoHangar();
            c.Structure.TrussType = TrussType.Howe;
            SteelStructureModel m = SteelStructureGenerator.Generate(c).Model;
            Assert.Equal(9 * 10, m.Count(MemberRole.TrussDiagonal));
            foreach (StructuralMember d in m.OfRole(MemberRole.TrussDiagonal))
            {
                Point3 high = d.Start.Z > d.End.Z ? d.Start : d.End;
                Point3 low = d.Start.Z > d.End.Z ? d.End : d.Start;
                Assert.True(Math.Abs(high.Y - 10000.0) < Math.Abs(low.Y - 10000.0), d.Key);
            }
        }

        [Fact]
        public void La_Ferme_Warren_N_A_Que_Le_Poincon_Comme_Montant()
        {
            SteelProjectConfig c = SteelProjectConfig.CreateDemoHangar();
            c.Structure.TrussType = TrussType.Warren;
            SteelStructureModel m = SteelStructureGenerator.Generate(c).Model;
            Assert.Equal(9, m.Count(MemberRole.TrussVertical));
            Assert.Equal(9 * 2 * 5, m.Count(MemberRole.TrussDiagonal));
        }

        [Theory]
        [InlineData(TrussType.Pratt)]
        [InlineData(TrussType.Howe)]
        [InlineData(TrussType.Warren)]
        public void Chaque_Demi_Ferme_Est_Triangulee(TrussType type)
        {
            // Treillis plan isostatique : b = 2 j - 3. On compte les noeuds reellement utilises
            // et les barres en decoupant les membrures a chaque noeud.
            for (int n = 1; n <= 9; n++)
            {
                var webs = SteelStructureGenerator.TrussWebs(type, n).ToList();
                var nodes = new HashSet<(int, bool)> { (0, true), (n, true), (n, false) }; // talon, faitage, pied de poincon
                foreach (var w in webs) { nodes.Add((w.FromIndex, w.FromTop)); nodes.Add((w.ToIndex, w.ToTop)); }
                int topNodes = nodes.Count(x => x.Item2);                 // talon compris
                int bottomNodes = nodes.Count(x => !x.Item2) + 1;          // + talon, commun aux deux membrures
                int bars = webs.Count + 1 /* poincon */ + (topNodes - 1) + (bottomNodes - 1);
                int joints = nodes.Count;                                  // le talon compte une fois
                Assert.True(bars == 2 * joints - 3,
                    string.Format("{0}, n = {1} : {2} barres pour {3} noeuds", type, n, bars, joints));
            }
        }

        [Fact]
        public void Les_Pannes_Tombent_Sur_Les_Noeuds_De_La_Membrure_Superieure()
        {
            SteelStructureModel m = Demo();
            StructuralMember chord = m.Find("TCHORD/F02/L");
            foreach (StructuralMember p in m.Members.Where(x => x.Key.StartsWith("PURLIN/L/") && x.BayIndex == 2))
            {
                Assert.Equal(2 * 5375.0, p.Start.X, 6);
                Assert.True(DistanceToLine(p.Start, chord.Start, chord.End) < 0.01, p.Key);
                // ... et sur un montant de la ferme : panne au noeud, pas en travee de membrure.
                int line = int.Parse(p.Key.Split('/')[2]);
                StructuralMember vertical = m.Find("VERT/F02/L/" + line.ToString("00"));
                Assert.True(vertical.Start.IsAlmostEqualTo(p.Start) || vertical.End.IsAlmostEqualTo(p.Start), p.Key);
            }
        }

        [Fact]
        public void La_Poutre_Au_Vent_Est_Dans_Le_Plan_Du_Versant()
        {
            SteelStructureModel m = Demo();
            foreach (StructuralMember b in m.OfRole(MemberRole.RoofBracing))
            {
                Assert.True(Math.Abs(b.WebDirection.Dot(b.Direction)) < 1e-9, b.Key); // la normale du versant est perpendiculaire
                Assert.Contains(b.BayIndex, new[] { 0, 7 });
            }
        }

        [Fact]
        public void Le_Portique_A_Ame_Pleine_A_Deux_Arbaletriers_Par_Portique()
        {
            SteelProjectConfig c = SteelProjectConfig.CreateDemoHangar();
            c.Structure.System = StructuralSystem.PortalFrame;
            SteelStructureModel m = SteelStructureGenerator.Generate(c).Model;

            Assert.Equal(18, m.Count(MemberRole.Rafter));
            Assert.Equal(0, m.Count(MemberRole.TopChord) + m.Count(MemberRole.TrussDiagonal) + m.Count(MemberRole.TrussVertical));
            StructuralMember rafter = m.Find("RAFTER/F00/L");
            Assert.Equal(new Point3(0, 0, 6000), rafter.Start);
            Assert.Equal(new Point3(0, 10000, 9000), rafter.End);
        }

        [Fact]
        public void Les_Composants_Desactives_Ne_Sont_Pas_Generes()
        {
            SteelProjectConfig c = SteelProjectConfig.CreateDemoHangar();
            c.Components.Purlins = false;
            c.Components.SideGirts = false;
            c.Components.Bracing = false;
            SteelStructureModel m = SteelStructureGenerator.Generate(c).Model;
            Assert.Equal(18 + 9 * 24, m.Members.Count);
        }

        [Fact]
        public void Une_Configuration_Invalide_Ne_Produit_Aucun_Modele()
        {
            SteelProjectConfig c = SteelProjectConfig.CreateDemoHangar();
            c.Bracing.BracedBays = new List<int> { 0, 8 }; // la travee 8 n'existe pas (0 a 7)
            GenerationResult r = SteelStructureGenerator.Generate(c);
            Assert.False(r.Success);
            Assert.Contains(r.Messages, m => m.Path == "bracing.braced_bays" && m.Text.Contains("0 a 7"));
        }

        [Fact]
        public void La_Generation_Est_Deterministe()
        {
            var first = Demo().Members.Select(x => x.Key + "=" + x.Signature).ToList();
            var second = Demo().Members.Select(x => x.Key + "=" + x.Signature).ToList();
            Assert.Equal(first, second);
        }
    }
}

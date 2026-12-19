using System.Collections.Generic;
using System.Linq;
using DanCI.BOQ.Core.Dashboard;
using DanCI.BOQ.Core.Model;
using Xunit;

namespace DanCI.BOQ.Tests
{
    /// <summary>Le vrai batiment du tableau de bord (0.124.0) : formes de la maquette regroupees par niveau.</summary>
    public class BuildingModel3DTests
    {
        private static ElementQuantity Q(long id, string level) => new ElementQuantity { ElementId = id, Level = level, Category = "OST_Walls", Kind = "Volume", Value = 1 };

        private static ElementGeometry Box(long id, double x0, double y0, double z0, double x1, double y1, double z1)
        {
            var g = new ElementGeometry { Key = ModelGeometry.KeyOf(null, id) };
            g.AddBox(x0, y0, z0, x1, y1, z1);
            return g;
        }

        [Fact]
        public void Formes_regroupees_par_niveau_du_bas_vers_le_haut_et_centrees()
        {
            var geo = new ModelGeometry();
            geo.Add(Box(1, 1000, 2000, 10, 1010, 2004, 13));   // RDC
            geo.Add(Box(2, 1000, 2000, 13, 1010, 2004, 16));   // R+1
            geo.Add(Box(3, 1002, 2001, 10, 1003, 2002, 11));   // sans quantite : "autres"
            var piece = Box(4, 1000, 2000, 10, 1010, 2004, 13);
            piece.IsSpace = true;                                // les pieces ne sont pas montrees
            geo.Add(piece);
            var m = BuildingModel3D.Build(geo, new[] { Q(2, "R+1"), Q(1, "RDC") }, new List<string> { "RDC", "R+1" });

            Assert.Equal(new[] { "RDC", "R+1", null }, m.Levels.Select(l => l.Level).ToArray());
            Assert.Equal(new[] { 0, 1, -1 }, m.Levels.Select(l => l.Index).ToArray());
            Assert.Equal(3, m.ElementCount);
            Assert.Equal(10, m.SizeX, 3);
            Assert.Equal(4, m.SizeY, 3);
            Assert.Equal(6, m.SizeZ, 3);
            // Centre au milieu en plan, sol a z = 0 : pas de grands nombres dans l'affichage.
            float[] all = m.Levels.SelectMany(l => l.Positions).ToArray();
            Assert.Equal(-5f, Enumerable.Range(0, all.Length / 3).Min(i => all[i * 3]), 3);
            Assert.Equal(5f, Enumerable.Range(0, all.Length / 3).Max(i => all[i * 3]), 3);
            Assert.Equal(0f, Enumerable.Range(0, all.Length / 3).Min(i => all[i * 3 + 2]), 3);
        }

        [Fact]
        public void Points_invalides_ecartes_et_plafond_de_triangles_respecte()
        {
            var geo = new ModelGeometry();
            var bad = new ElementGeometry { Key = ModelGeometry.KeyOf(null, 9) };
            bad.AddTriangle(0, 0, 0, double.NaN, 0, 0, 0, 1, 0);
            geo.Add(bad);
            for (int i = 1; i <= 5; i++) geo.Add(Box(i, 0, 0, i, 1, 1, i + 1));   // 12 triangles chacun
            var m = BuildingModel3D.Build(geo, Enumerable.Range(1, 5).Select(i => Q(i, "N" + i)), new List<string> { "N1", "N2", "N3", "N4", "N5" }, 30);

            Assert.True(m.TriangleCount <= 30);
            Assert.Equal(new[] { "N1", "N2" }, m.Levels.Select(l => l.Level).ToArray());   // les niveaux bas d'abord
            Assert.Equal(4, m.SkippedElements);                                             // 1 invalide + 3 au-dela du plafond
            Assert.DoesNotContain(m.Levels.SelectMany(l => l.Positions), v => float.IsNaN(v));
        }

        [Fact]
        public void Sans_formes_le_batiment_est_vide()
        {
            Assert.True(BuildingModel3D.Build(null, null, null).IsEmpty);
            Assert.True(BuildingModel3D.Build(new ModelGeometry(), new ElementQuantity[0], new List<string>()).IsEmpty);
        }
    }
}

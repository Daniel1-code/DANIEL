using System.Collections.Generic;
using System.Linq;
using DanCI.BOQ.Core.Dashboard;
using DanCI.BOQ.Core.Model;
using Xunit;

namespace DanCI.BOQ.Tests
{
    /// <summary>Batiment du tableau de bord (0.140.0) : objets egares ecartes, elements hors metre ranges par niveau.</summary>
    public class BuildingFarAwayTests
    {
        private static ElementGeometry Cube(string key, double x, double y, double z = 0, string level = null, bool context = false)
        {
            var g = new ElementGeometry { Key = key, Level = level, IsContext = context };
            g.AddBox(x, y, z, x + 1, y + 1, z + 3);
            return g;
        }

        [Fact]
        public void Objet_egare_ecarte_et_niveau_des_elements_hors_metre()
        {
            var geo = new ModelGeometry();
            for (int i = 0; i < 20; i++) geo.Add(Cube("|" + i, i % 5 * 4, i / 5 * 4));
            geo.Add(Cube("|900", 5000, 3000));                                   // repere oublie a 5 km
            geo.Add(Cube("|901", 2, 2, 3, level: "R+1", context: true));         // escalier hors metre
            var q = Enumerable.Range(0, 20).Select(i => new ElementQuantity { ElementId = i, Level = "RDC" }).ToList();
            BuildingModel3D m = BuildingModel3D.Build(geo, q, new List<string> { "RDC", "R+1" });
            Assert.Equal(1, m.FarElements);
            Assert.Equal(21, m.ElementCount);
            Assert.Equal(1, m.ContextElements);
            Assert.True(m.SizeX < 30);
            Assert.Equal(1, m.Levels.Single(l => l.Level == "R+1").ElementCount);
        }

        [Fact]
        public void Petit_modele_rien_n_est_ecarte()
        {
            var parts = new List<ElementGeometry> { Cube("|1", 0, 0), Cube("|2", 900, 0) };
            Assert.Empty(BuildingModel3D.FarAway(parts));
        }
    }
}

using System.Collections.Generic;
using System.Linq;
using DanCI.BOQ.Core.Dashboard;
using DanCI.BOQ.Core.Model;
using Xunit;

namespace DanCI.BOQ.Tests
{
    /// <summary>0.225.0 : dalle de site (toposolide) montree si elle a l'emprise du projet ; enveloppe avant les details.</summary>
    public class BuildingGroundTests
    {
        private static ElementGeometry Box(long id, double x0, double y0, double z0, double x1, double y1, double z1, bool context = false, bool ground = false, int priority = 0)
        {
            var g = new ElementGeometry { Key = ModelGeometry.KeyOf(null, id), IsContext = context, IsGround = ground, Priority = priority };
            g.AddBox(x0, y0, z0, x1, y1, z1);
            return g;
        }

        [Fact]
        public void Dalle_de_parking_montree_grand_terrain_ecarte()
        {
            var geo = new ModelGeometry();
            geo.Add(Box(1, 0, 0, 0, 0.3, 0.3, 4));                                    // poteau
            geo.Add(Box(2, 60, 0, 0, 60.3, 0.3, 4));                                  // poteau
            geo.Add(Box(3, -5, -10, -0.3, 65, 12, 0, context: true, ground: true));    // dalle du parking : gardee
            BuildingModel3D kept = BuildingModel3D.Build(geo, null, new List<string>());
            Assert.Equal(3, kept.ElementCount);
            Assert.Equal(0, kept.LargeGrounds);

            var geo2 = new ModelGeometry();
            geo2.Add(Box(1, 0, 0, 0, 0.3, 0.3, 4));
            geo2.Add(Box(2, 60, 0, 0, 60.3, 0.3, 4));
            geo2.Add(Box(3, -500, -500, -1, 500, 500, 0, context: true, ground: true)); // terrain de 1 km : ecarte
            BuildingModel3D dropped = BuildingModel3D.Build(geo2, null, new List<string>());
            Assert.Equal(2, dropped.ElementCount);
            Assert.Equal(1, dropped.LargeGrounds);
            Assert.True(dropped.SizeX < 100);
        }

        [Fact]
        public void Toit_avant_les_voitures_quand_la_place_manque()
        {
            var geo = new ModelGeometry();
            geo.Add(Box(1, 0, 0, 0, 1, 1, 1));                                       // metre : 12 triangles
            geo.Add(Box(5, 0, 0, 0, 2, 2, 1, context: true, priority: 5));          // voiture (id plus petit)
            geo.Add(Box(9, 0, 0, 3, 2, 2, 4, context: true, priority: 0));          // toit
            BuildingModel3D m = BuildingModel3D.Build(geo, null, new List<string>(), maxTriangles: 24);
            Assert.Equal(2, m.ElementCount);
            Assert.Equal(1, m.SkippedElements);
            float maxZ = m.Levels.SelectMany(l => l.Positions.Where((v, i) => i % 3 == 2)).Max();
            Assert.Equal(4, maxZ, 3);                                                  // le toit est dessine
        }
    }
}

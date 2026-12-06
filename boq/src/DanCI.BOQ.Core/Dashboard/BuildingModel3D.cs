using System;
using System.Collections.Generic;
using System.Linq;
using DanCI.BOQ.Core.Model;

namespace DanCI.BOQ.Core.Dashboard
{
    /// <summary>Les triangles d'un niveau du vrai batiment (coordonnees en metres, centrees, axe Z vers le haut).</summary>
    public sealed class LevelMesh
    {
        /// <summary>Nom du niveau Revit ; null = elements sans niveau du tableau (fondations hors niveau, forfaits...).</summary>
        public string Level { get; set; }
        /// <summary>Index du niveau dans <see cref="DashboardVisuals.Levels"/> (du bas vers le haut), -1 = autres.</summary>
        public int Index { get; set; } = -1;
        /// <summary>x, y, z de chaque sommet ; 9 valeurs par triangle.</summary>
        public List<float> Positions { get; } = new List<float>();
        public int TriangleCount => Positions.Count / 9;
        public int ElementCount { get; set; }
    }

    /// <summary>
    /// Le VRAI batiment pour le tableau de bord (0.124.0) : les formes 3D lues dans Revit (memes que la
    /// maquette 3D exportee), regroupees par niveau. Rien n'est dessine qui ne vienne de la maquette.
    /// Coordonnees centrees sur le batiment (pas de grands nombres), points invalides retires, nombre de
    /// triangles plafonne pour que l'affichage reste fluide.
    /// </summary>
    public sealed class BuildingModel3D
    {
        /// <summary>Triangles maximum affiches dans le tableau de bord.</summary>
        public const int MaxTriangles = 400000;

        public List<LevelMesh> Levels { get; } = new List<LevelMesh>();
        public double SizeX { get; set; }
        public double SizeY { get; set; }
        public double SizeZ { get; set; }
        public int TriangleCount => Levels.Sum(l => l.TriangleCount);
        public int ElementCount => Levels.Sum(l => l.ElementCount);
        public int SkippedElements { get; set; }
        public bool IsEmpty => TriangleCount == 0;

        /// <param name="geometry">Formes lues dans Revit.</param>
        /// <param name="quantities">Quantites du BOQ (donnent le niveau de chaque element).</param>
        /// <param name="levelOrder">Niveaux du tableau de bord, du bas vers le haut.</param>
        public static BuildingModel3D Build(ModelGeometry geometry, IEnumerable<ElementQuantity> quantities, IList<string> levelOrder, int maxTriangles = MaxTriangles)
        {
            var model = new BuildingModel3D();
            if (geometry == null || geometry.Elements.Count == 0) return model;
            levelOrder = levelOrder ?? new List<string>();

            // Niveau de chaque element (premiere quantite rencontree).
            var levelOf = new Dictionary<string, string>(StringComparer.Ordinal);
            foreach (ElementQuantity q in quantities ?? Enumerable.Empty<ElementQuantity>())
            {
                if (q == null) continue;
                string key = ModelGeometry.KeyOf(q);
                if (!levelOf.ContainsKey(key)) levelOf[key] = q.Level;
            }

            // Boite du batiment (elements valides seulement, pieces exclues : on montre la construction).
            var parts = geometry.Elements.Values.Where(g => !g.IsSpace && g.TriangleCount > 0 && AllFinite(g.Positions)).ToList();
            model.SkippedElements = geometry.Elements.Values.Count(g => !g.IsSpace) - parts.Count;
            if (parts.Count == 0) return model;
            double minX = double.MaxValue, minY = double.MaxValue, minZ = double.MaxValue;
            double maxX = double.MinValue, maxY = double.MinValue, maxZ = double.MinValue;
            foreach (ElementGeometry g in parts)
            {
                for (int i = 0; i < g.Positions.Count; i += 3)
                {
                    double x = g.Positions[i], y = g.Positions[i + 1], z = g.Positions[i + 2];
                    if (x < minX) minX = x; if (x > maxX) maxX = x;
                    if (y < minY) minY = y; if (y > maxY) maxY = y;
                    if (z < minZ) minZ = z; if (z > maxZ) maxZ = z;
                }
            }
            double cx = (minX + maxX) / 2, cy = (minY + maxY) / 2;
            model.SizeX = maxX - minX;
            model.SizeY = maxY - minY;
            model.SizeZ = maxZ - minZ;

            var byLevel = new Dictionary<string, LevelMesh>(StringComparer.Ordinal);
            var others = new LevelMesh { Level = null, Index = -1 };
            // Les plus petits elements d'abord n'ont pas de sens : on garde l'ordre des niveaux, puis le plafond.
            int budget = Math.Max(0, maxTriangles);
            foreach (ElementGeometry g in parts.OrderBy(p => RankOf(levelOf, p.Key, levelOrder)).ThenBy(p => p.Key, StringComparer.Ordinal))
            {
                if (g.TriangleCount > budget)
                {
                    model.SkippedElements++;
                    continue;
                }
                levelOf.TryGetValue(g.Key, out string level);
                int index = level == null ? -1 : levelOrder.IndexOf(level);
                LevelMesh mesh;
                if (index < 0) mesh = others;
                else if (!byLevel.TryGetValue(level, out mesh))
                {
                    mesh = new LevelMesh { Level = level, Index = index };
                    byLevel[level] = mesh;
                }
                for (int i = 0; i < g.Positions.Count; i += 3)
                {
                    mesh.Positions.Add((float)(g.Positions[i] - cx));
                    mesh.Positions.Add((float)(g.Positions[i + 1] - cy));
                    mesh.Positions.Add((float)(g.Positions[i + 2] - minZ));
                }
                mesh.ElementCount++;
                budget -= g.TriangleCount;
            }
            model.Levels.AddRange(byLevel.Values.OrderBy(m => m.Index));
            if (others.TriangleCount > 0) model.Levels.Add(others);
            return model;
        }

        private static int RankOf(Dictionary<string, string> levelOf, string key, IList<string> order)
        {
            if (!levelOf.TryGetValue(key, out string level) || level == null) return int.MaxValue;
            int i = order.IndexOf(level);
            return i < 0 ? int.MaxValue : i;
        }

        private static bool AllFinite(List<double> values)
        {
            foreach (double v in values)
            {
                if (double.IsNaN(v) || double.IsInfinity(v) || Math.Abs(v) > 1e6) return false;
            }
            return true;
        }
    }
}

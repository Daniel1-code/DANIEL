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
        /// <summary>Elements ecartes car tres loin du batiment (objet egare, point de repere...) (0.140.0).</summary>
        public int FarElements { get; set; }
        /// <summary>Elements montres qui ne sont pas dans le metre (escaliers, garde-corps...) (0.140.0).</summary>
        public int ContextElements { get; set; }
        /// <summary>Sols de site (toposolides) bien plus grands que le projet, non montres (0.225.0).</summary>
        public int LargeGrounds { get; set; }
        /// <summary>Ce qui est montre et ce qui ne l'est pas, en clair (affiche sous le batiment) (0.140.0).</summary>
        public string Note { get; set; }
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
            // Elements hors metre : niveau lu dans Revit (0.140.0).
            foreach (ElementGeometry g in geometry.Elements.Values)
            {
                if (g != null && !string.IsNullOrEmpty(g.Level) && !levelOf.ContainsKey(g.Key)) levelOf[g.Key] = g.Level;
            }

            // Boite du batiment (elements valides seulement, pieces exclues : on montre la construction).
            var parts = geometry.Elements.Values.Where(g => !g.IsSpace && g.TriangleCount > 0 && AllFinite(g.Positions)).ToList();
            model.SkippedElements = geometry.Elements.Values.Count(g => !g.IsSpace) - parts.Count;
            // Objets egares tres loin du batiment : ils rapetissaient le batiment a l'ecran (0.140.0).
            List<ElementGeometry> far = FarAway(parts);
            if (far.Count > 0)
            {
                var drop = new HashSet<ElementGeometry>(far);
                parts = parts.Where(p => !drop.Contains(p)).ToList();
                model.FarElements = far.Count;
            }
            // 0.225.0 : sol du site (toposolide) garde seulement s'il a a peu pres l'emprise du reste du projet.
            List<ElementGeometry> grounds = parts.Where(p => p.IsGround).ToList();
            if (grounds.Count > 0)
            {
                List<ElementGeometry> rest = parts.Where(p => !p.IsGround).ToList();
                var big = new HashSet<ElementGeometry>(grounds.Where(g => rest.Count == 0 || IsTooBig(g, rest)));
                if (big.Count > 0)
                {
                    parts = parts.Where(p => !big.Contains(p)).ToList();
                    model.LargeGrounds = big.Count;
                }
            }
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
            foreach (ElementGeometry g in parts.OrderBy(p => p.IsContext ? 1 : 0).ThenBy(p => p.IsContext ? p.Priority : 0).ThenBy(p => RankOf(levelOf, p.Key, levelOrder)).ThenBy(p => p.Key, StringComparer.Ordinal))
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
                if (g.IsContext) model.ContextElements++;
                budget -= g.TriangleCount;
            }
            model.Levels.AddRange(byLevel.Values.OrderBy(m => m.Index));
            if (others.TriangleCount > 0) model.Levels.Add(others);
            return model;
        }

        /// <summary>
        /// Elements dont le centre est tres loin du gros du batiment : au-dela de l'etendue des centres (5e-95e centile)
        /// augmentee de cette etendue (au moins 50 m) de chaque cote. Rien n'est ecarte sous 10 elements.
        /// </summary>
        public static List<ElementGeometry> FarAway(IList<ElementGeometry> parts)
        {
            var result = new List<ElementGeometry>();
            if (parts == null || parts.Count < 10) return result;
            var centers = parts.Select(g => (G: g, X: Center(g.Positions, 0), Y: Center(g.Positions, 1))).ToList();
            List<double> xs = centers.Select(c => c.X).OrderBy(v => v).ToList();
            List<double> ys = centers.Select(c => c.Y).OrderBy(v => v).ToList();
            double x0 = Pct(xs, 0.05), x1 = Pct(xs, 0.95), y0 = Pct(ys, 0.05), y1 = Pct(ys, 0.95);
            double mx = Math.Max(50, x1 - x0), my = Math.Max(50, y1 - y0);
            foreach (var c in centers)
            {
                if (c.X < x0 - mx || c.X > x1 + mx || c.Y < y0 - my || c.Y > y1 + my) result.Add(c.G);
            }
            return result;
        }

        /// <summary>
        /// Vrai si le sol deborde largement le reste : plus de 2 fois sa longueur ou sa largeur (et de plus de 20 m).
        /// </summary>
        public static bool IsTooBig(ElementGeometry ground, IList<ElementGeometry> rest)
        {
            double Ext(IEnumerable<ElementGeometry> gs, int axis)
            {
                double min = double.MaxValue, max = double.MinValue;
                foreach (ElementGeometry g in gs)
                    for (int i = axis; i < g.Positions.Count; i += 3) { if (g.Positions[i] < min) min = g.Positions[i]; if (g.Positions[i] > max) max = g.Positions[i]; }
                return max >= min ? max - min : 0;
            }
            // On compare la plus grande dimension en plan : une file de poteaux etroite
            // ne doit pas faire ecarter la dalle qui la porte.
            var one = new[] { ground };
            double gr = System.Math.Max(Ext(one, 0), Ext(one, 1));
            double r = System.Math.Max(Ext(rest, 0), Ext(rest, 1));
            return gr > 2 * r && gr - r > 20;
        }

        private static double Center(List<double> pos, int axis)
        {
            double min = double.MaxValue, max = double.MinValue;
            for (int i = axis; i < pos.Count; i += 3)
            {
                if (pos[i] < min) min = pos[i];
                if (pos[i] > max) max = pos[i];
            }
            return (min + max) / 2;
        }

        private static double Pct(List<double> sorted, double p) => sorted[(int)Math.Round((sorted.Count - 1) * p)];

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

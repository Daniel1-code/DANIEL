using System;
using System.Collections.Generic;

namespace DanCI.Structural.Engine.Analysis
{
    /// <summary>Appui d'un noeud du modele plan.</summary>
    public enum SupportKind
    {
        Free,
        Pinned,
        Fixed
    }

    /// <summary>Noeud du modele plan (mm). X horizontal, Y vertical vers le haut.</summary>
    public sealed class FrameNode
    {
        public string Name { get; set; }
        public double X { get; set; }
        public double Y { get; set; }
        public SupportKind Support { get; set; }
        internal int Index { get; set; }
    }

    /// <summary>Barre du modele plan : section constante, liaison rigide a ses deux noeuds.</summary>
    public sealed class FrameMember
    {
        public string Name { get; set; }
        public FrameNode Start { get; set; }
        public FrameNode End { get; set; }
        public double AreaMm2 { get; set; }
        public double InertiaMm4 { get; set; }
        public double ElasticModulusMPa { get; set; }

        public double Length => Math.Sqrt(Math.Pow(End.X - Start.X, 2) + Math.Pow(End.Y - Start.Y, 2));
        public double Cos => (End.X - Start.X) / Length;
        public double Sin => (End.Y - Start.Y) / Length;
    }

    /// <summary>
    /// Cas de charge : charges reparties sur les barres, exprimees dans le repere GLOBAL
    /// (N/mm par mm de longueur de barre), et forces aux noeuds (N).
    /// </summary>
    public sealed class FrameLoadCase
    {
        public string Name { get; set; }
        public Dictionary<FrameMember, (double qx, double qy)> MemberLoads { get; } =
            new Dictionary<FrameMember, (double qx, double qy)>();
        public Dictionary<FrameNode, (double fx, double fy)> NodeLoads { get; } =
            new Dictionary<FrameNode, (double fx, double fy)>();

        public FrameLoadCase AddMemberLoad(FrameMember member, double qx, double qy)
        {
            MemberLoads.TryGetValue(member, out var current);
            MemberLoads[member] = (current.qx + qx, current.qy + qy);
            return this;
        }

        public FrameLoadCase AddNodeLoad(FrameNode node, double fx, double fy)
        {
            NodeLoads.TryGetValue(node, out var current);
            NodeLoads[node] = (current.fx + fx, current.fy + fy);
            return this;
        }

        /// <summary>Combinaison lineaire de cas : somme des charges multipliees par leur coefficient.</summary>
        public static FrameLoadCase Combine(string name, IEnumerable<(FrameLoadCase lc, double factor)> parts)
        {
            var result = new FrameLoadCase { Name = name };
            foreach (var (lc, factor) in parts)
            {
                if (lc == null || factor == 0) continue;
                foreach (var kv in lc.MemberLoads) result.AddMemberLoad(kv.Key, kv.Value.qx * factor, kv.Value.qy * factor);
                foreach (var kv in lc.NodeLoads) result.AddNodeLoad(kv.Key, kv.Value.fx * factor, kv.Value.fy * factor);
            }
            return result;
        }
    }

    /// <summary>Efforts internes en une section d'une barre (N, N.mm), repere local.</summary>
    public struct SectionForces
    {
        /// <summary>Abscisse depuis le noeud de depart (mm).</summary>
        public double X;
        /// <summary>Effort normal, positif en TRACTION.</summary>
        public double N;
        public double V;
        /// <summary>Moment, positif quand la fibre inferieure locale est tendue.</summary>
        public double M;
    }

    /// <summary>Resultats d'un cas de charge.</summary>
    public sealed class FrameResult
    {
        internal double[] Displacements;
        internal Dictionary<FrameMember, double[]> EndForces = new Dictionary<FrameMember, double[]>();
        internal Dictionary<FrameMember, (double qa, double qt)> LocalLoads =
            new Dictionary<FrameMember, (double qa, double qt)>();

        public string Name { get; internal set; }

        /// <summary>Deplacements du noeud : ux, uy (mm), rotation (rad).</summary>
        public (double ux, double uy, double rz) Displacement(FrameNode node)
        {
            int i = node.Index * 3;
            return (Displacements[i], Displacements[i + 1], Displacements[i + 2]);
        }

        /// <summary>Reaction d'appui (N, N.mm) dans le repere global.</summary>
        public (double rx, double ry, double mz) Reaction(FrameNode node) => Reactions[node];

        internal Dictionary<FrameNode, (double, double, double)> Reactions =
            new Dictionary<FrameNode, (double, double, double)>();

        /// <summary>Efforts internes a l'abscisse x (mm) depuis le noeud de depart.</summary>
        public SectionForces At(FrameMember member, double x)
        {
            double[] f = EndForces[member];
            LocalLoads.TryGetValue(member, out var q);
            return new SectionForces
            {
                X = x,
                N = -f[0] - q.qa * x,
                V = f[1] + q.qt * x,
                M = -f[2] + f[1] * x + q.qt * x * x / 2.0
            };
        }

        /// <summary>Efforts en n+1 sections equireparties le long de la barre.</summary>
        public List<SectionForces> Along(FrameMember member, int divisions = 20)
        {
            var list = new List<SectionForces>();
            double l = member.Length;
            for (int i = 0; i <= divisions; i++) list.Add(At(member, l * i / divisions));
            return list;
        }
    }

    /// <summary>
    /// Modele plan de portique, analyse elastique au premier ordre par la methode des
    /// deplacements (3 degres de liberte par noeud). Le moteur s'en sert pour obtenir les
    /// efforts N, V, M qu'il verifie ensuite a l'EN 1993-1-1 : Revit ne calcule pas
    /// d'efforts internes.
    /// </summary>
    public sealed class FrameModel2D
    {
        public List<FrameNode> Nodes { get; } = new List<FrameNode>();
        public List<FrameMember> Members { get; } = new List<FrameMember>();

        public FrameNode AddNode(string name, double x, double y, SupportKind support = SupportKind.Free)
        {
            var node = new FrameNode { Name = name, X = x, Y = y, Support = support, Index = Nodes.Count };
            Nodes.Add(node);
            return node;
        }

        public FrameMember AddMember(string name, FrameNode start, FrameNode end, double area,
                                     double inertia, double e = 210000.0)
        {
            var member = new FrameMember
            {
                Name = name, Start = start, End = end, AreaMm2 = area, InertiaMm4 = inertia,
                ElasticModulusMPa = e
            };
            Members.Add(member);
            return member;
        }

        public FrameResult Solve(FrameLoadCase loads)
        {
            int dof = Nodes.Count * 3;
            var k = new double[dof, dof];
            var f = new double[dof];
            var result = new FrameResult { Name = loads.Name };

            foreach (FrameMember m in Members)
            {
                double[,] kg = GlobalStiffness(m);
                int[] map = Map(m);
                for (int i = 0; i < 6; i++)
                    for (int j = 0; j < 6; j++)
                        k[map[i], map[j]] += kg[i, j];

                loads.MemberLoads.TryGetValue(m, out var q);
                double c = m.Cos, s = m.Sin, l = m.Length;
                double qa = q.qx * c + q.qy * s;
                double qt = -q.qx * s + q.qy * c;
                result.LocalLoads[m] = (qa, qt);
                double[] feqLocal = { qa * l / 2, qt * l / 2, qt * l * l / 12, qa * l / 2, qt * l / 2, -qt * l * l / 12 };
                double[] feqGlobal = ToGlobal(feqLocal, c, s);
                for (int i = 0; i < 6; i++) f[map[i]] += feqGlobal[i];
            }
            foreach (var kv in loads.NodeLoads)
            {
                f[kv.Key.Index * 3] += kv.Value.fx;
                f[kv.Key.Index * 3 + 1] += kv.Value.fy;
            }

            var restrained = new bool[dof];
            foreach (FrameNode n in Nodes)
            {
                if (n.Support == SupportKind.Free) continue;
                restrained[n.Index * 3] = true;
                restrained[n.Index * 3 + 1] = true;
                if (n.Support == SupportKind.Fixed) restrained[n.Index * 3 + 2] = true;
            }

            var free = new List<int>();
            for (int i = 0; i < dof; i++) if (!restrained[i]) free.Add(i);
            int nf = free.Count;
            var a = new double[nf, nf];
            var b = new double[nf];
            for (int i = 0; i < nf; i++)
            {
                b[i] = f[free[i]];
                for (int j = 0; j < nf; j++) a[i, j] = k[free[i], free[j]];
            }
            double[] x = SolveLinear(a, b);
            var d = new double[dof];
            for (int i = 0; i < nf; i++) d[free[i]] = x[i];
            result.Displacements = d;

            // Efforts d'extremite (agissant SUR la barre, repere local) : k d - F_eq.
            foreach (FrameMember m in Members)
            {
                int[] map = Map(m);
                double c = m.Cos, s = m.Sin;
                var dg = new double[6];
                for (int i = 0; i < 6; i++) dg[i] = d[map[i]];
                double[] dl = ToLocal(dg, c, s);
                double[,] kl = LocalStiffness(m);
                var (qa, qt) = result.LocalLoads[m];
                double l = m.Length;
                double[] feq = { qa * l / 2, qt * l / 2, qt * l * l / 12, qa * l / 2, qt * l / 2, -qt * l * l / 12 };
                var end = new double[6];
                for (int i = 0; i < 6; i++)
                {
                    double sum = 0;
                    for (int j = 0; j < 6; j++) sum += kl[i, j] * dl[j];
                    end[i] = sum - feq[i];
                }
                result.EndForces[m] = end;
            }

            // Reactions : K d - F aux degres de liberte bloques.
            foreach (FrameNode n in Nodes)
            {
                if (n.Support == SupportKind.Free) continue;
                var r = new double[3];
                for (int i = 0; i < 3; i++)
                {
                    int row = n.Index * 3 + i;
                    double sum = 0;
                    for (int j = 0; j < dof; j++) sum += k[row, j] * d[j];
                    r[i] = sum - f[row];
                }
                result.Reactions[n] = (r[0], r[1], r[2]);
            }
            return result;
        }

        private static int[] Map(FrameMember m)
        {
            int a = m.Start.Index * 3, b = m.End.Index * 3;
            return new[] { a, a + 1, a + 2, b, b + 1, b + 2 };
        }

        private static double[,] LocalStiffness(FrameMember m)
        {
            double l = m.Length, e = m.ElasticModulusMPa, ar = m.AreaMm2, iz = m.InertiaMm4;
            double ea = e * ar / l, k1 = 12 * e * iz / (l * l * l), k2 = 6 * e * iz / (l * l),
                   k3 = 4 * e * iz / l, k4 = 2 * e * iz / l;
            return new double[,]
            {
                { ea, 0, 0, -ea, 0, 0 },
                { 0, k1, k2, 0, -k1, k2 },
                { 0, k2, k3, 0, -k2, k4 },
                { -ea, 0, 0, ea, 0, 0 },
                { 0, -k1, -k2, 0, k1, -k2 },
                { 0, k2, k4, 0, -k2, k3 }
            };
        }

        private static double[,] GlobalStiffness(FrameMember m)
        {
            double[,] kl = LocalStiffness(m);
            double c = m.Cos, s = m.Sin;
            var t = new double[6, 6];
            for (int blk = 0; blk < 2; blk++)
            {
                int o = blk * 3;
                t[o, o] = c; t[o, o + 1] = s;
                t[o + 1, o] = -s; t[o + 1, o + 1] = c;
                t[o + 2, o + 2] = 1;
            }
            var kg = new double[6, 6];
            for (int i = 0; i < 6; i++)
                for (int j = 0; j < 6; j++)
                {
                    double sum = 0;
                    for (int p = 0; p < 6; p++)
                        for (int q = 0; q < 6; q++)
                            sum += t[p, i] * kl[p, q] * t[q, j];
                    kg[i, j] = sum;
                }
            return kg;
        }

        private static double[] ToGlobal(double[] v, double c, double s)
        {
            return new[] { c * v[0] - s * v[1], s * v[0] + c * v[1], v[2],
                           c * v[3] - s * v[4], s * v[3] + c * v[4], v[5] };
        }

        private static double[] ToLocal(double[] v, double c, double s)
        {
            return new[] { c * v[0] + s * v[1], -s * v[0] + c * v[1], v[2],
                           c * v[3] + s * v[4], -s * v[3] + c * v[4], v[5] };
        }

        /// <summary>Elimination de Gauss avec pivot partiel.</summary>
        private static double[] SolveLinear(double[,] a, double[] b)
        {
            int n = b.Length;
            double scale = 0;
            for (int i = 0; i < n; i++) scale = Math.Max(scale, Math.Abs(a[i, i]));
            double tolerance = Math.Max(scale, 1.0) * 1e-10;
            for (int col = 0; col < n; col++)
            {
                int pivot = col;
                for (int r = col + 1; r < n; r++)
                    if (Math.Abs(a[r, col]) > Math.Abs(a[pivot, col])) pivot = r;
                if (Math.Abs(a[pivot, col]) < tolerance)
                {
                    throw new InvalidOperationException(
                        "Structure instable : le portique est un mecanisme (verifier les appuis).");
                }
                if (pivot != col)
                {
                    for (int c = 0; c < n; c++) (a[col, c], a[pivot, c]) = (a[pivot, c], a[col, c]);
                    (b[col], b[pivot]) = (b[pivot], b[col]);
                }
                for (int r = col + 1; r < n; r++)
                {
                    double factor = a[r, col] / a[col, col];
                    if (factor == 0) continue;
                    for (int c = col; c < n; c++) a[r, c] -= factor * a[col, c];
                    b[r] -= factor * b[col];
                }
            }
            var x = new double[n];
            for (int r = n - 1; r >= 0; r--)
            {
                double sum = b[r];
                for (int c = r + 1; c < n; c++) sum -= a[r, c] * x[c];
                x[r] = sum / a[r, r];
            }
            return x;
        }
    }
}

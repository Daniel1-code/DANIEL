using System;
using System.Collections.Generic;
using System.Linq;

namespace DanCI.Structural.Engine.Steel
{
    /// <summary>Point 3D en mm. X le long du batiment, Y dans la portee, Z vers le haut.</summary>
    public readonly struct Point3
    {
        public Point3(double x, double y, double z) { X = x; Y = y; Z = z; }
        public double X { get; }
        public double Y { get; }
        public double Z { get; }

        public double DistanceTo(Point3 o) =>
            Math.Sqrt((X - o.X) * (X - o.X) + (Y - o.Y) * (Y - o.Y) + (Z - o.Z) * (Z - o.Z));

        public static Point3 Lerp(Point3 a, Point3 b, double t) =>
            new Point3(a.X + (b.X - a.X) * t, a.Y + (b.Y - a.Y) * t, a.Z + (b.Z - a.Z) * t);

        public override string ToString() => string.Format("({0:F0}; {1:F0}; {2:F0})", X, Y, Z);
    }

    /// <summary>Role d'une barre dans le hangar : il pilote la categorie et le placement Revit.</summary>
    public enum HangarMemberRole
    {
        Column,
        Rafter,
        Purlin,
        EavesBeam,
        SideRail,
        GablePost,
        RoofBracing,
        WallBracing
    }

    /// <summary>Nature d'un noeud d'assemblage, base du placement des familles d'assemblage.</summary>
    public enum ConnectionKind
    {
        /// <summary>Pied de poteau : platine et tiges d'ancrage.</summary>
        ColumnBase,
        /// <summary>Angle de portique : jarret boulonne poteau-traverse.</summary>
        Eaves,
        /// <summary>Faitage : eclisse boulonnee traverse-traverse.</summary>
        Apex,
        /// <summary>Panne sur traverse : echantignolle.</summary>
        PurlinCleat,
        /// <summary>Tete de potelet sous traverse de pignon.</summary>
        GablePostTop,
        /// <summary>Pied de potelet.</summary>
        GablePostBase
    }

    public sealed class HangarMember
    {
        public HangarMemberRole Role { get; set; }
        public Point3 Start { get; set; }
        public Point3 End { get; set; }
        /// <summary>Designation du profile, ou « Rond 20 » pour un tirant.</summary>
        public string Section { get; set; }
        /// <summary>Indice du portique (barres de portique) ou de la travee (barres longitudinales).</summary>
        public int Index { get; set; }
        public double LengthMm => Start.DistanceTo(End);
    }

    public sealed class HangarConnection
    {
        public ConnectionKind Kind { get; set; }
        public Point3 Location { get; set; }
        public int FrameIndex { get; set; }
        /// <summary>Profile principal concerne (poteau, traverse...).</summary>
        public string Section { get; set; }
    }

    /// <summary>
    /// Geometrie complete d'un hangar : portiques, pannes, sablieres, lisses de bardage,
    /// potelets de pignon, contreventements en croix de Saint-Andre dans les travees de
    /// rive, noeuds d'assemblage et implantation des semelles. Les barres sont decrites
    /// par leur ligne d'axe ; le calage des profiles est l'affaire de la couche Revit.
    /// </summary>
    public sealed class HangarLayout
    {
        public HangarSettings Settings { get; private set; }
        public List<HangarMember> Members { get; } = new List<HangarMember>();
        public List<HangarConnection> Connections { get; } = new List<HangarConnection>();

        /// <summary>Points d'implantation des semelles (dessus de fondation, Z = 0).</summary>
        public List<Point3> Footings { get; } = new List<Point3>();

        /// <summary>Positions des pannes le long d'un versant, en fraction de la longueur de traverse.</summary>
        public List<double> PurlinStations { get; } = new List<double>();

        public double PurlinSpacingMm { get; private set; }

        public IEnumerable<HangarMember> OfRole(HangarMemberRole role) => Members.Where(m => m.Role == role);

        public static HangarLayout Build(HangarSettings s)
        {
            string error = s.Validate();
            if (error != null) throw new ArgumentException(error);

            var layout = new HangarLayout { Settings = s };
            double span = s.SpanMm, h = s.EavesHeightMm, ridge = s.RidgeHeightMm;
            int frames = s.BayCount + 1;
            Func<int, double> frameX = i => i * s.BaySpacingMm;

            // Pannes : espacement egal, au plus PurlinSpacingMax, de la sabliere au faitage.
            int purlinSpaces = (int)Math.Ceiling(s.RafterLengthMm / s.PurlinSpacingMaxMm);
            layout.PurlinSpacingMm = s.RafterLengthMm / purlinSpaces;
            for (int k = 0; k <= purlinSpaces; k++) layout.PurlinStations.Add((double)k / purlinSpaces);

            for (int i = 0; i < frames; i++)
            {
                double x = frameX(i);
                var baseL = new Point3(x, 0, 0);
                var baseR = new Point3(x, span, 0);
                var eavesL = new Point3(x, 0, h);
                var eavesR = new Point3(x, span, h);
                var apex = new Point3(x, span / 2.0, ridge);

                layout.Add(HangarMemberRole.Column, baseL, eavesL, s.ColumnSection, i);
                layout.Add(HangarMemberRole.Column, baseR, eavesR, s.ColumnSection, i);
                layout.Add(HangarMemberRole.Rafter, eavesL, apex, s.RafterSection, i);
                layout.Add(HangarMemberRole.Rafter, apex, eavesR, s.RafterSection, i);

                layout.Footings.Add(baseL);
                layout.Footings.Add(baseR);
                layout.Connect(ConnectionKind.ColumnBase, baseL, i, s.ColumnSection);
                layout.Connect(ConnectionKind.ColumnBase, baseR, i, s.ColumnSection);
                layout.Connect(ConnectionKind.Eaves, eavesL, i, s.RafterSection);
                layout.Connect(ConnectionKind.Eaves, eavesR, i, s.RafterSection);
                layout.Connect(ConnectionKind.Apex, apex, i, s.RafterSection);

                foreach (double t in layout.PurlinStations.Skip(1))
                {
                    layout.Connect(ConnectionKind.PurlinCleat, Point3.Lerp(eavesL, apex, t), i, s.PurlinSection);
                    if (t < 1.0) layout.Connect(ConnectionKind.PurlinCleat, Point3.Lerp(eavesR, apex, t), i, s.PurlinSection);
                }

                // Potelets de pignon sur les portiques de rive.
                if (i == 0 || i == frames - 1)
                {
                    int posts = (int)Math.Ceiling(span / s.GablePostSpacingMaxMm);
                    for (int j = 1; j < posts; j++)
                    {
                        double y = span * j / posts;
                        double top = h + Math.Tan(s.PitchRad) * Math.Min(y, span - y);
                        var foot = new Point3(x, y, 0);
                        var head = new Point3(x, y, top);
                        layout.Add(HangarMemberRole.GablePost, foot, head, s.GablePostSection, i);
                        layout.Footings.Add(foot);
                        layout.Connect(ConnectionKind.GablePostBase, foot, i, s.GablePostSection);
                        layout.Connect(ConnectionKind.GablePostTop, head, i, s.GablePostSection);
                    }
                }
            }

            int railSpaces = (int)Math.Ceiling(h / s.SideRailSpacingMaxMm);
            string rod = "Rond " + s.BracingRodDiameterMm.ToString("F0");

            for (int bay = 0; bay < s.BayCount; bay++)
            {
                double x0 = frameX(bay), x1 = frameX(bay + 1);

                // Pannes : la station 0 est la sabliere ; la panne faitiere est unique.
                foreach (double t in layout.PurlinStations.Skip(1))
                {
                    var pl0 = Point3.Lerp(new Point3(x0, 0, h), new Point3(x0, span / 2, ridge), t);
                    var pl1 = Point3.Lerp(new Point3(x1, 0, h), new Point3(x1, span / 2, ridge), t);
                    layout.Add(HangarMemberRole.Purlin, pl0, pl1, s.PurlinSection, bay);
                    if (t < 1.0)
                    {
                        var pr0 = Point3.Lerp(new Point3(x0, span, h), new Point3(x0, span / 2, ridge), t);
                        var pr1 = Point3.Lerp(new Point3(x1, span, h), new Point3(x1, span / 2, ridge), t);
                        layout.Add(HangarMemberRole.Purlin, pr0, pr1, s.PurlinSection, bay);
                    }
                }

                layout.Add(HangarMemberRole.EavesBeam, new Point3(x0, 0, h), new Point3(x1, 0, h), s.EavesBeamSection, bay);
                layout.Add(HangarMemberRole.EavesBeam, new Point3(x0, span, h), new Point3(x1, span, h), s.EavesBeamSection, bay);

                for (int k = 1; k < railSpaces; k++)
                {
                    double z = h * k / railSpaces;
                    layout.Add(HangarMemberRole.SideRail, new Point3(x0, 0, z), new Point3(x1, 0, z), s.SideRailSection, bay);
                    layout.Add(HangarMemberRole.SideRail, new Point3(x0, span, z), new Point3(x1, span, z), s.SideRailSection, bay);
                }

                // Contreventements dans les travees de rive.
                if (bay == 0 || bay == s.BayCount - 1)
                {
                    foreach (double y in new[] { 0.0, span })
                    {
                        layout.Add(HangarMemberRole.WallBracing, new Point3(x0, y, 0), new Point3(x1, y, h), rod, bay);
                        layout.Add(HangarMemberRole.WallBracing, new Point3(x1, y, 0), new Point3(x0, y, h), rod, bay);
                    }

                    // Poutre au vent : panneaux de versant aux droits des pannes, diagonales proches de 45 degres.
                    int panels = Math.Max(1, (int)Math.Round(s.RafterLengthMm / s.BaySpacingMm));
                    int stations = layout.PurlinStations.Count - 1;
                    var breaks = Enumerable.Range(0, panels + 1)
                        .Select(j => layout.PurlinStations[(int)Math.Round((double)j * stations / panels)])
                        .Distinct().ToList();
                    foreach (double yEaves in new[] { 0.0, span })
                    {
                        for (int j = 0; j + 1 < breaks.Count; j++)
                        {
                            Func<double, double, Point3> onSlope = (xx, t) =>
                                Point3.Lerp(new Point3(xx, yEaves, h), new Point3(xx, span / 2, ridge), t);
                            layout.Add(HangarMemberRole.RoofBracing, onSlope(x0, breaks[j]), onSlope(x1, breaks[j + 1]), rod, bay);
                            layout.Add(HangarMemberRole.RoofBracing, onSlope(x1, breaks[j]), onSlope(x0, breaks[j + 1]), rod, bay);
                        }
                    }
                }
            }
            return layout;
        }

        private void Add(HangarMemberRole role, Point3 a, Point3 b, string section, int index)
        {
            Members.Add(new HangarMember { Role = role, Start = a, End = b, Section = section, Index = index });
        }

        private void Connect(ConnectionKind kind, Point3 p, int frame, string section)
        {
            Connections.Add(new HangarConnection { Kind = kind, Location = p, FrameIndex = frame, Section = section });
        }
    }
}

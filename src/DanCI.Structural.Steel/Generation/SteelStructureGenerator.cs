using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using DanCI.Structural.Steel.Configuration;
using DanCI.Structural.Steel.Geometry;
using DanCI.Structural.Steel.Model;
using DanCI.Structural.Steel.Profiles;

namespace DanCI.Structural.Steel.Generation
{
    /// <summary>Resultat d'une generation : le modele si elle a abouti, et tous les messages.</summary>
    public sealed class GenerationResult
    {
        public SteelStructureModel Model { get; }

        public IReadOnlyList<ConfigMessage> Messages { get; }

        public bool Success
        {
            get { return Model != null; }
        }

        public GenerationResult(SteelStructureModel model, IReadOnlyList<ConfigMessage> messages)
        {
            Model = model;
            Messages = messages;
        }
    }

    /// <summary>
    /// Genere la charpente d'un batiment a deux versants a partir de sa configuration.
    /// <para>
    /// Repere : X suit la longueur, Y la portee, Z la verticale ; origine au pied du poteau
    /// gauche (Y = 0) du premier portique. Toutes les barres sont decrites par leur axe.
    /// </para>
    /// <para>
    /// La generation est une <b>fonction pure</b> de la configuration : memes donnees, memes
    /// barres, memes cles, memes signatures. C'est ce qui rend la mise a jour du modele Revit
    /// sure : on ne deplace pas d'anciens objets, on recalcule tout, puis on compare.
    /// </para>
    /// </summary>
    public static class SteelStructureGenerator
    {
        private const string Left = "L";
        private const string Right = "R";

        public static GenerationResult Generate(SteelProjectConfig config, ProfileCatalog catalog = null)
        {
            catalog = catalog ?? ProfileCatalog.Default;
            var messages = SteelConfigValidator.Validate(config, catalog);
            if (SteelConfigValidator.HasErrors(messages)) return new GenerationResult(null, messages);

            HangarGeometry g = HangarGeometry.Resolve(config, messages);
            SteelConfigValidator.ValidateResolved(config, g, messages);
            if (SteelConfigValidator.HasErrors(messages)) return new GenerationResult(null, messages);

            var model = new SteelStructureModel(g);
            StructureSection s = config.Structure;
            string column = Canonical(catalog, s.ColumnProfile);

            for (int k = 0; k < g.FrameCount; k++)
            {
                double x = g.FrameX[k];
                AddFrameMember(model, "COL/" + F(k) + "/" + Left, MemberRole.Column,
                    new Point3(x, 0, 0), new Point3(x, 0, g.EaveHeightMm), column, k);
                AddFrameMember(model, "COL/" + F(k) + "/" + Right, MemberRole.Column,
                    new Point3(x, g.SpanMm, 0), new Point3(x, g.SpanMm, g.EaveHeightMm), column, k);

                if (s.System == StructuralSystem.PortalFrame)
                    AddPortalRafters(model, g, k, Canonical(catalog, s.RafterProfile));
                else
                    AddTruss(model, g, k, s.TrussType, catalog, s);
            }

            ComponentsSection c = config.Components;
            if (c.Purlins) AddPurlins(model, g, Canonical(catalog, config.Purlins.Profile));
            if (c.SideGirts) AddSideGirts(model, g, Canonical(catalog, config.SideGirts.Profile));
            if (c.Bracing)
            {
                List<int> bays = BracedBays(config, g);
                AddRoofBracing(model, g, bays, Canonical(catalog, config.Bracing.RoofProfile));
                AddWallBracing(model, g, bays, Canonical(catalog, config.Bracing.WallProfile));
            }

            messages.Add(new ConfigMessage(MessageSeverity.Info, "", string.Format(CultureInfo.InvariantCulture,
                "{0} portiques, {1} travees, pente {2:0.0} degres, {3} panneaux par versant, {4} barres generees.",
                g.FrameCount, g.BayCount, g.RoofPitchDeg, g.PanelsPerHalf, model.Members.Count)));

            model.Messages.AddRange(messages);
            return new GenerationResult(model, messages);
        }

        // ---------------------------------------------------------------- portiques et fermes

        private static void AddPortalRafters(SteelStructureModel model, HangarGeometry g, int k, string profile)
        {
            double x = g.FrameX[k];
            Point3 ridge = new Point3(x, g.HalfSpanMm, g.RidgeHeightMm);
            AddFrameMember(model, "RAFTER/" + F(k) + "/" + Left, MemberRole.Rafter,
                new Point3(x, 0, g.EaveHeightMm), ridge, profile, k);
            AddFrameMember(model, "RAFTER/" + F(k) + "/" + Right, MemberRole.Rafter,
                new Point3(x, g.SpanMm, g.EaveHeightMm), ridge, profile, k);
        }

        /// <summary>
        /// Ferme triangulee a membrure inferieure horizontale au niveau de l'egout. Chaque
        /// demi-ferme compte n panneaux egaux en plan ; le noeud 0 est le talon (sur le poteau),
        /// le noeud n est au faitage. Les membrures sont continues : une barre par versant pour
        /// la membrure superieure, une seule pour l'entrait.
        /// </summary>
        private static void AddTruss(SteelStructureModel model, HangarGeometry g, int k, TrussType type,
                                     ProfileCatalog catalog, StructureSection s)
        {
            double x = g.FrameX[k];
            string top = Canonical(catalog, s.RafterProfile);
            string bottom = Canonical(catalog, s.BottomChordProfile);
            string web = Canonical(catalog, s.WebProfile);
            int n = g.PanelsPerHalf;

            Point3 ridge = new Point3(x, g.HalfSpanMm, g.RidgeHeightMm);
            AddFrameMember(model, "TCHORD/" + F(k) + "/" + Left, MemberRole.TopChord,
                new Point3(x, 0, g.EaveHeightMm), ridge, top, k);
            AddFrameMember(model, "TCHORD/" + F(k) + "/" + Right, MemberRole.TopChord,
                new Point3(x, g.SpanMm, g.EaveHeightMm), ridge, top, k);
            AddFrameMember(model, "BCHORD/" + F(k), MemberRole.BottomChord,
                new Point3(x, 0, g.EaveHeightMm), new Point3(x, g.SpanMm, g.EaveHeightMm), bottom, k);

            // Poincon (montant de faitage), commun aux deux demi-fermes.
            AddFrameMember(model, "VERT/" + F(k) + "/C", MemberRole.TrussVertical,
                new Point3(x, g.HalfSpanMm, g.EaveHeightMm), ridge, web, k);

            foreach (string side in new[] { Left, Right })
            {
                foreach (TrussWeb w in TrussWebs(type, n))
                {
                    Point3 a = TrussNode(g, x, side, w.FromIndex, w.FromTop);
                    Point3 b = TrussNode(g, x, side, w.ToIndex, w.ToTop);
                    string key = (w.IsVertical ? "VERT/" : "DIAG/") + F(k) + "/" + side + "/" + I(w.FromIndex);
                    AddFrameMember(model, key, w.IsVertical ? MemberRole.TrussVertical : MemberRole.TrussDiagonal,
                        a, b, web, k);
                }
            }
        }

        /// <summary>Barre d'ame d'une demi-ferme, entre deux noeuds reperes par leur indice de panneau.</summary>
        public struct TrussWeb
        {
            public int FromIndex;
            public bool FromTop;
            public int ToIndex;
            public bool ToTop;

            public bool IsVertical
            {
                get { return FromIndex == ToIndex; }
            }
        }

        /// <summary>
        /// Triangulation d'une demi-ferme a n panneaux (hors poincon). Les noeuds du talon
        /// (indice 0) sont confondus : aucune barre d'ame n'y part, elle serait sur une membrure.
        /// <list type="bullet">
        /// <item>Pratt : montants 1..n-1, diagonales descendant vers le milieu (haut i -> bas i+1),
        /// tendues sous charge de gravite.</item>
        /// <item>Howe : montants 1..n-1, diagonales montant vers le milieu (bas i -> haut i+1),
        /// comprimees sous charge de gravite.</item>
        /// <item>Warren : pas de montant, diagonales alternees a partir du noeud 1.</item>
        /// </list>
        /// </summary>
        public static IEnumerable<TrussWeb> TrussWebs(TrussType type, int n)
        {
            for (int i = 1; i < n; i++)
            {
                switch (type)
                {
                    case TrussType.Pratt:
                        yield return new TrussWeb { FromIndex = i, FromTop = true, ToIndex = i, ToTop = false };
                        yield return new TrussWeb { FromIndex = i, FromTop = true, ToIndex = i + 1, ToTop = false };
                        break;
                    case TrussType.Howe:
                        yield return new TrussWeb { FromIndex = i, FromTop = true, ToIndex = i, ToTop = false };
                        yield return new TrussWeb { FromIndex = i, FromTop = false, ToIndex = i + 1, ToTop = true };
                        break;
                    case TrussType.Warren:
                        if (i % 2 == 1)
                            yield return new TrussWeb { FromIndex = i, FromTop = true, ToIndex = i + 1, ToTop = false };
                        else
                            yield return new TrussWeb { FromIndex = i, FromTop = false, ToIndex = i + 1, ToTop = true };
                        break;
                }
            }
        }

        private static Point3 TrussNode(HangarGeometry g, double x, string side, int i, bool top)
        {
            double t = (double)i / g.PanelsPerHalf;
            double y = t * g.HalfSpanMm;
            if (side == Right) y = g.SpanMm - y;
            double z = top ? g.EaveHeightMm + t * g.RoofRiseMm : g.EaveHeightMm;
            return new Point3(x, y, z);
        }

        // ---------------------------------------------------------------- pannes

        /// <summary>Point de la ligne de panne j (0 = egout, n = faitage) d'un versant, au portique x.</summary>
        private static Point3 RoofLinePoint(HangarGeometry g, string side, int j, double x)
        {
            double t = (double)j / g.PanelsPerHalf;
            double y = t * g.HalfSpanMm;
            if (side == Right) y = g.SpanMm - y;
            return new Point3(x, y, g.EaveHeightMm + t * g.RoofRiseMm);
        }

        /// <summary>Normale exterieure au versant (dirige vers le haut).</summary>
        private static Vector3 RoofNormal(HangarGeometry g, string side)
        {
            double sign = side == Left ? -1.0 : 1.0;
            return new Vector3(0, sign * g.RoofRiseMm, g.HalfSpanMm).Normalize();
        }

        /// <summary>
        /// Pannes sur appuis simples, une barre par travee. Elles tombent sur les noeuds de la
        /// membrure superieure : le versant est decoupe comme les fermes. La panne sabliere
        /// (ligne 0) et la panne faitiere (ligne n, commune aux deux versants) sont distinguees.
        /// </summary>
        private static void AddPurlins(SteelStructureModel model, HangarGeometry g, string profile)
        {
            for (int b = 0; b < g.BayCount; b++)
            {
                double x0 = g.FrameX[b];
                double x1 = g.FrameX[b + 1];
                foreach (string side in new[] { Left, Right })
                {
                    Vector3 normal = RoofNormal(g, side);
                    for (int j = 0; j < g.PanelsPerHalf; j++)
                    {
                        string key = j == 0
                            ? "EAVE/" + side + "/" + B(b)
                            : "PURLIN/" + side + "/" + I(j) + "/" + B(b);
                        model.Add(new StructuralMember(key, j == 0 ? MemberRole.EavePurlin : MemberRole.Purlin,
                            RoofLinePoint(g, side, j, x0), RoofLinePoint(g, side, j, x1), profile, normal, -1, b));
                    }
                }
                model.Add(new StructuralMember("RIDGE/" + B(b), MemberRole.RidgePurlin,
                    RoofLinePoint(g, Left, g.PanelsPerHalf, x0), RoofLinePoint(g, Left, g.PanelsPerHalf, x1),
                    profile, Vector3.UnitZ, -1, b));
            }
        }

        // ---------------------------------------------------------------- lisses

        /// <summary>
        /// Lisses de long pan, une barre par travee et par file. Ame horizontale : la lisse
        /// reprend le vent sur son axe fort.
        /// </summary>
        private static void AddSideGirts(SteelStructureModel model, HangarGeometry g, string profile)
        {
            for (int b = 0; b < g.BayCount; b++)
            {
                for (int l = 0; l < g.GirtLevels.Count; l++)
                {
                    double z = g.GirtLevels[l];
                    model.Add(new StructuralMember("GIRT/" + Left + "/" + I(l + 1) + "/" + B(b), MemberRole.SideGirt,
                        new Point3(g.FrameX[b], 0, z), new Point3(g.FrameX[b + 1], 0, z), profile, -Vector3.UnitY, -1, b));
                    model.Add(new StructuralMember("GIRT/" + Right + "/" + I(l + 1) + "/" + B(b), MemberRole.SideGirt,
                        new Point3(g.FrameX[b], g.SpanMm, z), new Point3(g.FrameX[b + 1], g.SpanMm, z), profile, Vector3.UnitY, -1, b));
                }
            }
        }

        // ---------------------------------------------------------------- contreventements

        private static List<int> BracedBays(SteelProjectConfig config, HangarGeometry g)
        {
            if (config.Bracing.BracedBays != null) return config.Bracing.BracedBays.Distinct().OrderBy(b => b).ToList();
            return new[] { 0, g.BayCount - 1 }.Distinct().ToList();
        }

        /// <summary>
        /// Poutre au vent : croix de Saint-Andre dans le plan de chaque versant, entre deux lignes
        /// de pannes consecutives. Les pannes en sont les montants.
        /// </summary>
        private static void AddRoofBracing(SteelStructureModel model, HangarGeometry g, List<int> bays, string profile)
        {
            foreach (int b in bays)
            {
                double x0 = g.FrameX[b];
                double x1 = g.FrameX[b + 1];
                foreach (string side in new[] { Left, Right })
                {
                    Vector3 normal = RoofNormal(g, side);
                    for (int j = 0; j < g.PanelsPerHalf; j++)
                    {
                        string key = "RBRACE/" + side + "/" + B(b) + "/P" + I(j);
                        model.Add(new StructuralMember(key + "/A", MemberRole.RoofBracing,
                            RoofLinePoint(g, side, j, x0), RoofLinePoint(g, side, j + 1, x1), profile, normal, -1, b));
                        model.Add(new StructuralMember(key + "/B", MemberRole.RoofBracing,
                            RoofLinePoint(g, side, j + 1, x0), RoofLinePoint(g, side, j, x1), profile, normal, -1, b));
                    }
                }
            }
        }

        /// <summary>Palees de stabilite : une croix sur toute la hauteur de chaque long pan, dans les travees contreventees.</summary>
        private static void AddWallBracing(SteelStructureModel model, HangarGeometry g, List<int> bays, string profile)
        {
            foreach (int b in bays)
            {
                double x0 = g.FrameX[b];
                double x1 = g.FrameX[b + 1];
                foreach (string side in new[] { Left, Right })
                {
                    double y = side == Left ? 0.0 : g.SpanMm;
                    Vector3 normal = side == Left ? -Vector3.UnitY : Vector3.UnitY;
                    string key = "WBRACE/" + side + "/" + B(b);
                    model.Add(new StructuralMember(key + "/A", MemberRole.WallBracing,
                        new Point3(x0, y, 0), new Point3(x1, y, g.EaveHeightMm), profile, normal, -1, b));
                    model.Add(new StructuralMember(key + "/B", MemberRole.WallBracing,
                        new Point3(x0, y, g.EaveHeightMm), new Point3(x1, y, 0), profile, normal, -1, b));
                }
            }
        }

        // ---------------------------------------------------------------- utilitaires

        /// <summary>
        /// Barre situee dans le plan d'un portique (plan YZ). Son ame est dans ce plan,
        /// perpendiculaire a l'axe, orientee vers le haut ; pour une barre verticale, vers +Y.
        /// </summary>
        private static void AddFrameMember(SteelStructureModel model, string key, MemberRole role,
                                           Point3 start, Point3 end, string profile, int frame)
        {
            Vector3 d = (end - start).Normalize();
            Vector3 w = Vector3.UnitX.Cross(d);
            if (w.Z < -1e-9 || (System.Math.Abs(w.Z) <= 1e-9 && w.Y < 0)) w = -w;
            model.Add(new StructuralMember(key, role, start, end, profile, w, frame, -1));
        }

        /// <summary>Nom canonique du profil tel qu'il est ecrit dans le catalogue.</summary>
        private static string Canonical(ProfileCatalog catalog, string name)
        {
            return catalog.Get(name).Name;
        }

        private static string F(int frame)
        {
            return "F" + frame.ToString("00", CultureInfo.InvariantCulture);
        }

        private static string B(int bay)
        {
            return "B" + bay.ToString("00", CultureInfo.InvariantCulture);
        }

        private static string I(int index)
        {
            return index.ToString("00", CultureInfo.InvariantCulture);
        }
    }
}

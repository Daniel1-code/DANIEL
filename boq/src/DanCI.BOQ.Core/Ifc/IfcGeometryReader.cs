using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using DanCI.BOQ.Core.Model;

namespace DanCI.BOQ.Core.Ifc
{
    /// <summary>
    /// Formes 3D d'un fichier IFC (0.252.0, DanCI autonome) : triangles en METRES, Z vers le haut, une forme par
    /// element, avec la MEME cle que les quantites (« IFC : fichier.ifc|#id »). C'est un support visuel seulement :
    /// aucune quantite n'en est tiree (le metre vient des quantites de base de l'IFC, comme avant).
    /// <para>
    /// Lu : placements locaux en chaine, extrusions (rectangle, cercle, ellipse, profils I/L/U/T, profils
    /// quelconques en polyligne, courbe indexee ou composite, profils derives), B-rep a facettes, ensembles de
    /// triangles et de polygones (IFC4), elements mappes (types repetes), resultats booleens (premier operande),
    /// blocs CSG, tubes (armatures), boites englobantes. Non lu : ouvertures (les murs sont montres pleins),
    /// surfaces NURBS (boite englobante si l'IFC en donne une, sinon rien).
    /// </para>
    /// </summary>
    public static class IfcGeometryReader
    {
        /// <summary>Types jamais dessines : volumes d'ouvertures, elements virtuels, structure spatiale (sauf le site).</summary>
        private static readonly HashSet<string> Skipped = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            "IFCOPENINGELEMENT", "IFCOPENINGSTANDARDCASE", "IFCVIRTUALELEMENT", "IFCANNOTATION", "IFCGRID", "IFCBUILDING",
            "IFCBUILDINGSTOREY", "IFCPROJECT", "IFCSPATIALZONE", "IFCEXTERNALSPATIALELEMENT", "IFCDISTRIBUTIONPORT", "IFCALIGNMENT"
        };

        /// <summary>Gros oeuvre et enveloppe : passent en premier quand la place manque.</summary>
        private static readonly HashSet<string> Main = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            "IFCWALL", "IFCWALLSTANDARDCASE", "IFCWALLELEMENTEDCASE", "IFCSLAB", "IFCSLABSTANDARDCASE", "IFCSLABELEMENTEDCASE", "IFCROOF",
            "IFCCOLUMN", "IFCCOLUMNSTANDARDCASE", "IFCBEAM", "IFCBEAMSTANDARDCASE", "IFCFOOTING", "IFCPILE", "IFCCURTAINWALL", "IFCPLATE",
            "IFCMEMBER", "IFCMEMBERSTANDARDCASE", "IFCSTAIR", "IFCSTAIRFLIGHT", "IFCRAMP", "IFCRAMPFLIGHT", "IFCDOOR", "IFCWINDOW", "IFCRAILING", "IFCCOVERING"
        };

        /// <summary>Couleur d'affichage par type quand l'IFC n'en donne pas (simple teinte de lecture, pas une donnee).</summary>
        private static readonly Dictionary<string, string> DefaultColors = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
        {
            { "IFCWALL", "#D8D3C8" }, { "IFCWALLSTANDARDCASE", "#D8D3C8" }, { "IFCSLAB", "#B9BCC2" }, { "IFCSLABSTANDARDCASE", "#B9BCC2" },
            { "IFCROOF", "#9C6B55" }, { "IFCCOLUMN", "#A9AFB8" }, { "IFCBEAM", "#A9AFB8" }, { "IFCMEMBER", "#A9AFB8" },
            { "IFCFOOTING", "#8E9196" }, { "IFCPILE", "#8E9196" }, { "IFCDOOR", "#A47A55" }, { "IFCWINDOW", "#8FC3E6" },
            { "IFCPLATE", "#8FC3E6" }, { "IFCCURTAINWALL", "#8FC3E6" }, { "IFCRAILING", "#6E7680" }, { "IFCSTAIR", "#C4BFB4" },
            { "IFCSTAIRFLIGHT", "#C4BFB4" }, { "IFCCOVERING", "#E3DED2" }, { "IFCREINFORCINGBAR", "#7A4E3A" }, { "IFCSPACE", "#6FB7FF" },
            { "IFCSITE", "#7E9A6A" }, { "IFCPIPESEGMENT", "#4C8DC9" }, { "IFCDUCTSEGMENT", "#9BB4C9" }, { "IFCFURNISHINGELEMENT", "#C9A27A" }
        };

        private const int CircleSides = 24;

        /// <summary>
        /// Lit les formes de tous les elements dessinables.
        /// </summary>
        /// <param name="measured">Ids des elements du metre (les autres sont marques « hors metre ») ; null = tous du metre.</param>
        /// <param name="budget">Duree maximale ; au-dela, les elements restants ne sont pas dessines (signale).</param>
        public static ModelGeometry Read(IfcStepReader ifc, ISet<long> measured = null, TimeSpan? budget = null)
        {
            var result = new ModelGeometry();
            if (ifc == null) return result;
            var ctx = new Context(ifc);
            string source = "IFC : " + (string.IsNullOrWhiteSpace(ifc.FileName) ? "maquette" : ifc.FileName);
            Stopwatch clock = Stopwatch.StartNew();
            TimeSpan limit = budget ?? TimeSpan.FromSeconds(60);

            // Niveau de chaque element : contenu direct, puis via l'agregat parent.
            var storeyName = new Dictionary<int, string>();
            foreach (IfcEntity s in ifc.OfType("IFCBUILDINGSTOREY")) storeyName[s.Id] = s.Str(2) ?? s.Str(7) ?? ("Niveau #" + s.Id);
            var level = new Dictionary<int, string>();
            foreach (IfcEntity rel in ifc.OfType("IFCRELCONTAINEDINSPATIALSTRUCTURE"))
            {
                IfcRef? st = rel.Ref(5);
                if (st == null || !storeyName.TryGetValue(st.Value.Id, out string lv)) continue;
                foreach (object o in rel.List(4)) if (o is IfcRef r) level[r.Id] = lv;
            }
            var parent = new Dictionary<int, int>();
            foreach (IfcEntity rel in ifc.OfType("IFCRELAGGREGATES", "IFCRELNESTS"))
            {
                IfcRef? whole = rel.Ref(4);
                if (whole == null) continue;
                foreach (object o in rel.List(5)) if (o is IfcRef r && !parent.ContainsKey(r.Id)) parent[r.Id] = whole.Value.Id;
            }
            string LevelOf(int id)
            {
                for (int guard = 0; guard < 10; guard++)
                {
                    if (level.TryGetValue(id, out string l)) return l;
                    if (!parent.TryGetValue(id, out id)) return null;
                }
                return null;
            }

            int failed = 0, simplified = 0, late = 0, total = 0;
            var byKey = new Dictionary<string, ElementGeometry>(StringComparer.Ordinal);
            foreach (IfcEntity e in ifc.Entities.Values.OrderBy(v => v.Id))
            {
                if (e.Args.Count < 7 || Skipped.Contains(e.Type)) continue;
                IfcEntity shape = ifc.Get(e.Arg(6));
                if (shape == null || shape.Type != "IFCPRODUCTDEFINITIONSHAPE") continue;
                if (clock.Elapsed > limit) { late++; continue; }
                try
                {
                    var mesh = new Mesh();
                    Matrix world = ctx.Placement(ifc.Get(e.Arg(5)), 0);
                    bool any = ctx.AddShape(shape, world, mesh);
                    if (!any || mesh.Count == 0) continue;

                    // Element du metre, ou partie d'un ensemble du metre sans forme propre (volee d'un escalier...).
                    long owner = e.Id;
                    if (measured != null && !measured.Contains(e.Id))
                    {
                        int id = e.Id;
                        for (int guard = 0; guard < 10 && parent.TryGetValue(id, out id);)
                        {
                            if (measured.Contains(id)) { owner = id; break; }
                            guard++;
                        }
                    }
                    string key = ModelGeometry.KeyOf(source, owner);
                    if (!byKey.TryGetValue(key, out ElementGeometry g))
                    {
                        IfcEntity ownerEntity = owner == e.Id ? e : (ifc.Entities.TryGetValue((int)owner, out IfcEntity oe) ? oe : null);
                        string type = ownerEntity?.Type ?? e.Type;
                        g = new ElementGeometry
                        {
                            Key = key,
                            Color = mesh.Color ?? (DefaultColors.TryGetValue(type, out string c) ? c : "#C8CDD6"),
                            IsSpace = type == "IFCSPACE",
                            IsGround = type == "IFCSITE" || type == "IFCGEOGRAPHICELEMENT",
                            Level = LevelOf((int)owner),
                            IsContext = measured != null && !measured.Contains(owner),
                            Priority = Main.Contains(type) ? 0 : type.StartsWith("IFCFURN", StringComparison.Ordinal) ? 3 : 1
                        };
                        byKey[key] = g;
                    }
                    double scale = ctx.LengthUnit;
                    if (mesh.Count + g.TriangleCount > ModelGeometry.MaxTrianglesPerElement || total + mesh.Count > ModelGeometry.MaxTotalTriangles)
                    {
                        // Trop detaille : boite englobante.
                        mesh.Bounds(out double x0, out double y0, out double z0, out double x1, out double y1, out double z1);
                        g.AddBox(x0 * scale, y0 * scale, z0 * scale, x1 * scale, y1 * scale, z1 * scale);
                        if (!g.Simplified) simplified++;
                        g.Simplified = true;
                        total += 12;
                    }
                    else
                    {
                        foreach (double v in mesh.Positions) g.Positions.Add(v * scale);
                        total += mesh.Count;
                    }
                }
                catch (Exception ex) when (!(ex is OutOfMemoryException))
                {
                    failed++;
                }
            }
            foreach (ElementGeometry g in byKey.Values) result.Add(g);

            if (ctx.Unsupported.Count > 0)
                result.Warnings.Add("Formes IFC non lues (non dessinées) : " + string.Join(", ", ctx.Unsupported.OrderBy(s => s).Take(8)) + ".");
            if (failed > 0) result.Warnings.Add(failed + " élément(s) IFC à la forme illisible, non dessiné(s).");
            if (simplified > 0) result.Warnings.Add(simplified + " élément(s) très détaillé(s) montré(s) par leur boîte englobante.");
            if (late > 0) result.Warnings.Add(late + " élément(s) non dessiné(s) : lecture 3D arrêtée après " + (int)limit.TotalSeconds + " s.");
            if (ctx.BooleansSimplified > 0) result.Warnings.Add("Ouvertures et découpes non montrées (" + ctx.BooleansSimplified + " forme(s)) : affichage seulement, le métré n'est pas touché.");
            return result;
        }

        // ------------------------------------------------------------------------------------------------
        // Lecture des formes
        // ------------------------------------------------------------------------------------------------

        private sealed class Context
        {
            private readonly IfcStepReader ifc;
            private readonly Dictionary<int, Matrix> placements = new Dictionary<int, Matrix>();
            private readonly Dictionary<int, string> itemColors = new Dictionary<int, string>();
            public HashSet<string> Unsupported { get; } = new HashSet<string>(StringComparer.Ordinal);
            public int BooleansSimplified { get; set; }
            public double LengthUnit { get; } = 1;
            public double AngleUnit { get; } = 1;

            public Context(IfcStepReader ifc)
            {
                this.ifc = ifc;
                IfcEntity assign = ifc.OfType("IFCUNITASSIGNMENT").FirstOrDefault();
                if (assign != null)
                {
                    foreach (object o in assign.List(0))
                    {
                        IfcEntity unit = ifc.Get(o);
                        if (unit == null) continue;
                        string kind = unit.Enum(1);
                        if (unit.Type == "IFCSIUNIT")
                        {
                            if (kind == "LENGTHUNIT") LengthUnit = Prefix(unit.Enum(2));
                        }
                        else if (unit.Type == "IFCCONVERSIONBASEDUNIT")
                        {
                            IfcEntity m = ifc.Get(unit.Ref(3));
                            double? v = m?.Num(0);
                            IfcEntity baseUnit = ifc.Get(m?.Ref(1));
                            double bp = baseUnit?.Type == "IFCSIUNIT" ? Prefix(baseUnit.Enum(2)) : 1.0;
                            if (!v.HasValue || v.Value <= 0) continue;
                            if (kind == "LENGTHUNIT") LengthUnit = v.Value * bp;
                            else if (kind == "PLANEANGLEUNIT") AngleUnit = v.Value;
                        }
                    }
                }
                // Couleurs des representations (IfcStyledItem -> style de surface -> couleur).
                foreach (IfcEntity styled in ifc.OfType("IFCSTYLEDITEM"))
                {
                    IfcRef? item = styled.Ref(0);
                    if (item == null) continue;
                    string c = ColorOfStyles(styled.List(1), 0);
                    if (c != null && !itemColors.ContainsKey(item.Value.Id)) itemColors[item.Value.Id] = c;
                }
            }

            private static double Prefix(string p)
            {
                switch ((p ?? string.Empty).ToUpperInvariant())
                {
                    case "MILLI": return 0.001;
                    case "CENTI": return 0.01;
                    case "DECI": return 0.1;
                    case "KILO": return 1000;
                    default: return 1;
                }
            }

            private string ColorOfStyles(List<object> styles, int depth)
            {
                if (depth > 4) return null;
                foreach (object o in styles)
                {
                    IfcEntity s = ifc.Get(o);
                    if (s == null) continue;
                    if (s.Type == "IFCPRESENTATIONSTYLEASSIGNMENT")
                    {
                        string c = ColorOfStyles(s.List(0), depth + 1);
                        if (c != null) return c;
                    }
                    else if (s.Type == "IFCSURFACESTYLE")
                    {
                        string c = ColorOfStyles(s.List(2), depth + 1);
                        if (c != null) return c;
                    }
                    else if (s.Type == "IFCSURFACESTYLESHADING" || s.Type == "IFCSURFACESTYLERENDERING")
                    {
                        IfcEntity rgb = ifc.Get(s.Arg(0));
                        if (rgb?.Type != "IFCCOLOURRGB") continue;
                        double r = rgb.Num(1) ?? 0.8, g = rgb.Num(2) ?? 0.8, b = rgb.Num(3) ?? 0.8;
                        return "#" + Byte(r) + Byte(g) + Byte(b);
                    }
                }
                return null;
            }

            private static string Byte(double v) => ((int)Math.Round(Math.Max(0, Math.Min(1, v)) * 255)).ToString("X2");

            // ---- Placements ----

            public Matrix Placement(IfcEntity p, int depth)
            {
                if (p == null || depth > 50) return Matrix.Identity;
                if (placements.TryGetValue(p.Id, out Matrix m)) return m;
                if (p.Type == "IFCLOCALPLACEMENT")
                {
                    Matrix relTo = Placement(ifc.Get(p.Arg(0)), depth + 1);
                    m = relTo * Axis3D(ifc.Get(p.Arg(1)));
                }
                else
                {
                    m = Matrix.Identity; // IfcGridPlacement... : a l'origine
                }
                placements[p.Id] = m;
                return m;
            }

            public Matrix Axis3D(IfcEntity a)
            {
                if (a == null) return Matrix.Identity;
                if (a.Type == "IFCAXIS2PLACEMENT2D") return Axis2D(a);
                if (a.Type != "IFCAXIS2PLACEMENT3D") return Matrix.Identity;
                Vec o = Point(ifc.Get(a.Arg(0)));
                Vec z = Direction(ifc.Get(a.Arg(1)), new Vec(0, 0, 1)).Normalized(new Vec(0, 0, 1));
                Vec x = Direction(ifc.Get(a.Arg(2)), new Vec(1, 0, 0));
                return Matrix.FromAxes(x, z, o);
            }

            public Matrix Axis2D(IfcEntity a)
            {
                if (a == null || a.Type != "IFCAXIS2PLACEMENT2D") return Matrix.Identity;
                Vec o = Point(ifc.Get(a.Arg(0)));
                Vec x = Direction(ifc.Get(a.Arg(1)), new Vec(1, 0, 0));
                return Matrix.FromAxes(new Vec(x.X, x.Y, 0), new Vec(0, 0, 1), new Vec(o.X, o.Y, 0));
            }

            public Vec Point(IfcEntity p)
            {
                if (p == null) return new Vec(0, 0, 0);
                List<object> c = p.List(0);
                return new Vec(Num(c, 0), Num(c, 1), Num(c, 2));
            }

            public Vec Direction(IfcEntity d, Vec fallback)
            {
                if (d == null || d.Type != "IFCDIRECTION") return fallback;
                List<object> c = d.List(0);
                var v = new Vec(Num(c, 0), Num(c, 1), Num(c, 2));
                return v.Length < 1e-12 ? fallback : v;
            }

            private static double Num(List<object> list, int i) => i < list.Count ? IfcStepReader.AsNumber(list[i]) ?? 0 : 0;

            // ---- Representations ----

            public bool AddShape(IfcEntity shape, Matrix world, Mesh mesh)
            {
                // Corps 3D de preference ; boite englobante si c'est tout ce que l'IFC donne.
                var reps = shape.List(2).Select(o => ifc.Get(o)).Where(r => r != null).ToList();
                IfcEntity body = reps.FirstOrDefault(r => string.Equals(r.Str(1), "Body", StringComparison.OrdinalIgnoreCase))
                    ?? reps.FirstOrDefault(r => string.Equals(r.Str(1), "Facetation", StringComparison.OrdinalIgnoreCase))
                    ?? reps.FirstOrDefault(r => !IsNotBody(r.Str(1)) && !string.Equals(r.Str(1), "Box", StringComparison.OrdinalIgnoreCase));
                if (body != null && AddRepresentation(body, world, mesh, 0)) return true;
                IfcEntity box = reps.FirstOrDefault(r => string.Equals(r.Str(1), "Box", StringComparison.OrdinalIgnoreCase));
                return box != null && AddRepresentation(box, world, mesh, 0);
            }

            private static bool IsNotBody(string id) =>
                id != null && (id.Equals("Axis", StringComparison.OrdinalIgnoreCase) || id.Equals("FootPrint", StringComparison.OrdinalIgnoreCase)
                    || id.Equals("Annotation", StringComparison.OrdinalIgnoreCase) || id.Equals("Profile", StringComparison.OrdinalIgnoreCase)
                    || id.Equals("Plan", StringComparison.OrdinalIgnoreCase) || id.Equals("Reference", StringComparison.OrdinalIgnoreCase)
                    || id.Equals("Clearance", StringComparison.OrdinalIgnoreCase) || id.Equals("Lighting", StringComparison.OrdinalIgnoreCase));

            private bool AddRepresentation(IfcEntity rep, Matrix world, Mesh mesh, int depth)
            {
                if (depth > 8) return false;
                int before = mesh.Count;
                foreach (object o in rep.List(3))
                {
                    IfcEntity item = ifc.Get(o);
                    if (item != null) AddItem(item, world, mesh, depth);
                }
                return mesh.Count > before;
            }

            private void AddItem(IfcEntity item, Matrix m, Mesh mesh, int depth)
            {
                if (depth > 12) return;
                if (mesh.Color == null && itemColors.TryGetValue(item.Id, out string color)) mesh.Color = color;
                switch (item.Type)
                {
                    case "IFCEXTRUDEDAREASOLID":
                    case "IFCEXTRUDEDAREASOLIDTAPERED":
                        Extrusion(item, m, mesh);
                        break;
                    case "IFCFACETEDBREP":
                    case "IFCFACETEDBREPWITHVOIDS":
                        Shell(ifc.Get(item.Arg(0)), m, mesh);
                        break;
                    case "IFCSHELLBASEDSURFACEMODEL":
                        foreach (object s in item.List(0)) Shell(ifc.Get(s), m, mesh);
                        break;
                    case "IFCFACEBASEDSURFACEMODEL":
                        foreach (object s in item.List(0)) Shell(ifc.Get(s), m, mesh);
                        break;
                    case "IFCCLOSEDSHELL":
                    case "IFCOPENSHELL":
                    case "IFCCONNECTEDFACESET":
                        Shell(item, m, mesh);
                        break;
                    case "IFCTRIANGULATEDFACESET":
                        TriangulatedFaceSet(item, m, mesh);
                        break;
                    case "IFCPOLYGONALFACESET":
                        PolygonalFaceSet(item, m, mesh);
                        break;
                    case "IFCMAPPEDITEM":
                    {
                        IfcEntity map = ifc.Get(item.Arg(0));
                        if (map == null) break;
                        Matrix origin = Axis3D(ifc.Get(map.Arg(0)));
                        Matrix target = Operator3D(ifc.Get(item.Arg(1)));
                        IfcEntity rep = ifc.Get(map.Arg(1));
                        if (rep != null) AddRepresentation(rep, m * target * origin, mesh, depth + 1);
                        break;
                    }
                    case "IFCBOOLEANCLIPPINGRESULT":
                    case "IFCBOOLEANRESULT":
                    {
                        string op = item.Enum(0);
                        IfcEntity first = ifc.Get(item.Arg(1));
                        if (first != null) AddItem(first, m, mesh, depth + 1);
                        if (op == "UNION")
                        {
                            IfcEntity second = ifc.Get(item.Arg(2));
                            if (second != null) AddItem(second, m, mesh, depth + 1);
                        }
                        else BooleansSimplified++;
                        break;
                    }
                    case "IFCCSGSOLID":
                    {
                        IfcEntity root = ifc.Get(item.Arg(0));
                        if (root != null) AddItem(root, m, mesh, depth + 1);
                        break;
                    }
                    case "IFCBLOCK":
                    {
                        Matrix p = m * Axis3D(ifc.Get(item.Arg(0)));
                        double x = item.Num(1) ?? 0, y = item.Num(2) ?? 0, z = item.Num(3) ?? 0;
                        Prism(new List<Vec> { new Vec(0, 0, 0), new Vec(x, 0, 0), new Vec(x, y, 0), new Vec(0, y, 0) }, new Vec(0, 0, z), p, mesh);
                        break;
                    }
                    case "IFCBOUNDINGBOX":
                    {
                        Vec c = Point(ifc.Get(item.Arg(0)));
                        double x = item.Num(1) ?? 0, y = item.Num(2) ?? 0, z = item.Num(3) ?? 0;
                        Prism(new List<Vec> { c, c + new Vec(x, 0, 0), c + new Vec(x, y, 0), c + new Vec(0, y, 0) }, new Vec(0, 0, z), m, mesh);
                        break;
                    }
                    case "IFCSWEPTDISKSOLID":
                    case "IFCSWEPTDISKSOLIDPOLYGONAL":
                        Tube(item, m, mesh);
                        break;
                    case "IFCREVOLVEDAREASOLID":
                        Revolution(item, m, mesh);
                        break;
                    case "IFCHALFSPACESOLID":
                    case "IFCPOLYGONALBOUNDEDHALFSPACE":
                    case "IFCBOXEDHALFSPACE":
                        break; // ne sert qu'a decouper
                    default:
                        Unsupported.Add(item.Type);
                        break;
                }
            }

            private Matrix Operator3D(IfcEntity op)
            {
                if (op == null) return Matrix.Identity;
                Vec x = Direction(ifc.Get(op.Arg(0)), new Vec(1, 0, 0)).Normalized(new Vec(1, 0, 0));
                Vec y = Direction(ifc.Get(op.Arg(1)), new Vec(0, 1, 0)).Normalized(new Vec(0, 1, 0));
                Vec o = Point(ifc.Get(op.Arg(2)));
                double s = op.Num(3) ?? 1;
                Vec z = op.Args.Count > 4 && ifc.Get(op.Arg(4)) != null ? Direction(ifc.Get(op.Arg(4)), x.Cross(y)).Normalized(new Vec(0, 0, 1)) : x.Cross(y).Normalized(new Vec(0, 0, 1));
                double s2 = s, s3 = s;
                if (op.Type == "IFCCARTESIANTRANSFORMATIONOPERATOR3DNONUNIFORM")
                {
                    s2 = op.Num(5) ?? s;
                    s3 = op.Num(6) ?? s;
                }
                Matrix r = Matrix.FromAxes(x, z, o);
                return r * Matrix.Scale(s, s2, s3);
            }

            // ---- Extrusions ----

            private void Extrusion(IfcEntity item, Matrix m, Mesh mesh)
            {
                double depth = item.Num(3) ?? 0;
                if (Math.Abs(depth) < 1e-9) return;
                Matrix position = m * Axis3D(ifc.Get(item.Arg(1)));
                Vec dir = Direction(ifc.Get(item.Arg(2)), new Vec(0, 0, 1)).Normalized(new Vec(0, 0, 1)) * depth;
                foreach (List<Vec> poly in Profile(ifc.Get(item.Arg(0)), 0)) Prism(poly, dir, position, mesh);
            }

            /// <summary>Profil en un ou plusieurs polygones simples (z = 0) dans le plan de l'extrusion.</summary>
            private List<List<Vec>> Profile(IfcEntity p, int depth)
            {
                var result = new List<List<Vec>>();
                if (p == null || depth > 5) return result;
                Matrix pos = p.Args.Count > 2 ? Axis2D(ifc.Get(p.Arg(2))) : Matrix.Identity;
                switch (p.Type)
                {
                    case "IFCRECTANGLEPROFILEDEF":
                    case "IFCROUNDEDRECTANGLEPROFILEDEF":
                    {
                        double x = (p.Num(3) ?? 0) / 2, y = (p.Num(4) ?? 0) / 2;
                        result.Add(Rect(-x, -y, x, y, pos));
                        break;
                    }
                    case "IFCRECTANGLEHOLLOWPROFILEDEF":
                    {
                        double x = (p.Num(3) ?? 0) / 2, y = (p.Num(4) ?? 0) / 2, t = Math.Min(p.Num(5) ?? 0, Math.Min(x, y));
                        if (t <= 0) { result.Add(Rect(-x, -y, x, y, pos)); break; }
                        result.Add(Rect(-x, -y, x, -y + t, pos));
                        result.Add(Rect(-x, y - t, x, y, pos));
                        result.Add(Rect(-x, -y + t, -x + t, y - t, pos));
                        result.Add(Rect(x - t, -y + t, x, y - t, pos));
                        break;
                    }
                    case "IFCCIRCLEPROFILEDEF":
                        result.Add(Ellipse(p.Num(3) ?? 0, p.Num(3) ?? 0, pos));
                        break;
                    case "IFCELLIPSEPROFILEDEF":
                        result.Add(Ellipse(p.Num(3) ?? 0, p.Num(4) ?? 0, pos));
                        break;
                    case "IFCCIRCLEHOLLOWPROFILEDEF":
                    {
                        double r = p.Num(3) ?? 0, t = Math.Min(p.Num(4) ?? 0, r);
                        if (t <= 0 || t >= r) { result.Add(Ellipse(r, r, pos)); break; }
                        for (int i = 0; i < CircleSides; i++)
                        {
                            double a0 = 2 * Math.PI * i / CircleSides, a1 = 2 * Math.PI * (i + 1) / CircleSides;
                            result.Add(new List<Vec>
                            {
                                pos.Apply(new Vec(r * Math.Cos(a0), r * Math.Sin(a0), 0)), pos.Apply(new Vec(r * Math.Cos(a1), r * Math.Sin(a1), 0)),
                                pos.Apply(new Vec((r - t) * Math.Cos(a1), (r - t) * Math.Sin(a1), 0)), pos.Apply(new Vec((r - t) * Math.Cos(a0), (r - t) * Math.Sin(a0), 0))
                            });
                        }
                        break;
                    }
                    case "IFCISHAPEPROFILEDEF":
                    case "IFCASYMMETRICISHAPEPROFILEDEF":
                    {
                        double w = (p.Num(3) ?? 0) / 2, d = (p.Num(4) ?? 0) / 2, web = (p.Num(5) ?? 0) / 2, fl = p.Num(6) ?? 0;
                        if (fl <= 0 || web <= 0 || fl * 2 >= d * 2) { result.Add(Rect(-w, -d, w, d, pos)); break; }
                        result.Add(Rect(-w, -d, w, -d + fl, pos));
                        result.Add(Rect(-w, d - fl, w, d, pos));
                        result.Add(Rect(-web, -d + fl, web, d - fl, pos));
                        break;
                    }
                    case "IFCTSHAPEPROFILEDEF":
                    {
                        double d = (p.Num(3) ?? 0) / 2, w = (p.Num(4) ?? 0) / 2, web = (p.Num(5) ?? 0) / 2, fl = p.Num(6) ?? 0;
                        if (fl <= 0 || web <= 0 || fl >= 2 * d) { result.Add(Rect(-w, -d, w, d, pos)); break; }
                        result.Add(Rect(-w, d - fl, w, d, pos));
                        result.Add(Rect(-web, -d, web, d - fl, pos));
                        break;
                    }
                    case "IFCUSHAPEPROFILEDEF":
                    {
                        double d = (p.Num(3) ?? 0) / 2, w = (p.Num(4) ?? 0) / 2, web = p.Num(5) ?? 0, fl = p.Num(6) ?? 0;
                        if (fl <= 0 || web <= 0) { result.Add(Rect(-w, -d, w, d, pos)); break; }
                        result.Add(Rect(-w, -d, w, -d + fl, pos));
                        result.Add(Rect(-w, d - fl, w, d, pos));
                        result.Add(Rect(-w, -d + fl, -w + web, d - fl, pos));
                        break;
                    }
                    case "IFCLSHAPEPROFILEDEF":
                    {
                        double d = p.Num(3) ?? 0, w = p.Num(4) ?? d, t = p.Num(5) ?? 0;
                        if (t <= 0) { result.Add(Rect(-w / 2, -d / 2, w / 2, d / 2, pos)); break; }
                        result.Add(Rect(-w / 2, -d / 2, w / 2, -d / 2 + t, pos));
                        result.Add(Rect(-w / 2, -d / 2 + t, -w / 2 + t, d / 2, pos));
                        break;
                    }
                    case "IFCARBITRARYCLOSEDPROFILEDEF":
                    case "IFCARBITRARYPROFILEDEFWITHVOIDS":
                    {
                        List<Vec> outer = Curve(ifc.Get(p.Arg(2)), 0);
                        if (outer.Count < 3) break;
                        var holes = p.Type == "IFCARBITRARYPROFILEDEFWITHVOIDS"
                            ? p.List(3).Select(o => Curve(ifc.Get(o), 0)).Where(h => h.Count >= 3).ToList()
                            : new List<List<Vec>>();
                        result.Add(holes.Count == 0 ? outer : WithHoles(outer, holes));
                        break;
                    }
                    case "IFCDERIVEDPROFILEDEF":
                    {
                        Matrix op = Operator2D(ifc.Get(p.Arg(3)));
                        foreach (List<Vec> poly in Profile(ifc.Get(p.Arg(2)), depth + 1)) result.Add(poly.Select(op.Apply).ToList());
                        break;
                    }
                    case "IFCCOMPOSITEPROFILEDEF":
                        foreach (object o in p.List(2)) result.AddRange(Profile(ifc.Get(o), depth + 1));
                        break;
                    default:
                        Unsupported.Add(p.Type);
                        break;
                }
                return result;
            }

            private Matrix Operator2D(IfcEntity op)
            {
                if (op == null) return Matrix.Identity;
                Vec x = Direction(ifc.Get(op.Arg(0)), new Vec(1, 0, 0)).Normalized(new Vec(1, 0, 0));
                Vec o = Point(ifc.Get(op.Arg(2)));
                double s = op.Num(3) ?? 1;
                return Matrix.FromAxes(new Vec(x.X, x.Y, 0), new Vec(0, 0, 1), new Vec(o.X, o.Y, 0)) * Matrix.Scale(s, s, 1);
            }

            private static List<Vec> Rect(double x0, double y0, double x1, double y1, Matrix pos) => new List<Vec>
            {
                pos.Apply(new Vec(x0, y0, 0)), pos.Apply(new Vec(x1, y0, 0)), pos.Apply(new Vec(x1, y1, 0)), pos.Apply(new Vec(x0, y1, 0))
            };

            private static List<Vec> Ellipse(double a, double b, Matrix pos)
            {
                var list = new List<Vec>();
                if (a <= 0 || b <= 0) return list;
                for (int i = 0; i < CircleSides; i++)
                {
                    double t = 2 * Math.PI * i / CircleSides;
                    list.Add(pos.Apply(new Vec(a * Math.Cos(t), b * Math.Sin(t), 0)));
                }
                return list;
            }

            /// <summary>Courbe en suite de points (2D ou 3D) ; cercles et arcs decoupes en segments.</summary>
            public List<Vec> Curve(IfcEntity c, int depth)
            {
                var pts = new List<Vec>();
                if (c == null || depth > 6) return pts;
                switch (c.Type)
                {
                    case "IFCPOLYLINE":
                        foreach (object o in c.List(0)) pts.Add(Point(ifc.Get(o)));
                        break;
                    case "IFCINDEXEDPOLYCURVE":
                    {
                        List<Vec> coords = PointList(ifc.Get(c.Arg(0)));
                        List<object> segs = c.List(1);
                        if (segs.Count == 0) { pts.AddRange(coords); break; }
                        foreach (object s in segs)
                        {
                            if (!(s is IfcTyped t) || !(t.Value is List<object> idx)) continue;
                            var p = idx.Select(v => (int)(IfcStepReader.AsNumber(v) ?? 0) - 1).Where(i => i >= 0 && i < coords.Count).Select(i => coords[i]).ToList();
                            if (t.Type == "IFCARCINDEX" && p.Count == 3) p = Arc3(p[0], p[1], p[2]);
                            foreach (Vec v in p) if (pts.Count == 0 || !pts[pts.Count - 1].Near(v)) pts.Add(v);
                        }
                        break;
                    }
                    case "IFCCOMPOSITECURVE":
                    case "IFCCOMPOSITECURVEONSURFACE":
                        foreach (object o in c.List(0))
                        {
                            IfcEntity seg = ifc.Get(o);
                            if (seg == null) continue;
                            bool same = seg.Enum(1) != "F";
                            List<Vec> part = Curve(ifc.Get(seg.Arg(2)), depth + 1);
                            if (!same) part.Reverse();
                            foreach (Vec v in part) if (pts.Count == 0 || !pts[pts.Count - 1].Near(v)) pts.Add(v);
                        }
                        break;
                    case "IFCTRIMMEDCURVE":
                        pts.AddRange(Trimmed(c, depth));
                        break;
                    case "IFCCIRCLE":
                    case "IFCELLIPSE":
                    {
                        Matrix pos = Axis3D(ifc.Get(c.Arg(0)));
                        double a = c.Num(1) ?? 0, b = c.Type == "IFCELLIPSE" ? c.Num(2) ?? a : a;
                        pts.AddRange(Ellipse(a, b, pos));
                        break;
                    }
                    default:
                        Unsupported.Add(c.Type);
                        break;
                }
                if (pts.Count > 1 && pts[0].Near(pts[pts.Count - 1])) pts.RemoveAt(pts.Count - 1);
                return pts;
            }

            private List<Vec> Trimmed(IfcEntity c, int depth)
            {
                IfcEntity basis = ifc.Get(c.Arg(0));
                bool sense = c.Enum(3) != "F";
                Vec? p1 = TrimPoint(c.List(1)), p2 = TrimPoint(c.List(2));
                double? t1 = TrimParam(c.List(1)), t2 = TrimParam(c.List(2));
                if (basis == null) return new List<Vec>();
                if (basis.Type == "IFCLINE")
                {
                    if (p1.HasValue && p2.HasValue) return new List<Vec> { p1.Value, p2.Value };
                    Vec o = Point(ifc.Get(basis.Arg(0)));
                    IfcEntity vec = ifc.Get(basis.Arg(1));
                    Vec d = Direction(ifc.Get(vec?.Arg(0)), new Vec(1, 0, 0)).Normalized(new Vec(1, 0, 0)) * (vec?.Num(1) ?? 1);
                    return new List<Vec> { o + d * (t1 ?? 0), o + d * (t2 ?? 1) };
                }
                if (basis.Type == "IFCCIRCLE" || basis.Type == "IFCELLIPSE")
                {
                    Matrix pos = Axis3D(ifc.Get(basis.Arg(0)));
                    Matrix inv = pos.InverseRigid();
                    double a = basis.Num(1) ?? 0, b = basis.Type == "IFCELLIPSE" ? basis.Num(2) ?? a : a;
                    if (a <= 0 || b <= 0) return new List<Vec>();
                    double Angle(Vec? p, double? t)
                    {
                        if (p.HasValue)
                        {
                            Vec l = inv.Apply(p.Value);
                            return Math.Atan2(l.Y / b, l.X / a);
                        }
                        return (t ?? 0) * AngleUnit;
                    }
                    double s = Angle(p1, t1), e = Angle(p2, t2);
                    if (sense) { while (e <= s) e += 2 * Math.PI; }
                    else { while (e >= s) e -= 2 * Math.PI; }
                    int n = Math.Max(2, (int)Math.Ceiling(Math.Abs(e - s) / (2 * Math.PI) * CircleSides));
                    var list = new List<Vec>();
                    for (int i = 0; i <= n; i++)
                    {
                        double t = s + (e - s) * i / n;
                        list.Add(pos.Apply(new Vec(a * Math.Cos(t), b * Math.Sin(t), 0)));
                    }
                    return list;
                }
                List<Vec> whole = Curve(basis, depth + 1);
                return whole;
            }

            private Vec? TrimPoint(List<object> trim)
            {
                foreach (object o in trim)
                {
                    IfcEntity e = ifc.Get(o);
                    if (e?.Type == "IFCCARTESIANPOINT") return Point(e);
                }
                return null;
            }

            private static double? TrimParam(List<object> trim)
            {
                foreach (object o in trim) if (o is IfcTyped t && t.Type == "IFCPARAMETERVALUE") return IfcStepReader.AsNumber(t.Value);
                foreach (object o in trim) if (o is double d) return d;
                return null;
            }

            /// <summary>Arc passant par trois points : decoupe en segments.</summary>
            private static List<Vec> Arc3(Vec a, Vec b, Vec c)
            {
                // Cercle circonscrit dans le plan XY (les profils sont plans).
                double d = 2 * (a.X * (b.Y - c.Y) + b.X * (c.Y - a.Y) + c.X * (a.Y - b.Y));
                if (Math.Abs(d) < 1e-12) return new List<Vec> { a, b, c };
                double a2 = a.X * a.X + a.Y * a.Y, b2 = b.X * b.X + b.Y * b.Y, c2 = c.X * c.X + c.Y * c.Y;
                double ux = (a2 * (b.Y - c.Y) + b2 * (c.Y - a.Y) + c2 * (a.Y - b.Y)) / d;
                double uy = (a2 * (c.X - b.X) + b2 * (a.X - c.X) + c2 * (b.X - a.X)) / d;
                double r = Math.Sqrt((a.X - ux) * (a.X - ux) + (a.Y - uy) * (a.Y - uy));
                double sa = Math.Atan2(a.Y - uy, a.X - ux), sb = Math.Atan2(b.Y - uy, b.X - ux), sc = Math.Atan2(c.Y - uy, c.X - ux);
                // Sens : celui qui passe par b.
                double Norm(double x) { while (x < 0) x += 2 * Math.PI; while (x >= 2 * Math.PI) x -= 2 * Math.PI; return x; }
                double ccwB = Norm(sb - sa), ccwC = Norm(sc - sa);
                double sweep = ccwB <= ccwC ? ccwC : ccwC - 2 * Math.PI;
                int n = Math.Max(2, (int)Math.Ceiling(Math.Abs(sweep) / (2 * Math.PI) * CircleSides));
                var list = new List<Vec>();
                for (int i = 0; i <= n; i++)
                {
                    double t = sa + sweep * i / n;
                    double z = a.Z + (c.Z - a.Z) * i / n;
                    list.Add(new Vec(ux + r * Math.Cos(t), uy + r * Math.Sin(t), z));
                }
                return list;
            }

            private List<Vec> PointList(IfcEntity list)
            {
                var pts = new List<Vec>();
                if (list == null) return pts;
                foreach (object o in list.List(0))
                {
                    if (o is List<object> c) pts.Add(new Vec(Num(c, 0), Num(c, 1), Num(c, 2)));
                }
                return pts;
            }

            // ---- Faces ----

            private void Shell(IfcEntity shell, Matrix m, Mesh mesh)
            {
                if (shell == null) return;
                foreach (object f in shell.List(0))
                {
                    IfcEntity face = ifc.Get(f);
                    if (face == null) continue;
                    var bounds = face.List(0).Select(b => ifc.Get(b)).Where(b => b != null).ToList();
                    IfcEntity outer = bounds.FirstOrDefault(b => b.Type == "IFCFACEOUTERBOUND") ?? bounds.FirstOrDefault();
                    IfcEntity loop = ifc.Get(outer?.Arg(0));
                    if (loop == null) continue;
                    if (loop.Type != "IFCPOLYLOOP") { Unsupported.Add(loop.Type); continue; }
                    List<Vec> poly = loop.List(0).Select(o => m.Apply(Point(ifc.Get(o)))).ToList();
                    Polygon(poly, mesh);
                }
            }

            private void TriangulatedFaceSet(IfcEntity set, Matrix m, Mesh mesh)
            {
                List<Vec> coords = PointList(ifc.Get(set.Arg(0))).Select(m.Apply).ToList();
                List<int> pn = set.List(4).Select(v => (int)(IfcStepReader.AsNumber(v) ?? 0)).ToList();
                Vec At(int i)
                {
                    if (pn.Count > 0) i = i >= 1 && i <= pn.Count ? pn[i - 1] : 0;
                    return i >= 1 && i <= coords.Count ? coords[i - 1] : new Vec(double.NaN, 0, 0);
                }
                foreach (object o in set.List(3))
                {
                    if (!(o is List<object> t) || t.Count < 3) continue;
                    Vec a = At((int)(IfcStepReader.AsNumber(t[0]) ?? 0)), b = At((int)(IfcStepReader.AsNumber(t[1]) ?? 0)), c = At((int)(IfcStepReader.AsNumber(t[2]) ?? 0));
                    if (a.IsValid && b.IsValid && c.IsValid) mesh.Add(a, b, c);
                }
            }

            private void PolygonalFaceSet(IfcEntity set, Matrix m, Mesh mesh)
            {
                List<Vec> coords = PointList(ifc.Get(set.Arg(0))).Select(m.Apply).ToList();
                List<int> pn = set.List(3).Select(v => (int)(IfcStepReader.AsNumber(v) ?? 0)).ToList();
                foreach (object f in set.List(2))
                {
                    IfcEntity face = ifc.Get(f);
                    if (face == null) continue;
                    var poly = new List<Vec>();
                    foreach (object v in face.List(0))
                    {
                        int i = (int)(IfcStepReader.AsNumber(v) ?? 0);
                        if (pn.Count > 0) i = i >= 1 && i <= pn.Count ? pn[i - 1] : 0;
                        if (i >= 1 && i <= coords.Count) poly.Add(coords[i - 1]);
                    }
                    Polygon(poly, mesh);
                }
            }

            // ---- Tubes et revolutions ----

            private void Tube(IfcEntity item, Matrix m, Mesh mesh)
            {
                List<Vec> path = Curve(ifc.Get(item.Arg(0)), 0);
                double r = item.Num(1) ?? 0;
                if (path.Count < 2 || r <= 0) return;
                const int sides = 6;
                for (int s = 0; s + 1 < path.Count; s++)
                {
                    Vec a = path[s], b = path[s + 1], d = b - a;
                    if (d.Length < 1e-9) continue;
                    Vec axis = d.Normalized(new Vec(0, 0, 1));
                    Vec u = (Math.Abs(axis.Z) < 0.9 ? new Vec(0, 0, 1) : new Vec(1, 0, 0)).Cross(axis).Normalized(new Vec(1, 0, 0));
                    Vec v = axis.Cross(u);
                    for (int i = 0; i < sides; i++)
                    {
                        double t0 = 2 * Math.PI * i / sides, t1 = 2 * Math.PI * (i + 1) / sides;
                        Vec o0 = u * (r * Math.Cos(t0)) + v * (r * Math.Sin(t0)), o1 = u * (r * Math.Cos(t1)) + v * (r * Math.Sin(t1));
                        Vec p0 = m.Apply(a + o0), p1 = m.Apply(a + o1), p2 = m.Apply(b + o1), p3 = m.Apply(b + o0);
                        mesh.Add(p0, p1, p2);
                        mesh.Add(p0, p2, p3);
                    }
                }
            }

            private void Revolution(IfcEntity item, Matrix m, Mesh mesh)
            {
                Matrix position = m * Axis3D(ifc.Get(item.Arg(1)));
                IfcEntity axis = ifc.Get(item.Arg(2));
                double angle = (item.Num(3) ?? 0) * AngleUnit;
                if (axis == null || Math.Abs(angle) < 1e-9) return;
                Vec o = Point(ifc.Get(axis.Arg(0)));
                Vec dir = Direction(ifc.Get(axis.Arg(1)), new Vec(0, 0, 1)).Normalized(new Vec(0, 0, 1));
                int steps = Math.Max(2, (int)Math.Ceiling(Math.Abs(angle) / (2 * Math.PI) * CircleSides));
                foreach (List<Vec> poly in Profile(ifc.Get(item.Arg(0)), 0))
                {
                    for (int s = 0; s < steps; s++)
                    {
                        double a0 = angle * s / steps, a1 = angle * (s + 1) / steps;
                        for (int i = 0; i < poly.Count; i++)
                        {
                            Vec p = poly[i], q = poly[(i + 1) % poly.Count];
                            Vec p0 = position.Apply(Rotate(p, o, dir, a0)), q0 = position.Apply(Rotate(q, o, dir, a0));
                            Vec p1 = position.Apply(Rotate(p, o, dir, a1)), q1 = position.Apply(Rotate(q, o, dir, a1));
                            mesh.Add(p0, q0, q1);
                            mesh.Add(p0, q1, p1);
                        }
                    }
                }
            }

            private static Vec Rotate(Vec p, Vec o, Vec k, double a)
            {
                Vec v = p - o;
                double c = Math.Cos(a), s = Math.Sin(a);
                Vec r = v * c + k.Cross(v) * s + k * (k.Dot(v) * (1 - c));
                return o + r;
            }
        }

        // ------------------------------------------------------------------------------------------------
        // Triangulation
        // ------------------------------------------------------------------------------------------------

        /// <summary>Prisme : polygone (dans le repere local) + translation ; faces du dessous, du dessus et des cotes.</summary>
        private static void Prism(List<Vec> poly, Vec dir, Matrix m, Mesh mesh)
        {
            poly = Clean(poly);
            if (poly.Count < 3) return;
            List<int[]> caps = EarClip(poly);
            List<Vec> bottom = poly.Select(m.Apply).ToList();
            List<Vec> top = poly.Select(p => m.Apply(p + dir)).ToList();
            foreach (int[] t in caps)
            {
                mesh.Add(bottom[t[0]], bottom[t[2]], bottom[t[1]]);
                mesh.Add(top[t[0]], top[t[1]], top[t[2]]);
            }
            for (int i = 0; i < poly.Count; i++)
            {
                int j = (i + 1) % poly.Count;
                mesh.Add(bottom[i], bottom[j], top[j]);
                mesh.Add(bottom[i], top[j], top[i]);
            }
        }

        /// <summary>Polygone 3D plan quelconque : triangule dans son plan principal.</summary>
        private static void Polygon(List<Vec> poly, Mesh mesh)
        {
            poly = Clean(poly);
            if (poly.Count < 3) return;
            if (poly.Count == 3) { mesh.Add(poly[0], poly[1], poly[2]); return; }
            // Normale de Newell -> projection sur le plan le plus large.
            double nx = 0, ny = 0, nz = 0;
            for (int i = 0; i < poly.Count; i++)
            {
                Vec a = poly[i], b = poly[(i + 1) % poly.Count];
                nx += (a.Y - b.Y) * (a.Z + b.Z);
                ny += (a.Z - b.Z) * (a.X + b.X);
                nz += (a.X - b.X) * (a.Y + b.Y);
            }
            double ax = Math.Abs(nx), ay = Math.Abs(ny), az = Math.Abs(nz);
            List<Vec> flat = az >= ax && az >= ay ? poly.Select(p => new Vec(p.X, p.Y, 0)).ToList()
                : ax >= ay ? poly.Select(p => new Vec(p.Y, p.Z, 0)).ToList()
                : poly.Select(p => new Vec(p.Z, p.X, 0)).ToList();
            foreach (int[] t in EarClip(flat)) mesh.Add(poly[t[0]], poly[t[1]], poly[t[2]]);
        }

        private static List<Vec> Clean(List<Vec> poly)
        {
            var list = new List<Vec>();
            foreach (Vec v in poly)
            {
                if (!v.IsValid) continue;
                if (list.Count == 0 || !list[list.Count - 1].Near(v)) list.Add(v);
            }
            while (list.Count > 1 && list[0].Near(list[list.Count - 1])) list.RemoveAt(list.Count - 1);
            return list;
        }

        /// <summary>
        /// Profil troue (cadre de fenetre, tube...) : chaque trou est relie au contour par un pont, ce qui donne un seul
        /// polygone que le decoupage en oreilles sait trianguler. Les faces du pont restent a l'interieur de la matiere.
        /// </summary>
        internal static List<Vec> WithHoles(List<Vec> outer, List<List<Vec>> holes)
        {
            List<Vec> poly = Oriented(Clean(outer), ccw: true);
            foreach (List<Vec> raw in holes.Select(h => Oriented(Clean(h), ccw: false)).Where(h => h.Count >= 3).OrderByDescending(h => h.Max(v => v.X)))
            {
                int hi = 0;
                for (int i = 1; i < raw.Count; i++) if (raw[i].X > raw[hi].X) hi = i;
                Vec h = raw[hi];
                int oi = -1;
                double best = double.MaxValue;
                for (int i = 0; i < poly.Count; i++)
                {
                    if (poly[i].X < h.X - 1e-9) continue;
                    double d = (poly[i].X - h.X) * (poly[i].X - h.X) + (poly[i].Y - h.Y) * (poly[i].Y - h.Y);
                    if (d < best) { best = d; oi = i; }
                }
                if (oi < 0)
                {
                    for (int i = 0; i < poly.Count; i++)
                    {
                        double d = (poly[i].X - h.X) * (poly[i].X - h.X) + (poly[i].Y - h.Y) * (poly[i].Y - h.Y);
                        if (d < best) { best = d; oi = i; }
                    }
                }
                var merged = new List<Vec>(poly.Count + raw.Count + 2);
                merged.AddRange(poly.Take(oi + 1));
                for (int k = 0; k <= raw.Count; k++) merged.Add(raw[(hi + k) % raw.Count]);
                merged.Add(poly[oi]);
                merged.AddRange(poly.Skip(oi + 1));
                poly = merged;
            }
            return poly;
        }

        private static List<Vec> Oriented(List<Vec> poly, bool ccw)
        {
            double area = 0;
            for (int i = 0; i < poly.Count; i++)
            {
                Vec a = poly[i], b = poly[(i + 1) % poly.Count];
                area += a.X * b.Y - b.X * a.Y;
            }
            if ((area > 0) != ccw) poly.Reverse();
            return poly;
        }

        /// <summary>Decoupage en oreilles d'un polygone simple (plan XY) ; repli en eventail s'il est degenere.</summary>
        internal static List<int[]> EarClip(List<Vec> poly)
        {
            var result = new List<int[]>();
            int n = poly.Count;
            if (n < 3) return result;
            double area = 0;
            for (int i = 0; i < n; i++)
            {
                Vec a = poly[i], b = poly[(i + 1) % n];
                area += a.X * b.Y - b.X * a.Y;
            }
            var idx = Enumerable.Range(0, n).ToList();
            if (area < 0) idx.Reverse();
            int guard = 0;
            while (idx.Count > 3 && guard++ < n * n)
            {
                bool clipped = false;
                for (int i = 0; i < idx.Count; i++)
                {
                    int ia = idx[(i + idx.Count - 1) % idx.Count], ib = idx[i], ic = idx[(i + 1) % idx.Count];
                    Vec a = poly[ia], b = poly[ib], c = poly[ic];
                    double cross = (b.X - a.X) * (c.Y - a.Y) - (b.Y - a.Y) * (c.X - a.X);
                    if (cross <= 1e-14) continue;
                    bool inside = false;
                    foreach (int k in idx)
                    {
                        if (k == ia || k == ib || k == ic) continue;
                        Vec q = poly[k];
                        if (q.Near(a) || q.Near(b) || q.Near(c)) continue;   // sommet double d'un pont
                        if (InTriangle(q, a, b, c)) { inside = true; break; }
                    }
                    if (inside) continue;
                    result.Add(area < 0 ? new[] { ic, ib, ia } : new[] { ia, ib, ic });
                    idx.RemoveAt(i);
                    clipped = true;
                    break;
                }
                if (!clipped) break;
            }
            if (idx.Count == 3) result.Add(area < 0 ? new[] { idx[2], idx[1], idx[0] } : new[] { idx[0], idx[1], idx[2] });
            else if (idx.Count > 3)
            {
                // Polygone degenere (auto-intersecte) : eventail sur ce qui reste.
                for (int i = 1; i + 1 < idx.Count; i++) result.Add(new[] { idx[0], idx[i], idx[i + 1] });
            }
            return result;
        }

        private static bool InTriangle(Vec p, Vec a, Vec b, Vec c)
        {
            double d1 = (p.X - b.X) * (a.Y - b.Y) - (a.X - b.X) * (p.Y - b.Y);
            double d2 = (p.X - c.X) * (b.Y - c.Y) - (b.X - c.X) * (p.Y - c.Y);
            double d3 = (p.X - a.X) * (c.Y - a.Y) - (c.X - a.X) * (p.Y - a.Y);
            bool neg = d1 < 0 || d2 < 0 || d3 < 0, pos = d1 > 0 || d2 > 0 || d3 > 0;
            return !(neg && pos);
        }

        // ------------------------------------------------------------------------------------------------
        // Petits outils
        // ------------------------------------------------------------------------------------------------

        private sealed class Mesh
        {
            public List<double> Positions { get; } = new List<double>();
            public string Color { get; set; }
            public int Count => Positions.Count / 9;

            public void Add(Vec a, Vec b, Vec c)
            {
                if (!a.IsValid || !b.IsValid || !c.IsValid) return;
                Positions.Add(a.X); Positions.Add(a.Y); Positions.Add(a.Z);
                Positions.Add(b.X); Positions.Add(b.Y); Positions.Add(b.Z);
                Positions.Add(c.X); Positions.Add(c.Y); Positions.Add(c.Z);
            }

            public void Bounds(out double x0, out double y0, out double z0, out double x1, out double y1, out double z1)
            {
                x0 = y0 = z0 = double.MaxValue;
                x1 = y1 = z1 = double.MinValue;
                for (int i = 0; i < Positions.Count; i += 3)
                {
                    x0 = Math.Min(x0, Positions[i]); x1 = Math.Max(x1, Positions[i]);
                    y0 = Math.Min(y0, Positions[i + 1]); y1 = Math.Max(y1, Positions[i + 1]);
                    z0 = Math.Min(z0, Positions[i + 2]); z1 = Math.Max(z1, Positions[i + 2]);
                }
            }
        }

        internal readonly struct Vec
        {
            public Vec(double x, double y, double z) { X = x; Y = y; Z = z; }
            public double X { get; }
            public double Y { get; }
            public double Z { get; }
            public double Length => Math.Sqrt(X * X + Y * Y + Z * Z);
            public bool IsValid => !double.IsNaN(X) && !double.IsNaN(Y) && !double.IsNaN(Z) && !double.IsInfinity(X) && !double.IsInfinity(Y) && !double.IsInfinity(Z);
            public static Vec operator +(Vec a, Vec b) => new Vec(a.X + b.X, a.Y + b.Y, a.Z + b.Z);
            public static Vec operator -(Vec a, Vec b) => new Vec(a.X - b.X, a.Y - b.Y, a.Z - b.Z);
            public static Vec operator *(Vec a, double s) => new Vec(a.X * s, a.Y * s, a.Z * s);
            public double Dot(Vec b) => X * b.X + Y * b.Y + Z * b.Z;
            public Vec Cross(Vec b) => new Vec(Y * b.Z - Z * b.Y, Z * b.X - X * b.Z, X * b.Y - Y * b.X);
            public Vec Normalized(Vec fallback)
            {
                double l = Length;
                return l < 1e-12 ? fallback : new Vec(X / l, Y / l, Z / l);
            }
            public bool Near(Vec b) => Math.Abs(X - b.X) < 1e-9 && Math.Abs(Y - b.Y) < 1e-9 && Math.Abs(Z - b.Z) < 1e-9;
        }

        /// <summary>Transformation affine 3x4 (rotation/echelle + translation).</summary>
        internal readonly struct Matrix
        {
            private readonly double m00, m01, m02, m03, m10, m11, m12, m13, m20, m21, m22, m23;

            public Matrix(double m00, double m01, double m02, double m03, double m10, double m11, double m12, double m13, double m20, double m21, double m22, double m23)
            {
                this.m00 = m00; this.m01 = m01; this.m02 = m02; this.m03 = m03;
                this.m10 = m10; this.m11 = m11; this.m12 = m12; this.m13 = m13;
                this.m20 = m20; this.m21 = m21; this.m22 = m22; this.m23 = m23;
            }

            public static Matrix Identity => new Matrix(1, 0, 0, 0, 0, 1, 0, 0, 0, 0, 1, 0);

            public static Matrix Scale(double sx, double sy, double sz) => new Matrix(sx, 0, 0, 0, 0, sy, 0, 0, 0, 0, sz, 0);

            /// <summary>Repere IFC : axe X approche (projete perpendiculairement a Z), axe Z, origine.</summary>
            public static Matrix FromAxes(Vec xRef, Vec z, Vec origin)
            {
                z = z.Normalized(new Vec(0, 0, 1));
                Vec x = xRef - z * xRef.Dot(z);
                if (x.Length < 1e-9)
                {
                    Vec c = Math.Abs(z.X) < 0.9 ? new Vec(1, 0, 0) : new Vec(0, 1, 0);
                    x = c - z * c.Dot(z);
                }
                x = x.Normalized(new Vec(1, 0, 0));
                Vec y = z.Cross(x);
                return new Matrix(x.X, y.X, z.X, origin.X, x.Y, y.Y, z.Y, origin.Y, x.Z, y.Z, z.Z, origin.Z);
            }

            public Vec Apply(Vec p) => new Vec(
                m00 * p.X + m01 * p.Y + m02 * p.Z + m03,
                m10 * p.X + m11 * p.Y + m12 * p.Z + m13,
                m20 * p.X + m21 * p.Y + m22 * p.Z + m23);

            /// <summary>Inverse d'un repere orthonorme (rotation + translation).</summary>
            public Matrix InverseRigid() => new Matrix(
                m00, m10, m20, -(m00 * m03 + m10 * m13 + m20 * m23),
                m01, m11, m21, -(m01 * m03 + m11 * m13 + m21 * m23),
                m02, m12, m22, -(m02 * m03 + m12 * m13 + m22 * m23));

            public static Matrix operator *(Matrix a, Matrix b) => new Matrix(
                a.m00 * b.m00 + a.m01 * b.m10 + a.m02 * b.m20, a.m00 * b.m01 + a.m01 * b.m11 + a.m02 * b.m21, a.m00 * b.m02 + a.m01 * b.m12 + a.m02 * b.m22, a.m00 * b.m03 + a.m01 * b.m13 + a.m02 * b.m23 + a.m03,
                a.m10 * b.m00 + a.m11 * b.m10 + a.m12 * b.m20, a.m10 * b.m01 + a.m11 * b.m11 + a.m12 * b.m21, a.m10 * b.m02 + a.m11 * b.m12 + a.m12 * b.m22, a.m10 * b.m03 + a.m11 * b.m13 + a.m12 * b.m23 + a.m13,
                a.m20 * b.m00 + a.m21 * b.m10 + a.m22 * b.m20, a.m20 * b.m01 + a.m21 * b.m11 + a.m22 * b.m21, a.m20 * b.m02 + a.m21 * b.m12 + a.m22 * b.m22, a.m20 * b.m03 + a.m21 * b.m13 + a.m22 * b.m23 + a.m23);
        }
    }
}

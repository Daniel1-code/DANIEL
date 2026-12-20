using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;

namespace DanCI.BOQ.Core.Takeoff
{
    /// <summary>Fichier DXF lu (coordonnees dans l'unite du fichier) : a convertir en metres avec <see cref="DxfReader.ToDrawing"/>.</summary>
    public sealed class DxfDocument
    {
        public string Name { get; set; }
        /// <summary>$INSUNITS du fichier (0 = non precise).</summary>
        public int InsUnits { get; set; }
        /// <summary>$MEASUREMENT : 1 = metrique, 0 = imperial, null = absent.</summary>
        public int? Measurement { get; set; }
        /// <summary>Metres par unite du dessin ; null = unite non precisee dans le fichier (a demander).</summary>
        public double? UnitToMeters => DxfReader.UnitFactor(InsUnits);
        public string UnitName => DxfReader.UnitLabel(InsUnits);

        internal List<DxfEntity> Entities { get; } = new List<DxfEntity>();
        internal Dictionary<string, DxfBlock> Blocks { get; } = new Dictionary<string, DxfBlock>(StringComparer.OrdinalIgnoreCase);
        internal HashSet<string> HiddenLayers { get; } = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        internal List<string> LayerOrder { get; } = new List<string>();
        public int PaperSpaceEntities { get; internal set; }
        public int HiddenLayerEntities { get; internal set; }
        public HashSet<string> Skipped { get; } = new HashSet<string>(StringComparer.Ordinal);
    }

    internal sealed class DxfEntity
    {
        public string Type;
        public List<KeyValuePair<int, string>> Codes = new List<KeyValuePair<int, string>>();
        public List<DxfEntity> Vertices = new List<DxfEntity>();

        public string S(int code) { foreach (var kv in Codes) if (kv.Key == code) return kv.Value; return null; }
        public double D(int code, double fallback = 0)
        {
            string s = S(code);
            return s != null && double.TryParse(s, NumberStyles.Float, CultureInfo.InvariantCulture, out double d) ? d : fallback;
        }
        public int I(int code, int fallback = 0)
        {
            string s = S(code);
            return s != null && int.TryParse(s.Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out int i) ? i : fallback;
        }
        public string Layer => DxfReader.Decode(S(8)) ?? "0";
    }

    internal sealed class DxfBlock
    {
        public string Name;
        public double BaseX, BaseY;
        public List<DxfEntity> Entities = new List<DxfEntity>();
    }

    /// <summary>
    /// 0.253.0 (DanCI autonome, etape 3) : lecture d'un plan DXF (format ouvert, ASCII) SANS Revit, pour la page de
    /// metre sur plan : lignes, polylignes (avec arcs), arcs, cercles, ellipses, splines par calque, et blocs inseres
    /// (nom, calque, point d'insertion), comme le lecteur DWG de Revit. Espace papier, calques geles ou eteints, textes,
    /// cotes et hachures ignores. Le DWG (format ferme d'Autodesk) et le DXF binaire ne sont pas lus : ils sont signales.
    /// Rien n'est invente : si le fichier ne dit pas son unite, elle est demandee a l'utilisateur.
    /// </summary>
    public static class DxfReader
    {
        private const int ArcSegmentsPerTurn = 128;   // ecart de surface d'un cercle < 0,05 %

        /// <summary>Lit le fichier ; null et un message clair si ce n'est pas un DXF ASCII lisible.</summary>
        public static DxfDocument Load(string path, out string problem)
        {
            problem = null;
            byte[] bytes = File.ReadAllBytes(path);
            string name = Path.GetFileName(path);
            if (bytes.Length >= 4 && bytes[0] == 'A' && bytes[1] == 'C' && bytes[2] == '1' && (bytes[3] == '0' || bytes[3] == '1' || bytes[3] == '2'))
            {
                problem = "« " + name + " » est un DWG : ce format fermé d'Autodesk n'est lu que par Revit. Enregistrez le plan en DXF " +
                          "(dans AutoCAD, BricsCAD, DraftSight… : Enregistrer sous › DXF ; ou avec le convertisseur gratuit ODA File Converter), puis ouvrez le DXF.";
                return null;
            }
            if (bytes.Length >= 18 && Encoding.ASCII.GetString(bytes, 0, 18) == "AutoCAD Binary DXF")
            {
                problem = "« " + name + " » est un DXF binaire : enregistrez-le en DXF ASCII (texte) puis recommencez.";
                return null;
            }
            string text;
            try { text = new UTF8Encoding(false, true).GetString(bytes); }
            catch (DecoderFallbackException) { text = Encoding.Latin1.GetString(bytes); }
            DxfDocument doc = Parse(text, name, out problem);
            return doc;
        }

        public static DxfDocument Parse(string text, string name, out string problem)
        {
            problem = null;
            var pairs = Pairs(text);
            if (pairs.Count == 0 || !pairs.Any(p => p.Key == 0 && p.Value == "SECTION"))
            {
                problem = "« " + name + " » n'est pas un fichier DXF lisible (aucune section).";
                return null;
            }
            var doc = new DxfDocument { Name = name };
            int i = 0;
            while (i < pairs.Count)
            {
                if (pairs[i].Key == 0 && pairs[i].Value == "SECTION" && i + 1 < pairs.Count && pairs[i + 1].Key == 2)
                {
                    string section = pairs[i + 1].Value;
                    i += 2;
                    int end = i;
                    while (end < pairs.Count && !(pairs[end].Key == 0 && pairs[end].Value == "ENDSEC")) end++;
                    switch (section)
                    {
                        case "HEADER": Header(pairs, i, end, doc); break;
                        case "TABLES": Tables(pairs, i, end, doc); break;
                        case "BLOCKS": BlocksSection(pairs, i, end, doc); break;
                        case "ENTITIES":
                            foreach (DxfEntity e in Group(pairs, i, end))
                            {
                                if (e.I(67) == 1) { doc.PaperSpaceEntities++; continue; }   // espace papier (cartouches, mises en page)
                                doc.Entities.Add(e);
                            }
                            break;
                    }
                    i = end + 1;
                }
                else i++;
            }
            if (doc.Entities.Count == 0)
            {
                problem = "« " + name + " » ne contient aucun objet dans l'espace objet (modèle).";
                return null;
            }
            return doc;
        }

        private static List<KeyValuePair<int, string>> Pairs(string text)
        {
            var list = new List<KeyValuePair<int, string>>();
            var lines = text.Split('\n');
            for (int k = 0; k + 1 < lines.Length; k += 2)
            {
                string c = lines[k].Trim();
                if (!int.TryParse(c, NumberStyles.Integer, CultureInfo.InvariantCulture, out int code))
                {
                    // Ligne vide parasite : on se recale d'une ligne.
                    k--;
                    continue;
                }
                list.Add(new KeyValuePair<int, string>(code, lines[k + 1].TrimEnd('\r').Trim()));
            }
            return list;
        }

        private static void Header(List<KeyValuePair<int, string>> p, int from, int to, DxfDocument doc)
        {
            for (int i = from; i < to - 1; i++)
            {
                if (p[i].Key != 9) continue;
                string v = p[i].Value;
                if (v == "$INSUNITS" && int.TryParse(p[i + 1].Value, out int u)) doc.InsUnits = u;
                else if (v == "$MEASUREMENT" && int.TryParse(p[i + 1].Value, out int m)) doc.Measurement = m;
            }
        }

        private static void Tables(List<KeyValuePair<int, string>> p, int from, int to, DxfDocument doc)
        {
            foreach (DxfEntity e in Group(p, from, to))
            {
                if (e.Type != "LAYER") continue;
                string name = Decode(e.S(2));
                if (string.IsNullOrEmpty(name)) continue;
                if (!doc.LayerOrder.Contains(name)) doc.LayerOrder.Add(name);
                bool frozen = (e.I(70) & 1) != 0;
                bool off = e.I(62) < 0;
                if (frozen || off) doc.HiddenLayers.Add(name);
            }
        }

        private static void BlocksSection(List<KeyValuePair<int, string>> p, int from, int to, DxfDocument doc)
        {
            DxfBlock current = null;
            foreach (DxfEntity e in Group(p, from, to))
            {
                if (e.Type == "BLOCK")
                {
                    current = new DxfBlock { Name = Decode(e.S(2)) ?? string.Empty, BaseX = e.D(10), BaseY = e.D(20) };
                    if (!string.IsNullOrEmpty(current.Name)) doc.Blocks[current.Name] = current;
                }
                else if (e.Type == "ENDBLK") current = null;
                else current?.Entities.Add(e);
            }
        }

        /// <summary>Regroupe les paires en objets ; POLYLINE recoit ses VERTEX jusqu'a SEQEND, les ATTRIB des INSERT sont ignores.</summary>
        private static List<DxfEntity> Group(List<KeyValuePair<int, string>> p, int from, int to)
        {
            var result = new List<DxfEntity>();
            DxfEntity current = null, owner = null;   // owner : POLYLINE ou INSERT qui attend ses VERTEX / ATTRIB
            for (int i = from; i < to; i++)
            {
                if (p[i].Key != 0)
                {
                    current?.Codes.Add(p[i]);
                    continue;
                }
                string type = p[i].Value;
                if (owner != null && (type == "VERTEX" || type == "ATTRIB"))
                {
                    current = new DxfEntity { Type = type };
                    if (type == "VERTEX") owner.Vertices.Add(current);
                    continue;
                }
                if (type == "SEQEND")
                {
                    owner = null;
                    current = new DxfEntity { Type = type };   // lu puis oublie
                    continue;
                }
                current = new DxfEntity { Type = type };
                result.Add(current);
                owner = type == "POLYLINE" || type == "INSERT" ? current : null;
            }
            return result;
        }

        // ------------------------------------------------------------------ conversion en dessin (metres)

        /// <summary>Unite DXF ($INSUNITS) en metres ; null = non precisee ou inconnue.</summary>
        public static double? UnitFactor(int insUnits)
        {
            switch (insUnits)
            {
                case 1: return 0.0254;      // pouce
                case 2: return 0.3048;      // pied
                case 4: return 0.001;       // millimetre
                case 5: return 0.01;        // centimetre
                case 6: return 1.0;         // metre
                case 7: return 1000.0;      // kilometre
                case 14: return 0.1;        // decimetre
                default: return null;
            }
        }

        public static string UnitLabel(int insUnits)
        {
            switch (insUnits)
            {
                case 1: return "pouces";
                case 2: return "pieds";
                case 4: return "millimètres";
                case 5: return "centimètres";
                case 6: return "mètres";
                case 7: return "kilomètres";
                case 14: return "décimètres";
                default: return "non précisée";
            }
        }

        /// <summary>Etendue du dessin dans l'unite du fichier (aide a choisir l'unite quand le fichier ne la donne pas).</summary>
        public static (double Width, double Height) Extent(DxfDocument doc)
        {
            PlanDrawing raw = ToDrawing(doc, 1.0, 4);
            double x0 = double.MaxValue, y0 = double.MaxValue, x1 = double.MinValue, y1 = double.MinValue;
            foreach (PlanPolyline pl in raw.Polylines)
            {
                for (int k = 0; k + 1 < pl.Points.Count; k += 2)
                {
                    x0 = Math.Min(x0, pl.Points[k]); x1 = Math.Max(x1, pl.Points[k]);
                    y0 = Math.Min(y0, pl.Points[k + 1]); y1 = Math.Max(y1, pl.Points[k + 1]);
                }
            }
            foreach (PlanBlock b in raw.Blocks)
            {
                x0 = Math.Min(x0, b.X); x1 = Math.Max(x1, b.X);
                y0 = Math.Min(y0, b.Y); y1 = Math.Max(y1, b.Y);
            }
            return x1 < x0 ? (0, 0) : (x1 - x0, y1 - y0);
        }

        /// <summary>Dessin pour la page de metre, en METRES (meme forme que le dessin lu par Revit).</summary>
        /// <param name="unitToMeters">Metres par unite du fichier (celle du fichier, ou celle choisie par l'utilisateur).</param>
        public static PlanDrawing ToDrawing(DxfDocument doc, double unitToMeters, int decimals = 4)
        {
            var d = new PlanDrawing { Name = doc.Name };
            foreach (string l in doc.LayerOrder.Where(l => !doc.HiddenLayers.Contains(l))) d.LayerIndex(l);
            int vertices = 0;
            doc.HiddenLayerEntities = 0;
            var ctx = new Walker { Doc = doc, Drawing = d, Scale = unitToMeters, Decimals = decimals };
            ctx.Walk(doc.Entities, Affine.Identity, null, 0, ref vertices);
            // Calques declares mais vides : retires de la liste (la page n'affiche que ce qui a du contenu).
            var used = new HashSet<int>(d.Polylines.Select(x => x.Layer).Concat(d.Blocks.Select(b => b.Layer)));
            if (used.Count < d.Layers.Count)
            {
                var map = new Dictionary<int, int>();
                var keep = new List<string>();
                for (int k = 0; k < d.Layers.Count; k++)
                {
                    if (!used.Contains(k)) continue;
                    map[k] = keep.Count;
                    keep.Add(d.Layers[k]);
                }
                foreach (PlanPolyline pl in d.Polylines) pl.Layer = map[pl.Layer];
                foreach (PlanBlock b in d.Blocks) b.Layer = map[b.Layer];
                d.Layers.Clear();
                d.Layers.AddRange(keep);
            }
            return d;
        }

        private sealed class Walker
        {
            public DxfDocument Doc;
            public PlanDrawing Drawing;
            public double Scale;
            public int Decimals;

            public void Walk(List<DxfEntity> entities, Affine t, string parentLayer, int depth, ref int vertices)
            {
                if (depth > 12) return;
                foreach (DxfEntity e in entities)
                {
                    if (vertices > PlanTakeoff.MaxVertices) { Drawing.Truncated = true; return; }
                    string layer = e.Layer;
                    if (parentLayer != null && layer == "0") layer = parentLayer;   // regle DXF : le calque 0 d'un bloc prend celui de l'insertion
                    if (Doc.HiddenLayers.Contains(layer)) { if (depth == 0) Doc.HiddenLayerEntities++; continue; }
                    bool mirror = e.D(230, 1) < 0;   // axe d'extrusion (0,0,-1) : objet dessine en miroir
                    switch (e.Type)
                    {
                        case "LINE":
                            Add(layer, new List<(double, double)> { (e.D(10), e.D(20)), (e.D(11), e.D(21)) }, false, t, false, ref vertices);
                            break;
                        case "LWPOLYLINE":
                        {
                            var pts = new List<(double X, double Y, double Bulge)>();
                            double x = 0;
                            bool haveX = false;
                            foreach (var kv in e.Codes)
                            {
                                if (kv.Key == 10) { x = Num(kv.Value); haveX = true; }
                                else if (kv.Key == 20 && haveX) { pts.Add((x, Num(kv.Value), 0)); haveX = false; }
                                else if (kv.Key == 42 && pts.Count > 0) pts[pts.Count - 1] = (pts[pts.Count - 1].X, pts[pts.Count - 1].Y, Num(kv.Value));
                            }
                            bool closed = (e.I(70) & 1) != 0;
                            Add(layer, WithBulges(pts, closed, out bool closedOut), closedOut, t, mirror, ref vertices);
                            break;
                        }
                        case "POLYLINE":
                        {
                            int flags = e.I(70);
                            if ((flags & (16 | 64)) != 0) { Doc.Skipped.Add("maillage 3D"); break; }
                            var pts = e.Vertices.Where(v => (v.I(70) & 16) == 0).Select(v => (v.D(10), v.D(20), v.D(42))).ToList();
                            Add(layer, WithBulges(pts, (flags & 1) != 0, out bool closedOut), closedOut, t, mirror, ref vertices);
                            break;
                        }
                        case "CIRCLE":
                            Add(layer, Arc(e.D(10), e.D(20), e.D(40), 0, 2 * Math.PI, true), true, t, mirror, ref vertices);
                            break;
                        case "ARC":
                        {
                            double a0 = e.D(50) * Math.PI / 180, a1 = e.D(51) * Math.PI / 180;
                            while (a1 <= a0) a1 += 2 * Math.PI;
                            Add(layer, Arc(e.D(10), e.D(20), e.D(40), a0, a1, false), false, t, mirror, ref vertices);
                            break;
                        }
                        case "ELLIPSE":
                        {
                            double cx = e.D(10), cy = e.D(20), mx = e.D(11), my = e.D(21), ratio = e.D(40, 1);
                            double s = e.D(41, 0), en = e.D(42, 2 * Math.PI);
                            while (en <= s) en += 2 * Math.PI;
                            bool full = Math.Abs(en - s - 2 * Math.PI) < 1e-6;
                            int n = Math.Max(8, (int)Math.Ceiling((en - s) / (2 * Math.PI) * ArcSegmentsPerTurn));
                            var pts = new List<(double, double)>();
                            for (int k = 0; k <= (full ? n - 1 : n); k++)
                            {
                                double a = s + (en - s) * k / n;
                                pts.Add((cx + mx * Math.Cos(a) - my * ratio * Math.Sin(a), cy + my * Math.Cos(a) + mx * ratio * Math.Sin(a)));
                            }
                            Add(layer, pts, full, t, mirror, ref vertices);
                            break;
                        }
                        case "SPLINE":
                            Add(layer, Spline(e, out bool closedSpline), closedSpline, t, false, ref vertices);
                            break;
                        case "INSERT":
                        {
                            string name = Decode(e.S(2));
                            if (name == null || !Doc.Blocks.TryGetValue(name, out DxfBlock block)) break;
                            double ix = e.D(10), iy = e.D(20);
                            if (mirror) ix = -ix;
                            Affine inner = t * Affine.Translate(ix, iy) * Affine.Rotate(e.D(50) * Math.PI / 180 * (mirror ? -1 : 1))
                                           * Affine.Scale(e.D(41, 1) * (mirror ? -1 : 1), e.D(42, 1)) * Affine.Translate(-block.BaseX, -block.BaseY);
                            (double ox, double oy) = (t * Affine.Translate(ix, iy)).Apply(0, 0);
                            if (!name.StartsWith("*", StringComparison.Ordinal))   // blocs anonymes (cotes, hachures, blocs dynamiques internes)
                                Drawing.Blocks.Add(new PlanBlock { Layer = Drawing.LayerIndex(layer), Name = name, X = R(ox), Y = R(oy) });
                            Walk(block.Entities, inner, layer, depth + 1, ref vertices);
                            break;
                        }
                        case "TEXT": case "MTEXT": case "DIMENSION": case "HATCH": case "SOLID": case "POINT": case "ATTDEF":
                        case "LEADER": case "MLEADER": case "MULTILEADER": case "VIEWPORT": case "IMAGE": case "WIPEOUT": case "XLINE": case "RAY":
                            break;   // pas des longueurs ni des surfaces a metrer
                        default:
                            Doc.Skipped.Add(e.Type);
                            break;
                    }
                }
            }

            private void Add(string layer, List<(double X, double Y)> pts, bool closed, Affine t, bool mirror, ref int vertices)
            {
                if (pts == null || pts.Count < 2) return;
                var pl = new PlanPolyline { Layer = Drawing.LayerIndex(layer), Closed = closed && pts.Count > 2 };
                foreach ((double x, double y) in pts)
                {
                    (double X, double Y) q = t.Apply(mirror ? -x : x, y);
                    pl.Points.Add(R(q.X));
                    pl.Points.Add(R(q.Y));
                }
                if (pl.Points.Count < 4) return;
                vertices += pl.Points.Count / 2;
                Drawing.Polylines.Add(pl);
            }

            private double R(double v) => Math.Round(v * Scale, Decimals);
        }

        private static double Num(string s) => double.TryParse(s, NumberStyles.Float, CultureInfo.InvariantCulture, out double d) ? d : 0;

        /// <summary>Sommets avec « bulge » (arc entre deux sommets : bulge = tan(angle/4)) decoupes en segments.</summary>
        internal static List<(double X, double Y)> WithBulges(List<(double X, double Y, double Bulge)> pts, bool closed, out bool closedOut)
        {
            var list = new List<(double, double)>();
            closedOut = closed;
            if (pts.Count == 0) return list;
            // Polyligne « fermee a la main » (dernier sommet = premier) : fermee, sans doublon.
            if (!closed && pts.Count > 3 && Math.Abs(pts[0].X - pts[pts.Count - 1].X) < 1e-9 && Math.Abs(pts[0].Y - pts[pts.Count - 1].Y) < 1e-9)
            {
                closedOut = true;
                pts = pts.Take(pts.Count - 1).ToList();
                closed = true;
            }
            int n = pts.Count;
            int segs = closed ? n : n - 1;
            list.Add((pts[0].X, pts[0].Y));
            for (int i = 0; i < segs; i++)
            {
                var a = pts[i];
                var b = pts[(i + 1) % n];
                if (Math.Abs(a.Bulge) > 1e-9)
                {
                    double theta = 4 * Math.Atan(a.Bulge);   // angle balaye, signe = sens
                    double dx = b.X - a.X, dy = b.Y - a.Y, chord = Math.Sqrt(dx * dx + dy * dy);
                    if (chord > 1e-12)
                    {
                        double r = chord / (2 * Math.Sin(Math.Abs(theta) / 2));
                        double mx = (a.X + b.X) / 2, my = (a.Y + b.Y) / 2;
                        double h = r * Math.Cos(Math.Abs(theta) / 2);   // distance du centre a la corde
                        double sign = theta > 0 ? 1 : -1;
                        double cx = mx - sign * h * dy / chord, cy = my + sign * h * dx / chord;
                        double a0 = Math.Atan2(a.Y - cy, a.X - cx);
                        int k = Math.Max(2, (int)Math.Ceiling(Math.Abs(theta) / (2 * Math.PI) * ArcSegmentsPerTurn));
                        for (int j = 1; j < k; j++)
                        {
                            double ang = a0 + theta * j / k;
                            list.Add((cx + r * Math.Cos(ang), cy + r * Math.Sin(ang)));
                        }
                    }
                }
                if (!(closed && i == segs - 1)) list.Add((b.X, b.Y));
            }
            return list;
        }

        private static List<(double X, double Y)> Arc(double cx, double cy, double r, double a0, double a1, bool full)
        {
            var list = new List<(double, double)>();
            if (r <= 0) return list;
            int n = Math.Max(full ? 12 : 2, (int)Math.Ceiling((a1 - a0) / (2 * Math.PI) * ArcSegmentsPerTurn));
            for (int k = 0; k <= (full ? n - 1 : n); k++)
            {
                double a = a0 + (a1 - a0) * k / n;
                list.Add((cx + r * Math.Cos(a), cy + r * Math.Sin(a)));
            }
            return list;
        }

        /// <summary>Spline : points de passage s'il y en a, sinon courbe B-spline evaluee (algorithme de de Boor).</summary>
        private static List<(double X, double Y)> Spline(DxfEntity e, out bool closed)
        {
            closed = (e.I(70) & 1) != 0;
            var ctrl = new List<(double X, double Y)>();
            var fit = new List<(double X, double Y)>();
            var knots = new List<double>();
            double cx = 0, fx = 0;
            foreach (var kv in e.Codes)
            {
                switch (kv.Key)
                {
                    case 10: cx = Num(kv.Value); break;
                    case 20: ctrl.Add((cx, Num(kv.Value))); break;
                    case 11: fx = Num(kv.Value); break;
                    case 21: fit.Add((fx, Num(kv.Value))); break;
                    case 40: knots.Add(Num(kv.Value)); break;
                }
            }
            int p = e.I(71, 3);
            if (ctrl.Count >= p + 1 && knots.Count == ctrl.Count + p + 1)
            {
                var pts = new List<(double, double)>();
                double u0 = knots[p], u1 = knots[ctrl.Count];
                int n = Math.Max(8, ctrl.Count * 8);
                for (int k = 0; k <= n; k++) pts.Add(DeBoor(p, knots, ctrl, u0 + (u1 - u0) * k / n));
                return pts;
            }
            if (fit.Count >= 3) return ThroughPoints(closed && fit[0] != fit[fit.Count - 1] ? fit.Concat(new[] { fit[0] }).ToList() : fit);
            return fit.Count >= 2 ? fit : ctrl;
        }

        /// <summary>Courbe lisse passant par les points de passage (spline cubique naturelle, parametre = longueur des cordes).</summary>
        private static List<(double X, double Y)> ThroughPoints(List<(double X, double Y)> f)
        {
            int n = f.Count;
            var t = new double[n];
            for (int i = 1; i < n; i++) t[i] = t[i - 1] + Math.Max(1e-12, Math.Sqrt(Sq(f[i].X - f[i - 1].X) + Sq(f[i].Y - f[i - 1].Y)));
            double[] mx = Natural(t, f.Select(q => q.X).ToArray()), my = Natural(t, f.Select(q => q.Y).ToArray());
            var pts = new List<(double X, double Y)> { f[0] };
            const int steps = 16;
            for (int i = 0; i < n - 1; i++)
            {
                double h = t[i + 1] - t[i];
                for (int k = 1; k <= steps; k++)
                {
                    double a = (double)k / steps, b = 1 - a;
                    double c = (b * b * b - b) * h * h / 6, d = (a * a * a - a) * h * h / 6;
                    pts.Add((b * f[i].X + a * f[i + 1].X + c * mx[i] + d * mx[i + 1],
                             b * f[i].Y + a * f[i + 1].Y + c * my[i] + d * my[i + 1]));
                }
            }
            return pts;
        }

        /// <summary>Derivees secondes d'une spline cubique naturelle (algorithme de Thomas).</summary>
        private static double[] Natural(double[] t, double[] y)
        {
            int n = y.Length;
            var m = new double[n];
            if (n < 3) return m;
            var c = new double[n];
            var d = new double[n];
            for (int i = 1; i < n - 1; i++)
            {
                double h0 = t[i] - t[i - 1], h1 = t[i + 1] - t[i];
                double a = h0 / 6, b = (h0 + h1) / 3, cc = h1 / 6;
                double r = (y[i + 1] - y[i]) / h1 - (y[i] - y[i - 1]) / h0;
                double den = b - a * c[i - 1];
                c[i] = cc / den;
                d[i] = (r - a * d[i - 1]) / den;
            }
            for (int i = n - 2; i >= 1; i--) m[i] = d[i] - c[i] * m[i + 1];
            return m;
        }

        private static double Sq(double v) => v * v;

        private static (double X, double Y) DeBoor(int p, List<double> u, List<(double X, double Y)> c, double t)
        {
            int k = p;
            while (k < c.Count - 1 && t >= u[k + 1]) k++;
            var d = new (double X, double Y)[p + 1];
            for (int j = 0; j <= p; j++) d[j] = c[j + k - p];
            for (int r = 1; r <= p; r++)
            {
                for (int j = p; j >= r; j--)
                {
                    double den = u[j + 1 + k - r] - u[j + k - p];
                    double alpha = den == 0 ? 0 : (t - u[j + k - p]) / den;
                    d[j] = ((1 - alpha) * d[j - 1].X + alpha * d[j].X, (1 - alpha) * d[j - 1].Y + alpha * d[j].Y);
                }
            }
            return d[p];
        }

        /// <summary>Echappements DXF dans les noms : \U+00E9 -> e accent.</summary>
        public static string Decode(string s)
        {
            if (string.IsNullOrEmpty(s) || s.IndexOf("\\U+", StringComparison.OrdinalIgnoreCase) < 0) return s;
            return Regex.Replace(s, @"\\[Uu]\+([0-9A-Fa-f]{4})", m => ((char)int.Parse(m.Groups[1].Value, NumberStyles.HexNumber, CultureInfo.InvariantCulture)).ToString());
        }

        private readonly struct Affine
        {
            private readonly double a, b, c, d, e, f;   // x' = a x + b y + c ; y' = d x + e y + f
            private Affine(double a, double b, double c, double d, double e, double f) { this.a = a; this.b = b; this.c = c; this.d = d; this.e = e; this.f = f; }
            public static Affine Identity => new Affine(1, 0, 0, 0, 1, 0);
            public static Affine Translate(double x, double y) => new Affine(1, 0, x, 0, 1, y);
            public static Affine Scale(double sx, double sy) => new Affine(sx, 0, 0, 0, sy, 0);
            public static Affine Rotate(double r) => new Affine(Math.Cos(r), -Math.Sin(r), 0, Math.Sin(r), Math.Cos(r), 0);
            public (double X, double Y) Apply(double x, double y) => (a * x + b * y + c, d * x + e * y + f);
            public static Affine operator *(Affine m, Affine n) => new Affine(
                m.a * n.a + m.b * n.d, m.a * n.b + m.b * n.e, m.a * n.c + m.b * n.f + m.c,
                m.d * n.a + m.e * n.d, m.d * n.b + m.e * n.e, m.d * n.c + m.e * n.f + m.f);
        }
    }
}

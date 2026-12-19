using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Media3D;
using DanCI.BOQ.Core.Diagnostics;
using DanCI.BOQ.Core.Model;

namespace DanCI.BOQ.Standalone
{
    /// <summary>
    /// Vue 3D integree de DanCI autonome (0.252.0) : remplace la vue 3D de Revit. Montre les formes lues dans
    /// l'IFC ; tourne (glisser), deplace (clic droit ou molette enfoncee), zoome (molette) ; un clic sur un
    /// element affiche sa fiche. Selection, isolement, couleurs (lot, statut, cout, prix), suivi et simulation 4D
    /// demandes par la fenetre DanCI s'y affichent. AFFICHAGE SEULEMENT : rien n'est calcule ici, aucun fichier
    /// n'est modifie.
    /// </summary>
    internal sealed class Viewer3DWindow : Window
    {
        private enum Look { Normal, Accent, Ghost, Hidden }

        private sealed class Part
        {
            public ElementGeometry Geometry;
            public long Id;
            public Point3D[] Points;
            public Color Own;
        }

        private sealed class Batch
        {
            public MeshGeometry3D Mesh;
            public List<(int FirstTriangle, Part Part)> Ranges = new List<(int, Part)>();
        }

        // Palette : nuit profonde, cyan DanCI pour l'interface, orange pour ce qui est demande.
        private static readonly Color Ink = Color.FromRgb(0x05, 0x0B, 0x17), Deep = Color.FromRgb(0x0C, 0x1A, 0x33);
        private static readonly Color Cyan = Color.FromRgb(0x22, 0xE4, 0xFF), Orange = Color.FromRgb(0xFF, 0x8A, 0x00);
        private static readonly Color GhostColor = Color.FromArgb(34, 0xB8, 0xC8, 0xE0);
        private static readonly Brush Text = new SolidColorBrush(Color.FromRgb(0xE8, 0xF0, 0xFA));
        private static readonly Brush SubText = new SolidColorBrush(Color.FromRgb(0x8F, 0xA3, 0xC0));
        private static readonly Brush Glass = new SolidColorBrush(Color.FromArgb(0xD8, 0x09, 0x14, 0x28));
        private static readonly Brush Edge = new SolidColorBrush(Color.FromArgb(0x55, 0x22, 0xE4, 0xFF));

        private readonly Viewport3D viewport = new Viewport3D { ClipToBounds = true };
        private readonly Border surface = new Border { Background = Brushes.Transparent };
        private readonly PerspectiveCamera camera = new PerspectiveCamera { FieldOfView = 40, NearPlaneDistance = 0.05, FarPlaneDistance = 20000, UpDirection = new Vector3D(0, 0, 1) };
        private readonly Model3DGroup models = new Model3DGroup();
        private readonly List<Part> parts = new List<Part>();
        private readonly Dictionary<long, Part> byId = new Dictionary<long, Part>();
        private readonly Dictionary<MeshGeometry3D, Batch> batches = new Dictionary<MeshGeometry3D, Batch>();
        private readonly Dictionary<long, List<ElementQuantity>> quantitiesById = new Dictionary<long, List<ElementQuantity>>();
        private readonly Dictionary<long, int> boqLinesById = new Dictionary<long, int>();

        private readonly TextBlock title = new TextBlock { Foreground = Text, FontSize = 15, FontWeight = FontWeights.SemiBold, TextTrimming = TextTrimming.CharacterEllipsis };
        private readonly TextBlock mode = new TextBlock { Foreground = new SolidColorBrush(Cyan), FontSize = 12, Margin = new Thickness(0, 2, 0, 0), TextWrapping = TextWrapping.Wrap };
        private readonly TextBlock note = new TextBlock { Foreground = SubText, FontSize = 11, Margin = new Thickness(0, 6, 0, 0), TextWrapping = TextWrapping.Wrap, MaxWidth = 420 };
        private readonly StackPanel legend = new StackPanel();
        private readonly Border legendCard;
        private readonly StackPanel info = new StackPanel();
        private readonly Border infoCard;
        private readonly Border empty;

        private Dictionary<long, Color> overrideColors;   // couleurs demandees (lot, suivi, 4D) ; null = couleurs de l'IFC
        private Dictionary<long, Look> looks;             // aspect par element ; null = tout normal
        private Look others = Look.Normal;                 // aspect des elements absents de « looks »
        private long? picked;

        private Point3D center;
        private double radius = 10, azimuth = -50, elevation = 28, distance = 40, homeDistance = 40;
        private Point lastMouse;
        private bool rotating, panning, moved;

        public Viewer3DWindow()
        {
            Title = "DanCI — Vue 3D";
            Width = 1100;
            Height = 760;
            MinWidth = 560;
            MinHeight = 400;
            WindowStartupLocation = WindowStartupLocation.CenterOwner;
            var back = new LinearGradientBrush(Deep, Ink, new Point(0.5, 0), new Point(0.5, 1));
            Background = back;
            FontFamily = new FontFamily("Segoe UI");

            viewport.Camera = camera;
            var lights = new Model3DGroup();
            lights.Children.Add(new AmbientLight(Color.FromRgb(0x5A, 0x60, 0x6C)));
            lights.Children.Add(new DirectionalLight(Color.FromRgb(0xD8, 0xD8, 0xD0), new Vector3D(-0.5, 0.8, -1)));
            lights.Children.Add(new DirectionalLight(Color.FromRgb(0x50, 0x5C, 0x70), new Vector3D(0.6, -0.4, -0.3)));
            viewport.Children.Add(new ModelVisual3D { Content = lights });
            viewport.Children.Add(new ModelVisual3D { Content = models });

            var root = new Grid();
            // Halo doux sous le batiment (pas de quadrillage).
            root.Children.Add(new Border
            {
                IsHitTestVisible = false,
                Background = new RadialGradientBrush(Color.FromArgb(0x40, 0x22, 0xE4, 0xFF), Color.FromArgb(0, 0x22, 0xE4, 0xFF))
                {
                    Center = new Point(0.5, 0.62), GradientOrigin = new Point(0.5, 0.62), RadiusX = 0.42, RadiusY = 0.28
                }
            });
            root.Children.Add(surface);

            // En-tete : nom du fichier, mode en cours, remarques de lecture.
            var head = new StackPanel();
            head.Children.Add(title);
            head.Children.Add(mode);
            head.Children.Add(note);
            root.Children.Add(Card(head, HorizontalAlignment.Left, VerticalAlignment.Top, new Thickness(16, 14, 0, 0), accent: true));

            // Legende des couleurs (masquee sans couleurs demandees).
            legendCard = Card(new ScrollViewer { Content = legend, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, MaxHeight = 360 },
                HorizontalAlignment.Right, VerticalAlignment.Top, new Thickness(0, 14, 16, 0));
            legendCard.Visibility = Visibility.Collapsed;
            root.Children.Add(legendCard);

            // Fiche de l'element clique.
            infoCard = Card(info, HorizontalAlignment.Left, VerticalAlignment.Bottom, new Thickness(16, 0, 0, 54));
            infoCard.Visibility = Visibility.Collapsed;
            infoCard.MaxWidth = 380;
            root.Children.Add(infoCard);

            // Boutons de vue.
            var bar = new StackPanel { Orientation = Orientation.Horizontal };
            bar.Children.Add(ViewButton("3D", () => { azimuth = -50; elevation = 28; distance = homeDistance; PlaceCamera(); }));
            bar.Children.Add(ViewButton("Dessus", () => { azimuth = -90; elevation = 89; distance = homeDistance; PlaceCamera(); }));
            bar.Children.Add(ViewButton("Face", () => { azimuth = -90; elevation = 4; distance = homeDistance; PlaceCamera(); }));
            bar.Children.Add(ViewButton("Côté", () => { azimuth = 0; elevation = 4; distance = homeDistance; PlaceCamera(); }));
            bar.Children.Add(ViewButton("Tout afficher", () => { ShowNormal(null); }));
            root.Children.Add(Card(bar, HorizontalAlignment.Right, VerticalAlignment.Bottom, new Thickness(0, 0, 16, 14), padding: new Thickness(6)));

            root.Children.Add(new TextBlock
            {
                Text = "Glisser : tourner   ·   clic droit : déplacer   ·   molette : zoom   ·   clic : fiche de l'élément   ·   double-clic : recentrer",
                Foreground = SubText, FontSize = 11, Opacity = 0.8, IsHitTestVisible = false,
                HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Bottom, Margin = new Thickness(18, 0, 0, 20)
            });

            empty = Card(new TextBlock
            {
                Text = "Ouvrez un fichier IFC : sa maquette 3D s'affiche ici.",
                Foreground = Text, FontSize = 14, TextAlignment = TextAlignment.Center
            }, HorizontalAlignment.Center, VerticalAlignment.Center, new Thickness(0), accent: true, padding: new Thickness(24, 16, 24, 16));
            root.Children.Add(empty);

            Content = root;
            surface.Child = viewport;
            surface.MouseLeftButtonDown += (s, e) => { rotating = true; moved = false; lastMouse = e.GetPosition(viewport); surface.CaptureMouse(); if (e.ClickCount == 2) Recenter(); };
            surface.MouseRightButtonDown += (s, e) => { panning = true; moved = false; lastMouse = e.GetPosition(viewport); surface.CaptureMouse(); };
            surface.MouseDown += (s, e) => { if (e.ChangedButton == MouseButton.Middle) { panning = true; lastMouse = e.GetPosition(viewport); surface.CaptureMouse(); } };
            surface.MouseUp += OnMouseUp;
            surface.MouseMove += OnMouseMove;
            surface.MouseWheel += (s, e) => { distance = Math.Max(radius * 0.05, Math.Min(homeDistance * 6, distance * (e.Delta > 0 ? 0.85 : 1.18))); PlaceCamera(); };
        }

        // ------------------------------------------------------------------ donnees

        /// <summary>Charge les formes du fichier ouvert (remplace les precedentes).</summary>
        public void SetModel(string fileName, ModelGeometry geometry, IEnumerable<ElementQuantity> quantities, BoqResult boq)
        {
            parts.Clear();
            byId.Clear();
            quantitiesById.Clear();
            boqLinesById.Clear();
            picked = null;
            infoCard.Visibility = Visibility.Collapsed;
            title.Text = fileName ?? "Maquette IFC";

            foreach (ElementQuantity q in quantities ?? Enumerable.Empty<ElementQuantity>())
            {
                if (q == null) continue;
                if (!quantitiesById.TryGetValue(q.ElementId, out List<ElementQuantity> list)) quantitiesById[q.ElementId] = list = new List<ElementQuantity>();
                list.Add(q);
            }
            if (boq != null)
            {
                foreach (BoqLine line in boq.AllLines)
                {
                    foreach (long id in line.Contributions.Where(c => c.Element != null).Select(c => c.Element.ElementId).Distinct())
                        boqLinesById[id] = boqLinesById.TryGetValue(id, out int n) ? n + 1 : 1;
                }
            }

            int far = 0, ground = 0;
            if (geometry != null)
            {
                List<ElementGeometry> all = geometry.Elements.Values.Where(g => g.TriangleCount > 0).ToList();
                // Comme le tableau de bord : objets egares tres loin et grands terrains ecartes (ils ecrasent le batiment).
                var solid = all.Where(g => !g.IsSpace).ToList();
                var drop = new HashSet<ElementGeometry>(Core.Dashboard.BuildingModel3D.FarAway(solid));
                far = drop.Count;
                var rest = solid.Where(g => !g.IsGround && !drop.Contains(g)).ToList();
                foreach (ElementGeometry g in solid.Where(g => g.IsGround && !drop.Contains(g)))
                {
                    if (rest.Count == 0 || Core.Dashboard.BuildingModel3D.IsTooBig(g, rest)) { drop.Add(g); ground++; }
                }
                foreach (ElementGeometry g in all)
                {
                    if (drop.Contains(g) || !TryId(g.Key, out long id)) continue;
                    var pts = new Point3D[g.Positions.Count / 3];
                    for (int i = 0; i < pts.Length; i++) pts[i] = new Point3D(g.Positions[3 * i], g.Positions[3 * i + 1], g.Positions[3 * i + 2]);
                    var part = new Part { Geometry = g, Id = id, Points = pts, Own = ParseColor(g.Color, Color.FromRgb(0xC8, 0xCD, 0xD6)) };
                    parts.Add(part);
                    byId[id] = part;
                }
            }

            var remarks = new List<string>();
            if (geometry != null) remarks.AddRange(geometry.Warnings);
            if (far > 0) remarks.Add(far + " objet(s) très éloigné(s) du bâtiment non montré(s).");
            if (ground > 0) remarks.Add(ground + " terrain(s) bien plus grand(s) que le projet non montré(s).");
            note.Text = string.Join(" ", remarks);
            note.Visibility = remarks.Count > 0 ? Visibility.Visible : Visibility.Collapsed;
            empty.Visibility = parts.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
            if (parts.Count == 0 && geometry != null)
                ((TextBlock)empty.Child).Text = "Aucune forme 3D lisible dans cet IFC.\nLe métré, le BOQ et les exports restent disponibles.";

            Frame();
            ShowNormal(null);
            azimuth = -50; elevation = 28; distance = homeDistance;
            PlaceCamera();
        }

        public int DrawnCount => parts.Count;

        public bool Has(long id) => byId.ContainsKey(id);

        private static bool TryId(string key, out long id)
        {
            id = 0;
            int bar = key?.LastIndexOf('|') ?? -1;
            return bar >= 0 && long.TryParse(key.Substring(bar + 1), NumberStyles.Integer, CultureInfo.InvariantCulture, out id);
        }

        private static Color ParseColor(string hex, Color fallback)
        {
            if (string.IsNullOrWhiteSpace(hex)) return fallback;
            try { return (Color)ColorConverter.ConvertFromString(hex.Trim()); }
            catch (Exception ex) when (ex is FormatException || ex is NotSupportedException) { return fallback; }
        }

        // ------------------------------------------------------------------ demandes de la fenetre DanCI

        /// <summary>Couleurs de l'IFC, tout visible.</summary>
        public void ShowNormal(string label)
        {
            overrideColors = null;
            looks = null;
            others = Look.Normal;
            mode.Text = label ?? "Couleurs de la maquette — " + parts.Count + " élément(s)";
            SetLegend(null);
            Redraw();
        }

        /// <summary>Elements demandes en orange, le reste en verre ; cadrage sur eux.</summary>
        public int ShowSelection(IEnumerable<long> ids, string label)
        {
            var set = ids.Where(byId.ContainsKey).Distinct().ToList();
            overrideColors = null;
            looks = set.ToDictionary(i => i, _ => Look.Accent);
            others = Look.Ghost;
            mode.Text = label ?? "Sélection : " + set.Count + " élément(s)";
            SetLegend(null);
            Redraw();
            if (set.Count > 0) Frame(set.Select(i => byId[i]));
            return set.Count;
        }

        /// <summary>Seuls ces elements, dans leurs couleurs ; les autres caches.</summary>
        public int ShowIsolated(IEnumerable<long> ids, string label)
        {
            var set = ids.Where(byId.ContainsKey).Distinct().ToList();
            overrideColors = null;
            looks = set.ToDictionary(i => i, _ => Look.Normal);
            others = Look.Hidden;
            mode.Text = (label ?? "Isolé") + " — " + set.Count + " élément(s)";
            SetLegend(null);
            Redraw();
            if (set.Count > 0) Frame(set.Select(i => byId[i]));
            return set.Count;
        }

        /// <summary>Couleurs demandees (lot, statut, cout, prix, suivi) ; les elements sans couleur en verre.</summary>
        public int ShowColors(IReadOnlyDictionary<long, string> colors, IEnumerable<(string Label, string Color, int Count)> legendRows, string label)
        {
            overrideColors = new Dictionary<long, Color>();
            looks = new Dictionary<long, Look>();
            foreach (var kv in colors)
            {
                if (!byId.ContainsKey(kv.Key)) continue;
                overrideColors[kv.Key] = ParseColor(kv.Value, Orange);
                looks[kv.Key] = Look.Normal;
            }
            others = Look.Ghost;
            mode.Text = label;
            SetLegend(legendRows);
            Redraw();
            return looks.Count;
        }

        /// <summary>Une image de la simulation 4D : construit = normal, en cours = couleur du lot, a venir = cache.</summary>
        public void ShowFrame(IReadOnlyCollection<long> built, IReadOnlyDictionary<long, string> running, IReadOnlyCollection<long> all, string label, double? angle, double? elev)
        {
            overrideColors = new Dictionary<long, Color>();
            looks = new Dictionary<long, Look>();
            foreach (long id in all ?? (IReadOnlyCollection<long>)new long[0]) looks[id] = Look.Hidden;
            foreach (long id in built ?? (IReadOnlyCollection<long>)new long[0]) looks[id] = Look.Normal;
            foreach (var kv in running ?? new Dictionary<long, string>())
            {
                looks[kv.Key] = Look.Normal;
                overrideColors[kv.Key] = ParseColor(kv.Value, Orange);
            }
            others = Look.Ghost;   // hors planning (contexte) : en verre
            mode.Text = label ?? "Simulation 4D";
            SetLegend(null);
            if (angle.HasValue) azimuth = angle.Value - 90;
            if (elev.HasValue) elevation = Math.Max(2, elev.Value);
            if (angle.HasValue || elev.HasValue) PlaceCamera();
            Redraw();
        }

        private void SetLegend(IEnumerable<(string Label, string Color, int Count)> rows)
        {
            legend.Children.Clear();
            var list = rows?.ToList();
            if (list == null || list.Count == 0)
            {
                legendCard.Visibility = Visibility.Collapsed;
                return;
            }
            legend.Children.Add(new TextBlock { Text = "Légende", Foreground = Text, FontWeight = FontWeights.SemiBold, FontSize = 12, Margin = new Thickness(0, 0, 0, 6) });
            foreach (var r in list)
            {
                var row = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 2, 0, 2) };
                row.Children.Add(new Border { Width = 12, Height = 12, CornerRadius = new CornerRadius(3), Background = new SolidColorBrush(ParseColor(r.Color, Orange)), Margin = new Thickness(0, 1, 8, 0) });
                row.Children.Add(new TextBlock { Text = r.Label, Foreground = Text, FontSize = 12, MaxWidth = 220, TextTrimming = TextTrimming.CharacterEllipsis });
                if (r.Count > 0) row.Children.Add(new TextBlock { Text = "  " + r.Count, Foreground = SubText, FontSize = 11 });
                legend.Children.Add(row);
            }
            legendCard.Visibility = Visibility.Visible;
        }

        // ------------------------------------------------------------------ dessin

        private Look LookOf(Part p)
        {
            if (p.Geometry.IsSpace)
            {
                // Pieces (volumes d'air) : montrees seulement quand elles sont demandees.
                return looks != null && looks.TryGetValue(p.Id, out Look l) && l != Look.Hidden ? Look.Accent : Look.Hidden;
            }
            if (looks == null) return Look.Normal;
            return looks.TryGetValue(p.Id, out Look look) ? look : others;
        }

        private Color ColorOf(Part p, Look look)
        {
            if (look == Look.Ghost) return GhostColor;
            if (look == Look.Accent) return p.Geometry.IsSpace ? Color.FromArgb(110, 0x6F, 0xB7, 0xFF) : Orange;
            if (overrideColors != null && overrideColors.TryGetValue(p.Id, out Color c)) return c;
            return p.Own;
        }

        /// <summary>Regroupe les elements par couleur (un maillage par couleur : rapide meme avec des milliers d'elements).</summary>
        private void Redraw()
        {
            try
            {
                models.Children.Clear();
                batches.Clear();
                var groups = new Dictionary<Color, Batch>();
                foreach (Part p in parts)
                {
                    Look look = LookOf(p);
                    if (look == Look.Hidden) continue;
                    Color c = ColorOf(p, look);
                    if (picked == p.Id) c = Cyan;
                    if (!groups.TryGetValue(c, out Batch b))
                    {
                        b = new Batch { Mesh = new MeshGeometry3D() };
                        groups[c] = b;
                    }
                    b.Ranges.Add((b.Mesh.Positions.Count / 3, p));
                    foreach (Point3D pt in p.Points) b.Mesh.Positions.Add(pt);
                }
                // Opaques d'abord, transparents ensuite (sinon ils cachent ce qui est derriere).
                foreach (var kv in groups.OrderBy(g => g.Key.A < 255 ? 1 : 0))
                {
                    var brush = new SolidColorBrush(kv.Key);
                    brush.Freeze();
                    Material m = kv.Key.A < 255
                        ? (Material)new DiffuseMaterial(brush)
                        : new MaterialGroup { Children = { new DiffuseMaterial(brush), new SpecularMaterial(new SolidColorBrush(Color.FromArgb(40, 255, 255, 255)), 30) } };
                    m.Freeze();
                    kv.Value.Mesh.Freeze();
                    batches[kv.Value.Mesh] = kv.Value;
                    var model = new GeometryModel3D(kv.Value.Mesh, m) { BackMaterial = m };
                    model.Freeze();
                    models.Children.Add(model);
                }
            }
            catch (Exception ex)
            {
                BoqLog.Error("Vue 3D autonome : dessin impossible.", ex);
                note.Text = "Dessin 3D impossible : " + ex.Message;
                note.Visibility = Visibility.Visible;
            }
        }

        // ------------------------------------------------------------------ camera

        private void Frame(IEnumerable<Part> subset = null)
        {
            var list = (subset ?? parts.Where(p => !p.Geometry.IsSpace)).ToList();
            if (list.Count == 0) list = parts;
            if (list.Count == 0) { center = new Point3D(); radius = 10; homeDistance = distance = 40; return; }
            double x0 = double.MaxValue, y0 = double.MaxValue, z0 = double.MaxValue, x1 = double.MinValue, y1 = double.MinValue, z1 = double.MinValue;
            foreach (Part p in list)
            {
                foreach (Point3D q in p.Points)
                {
                    if (q.X < x0) x0 = q.X; if (q.X > x1) x1 = q.X;
                    if (q.Y < y0) y0 = q.Y; if (q.Y > y1) y1 = q.Y;
                    if (q.Z < z0) z0 = q.Z; if (q.Z > z1) z1 = q.Z;
                }
            }
            center = new Point3D((x0 + x1) / 2, (y0 + y1) / 2, (z0 + z1) / 2);
            radius = Math.Max(0.5, Math.Sqrt((x1 - x0) * (x1 - x0) + (y1 - y0) * (y1 - y0) + (z1 - z0) * (z1 - z0)) / 2);
            distance = radius / Math.Tan(camera.FieldOfView * Math.PI / 360) * 1.15;
            if (subset == null) homeDistance = distance;
            camera.NearPlaneDistance = Math.Max(0.01, radius / 500);
            camera.FarPlaneDistance = Math.Max(1000, radius * 60);
            PlaceCamera();
        }

        private void Recenter()
        {
            Frame();
            azimuth = -50; elevation = 28;
            PlaceCamera();
        }

        private void PlaceCamera()
        {
            double a = azimuth * Math.PI / 180, e = elevation * Math.PI / 180;
            var dir = new Vector3D(Math.Cos(e) * Math.Cos(a), Math.Cos(e) * Math.Sin(a), Math.Sin(e));
            camera.Position = center + dir * distance;
            camera.LookDirection = -dir * distance;
            camera.UpDirection = elevation > 88 ? new Vector3D(-Math.Cos(a), -Math.Sin(a), 0) : new Vector3D(0, 0, 1);
        }

        private void OnMouseMove(object sender, MouseEventArgs e)
        {
            if (!rotating && !panning) return;
            Point p = e.GetPosition(viewport);
            Vector d = p - lastMouse;
            lastMouse = p;
            if (Math.Abs(d.X) + Math.Abs(d.Y) > 1) moved = true;
            if (rotating)
            {
                azimuth -= d.X * 0.4;
                elevation = Math.Max(-10, Math.Min(89, elevation + d.Y * 0.3));
            }
            else
            {
                // Deplacement dans le plan de l'ecran, proportionnel a la distance.
                Vector3D look = camera.LookDirection; look.Normalize();
                Vector3D right = Vector3D.CrossProduct(look, new Vector3D(0, 0, 1));
                if (right.Length < 1e-6) right = new Vector3D(1, 0, 0);
                right.Normalize();
                Vector3D up = Vector3D.CrossProduct(right, look);
                double k = distance * 0.0016;
                center += -right * d.X * k + up * d.Y * k;
            }
            PlaceCamera();
        }

        private void OnMouseUp(object sender, MouseButtonEventArgs e)
        {
            bool click = rotating && !moved && e.ChangedButton == MouseButton.Left;
            rotating = panning = false;
            surface.ReleaseMouseCapture();
            if (click) Pick(e.GetPosition(viewport));
        }

        // ------------------------------------------------------------------ fiche d'un element

        private void Pick(Point at)
        {
            Part hit = null;
            VisualTreeHelper.HitTest(viewport, null, r =>
            {
                if (r is RayMeshGeometry3DHitTestResult m && batches.TryGetValue(m.MeshHit, out Batch b))
                {
                    int tri = m.VertexIndex1 / 3;
                    for (int i = b.Ranges.Count - 1; i >= 0; i--)
                    {
                        if (b.Ranges[i].FirstTriangle <= tri) { hit = b.Ranges[i].Part; break; }
                    }
                    return HitTestResultBehavior.Stop;
                }
                return HitTestResultBehavior.Continue;
            }, new PointHitTestParameters(at));
            picked = hit?.Id;
            Redraw();
            ShowInfo(hit);
        }

        private void ShowInfo(Part p)
        {
            info.Children.Clear();
            if (p == null)
            {
                infoCard.Visibility = Visibility.Collapsed;
                return;
            }
            quantitiesById.TryGetValue(p.Id, out List<ElementQuantity> qs);
            ElementQuantity q = qs?.FirstOrDefault();
            string name = q == null ? "Élément IFC #" + p.Id : (q.CategoryLabel ?? q.Category) + (string.IsNullOrWhiteSpace(q.TypeName) ? string.Empty : " — " + q.TypeName);
            info.Children.Add(new TextBlock { Text = name, Foreground = Text, FontSize = 13, FontWeight = FontWeights.SemiBold, TextWrapping = TextWrapping.Wrap });
            void Row(string k, string v)
            {
                if (string.IsNullOrWhiteSpace(v)) return;
                var t = new TextBlock { Foreground = SubText, FontSize = 12, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 3, 0, 0) };
                t.Inlines.Add(new System.Windows.Documents.Run(k + " : "));
                t.Inlines.Add(new System.Windows.Documents.Run(v) { Foreground = Text });
                info.Children.Add(t);
            }
            Row("Identifiant IFC", "#" + p.Id);
            Row("Niveau", q?.Level ?? p.Geometry.Level);
            Row("Matériau", q?.Material);
            if (qs != null)
            {
                foreach (ElementQuantity x in qs.Take(6))
                    Row(x.Kind ?? "Quantité", x.Value.ToString("#,##0.###", CultureInfo.GetCultureInfo("fr-FR")) + " " + x.Unit.Symbol());
            }
            Row("Lignes du BOQ", boqLinesById.TryGetValue(p.Id, out int n) ? n.ToString(CultureInfo.InvariantCulture) : (q == null ? "hors métré" : "0"));
            if (p.Geometry.Simplified) Row("Forme", "simplifiée (boîte englobante)");
            infoCard.Visibility = Visibility.Visible;
        }

        // ------------------------------------------------------------------ habillage

        private static Border Card(UIElement child, HorizontalAlignment h, VerticalAlignment v, Thickness margin, bool accent = false, Thickness? padding = null) => new Border
        {
            Child = child,
            HorizontalAlignment = h,
            VerticalAlignment = v,
            Margin = margin,
            Padding = padding ?? new Thickness(14, 10, 14, 12),
            Background = Glass,
            BorderBrush = Edge,
            BorderThickness = accent ? new Thickness(3, 1, 1, 1) : new Thickness(1),
            CornerRadius = new CornerRadius(10)
        };

        private static Button ViewButton(string text, Action click)
        {
            var b = new Button
            {
                Content = text,
                Margin = new Thickness(3, 0, 3, 0),
                Padding = new Thickness(12, 5, 12, 6),
                Foreground = Text,
                Background = new SolidColorBrush(Color.FromArgb(0x30, 0x22, 0xE4, 0xFF)),
                BorderBrush = Edge,
                BorderThickness = new Thickness(1),
                Cursor = Cursors.Hand,
                FontSize = 12
            };
            b.Click += (s, e) => click();
            return b;
        }
    }
}

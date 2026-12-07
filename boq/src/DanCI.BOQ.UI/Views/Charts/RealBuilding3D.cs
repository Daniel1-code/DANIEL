using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Media3D;
using System.Windows.Threading;
using DanCI.BOQ.Core.Dashboard;

namespace DanCI.BOQ.UI.Views.Charts
{
    /// <summary>
    /// Le VRAI batiment dans le tableau de bord (0.124.0, habille en 0.125.0) : les formes 3D lues dans la
    /// maquette Revit, colorees par niveau, sur un sol quadrille avec ombre douce et emprise lumineuse.
    /// Glisser = tourner, molette = zoom, survol = le niveau s'allume (etiquette + fiche du niveau), clic =
    /// ouvrir le niveau ; legende des niveaux cliquable ; boutons de vue (3D, face, dessus, recentrer).
    /// Simulation 4D : niveau pas commence = cache, en chantier = orange. Toute erreur est journalisee et
    /// n'arrete jamais Revit.
    /// </summary>
    public sealed partial class RealBuilding3D : Border
    {
        public static readonly DependencyProperty ModelProperty = DependencyProperty.Register(nameof(Model), typeof(BuildingModel3D), typeof(RealBuilding3D),
            new PropertyMetadata(null, (d, e) => ((RealBuilding3D)d).Rebuild()));
        public static readonly DependencyProperty SelectedLevelProperty = DependencyProperty.Register(nameof(SelectedLevel), typeof(string), typeof(RealBuilding3D),
            new FrameworkPropertyMetadata(null, FrameworkPropertyMetadataOptions.BindsTwoWayByDefault, (d, e) => ((RealBuilding3D)d).UpdateMaterials()));
        public static readonly DependencyProperty BuildProgressProperty = DependencyProperty.Register(nameof(BuildProgress), typeof(double[]), typeof(RealBuilding3D),
            new PropertyMetadata(null, (d, e) => ((RealBuilding3D)d).UpdateMaterials()));
        public static readonly DependencyProperty LevelCommandProperty = DependencyProperty.Register(nameof(LevelCommand), typeof(ICommand), typeof(RealBuilding3D));

        public BuildingModel3D Model { get => (BuildingModel3D)GetValue(ModelProperty); set => SetValue(ModelProperty, value); }
        public string SelectedLevel { get => (string)GetValue(SelectedLevelProperty); set => SetValue(SelectedLevelProperty, value); }
        public double[] BuildProgress { get => (double[])GetValue(BuildProgressProperty); set => SetValue(BuildProgressProperty, value); }
        public ICommand LevelCommand { get => (ICommand)GetValue(LevelCommandProperty); set => SetValue(LevelCommandProperty, value); }

        private static readonly Color Bottom = Color.FromRgb(0x22, 0xE4, 0xFF), Middle = Color.FromRgb(0x8B, 0x6C, 0xFF), Top = Color.FromRgb(0xFF, 0x8A, 0x00);
        private static readonly Color Other = Color.FromRgb(0x5A, 0x6B, 0x85), Building = Color.FromRgb(0xFF, 0x8A, 0x00);
        private static readonly Color Night = Color.FromRgb(0x10, 0x1A, 0x30), Cyan = Color.FromRgb(0x22, 0xE4, 0xFF);

        private readonly Viewport3D viewport = new Viewport3D { ClipToBounds = true };
        private readonly PerspectiveCamera camera = new PerspectiveCamera { FieldOfView = 35, NearPlaneDistance = 0.1, FarPlaneDistance = 10000 };
        private readonly Model3DGroup scene = new Model3DGroup();
        private readonly Model3DGroup parts = new Model3DGroup();
        private readonly Model3DGroup ground = new Model3DGroup();
        private readonly List<(LevelMesh Mesh, GeometryModel3D Geo)> meshes = new List<(LevelMesh, GeometryModel3D)>();
        private readonly StackPanel legend = new StackPanel { Margin = new Thickness(8, 8, 0, 0), HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Top };
        private readonly Dictionary<string, (Border Chip, TextBlock Text)> chips = new Dictionary<string, (Border, TextBlock)>(StringComparer.Ordinal);
        private readonly Canvas overlay = new Canvas { IsHitTestVisible = false };
        private readonly Border label = new Border
        {
            CornerRadius = new CornerRadius(6), Padding = new Thickness(8, 4, 8, 5), Visibility = Visibility.Collapsed,
            Background = new SolidColorBrush(Color.FromArgb(0xE6, 0x0B, 0x14, 0x28)), BorderThickness = new Thickness(1)
        };
        private readonly TextBlock labelTitle = new TextBlock { Foreground = Brushes.White, FontWeight = FontWeights.SemiBold, FontSize = 12 };
        private readonly TextBlock labelSub = new TextBlock { Foreground = new SolidColorBrush(Color.FromRgb(0xA8, 0xB8, 0xD0)), FontSize = 10 };
        private readonly StackPanel views = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Bottom, Margin = new Thickness(0, 0, 8, 6) };
        private readonly TextBlock hint = new TextBlock
        {
            Text = "Glisser : tourner · molette : zoom · survol : niveau · clic : ouvrir",
            Foreground = new SolidColorBrush(Color.FromArgb(150, 0xC8, 0xD8, 0xF0)), FontSize = 10,
            HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Bottom, Margin = new Thickness(10, 0, 0, 8),
            IsHitTestVisible = false
        };
        private readonly DispatcherTimer spin = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(40) };
        private readonly DispatcherTimer intro = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(16) };
        private const double HomeAzimuth = -50, HomeElevation = 26;
        private double azimuth = HomeAzimuth, elevation = HomeElevation, distance = 50, homeDistance = 50, radius = 10;
        private double introStep;
        private Point3D target;
        private Point downAt, lastAt;
        private bool dragging, moved, inside;
        private string hoverLevel;
        private DateTime lastHit = DateTime.MinValue;
        private bool failed;

        public RealBuilding3D()
        {
            ClipToBounds = true;
            CornerRadius = new CornerRadius(10);
            Cursor = Cursors.Hand;
            ApplyBackdrop();

            viewport.Camera = camera;
            // Eclairage : ambiance froide, lumiere principale chaude, contre-jour bleu, leger rebond du sol.
            scene.Children.Add(new AmbientLight(Color.FromRgb(0x48, 0x50, 0x62)));
            scene.Children.Add(new DirectionalLight(Color.FromRgb(0xFF, 0xF4, 0xE6), new Vector3D(-0.55, -1, -0.45)));
            scene.Children.Add(new DirectionalLight(Color.FromRgb(0x46, 0x62, 0xA8), new Vector3D(0.75, -0.35, 0.8)));
            scene.Children.Add(new DirectionalLight(Color.FromRgb(0x22, 0x2C, 0x40), new Vector3D(0.1, 1, 0.2)));
            scene.Children.Add(parts);
            scene.Children.Add(site);     // 0.142.0 : chantier (terrain, palissade, grue, echafaudages) pendant la simulation
            scene.Children.Add(ground);   // transparent : dessine apres le batiment
            viewport.Children.Add(new ModelVisual3D { Content = scene });

            label.Child = new StackPanel { Children = { labelTitle, labelSub } };
            overlay.Children.Add(label);
            AddViewButton("3D", "Vue 3D", () => Aim(HomeAzimuth, HomeElevation));
            AddViewButton("Face", "Vue de face", () => Aim(-90, 6));
            AddViewButton("Dessus", "Vue de dessus", () => Aim(-90, 85));
            AddViewButton("⟲", "Recentrer", () => { distance = homeDistance; Aim(HomeAzimuth, HomeElevation); });

            var grid = new Grid();
            grid.Children.Add(viewport);
            AddWeatherLayers(grid);       // 0.142.0 : ciel, pluie, poussiere selon la meteo du site
            grid.Children.Add(hint);
            grid.Children.Add(legend);
            grid.Children.Add(views);
            grid.Children.Add(overlay);
            Child = grid;

            spin.Tick += (s, e) =>
            {
                try
                {
                    if (dragging || inside || intro.IsEnabled) return;
                    azimuth += 0.2;
                    PlaceCamera();
                }
                catch (Exception ex) { Fail("rotation", ex); }
            };
            intro.Tick += (s, e) =>
            {
                try
                {
                    introStep = Math.Min(1, introStep + 0.035);
                    double k = 1 - Math.Pow(1 - introStep, 3);   // ralenti a l'arrivee
                    distance = homeDistance * (1.9 - 0.9 * k);
                    azimuth = HomeAzimuth - 70 * (1 - k);
                    PlaceCamera();
                    if (introStep >= 1) intro.Stop();
                }
                catch (Exception ex) { intro.Stop(); Fail("entrée", ex); }
            };
            IsVisibleChanged += (s, e) => { Spin(); UpdateFx(); };
            Unloaded += (s, e) => { fx.Stop(); UiCalm.Changed -= OnCalm; DanCI.BOQ.UI.Themes.ThemeColors.StyleChanged -= OnStyle; spin.Stop(); intro.Stop(); };
            Loaded += (s, e) => { UiCalm.Changed -= OnCalm; UiCalm.Changed += OnCalm; DanCI.BOQ.UI.Themes.ThemeColors.StyleChanged -= OnStyle; DanCI.BOQ.UI.Themes.ThemeColors.StyleChanged += OnStyle; ApplyBackdrop(); Spin(); UpdateFx(); };
        }

        private static bool Smooth => DanciEmblem.AnimationsAllowed && (RenderCapability.Tier >> 16) >= 2;

        /// <summary>Rotation lente seulement avec une carte graphique (pas en rendu logiciel) et si Windows autorise les animations.</summary>
        private void Spin()
        {
            bool on = IsVisible && !failed && meshes.Count > 0 && Smooth && !UiCalm.Active;   // pause pendant le Studio 4D
            if (on) spin.Start(); else spin.Stop();
        }

        private void OnCalm(object sender, EventArgs e)
        {
            try
            {
                if (UiCalm.Active) intro.Stop();
                Spin();
                UpdateFx();
            }
            catch (Exception ex) { Fail("pause", ex); }
        }

        private void Fail(string what, Exception ex)
        {
            if (!failed) DanCI.BOQ.Core.Diagnostics.BoqLog.Error("Bâtiment 3D du tableau de bord (" + what + ") : arrêté, Revit continue.", ex);
            failed = true;
            spin.Stop();
            fx.Stop();
            intro.Stop();
        }

        /// <summary>
        /// Fond de la vue (0.131.0) : « plan bleu » (halo au centre, bords sombres) en style futuriste,
        /// clair (blanc au centre, bleu tres pale aux bords) en style classique.
        /// </summary>
        private void ApplyBackdrop()
        {
            bool light = DanCI.BOQ.UI.Themes.ThemeColors.IsClassic;
            var bg = new RadialGradientBrush { Center = new Point(0.5, 0.42), GradientOrigin = new Point(0.5, 0.42), RadiusX = 0.75, RadiusY = 0.85 };
            if (light)
            {
                bg.GradientStops.Add(new GradientStop(Color.FromRgb(0xFF, 0xFF, 0xFF), 0));
                bg.GradientStops.Add(new GradientStop(Color.FromRgb(0xEA, 0xF2, 0xFB), 0.6));
                bg.GradientStops.Add(new GradientStop(Color.FromRgb(0xD3, 0xE4, 0xF8), 1));
            }
            else
            {
                bg.GradientStops.Add(new GradientStop(Color.FromRgb(0x17, 0x2A, 0x4E), 0));
                bg.GradientStops.Add(new GradientStop(Color.FromRgb(0x0C, 0x16, 0x2C), 0.6));
                bg.GradientStops.Add(new GradientStop(Color.FromRgb(0x06, 0x0B, 0x18), 1));
            }
            bg.Freeze();
            Background = bg;
            hint.Foreground = light ? new SolidColorBrush(Color.FromArgb(200, 0x56, 0x67, 0x7C)) : new SolidColorBrush(Color.FromArgb(150, 0xC8, 0xD8, 0xF0));
        }

        private void OnStyle(object sender, EventArgs e)
        {
            try { ApplyBackdrop(); }
            catch (Exception ex) { Fail("style", ex); }
        }

        private void AddViewButton(string text, string tip, Action act)
        {
            var b = new Button
            {
                Content = text, ToolTip = tip, FontSize = 10, Padding = new Thickness(8, 2, 8, 3), Margin = new Thickness(4, 0, 0, 0), Cursor = Cursors.Hand,
                Foreground = new SolidColorBrush(Color.FromRgb(0xC8, 0xD8, 0xF0)), Background = new SolidColorBrush(Color.FromArgb(0xB0, 0x0B, 0x14, 0x28)),
                BorderBrush = new SolidColorBrush(Color.FromArgb(0x80, 0x22, 0xE4, 0xFF)), BorderThickness = new Thickness(1), Focusable = false
            };
            b.Click += (s, e) =>
            {
                try
                {
                    if (failed || meshes.Count == 0) return;
                    intro.Stop();
                    act();
                }
                catch (Exception ex) { Fail("vue", ex); }
            };
            views.Children.Add(b);
        }

        private void Aim(double az, double el)
        {
            azimuth = az;
            elevation = el;
            PlaceCamera();
        }

        private void Rebuild()
        {
            try
            {
                failed = false;
                intro.Stop();
                parts.Children.Clear();
                ground.Children.Clear();
                meshes.Clear();
                legend.Children.Clear();
                chips.Clear();
                label.Visibility = Visibility.Collapsed;
                BuildingModel3D m = Model;
                if (m == null || m.IsEmpty)
                {
                    Spin();
                    return;
                }
                foreach (LevelMesh lm in m.Levels)
                {
                    if (lm.TriangleCount == 0) continue;
                    var mesh = new MeshGeometry3D();
                    var pts = new Point3DCollection(lm.TriangleCount * 3);
                    var idx = new Int32Collection(lm.TriangleCount * 3);
                    for (int i = 0, k = 0; i + 2 < lm.Positions.Count; i += 3, k++)
                    {
                        // Revit : Z vers le haut ; WPF : Y vers le haut.
                        pts.Add(new Point3D(lm.Positions[i], lm.Positions[i + 2], -lm.Positions[i + 1]));
                        idx.Add(k);
                    }
                    pts.Freeze();
                    idx.Freeze();
                    mesh.Positions = pts;
                    mesh.TriangleIndices = idx;
                    mesh.Freeze();
                    meshes.Add((lm, new GeometryModel3D { Geometry = mesh }));
                }
                BuildGround(m);
                ResetSite();
                BuildLegend();
                radius = Math.Max(1, 0.5 * Math.Sqrt(m.SizeX * m.SizeX + m.SizeY * m.SizeY + m.SizeZ * m.SizeZ));
                target = new Point3D(0, m.SizeZ * 0.42, 0);
                homeDistance = distance = radius / Math.Sin(camera.FieldOfView / 2 * Math.PI / 180) * 1.05;
                camera.FarPlaneDistance = distance * 3 + radius * 8;
                camera.NearPlaneDistance = Math.Max(0.05, radius / 500);
                azimuth = HomeAzimuth;
                elevation = HomeElevation;
                PlaceCamera();
                UpdateMaterials();
                if (Smooth)
                {
                    introStep = 0;
                    intro.Start();
                }
                Spin();
            }
            catch (Exception ex) { Fail("construction", ex); }
        }

        /// <summary>Sol : ombre douce sous le batiment, quadrillage discret, emprise lumineuse cyan.</summary>
        private void BuildGround(BuildingModel3D m)
        {
            double hx = Math.Max(0.5, m.SizeX / 2), hz = Math.Max(0.5, m.SizeY / 2);
            double y = -Math.Max(0.02, m.SizeZ * 0.002);   // juste sous le sol : pas de scintillement avec les dalles

            // Ombre douce (degrade radial du noir vers le transparent).
            var shadowBrush = new RadialGradientBrush();
            shadowBrush.GradientStops.Add(new GradientStop(Color.FromArgb(150, 0, 0, 0), 0));
            shadowBrush.GradientStops.Add(new GradientStop(Color.FromArgb(70, 0, 0, 0), 0.55));
            shadowBrush.GradientStops.Add(new GradientStop(Color.FromArgb(0, 0, 0, 0), 1));
            shadowBrush.Freeze();
            ground.Children.Add(Quad(-hx * 1.6, -hz * 1.6, hx * 1.6, hz * 1.6, y, new DiffuseMaterial(shadowBrush), true));

            // Quadrillage : pas « rond » (1, 2, 5, 10... m), 40 lignes au plus par direction.
            double span = Math.Max(hx, hz) * 2.6;
            double raw = span / 12, pow = Math.Pow(10, Math.Floor(Math.Log10(raw))), f = raw / pow;
            double step = (f < 1.5 ? 1 : f < 3.5 ? 2 : f < 7.5 ? 5 : 10) * pow;
            int n = Math.Min(20, (int)Math.Ceiling(span / 2 / step));
            double ext = n * step, w = Math.Max(0.01, step * 0.03);
            var lineBrush = new SolidColorBrush(Color.FromArgb(46, Cyan.R, Cyan.G, Cyan.B));
            lineBrush.Freeze();
            Material line = Glow(lineBrush);
            for (int i = -n; i <= n; i++)
            {
                double p = i * step;
                ground.Children.Add(Quad(p - w, -ext, p + w, ext, y * 0.9, line, false));
                ground.Children.Add(Quad(-ext, p - w, ext, p + w, y * 0.9, line, false));
            }

            // Emprise du batiment : contour cyan lumineux.
            var edgeBrush = new SolidColorBrush(Color.FromArgb(200, Cyan.R, Cyan.G, Cyan.B));
            edgeBrush.Freeze();
            Material edge = Glow(edgeBrush);
            double e = Math.Max(0.03, Math.Max(hx, hz) * 0.006), gx = hx * 1.04, gz = hz * 1.04;
            ground.Children.Add(Quad(-gx, -gz - e, gx, -gz + e, y * 0.8, edge, false));
            ground.Children.Add(Quad(-gx, gz - e, gx, gz + e, y * 0.8, edge, false));
            ground.Children.Add(Quad(-gx - e, -gz, -gx + e, gz, y * 0.8, edge, false));
            ground.Children.Add(Quad(gx - e, -gz, gx + e, gz, y * 0.8, edge, false));
        }

        private static Material Glow(Brush b)
        {
            var g = new MaterialGroup();
            g.Children.Add(new DiffuseMaterial(Brushes.Black));
            g.Children.Add(new EmissiveMaterial(b));
            g.Freeze();
            return g;
        }

        /// <summary>Rectangle horizontal (x0..x1, z0..z1) a la hauteur y, visible des deux cotes.</summary>
        private static GeometryModel3D Quad(double x0, double z0, double x1, double z1, double y, Material mat, bool textured)
        {
            var mesh = new MeshGeometry3D
            {
                Positions = new Point3DCollection { new Point3D(x0, y, z0), new Point3D(x1, y, z0), new Point3D(x1, y, z1), new Point3D(x0, y, z1) },
                TriangleIndices = new Int32Collection { 0, 2, 1, 0, 3, 2 }
            };
            if (textured) mesh.TextureCoordinates = new PointCollection { new Point(0, 0), new Point(1, 0), new Point(1, 1), new Point(0, 1) };
            mesh.Freeze();
            var geo = new GeometryModel3D(mesh, mat) { BackMaterial = mat };
            geo.Freeze();
            return geo;
        }

        /// <summary>Legende des niveaux (du haut vers le bas, comme le batiment) : survol et clic comme sur la 3D.</summary>
        private void BuildLegend()
        {
            int count = LevelCount();
            foreach (var (lm, _) in meshes.Where(x => x.Mesh.Index >= 0 && x.Mesh.Level != null).OrderByDescending(x => x.Mesh.Index))
            {
                string level = lm.Level;
                Color c = ColorOf(lm.Index, count);
                var text = new TextBlock { Text = level, FontSize = 10.5, Foreground = new SolidColorBrush(Color.FromRgb(0xC8, 0xD8, 0xF0)), VerticalAlignment = VerticalAlignment.Center, MaxWidth = 140, TextTrimming = TextTrimming.CharacterEllipsis };
                var swatch = new Border { Width = 10, Height = 10, CornerRadius = new CornerRadius(3), Background = new SolidColorBrush(c), Margin = new Thickness(0, 0, 6, 0), VerticalAlignment = VerticalAlignment.Center };
                var chip = new Border
                {
                    CornerRadius = new CornerRadius(6), Padding = new Thickness(6, 2, 8, 3), Margin = new Thickness(0, 0, 0, 3), HorizontalAlignment = HorizontalAlignment.Left,
                    Background = new SolidColorBrush(Color.FromArgb(0x99, 0x0B, 0x14, 0x28)), BorderThickness = new Thickness(1), BorderBrush = Brushes.Transparent,
                    Child = new StackPanel { Orientation = Orientation.Horizontal, Children = { swatch, text } }, ToolTip = "Ouvrir le niveau " + level
                };
                chip.MouseEnter += (s, e) => { try { hoverLevel = level; SetCurrentValue(SelectedLevelProperty, level); UpdateMaterials(); } catch (Exception ex) { Fail("légende", ex); } };
                chip.MouseLeave += (s, e) => { try { hoverLevel = null; UpdateMaterials(); } catch (Exception ex) { Fail("légende", ex); } };
                chip.MouseLeftButtonDown += (s, e) =>
                {
                    e.Handled = true;   // pas de rotation depuis la legende
                    try { if (LevelCommand?.CanExecute(level) == true) LevelCommand.Execute(level); }
                    catch (Exception ex) { Fail("légende", ex); }
                };
                chips[level] = (chip, text);
                legend.Children.Add(chip);
            }
        }

        private void PlaceCamera()
        {
            double az = azimuth * Math.PI / 180, el = elevation * Math.PI / 180;
            var dir = new Vector3D(Math.Cos(el) * Math.Cos(az), Math.Sin(el), Math.Cos(el) * Math.Sin(az));
            camera.Position = target + dir * distance;
            camera.LookDirection = -dir;
            camera.UpDirection = new Vector3D(0, 1, 0);
        }

        private int LevelCount() => meshes.Where(x => x.Mesh.Index >= 0).Select(x => x.Mesh.Index).DefaultIfEmpty(0).Max() + 1;

        private static Color ColorOf(int index, int count)
        {
            if (index < 0) return Other;
            double t = count <= 1 ? 0 : (double)index / (count - 1);
            return t < 0.5 ? Mix(Bottom, Middle, t * 2) : Mix(Middle, Top, (t - 0.5) * 2);
        }

        private static Color Mix(Color a, Color b, double t)
        {
            t = Math.Max(0, Math.Min(1, t));
            return Color.FromRgb((byte)(a.R + (b.R - a.R) * t), (byte)(a.G + (b.G - a.G) * t), (byte)(a.B + (b.B - a.B) * t));
        }

        /// <summary>Couleur + reflet discret (aspect « maquette d'architecte ») ; lueur pour le niveau allume.</summary>
        private static Material Paint(Color c, double glow, double shine)
        {
            var g = new MaterialGroup();
            var diffuse = new SolidColorBrush(c);
            diffuse.Freeze();
            g.Children.Add(new DiffuseMaterial(diffuse));
            if (shine > 0)
            {
                var spec = new SolidColorBrush(Color.FromArgb((byte)(255 * Math.Min(1, shine)), 255, 255, 255));
                spec.Freeze();
                g.Children.Add(new SpecularMaterial(spec, 40));
            }
            if (glow > 0)
            {
                var em = new SolidColorBrush(Color.FromArgb((byte)(255 * Math.Min(1, glow)), c.R, c.G, c.B));
                em.Freeze();
                g.Children.Add(new EmissiveMaterial(em));
            }
            g.Freeze();
            return g;
        }

        /// <summary>Couleurs : niveau survole/selectionne allume, autres plus sombres ; simulation 4D appliquee.</summary>
        private void UpdateMaterials()
        {
            try
            {
                if (meshes.Count == 0) return;
                int count = LevelCount();
                string lit = hoverLevel ?? SelectedLevel;
                double[] build = BuildProgress;
                parts.Children.Clear();
                foreach (var (mesh, geo) in meshes)
                {
                    double p = build == null || mesh.Index < 0 || mesh.Index >= build.Length || double.IsNaN(build[mesh.Index]) ? 1 : build[mesh.Index];
                    if (build != null && mesh.Index < 0) p = build.All(x => x >= 1) ? 1 : 0;   // elements sans niveau : avec le batiment complet
                    if (p <= 0) continue;                                                   // pas encore construit : cache
                    Color c = ColorOf(mesh.Index, count);
                    Material mat;
                    if (p < 1) mat = Paint(Building, 0.4, 0.25);                            // en chantier cette semaine
                    else if (mesh.Level != null && mesh.Level == lit) mat = Paint(Mix(c, Colors.White, 0.2), 0.5, 0.45);
                    else mat = Paint(Mix(c, Night, lit == null ? 0.15 : 0.45), 0, 0.18);
                    geo.Material = mat;
                    geo.BackMaterial = mat;
                    parts.Children.Add(geo);
                }
                foreach (KeyValuePair<string, (Border Chip, TextBlock Text)> kv in chips)
                {
                    bool on = kv.Key == lit;
                    kv.Value.Chip.BorderBrush = on ? new SolidColorBrush(Cyan) : Brushes.Transparent;
                    kv.Value.Text.Foreground = on ? Brushes.White : new SolidColorBrush(Color.FromRgb(0xA8, 0xB8, 0xD0));
                    kv.Value.Text.FontWeight = on ? FontWeights.SemiBold : FontWeights.Normal;
                }
                UpdateSite(build);
            }
            catch (Exception ex) { Fail("couleurs", ex); }
        }

        private LevelMesh MeshAt(Point p)
        {
            LevelMesh found = null;
            VisualTreeHelper.HitTest(viewport, null, r =>
            {
                if (r is RayMeshGeometry3DHitTestResult hit)
                {
                    foreach (var (mesh, geo) in meshes)
                    {
                        if (ReferenceEquals(geo, hit.ModelHit))
                        {
                            found = mesh;
                            return HitTestResultBehavior.Stop;
                        }
                    }
                }
                return HitTestResultBehavior.Continue;
            }, new PointHitTestParameters(p));
            return found;
        }

        /// <summary>Etiquette pres du curseur : nom du niveau et nombre d'elements.</summary>
        private void ShowLabel(LevelMesh mesh, Point at)
        {
            if (mesh?.Level == null)
            {
                label.Visibility = Visibility.Collapsed;
                return;
            }
            Color c = ColorOf(mesh.Index, LevelCount());
            labelTitle.Text = mesh.Level;
            labelSub.Text = mesh.ElementCount + " élément(s) de la maquette · clic pour ouvrir";
            label.BorderBrush = new SolidColorBrush(c);
            label.Visibility = Visibility.Visible;
            double x = at.X + 14, y = at.Y - 44;
            if (ActualWidth > 0 && x > ActualWidth - 220) x = at.X - 230;
            Canvas.SetLeft(label, Math.Max(4, x));
            Canvas.SetTop(label, Math.Max(4, y));
        }

        protected override void OnMouseLeftButtonDown(MouseButtonEventArgs e)
        {
            base.OnMouseLeftButtonDown(e);
            downAt = lastAt = e.GetPosition(this);
            dragging = true;
            moved = false;
            intro.Stop();
            CaptureMouse();
        }

        protected override void OnMouseLeftButtonUp(MouseButtonEventArgs e)
        {
            base.OnMouseLeftButtonUp(e);
            try
            {
                bool click = dragging && !moved;
                dragging = false;
                ReleaseMouseCapture();
                if (!click || failed) return;
                string level = MeshAt(e.GetPosition(viewport))?.Level;
                if (level != null && LevelCommand?.CanExecute(level) == true) LevelCommand.Execute(level);
            }
            catch (Exception ex) { Fail("clic", ex); }
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);
            inside = true;
            try
            {
                if (failed || meshes.Count == 0) return;
                Point p = e.GetPosition(this);
                if (dragging)
                {
                    Vector d = p - lastAt;
                    lastAt = p;
                    if ((p - downAt).Length > 4) moved = true;
                    azimuth += d.X * 0.45;
                    elevation = Math.Max(5, Math.Min(85, elevation + d.Y * 0.3));
                    PlaceCamera();
                    label.Visibility = Visibility.Collapsed;
                    return;
                }
                if (legend.IsMouseOver || views.IsMouseOver)
                {
                    label.Visibility = Visibility.Collapsed;
                    return;
                }
                if ((DateTime.Now - lastHit).TotalMilliseconds < 70) return;   // le survol ne recalcule pas a chaque pixel
                lastHit = DateTime.Now;
                LevelMesh mesh = MeshAt(e.GetPosition(viewport));
                ShowLabel(mesh, p);
                string level = mesh?.Level;
                if (level == hoverLevel) return;
                hoverLevel = level;
                if (level != null) SetCurrentValue(SelectedLevelProperty, level);
                UpdateMaterials();
            }
            catch (Exception ex) { Fail("survol", ex); }
        }

        protected override void OnMouseLeave(MouseEventArgs e)
        {
            base.OnMouseLeave(e);
            inside = false;
            label.Visibility = Visibility.Collapsed;
            if (hoverLevel == null) return;
            hoverLevel = null;
            UpdateMaterials();
        }

        protected override void OnMouseWheel(MouseWheelEventArgs e)
        {
            base.OnMouseWheel(e);
            try
            {
                if (meshes.Count == 0) return;
                intro.Stop();
                distance = Math.Max(radius * 1.2, Math.Min(radius * 10, distance * (1 - e.Delta / 1200.0)));
                PlaceCamera();
                e.Handled = true;
            }
            catch (Exception ex) { Fail("zoom", ex); }
        }
    }
}

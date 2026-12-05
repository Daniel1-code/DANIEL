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
    /// Le VRAI batiment dans le tableau de bord (0.124.0) : les formes 3D lues dans la maquette Revit,
    /// colorees par niveau. Glisser = tourner, molette = zoom, survol = le niveau s'allume (et la fiche du
    /// niveau suit), clic = ouvrir le niveau. Simulation 4D : niveau pas commence = cache, en chantier = orange.
    /// Toute erreur est journalisee et n'arrete jamais Revit.
    /// </summary>
    public sealed class RealBuilding3D : Border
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

        private readonly Viewport3D viewport = new Viewport3D { ClipToBounds = true };
        private readonly PerspectiveCamera camera = new PerspectiveCamera { FieldOfView = 35, NearPlaneDistance = 0.1, FarPlaneDistance = 10000 };
        private readonly Model3DGroup scene = new Model3DGroup();
        private readonly Model3DGroup parts = new Model3DGroup();
        private readonly List<(LevelMesh Mesh, GeometryModel3D Geo)> meshes = new List<(LevelMesh, GeometryModel3D)>();
        private readonly TextBlock hint = new TextBlock
        {
            Text = "Glisser : tourner · molette : zoom · survol : niveau · clic : ouvrir le niveau",
            Foreground = new SolidColorBrush(Color.FromArgb(170, 0xC8, 0xD8, 0xF0)), FontSize = 10,
            HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Bottom, Margin = new Thickness(6, 0, 0, 4),
            IsHitTestVisible = false
        };
        private readonly DispatcherTimer spin = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(40) };
        private double azimuth = -50, elevation = 26, distance = 50, radius = 10;
        private Point3D target;
        private Point downAt, lastAt;
        private bool dragging, moved, inside;
        private string hoverLevel;
        private DateTime lastHit = DateTime.MinValue;
        private bool failed;

        public RealBuilding3D()
        {
            ClipToBounds = true;
            Background = Brushes.Transparent;
            Cursor = Cursors.Hand;
            viewport.Camera = camera;
            scene.Children.Add(new AmbientLight(Color.FromRgb(0x70, 0x78, 0x88)));
            scene.Children.Add(new DirectionalLight(Colors.White, new Vector3D(-0.6, -1, -0.4)));
            scene.Children.Add(new DirectionalLight(Color.FromRgb(0x50, 0x60, 0x90), new Vector3D(0.7, -0.3, 0.8)));
            scene.Children.Add(parts);
            viewport.Children.Add(new ModelVisual3D { Content = scene });
            var grid = new Grid();
            grid.Children.Add(viewport);
            grid.Children.Add(hint);
            Child = grid;
            spin.Tick += (s, e) =>
            {
                try
                {
                    if (dragging || inside) return;
                    azimuth += 0.25;
                    PlaceCamera();
                }
                catch (Exception ex) { Fail("rotation", ex); }
            };
            IsVisibleChanged += (s, e) => Spin();
            Unloaded += (s, e) => spin.Stop();
            Loaded += (s, e) => Spin();
        }

        /// <summary>Rotation lente seulement avec une carte graphique (pas en rendu logiciel) et si Windows autorise les animations.</summary>
        private void Spin()
        {
            bool on = IsVisible && !failed && meshes.Count > 0 && DanciEmblem.AnimationsAllowed && (RenderCapability.Tier >> 16) >= 2;
            if (on) spin.Start(); else spin.Stop();
        }

        private void Fail(string what, Exception ex)
        {
            if (!failed) DanCI.BOQ.Core.Diagnostics.BoqLog.Error("Bâtiment 3D du tableau de bord (" + what + ") : arrêté, Revit continue.", ex);
            failed = true;
            spin.Stop();
        }

        private void Rebuild()
        {
            try
            {
                failed = false;
                parts.Children.Clear();
                meshes.Clear();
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
                    var geo = new GeometryModel3D { Geometry = mesh };
                    meshes.Add((lm, geo));
                }
                radius = Math.Max(1, 0.5 * Math.Sqrt(m.SizeX * m.SizeX + m.SizeY * m.SizeY + m.SizeZ * m.SizeZ));
                target = new Point3D(0, m.SizeZ * 0.45, 0);
                distance = radius / Math.Sin(camera.FieldOfView / 2 * Math.PI / 180) * 1.05;
                camera.FarPlaneDistance = distance + radius * 6;
                camera.NearPlaneDistance = Math.Max(0.05, radius / 500);
                PlaceCamera();
                UpdateMaterials();
                Spin();
            }
            catch (Exception ex) { Fail("construction", ex); }
        }

        private void PlaceCamera()
        {
            double az = azimuth * Math.PI / 180, el = elevation * Math.PI / 180;
            var dir = new Vector3D(Math.Cos(el) * Math.Cos(az), Math.Sin(el), Math.Cos(el) * Math.Sin(az));
            camera.Position = target + dir * distance;
            camera.LookDirection = -dir;
            camera.UpDirection = new Vector3D(0, 1, 0);
        }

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

        private static Material Paint(Color c, double glow)
        {
            var g = new MaterialGroup();
            var diffuse = new SolidColorBrush(c);
            diffuse.Freeze();
            g.Children.Add(new DiffuseMaterial(diffuse));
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
                int count = meshes.Where(x => x.Mesh.Index >= 0).Select(x => x.Mesh.Index).DefaultIfEmpty(0).Max() + 1;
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
                    if (p < 1) mat = Paint(Building, 0.35);                                 // en chantier cette semaine
                    else if (mesh.Level != null && mesh.Level == lit) mat = Paint(Mix(c, Colors.White, 0.25), 0.45);
                    else mat = Paint(Mix(c, Color.FromRgb(0x10, 0x1A, 0x30), lit == null ? 0.2 : 0.5), 0);
                    geo.Material = mat;
                    geo.BackMaterial = mat;
                    parts.Children.Add(geo);
                }
            }
            catch (Exception ex) { Fail("couleurs", ex); }
        }

        private string LevelAt(Point p)
        {
            string found = null;
            VisualTreeHelper.HitTest(viewport, null, r =>
            {
                if (r is RayMeshGeometry3DHitTestResult hit)
                {
                    foreach (var (mesh, geo) in meshes)
                    {
                        if (ReferenceEquals(geo, hit.ModelHit))
                        {
                            found = mesh.Level;
                            return HitTestResultBehavior.Stop;
                        }
                    }
                }
                return HitTestResultBehavior.Continue;
            }, new PointHitTestParameters(p));
            return found;
        }

        protected override void OnMouseLeftButtonDown(MouseButtonEventArgs e)
        {
            base.OnMouseLeftButtonDown(e);
            downAt = lastAt = e.GetPosition(this);
            dragging = true;
            moved = false;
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
                string level = LevelAt(e.GetPosition(viewport));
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
                    return;
                }
                if ((DateTime.Now - lastHit).TotalMilliseconds < 90) return;   // le survol ne recalcule pas a chaque pixel
                lastHit = DateTime.Now;
                string level = LevelAt(e.GetPosition(viewport));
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
                distance = Math.Max(radius * 1.2, Math.Min(radius * 10, distance * (1 - e.Delta / 1200.0)));
                PlaceCamera();
                e.Handled = true;
            }
            catch (Exception ex) { Fail("zoom", ex); }
        }
    }
}

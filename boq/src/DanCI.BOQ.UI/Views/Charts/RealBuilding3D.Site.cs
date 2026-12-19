using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Media3D;
using System.Windows.Shapes;
using System.Windows.Threading;
using DanCI.BOQ.Core.Planning;

namespace DanCI.BOQ.UI.Views.Charts
{
    /// <summary>
    /// 0.142.0 — Environnement de la simulation du tableau de bord et meteo du site.
    /// Pendant la simulation semaine par semaine : terrain de chantier, palissade, bungalows, grue dont la fleche pivote
    /// (montee au debut du gros oeuvre, demontee a la fin) et echafaudages qui montent avec le batiment, par levees de 2 m.
    /// Meteo : ciel, pluie, orage, poussiere ou soleil selon la meteo NOTEE dans le journal de chantier (ou la meteo en
    /// direct demandee par l'utilisateur) ; meteo non saisie = aucun effet. Dessin seulement : rien n'est modifie.
    /// La partie fixe n'est reconstruite que quand elle change ; la grue tourne par une simple rotation (aucun recalcul).
    /// </summary>
    public sealed partial class RealBuilding3D
    {
        public static readonly DependencyProperty WeatherProperty = DependencyProperty.Register(nameof(Weather), typeof(WeatherKind), typeof(RealBuilding3D),
            new PropertyMetadata(WeatherKind.Unknown, (d, e) => ((RealBuilding3D)d).ApplyWeather()));

        /// <summary>Meteo a montrer (Unknown = aucun effet).</summary>
        public WeatherKind Weather { get => (WeatherKind)GetValue(WeatherProperty); set => SetValue(WeatherProperty, value); }

        private const double Ft = 3.28084;   // le Core construit le chantier en pieds (comme Revit) ; le tableau de bord est en metres
        private readonly Model3DGroup site = new Model3DGroup();
        private readonly Model3DGroup siteFixed = new Model3DGroup();
        private readonly Model3DGroup crane = new Model3DGroup();
        private readonly AxisAngleRotation3D craneTurn = new AxisAngleRotation3D(new Vector3D(0, 1, 0), 0);
        private string siteKey, craneKey;
        private bool siteShown, craneShown;
        private readonly DispatcherTimer fx = new DispatcherTimer(DispatcherPriority.Background) { Interval = TimeSpan.FromMilliseconds(40) };

        private readonly Border skyTint = new Border { IsHitTestVisible = false, Opacity = 0 };
        private readonly Border sunGlow = new Border { IsHitTestVisible = false, Opacity = 0 };
        private readonly Canvas rain = new Canvas { IsHitTestVisible = false, ClipToBounds = true };
        private readonly List<(Line Drop, double Speed)> drops = new List<(Line, double)>();
        private readonly Random random = new Random(7);
        private AmbientLight ambient;
        private DirectionalLight keyLight;
        private Color ambientBase, keyBase;
        private int flash;

        private void AddWeatherLayers(Grid grid)
        {
            site.Children.Add(siteFixed);
            crane.Transform = new RotateTransform3D(craneTurn);
            site.Children.Add(crane);
            grid.Children.Add(skyTint);
            grid.Children.Add(sunGlow);
            grid.Children.Add(rain);
            var glow = new RadialGradientBrush { Center = new Point(0.88, 0.08), GradientOrigin = new Point(0.88, 0.08), RadiusX = 0.55, RadiusY = 0.6 };
            glow.GradientStops.Add(new GradientStop(Color.FromArgb(150, 0xFF, 0xE2, 0x8A), 0));
            glow.GradientStops.Add(new GradientStop(Color.FromArgb(40, 0xFF, 0xC8, 0x60), 0.45));
            glow.GradientStops.Add(new GradientStop(Color.FromArgb(0, 0xFF, 0xC8, 0x60), 1));
            glow.Freeze();
            sunGlow.Background = glow;
            ambient = scene.Children.OfType<AmbientLight>().FirstOrDefault();
            keyLight = scene.Children.OfType<DirectionalLight>().FirstOrDefault();
            if (ambient != null) ambientBase = ambient.Color;
            if (keyLight != null) keyBase = keyLight.Color;
            fx.Tick += (s, e) => AnimateFx();
        }

        // ------------------------------------------------------------------ chantier
        private void ResetSite()
        {
            siteFixed.Children.Clear();
            crane.Children.Clear();
            siteKey = craneKey = null;
            siteShown = craneShown = false;
            ShowGrid(true);
        }

        /// <summary>Le quadrillage « plan bleu » laisse la place au terrain de chantier pendant la simulation.</summary>
        private void ShowGrid(bool on)
        {
            bool has = scene.Children.Contains(ground);
            if (on && !has) scene.Children.Add(ground);
            if (!on && has) scene.Children.Remove(ground);
        }

        private void UpdateSite(double[] build)
        {
            var m = Model;
            if (m == null || m.IsEmpty || build == null || build.Length == 0)
            {
                if (siteShown || craneShown) ResetSite();
                UpdateFx();
                return;
            }
            var known = build.Where(x => !double.IsNaN(x)).ToList();
            double structure = known.Count == 0 ? 0 : Math.Max(0, Math.Min(1, known.Average()));
            bool started = known.Any(x => x > 0);
            var state = new SiteState
            {
                Structure = structure,
                Crane = started && structure < 0.999,
                Scaffold = structure > 0.02 && structure < 0.999
            };
            double hx = Math.Max(0.5, m.SizeX / 2), hy = Math.Max(0.5, m.SizeY / 2), hz = Math.Max(3, m.SizeZ);
            var min = new V3(-hx * Ft, -hy * Ft, 0);
            var max = new V3(hx * Ft, hy * Ft, hz * Ft);
            string key = state.Crane + "|" + state.Scaffold + "|" + (state.Scaffold ? SiteEnvironment.ScaffoldTop(0, Math.Max(3 * Ft, max.Z), structure).ToString("0.##") : "-");
            if (key != siteKey)
            {
                siteFixed.Children.Clear();
                foreach (var part in SiteEnvironment.Build(min, max, state, null, SitePart.Static)) siteFixed.Children.Add(ToWpf(part.Mesh, part.Color));
                siteKey = key;
            }
            string ck = state.Crane ? Math.Round(structure, 2).ToString("0.00") : "-";
            if (ck != craneKey)
            {
                crane.Children.Clear();
                if (state.Crane)
                {
                    state.SlewDeg = 0;   // fleche construite a 0 deg, puis tournee par la rotation (aucun recalcul a chaque image)
                    foreach (var part in SiteEnvironment.Build(min, max, state, null, SitePart.Moving)) crane.Children.Add(ToWpf(part.Mesh, part.Color));
                    var axis = SiteEnvironment.CraneAxis(min, max);
                    ((RotateTransform3D)crane.Transform).CenterX = axis.X / Ft;
                    ((RotateTransform3D)crane.Transform).CenterZ = -axis.Y / Ft;
                }
                craneKey = ck;
            }
            siteShown = true;
            craneShown = state.Crane;
            ShowGrid(false);
            UpdateFx();
        }

        /// <summary>Maillage du Core (pieds, Z en haut) vers WPF (metres, Y en haut), visible des deux cotes.</summary>
        private static GeometryModel3D ToWpf(TriMesh mesh, string hex)
        {
            var pts = new Point3DCollection(mesh.Points.Count);
            var idx = new Int32Collection(mesh.Points.Count);
            for (int i = 0; i < mesh.Points.Count; i++)
            {
                V3 p = mesh.Points[i];
                pts.Add(new Point3D(p.X / Ft, p.Z / Ft, -p.Y / Ft));
                idx.Add(i);
            }
            pts.Freeze();
            idx.Freeze();
            var g = new MeshGeometry3D { Positions = pts, TriangleIndices = idx };
            g.Freeze();
            Color c;
            try { c = (Color)ColorConverter.ConvertFromString(hex); } catch (FormatException) { c = Colors.Gray; }
            var mat = new DiffuseMaterial(new SolidColorBrush(c));
            mat.Freeze();
            var geo = new GeometryModel3D(g, mat) { BackMaterial = mat };
            geo.Freeze();
            return geo;
        }

        // ------------------------------------------------------------------ meteo
        private static bool IsRainy(WeatherKind k) => k == WeatherKind.Rain || k == WeatherKind.HeavyRain || k == WeatherKind.Storm;

        private void ApplyWeather()
        {
            try
            {
                WeatherKind k = Weather;
                Color tint;
                double opacity;
                switch (k)
                {
                    case WeatherKind.Cloud: tint = Color.FromRgb(0x8A, 0x96, 0xA8); opacity = 0.22; break;
                    case WeatherKind.Rain: tint = Color.FromRgb(0x50, 0x60, 0x78); opacity = 0.30; break;
                    case WeatherKind.HeavyRain: tint = Color.FromRgb(0x3A, 0x46, 0x5A); opacity = 0.40; break;
                    case WeatherKind.Storm: tint = Color.FromRgb(0x22, 0x28, 0x38); opacity = 0.48; break;
                    case WeatherKind.Dust: tint = Color.FromRgb(0xC8, 0x9A, 0x5A); opacity = 0.34; break;
                    case WeatherKind.Wind: tint = Color.FromRgb(0xA8, 0xB8, 0xC8); opacity = 0.14; break;
                    case WeatherKind.Fog: tint = Color.FromRgb(0xE8, 0xEC, 0xF0); opacity = 0.42; break;
                    case WeatherKind.Heat: tint = Color.FromRgb(0xFF, 0xA0, 0x50); opacity = 0.16; break;
                    default: tint = Colors.Transparent; opacity = 0; break;
                }
                var b = new LinearGradientBrush(Color.FromArgb(255, tint.R, tint.G, tint.B), Color.FromArgb(90, tint.R, tint.G, tint.B), 90);
                b.Freeze();
                skyTint.Background = b;
                skyTint.Opacity = opacity;
                sunGlow.Opacity = k == WeatherKind.Sun ? 0.9 : k == WeatherKind.Heat ? 1.0 : 0;
                // Lumiere : plus terne sous la pluie, plus chaude au soleil.
                double dim = k == WeatherKind.Storm ? 0.45 : k == WeatherKind.HeavyRain ? 0.55 : k == WeatherKind.Rain || k == WeatherKind.Fog ? 0.7 : k == WeatherKind.Cloud || k == WeatherKind.Dust ? 0.82 : 1;
                if (keyLight != null) keyLight.Color = k == WeatherKind.Sun || k == WeatherKind.Heat ? Mix(keyBase, Color.FromRgb(0xFF, 0xE0, 0xA8), 0.35) : Scale(keyBase, dim);
                if (ambient != null) ambient.Color = Scale(ambientBase, 0.85 + 0.15 * dim);
                BuildDrops(k);
                UpdateFx();
            }
            catch (Exception ex) { Fail("météo", ex); }
        }

        private static Color Scale(Color c, double k) => Color.FromRgb((byte)(c.R * k), (byte)(c.G * k), (byte)(c.B * k));

        /// <summary>Gouttes (pluie, orage) ou trainees (vent, poussiere) ; aucune pour un temps calme ou non saisi.</summary>
        private void BuildDrops(WeatherKind k)
        {
            rain.Children.Clear();
            drops.Clear();
            int n = k == WeatherKind.HeavyRain || k == WeatherKind.Storm ? 140 : k == WeatherKind.Rain ? 70 : k == WeatherKind.Wind || k == WeatherKind.Dust ? 36 : 0;
            if (n == 0) return;
            bool streak = k == WeatherKind.Wind || k == WeatherKind.Dust;
            Color c = k == WeatherKind.Dust ? Color.FromArgb(110, 0xE0, 0xB8, 0x80) : streak ? Color.FromArgb(90, 0xF0, 0xF4, 0xF8) : Color.FromArgb(120, 0xC8, 0xDC, 0xF0);
            var brush = new SolidColorBrush(c);
            brush.Freeze();
            for (int i = 0; i < n; i++)
            {
                double len = streak ? 18 + random.NextDouble() * 26 : 8 + random.NextDouble() * 10;
                var line = new Line
                {
                    X1 = 0, Y1 = 0,
                    X2 = streak ? len : -len * 0.25, Y2 = streak ? len * 0.08 : len,
                    Stroke = brush, StrokeThickness = streak ? 1 : 1.1
                };
                Canvas.SetLeft(line, random.NextDouble() * Math.Max(200, ActualWidth));
                Canvas.SetTop(line, random.NextDouble() * Math.Max(200, ActualHeight));
                rain.Children.Add(line);
                drops.Add((line, (streak ? 6 : 9) + random.NextDouble() * (streak ? 6 : 8)));
            }
        }

        /// <summary>Animation (pluie, grue) seulement si elle se voit, avec une carte graphique, hors Studio 4D.</summary>
        private void UpdateFx()
        {
            bool on = IsVisible && !failed && Smooth && !UiCalm.Active && (drops.Count > 0 || craneShown || Weather == WeatherKind.Storm);
            rain.Visibility = drops.Count > 0 && Smooth ? Visibility.Visible : Visibility.Collapsed;
            if (on) { if (!fx.IsEnabled) fx.Start(); }
            else fx.Stop();
        }

        private void AnimateFx()
        {
            try
            {
                if (craneShown) craneTurn.Angle = (craneTurn.Angle + 0.5) % 360;
                double w = Math.Max(200, ActualWidth), h = Math.Max(200, ActualHeight);
                bool streak = Weather == WeatherKind.Wind || Weather == WeatherKind.Dust;
                foreach (var (drop, speed) in drops)
                {
                    double x = Canvas.GetLeft(drop), y = Canvas.GetTop(drop);
                    if (streak) { x += speed; y += speed * 0.08; }
                    else { x -= speed * 0.25; y += speed; }
                    if (y > h) { y = -20; x = random.NextDouble() * w; }
                    if (x > w + 40) { x = -40; y = random.NextDouble() * h; }
                    if (x < -40) x = w;
                    Canvas.SetLeft(drop, x);
                    Canvas.SetTop(drop, y);
                }
                if (Weather == WeatherKind.Storm)
                {
                    // Eclair de temps en temps (environ toutes les 6 s).
                    if (flash > 0) flash--;
                    else if (random.NextDouble() < 0.007) flash = 4;
                    skyTint.Opacity = flash == 4 || flash == 2 ? 0.08 : 0.48;
                }
            }
            catch (Exception ex) { Fail("animation météo", ex); }
        }
    }
}

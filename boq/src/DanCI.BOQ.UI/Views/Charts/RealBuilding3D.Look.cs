using System;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Effects;
using System.Windows.Media.Media3D;
using System.Windows.Threading;

namespace DanCI.BOQ.UI.Views.Charts
{
    /// <summary>
    /// 0.145.0 — Finition de la vue 3D du tableau de bord (dessin seulement, aucune donnee modifiee) :
    /// socle lumineux sous le batiment (anneau gradue, halo), vignettage doux autour de la vue, deplacements de camera
    /// glisses (3D, face, dessus, recentrer), barre de vues en « pilule » avec la vue active allumee, bouton pour
    /// arreter / relancer la rotation automatique, etiquette de survol en carte avec ombre.
    /// </summary>
    public sealed partial class RealBuilding3D
    {
        private readonly DispatcherTimer glide = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(16) };
        private readonly Border vignette = new Border { IsHitTestVisible = false };
        private readonly Border viewBar = new Border
        {
            CornerRadius = new CornerRadius(13), Padding = new Thickness(3), BorderThickness = new Thickness(1),
            HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Bottom, Margin = new Thickness(0, 0, 10, 8)
        };
        private readonly List<(string Key, Border Item, TextBlock Text)> viewItems = new List<(string, Border, TextBlock)>();
        private double fromAz, fromEl, fromDist, toAz, toEl, toDist, glideT;
        private string activeView = "3D";
        private bool userPaused;

        /// <summary>Habillage : a appeler une fois dans le constructeur (apres la creation de la vue 3D).</summary>
        private void InitLook(Grid grid)
        {
            // Vignettage : les bords de la vue s'assombrissent doucement, le batiment ressort au centre.
            grid.Children.Add(vignette);

            // Barre des vues : pilule vitree, la vue active est pleine.
            viewBar.Background = new SolidColorBrush(Color.FromArgb(0xB8, 0x08, 0x12, 0x26));
            viewBar.BorderBrush = new SolidColorBrush(Color.FromArgb(0x55, 0x22, 0xE4, 0xFF));
            viewBar.Effect = new DropShadowEffect { Color = Colors.Black, BlurRadius = 10, ShadowDepth = 2, Opacity = 0.45 };
            views.HorizontalAlignment = HorizontalAlignment.Left;
            views.VerticalAlignment = VerticalAlignment.Center;
            views.Margin = new Thickness(0);
            viewBar.Child = views;

            AddViewItem("3D", "◆  3D", "Vue 3D", () => Aim(HomeAzimuth, HomeElevation, null));
            AddViewItem("Face", "▭  Face", "Vue de face", () => Aim(-90, 6, null));
            AddViewItem("Dessus", "▦  Dessus", "Vue de dessus", () => Aim(-90, 85, null));
            AddViewItem("Home", "⟲", "Recentrer", () => Aim(HomeAzimuth, HomeElevation, homeDistance));
            AddViewItem("Spin", "⏸", "Arrêter / relancer la rotation automatique", () =>
            {
                userPaused = !userPaused;
                Spin();
            });
            RefreshViewItems();

            glide.Tick += (s, e) =>
            {
                try
                {
                    glideT = Math.Min(1, glideT + 16.0 / 600);
                    double k = glideT < 0.5 ? 4 * glideT * glideT * glideT : 1 - Math.Pow(-2 * glideT + 2, 3) / 2;   // depart et arrivee en douceur
                    azimuth = fromAz + (toAz - fromAz) * k;
                    elevation = fromEl + (toEl - fromEl) * k;
                    distance = fromDist + (toDist - fromDist) * k;
                    PlaceCamera();
                    if (glideT >= 1) glide.Stop();
                }
                catch (Exception ex) { glide.Stop(); Fail("vue", ex); }
            };
        }

        private void AddViewItem(string key, string text, string tip, Action act)
        {
            var t = new TextBlock { Text = text, FontSize = 10.5, FontWeight = FontWeights.SemiBold, VerticalAlignment = VerticalAlignment.Center };
            var item = new Border
            {
                CornerRadius = new CornerRadius(10), Padding = new Thickness(10, 3, 10, 4), Margin = new Thickness(key == "3D" ? 0 : 2, 0, 0, 0),
                Background = Brushes.Transparent, Cursor = Cursors.Hand, ToolTip = tip, Child = t
            };
            item.MouseEnter += (s, e) => { if (!IsActive(key)) item.Background = new SolidColorBrush(Color.FromArgb(0x33, 0x22, 0xE4, 0xFF)); };
            item.MouseLeave += (s, e) => RefreshViewItems();
            item.MouseLeftButtonDown += (s, e) =>
            {
                e.Handled = true;   // pas de rotation depuis la barre
                try
                {
                    if (failed || meshes.Count == 0) return;
                    intro.Stop();
                    if (key != "Spin" && key != "Home") activeView = key;
                    if (key == "Home") activeView = "3D";
                    act();
                    RefreshViewItems();
                }
                catch (Exception ex) { Fail("vue", ex); }
            };
            viewItems.Add((key, item, t));
            views.Children.Add(item);
        }

        private bool IsActive(string key) => key == "Spin" ? !userPaused : key == activeView;

        private void RefreshViewItems()
        {
            var on = new LinearGradientBrush(Color.FromRgb(0x5C, 0xF2, 0xFF), Color.FromRgb(0x00, 0xB8, 0xD4), 90);
            on.Freeze();
            var ink = new SolidColorBrush(Color.FromRgb(0xC8, 0xD8, 0xF0));
            var dark = new SolidColorBrush(Color.FromRgb(0x06, 0x12, 0x1F));
            foreach (var (key, item, text) in viewItems)
            {
                bool active = IsActive(key);
                if (key == "Spin") text.Text = userPaused ? "▶" : "⏸";
                item.Background = active ? (Brush)on : Brushes.Transparent;
                text.Foreground = active ? dark : ink;
            }
        }

        /// <summary>Deplacement de camera glisse (0,6 s) ; sans animations, la vue saute directement.</summary>
        private void Aim(double az, double el, double? dist)
        {
            double d = dist ?? distance;
            if (!Smooth)
            {
                azimuth = az;
                elevation = el;
                distance = d;
                PlaceCamera();
                return;
            }
            fromAz = azimuth;
            fromEl = elevation;
            fromDist = distance;
            double delta = (az - azimuth) % 360;          // le plus court chemin autour du batiment
            if (delta > 180) delta -= 360;
            if (delta < -180) delta += 360;
            toAz = azimuth + delta;
            toEl = el;
            toDist = d;
            glideT = 0;
            glide.Start();
        }

        /// <summary>Vignettage : sombre en style futuriste, bleu tres pale en style classique.</summary>
        private void ApplyVignette(bool light)
        {
            var v = new RadialGradientBrush { Center = new Point(0.5, 0.48), GradientOrigin = new Point(0.5, 0.48), RadiusX = 0.72, RadiusY = 0.78 };
            Color edge = light ? Color.FromRgb(0xC4, 0xD8, 0xF0) : Color.FromRgb(0x02, 0x05, 0x0D);
            v.GradientStops.Add(new GradientStop(Color.FromArgb(0, edge.R, edge.G, edge.B), 0.55));
            v.GradientStops.Add(new GradientStop(Color.FromArgb((byte)(light ? 90 : 150), edge.R, edge.G, edge.B), 1));
            v.Freeze();
            vignette.Background = v;
            vignette.CornerRadius = new CornerRadius(10);
        }

        /// <summary>
        /// Socle lumineux : halo doux au sol, anneau cyan gradue comme une platine, second anneau fin a l'exterieur.
        /// Dimensions tirees de l'emprise du batiment uniquement.
        /// </summary>
        private void BuildPodium(double hx, double hz, double y)
        {
            double r = Math.Sqrt(hx * hx + hz * hz) * 1.1;
            double w = Math.Max(0.02, r * 0.011);

            var halo = new RadialGradientBrush();
            halo.GradientStops.Add(new GradientStop(Color.FromArgb(46, Cyan.R, Cyan.G, Cyan.B), 0));
            halo.GradientStops.Add(new GradientStop(Color.FromArgb(18, Cyan.R, Cyan.G, Cyan.B), 0.7));
            halo.GradientStops.Add(new GradientStop(Color.FromArgb(0, Cyan.R, Cyan.G, Cyan.B), 1));
            halo.Freeze();
            ground.Children.Add(Quad(-r * 1.15, -r * 1.15, r * 1.15, r * 1.15, y * 0.95, Glow(halo), true));

            ground.Children.Add(Ring(r - w, r + w, y * 0.7, 0, 360, Glow(Frozen(Color.FromArgb(190, Cyan.R, Cyan.G, Cyan.B)))));
            ground.Children.Add(Ring(r * 1.07 - w * 0.4, r * 1.07 + w * 0.4, y * 0.7, 0, 360, Glow(Frozen(Color.FromArgb(70, Cyan.R, Cyan.G, Cyan.B)))));
            // Graduations tous les 10 degres, plus longues tous les 90.
            Material tick = Glow(Frozen(Color.FromArgb(150, Cyan.R, Cyan.G, Cyan.B)));
            for (int a = 0; a < 360; a += 10)
            {
                double len = a % 90 == 0 ? r * 0.06 : r * 0.025;
                ground.Children.Add(Ring(r + w, r + w + len, y * 0.7, a - 0.5, a + 0.5, tick));
            }
        }

        private static SolidColorBrush Frozen(Color c)
        {
            var b = new SolidColorBrush(c);
            b.Freeze();
            return b;
        }

        /// <summary>Morceau d'anneau horizontal (rayons r0..r1, angles a0..a1 en degres) a la hauteur y, visible des deux cotes.</summary>
        private static GeometryModel3D Ring(double r0, double r1, double y, double a0, double a1, Material mat)
        {
            int seg = Math.Max(1, (int)Math.Ceiling((a1 - a0) / 3.75));
            var pts = new Point3DCollection((seg + 1) * 2);
            var idx = new Int32Collection(seg * 6);
            for (int i = 0; i <= seg; i++)
            {
                double a = (a0 + (a1 - a0) * i / seg) * Math.PI / 180;
                double c = Math.Cos(a), s = Math.Sin(a);
                pts.Add(new Point3D(r0 * c, y, r0 * s));
                pts.Add(new Point3D(r1 * c, y, r1 * s));
                if (i == seg) continue;
                int k = i * 2;
                idx.Add(k); idx.Add(k + 1); idx.Add(k + 3);
                idx.Add(k); idx.Add(k + 3); idx.Add(k + 2);
            }
            var mesh = new MeshGeometry3D { Positions = pts, TriangleIndices = idx };
            mesh.Freeze();
            var geo = new GeometryModel3D(mesh, mat) { BackMaterial = mat };
            geo.Freeze();
            return geo;
        }
    }
}

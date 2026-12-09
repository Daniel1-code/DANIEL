using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Shapes;

namespace DanCI.BOQ.UI.Views
{
    /// <summary>
    /// 0.192.0 — Fond « salle de controle » du tableau de bord (style futuriste seulement) : grille de points,
    /// sol en perspective qui fuit vers l'horizon en bas, deux halos (cyan en haut a gauche, violet en bas
    /// a droite) et une bande de balayage qui descend lentement (toutes les 14 s). Decor fixe derriere le
    /// contenu, jamais cliquable. Style classique : rien n'est dessine. Si Windows reduit les animations,
    /// la bande ne bouge pas (elle est masquee). Toute erreur de dessin est ignoree.
    /// </summary>
    public sealed class HudBackdrop : Grid
    {
        private readonly Rectangle band;
        private readonly TranslateTransform shift = new TranslateTransform();
        private const double BandHeight = 140;

        private static bool Light => DanCI.BOQ.UI.Themes.ThemeColors.IsClassic;

        public HudBackdrop()
        {
            IsHitTestVisible = false;
            ClipToBounds = true;
            SnapsToDevicePixels = true;
            band = new Rectangle
            {
                Height = BandHeight,
                VerticalAlignment = VerticalAlignment.Top,
                RenderTransform = shift,
                Fill = new LinearGradientBrush
                {
                    StartPoint = new Point(0, 0), EndPoint = new Point(0, 1),
                    GradientStops =
                    {
                        new GradientStop(Color.FromArgb(0, 0x22, 0xE4, 0xFF), 0),
                        new GradientStop(Color.FromArgb(16, 0x22, 0xE4, 0xFF), 0.85),
                        new GradientStop(Color.FromArgb(46, 0x9F, 0xF6, 0xFF), 0.985),
                        new GradientStop(Color.FromArgb(0, 0x22, 0xE4, 0xFF), 1)
                    }
                }
            };
            Children.Add(band);
            Loaded += (s, e) => { Restart(); DanCI.BOQ.UI.Themes.ThemeColors.StyleChanged += OnStyle; };
            Unloaded += (s, e) => { shift.BeginAnimation(TranslateTransform.YProperty, null); DanCI.BOQ.UI.Themes.ThemeColors.StyleChanged -= OnStyle; };
            SizeChanged += (s, e) => { if (Math.Abs(e.PreviousSize.Height - e.NewSize.Height) > 1) Restart(); };
            IsVisibleChanged += (s, e) => Restart();
        }

        private void OnStyle(object sender, EventArgs e)
        {
            try { Restart(); InvalidateVisual(); } catch (Exception) { }
        }

        private void Restart()
        {
            try
            {
                bool on = !Light && IsVisible && DanciEmblem.AnimationsAllowed && ActualHeight > 0;
                band.Visibility = on ? Visibility.Visible : Visibility.Collapsed;
                if (!on)
                {
                    shift.BeginAnimation(TranslateTransform.YProperty, null);
                    return;
                }
                shift.BeginAnimation(TranslateTransform.YProperty, new DoubleAnimation(-BandHeight, ActualHeight, new Duration(TimeSpan.FromSeconds(14)))
                {
                    RepeatBehavior = RepeatBehavior.Forever
                });
            }
            catch (Exception)
            {
                band.Visibility = Visibility.Collapsed;
            }
        }

        private static Brush B(byte a, byte r, byte g, byte b)
        {
            var x = new SolidColorBrush(Color.FromArgb(a, r, g, b));
            x.Freeze();
            return x;
        }

        protected override void OnRender(DrawingContext dc)
        {
            base.OnRender(dc);
            try
            {
                if (Light) return;
                double W = ActualWidth, H = ActualHeight;
                if (W < 10 || H < 10) return;

                // Halos : cyan en haut a gauche, violet en bas a droite.
                var c1 = new RadialGradientBrush(Color.FromArgb(40, 0x22, 0xE4, 0xFF), Color.FromArgb(0, 0x22, 0xE4, 0xFF))
                { Center = new Point(0.1, 0.05), GradientOrigin = new Point(0.1, 0.05), RadiusX = 0.55, RadiusY = 0.45 };
                c1.Freeze();
                dc.DrawRectangle(c1, null, new Rect(0, 0, W, H));
                var c2 = new RadialGradientBrush(Color.FromArgb(34, 0x8B, 0x6C, 0xFF), Color.FromArgb(0, 0x8B, 0x6C, 0xFF))
                { Center = new Point(0.95, 0.95), GradientOrigin = new Point(0.95, 0.95), RadiusX = 0.6, RadiusY = 0.5 };
                c2.Freeze();
                dc.DrawRectangle(c2, null, new Rect(0, 0, W, H));

                // Grille de points, tous les 24 px (un point plus vif tous les 4).
                Brush dot = B(30, 0x9F, 0xD8, 0xFF), dotHi = B(70, 0x22, 0xE4, 0xFF);
                int row = 0;
                for (double y = 12; y < H; y += 24, row++)
                {
                    int col = 0;
                    for (double x = 12; x < W; x += 24, col++)
                    {
                        bool hi = row % 4 == 0 && col % 4 == 0;
                        dc.DrawRectangle(hi ? dotHi : dot, null, new Rect(x - (hi ? 1 : 0.5), y - (hi ? 1 : 0.5), hi ? 2 : 1, hi ? 2 : 1));
                    }
                }

                // Sol en perspective dans le quart bas : lignes qui fuient vers un point au centre de l'horizon.
                double horizon = H * 0.72, vx = W / 2;
                var floorFade = new LinearGradientBrush
                {
                    StartPoint = new Point(0, horizon), EndPoint = new Point(0, H), MappingMode = BrushMappingMode.Absolute,
                    GradientStops = { new GradientStop(Color.FromArgb(0, 0x22, 0xE4, 0xFF), 0), new GradientStop(Color.FromArgb(46, 0x22, 0xE4, 0xFF), 1) }
                };
                floorFade.Freeze();
                var floorPen = new Pen(floorFade, 1);
                floorPen.Freeze();
                for (int i = -14; i <= 14; i++)
                {
                    double bx = vx + i * (W / 10.0);
                    dc.DrawLine(floorPen, new Point(vx + i * 6, horizon), new Point(bx, H));
                }
                for (int k = 1; k <= 9; k++)
                {
                    double t = Math.Pow(k / 9.0, 2.1);
                    double y = horizon + (H - horizon) * t;
                    dc.DrawLine(floorPen, new Point(0, y), new Point(W, y));
                }
                // Ligne d'horizon lumineuse.
                var hz = new LinearGradientBrush
                {
                    StartPoint = new Point(0, 0), EndPoint = new Point(1, 0),
                    GradientStops =
                    {
                        new GradientStop(Color.FromArgb(0, 0x22, 0xE4, 0xFF), 0),
                        new GradientStop(Color.FromArgb(70, 0x22, 0xE4, 0xFF), 0.5),
                        new GradientStop(Color.FromArgb(0, 0x8B, 0x6C, 0xFF), 1)
                    }
                };
                hz.Freeze();
                dc.DrawRectangle(hz, null, new Rect(0, horizon, W, 1));
            }
            catch (Exception)
            {
                // Decor seulement.
            }
        }
    }
}

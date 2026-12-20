using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Shapes;

namespace DanCI.BOQ.UI.Views
{
    /// <summary>
    /// 0.192.0 / 0.193.0 — Fond « salle de controle » du tableau de bord (style futuriste seulement) : sans
    /// quadrillage (0.193.0), deux aurores lumineuses floues qui ondulent lentement, des particules de lumiere
    /// qui montent et scintillent, une ligne d'horizon, deux halos (cyan en haut a gauche, violet en bas
    /// a droite) et une bande de balayage qui descend lentement (toutes les 14 s). Decor fixe derriere le
    /// contenu, jamais cliquable. Style classique : rien n'est dessine. Si Windows reduit les animations,
    /// la bande ne bouge pas (elle est masquee). Toute erreur de dessin est ignoree.
    /// </summary>
    public sealed class HudBackdrop : Grid
    {
        private readonly Rectangle band;
        private readonly TranslateTransform shift = new TranslateTransform();
        private const double BandHeight = 140;
        private readonly Canvas motes = new Canvas { IsHitTestVisible = false };
        private readonly System.Windows.Shapes.Path aurora1, aurora2;
        private readonly TranslateTransform drift1 = new TranslateTransform(), drift2 = new TranslateTransform();
        private const int MoteCount = 42;
        // 0.196.0 : projecteur doux qui suit la souris derriere les panneaux.
        private readonly Ellipse spot;
        private readonly TranslateTransform spotAt = new TranslateTransform();
        private Window host;
        private Point lastSpot = new Point(-1000, -1000);
        private bool spotOn;
        private const double SpotSize = 760;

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
            aurora1 = Aurora("M0,150 C200,60 350,220 520,120 S850,40 1000,130 L1000,190 C820,110 660,250 500,180 S180,140 0,210Z",
                Color.FromArgb(70, 0x22, 0xE4, 0xFF), drift1);
            aurora2 = Aurora("M0,120 C180,200 380,40 560,140 S860,210 1000,100 L1000,160 C840,260 640,90 470,200 S150,230 0,180Z",
                Color.FromArgb(60, 0x8B, 0x6C, 0xFF), drift2);
            Children.Add(aurora1);
            Children.Add(aurora2);
            Children.Add(motes);
            spot = new Ellipse
            {
                Width = SpotSize, Height = SpotSize, HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Top,
                IsHitTestVisible = false, Opacity = 0, RenderTransform = spotAt,
                Fill = new RadialGradientBrush
                {
                    GradientStops =
                    {
                        new GradientStop(Color.FromArgb(46, 0x22, 0xE4, 0xFF), 0),
                        new GradientStop(Color.FromArgb(18, 0x8B, 0x6C, 0xFF), 0.45),
                        new GradientStop(Color.FromArgb(0, 0x8B, 0x6C, 0xFF), 1)
                    }
                }
            };
            Children.Add(spot);
            Children.Add(band);
            Loaded += (s, e) =>
            {
                try
                {
                    host = Window.GetWindow(this);
                    if (host != null) { host.PreviewMouseMove += OnPointer; host.MouseLeave += OnPointerLeave; }
                }
                catch (Exception) { }
            };
            Unloaded += (s, e) =>
            {
                if (host != null) { host.PreviewMouseMove -= OnPointer; host.MouseLeave -= OnPointerLeave; }
                host = null;
            };
            Loaded += (s, e) => { Restart(); DanCI.BOQ.UI.Themes.ThemeColors.StyleChanged += OnStyle; };
            Unloaded += (s, e) =>
            {
                shift.BeginAnimation(TranslateTransform.YProperty, null);
                drift1.BeginAnimation(TranslateTransform.XProperty, null);
                drift2.BeginAnimation(TranslateTransform.XProperty, null);
                motes.Children.Clear();
                DanCI.BOQ.UI.Themes.ThemeColors.StyleChanged -= OnStyle; };
            SizeChanged += (s, e) => { if (Math.Abs(e.PreviousSize.Height - e.NewSize.Height) > 1 || Math.Abs(e.PreviousSize.Width - e.NewSize.Width) > 40) Restart(); };
            IsVisibleChanged += (s, e) => Restart();
        }

        private static System.Windows.Shapes.Path Aurora(string data, Color c, TranslateTransform t)
        {
            var b = new SolidColorBrush(c);
            b.Freeze();
            return new System.Windows.Shapes.Path
            {
                Data = Geometry.Parse(data),
                Fill = b,
                Stretch = Stretch.Fill,
                Height = 240,
                VerticalAlignment = VerticalAlignment.Top,
                IsHitTestVisible = false,
                RenderTransform = t,
                Effect = new System.Windows.Media.Effects.BlurEffect { Radius = 46, RenderingBias = System.Windows.Media.Effects.RenderingBias.Performance }
            };
        }

        /// <summary>Particules de lumiere : positions fixes (tirage repetable), chacune monte de ~90 px en
        /// s'allumant puis s'eteignant, a son propre rythme.</summary>
        private void BuildMotes(bool animate)
        {
            motes.Children.Clear();
            double W = ActualWidth, H = ActualHeight;
            if (W < 10 || H < 10) return;
            var rnd = new Random(7);
            for (int i = 0; i < MoteCount; i++)
            {
                double d = new[] { 1.6, 2.0, 2.4, 3.0 }[rnd.Next(4)];
                double peak = 0.35 + rnd.NextDouble() * 0.55;
                var dot = new Ellipse
                {
                    Width = d, Height = d,
                    Fill = new SolidColorBrush(rnd.Next(5) == 0 ? Color.FromRgb(0xC9, 0xB8, 0xFF) : Color.FromRgb(0xBD, 0xF6, 0xFF)),
                    Effect = d >= 2.4 ? new System.Windows.Media.Effects.DropShadowEffect { Color = Color.FromRgb(0x22, 0xE4, 0xFF), BlurRadius = 8, ShadowDepth = 0, Opacity = 0.9 } : null,
                    Opacity = animate ? 0 : peak * 0.6
                };
                var tt = new TranslateTransform();
                dot.RenderTransform = tt;
                Canvas.SetLeft(dot, rnd.NextDouble() * W);
                Canvas.SetTop(dot, 40 + rnd.NextDouble() * (H - 40));
                motes.Children.Add(dot);
                if (!animate) continue;
                double secs = 7 + rnd.NextDouble() * 9;
                var begin = TimeSpan.FromSeconds(rnd.NextDouble() * secs);
                tt.BeginAnimation(TranslateTransform.YProperty, new DoubleAnimation(0, -60 - rnd.NextDouble() * 60, new Duration(TimeSpan.FromSeconds(secs)))
                { RepeatBehavior = RepeatBehavior.Forever, BeginTime = begin });
                var fade = new DoubleAnimationUsingKeyFrames { RepeatBehavior = RepeatBehavior.Forever, BeginTime = begin, Duration = new Duration(TimeSpan.FromSeconds(secs)) };
                fade.KeyFrames.Add(new LinearDoubleKeyFrame(0, KeyTime.FromPercent(0)));
                fade.KeyFrames.Add(new LinearDoubleKeyFrame(peak, KeyTime.FromPercent(0.3)));
                fade.KeyFrames.Add(new LinearDoubleKeyFrame(peak * 0.4, KeyTime.FromPercent(0.55)));
                fade.KeyFrames.Add(new LinearDoubleKeyFrame(peak, KeyTime.FromPercent(0.75)));
                fade.KeyFrames.Add(new LinearDoubleKeyFrame(0, KeyTime.FromPercent(1)));
                dot.BeginAnimation(OpacityProperty, fade);
            }
        }

        private void OnPointer(object sender, System.Windows.Input.MouseEventArgs e)
        {
            try
            {
                if (Light || !IsVisible || !DanciEmblem.AnimationsAllowed) return;
                Point p = e.GetPosition(this);
                bool inside = p.X >= 0 && p.Y >= 0 && p.X <= ActualWidth && p.Y <= ActualHeight;
                if (!inside) { OnPointerLeave(sender, e); return; }
                if (spotOn && (p - lastSpot).Length < 6) return;
                bool first = !spotOn && spot.Opacity < 0.01;
                lastSpot = p;
                double x = p.X - SpotSize / 2, y = p.Y - SpotSize / 2;
                if (first)
                {
                    spotAt.BeginAnimation(TranslateTransform.XProperty, null);
                    spotAt.BeginAnimation(TranslateTransform.YProperty, null);
                    spotAt.X = x;
                    spotAt.Y = y;
                }
                else
                {
                    var ease = new CubicEase { EasingMode = EasingMode.EaseOut };
                    spotAt.BeginAnimation(TranslateTransform.XProperty, new DoubleAnimation(x, new Duration(TimeSpan.FromSeconds(0.45))) { EasingFunction = ease });
                    spotAt.BeginAnimation(TranslateTransform.YProperty, new DoubleAnimation(y, new Duration(TimeSpan.FromSeconds(0.45))) { EasingFunction = ease });
                }
                if (!spotOn)
                {
                    spotOn = true;
                    spot.BeginAnimation(OpacityProperty, new DoubleAnimation(1, new Duration(TimeSpan.FromSeconds(0.4))));
                }
            }
            catch (Exception) { }
        }

        private void OnPointerLeave(object sender, System.Windows.Input.MouseEventArgs e)
        {
            try
            {
                if (!spotOn) return;
                spotOn = false;
                spot.BeginAnimation(OpacityProperty, new DoubleAnimation(0, new Duration(TimeSpan.FromSeconds(0.6))));
            }
            catch (Exception) { }
        }

        private void OnStyle(object sender, EventArgs e)
        {
            try { Restart(); InvalidateVisual(); } catch (Exception) { }
        }

        private void Restart()
        {
            try
            {
                bool dark = !Light && ActualHeight > 0;
                bool on = dark && IsVisible && DanciEmblem.AnimationsAllowed;
                Visibility show = dark ? Visibility.Visible : Visibility.Collapsed;
                aurora1.Visibility = aurora2.Visibility = motes.Visibility = spot.Visibility = show;
                aurora1.Margin = new Thickness(-ActualWidth * 0.1, ActualHeight * 0.08, -ActualWidth * 0.1, 0);
                aurora2.Margin = new Thickness(-ActualWidth * 0.1, ActualHeight * 0.58, -ActualWidth * 0.1, 0);
                BuildMotes(on);
                foreach (TranslateTransform d in new[] { drift1, drift2 }) d.BeginAnimation(TranslateTransform.XProperty, null);
                if (on)
                {
                    drift1.BeginAnimation(TranslateTransform.XProperty, new DoubleAnimation(-50, 50, new Duration(TimeSpan.FromSeconds(19)))
                    { AutoReverse = true, RepeatBehavior = RepeatBehavior.Forever, EasingFunction = new SineEase { EasingMode = EasingMode.EaseInOut } });
                    drift2.BeginAnimation(TranslateTransform.XProperty, new DoubleAnimation(40, -40, new Duration(TimeSpan.FromSeconds(23)))
                    { AutoReverse = true, RepeatBehavior = RepeatBehavior.Forever, EasingFunction = new SineEase { EasingMode = EasingMode.EaseInOut } });
                }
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

                double horizon = H * 0.72;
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

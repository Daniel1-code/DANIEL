using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Animation;

namespace DanCI.BOQ.UI.Views
{
    /// <summary>
    /// 0.202.0 — Titre « holographique » (style futuriste seulement) : le texte prend un degrade blanc-cyan-violet
    /// et un reflet lumineux le traverse lentement (toutes les 7 s). Style classique ou mode calme : le texte
    /// garde sa couleur normale. Affichage seulement ; toute erreur laisse le texte tel quel.
    /// Utilisation : &lt;TextBlock v:Holo.Shimmer="True" .../&gt;
    /// </summary>
    public static class Holo
    {
        public static readonly DependencyProperty ShimmerProperty = DependencyProperty.RegisterAttached(
            "Shimmer", typeof(bool), typeof(Holo), new PropertyMetadata(false, OnShimmer));

        public static bool GetShimmer(DependencyObject d) => (bool)d.GetValue(ShimmerProperty);
        public static void SetShimmer(DependencyObject d, bool v) => d.SetValue(ShimmerProperty, v);

        private static void OnShimmer(DependencyObject d, DependencyPropertyChangedEventArgs e)
        {
            if (!(d is TextBlock t) || !(e.NewValue is bool on) || !on) return;
            EventHandler restyle = (s, a) => Apply(t);
            t.Loaded += (s, a) =>
            {
                Apply(t);
                DanCI.BOQ.UI.Themes.ThemeColors.StyleChanged += restyle;
                UiCalm.Changed += restyle;
            };
            t.Unloaded += (s, a) =>
            {
                DanCI.BOQ.UI.Themes.ThemeColors.StyleChanged -= restyle;
                UiCalm.Changed -= restyle;
            };
        }

        private static void Apply(TextBlock t)
        {
            try
            {
                if (DanCI.BOQ.UI.Themes.ThemeColors.IsClassic)
                {
                    t.ClearValue(TextBlock.ForegroundProperty);   // le style du texte reprend la main
                    return;
                }
                var move = new TranslateTransform(-1, 0);
                var brush = new LinearGradientBrush
                {
                    StartPoint = new Point(0, 0), EndPoint = new Point(1, 0.35),
                    GradientStops =
                    {
                        new GradientStop(Color.FromRgb(0xE6, 0xF6, 0xFF), 0.0),
                        new GradientStop(Color.FromRgb(0xE6, 0xF6, 0xFF), 0.38),
                        new GradientStop(Color.FromRgb(0xFF, 0xFF, 0xFF), 0.47),
                        new GradientStop(DanCI.BOQ.UI.Themes.ThemeColors.Accent.IsDefault ? Color.FromRgb(0x7F, 0xF3, 0xFF) : DanCI.BOQ.UI.Themes.ThemeColors.Color(DanCI.BOQ.UI.Themes.ThemeColors.Accent.Label), 0.5),
                        new GradientStop(Color.FromRgb(0xB9, 0xA6, 0xFF), 0.54),
                        new GradientStop(Color.FromRgb(0xE6, 0xF6, 0xFF), 0.63),
                        new GradientStop(Color.FromRgb(0xE6, 0xF6, 0xFF), 1.0)
                    }
                };
                // Le degrade est deux fois plus large que le texte : on le fait glisser de -1 a +1.
                brush.RelativeTransform = new TransformGroup
                {
                    Children = { new ScaleTransform(2, 1), move }
                };
                t.Foreground = brush;
                if (UiCalm.Active || !SystemParameters.ClientAreaAnimation) { move.X = -0.5; return; }
                var a = new DoubleAnimationUsingKeyFrames { RepeatBehavior = RepeatBehavior.Forever, Duration = new Duration(TimeSpan.FromSeconds(7)) };
                a.KeyFrames.Add(new DiscreteDoubleKeyFrame(-2, KeyTime.FromTimeSpan(TimeSpan.Zero)));
                a.KeyFrames.Add(new EasingDoubleKeyFrame(1, KeyTime.FromTimeSpan(TimeSpan.FromSeconds(2.4)), new SineEase { EasingMode = EasingMode.EaseInOut }));
                a.KeyFrames.Add(new DiscreteDoubleKeyFrame(1, KeyTime.FromTimeSpan(TimeSpan.FromSeconds(7))));
                move.BeginAnimation(TranslateTransform.XProperty, a);
            }
            catch (Exception ex)
            {
                DanCI.BOQ.Core.Diagnostics.BoqLog.Error("Titre holographique non applique (texte normal).", ex);
            }
        }
    }

    /// <summary>
    /// 0.202.0 — Anneau d'orbite (style futuriste seulement) : deux arcs fins qui tournent en sens contraire,
    /// avec des graduations, autour d'un element rond (la note de sante). Decor, jamais cliquable.
    /// Style classique : rien n'est dessine. Mode calme ou animations reduites : les arcs restent immobiles.
    /// </summary>
    public sealed class OrbitRing : FrameworkElement
    {
        public static readonly DependencyProperty AccentProperty = DependencyProperty.Register(nameof(Accent), typeof(Color), typeof(OrbitRing),
            new FrameworkPropertyMetadata(Color.FromRgb(0x22, 0xE4, 0xFF), FrameworkPropertyMetadataOptions.AffectsRender));
        public Color Accent { get => (Color)GetValue(AccentProperty); set => SetValue(AccentProperty, value); }

        private readonly RotateTransform spinA = new RotateTransform(), spinB = new RotateTransform();
        private readonly DrawingVisual outer = new DrawingVisual(), inner = new DrawingVisual(), ticks = new DrawingVisual();
        private readonly VisualCollection kids;

        public OrbitRing()
        {
            // 0.206.0 : la liste des calques AVANT tout reglage : changer IsHitTestVisible parcourt les enfants
            // visuels ; avec une liste encore vide, la fenetre ne s'ouvrait pas (NullReferenceException).
            kids = new VisualCollection(this) { ticks, outer, inner };
            IsHitTestVisible = false;
            outer.Transform = spinA;
            inner.Transform = spinB;
            EventHandler restyle = (s, e) => { Redraw(); Spin(); };
            Loaded += (s, e) =>
            {
                Redraw(); Spin();
                DanCI.BOQ.UI.Themes.ThemeColors.StyleChanged += restyle;
                UiCalm.Changed += restyle;
            };
            Unloaded += (s, e) =>
            {
                DanCI.BOQ.UI.Themes.ThemeColors.StyleChanged -= restyle;
                UiCalm.Changed -= restyle;
                spinA.BeginAnimation(RotateTransform.AngleProperty, null);
                spinB.BeginAnimation(RotateTransform.AngleProperty, null);
            };
            SizeChanged += (s, e) => { Redraw(); Spin(); };
        }

        protected override int VisualChildrenCount => kids?.Count ?? 0;
        protected override Visual GetVisualChild(int index) => kids?[index];

        private static Pen Pen(Color c, byte a, double w)
        {
            var p = new Pen(new SolidColorBrush(Color.FromArgb(a, c.R, c.G, c.B)), w) { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round };
            p.Freeze();
            return p;
        }

        private static Geometry Arc(Point c, double r, double from, double sweep)
        {
            double a0 = from * Math.PI / 180, a1 = (from + sweep) * Math.PI / 180;
            var g = new StreamGeometry();
            using (StreamGeometryContext x = g.Open())
            {
                x.BeginFigure(new Point(c.X + r * Math.Cos(a0), c.Y + r * Math.Sin(a0)), false, false);
                x.ArcTo(new Point(c.X + r * Math.Cos(a1), c.Y + r * Math.Sin(a1)), new Size(r, r), 0, sweep > 180, SweepDirection.Clockwise, true, true);
            }
            g.Freeze();
            return g;
        }

        private void Redraw()
        {
            try
            {
                using (DrawingContext a = outer.RenderOpen())
                using (DrawingContext b = inner.RenderOpen())
                using (DrawingContext t = ticks.RenderOpen())
                {
                    double w = ActualWidth, h = ActualHeight;
                    if (w < 8 || h < 8 || DanCI.BOQ.UI.Themes.ThemeColors.IsClassic) return;
                    var c = new Point(w / 2, h / 2);
                    double r = Math.Min(w, h) / 2 - 1.5;
                    Color k = Accent, v = Color.FromRgb(0x8B, 0x6C, 0xFF);
                    // Graduations fixes tout autour (une toutes les 15 degres, plus longues aux quarts).
                    for (int i = 0; i < 24; i++)
                    {
                        double ang = i * 15 * Math.PI / 180, len = i % 6 == 0 ? 4 : 2;
                        t.DrawLine(Pen(k, (byte)(i % 6 == 0 ? 150 : 70), 1),
                            new Point(c.X + (r - len) * Math.Cos(ang), c.Y + (r - len) * Math.Sin(ang)),
                            new Point(c.X + r * Math.Cos(ang), c.Y + r * Math.Sin(ang)));
                    }
                    // Arc exterieur cyan (deux segments), arc interieur violet.
                    a.DrawGeometry(null, Pen(k, 230, 1.6), Arc(c, r - 6, -90, 70));
                    a.DrawGeometry(null, Pen(k, 120, 1.2), Arc(c, r - 6, 100, 40));
                    b.DrawGeometry(null, Pen(v, 200, 1.4), Arc(c, r - 10, 20, 110));
                    b.DrawGeometry(null, Pen(v, 90, 1), Arc(c, r - 10, 200, 30));
                    spinA.CenterX = spinB.CenterX = c.X;
                    spinA.CenterY = spinB.CenterY = c.Y;
                }
            }
            catch (Exception ex) { DanCI.BOQ.Core.Diagnostics.BoqLog.Error("Anneau d'orbite non dessine.", ex); }
        }

        private void Spin()
        {
            try
            {
                if (UiCalm.Active || DanCI.BOQ.UI.Themes.ThemeColors.IsClassic || !SystemParameters.ClientAreaAnimation)
                {
                    spinA.BeginAnimation(RotateTransform.AngleProperty, null);
                    spinB.BeginAnimation(RotateTransform.AngleProperty, null);
                    return;
                }
                spinA.BeginAnimation(RotateTransform.AngleProperty, new DoubleAnimation(0, 360, TimeSpan.FromSeconds(14)) { RepeatBehavior = RepeatBehavior.Forever });
                spinB.BeginAnimation(RotateTransform.AngleProperty, new DoubleAnimation(360, 0, TimeSpan.FromSeconds(20)) { RepeatBehavior = RepeatBehavior.Forever });
            }
            catch (Exception ex) { DanCI.BOQ.Core.Diagnostics.BoqLog.Error("Anneau d'orbite immobile.", ex); }
        }
    }
}

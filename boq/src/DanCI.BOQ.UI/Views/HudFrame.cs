using System;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Threading;

namespace DanCI.BOQ.UI.Views
{
    /// <summary>
    /// 0.191.0 — Cadre « tableau de bord de cockpit » (HUD) : coins coupes, filet en degrade de la couleur
    /// d'accent, equerres lumineuses aux angles (sans quadrillage depuis 0.193.0), petits reperes sur le bord haut et une
    /// lueur qui parcourt le bord (toutes les 6 s). Style futuriste : nuit profonde ; style classique : version
    /// claire et discrete. Habillage seulement : il entoure un contenu sans rien changer a ses donnees.
    /// 0.193.0 — Allumage : quand le cadre apparait (ouverture de l'onglet), son contour se dessine de gauche a
    /// droite derriere un trait de lumiere, en cascade d'un cadre a l'autre (~1 s).
    /// Si Windows demande de reduire les animations, la lueur ne bouge pas. Toute erreur de dessin est ignoree.
    /// </summary>
    public class HudFrame : Decorator
    {
        public static readonly DependencyProperty AccentProperty = DependencyProperty.Register(nameof(Accent), typeof(Color), typeof(HudFrame),
            new FrameworkPropertyMetadata(Color.FromRgb(0x22, 0xE4, 0xFF), FrameworkPropertyMetadataOptions.AffectsRender));
        public static readonly DependencyProperty Accent2Property = DependencyProperty.Register(nameof(Accent2), typeof(Color), typeof(HudFrame),
            new FrameworkPropertyMetadata(Color.FromRgb(0x8B, 0x6C, 0xFF), FrameworkPropertyMetadataOptions.AffectsRender));
        public static readonly DependencyProperty PaddingProperty = DependencyProperty.Register(nameof(Padding), typeof(Thickness), typeof(HudFrame),
            new FrameworkPropertyMetadata(new Thickness(14), FrameworkPropertyMetadataOptions.AffectsMeasure));
        public static readonly DependencyProperty CutProperty = DependencyProperty.Register(nameof(Cut), typeof(double), typeof(HudFrame),
            new FrameworkPropertyMetadata(12.0, FrameworkPropertyMetadataOptions.AffectsRender | FrameworkPropertyMetadataOptions.AffectsArrange));
        public static readonly DependencyProperty SweepProperty = DependencyProperty.Register(nameof(Sweep), typeof(bool), typeof(HudFrame),
            new FrameworkPropertyMetadata(false, (d, e) => ((HudFrame)d).UpdateLive()));
        public static readonly DependencyProperty ClipChildProperty = DependencyProperty.Register(nameof(ClipChild), typeof(bool), typeof(HudFrame),
            new FrameworkPropertyMetadata(false, FrameworkPropertyMetadataOptions.AffectsArrange));
        public static readonly DependencyProperty TicksProperty = DependencyProperty.Register(nameof(Ticks), typeof(bool), typeof(HudFrame),
            new FrameworkPropertyMetadata(true, FrameworkPropertyMetadataOptions.AffectsRender));

        public static readonly DependencyProperty AlwaysDarkProperty = DependencyProperty.Register(nameof(AlwaysDark), typeof(bool), typeof(HudFrame),
            new FrameworkPropertyMetadata(false, FrameworkPropertyMetadataOptions.AffectsRender));
        /// <summary>0.194.0 : vrai = toujours la version sombre (ecran d'ouverture), quel que soit le style choisi.</summary>
        public bool AlwaysDark { get => (bool)GetValue(AlwaysDarkProperty); set => SetValue(AlwaysDarkProperty, value); }

        /// <summary>0.194.0 : rejoue l'allumage du contour (ecran d'ouverture).</summary>
        public void Replay() => Boot(0);

        public Color Accent { get => (Color)GetValue(AccentProperty); set => SetValue(AccentProperty, value); }
        public Color Accent2 { get => (Color)GetValue(Accent2Property); set => SetValue(Accent2Property, value); }
        public Thickness Padding { get => (Thickness)GetValue(PaddingProperty); set => SetValue(PaddingProperty, value); }
        /// <summary>Taille des coins coupes (haut gauche et bas droite).</summary>
        public double Cut { get => (double)GetValue(CutProperty); set => SetValue(CutProperty, value); }
        /// <summary>Vrai : une lueur parcourt le bord.</summary>
        public bool Sweep { get => (bool)GetValue(SweepProperty); set => SetValue(SweepProperty, value); }
        /// <summary>Vrai : le contenu est coupe a la forme du cadre (tableaux avec en-tete colore).</summary>
        public bool ClipChild { get => (bool)GetValue(ClipChildProperty); set => SetValue(ClipChildProperty, value); }
        /// <summary>Petits reperes sur le bord haut, a droite.</summary>
        public bool Ticks { get => (bool)GetValue(TicksProperty); set => SetValue(TicksProperty, value); }

        private bool Light => !AlwaysDark && DanCI.BOQ.UI.Themes.ThemeColors.IsClassic;

        public HudFrame()
        {
            SnapsToDevicePixels = true;
            Loaded += (s, e) => { Boot(); UpdateLive(); DanCI.BOQ.UI.Themes.ThemeColors.StyleChanged += OnStyle; };
            Unloaded += (s, e) => { Leave(this); DanCI.BOQ.UI.Themes.ThemeColors.StyleChanged -= OnStyle; };
            IsVisibleChanged += (s, e) => { if (IsVisible) Boot(); UpdateLive(); };
        }

        private void OnStyle(object sender, EventArgs e)
        {
            try { InvalidateVisual(); } catch (Exception) { }
        }

        // ---- Mise en page : marge interieure

        protected override Size MeasureOverride(Size constraint)
        {
            Thickness p = Padding;
            double h = p.Left + p.Right, v = p.Top + p.Bottom;
            if (Child == null) return new Size(h, v);
            Child.Measure(new Size(Math.Max(0, constraint.Width - h), Math.Max(0, constraint.Height - v)));
            return new Size(Child.DesiredSize.Width + h, Child.DesiredSize.Height + v);
        }

        protected override Size ArrangeOverride(Size arrangeSize)
        {
            Thickness p = Padding;
            if (Child != null)
            {
                var r = new Rect(p.Left, p.Top, Math.Max(0, arrangeSize.Width - p.Left - p.Right), Math.Max(0, arrangeSize.Height - p.Top - p.Bottom));
                Child.Arrange(r);
                try
                {
                    if (ClipChild)
                    {
                        Geometry g = Shape(new Rect(-p.Left, -p.Top, arrangeSize.Width, arrangeSize.Height), Cut);
                        Child.Clip = g;
                    }
                    else if (Child.Clip != null) Child.Clip = null;
                }
                catch (Exception) { Child.Clip = null; }
            }
            return arrangeSize;
        }

        // ---- Dessin

        private static Geometry Shape(Rect r, double cut)
        {
            cut = Math.Max(0, Math.Min(cut, Math.Min(r.Width, r.Height) / 3));
            var g = new StreamGeometry();
            using (StreamGeometryContext c = g.Open())
            {
                c.BeginFigure(new Point(r.Left + cut, r.Top), true, true);
                c.LineTo(new Point(r.Right - 3, r.Top), true, true);
                c.LineTo(new Point(r.Right, r.Top + 3), true, true);
                c.LineTo(new Point(r.Right, r.Bottom - cut), true, true);
                c.LineTo(new Point(r.Right - cut, r.Bottom), true, true);
                c.LineTo(new Point(r.Left + 3, r.Bottom), true, true);
                c.LineTo(new Point(r.Left, r.Bottom - 3), true, true);
                c.LineTo(new Point(r.Left, r.Top + cut), true, true);
            }
            g.Freeze();
            return g;
        }

        private static Brush B(Color c, byte a)
        {
            var b = new SolidColorBrush(Color.FromArgb(a, c.R, c.G, c.B));
            b.Freeze();
            return b;
        }

        private static Pen P(Brush b, double w)
        {
            var p = new Pen(b, w) { StartLineCap = PenLineCap.Square, EndLineCap = PenLineCap.Square };
            p.Freeze();
            return p;
        }

        protected override void OnRender(DrawingContext dc)
        {
            try
            {
                double W = ActualWidth, H = ActualHeight;
                if (W < 8 || H < 8) return;
                bool light = Light;
                Color a = Accent, a2 = Accent2;
                var r = new Rect(0.5, 0.5, W - 1, H - 1);
                double cut = Cut;
                Geometry shape = Shape(r, cut);

                // Allumage : progression 0 -> 1 (1 = cadre complet).
                double boot = 1;
                if (booting && !light)
                {
                    double t = (Clock.Elapsed.TotalSeconds - bootAt) / BootSeconds;
                    if (t >= 1)
                    {
                        booting = false;
                        if (!Sweep) Dispatcher.BeginInvoke(new Action(UpdateLive), DispatcherPriority.Background);
                    }
                    else boot = Math.Max(0, t);
                    boot = 1 - Math.Pow(1 - boot, 3);
                }
                int pushes = 0;
                if (boot < 1)
                {
                    dc.PushOpacity(0.25 + 0.75 * boot);
                    pushes++;
                }

                // Fond : nuit profonde teintee de l'accent (ou blanc bleute en style clair).
                var fill = new LinearGradientBrush
                {
                    StartPoint = new Point(0, 0), EndPoint = new Point(1, 1),
                    GradientStops = light
                        ? new GradientStopCollection { new GradientStop(Color.FromRgb(0xFF, 0xFF, 0xFF), 0), new GradientStop(Color.FromRgb(0xF1, 0xF6, 0xFC), 1) }
                        : new GradientStopCollection
                        {
                            new GradientStop(Color.FromArgb(0xF2, 0x0F, 0x1E, 0x3C), 0),
                            new GradientStop(Color.FromArgb(0xF2, 0x0A, 0x15, 0x2D), 0.6),
                            new GradientStop(Color.FromArgb(0xF2, (byte)(0x0A + a2.R / 24), (byte)(0x12 + a2.G / 30), (byte)(0x2A + a2.B / 16)), 1)
                        }
                };
                fill.Freeze();
                dc.DrawGeometry(fill, null, shape);

                dc.PushClip(shape);
                // Halo doux de l'accent en haut a gauche.
                var halo = new RadialGradientBrush(Color.FromArgb((byte)(light ? 18 : 34), a.R, a.G, a.B), Color.FromArgb(0, a.R, a.G, a.B))
                {
                    Center = new Point(0.08, 0), GradientOrigin = new Point(0.08, 0), RadiusX = 0.55, RadiusY = 1.1
                };
                halo.Freeze();
                dc.DrawRectangle(halo, null, new Rect(0, 0, W, H));
                dc.Pop();

                if (boot < 1)
                {
                    dc.PushClip(new RectangleGeometry(new Rect(-4, -4, W * boot + 4, H + 8)));
                    pushes++;
                }

                // Filet en degrade : accent -> accent 2 -> accent.
                var edge = new LinearGradientBrush
                {
                    StartPoint = new Point(0, 0), EndPoint = new Point(1, 1),
                    GradientStops =
                    {
                        new GradientStop(Color.FromArgb((byte)(light ? 150 : 190), a.R, a.G, a.B), 0),
                        new GradientStop(Color.FromArgb((byte)(light ? 60 : 70), a2.R, a2.G, a2.B), 0.5),
                        new GradientStop(Color.FromArgb((byte)(light ? 120 : 150), a.R, a.G, a.B), 1)
                    }
                };
                edge.Freeze();
                dc.DrawGeometry(null, P(edge, 1), shape);

                // Equerres lumineuses : angle haut gauche (le long du coin coupe) et bas droite.
                double L = Math.Min(26, Math.Min(W, H) / 4);
                Pen glow = P(B(a, (byte)(light ? 0 : 55)), 5);
                Pen bright = P(B(light ? Mix(a, Colors.Black, 0.2) : a, 255), 2);
                var tl = new[] { new Point(0.5, cut + L), new Point(0.5, cut), new Point(cut, 0.5), new Point(cut + L, 0.5) };
                var br = new[] { new Point(W - 0.5, H - cut - L), new Point(W - 0.5, H - cut), new Point(W - cut, H - 0.5), new Point(W - cut - L, H - 0.5) };
                foreach (Point[] pts in new[] { tl, br })
                {
                    var g = new StreamGeometry();
                    using (StreamGeometryContext c = g.Open())
                    {
                        c.BeginFigure(pts[0], false, false);
                        c.PolyLineTo(new[] { pts[1], pts[2], pts[3] }, true, true);
                    }
                    g.Freeze();
                    if (!light) dc.DrawGeometry(null, glow, g);
                    dc.DrawGeometry(null, bright, g);
                }

                // Reperes : trois petits traits sur le bord haut, a droite.
                if (Ticks && W > 140)
                {
                    Pen tick = P(B(a, (byte)(light ? 140 : 200)), 2);
                    for (int i = 0; i < 3; i++)
                    {
                        double x = W - 22 - i * 9;
                        dc.DrawLine(tick, new Point(x, 0.5), new Point(x - 5, 0.5));
                    }
                }

                for (; pushes > 0; pushes--) dc.Pop();

                // Trait de lumiere a l'avant de l'allumage.
                if (boot < 1 && boot > 0)
                {
                    double x = W * boot;
                    var beam = new LinearGradientBrush
                    {
                        StartPoint = new Point(0, 0), EndPoint = new Point(0, 1),
                        GradientStops =
                        {
                            new GradientStop(Color.FromArgb(0, a.R, a.G, a.B), 0),
                            new GradientStop(Color.FromArgb(240, 255, 255, 255), 0.5),
                            new GradientStop(Color.FromArgb(0, a.R, a.G, a.B), 1)
                        }
                    };
                    beam.Freeze();
                    dc.PushClip(shape);
                    dc.DrawRectangle(B(a, 50), null, new Rect(x - 18, 0, 18, H));
                    dc.DrawRectangle(beam, null, new Rect(x - 1, 0, 2, H));
                    dc.Pop();
                }

                // Lueur qui parcourt le bord haut puis le bord bas (toutes les 6 s).
                if (Sweep && live && boot >= 1 && DanciEmblem.AnimationsAllowed)
                {
                    double t = (Clock.Elapsed.TotalSeconds % 6.0) / 6.0;
                    double seg = Math.Min(140, W / 3);
                    bool top = t < 0.5;
                    double f = top ? t * 2 : (t - 0.5) * 2;
                    double x = top ? -seg + f * (W + seg) : W - f * (W + seg);
                    double y = top ? 0.5 : H - 0.5;
                    var sweep = new LinearGradientBrush
                    {
                        StartPoint = new Point(x, y), EndPoint = new Point(x + seg, y), MappingMode = BrushMappingMode.Absolute,
                        GradientStops =
                        {
                            new GradientStop(Color.FromArgb(0, 255, 255, 255), 0),
                            new GradientStop(light ? Color.FromArgb(200, a.R, a.G, a.B) : Color.FromArgb(230, 255, 255, 255), 0.55),
                            new GradientStop(Color.FromArgb(0, a.R, a.G, a.B), 1)
                        }
                    };
                    sweep.Freeze();
                    dc.PushClip(new RectangleGeometry(new Rect(0, top ? -2 : H - 3, W, 5)));
                    dc.DrawGeometry(null, P(sweep, 1.6), shape);
                    dc.Pop();
                }
            }
            catch (Exception)
            {
                // Habillage seulement : en cas d'erreur, le contenu reste affiche sans cadre.
            }
        }

        private static Color Mix(Color x, Color y, double t) =>
            Color.FromRgb((byte)(x.R + (y.R - x.R) * t), (byte)(x.G + (y.G - x.G) * t), (byte)(x.B + (y.B - x.B) * t));

        // ---- Lueur vivante : une seule horloge pour tous les cadres, seulement ceux qui sont affiches.

        private static readonly System.Diagnostics.Stopwatch Clock = System.Diagnostics.Stopwatch.StartNew();
        private static readonly List<WeakReference<HudFrame>> Frames = new List<WeakReference<HudFrame>>();
        private static DispatcherTimer timer;
        private bool live;
        private bool booting;
        private double bootAt;
        private const double BootSeconds = 0.75;

        private void Boot(double? fixedDelay = null)
        {
            try
            {
                if (Light || !DanciEmblem.AnimationsAllowed || !IsVisible) { booting = false; return; }
                // Cascade : chaque cadre demarre un peu apres l'autre selon sa position verticale.
                double delay = fixedDelay ?? 0;
                if (fixedDelay == null) try
                {
                    var top = TransformToAncestor(Window.GetWindow(this) ?? (Visual)Parent).Transform(new Point(0, 0));
                    delay = Math.Max(0, Math.Min(0.6, top.Y / 2000.0));
                }
                catch (Exception) { }
                bootAt = Clock.Elapsed.TotalSeconds + delay;
                booting = true;
                UpdateLive();
            }
            catch (Exception) { booting = false; }
        }

        private void UpdateLive()
        {
            try
            {
                if ((Sweep || booting) && IsVisible && IsLoaded && DanciEmblem.AnimationsAllowed) Join(this);
                else Leave(this);
            }
            catch (Exception) { Leave(this); }
        }

        private static void Join(HudFrame f)
        {
            f.live = true;
            Frames.RemoveAll(w => !w.TryGetTarget(out HudFrame x) || ReferenceEquals(x, f));
            Frames.Add(new WeakReference<HudFrame>(f));
            if (timer != null) return;
            // Priorite arriere-plan : Revit passe toujours avant l'habillage.
            timer = new DispatcherTimer(DispatcherPriority.Background) { Interval = TimeSpan.FromMilliseconds(40) };
            timer.Tick += (s, e) =>
            {
                try
                {
                    Frames.RemoveAll(w => !w.TryGetTarget(out _));
                    if (Frames.Count == 0)
                    {
                        timer.Stop();
                        timer = null;
                        return;
                    }
                    foreach (WeakReference<HudFrame> w in Frames.ToArray())
                        if (w.TryGetTarget(out HudFrame x) && x.IsVisible) x.InvalidateVisual();
                }
                catch (Exception)
                {
                    timer?.Stop();
                    timer = null;
                }
            };
            timer.Start();
        }

        private static void Leave(HudFrame f)
        {
            f.live = false;
            Frames.RemoveAll(w => !w.TryGetTarget(out HudFrame x) || ReferenceEquals(x, f));
        }
    }
}

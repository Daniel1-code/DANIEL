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

    /// <summary>
    /// 0.209.0 — Hologramme de l'ecran d'ouverture : une tour en fil de lumiere (vue isometrique) qui sort
    /// de l'horizon etage par etage (<see cref="Build"/>), puis un plan laser qui la « mesure » de bas en
    /// haut (<see cref="Scan"/>) : les etages mesures passent du violet au cyan et leur cote s'allume.
    /// Decor seulement : aucun chiffre du projet (libelles generiques RDC, R+1…). Jamais cliquable.
    /// </summary>
    public sealed class HoloBuilding : FrameworkElement
    {
        public static readonly DependencyProperty BuildProperty = DependencyProperty.Register(nameof(Build), typeof(double), typeof(HoloBuilding),
            new FrameworkPropertyMetadata(0.0, FrameworkPropertyMetadataOptions.AffectsRender));
        public static readonly DependencyProperty ScanProperty = DependencyProperty.Register(nameof(Scan), typeof(double), typeof(HoloBuilding),
            new FrameworkPropertyMetadata(-1.0, FrameworkPropertyMetadataOptions.AffectsRender));

        /// <summary>0 : rien ; 1 : tous les etages construits.</summary>
        public double Build { get => (double)GetValue(BuildProperty); set => SetValue(BuildProperty, value); }

        /// <summary>Hauteur du plan laser (0 : pied, 1 : sommet) ; negatif : pas de laser.</summary>
        public double Scan { get => (double)GetValue(ScanProperty); set => SetValue(ScanProperty, value); }

        public const int Levels = 6;

        private static readonly Color Cyan = Color.FromRgb(0x22, 0xE4, 0xFF), Violet = Color.FromRgb(0x8B, 0x6C, 0xFF), Ice = Color.FromRgb(0xE6, 0xFD, 0xFF);

        public HoloBuilding()
        {
            IsHitTestVisible = false;
        }

        private static Pen Pen(Color c, double a, double w, bool dashed = false)
        {
            var p = new Pen(new SolidColorBrush(Color.FromArgb((byte)Math.Max(0, Math.Min(255, a * 255)), c.R, c.G, c.B)), w)
            { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round, LineJoin = PenLineJoin.Round };
            if (dashed) p.DashStyle = new DashStyle(new[] { 2.0, 3.0 }, 0);
            p.Freeze();
            return p;
        }

        private static Color Mix(Color a, Color b, double t) => Color.FromRgb(
            (byte)(a.R + (b.R - a.R) * t), (byte)(a.G + (b.G - a.G) * t), (byte)(a.B + (b.B - a.B) * t));

        protected override void OnRender(DrawingContext dc)
        {
            try
            {
                double W = ActualWidth, H = ActualHeight;
                if (W < 40 || H < 40) return;
                double build = Math.Max(0, Math.Min(1, Build)), scan = Scan;
                // Proportions isometriques : demi-largeur hw, demi-profondeur hd, hauteur d'etage fh.
                double hw = W * 0.26, hd = hw * 0.5, fh = (H - 2 * hd - 18) / Levels;
                double cx = W / 2, baseY = H - hd - 4;
                Point P(double x, double z, double y) => new Point(cx + (x - z) * hw / 2, baseY + (x + z) * hd / 2 - y);   // x, z dans [-1 ; 1]
                double total = Levels * fh;
                // Scan > 1 : mesure terminee (tout est cyan, le plan laser a disparu).
                double scanY = scan < 0 ? -1 : Math.Max(0, Math.Min(1, scan)) * total;

                // Empreinte au sol : une seule ligne fine (pas de quadrillage).
                var footprint = new[] { P(-1, -1, 0), P(1, -1, 0), P(1, 1, 0), P(-1, 1, 0) };
                Poly(dc, footprint, Pen(Cyan, 0.25 * Math.Min(1, build * 4), 1), null);

                double grown = build * Levels;   // nombre d'etages (fractionnaire) deja eleves
                // Poteaux : quatre angles + milieu des faces avant. Ils montent avec la construction.
                var cols = new (double X, double Z, bool Back)[] { (-1, -1, true), (1, -1, false), (1, 1, false), (-1, 1, false), (1, 0, false), (0, 1, false) };
                foreach (var c in cols)
                {
                    double top = Math.Min(grown, Levels) * fh;
                    if (top <= 0) continue;
                    bool measured = scanY > 0;
                    if (measured && scanY < top)
                    {
                        dc.DrawLine(Pen(Cyan, c.Back ? 0.25 : 0.55, 1), P(c.X, c.Z, 0), P(c.X, c.Z, scanY));
                        dc.DrawLine(Pen(Violet, c.Back ? 0.2 : 0.45, 1, c.Back), P(c.X, c.Z, scanY), P(c.X, c.Z, top));
                    }
                    else
                    {
                        dc.DrawLine(Pen(measured ? Cyan : Violet, c.Back ? 0.22 : 0.5, 1, c.Back && !measured), P(c.X, c.Z, 0), P(c.X, c.Z, top));
                    }
                }

                // Dalles : chacune apparait quand ses poteaux l'atteignent, avec un bref eclat.
                for (int i = 1; i <= Levels; i++)
                {
                    double t = grown - (i - 1);          // 0 -> 1 pendant la montee de l'etage
                    if (t < 0.85) break;
                    double y = i * fh;
                    double fresh = Math.Max(0, 1 - (grown - i) * 1.6);   // eclat juste apres la pose
                    bool measured = scanY >= y;
                    Color col = measured ? Cyan : Violet;
                    double a = 0.5 + 0.45 * fresh;
                    var slab = new[] { P(-1, -1, y), P(1, -1, y), P(1, 1, y), P(-1, 1, y) };
                    Brush fill = null;
                    if (measured)
                    {
                        var f = new SolidColorBrush(Color.FromArgb(0x12, Cyan.R, Cyan.G, Cyan.B));
                        f.Freeze();
                        fill = f;
                    }
                    // arete arriere en pointille (cachee), les trois autres pleines
                    Poly(dc, slab, Pen(Mix(col, Ice, fresh * 0.6), a, i == Levels ? 1.6 : 1.1), fill, backDashed: Pen(col, a * 0.45, 1, true));
                }

                // Plan laser : losange lumineux + reflet, qui monte avec le metre.
                if (scan > 0 && scan <= 1)
                {
                    var plane = new[] { P(-1.12, -1.12, scanY), P(1.12, -1.12, scanY), P(1.12, 1.12, scanY), P(-1.12, 1.12, scanY) };
                    var glow = new RadialGradientBrush(Color.FromArgb(0x55, Cyan.R, Cyan.G, Cyan.B), Color.FromArgb(0x00, Cyan.R, Cyan.G, Cyan.B));
                    glow.Freeze();
                    Poly(dc, plane, Pen(Ice, 0.95, 1.4), glow);
                    dc.DrawLine(Pen(Cyan, 0.35, 6), plane[1], plane[2]);
                    dc.DrawLine(Pen(Cyan, 0.35, 6), plane[2], plane[3]);
                }

                // Cote verticale a droite : un trait par etage, allume quand le laser l'a passe.
                Point right = P(1, -1, 0);
                double dx = right.X + 34;
                double built = Math.Min(grown, Levels) * fh;
                if (built > 0)
                {
                    dc.DrawLine(Pen(Violet, 0.35, 1), new Point(dx, right.Y), new Point(dx, right.Y - built));
                    if (scanY > 0) dc.DrawLine(Pen(Cyan, 0.9, 1.4), new Point(dx, right.Y), new Point(dx, right.Y - Math.Min(scanY, built)));
                }
                var face = new Typeface(DanCI.BOQ.UI.Themes.ThemeColors.BodyFont, FontStyles.Normal, FontWeights.Normal, FontStretches.Normal);
                double dpi = 1.0;
                try { dpi = VisualTreeHelper.GetDpi(this).PixelsPerDip; } catch (Exception) { }
                for (int i = 0; i < Levels && i < Math.Floor(grown + 0.15); i++)
                {
                    double y = right.Y - i * fh;
                    bool lit = scanY >= i * fh && scanY > 0;
                    Color c = lit ? Cyan : Violet;
                    dc.DrawLine(Pen(c, lit ? 0.95 : 0.45, 1.2), new Point(dx - 5, y), new Point(dx + 5, y));
                    var ft = new FormattedText(i == 0 ? "RDC" : "R+" + i, System.Globalization.CultureInfo.GetCultureInfo("fr-FR"), FlowDirection.LeftToRight,
                        face, 10.5, new SolidColorBrush(Color.FromArgb((byte)(lit ? 230 : 110), c.R, c.G, c.B)), dpi);
                    dc.DrawText(ft, new Point(dx + 10, y - ft.Height / 2));
                }
            }
            catch (Exception ex) { DanCI.BOQ.Core.Diagnostics.BoqLog.Warn("Hologramme d'ouverture non dessine : " + ex.Message); }
        }

        /// <summary>Contour ferme (4 points). Si <paramref name="backDashed"/> est donne, l'arete arriere (0-1) l'utilise.</summary>
        private static void Poly(DrawingContext dc, Point[] pts, Pen pen, Brush fill, Pen backDashed = null)
        {
            var g = new StreamGeometry();
            using (StreamGeometryContext x = g.Open())
            {
                x.BeginFigure(pts[0], fill != null, true);
                for (int i = 1; i < pts.Length; i++) x.LineTo(pts[i], true, true);
            }
            g.Freeze();
            if (fill != null) dc.DrawGeometry(fill, null, g);
            if (backDashed == null)
            {
                dc.DrawGeometry(null, pen, g);
                return;
            }
            // arete arriere = celle qui relie les deux points les plus hauts a l'ecran (0-1 et 0-3)
            dc.DrawLine(backDashed, pts[0], pts[1]);
            dc.DrawLine(backDashed, pts[0], pts[3]);
            dc.DrawLine(pen, pts[1], pts[2]);
            dc.DrawLine(pen, pts[2], pts[3]);
        }
    }
}

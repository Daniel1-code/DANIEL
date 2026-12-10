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
                if (UiCalm.Active || UiLight.Active || !SystemParameters.ClientAreaAnimation) { move.X = -0.5; return; }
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
                if (UiCalm.Active || UiLight.Active || DanCI.BOQ.UI.Themes.ThemeColors.IsClassic || !SystemParameters.ClientAreaAnimation)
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
        public static readonly DependencyProperty PlanProperty = DependencyProperty.Register(nameof(Plan), typeof(double), typeof(HoloBuilding),
            new FrameworkPropertyMetadata(1.0, FrameworkPropertyMetadataOptions.AffectsRender));

        /// <summary>
        /// 0.213.0 — Trace du plan au sol avant la construction (0 : rien ; 1 : plan complet) : le contour se
        /// dessine avec une tete lumineuse, puis les cloisons, puis les lignes de cote (sans chiffres).
        /// </summary>
        public double Plan { get => (double)GetValue(PlanProperty); set => SetValue(PlanProperty, value); }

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

                // 0.213.0 : plan au sol trace d'abord (contour, cloisons, cotes), puis estompe sous la tour.
                DrawPlan(dc, P, Math.Max(0, Math.Min(1, Plan)), 1 - 0.45 * build);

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

        private static void DrawPlan(DrawingContext dc, Func<double, double, double, Point> P, double plan, double fade)
        {
            if (plan <= 0) return;
            // 1. Contour : parcouru avec une tete lumineuse (60 % du temps).
            double p1 = Math.Min(1, plan / 0.6);
            var ring = new[] { P(-1, -1, 0), P(1, -1, 0), P(1, 1, 0), P(-1, 1, 0), P(-1, -1, 0) };
            double run = p1 * 4;
            Point head = ring[0];
            for (int i = 0; i < 4 && run > 0; i++)
            {
                double f = Math.Min(1, run);
                Point a = ring[i], b = ring[i + 1];
                head = new Point(a.X + (b.X - a.X) * f, a.Y + (b.Y - a.Y) * f);
                dc.DrawLine(Pen(Cyan, (i == 0 ? 0.35 : 0.7) * fade, 1.2, i == 0), a, head);
                run -= 1;
            }
            if (p1 < 1)
            {
                var halo = new SolidColorBrush(Color.FromArgb(70, Cyan.R, Cyan.G, Cyan.B)); halo.Freeze();
                var dot = new SolidColorBrush(Ice); dot.Freeze();
                dc.DrawEllipse(halo, null, head, 7, 7);
                dc.DrawEllipse(dot, null, head, 2.6, 2.6);
            }
            // 2. Cloisons : trois traits qui poussent depuis le contour.
            double p2 = Math.Max(0, Math.Min(1, (plan - 0.45) / 0.35));
            if (p2 > 0)
            {
                var walls = new[] { (A: (X: -0.2, Z: -1.0), B: (X: -0.2, Z: 1.0)), (A: (X: -1.0, Z: 0.3), B: (X: -0.2, Z: 0.3)), (A: (X: 1.0, Z: -0.35), B: (X: -0.2, Z: -0.35)) };
                foreach (var w in walls)
                {
                    Point a = P(w.A.X, w.A.Z, 0), b = P(w.B.X, w.B.Z, 0);
                    dc.DrawLine(Pen(Violet, 0.55 * fade, 1), a, new Point(a.X + (b.X - a.X) * p2, a.Y + (b.Y - a.Y) * p2));
                }
            }
            // 3. Lignes de cote devant les deux faces visibles : rappels, ligne, traits obliques aux extremites.
            double p3 = Math.Max(0, Math.Min(1, (plan - 0.7) / 0.3));
            if (p3 > 0)
            {
                Pen dim = Pen(Ice, 0.5 * p3 * fade, 1);
                Pen ext = Pen(Ice, 0.25 * p3 * fade, 1);
                void Dim(Point a0, Point b0, Point a1, Point b1)
                {
                    dc.DrawLine(ext, a0, a1);
                    dc.DrawLine(ext, b0, b1);
                    Point m = new Point((a1.X + b1.X) / 2, (a1.Y + b1.Y) / 2);
                    Point ea = new Point(m.X + (a1.X - m.X) * p3, m.Y + (a1.Y - m.Y) * p3), eb = new Point(m.X + (b1.X - m.X) * p3, m.Y + (b1.Y - m.Y) * p3);
                    dc.DrawLine(dim, ea, eb);
                    if (p3 >= 1)
                    {
                        foreach (Point q in new[] { a1, b1 }) dc.DrawLine(dim, new Point(q.X - 4, q.Y + 4), new Point(q.X + 4, q.Y - 4));
                    }
                }
                Dim(P(1, -1, 0), P(1, 1, 0), P(1.28, -1, 0), P(1.28, 1, 0));
                Dim(P(-1, 1, 0), P(1, 1, 0), P(-1, 1.28, 0), P(1, 1.28, 0));
            }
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
    /// <summary>
    /// 0.213.0 — Cadre de l'ecran d'ouverture : quatre equerres aux coins de l'ecran, prolongees par un filet
    /// qui court le long des bords, et deux inscriptions tapees lettre a lettre (nom du logiciel en haut a
    /// gauche, date et heure du poste en haut a droite). <see cref="Reveal"/> va de 0 a 1. Decor seulement.
    /// </summary>
    public sealed class HudCorners : FrameworkElement
    {
        public static readonly DependencyProperty RevealProperty = DependencyProperty.Register(nameof(Reveal), typeof(double), typeof(HudCorners),
            new FrameworkPropertyMetadata(0.0, FrameworkPropertyMetadataOptions.AffectsRender));

        public double Reveal { get => (double)GetValue(RevealProperty); set => SetValue(RevealProperty, value); }

        public string LeftText { get; set; } = "DanCI · Métré & BOQ";
        public string RightText { get; set; } = DateTime.Now.ToString("dd/MM/yyyy · HH:mm", System.Globalization.CultureInfo.GetCultureInfo("fr-FR"));

        private static readonly Color Cyan = Color.FromRgb(0x22, 0xE4, 0xFF), Violet = Color.FromRgb(0x8B, 0x6C, 0xFF);

        public HudCorners() { IsHitTestVisible = false; }

        private static Pen Pen(Color c, double a, double w)
        {
            var p = new Pen(new SolidColorBrush(Color.FromArgb((byte)Math.Max(0, Math.Min(255, a * 255)), c.R, c.G, c.B)), w)
            { StartLineCap = PenLineCap.Square, EndLineCap = PenLineCap.Square };
            p.Freeze();
            return p;
        }

        protected override void OnRender(DrawingContext dc)
        {
            try
            {
                double W = ActualWidth, H = ActualHeight, r = Math.Max(0, Math.Min(1, Reveal));
                if (W < 200 || H < 200 || r <= 0) return;
                const double m = 26, L = 34;
                double e1 = Math.Min(1, r / 0.35);                       // equerres
                double e2 = Math.Max(0, Math.Min(1, (r - 0.25) / 0.5));  // filets le long des bords
                double e3 = Math.Max(0, Math.Min(1, (r - 0.45) / 0.55)); // inscriptions
                double ease = 1 - Math.Pow(1 - e1, 3);
                double off = 18 * (1 - ease);
                Pen br = Pen(Cyan, 0.85 * ease, 1.6);
                void Corner(double x, double y, double sx, double sy)
                {
                    x -= sx * off; y -= sy * off;
                    dc.DrawLine(br, new Point(x, y), new Point(x + sx * L, y));
                    dc.DrawLine(br, new Point(x, y), new Point(x, y + sy * L));
                    if (e2 <= 0) return;
                    // filet fin qui part de l'equerre vers le milieu du bord (s'arrete au tiers)
                    double runX = (W / 2 - m - L - 40) * 0.55 * e2, runY = (H / 2 - m - L - 40) * 0.45 * e2;
                    var thin = Pen(Violet, 0.35 * e2, 1);
                    dc.DrawLine(thin, new Point(x + sx * (L + 8), y), new Point(x + sx * (L + 8 + runX), y));
                    dc.DrawLine(thin, new Point(x, y + sy * (L + 8)), new Point(x, y + sy * (L + 8 + runY)));
                    // trois graduations pres de l'equerre
                    for (int k = 0; k < 3; k++)
                    {
                        double t = L + 14 + k * 7;
                        dc.DrawLine(Pen(Cyan, 0.5 * e2, 1), new Point(x + sx * t, y), new Point(x + sx * t, y + sy * 4));
                    }
                }
                Corner(m, m, 1, 1);
                Corner(W - m, m, -1, 1);
                Corner(m, H - m, 1, -1);
                Corner(W - m, H - m, -1, -1);
                if (e3 <= 0) return;
                double dpi = 1.0;
                try { dpi = VisualTreeHelper.GetDpi(this).PixelsPerDip; } catch (Exception) { }
                var face = new Typeface(DanCI.BOQ.UI.Themes.ThemeColors.BodyFont, FontStyles.Normal, FontWeights.Normal, FontStretches.Normal);
                FormattedText T(string s, double a) => new FormattedText(s, System.Globalization.CultureInfo.GetCultureInfo("fr-FR"), FlowDirection.LeftToRight,
                    face, 11.5, new SolidColorBrush(Color.FromArgb((byte)(a * 255), 0xB9, 0xCB, 0xE6)), dpi);
                string left = LeftText ?? string.Empty, right = RightText ?? string.Empty;
                int nl = (int)Math.Round(left.Length * e3), nr = (int)Math.Round(right.Length * e3);
                bool caret = e3 < 1 && ((int)(e3 * 20)) % 2 == 0;
                var tl = T(left.Substring(0, nl) + (caret ? "_" : string.Empty), 0.85);
                dc.DrawText(tl, new Point(m + 8, m + 10));
                var tr = T(right.Substring(0, nr), 0.75);
                dc.DrawText(tr, new Point(W - m - 8 - T(right, 1).Width, m + 10));
            }
            catch (Exception ex) { DanCI.BOQ.Core.Diagnostics.BoqLog.Warn("Cadre d'ouverture non dessine : " + ex.Message); }
        }
    }
}

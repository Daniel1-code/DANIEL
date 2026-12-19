using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Shapes;
using DanCI.BOQ.UI.Themes;

namespace DanCI.BOQ.UI.Views
{
    /// <summary>
    /// 0.212.0 — SOMMAIRE DU TABLEAU DE BORD. Barre fixe au-dessus du defilement : une entree par section
    /// (numero + nom). La section a l'ecran est allumee ; un curseur lumineux glisse sous elle quand on
    /// defile. Un clic fait defiler en douceur jusqu'a la section, qui est « verrouillee » par quatre
    /// equerres qui se resserrent sur son cadre. A droite : position (3 / 7) et jauge de lecture.
    /// Les sections masquees (pas de donnees) disparaissent du sommaire. Affichage seulement : aucune
    /// donnee n'est lue ni modifiee. Mode calme ou animations reduites : pas de glissement, saut direct.
    /// </summary>
    public sealed class DashNavRail : Grid
    {
        private sealed class Entry
        {
            public FrameworkElement Target;
            public Button Button;
            public TextBlock Code;
            public TextBlock Label;
            public int Chapter;
            public Border Separator;
        }

        private readonly List<Entry> entries = new List<Entry>();
        private readonly StackPanel items = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
        private readonly Canvas overlay = new Canvas { IsHitTestVisible = false, ClipToBounds = false };
        private readonly Border capsule = new Border { CornerRadius = new CornerRadius(7), Height = 30, Opacity = 0 };
        private readonly Border cursor = new Border { Height = 2, CornerRadius = new CornerRadius(1), Opacity = 0 };
        private readonly TranslateTransform capsuleAt = new TranslateTransform(), cursorAt = new TranslateTransform();
        private readonly TextBlock position = new TextBlock { FontSize = 11, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 10, 0) };
        private readonly Border progressTrack = new Border { Width = 96, Height = 3, CornerRadius = new CornerRadius(1.5), VerticalAlignment = VerticalAlignment.Center };
        private readonly Border progressFill = new Border { Height = 3, CornerRadius = new CornerRadius(1.5), HorizontalAlignment = HorizontalAlignment.Left, Width = 0 };
        private readonly TextBlock heading = new TextBlock { Text = "Sommaire", FontSize = 12, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(8, 0, 14, 0) };
        private readonly Path diamond = new Path { Width = 9, Height = 9, Stretch = Stretch.Fill, Data = Geometry.Parse("M0.5,0 L1,0.5 0.5,1 0,0.5Z"), VerticalAlignment = VerticalAlignment.Center };
        private ScrollViewer scroll;
        private int active = -1;
        // 0.214.0 : apparition des sections (balayage lumineux) et des chapitres, une fois chacun.
        private readonly List<FrameworkElement> revealTargets = new List<FrameworkElement>();
        private readonly HashSet<FrameworkElement> revealed = new HashSet<FrameworkElement>();
        private bool armed;
        private bool navigating;

        public DashNavRail()
        {
            Height = 40;
            ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

            var head = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(4, 0, 0, 0) };
            head.Children.Add(diamond);
            head.Children.Add(heading);
            head.Children.Add(new Border { Width = 1, Height = 18, Margin = new Thickness(0, 0, 6, 0), VerticalAlignment = VerticalAlignment.Center, Name = "Sep" });
            Children.Add(head);

            // Curseur + capsule derriere les entrees, puis les entrees (defilement horizontal si la fenetre est etroite).
            var host = new Grid();
            capsule.RenderTransform = capsuleAt;
            cursor.RenderTransform = cursorAt;
            overlay.Children.Add(capsule);
            overlay.Children.Add(cursor);
            host.Children.Add(overlay);
            host.Children.Add(items);
            var sv = new ScrollViewer
            {
                Content = host, HorizontalScrollBarVisibility = ScrollBarVisibility.Hidden, VerticalScrollBarVisibility = ScrollBarVisibility.Disabled,
                Focusable = false
            };
            SetColumn(sv, 1);
            Children.Add(sv);

            var right = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(12, 0, 6, 0) };
            right.Children.Add(position);
            var track = new Grid { VerticalAlignment = VerticalAlignment.Center };
            track.Children.Add(progressTrack);
            track.Children.Add(progressFill);
            right.Children.Add(track);
            SetColumn(right, 2);
            Children.Add(right);

            Loaded += (s, e) => { ThemeColors.StyleChanged += OnStyle; Paint(); Update(false); };
            Unloaded += (s, e) => ThemeColors.StyleChanged -= OnStyle;
            SizeChanged += (s, e) => Update(false);
        }

        private void OnStyle(object sender, EventArgs e) { Paint(); Update(false); }

        private static bool Calm => UiCalm.Active || UiLight.Active || !SystemParameters.ClientAreaAnimation;

        /// <summary>Relie le sommaire au defilement du tableau de bord et a ses sections (dans l'ordre).</summary>
        public void Attach(ScrollViewer viewer, IEnumerable<(string Label, FrameworkElement Target, int Chapter)> sections)
        {
            scroll = viewer;
            foreach (var (label, target, chapter) in sections)
            {
                if (target == null) continue;
                // 0.214.0 : un filet vertical separe les chapitres dans le sommaire.
                Border sep = null;
                if (entries.Count > 0 && entries[entries.Count - 1].Chapter != chapter)
                {
                    sep = new Border { Width = 1, Height = 16, Margin = new Thickness(6, 0, 6, 0), VerticalAlignment = VerticalAlignment.Center, Tag = "chapter" };
                    items.Children.Add(sep);
                }
                var e = new Entry
                {
                    Target = target,
                    Chapter = chapter,
                    Separator = sep,
                    Code = new TextBlock { FontSize = 10, Margin = new Thickness(0, 1, 6, 0), VerticalAlignment = VerticalAlignment.Center },
                    Label = new TextBlock { Text = label, FontSize = 12, VerticalAlignment = VerticalAlignment.Center }
                };
                var content = new StackPanel { Orientation = Orientation.Horizontal };
                content.Children.Add(e.Code);
                content.Children.Add(e.Label);
                e.Button = new Button
                {
                    Content = content, Padding = new Thickness(12, 0, 12, 0), Height = 30, Cursor = Cursors.Hand, Focusable = true,
                    ToolTip = "Aller à « " + label + " »", Template = FlatTemplate()
                };
                Entry captured = e;
                e.Button.Click += (s, a) => Navigate(captured);
                target.IsVisibleChanged += (s, a) => { Refresh(); };
                items.Children.Add(e.Button);
                entries.Add(e);
                revealTargets.Add(target);
            }
            viewer.ScrollChanged += (s, a) => { if (!navigating) Update(true); else { UpdateProgress(); CheckReveal(); } };
            Refresh();
        }

        /// <summary>Autres elements qui apparaissent en entrant a l'ecran (chapitres, cartouche, visite guidee).</summary>
        public void AddRevealTargets(params FrameworkElement[] targets)
        {
            foreach (FrameworkElement t in targets) if (t != null && !revealTargets.Contains(t)) revealTargets.Add(t);
        }

        /// <summary>
        /// Active les apparitions (a la fermeture de l'ecran d'ouverture). Sans animation (style classique,
        /// mode calme, animations reduites, autotest) : tout est affiche tout de suite.
        /// </summary>
        public void Arm(bool play)
        {
            try
            {
                if (armed) return;
                armed = true;
                if (!play || ThemeColors.IsClassic || Calm)
                {
                    foreach (FrameworkElement t in revealTargets)
                    {
                        revealed.Add(t);
                        (t as ChapterDivider)?.Show();
                    }
                    return;
                }
                foreach (FrameworkElement t in revealTargets) (t as ChapterDivider)?.Prepare();
                CheckReveal();
            }
            catch (Exception ex) { DanCI.BOQ.Core.Diagnostics.BoqLog.Error("Apparitions du tableau de bord désactivées.", ex); }
        }

        /// <summary>Ce qui entre a l'ecran pour la premiere fois apparait, du haut vers le bas, a 0,14 s d'intervalle.</summary>
        private void CheckReveal()
        {
            if (!armed || scroll == null || revealed.Count == revealTargets.Count) return;
            try
            {
                double top0 = scroll.VerticalOffset, bottom0 = top0 + scroll.ViewportHeight - 30;
                var due = new List<(FrameworkElement T, double Top)>();
                foreach (FrameworkElement t in revealTargets)
                {
                    if (revealed.Contains(t) || !t.IsVisible) continue;
                    double top = TopOf(t);
                    if (double.IsNaN(top)) continue;
                    if (top < bottom0 && top + t.ActualHeight > top0) due.Add((t, top));
                }
                int k = 0;
                foreach (var d in due.OrderBy(x => x.Top))
                {
                    revealed.Add(d.T);
                    double delay = 0.14 * k++;
                    if (ThemeColors.IsClassic || Calm) { (d.T as ChapterDivider)?.Show(); continue; }
                    if (d.T is ChapterDivider chapter)
                    {
                        if (delay <= 0) chapter.Play();
                        else
                        {
                            var timer = new System.Windows.Threading.DispatcherTimer(System.Windows.Threading.DispatcherPriority.Normal) { Interval = TimeSpan.FromSeconds(delay) };
                            timer.Tick += (s, a) => { timer.Stop(); chapter.Play(); };
                            timer.Start();
                        }
                    }
                    else ScanReveal(d.T, delay);
                }
            }
            catch (Exception ex) { DanCI.BOQ.Core.Diagnostics.BoqLog.Error("Apparition d'une section ignorée.", ex); }
        }

        /// <summary>
        /// Une ligne de lumiere descend sur la section : au-dessus d'elle le contenu est entier, en dessous il
        /// est encore presque transparent (0,7 s). A la fin, plus aucun masque : la section est intacte.
        /// </summary>
        private static void ScanReveal(FrameworkElement target, double delay)
        {
            AdornerLayer layer = null;
            ScanAdorner ad = null;
            try
            {
                var s1 = new GradientStop(Colors.White, 0);
                var s2 = new GradientStop(Color.FromArgb(16, 255, 255, 255), 0.001);
                var mask = new LinearGradientBrush
                {
                    StartPoint = new Point(0, 0), EndPoint = new Point(0, 1),
                    GradientStops = { new GradientStop(Colors.White, 0), s1, s2, new GradientStop(Color.FromArgb(16, 255, 255, 255), 1) }
                };
                target.OpacityMask = mask;
                layer = AdornerLayer.GetAdornerLayer(target);
                if (layer != null)
                {
                    ad = new ScanAdorner(target);
                    layer.Add(ad);
                }
                DateTime start = DateTime.Now.AddSeconds(delay);
                const double ms = 700;
                EventHandler tick = null;
                AdornerLayer l = layer;
                ScanAdorner a = ad;
                tick = (s, e) =>
                {
                    try { Frame(); }
                    catch (Exception ex)
                    {
                        CompositionTarget.Rendering -= tick;
                        target.OpacityMask = null;
                        try { if (a != null) l.Remove(a); } catch (Exception) { }
                        DanCI.BOQ.Core.Diagnostics.BoqLog.Error("Balayage d'apparition arrêté.", ex);
                    }
                };
                void Frame()
                {
                    double t = (DateTime.Now - start).TotalMilliseconds / ms;
                    if (t < 0) return;
                    t = Math.Min(1, t);
                    double k = 1 - Math.Pow(1 - t, 2);
                    s1.Offset = k;
                    s2.Offset = Math.Min(1, k + 0.03);
                    if (a != null) { a.Progress = k; a.Fade = t < 0.8 ? 1 : (1 - t) / 0.2; a.InvalidateVisual(); }
                    if (t >= 1)
                    {
                        CompositionTarget.Rendering -= tick;
                        target.OpacityMask = null;
                        if (a != null) l.Remove(a);
                    }
                }
                CompositionTarget.Rendering += tick;
            }
            catch (Exception ex)
            {
                target.OpacityMask = null;
                try { if (ad != null) layer.Remove(ad); } catch (Exception) { }
                DanCI.BOQ.Core.Diagnostics.BoqLog.Error("Balayage d'apparition ignoré.", ex);
            }
        }

        private sealed class ScanAdorner : Adorner
        {
            public double Progress;
            public double Fade = 1;
            private readonly Color acc;

            public ScanAdorner(UIElement el) : base(el)
            {
                IsHitTestVisible = false;
                acc = (el as FrameworkElement)?.TryFindResource("Fx.AccentColor") is Color c ? c : Color.FromRgb(0x00, 0xE5, 0xFF);
            }

            protected override void OnRender(DrawingContext dc)
            {
                Size s = AdornedElement.RenderSize;
                if (s.Width < 10 || s.Height < 10 || Fade <= 0) return;
                double y = Progress * s.Height;
                byte f(double v) => (byte)Math.Max(0, Math.Min(255, v * Fade));
                var band = new LinearGradientBrush(Color.FromArgb(0, acc.R, acc.G, acc.B), Color.FromArgb(f(70), acc.R, acc.G, acc.B), 90);
                dc.DrawRectangle(band, null, new Rect(0, Math.Max(0, y - 34), s.Width, Math.Min(34, y)));
                var pen = new Pen(new LinearGradientBrush
                {
                    StartPoint = new Point(0, 0), EndPoint = new Point(1, 0),
                    GradientStops =
                    {
                        new GradientStop(Color.FromArgb(0, 0xE6, 0xFD, 0xFF), 0), new GradientStop(Color.FromArgb(f(255), 0xE6, 0xFD, 0xFF), 0.5),
                        new GradientStop(Color.FromArgb(0, 0xE6, 0xFD, 0xFF), 1)
                    }
                }, 1.6);
                dc.DrawLine(pen, new Point(0, y), new Point(s.Width, y));
                var tip = new SolidColorBrush(Color.FromArgb(f(255), acc.R, acc.G, acc.B));
                foreach (double x in new[] { 0.0, s.Width })
                {
                    var g = new StreamGeometry();
                    using (var c = g.Open())
                    {
                        c.BeginFigure(new Point(x, y - 5), true, true);
                        c.LineTo(new Point(x + 5, y), true, false);
                        c.LineTo(new Point(x, y + 5), true, false);
                        c.LineTo(new Point(x - 5, y), true, false);
                    }
                    dc.DrawGeometry(tip, null, g);
                }
            }
        }

        private static ControlTemplate FlatTemplate()
        {
            var t = new ControlTemplate(typeof(Button));
            var b = new FrameworkElementFactory(typeof(Border));
            b.SetValue(Border.BackgroundProperty, new SolidColorBrush(Color.FromArgb(1, 0, 0, 0)));
            b.SetValue(Border.PaddingProperty, new TemplateBindingExtension(Control.PaddingProperty));
            var p = new FrameworkElementFactory(typeof(ContentPresenter));
            p.SetValue(ContentPresenter.VerticalAlignmentProperty, VerticalAlignment.Center);
            b.AppendChild(p);
            t.VisualTree = b;
            return t;
        }

        private void Refresh()
        {
            // Numeros par chapitre : 1.1, 1.2, 2.1… (les sections masquees ne comptent pas).
            int chapter = int.MinValue, n = 0;
            foreach (Entry e in entries)
            {
                bool shown = e.Target.IsVisible || e.Target.Visibility == Visibility.Visible && !IsLoaded;
                e.Button.Visibility = shown ? Visibility.Visible : Visibility.Collapsed;
                if (!shown) continue;
                if (e.Chapter != chapter) { chapter = e.Chapter; n = 0; }
                e.Code.Text = e.Chapter + "." + (++n);
            }
            Dispatcher.BeginInvoke(new Action(() => Update(false)), System.Windows.Threading.DispatcherPriority.Loaded);
        }

        private List<Entry> Visible => entries.Where(e => e.Button.Visibility == Visibility.Visible).ToList();

        private double TopOf(FrameworkElement target)
        {
            if (scroll == null || !(scroll.Content is Visual content) || !target.IsVisible) return double.NaN;
            try { return target.TransformToAncestor(content).Transform(new Point(0, 0)).Y; }
            catch (InvalidOperationException) { return double.NaN; }
        }

        /// <summary>Section a l'ecran : la derniere dont le haut est passe sous le premier tiers de la vue.</summary>
        private void Update(bool animate)
        {
            try
            {
                List<Entry> list = Visible;
                if (scroll == null || list.Count == 0) { capsule.Opacity = cursor.Opacity = 0; position.Text = string.Empty; return; }
                double probe = scroll.VerticalOffset + Math.Min(160, scroll.ViewportHeight / 3);
                int idx = 0;
                for (int i = 0; i < list.Count; i++)
                {
                    double top = TopOf(list[i].Target);
                    if (!double.IsNaN(top) && top <= probe) idx = i;
                }
                if (scroll.ScrollableHeight > 0 && scroll.VerticalOffset >= scroll.ScrollableHeight - 2) idx = list.Count - 1;
                SetActive(list, idx, animate);
                UpdateProgress();
                CheckReveal();
            }
            catch (Exception ex) { DanCI.BOQ.Core.Diagnostics.BoqLog.Error("Sommaire du tableau de bord non mis à jour.", ex); }
        }

        private void UpdateProgress()
        {
            if (scroll == null) return;
            double f = scroll.ScrollableHeight <= 0 ? 1 : Math.Max(0, Math.Min(1, scroll.VerticalOffset / scroll.ScrollableHeight));
            progressFill.Width = progressTrack.Width * f;
        }

        private void SetActive(List<Entry> list, int idx, bool animate)
        {
            Entry a = list[idx];
            int abs = entries.IndexOf(a);
            bool changed = abs != active;
            active = abs;
            position.Text = (idx + 1) + " / " + list.Count;
            Paint();
            if (a.Button.ActualWidth <= 0) return;
            Point at;
            try { at = a.Button.TransformToAncestor(items).Transform(new Point(0, 0)); }
            catch (InvalidOperationException) { return; }
            double w = a.Button.ActualWidth, x = at.X;
            Canvas.SetTop(capsule, 5);
            Canvas.SetTop(cursor, 36);
            capsule.Opacity = 1;
            cursor.Opacity = 1;
            bool slide = animate && changed && !Calm;
            Move(capsuleAt, capsule, x, w, slide);
            Move(cursorAt, cursor, x + 12, Math.Max(10, w - 24), slide);
            // Garde l'entree active visible quand le sommaire deborde.
            if (changed) a.Button.BringIntoView();
        }

        private static void Move(TranslateTransform t, FrameworkElement el, double x, double w, bool slide)
        {
            if (!slide)
            {
                t.BeginAnimation(TranslateTransform.XProperty, null);
                el.BeginAnimation(WidthProperty, null);
                t.X = x;
                el.Width = w;
                return;
            }
            var ease = new CubicEase { EasingMode = EasingMode.EaseOut };
            var d = new Duration(TimeSpan.FromMilliseconds(320));
            t.BeginAnimation(TranslateTransform.XProperty, new DoubleAnimation(x, d) { EasingFunction = ease, FillBehavior = FillBehavior.HoldEnd });
            el.BeginAnimation(WidthProperty, new DoubleAnimation(w, d) { EasingFunction = ease, FillBehavior = FillBehavior.HoldEnd });
        }

        private void Paint()
        {
            bool classic = ThemeColors.IsClassic;
            Color acc = TryColor("Fx.AccentColor", Color.FromRgb(0x00, 0xE5, 0xFF));
            Color violet = Color.FromRgb(0x8B, 0x6C, 0xFF);
            Brush text = TryBrush("Fx.Text", Brushes.White);
            Brush muted = TryBrush("Fx.Muted", Brushes.Gray);
            heading.Foreground = text;
            heading.FontFamily = TryFont("Fx.Font.Title");
            diamond.Fill = new SolidColorBrush(acc);
            diamond.Effect = classic ? null : new System.Windows.Media.Effects.DropShadowEffect { Color = acc, BlurRadius = 8, ShadowDepth = 0, Opacity = 0.8 };
            foreach (object o in ((StackPanel)diamond.Parent).Children)
                if (o is Border sep) sep.Background = new SolidColorBrush(Color.FromArgb(classic ? (byte)90 : (byte)70, acc.R, acc.G, acc.B));
            foreach (object o in items.Children)
                if (o is Border cs && "chapter".Equals(cs.Tag)) cs.Background = new SolidColorBrush(Color.FromArgb(classic ? (byte)110 : (byte)90, violet.R, violet.G, violet.B));
            capsule.Background = new SolidColorBrush(Color.FromArgb(classic ? (byte)22 : (byte)30, acc.R, acc.G, acc.B));
            capsule.BorderBrush = new SolidColorBrush(Color.FromArgb(classic ? (byte)90 : (byte)110, acc.R, acc.G, acc.B));
            capsule.BorderThickness = new Thickness(1);
            cursor.Background = new LinearGradientBrush(acc, classic ? acc : violet, 0);
            cursor.Effect = classic ? null : new System.Windows.Media.Effects.DropShadowEffect { Color = acc, BlurRadius = 10, ShadowDepth = 0, Opacity = 0.9 };
            Canvas.SetTop(cursor, 36);
            position.Foreground = muted;
            position.FontFamily = TryFont("Fx.Font.Title");
            progressTrack.Background = new SolidColorBrush(Color.FromArgb(classic ? (byte)40 : (byte)50, acc.R, acc.G, acc.B));
            progressFill.Background = new LinearGradientBrush(acc, classic ? acc : violet, 0);
            for (int i = 0; i < entries.Count; i++)
            {
                bool on = i == active;
                Entry e = entries[i];
                e.Label.Foreground = on ? text : muted;
                e.Label.FontFamily = TryFont(on ? "Fx.Font.Title" : "Fx.Font.Body");
                e.Code.FontFamily = TryFont("Fx.Font.Title");
                e.Code.Foreground = new SolidColorBrush(Color.FromArgb(on ? (byte)255 : (byte)150, acc.R, acc.G, acc.B));
            }
        }

        private Color TryColor(string key, Color fallback) => TryFindResource(key) is Color c ? c : fallback;
        private Brush TryBrush(string key, Brush fallback) => TryFindResource(key) as Brush ?? fallback;
        private FontFamily TryFont(string key) => TryFindResource(key) as FontFamily ?? new FontFamily("Bahnschrift, Segoe UI");

        /// <summary>Defile en douceur jusqu'a la section, puis la verrouille (equerres).</summary>
        private void Navigate(Entry e)
        {
            if (scroll == null) return;
            double top = TopOf(e.Target);
            if (double.IsNaN(top)) return;
            double to = Math.Max(0, Math.Min(scroll.ScrollableHeight, top - 6));
            List<Entry> list = Visible;
            SetActive(list, Math.Max(0, list.IndexOf(e)), true);
            if (Calm || Math.Abs(to - scroll.VerticalOffset) < 1)
            {
                scroll.ScrollToVerticalOffset(to);
                LockOn(e.Target);
                return;
            }
            double from = scroll.VerticalOffset;
            DateTime start = DateTime.Now;
            double ms = Math.Min(700, 260 + Math.Abs(to - from) * 0.25);
            navigating = true;
            EventHandler tick = null;
            tick = (s, a) =>
            {
                double t = Math.Min(1, (DateTime.Now - start).TotalMilliseconds / ms);
                double k = 1 - Math.Pow(1 - t, 3);
                scroll.ScrollToVerticalOffset(from + (to - from) * k);
                if (t >= 1)
                {
                    CompositionTarget.Rendering -= tick;
                    navigating = false;
                    LockOn(e.Target);
                }
            };
            CompositionTarget.Rendering += tick;
        }

        private static void LockOn(FrameworkElement target)
        {
            try
            {
                AdornerLayer layer = AdornerLayer.GetAdornerLayer(target);
                if (layer == null) return;
                var ad = new LockOnAdorner(target);
                layer.Add(ad);
                ad.Play(() => layer.Remove(ad));
            }
            catch (Exception ex) { DanCI.BOQ.Core.Diagnostics.BoqLog.Error("Repère de section non affiché.", ex); }
        }

        /// <summary>Quatre equerres qui se resserrent sur la section atteinte, puis s'eteignent (0,9 s).</summary>
        private sealed class LockOnAdorner : Adorner
        {
            private double t;
            private readonly Color acc;

            public LockOnAdorner(UIElement el) : base(el)
            {
                IsHitTestVisible = false;
                acc = (el as FrameworkElement)?.TryFindResource("Fx.AccentColor") is Color c ? c : Color.FromRgb(0x00, 0xE5, 0xFF);
            }

            public void Play(Action done)
            {
                if (Calm) { t = 0.6; InvalidateVisual(); }
                DateTime start = DateTime.Now;
                EventHandler tick = null;
                tick = (s, a) =>
                {
                    t = Math.Min(1, (DateTime.Now - start).TotalMilliseconds / 900);
                    InvalidateVisual();
                    if (t >= 1) { CompositionTarget.Rendering -= tick; done(); }
                };
                CompositionTarget.Rendering += tick;
            }

            protected override void OnRender(DrawingContext dc)
            {
                Size s = AdornedElement.RenderSize;
                if (s.Width < 20 || s.Height < 20) return;
                double close = Math.Min(1, t / 0.45);
                close = 1 - Math.Pow(1 - close, 3);
                double gap = 18 * (1 - close) - 2;
                double fade = t < 0.55 ? 1 : Math.Max(0, 1 - (t - 0.55) / 0.45);
                byte alpha = (byte)(230 * fade);
                var pen = new Pen(new SolidColorBrush(Color.FromArgb(alpha, acc.R, acc.G, acc.B)), 2) { StartLineCap = PenLineCap.Square, EndLineCap = PenLineCap.Square };
                double L = Math.Min(26, Math.Min(s.Width, s.Height) / 4);
                double l = -gap, r = s.Width + gap, tp = -gap, b = s.Height + gap;
                void Corner(double x, double y, double dx, double dy)
                {
                    dc.DrawLine(pen, new Point(x, y), new Point(x + dx * L, y));
                    dc.DrawLine(pen, new Point(x, y), new Point(x, y + dy * L));
                }
                Corner(l, tp, 1, 1);
                Corner(r, tp, -1, 1);
                Corner(l, b, 1, -1);
                Corner(r, b, -1, -1);
                // Voile tres leger sur la section pendant le verrouillage.
                dc.DrawRectangle(new SolidColorBrush(Color.FromArgb((byte)(22 * fade), acc.R, acc.G, acc.B)), null, new Rect(s));
            }
        }
    }
}

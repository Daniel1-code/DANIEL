using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Windows;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using DanCI.BOQ.Core.Dashboard;

namespace DanCI.BOQ.UI.Views.Charts
{
    /// <summary>
    /// Base des visuels du tableau de bord (0.121.0) : dessin direct (OnRender), animation d'apparition
    /// (Progress 0 -> 1) a chaque nouvelle analyse, texte en Segoe UI. Le tableau de bord reste sombre
    /// dans les deux themes : couleurs claires sur fond nuit. Aucune valeur n'est inventee : si la donnee
    /// manque, le visuel l'ecrit.
    /// </summary>
    public abstract class DashChart : FrameworkElement
    {
        protected static readonly CultureInfo Fr = CultureInfo.GetCultureInfo("fr-FR");
        protected static readonly Brush Ink = Frozen("#FFE6F1FF");
        protected static readonly Brush Sub = Frozen("#FF9FB4D4");
        protected static readonly Brush Faint = Frozen("#33FFFFFF");
        protected static readonly Brush Grid = Frozen("#1AFFFFFF");
        protected static readonly Color[] Palette =
        {
            Col("#FF22E4FF"), Col("#FF8B6CFF"), Col("#FFFF8A00"), Col("#FF38E0A0"), Col("#FFFF4FA3"), Col("#FFFFC233"), Col("#FF4F8BFF")
        };

        public static readonly DependencyProperty VisualsProperty = DependencyProperty.Register(nameof(Visuals), typeof(DashboardVisuals), typeof(DashChart),
            new FrameworkPropertyMetadata(null, FrameworkPropertyMetadataOptions.AffectsRender, (d, e) => ((DashChart)d).OnVisualsChanged()));

        public static readonly DependencyProperty ProgressProperty = DependencyProperty.Register(nameof(Progress), typeof(double), typeof(DashChart),
            new FrameworkPropertyMetadata(1.0, FrameworkPropertyMetadataOptions.AffectsRender));

        public DashboardVisuals Visuals
        {
            get => (DashboardVisuals)GetValue(VisualsProperty);
            set => SetValue(VisualsProperty, value);
        }

        /// <summary>Avancement de l'animation d'apparition (0 = rien, 1 = complet).</summary>
        public double Progress
        {
            get => (double)GetValue(ProgressProperty);
            set => SetValue(ProgressProperty, value);
        }

        protected DashChart()
        {
            SnapsToDevicePixels = true;
            Loaded += (s, e) => Animate();
            IsVisibleChanged += (s, e) => { if (IsVisible) Animate(); };
        }

        protected virtual double AnimationSeconds => 1.2;

        private bool renderFailed;

        /// <summary>Dessin du visuel. Appele par OnRender a travers un garde-fou.</summary>
        protected abstract void Render(DrawingContext dc);

        /// <summary>
        /// Garde-fou (0.122.1) : le visuel est dessine dans un DrawingGroup a part ; si le dessin echoue,
        /// rien de partiel n'est affiche, l'erreur est journalisee une fois et un message la remplace.
        /// Une erreur de dessin ne doit jamais fermer Revit.
        /// </summary>
        protected sealed override void OnRender(DrawingContext dc)
        {
            var group = new DrawingGroup();
            try
            {
                using (DrawingContext inner = group.Open()) Render(inner);
            }
            catch (Exception ex)
            {
                if (!renderFailed) DanCI.BOQ.Core.Diagnostics.BoqLog.Error("Visuel du tableau de bord non dessiné (" + GetType().Name + ").", ex);
                renderFailed = true;
                dc.DrawRectangle(Brushes.Transparent, null, new Rect(0, 0, Math.Max(0, ActualWidth), Math.Max(0, ActualHeight)));
                try { Empty(dc, "Ce visuel n'a pas pu être dessiné (détail dans le journal DanCI). Les chiffres restent justes dans les autres onglets."); }
                catch (Exception) { /* message non affichable : zone laissee vide */ }
                return;
            }
            // Un point NaN ou infini envoye au moteur d'affichage peut le faire tomber (et Revit avec) :
            // dans ce cas le dessin n'est pas transmis.
            Rect bounds = group.Bounds;
            if (!bounds.IsEmpty && (double.IsNaN(bounds.X) || double.IsNaN(bounds.Y) || double.IsNaN(bounds.Width) || double.IsNaN(bounds.Height) ||
                                    double.IsInfinity(bounds.X) || double.IsInfinity(bounds.Y) || double.IsInfinity(bounds.Width) || double.IsInfinity(bounds.Height)))
            {
                if (!renderFailed) DanCI.BOQ.Core.Diagnostics.BoqLog.Warn("Visuel du tableau de bord non affiché (" + GetType().Name + ") : coordonnées invalides.");
                renderFailed = true;
                try { Empty(dc, "Ce visuel n'a pas pu être dessiné (détail dans le journal DanCI). Les chiffres restent justes dans les autres onglets."); }
                catch (Exception) { }
                return;
            }
            dc.DrawDrawing(group);
        }

        private void OnVisualsChanged() => Animate();

        /// <summary>Rejoue l'apparition (sauf si Windows demande de reduire les animations).</summary>
        public void Animate()
        {
            if (!DanciEmblem.AnimationsAllowed || !IsVisible)
            {
                BeginAnimation(ProgressProperty, null);
                Progress = 1.0;
                return;
            }
            BeginAnimation(ProgressProperty, new DoubleAnimation(0, 1, new Duration(TimeSpan.FromSeconds(AnimationSeconds)))
            {
                EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut }
            });
        }

        protected FormattedText Text(string s, double size, Brush brush, bool bold = false, double maxWidth = 0)
        {
            var t = new FormattedText(s ?? string.Empty, Fr, FlowDirection.LeftToRight,
                new Typeface(new FontFamily("Segoe UI"), FontStyles.Normal, bold ? FontWeights.SemiBold : FontWeights.Normal, FontStretches.Normal),
                size, brush, VisualTreeHelper.GetDpi(this).PixelsPerDip);
            if (maxWidth > 0)
            {
                t.MaxTextWidth = maxWidth;
                t.MaxLineCount = 1;
                t.Trimming = TextTrimming.CharacterEllipsis;
            }
            return t;
        }

        /// <summary>Message centre quand la donnee manque.</summary>
        protected void Empty(DrawingContext dc, string message)
        {
            FormattedText t = Text(message, 12, Sub);
            t.MaxTextWidth = Math.Max(40, ActualWidth - 24);
            t.TextAlignment = TextAlignment.Center;
            dc.DrawText(t, new Point(12, Math.Max(0, (ActualHeight - t.Height) / 2)));
        }

        protected static string Money(decimal v) => v.ToString("N0", Fr);

        protected static Color Col(string hex) => (Color)ColorConverter.ConvertFromString(hex);

        protected static Brush Frozen(string hex) => Freeze(new SolidColorBrush(Col(hex)));

        protected static Brush Brush(Color c, byte alpha = 255) => Freeze(new SolidColorBrush(Color.FromArgb(alpha, c.R, c.G, c.B)));

        protected static T Freeze<T>(T f) where T : Freezable
        {
            f.Freeze();
            return f;
        }

        /// <summary>Melange de deux couleurs (t entre 0 et 1).</summary>
        protected static Color Mix(Color a, Color b, double t)
        {
            t = Math.Max(0, Math.Min(1, t));
            return Color.FromArgb(255, (byte)(a.R + (b.R - a.R) * t), (byte)(a.G + (b.G - a.G) * t), (byte)(a.B + (b.B - a.B) * t));
        }

        protected static double Clamp01(double v) => v < 0 ? 0 : v > 1 ? 1 : v;
    }

    /// <summary>
    /// Batiment eclate : un etage par niveau (du bas vers le haut), separes les uns des autres. Survol =
    /// l'etage s'allume et la fiche du niveau s'affiche a droite ; clic = ouvrir le niveau (LevelCommand).
    /// Un rayon lumineux balaye doucement les etages.
    /// </summary>
    public sealed class ExplodedBuilding : DashChart
    {
        public static readonly DependencyProperty LevelCommandProperty = DependencyProperty.Register(nameof(LevelCommand), typeof(ICommand), typeof(ExplodedBuilding));

        private static readonly DependencyProperty ScanProperty = DependencyProperty.Register("Scan", typeof(double), typeof(ExplodedBuilding),
            new FrameworkPropertyMetadata(0.0, FrameworkPropertyMetadataOptions.AffectsRender));

        /// <summary>Commande appelee avec le nom du niveau clique.</summary>
        public ICommand LevelCommand
        {
            get => (ICommand)GetValue(LevelCommandProperty);
            set => SetValue(LevelCommandProperty, value);
        }

        public static readonly DependencyProperty ShowCardProperty = DependencyProperty.Register(nameof(ShowCard), typeof(bool), typeof(ExplodedBuilding),
            new FrameworkPropertyMetadata(true, FrameworkPropertyMetadataOptions.AffectsRender));

        /// <summary>Fiche du niveau dessinee a droite (faux quand la fiche est affichee a cote, dans la fenetre).</summary>
        public bool ShowCard
        {
            get => (bool)GetValue(ShowCardProperty);
            set => SetValue(ShowCardProperty, value);
        }

        public static readonly DependencyProperty SelectedLevelProperty = DependencyProperty.Register(nameof(SelectedLevel), typeof(string), typeof(ExplodedBuilding),
            new FrameworkPropertyMetadata(null, FrameworkPropertyMetadataOptions.AffectsRender | FrameworkPropertyMetadataOptions.BindsTwoWayByDefault));

        /// <summary>Niveau mis en avant (nom Revit) : mis a jour au survol, relu par la fiche du niveau.</summary>
        public string SelectedLevel
        {
            get => (string)GetValue(SelectedLevelProperty);
            set => SetValue(SelectedLevelProperty, value);
        }

        public static readonly DependencyProperty BuildProgressProperty = DependencyProperty.Register(nameof(BuildProgress), typeof(double[]), typeof(ExplodedBuilding),
            new FrameworkPropertyMetadata(null, FrameworkPropertyMetadataOptions.AffectsRender));

        /// <summary>Simulation 4D : avancement (0..1) de chaque niveau ; null = batiment complet.</summary>
        public double[] BuildProgress
        {
            get => (double[])GetValue(BuildProgressProperty);
            set => SetValue(BuildProgressProperty, value);
        }

        private readonly List<(Geometry Shape, int Index)> hits = new List<(Geometry, int)>();
        private int hover = -1;
        private static readonly Color Bottom = Col("#FF22E4FF"), Middle = Col("#FF8B6CFF"), Top = Col("#FFFF8A00");

        protected override double AnimationSeconds => 1.6;

        public ExplodedBuilding()
        {
            Cursor = Cursors.Hand;
            MinHeight = 260;
            IsVisibleChanged += (s, e) => Scan(IsVisible);
            Loaded += (s, e) => Scan(IsVisible);
            Unloaded += (s, e) => Scan(false);
            ToolTip = "Survolez un étage pour voir son détail ; cliquez pour l'ouvrir dans l'onglet Niveaux.";
        }

        private void Scan(bool on)
        {
            if (!on || !DanciEmblem.AnimationsAllowed)
            {
                BeginAnimation(ScanProperty, null);
                return;
            }
            BeginAnimation(ScanProperty, new DoubleAnimation(0, 1, new Duration(TimeSpan.FromSeconds(4.5))) { RepeatBehavior = RepeatBehavior.Forever });
        }

        private Color ColorAt(int i, int n)
        {
            double t = n <= 1 ? 0 : (double)i / (n - 1);
            return t < 0.5 ? Mix(Bottom, Middle, t * 2) : Mix(Middle, Top, (t - 0.5) * 2);
        }

        protected override void Render(DrawingContext dc)
        {
            hits.Clear();
            double W = ActualWidth, H = ActualHeight;
            dc.DrawRectangle(Brushes.Transparent, null, new Rect(0, 0, W, H)); // toute la surface reagit a la souris
            DashboardVisuals v = Visuals;
            if (v == null || !v.HasLevels)
            {
                Empty(dc, "Lancez l'analyse : le bâtiment se construit étage par étage à partir du métré par niveau.");
                return;
            }

            List<LevelSlab> levels = v.Levels;
            int n = levels.Count;
            double cardW = ShowCard && W >= 620 ? 250 : 0;         // fiche du niveau a droite si la place le permet
            double labelW = Math.Min(190, Math.Max(120, W * 0.26)); // noms des niveaux a gauche
            double drawW = W - cardW - labelW - 16;
            double cx = labelW + drawW / 2;
            double bottomPad = v.Unassigned != null ? 30 : 12;
            // Demi-largeur du losange : la pile (etages epais, legerement ecartes) tient dans la hauteur.
            // Hauteur totale = half/2 + (n-1)*step + thick + half/2, avec step = 0,55 half et thick = 0,6 step.
            double half = Math.Max(24, Math.Min(Math.Min(drawW / 2 - 6, 150), (H - bottomPad - 24) / (1.33 + 0.55 * (n - 1))));
            double step = half * 0.55;
            double thick = Math.Max(6, Math.Min(44, step * 0.6));
            step = Math.Max(step, thick + 4);
            double baseY = H - bottomPad - half / 2 - thick;

            // Ombre au sol
            dc.DrawEllipse(Freeze(new RadialGradientBrush(Color.FromArgb(90, 34, 228, 255), Color.FromArgb(0, 34, 228, 255))), null,
                new Point(cx, baseY + half / 2 + thick + 2), half * 1.15, half * 0.32);

            int chosen = SelectedLevel == null ? -1 : levels.FindIndex(l => l.Level == SelectedLevel);
            int selected = hover >= 0 ? hover : chosen >= 0 ? chosen : IndexOfLargest(levels);
            double[] build = BuildProgress;
            double p = Progress;
            double scan = (double)GetValue(ScanProperty);
            for (int i = 0; i < n; i++)
            {
                // Chaque etage tombe a son tour.
                double local = Clamp01(p * (n + 1.2) - i * 0.9);
                if (local <= 0) continue;
                double y = baseY - i * step - (1 - local) * 40;
                Color c = ColorAt(i, n);
                bool lit = i == selected;
                // Simulation 4D : un niveau pas encore construit est fantome, un niveau en cours est a moitie plein.
                double bp = build == null || i >= build.Length || double.IsNaN(build[i]) ? 1 : Clamp01(build[i]);
                double ghost = 0.16 + 0.84 * bp;
                local *= ghost;
                byte a = (byte)(255 * local);

                var top = new StreamGeometry();
                using (StreamGeometryContext g = top.Open())
                {
                    g.BeginFigure(new Point(cx - half, y), true, true);
                    g.PolyLineTo(new[] { new Point(cx, y - half / 2), new Point(cx + half, y), new Point(cx, y + half / 2) }, true, true);
                }
                top.Freeze();
                var left = Quad(new Point(cx - half, y), new Point(cx, y + half / 2), new Point(cx, y + half / 2 + thick), new Point(cx - half, y + thick));
                var right = Quad(new Point(cx, y + half / 2), new Point(cx + half, y), new Point(cx + half, y + thick), new Point(cx, y + half / 2 + thick));

                if (lit)
                {
                    dc.DrawEllipse(Freeze(new RadialGradientBrush(Color.FromArgb((byte)(110 * local), c.R, c.G, c.B), Color.FromArgb(0, c.R, c.G, c.B))), null,
                        new Point(cx, y + thick / 2), half * 1.35, half * 0.75);
                }
                byte topAlpha = (byte)((lit ? 235 : 150) * local);
                var topFill = new LinearGradientBrush(Color.FromArgb(topAlpha, c.R, c.G, c.B), Color.FromArgb((byte)(topAlpha * 0.55), c.R, c.G, c.B), 0);
                dc.DrawGeometry(Freeze(topFill), new Pen(Brush(Colors.White, (byte)((lit ? 200 : 70) * local)), lit ? 1.4 : 0.8), top);
                dc.DrawGeometry(Brush(Mix(c, Colors.Black, 0.45), (byte)(a * 0.95)), null, left);
                dc.DrawGeometry(Brush(Mix(c, Colors.Black, 0.65), (byte)(a * 0.95)), null, right);
                if (thick >= 12) DrawWindows(dc, cx, y, half, thick, c, lit, local);
                if (bp < 1)
                {
                    // Contour du niveau a construire (pointilles) ; orange = en chantier cette semaine.
                    Color edge = bp > 0 ? Col("#FFFF8A00") : Colors.White;
                    dc.DrawGeometry(null, new Pen(Brush(edge, (byte)(bp > 0 ? 220 : 110)), 1.1) { DashStyle = DashStyles.Dash }, top);
                }

                // Part du niveau : un petit « bloc » dessine sur la dalle, proportionnel au montant.
                double share = (double)levels[i].Share;
                if (share > 0)
                {
                    double s = Math.Max(0.12, Math.Sqrt(share)) * half * 0.8 * local;
                    var core = new StreamGeometry();
                    using (StreamGeometryContext g = core.Open())
                    {
                        g.BeginFigure(new Point(cx - s, y), true, true);
                        g.PolyLineTo(new[] { new Point(cx, y - s / 2), new Point(cx + s, y), new Point(cx, y + s / 2) }, true, true);
                    }
                    core.Freeze();
                    dc.DrawGeometry(Brush(Colors.White, (byte)(lit ? 90 : 45)), null, core);
                }

                // Rayon de balayage
                double scanY = baseY + half / 2 - scan * (n * step + half);
                if (Math.Abs(scanY - y) < step / 2 && DanciEmblem.AnimationsAllowed)
                {
                    dc.DrawGeometry(null, new Pen(Brush(Colors.White, (byte)(140 * local)), 1.2), top);
                }

                // Etiquette a gauche : nom du niveau, montant et part
                var name = Text(levels[i].Label, 11.5, lit ? Brush(c) : Ink, lit, labelW - 14);
                var amount = Text(Money(levels[i].Amount) + " " + v.Currency + " · " + (levels[i].Share * 100m).ToString("0", Fr) + " %" +
                                  (levels[i].IsComplete ? string.Empty : " *"), 10, Sub, false, labelW - 14);
                dc.PushOpacity(local);
                dc.DrawText(name, new Point(4, y - name.Height + 3));
                dc.DrawText(amount, new Point(4, y + 3));
                dc.DrawLine(new Pen(Brush(c, (byte)(lit ? 200 : 70)), 1) { DashStyle = DashStyles.Dot }, new Point(Math.Min(labelW - 8, 8 + Math.Max(name.Width, amount.Width)), y + 2), new Point(cx - half - 4, y + 2));
                dc.Pop();

                var hit = new GeometryGroup();
                hit.Children.Add(top);
                hit.Children.Add(left);
                hit.Children.Add(right);
                hit.Children.Add(new RectangleGeometry(new Rect(0, y - 16, labelW, 32)));
                hit.Freeze();
                hits.Add((hit, i));
            }

            if (v.Unassigned != null)
            {
                dc.DrawText(Text("Sans niveau / forfaits : " + Money(v.Unassigned.Amount) + " " + v.Currency, 10, Sub, false, labelW + drawW),
                    new Point(4, H - 18));
            }

            if (cardW > 0 && selected >= 0 && selected < n) DrawCard(dc, levels[selected], ColorAt(selected, n), W - cardW, cardW, H, v.Currency);
        }

        private void DrawCard(DrawingContext dc, LevelSlab s, Color c, double x, double w, double H, string currency)
        {
            double h = Math.Min(H - 8, 236);
            var r = new Rect(x + 4, Math.Max(4, (H - h) / 2), w - 8, h);
            dc.DrawRoundedRectangle(Brush(Col("#FF0B1A36"), 235), new Pen(Brush(c, 160), 1), r, 10, 10);
            dc.DrawRectangle(Brush(c), null, new Rect(r.X + 12, r.Y, 48, 3));
            double y = r.Y + 10, left = r.X + 12, inner = r.Width - 24;
            dc.DrawText(Text("NIVEAU", 9.5, Sub, true), new Point(left, y)); y += 14;
            var title = Text(s.Label, 14, Brush(c), true, inner);
            dc.DrawText(title, new Point(left, y)); y += title.Height + 2;
            var amount = Text(Money(s.Amount) + " " + currency + " HT", 18, Ink, false, inner);
            dc.DrawText(amount, new Point(left, y)); y += amount.Height + 4;
            dc.DrawRoundedRectangle(Faint, null, new Rect(left, y, inner, 5), 2.5, 2.5);
            dc.DrawRoundedRectangle(Brush(c), null, new Rect(left, y, inner * Clamp01((double)s.Share) * Progress, 5), 2.5, 2.5);
            y += 9;
            dc.DrawText(Text((s.Share * 100m).ToString("0.0", Fr) + " % du devis · " + s.ElementCount + " élément(s) · " + s.ArticleCount + " article(s)", 10, Sub, false, inner), new Point(left, y));
            y += 16;
            dc.DrawText(Text("Béton (lots 02-03) : " + (s.ConcreteM3 > 0m ? s.ConcreteM3.ToString("N1", Fr) + " m³ nets" : "aucun"), 10.5, Ink, false, inner), new Point(left, y));
            y += 18;
            if (s.TopLots.Count > 0)
            {
                dc.DrawText(Text("LOTS PRINCIPAUX", 9.5, Sub, true), new Point(left, y)); y += 14;
                foreach (var l in s.TopLots)
                {
                    var amt = Text(Money(l.Amount), 10, Ink);
                    dc.DrawText(amt, new Point(left + inner - amt.Width, y));
                    dc.DrawText(Text(l.Code + " " + l.Designation, 10, Sub, false, inner - amt.Width - 8), new Point(left, y));
                    y += 15;
                }
            }
            if (!s.IsComplete && y < r.Bottom - 30)
            {
                dc.DrawText(Text("* des articles de ce niveau n'ont pas de prix", 9.5, Brush(Col("#FFFFC233")), false, inner), new Point(left, y + 2));
            }
            dc.DrawText(Text("Cliquer pour ouvrir l'onglet Niveaux ›", 9.5, Brush(c), false, inner), new Point(left, r.Bottom - 18));
        }

        private static int IndexOfLargest(List<LevelSlab> levels)
        {
            int best = 0;
            for (int i = 1; i < levels.Count; i++) if (levels[i].Amount > levels[best].Amount) best = i;
            return best;
        }

        private static Geometry Quad(Point a, Point b, Point c, Point d)
        {
            var g = new StreamGeometry();
            using (StreamGeometryContext ctx = g.Open())
            {
                ctx.BeginFigure(a, true, true);
                ctx.PolyLineTo(new[] { b, c, d }, true, true);
            }
            g.Freeze();
            return g;
        }

        private int HitIndex(Point p)
        {
            // Le dernier dessine (etage du haut) est devant : on cherche du haut vers le bas.
            for (int k = hits.Count - 1; k >= 0; k--) if (hits[k].Shape.FillContains(p)) return hits[k].Index;
            return -1;
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);
            int i;
            try { i = HitIndex(e.GetPosition(this)); }
            catch (Exception) { i = -1; }
            if (i != hover)
            {
                hover = i;
                try
                {
                    DashboardVisuals v = Visuals;
                    if (i >= 0 && v != null && i < v.Levels.Count) SetCurrentValue(SelectedLevelProperty, v.Levels[i].Level);
                }
                catch (Exception ex) { DanCI.BOQ.Core.Diagnostics.BoqLog.Warn("Fiche du niveau non mise à jour : " + ex.Message); }
                InvalidateVisual();
            }
        }

        /// <summary>Fenetres sur les deux faces visibles de l'etage (bandeaux lumineux).</summary>
        private static void DrawWindows(DrawingContext dc, double cx, double y, double half, double thick, Color c, bool lit, double local)
        {
            int m = Math.Max(2, Math.Min(7, (int)(half / 24)));
            double t0 = y + thick * 0.3, t1 = y + thick * 0.72;
            Brush glass = Brush(Mix(c, Colors.White, lit ? 0.75 : 0.5), (byte)((lit ? 220 : 130) * local));
            for (int j = 0; j < m; j++)
            {
                double u0 = (j + 0.22) / m, u1 = (j + 0.78) / m;
                // Face gauche : de (cx - half, y) vers (cx, y + half/2)
                Point l0 = new Point(cx - half + u0 * half, u0 * half / 2), l1 = new Point(cx - half + u1 * half, u1 * half / 2);
                dc.DrawGeometry(glass, null, Quad(new Point(l0.X, t0 + l0.Y), new Point(l1.X, t0 + l1.Y), new Point(l1.X, t1 + l1.Y), new Point(l0.X, t1 + l0.Y)));
                // Face droite : de (cx, y + half/2) vers (cx + half, y)
                Point r0 = new Point(cx + u0 * half, half / 2 - u0 * half / 2), r1 = new Point(cx + u1 * half, half / 2 - u1 * half / 2);
                dc.DrawGeometry(glass, null, Quad(new Point(r0.X, t0 + r0.Y), new Point(r1.X, t0 + r1.Y), new Point(r1.X, t1 + r1.Y), new Point(r0.X, t1 + r0.Y)));
            }
        }

        protected override void OnMouseLeave(MouseEventArgs e)
        {
            base.OnMouseLeave(e);
            if (hover != -1)
            {
                hover = -1;
                InvalidateVisual();
            }
        }

        protected override void OnMouseLeftButtonUp(MouseButtonEventArgs e)
        {
            base.OnMouseLeftButtonUp(e);
            try
            {
                int i = HitIndex(e.GetPosition(this));
                DashboardVisuals v = Visuals;
                if (i < 0 || v == null || i >= v.Levels.Count) return;
                string level = v.Levels[i].Level;
                if (LevelCommand?.CanExecute(level) == true) LevelCommand.Execute(level);
            }
            catch (Exception ex) { DanCI.BOQ.Core.Diagnostics.BoqLog.Error("Clic sur un étage du bâtiment.", ex); }
        }
    }

    /// <summary>Anneaux concentriques : un anneau par corps d'etat, longueur = part du montant.</summary>
    public sealed class TradeRingsChart : DashChart
    {
        protected override void Render(DrawingContext dc)
        {
            DashboardVisuals v = Visuals;
            if (v == null || !v.HasTrades)
            {
                Empty(dc, "Aucun article par corps d'état pour l'instant.");
                return;
            }
            double W = ActualWidth, H = ActualHeight;
            double R = Math.Max(30, Math.Min(H / 2 - 6, W * 0.24));
            var center = new Point(R + 8, H / 2);
            List<TradeRing> trades = v.Trades.Take(5).ToList();
            double ringW = Math.Max(5, Math.Min(12, R / (trades.Count * 1.6 + 1)));
            bool anyAmount = trades.Any(t => t.Amount > 0m);
            int maxArticles = trades.Max(t => t.ArticleCount);
            for (int i = 0; i < trades.Count; i++)
            {
                double r = R - i * ringW * 1.55 - ringW / 2;
                if (r <= 4) break;
                Color c = Palette[i % Palette.Length];
                dc.DrawEllipse(null, new Pen(Faint, ringW), center, r, r);
                // Sans prix : la longueur suit le nombre d'articles (et la legende le dit).
                double share = anyAmount ? (double)trades[i].Share : (double)trades[i].ArticleCount / Math.Max(1, maxArticles);
                double sweep = Clamp01(share) * 359.9 * Progress;
                if (sweep > 0.5) dc.DrawGeometry(null, new Pen(Brush(c), ringW) { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round }, Arc(center, r, sweep));
            }
            int total = trades.Sum(t => t.ArticleCount);
            var big = Text(total.ToString("N0", Fr), 16, Ink, true);
            dc.DrawText(big, new Point(center.X - big.Width / 2, center.Y - big.Height / 2 - 5));
            var lbl = Text("articles", 9, Sub);
            dc.DrawText(lbl, new Point(center.X - lbl.Width / 2, center.Y + 6));

            double x = center.X + R + 14, lw = W - x - 4, rowH = Math.Min(30, (H - 8) / trades.Count), y = (H - rowH * trades.Count) / 2;
            if (lw < 60) return;
            for (int i = 0; i < trades.Count; i++)
            {
                Color c = Palette[i % Palette.Length];
                dc.DrawRoundedRectangle(Brush(c), null, new Rect(x, y + 4, 8, 8), 2, 2);
                dc.DrawText(Text(trades[i].Trade, 11, Ink, true, lw - 14), new Point(x + 14, y));
                string detail = trades[i].ArticleCount + " article(s)" + (anyAmount ? " · " + Money(trades[i].Amount) + " " + v.Currency + " · " + (trades[i].Share * 100m).ToString("0", Fr) + " %" : " · sans prix");
                dc.DrawText(Text(detail, 9.5, Sub, false, lw - 14), new Point(x + 14, y + 14));
                y += rowH;
            }
        }

        private static Geometry Arc(Point c, double r, double sweepDeg)
        {
            double a0 = -90 * Math.PI / 180, a1 = (sweepDeg - 90) * Math.PI / 180;
            var g = new StreamGeometry();
            using (StreamGeometryContext ctx = g.Open())
            {
                ctx.BeginFigure(new Point(c.X + r * Math.Cos(a0), c.Y + r * Math.Sin(a0)), false, false);
                ctx.ArcTo(new Point(c.X + r * Math.Cos(a1), c.Y + r * Math.Sin(a1)), new Size(r, r), 0, sweepDeg > 180, SweepDirection.Clockwise, true, false);
            }
            g.Freeze();
            return g;
        }
    }

    /// <summary>Courbe en S : montant cumule du planning, mois par mois (repere « aujourd'hui »).</summary>
    public sealed class SCurveChart : DashChart
    {
        protected override void Render(DrawingContext dc)
        {
            DashboardVisuals v = Visuals;
            if (v != null && v.HasWeeks)
            {
                RenderWeeks(dc, v);
                return;
            }
            if (v == null || !v.HasSCurve)
            {
                Empty(dc, "Pas encore de planning chiffré : la courbe en S apparaît quand le planning a des tâches et des prix.");
                return;
            }
            double W = ActualWidth, H = ActualHeight;
            const double L = 34, B = 18, T = 8, Rm = 8;
            double pw = W - L - Rm, ph = H - B - T;
            if (pw < 40 || ph < 30) return;
            for (int k = 0; k <= 4; k++)
            {
                double gy = T + ph * (1 - k / 4.0);
                dc.DrawLine(new Pen(Grid, 1), new Point(L, gy), new Point(L + pw, gy));
                var t = Text((k * 25) + " %", 9, Sub);
                dc.DrawText(t, new Point(L - t.Width - 4, gy - t.Height / 2));
            }
            var pts = new List<Point> { new Point(L, T + ph) };
            int n = v.SCurve.Count;
            for (int i = 0; i < n; i++)
            {
                double x = L + pw * (i + 1) / n;
                pts.Add(new Point(x, T + ph * (1 - (double)v.SCurve[i].CumulativeShare)));
            }
            // Revelation de gauche a droite
            dc.PushClip(new RectangleGeometry(new Rect(0, 0, L + pw * Progress + 1, H)));
            var area = new StreamGeometry();
            using (StreamGeometryContext g = area.Open())
            {
                g.BeginFigure(new Point(L, T + ph), true, true);
                g.PolyLineTo(pts, true, true);
                g.LineTo(new Point(L + pw, T + ph), true, true);
            }
            area.Freeze();
            dc.DrawGeometry(Freeze(new LinearGradientBrush(Color.FromArgb(110, 139, 108, 255), Color.FromArgb(0, 34, 228, 255), 90)), null, area);
            var line = new StreamGeometry();
            using (StreamGeometryContext g = line.Open())
            {
                g.BeginFigure(pts[0], false, false);
                g.PolyLineTo(pts.Skip(1).ToList(), true, true);
            }
            line.Freeze();
            dc.DrawGeometry(null, new Pen(Freeze(new LinearGradientBrush(Col("#FF22E4FF"), Col("#FFFF8A00"), 0)), 2.2) { LineJoin = PenLineJoin.Round }, line);
            dc.Pop();

            // Repere « aujourd'hui » s'il tombe dans le planning
            DateTime today = DateTime.Today, first = v.SCurve[0].Month, last = v.SCurve[n - 1].Month.AddMonths(1);
            if (today >= first && today < last)
            {
                double f = (today - first).TotalDays / Math.Max(1, (last - first).TotalDays);
                double x = L + pw * f;
                dc.DrawLine(new Pen(Brush(Col("#FFFFC233"), 200), 1) { DashStyle = DashStyles.Dash }, new Point(x, T), new Point(x, T + ph));
                dc.DrawText(Text("aujourd'hui", 9, Brush(Col("#FFFFC233"))), new Point(Math.Min(x + 3, W - 60), T));
            }
            var a = Text(first.ToString("MMM yy", Fr), 9, Sub);
            dc.DrawText(a, new Point(L, H - a.Height));
            var z = Text(v.SCurve[n - 1].Month.ToString("MMM yy", Fr), 9, Sub);
            dc.DrawText(z, new Point(L + pw - z.Width, H - z.Height));
            var tot = Text(Money(v.SCurve[n - 1].Cumulative) + " " + v.Currency, 10, Ink, true);
            dc.DrawText(tot, new Point(L + pw - tot.Width, T + 2));
        }

        private void RenderWeeks(DrawingContext dc, DashboardVisuals v)
        {
            double W = ActualWidth, H = ActualHeight;
            const double L = 36, B = 18, T = 10, Rm = 10;
            double pw = W - L - Rm, ph = H - B - T;
            if (pw < 40 || ph < 30) return;
            for (int k = 0; k <= 4; k++)
            {
                double gy = T + ph * (1 - k / 4.0);
                dc.DrawLine(new Pen(Grid, 1), new Point(L, gy), new Point(L + pw, gy));
                var t = Text((k * 25) + " %", 9, Sub);
                dc.DrawText(t, new Point(L - t.Width - 4, gy - t.Height / 2));
            }
            int n = v.Weeks.Count;
            double X(int w) => L + pw * (w + 1) / n;
            double Y(double share) => T + ph * (1 - Clamp01(share));
            var pts = new List<Point> { new Point(L, T + ph) };
            for (int w = 0; w < n; w++) pts.Add(new Point(X(w), Y(v.Weeks[w].Planned)));

            dc.PushClip(new RectangleGeometry(new Rect(0, 0, L + pw * Progress + 1, H)));
            var area = new StreamGeometry();
            using (StreamGeometryContext g = area.Open())
            {
                g.BeginFigure(new Point(L, T + ph), true, true);
                g.PolyLineTo(pts, true, true);
                g.LineTo(new Point(L + pw, T + ph), true, true);
            }
            area.Freeze();
            dc.DrawGeometry(Freeze(new LinearGradientBrush(Color.FromArgb(90, 34, 228, 255), Color.FromArgb(0, 34, 228, 255), 90)), null, area);
            var line = new StreamGeometry();
            using (StreamGeometryContext g = line.Open())
            {
                g.BeginFigure(pts[0], false, false);
                g.PolyLineTo(pts.Skip(1).ToList(), true, true);
            }
            line.Freeze();
            dc.DrawGeometry(null, new Pen(Freeze(new LinearGradientBrush(Col("#FFFF8A00"), Col("#FF22E4FF"), 0)), 2.4) { LineJoin = PenLineJoin.Round }, line);
            dc.Pop();

            // Semaines en abscisse : S1, ... (5 reperes au plus)
            int every = Math.Max(1, (int)Math.Ceiling(n / 5.0));
            for (int w = 0; w < n; w += every)
            {
                var t = Text("S" + (w + 1), 9, Sub);
                dc.DrawText(t, new Point(X(w) - t.Width / 2, H - t.Height));
            }

            if (v.TodayWeek >= 0 && v.TodayWeek < n)
            {
                double x = X(v.TodayWeek);
                double planned = v.Weeks[v.TodayWeek].Planned;
                dc.DrawLine(new Pen(Brush(Colors.White, 120), 1) { DashStyle = DashStyles.Dash }, new Point(x, T), new Point(x, T + ph));
                dc.DrawText(Text("Aujourd'hui", 9.5, Ink, true), new Point(Math.Min(x + 4, W - 70), T));
                dc.DrawEllipse(Brush(Col("#FF22E4FF")), new Pen(Brushes.White, 1.2), new Point(x, Y(planned)), 4.5, 4.5);
                dc.DrawText(Text("Prévu " + (planned * 100).ToString("0", Fr) + " %", 10, Brush(Col("#FF22E4FF")), true), new Point(Math.Min(x + 7, W - 80), Y(planned) - 16));
                if (v.ActualProgress.HasValue)
                {
                    double ar = v.ActualProgress.Value;
                    dc.DrawLine(new Pen(Brush(Col("#FFFF8A00"), 200), 1.6) { DashStyle = DashStyles.Dot }, new Point(L, T + ph), new Point(x, Y(ar)));
                    dc.DrawEllipse(Brush(Col("#FFFF8A00")), new Pen(Brushes.White, 1.2), new Point(x, Y(ar)), 4.5, 4.5);
                    dc.DrawText(Text("Réel " + (ar * 100).ToString("0", Fr) + " %", 10, Brush(Col("#FFFF8A00")), true), new Point(Math.Min(x + 7, W - 70), Y(ar) + 4));
                }
            }
            if (!v.ActualProgress.HasValue)
            {
                var note = Text("Réel : saisissez l'avancement dans le suivi de chantier", 9, Sub, false, pw);
                dc.DrawText(note, new Point(L + 4, T + ph - note.Height - 2));
            }
        }
    }

    /// <summary>Radar de sante : prix, fiabilite, note du devis, charte de la maquette, classement.</summary>
    public sealed class HealthRadarChart : DashChart
    {
        protected override void Render(DrawingContext dc)
        {
            DashboardVisuals v = Visuals;
            if (v == null || v.Health.Count < 3)
            {
                Empty(dc, "Lancez l'analyse pour voir la santé du devis et de la maquette.");
                return;
            }
            double W = ActualWidth, H = ActualHeight;
            int n = v.Health.Count;
            double R = Math.Max(24, Math.Min(H / 2 - 18, W / 2 - 60));
            var c = new Point(W / 2, H / 2 + 4);
            Point At(int i, double r)
            {
                double a = -Math.PI / 2 + i * 2 * Math.PI / n;
                return new Point(c.X + r * Math.Cos(a), c.Y + r * Math.Sin(a));
            }
            for (int ring = 1; ring <= 4; ring++)
            {
                var g = new StreamGeometry();
                using (StreamGeometryContext ctx = g.Open())
                {
                    ctx.BeginFigure(At(0, R * ring / 4), false, true);
                    ctx.PolyLineTo(Enumerable.Range(1, n - 1).Select(i => At(i, R * ring / 4)).ToList(), true, true);
                }
                g.Freeze();
                dc.DrawGeometry(null, new Pen(Grid, 1), g);
            }
            for (int i = 0; i < n; i++) dc.DrawLine(new Pen(Grid, 1), c, At(i, R));

            var poly = new StreamGeometry();
            using (StreamGeometryContext ctx = poly.Open())
            {
                ctx.BeginFigure(At(0, R * (v.Health[0].Value ?? 0) * Progress), true, true);
                ctx.PolyLineTo(Enumerable.Range(1, n - 1).Select(i => At(i, R * (v.Health[i].Value ?? 0) * Progress)).ToList(), true, true);
            }
            poly.Freeze();
            dc.DrawGeometry(Freeze(new RadialGradientBrush(Color.FromArgb(70, 34, 228, 255), Color.FromArgb(140, 139, 108, 255))),
                new Pen(Brush(Col("#FF22E4FF")), 1.8) { LineJoin = PenLineJoin.Round }, poly);
            if (v.HealthScore.HasValue)
            {
                // Note de sante au centre, comme sur la maquette.
                var score = Text(v.HealthScore.Value.ToString(Fr), 20, Ink, true);
                dc.DrawEllipse(Brush(Col("#FF0B1A36"), 220), new Pen(Brush(Col("#FF22E4FF"), 120), 1), c, Math.Max(score.Width, score.Height) / 2 + 6, Math.Max(score.Width, score.Height) / 2 + 6);
                dc.DrawText(score, new Point(c.X - score.Width / 2, c.Y - score.Height / 2));
            }

            for (int i = 0; i < n; i++)
            {
                HealthAxis axis = v.Health[i];
                double val = axis.Value ?? 0;
                Color dot = !axis.Value.HasValue ? Col("#FF6B7A90") : val >= 0.85 ? Col("#FF38E0A0") : val >= 0.6 ? Col("#FFFFC233") : Col("#FFFF4F6E");
                dc.DrawEllipse(Brush(dot), new Pen(Brushes.White, 1), At(i, R * val * Progress), 3.5, 3.5);
                Point lp = At(i, R + 12);
                var name = Text(axis.Label, 10, Ink, true);
                var value = Text(axis.Value.HasValue ? (val * 100).ToString("0", Fr) + " %" : "—", 9.5, Brush(dot));
                double x = lp.X < c.X - 4 ? lp.X - Math.Max(name.Width, value.Width) : lp.X > c.X + 4 ? lp.X : lp.X - name.Width / 2;
                double y = lp.Y < c.Y ? lp.Y - name.Height - value.Height + 6 : lp.Y - 4;
                dc.DrawText(name, new Point(x, y));
                dc.DrawText(value, new Point(x, y + name.Height - 2));
            }
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);
            DashboardVisuals v = Visuals;
            try
            {
                ToolTip = v == null || v.Health == null || v.Health.Count == 0 ? null : string.Join(Environment.NewLine, v.Health.Select(h =>
                    h.Label + " : " + (h.Value.HasValue ? (h.Value.Value * 100).ToString("0", Fr) + " %" : "—") + " — " + h.Detail));
            }
            catch (Exception) { ToolTip = null; }
        }
    }

    /// <summary>Beton par niveau : barres verticales (m³ nets des lots 02 et 03), du niveau bas a gauche au niveau haut a droite.</summary>
    public sealed class ConcreteBarsChart : DashChart
    {
        private int hover = -1;
        private readonly List<Rect> bars = new List<Rect>();

        protected override void Render(DrawingContext dc)
        {
            bars.Clear();
            DashboardVisuals v = Visuals;
            if (v == null || !v.HasConcrete)
            {
                Empty(dc, "Aucun béton mesuré (articles en m³ des lots 02 et 03) dans les niveaux.");
                return;
            }
            double W = ActualWidth, H = ActualHeight;
            dc.DrawRectangle(Brushes.Transparent, null, new Rect(0, 0, W, H));
            List<LevelSlab> cols = v.Levels;
            int n = cols.Count;
            decimal max = cols.Max(r => r.ConcreteM3);
            decimal total = cols.Sum(r => r.ConcreteM3);
            const double L = 30, B = 30, T = 18, Rm = 6;
            double pw = Math.Max(20, W - L - Rm), ph = Math.Max(20, H - B - T);
            // Graduations
            double top = (double)max;
            double stepV = NiceStep(top / 4);
            double axisMax = Math.Max(stepV, Math.Ceiling(top / stepV) * stepV);
            for (int gi = 0; gi <= 12; gi++)   // 12 graduations au plus : jamais de boucle sans fin
            {
                double g = gi * stepV;
                if (g > axisMax + 1e-9) break;
                double gy = T + ph * (1 - g / axisMax);
                dc.DrawLine(new Pen(Grid, 1), new Point(L, gy), new Point(L + pw, gy));
                var t = Text(g.ToString("0", Fr), 9, Sub);
                dc.DrawText(t, new Point(L - t.Width - 4, gy - t.Height / 2));
            }
            double slot = pw / Math.Max(1, n);
            double bw = Math.Max(6, Math.Min(46, slot * 0.6));
            for (int i = 0; i < n; i++)
            {
                LevelSlab s = cols[i];
                double t = n <= 1 ? 0 : (double)i / (n - 1);
                Color c = t < 0.5 ? Mix(Col("#FF22E4FF"), Col("#FF8B6CFF"), t * 2) : Mix(Col("#FF8B6CFF"), Col("#FFFF8A00"), (t - 0.5) * 2);
                bool lit = i == hover;
                double h = axisMax <= 0 ? 0 : ph * (double)s.ConcreteM3 / axisMax * Clamp01(Progress * 1.15 - i * 0.05);
                double x = L + slot * i + (slot - bw) / 2;
                var r = new Rect(x, T + ph - h, bw, Math.Max(0, h));
                bars.Add(new Rect(L + slot * i, T, slot, ph + B));
                if (h > 0.5)
                {
                    dc.DrawRoundedRectangle(Freeze(new LinearGradientBrush(c, Color.FromArgb((byte)(lit ? 200 : 110), c.R, c.G, c.B), 90)),
                        new Pen(Brush(c, (byte)(lit ? 255 : 160)), lit ? 1.4 : 0.8), r, 3, 3);
                    dc.DrawRectangle(Brush(Colors.White, (byte)(lit ? 230 : 160)), null, new Rect(x, r.Y, bw, 2));
                }
                var val = Text(s.ConcreteM3 > 0m ? s.ConcreteM3.ToString("N1", Fr) : "—", 10, lit ? Brush(c) : Ink, true);
                dc.DrawText(val, new Point(x + bw / 2 - val.Width / 2, Math.Max(0, r.Y - val.Height - 1)));
                var name = Text(s.Level, 9.5, lit ? Brush(c) : Sub, false, slot - 2);
                dc.DrawText(name, new Point(L + slot * i + (slot - name.Width) / 2, T + ph + 4));
            }
            dc.DrawText(Text("Total : " + total.ToString("N1", Fr) + " m³ nets (lots 02 et 03, sans pertes)", 9.5, Sub, false, W), new Point(0, H - 13));
        }

        private static double NiceStep(double raw)
        {
            if (raw <= 0 || double.IsNaN(raw) || double.IsInfinity(raw)) return 1;
            double p = Math.Pow(10, Math.Floor(Math.Log10(raw)));
            double f = raw / p;
            return (f <= 1 ? 1 : f <= 2 ? 2 : f <= 5 ? 5 : 10) * p;
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);
            try
            {
                Point p = e.GetPosition(this);
                int i = bars.FindIndex(b => b.Contains(p));
                if (i == hover) return;
                hover = i;
                DashboardVisuals v = Visuals;
                ToolTip = i >= 0 && v != null && i < v.Levels.Count ? v.Levels[i].Label + " : " + v.Levels[i].ConcreteM3.ToString("N2", Fr) + " m³ nets de béton" : null;
                InvalidateVisual();
            }
            catch (Exception) { ToolTip = null; }
        }

        protected override void OnMouseLeave(MouseEventArgs e)
        {
            base.OnMouseLeave(e);
            if (hover == -1) return;
            hover = -1;
            InvalidateVisual();
        }
    }

    /// <summary>Anneau de la note de sante du devis (0..100), en haut du tableau de bord.</summary>
    public sealed class ScoreRing : DashChart
    {
        protected override void Render(DrawingContext dc)
        {
            double W = ActualWidth, H = ActualHeight;
            double r = Math.Max(6, Math.Min(W, H) / 2 - 4);
            var c = new Point(W / 2, H / 2);
            dc.DrawEllipse(null, new Pen(Faint, 5), c, r, r);
            DashboardVisuals v = Visuals;
            if (v?.HealthScore == null) return;
            double f = Clamp01(v.HealthScore.Value / 100.0) * Progress;
            Color col = v.HealthScore.Value >= 85 ? Col("#FF21E6A1") : v.HealthScore.Value >= 60 ? Col("#FFFFC233") : Col("#FFFF4D6D");
            if (f >= 0.999)
            {
                dc.DrawEllipse(null, new Pen(Brush(col), 5), c, r, r);
            }
            else if (f > 0.001)
            {
                double a = -Math.PI / 2 + f * 2 * Math.PI;
                var g = new StreamGeometry();
                using (StreamGeometryContext ctx = g.Open())
                {
                    ctx.BeginFigure(new Point(c.X, c.Y - r), false, false);
                    ctx.ArcTo(new Point(c.X + r * Math.Cos(a), c.Y + r * Math.Sin(a)), new Size(r, r), 0, f > 0.5, SweepDirection.Clockwise, true, false);
                }
                g.Freeze();
                dc.DrawGeometry(null, new Pen(Brush(col), 5) { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round }, g);
            }
            var t = Text(v.HealthScore.Value.ToString(Fr), 12, Ink, true);
            dc.DrawText(t, new Point(c.X - t.Width / 2, c.Y - t.Height / 2));
        }
    }
}

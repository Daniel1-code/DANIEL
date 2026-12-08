using System.Windows;
using System.Windows.Markup;
using System.Windows.Media;
using DanCI.BOQ.UI.ViewModels;

namespace DanCI.BOQ.UI.Views
{
    /// <summary>Fenetre NON MODALE de revue du BOQ. Aucune logique ici : tout est dans le modele de vue.</summary>
    public partial class BoqWindow : Window
    {
        public BoqWindow(BoqWindowViewModel viewModel)
        {
            InitializeComponent();
            ApplyTheme();
            // Apparence choisie (Parametres > Interface), mise a jour en direct.
            DanCI.BOQ.UI.Themes.ThemeColors.Attach(Resources);
            // Tableau de bord : sombre en style futuriste, clair en style classique (0.131.0).
            DanCI.BOQ.UI.Themes.ThemeColors.Attach(DashboardRoot.Resources);   // 0.131.0 : suit le style (clair en classique)
            System.EventHandler onStyle = (s, e) => { ApplyTheme(); PaintPageTitle(); };
            DanCI.BOQ.UI.Themes.ThemeColors.StyleChanged += onStyle;
            Closed += (s, e) => DanCI.BOQ.UI.Themes.ThemeColors.StyleChanged -= onStyle;
            UiCalm.Changed += OnCalm;
            Closed += (s, e) => UiCalm.Changed -= OnCalm;
            // Formats francais (1 234,56) dans toutes les liaisons.
            Language = XmlLanguage.GetLanguage("fr-FR");
            DataContext = viewModel;
            // Ecran d'ouverture (0.126.0) : visible des la premiere image ; l'animation demarre une fois la
            // fenetre dessinee (sinon le dessin du tableau de bord « mangeait » l'animation).
            PrepareSplash();
            ContentRendered += (s, e) => ShowSplash();
            Loaded += (s, e) => InitPageTitle();
            GuardDispatcher();
            PreviewKeyDown += Window_PreviewKeyDown;
            // Le Gantt suit le curseur de date (simulation 4D) : defilement horizontal automatique.
            viewModel.PropertyChanged += (s, e) =>
            {
                if (e.PropertyName != nameof(BoqWindowViewModel.CursorLeft) || GanttScroll == null) return;
                double x = 616 + viewModel.CursorLeft;
                if (x < GanttScroll.HorizontalOffset + 640 || x > GanttScroll.HorizontalOffset + GanttScroll.ViewportWidth - 60)
                {
                    GanttScroll.ScrollToHorizontalOffset(System.Math.Max(0, x - 616 - GanttScroll.ViewportWidth / 4));
                }
            };
        }

        public BoqWindowViewModel ViewModel => (BoqWindowViewModel)DataContext;

        // ---- Mode calme (0.130.0) : pendant la lecture du Studio 4D, la fenetre ne dessine plus rien
        // (graphiques vivants, batiment 3D, halos...) ; Revit garde toute la puissance. « Afficher quand meme »
        // la reaffiche jusqu'a la fin de cette lecture.
        private bool calmOverride;

        private void OnCalm(object sender, System.EventArgs e)
        {
            try
            {
                if (!UiCalm.Active) calmOverride = false;
                bool pause = UiCalm.Active && !calmOverride;
                MainArea.Visibility = pause ? Visibility.Collapsed : Visibility.Visible;
                CalmPanel.Visibility = pause ? Visibility.Visible : Visibility.Collapsed;
            }
            catch (System.Exception ex)
            {
                DanCI.BOQ.Core.Diagnostics.BoqLog.Error("Mode calme de la fenêtre (Revit continue).", ex);
            }
        }

        private void CalmShow_Click(object sender, RoutedEventArgs e)
        {
            calmOverride = true;
            MainArea.Visibility = Visibility.Visible;
            CalmPanel.Visibility = Visibility.Collapsed;
        }

        // ---- Ecran d'ouverture (0.120.0 ; 0.126.0 : a chaque ouverture de la fenetre, apres le premier dessin,
        // meme si Windows reduit les animations — il dure ~2,6 s et un clic le passe).
        private bool splashPlayed;
        private System.Windows.Threading.DispatcherTimer splashTimer;

        private void PrepareSplash()
        {
            try
            {
                Splash.Visibility = Visibility.Visible;
                Splash.Opacity = 1;
                foreach (var child in SplashLetters.Children)
                {
                    if (child is System.Windows.Controls.TextBlock letter) letter.Opacity = 0;
                }
                SplashBar.Width = 0;
                SplashCenter.Opacity = 0;   // 0.169.0 : le centre et les cotes entrent en douceur au lancement
                SplashSides.Opacity = 0;
                SplashVersion.Text = "Version " + DanCI.BOQ.Core.ProductInfo.ApplicationVersion;
                // Filet de securite : jamais d'ecran d'ouverture bloque devant la fenetre.
                var fallback = new System.Windows.Threading.DispatcherTimer { Interval = System.TimeSpan.FromSeconds(8) };
                fallback.Tick += (s, e) =>
                {
                    fallback.Stop();
                    if (Splash.Visibility == Visibility.Visible && splashTimer == null) HideSplash();
                };
                fallback.Start();
                Closed += (s, e) => fallback.Stop();
            }
            catch (System.Exception ex)
            {
                DanCI.BOQ.Core.Diagnostics.BoqLog.Warn("Écran d'ouverture non préparé : " + ex.Message);
                Splash.Visibility = Visibility.Collapsed;
            }
        }

        /// <summary>Sans ecran d'ouverture (autotest de la fenetre : captures sans l'ecran devant).</summary>
        public void SkipSplash()
        {
            splashPlayed = true;
            splashTimer?.Stop();
            splashTimer = null;
            Splash.BeginAnimation(OpacityProperty, null);
            Splash.Visibility = Visibility.Collapsed;
            StopSplashEffects();
            SplashCenter.Opacity = 1;
            SplashSides.Opacity = 1;
        }

        private void ShowSplash()
        {
            if (splashPlayed) return;
            splashPlayed = true;
            try
            {
                DanCI.BOQ.Core.Diagnostics.BoqLog.Info("Écran d'ouverture DanCI : animation lancée" +
                    (DanciEmblem.AnimationsAllowed ? "." : " (Windows réduit les animations : écran court quand même)."));
                Splash.Visibility = Visibility.Visible;
                Splash.Opacity = 1;
                SplashEmblem.PlayBuild(force: true);
                var ease = new System.Windows.Media.Animation.CubicEase { EasingMode = System.Windows.Media.Animation.EasingMode.EaseOut };
                int i = 0;
                foreach (var child in SplashLetters.Children)
                {
                    if (!(child is System.Windows.Controls.TextBlock letter)) continue;
                    // 0.169.0 : les lettres arrivent ecartees et se rassemblent en montant, avec un leger depassement
                    double spread = (i - 2) * 22;
                    var t = new System.Windows.Media.TranslateTransform(spread, 30);
                    letter.RenderTransform = t;
                    letter.Opacity = 0;
                    var begin = System.TimeSpan.FromSeconds(0.45 + 0.09 * i++);
                    var settle = new System.Windows.Media.Animation.BackEase { Amplitude = 0.35, EasingMode = System.Windows.Media.Animation.EasingMode.EaseOut };
                    t.BeginAnimation(System.Windows.Media.TranslateTransform.YProperty,
                        new System.Windows.Media.Animation.DoubleAnimation(30, 0, new Duration(System.TimeSpan.FromSeconds(0.7))) { BeginTime = begin, EasingFunction = settle });
                    t.BeginAnimation(System.Windows.Media.TranslateTransform.XProperty,
                        new System.Windows.Media.Animation.DoubleAnimation(spread, 0, new Duration(System.TimeSpan.FromSeconds(0.9))) { BeginTime = begin, EasingFunction = ease });
                    letter.BeginAnimation(OpacityProperty,
                        new System.Windows.Media.Animation.DoubleAnimation(0, 1, new Duration(System.TimeSpan.FromSeconds(0.5))) { BeginTime = begin });
                }
                SplashBar.BeginAnimation(WidthProperty,
                    new System.Windows.Media.Animation.DoubleAnimation(0, 240, new Duration(System.TimeSpan.FromSeconds(SplashBarSeconds)))
                    { BeginTime = System.TimeSpan.FromSeconds(0.3), EasingFunction = new System.Windows.Media.Animation.SineEase { EasingMode = System.Windows.Media.Animation.EasingMode.EaseInOut } });
                var halo = new System.Windows.Media.Animation.DoubleAnimation(0.75, 1.3, new Duration(System.TimeSpan.FromSeconds(1.6))) { RepeatBehavior = System.Windows.Media.Animation.RepeatBehavior.Forever };
                SplashHaloScale.BeginAnimation(System.Windows.Media.ScaleTransform.ScaleXProperty, halo);
                SplashHaloScale.BeginAnimation(System.Windows.Media.ScaleTransform.ScaleYProperty, halo);
                StartSplashEffects();
                splashTimer = new System.Windows.Threading.DispatcherTimer { Interval = System.TimeSpan.FromSeconds(SplashBarSeconds + 0.8) };
                splashTimer.Tick += (s, e) => HideSplash();
                splashTimer.Start();
            }
            catch (System.Exception ex)
            {
                DanCI.BOQ.Core.Diagnostics.BoqLog.Warn("Écran d'ouverture non animé : " + ex.Message);
                Splash.Visibility = Visibility.Collapsed;
            }
        }

        private void HideSplash()
        {
            splashTimer?.Stop();
            splashTimer = null;
            if (Splash.Visibility != Visibility.Visible) return;
            var fade = new System.Windows.Media.Animation.DoubleAnimation(0, new Duration(System.TimeSpan.FromSeconds(0.6)))
            { EasingFunction = new System.Windows.Media.Animation.SineEase { EasingMode = System.Windows.Media.Animation.EasingMode.EaseIn } };
            // 0.169.0 : sortie « on entre dans l'application » : le centre avance vers vous, les cotes s'ecartent
            try
            {
                var zoomIn = new System.Windows.Media.Animation.CubicEase { EasingMode = System.Windows.Media.Animation.EasingMode.EaseIn };
                double cs = SplashCenterScale.ScaleX;
                SplashCenterScale.BeginAnimation(System.Windows.Media.ScaleTransform.ScaleXProperty, Anim(cs, 1.08, 0.6, 0, false, zoomIn));
                SplashCenterScale.BeginAnimation(System.Windows.Media.ScaleTransform.ScaleYProperty, Anim(cs, 1.08, 0.6, 0, false, zoomIn));
                SplashSidesScale.BeginAnimation(System.Windows.Media.ScaleTransform.ScaleXProperty, Anim(1, 1.14, 0.6, 0, false, zoomIn));
                SplashSidesScale.BeginAnimation(System.Windows.Media.ScaleTransform.ScaleYProperty, Anim(1, 1.14, 0.6, 0, false, zoomIn));
            }
            catch (System.Exception ex) { DanCI.BOQ.Core.Diagnostics.BoqLog.Warn("Écran d'ouverture, sortie : " + ex.Message); }
            fade.Completed += (s, e) =>
            {
                Splash.Visibility = Visibility.Collapsed;
                SplashHaloScale.BeginAnimation(System.Windows.Media.ScaleTransform.ScaleXProperty, null);
                SplashHaloScale.BeginAnimation(System.Windows.Media.ScaleTransform.ScaleYProperty, null);
                StopSplashEffects();
            };
            Splash.BeginAnimation(OpacityProperty, fade);
        }

        // ---- 0.155.0 : effets futuristes de l'ecran d'ouverture (affichage seulement, tous arretes a sa fermeture).
        private System.Windows.Threading.DispatcherTimer splashDecode;

        private static System.Windows.Media.Animation.DoubleAnimation Anim(double from, double to, double seconds, double begin = 0, bool forever = false,
                                                                          System.Windows.Media.Animation.IEasingFunction ease = null)
        {
            var a = new System.Windows.Media.Animation.DoubleAnimation(from, to, new Duration(System.TimeSpan.FromSeconds(seconds)))
            { BeginTime = System.TimeSpan.FromSeconds(begin), EasingFunction = ease };
            if (forever) a.RepeatBehavior = System.Windows.Media.Animation.RepeatBehavior.Forever;
            return a;
        }

        private void StartSplashEffects()
        {
            try
            {
                double w = Splash.ActualWidth > 0 ? Splash.ActualWidth : ActualWidth;
                double h = Splash.ActualHeight > 0 ? Splash.ActualHeight : ActualHeight;
                var outEase = new System.Windows.Media.Animation.CubicEase { EasingMode = System.Windows.Media.Animation.EasingMode.EaseOut };
                var inOut = new System.Windows.Media.Animation.SineEase { EasingMode = System.Windows.Media.Animation.EasingMode.EaseInOut };

                // 0.169.0 : entree douce du centre (leger zoom arriere) et des cotes
                SplashCenter.BeginAnimation(OpacityProperty, Anim(0, 1, 0.5, 0, false, outEase));
                SplashCenterScale.BeginAnimation(System.Windows.Media.ScaleTransform.ScaleXProperty, Anim(0.94, 1, 1.1, 0, false, outEase));
                SplashCenterScale.BeginAnimation(System.Windows.Media.ScaleTransform.ScaleYProperty, Anim(0.94, 1, 1.1, 0, false, outEase));
                SplashSides.BeginAnimation(OpacityProperty, Anim(0, 1, 0.8, 0.2, false, outEase));

                // 0.169.0 : aurore qui apparait puis derive lentement (aller-retour)
                SplashAuroraA.BeginAnimation(OpacityProperty, Anim(0, 1, 1.2, 0, false, outEase));
                SplashAuroraB.BeginAnimation(OpacityProperty, Anim(0, 1, 1.2, 0.3, false, outEase));
                var driftA = Anim(-40, 70, 5.5, 0, true, inOut); driftA.AutoReverse = true;
                var driftB = Anim(30, -60, 6.5, 0, true, inOut); driftB.AutoReverse = true;
                SplashAuroraAMove.BeginAnimation(System.Windows.Media.TranslateTransform.XProperty, driftA);
                SplashAuroraBMove.BeginAnimation(System.Windows.Media.TranslateTransform.XProperty, driftB);
                var driftAy = Anim(-20, 30, 7, 0, true, inOut); driftAy.AutoReverse = true;
                SplashAuroraAMove.BeginAnimation(System.Windows.Media.TranslateTransform.YProperty, driftAy);

                // 0.169.0 : reflet de lumiere sur « DanCI » une fois le mot decode, puis a la fin du chargement
                SplashShine.Opacity = 1;
                var shine = new System.Windows.Media.Animation.DoubleAnimationUsingKeyFrames { Duration = new Duration(System.TimeSpan.FromSeconds(SplashBarSeconds + 1.0)) };
                shine.KeyFrames.Add(new System.Windows.Media.Animation.DiscreteDoubleKeyFrame(-1.2, System.Windows.Media.Animation.KeyTime.FromTimeSpan(System.TimeSpan.Zero)));
                shine.KeyFrames.Add(new System.Windows.Media.Animation.DiscreteDoubleKeyFrame(-1.2, System.Windows.Media.Animation.KeyTime.FromTimeSpan(System.TimeSpan.FromSeconds(1.8))));
                shine.KeyFrames.Add(new System.Windows.Media.Animation.EasingDoubleKeyFrame(1.2, System.Windows.Media.Animation.KeyTime.FromTimeSpan(System.TimeSpan.FromSeconds(2.65)), inOut));
                shine.KeyFrames.Add(new System.Windows.Media.Animation.DiscreteDoubleKeyFrame(-1.2, System.Windows.Media.Animation.KeyTime.FromTimeSpan(System.TimeSpan.FromSeconds(SplashBarSeconds + 0.2))));
                shine.KeyFrames.Add(new System.Windows.Media.Animation.EasingDoubleKeyFrame(1.2, System.Windows.Media.Animation.KeyTime.FromTimeSpan(System.TimeSpan.FromSeconds(SplashBarSeconds + 0.95)), inOut));
                SplashShineX.BeginAnimation(System.Windows.Media.TranslateTransform.XProperty, shine);

                StartSplashExtras(outEase, inOut);

                // Balayage de scanner, une fois, du haut vers le bas
                SplashScan.BeginAnimation(OpacityProperty, Anim(0, 1, 0.2, 0.15));
                SplashScanY.BeginAnimation(System.Windows.Media.TranslateTransform.YProperty, Anim(-120, h, 1.7, 0.15, false, inOut));

                // Anneau gradue et arcs de visee : apparaissent puis tournent en sens contraire
                SplashTicks.BeginAnimation(OpacityProperty, Anim(0, 1, 0.6, 0.2));
                SplashTicksSpin.BeginAnimation(System.Windows.Media.RotateTransform.AngleProperty, Anim(0, 360, 16, 0, true));
                SplashArcs.BeginAnimation(OpacityProperty, Anim(0, 1, 0.6, 0.35));
                SplashArcsSpin.BeginAnimation(System.Windows.Media.RotateTransform.AngleProperty, Anim(0, -360, 6, 0, true));

                // Tete lumineuse au bout de la barre (meme rythme que la barre)
                SplashBarHead.BeginAnimation(OpacityProperty, Anim(0, 1, 0.25, 0.3));
                SplashBarHeadX.BeginAnimation(System.Windows.Media.TranslateTransform.XProperty, Anim(-4, 236, SplashBarSeconds, 0.3, false, inOut));

                // Onde de choc quand le chargement se termine
                SplashShock.BeginAnimation(OpacityProperty, Anim(0.9, 0, 0.75, SplashBarSeconds + 0.25, false, outEase));
                SplashShockScale.BeginAnimation(System.Windows.Media.ScaleTransform.ScaleXProperty, Anim(1, 2.8, 0.75, SplashBarSeconds + 0.25, false, outEase));
                SplashShockScale.BeginAnimation(System.Windows.Media.ScaleTransform.ScaleYProperty, Anim(1, 2.8, 0.75, SplashBarSeconds + 0.25, false, outEase));

                // 0.166.0 : ce que fait DanCI (batiment par niveau, bordereau, etapes, texte d'etat)
                StartSplashStory(outEase);

                // Particules lumineuses qui montent
                SplashParticles.Children.Clear();
                string[] colors = { "#FF22E4FF", "#FF22E4FF", "#FF8B6CFF", "#FFFF8A00", "#FFFFFFFF" };
                var rnd = new System.Random();
                for (int i = 0; i < 38; i++)
                {
                    double size = 1.5 + rnd.NextDouble() * 2.5;
                    var brush = (System.Windows.Media.Brush)new System.Windows.Media.BrushConverter().ConvertFromString(colors[rnd.Next(colors.Length)]);
                    var dot = new System.Windows.Shapes.Ellipse { Width = size, Height = size, Fill = brush, Opacity = 0 };
                    if (size > 3) dot.Effect = new System.Windows.Media.Effects.DropShadowEffect { Color = ((System.Windows.Media.SolidColorBrush)brush).Color, BlurRadius = 8, ShadowDepth = 0, Opacity = 0.9 };
                    System.Windows.Controls.Canvas.SetLeft(dot, rnd.NextDouble() * w);
                    SplashParticles.Children.Add(dot);
                    double dur = 2.6 + rnd.NextDouble() * 3.0, begin = rnd.NextDouble() * 1.2;
                    double start = h * (0.55 + rnd.NextDouble() * 0.5);
                    dot.BeginAnimation(System.Windows.Controls.Canvas.TopProperty, Anim(start, start - h * (0.35 + rnd.NextDouble() * 0.4), dur, begin, true));
                    var fade = new System.Windows.Media.Animation.DoubleAnimationUsingKeyFrames
                    { BeginTime = System.TimeSpan.FromSeconds(begin), RepeatBehavior = System.Windows.Media.Animation.RepeatBehavior.Forever, Duration = new Duration(System.TimeSpan.FromSeconds(dur)) };
                    fade.KeyFrames.Add(new System.Windows.Media.Animation.LinearDoubleKeyFrame(0, System.Windows.Media.Animation.KeyTime.FromPercent(0)));
                    fade.KeyFrames.Add(new System.Windows.Media.Animation.LinearDoubleKeyFrame(0.85, System.Windows.Media.Animation.KeyTime.FromPercent(0.25)));
                    fade.KeyFrames.Add(new System.Windows.Media.Animation.LinearDoubleKeyFrame(0, System.Windows.Media.Animation.KeyTime.FromPercent(1)));
                    dot.BeginAnimation(OpacityProperty, fade);
                }

                // Lettres qui se « decodent » : des signes au hasard avant la vraie lettre
                var letters = new System.Collections.Generic.List<(System.Windows.Controls.TextBlock Block, string Final, double Lock)>();
                int k = 0;
                foreach (var child in SplashLetters.Children)
                {
                    if (child is System.Windows.Controls.TextBlock b)
                    {
                        string final = b.Tag as string ?? b.Text;
                        b.Tag = final;
                        // largeur figee sur la vraie lettre : le mot ne tremble pas pendant le decodage
                        if (double.IsNaN(b.Width))
                        {
                            b.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
                            b.Width = b.DesiredSize.Width;
                            b.TextAlignment = TextAlignment.Center;
                        }
                        letters.Add((b, final, 0.75 + 0.12 * k++));
                    }
                }
                var started = System.DateTime.Now;
                splashDecode?.Stop();
                splashDecode = new System.Windows.Threading.DispatcherTimer { Interval = System.TimeSpan.FromMilliseconds(45) };
                splashDecode.Tick += (s, e) =>
                {
                    double el = (System.DateTime.Now - started).TotalSeconds;
                    bool busy = false;
                    foreach (var l in letters)
                    {
                        if (el >= l.Lock) { if (l.Block.Text != l.Final) l.Block.Text = l.Final; continue; }
                        busy = true;
                        l.Block.Text = TitleGlyphs[TitleRandom.Next(TitleGlyphs.Length)].ToString();
                    }
                    if (!busy) splashDecode?.Stop();
                };
                splashDecode.Start();
            }
            catch (System.Exception ex)
            {
                DanCI.BOQ.Core.Diagnostics.BoqLog.Warn("Écran d'ouverture, effets : " + ex.Message);
            }
        }

        /// <summary>Duree de la barre de chargement (0.166.0 : 3 s pour laisser voir les etapes).</summary>
        private const double SplashBarSeconds = 3.0;

        private static System.Windows.Media.SolidColorBrush SplashBrush(string hex)
        {
            var b = (System.Windows.Media.SolidColorBrush)new System.Windows.Media.BrushConverter().ConvertFromString(hex);
            b.Freeze();
            return b;
        }

        /// <summary>
        /// 0.166.0 : l'ouverture raconte ce que fait DanCI. Dessins seulement, sans aucun chiffre :
        /// un batiment qui monte niveau par niveau et qu'un trait de metre parcourt, un bordereau dont
        /// les lots se remplissent, les etapes Maquette > Metre > Prix > Devis > Planning 4D > Suivi qui
        /// s'allument au rythme de la barre, et le texte d'etat qui suit.
        /// </summary>
        private void StartSplashStory(System.Windows.Media.Animation.IEasingFunction outEase)
        {
            string[] lotColors = { "#FFFF8A00", "#FF22E4FF", "#FF21E6A1", "#FF8B6CFF", "#FF4DA3FF", "#FFFFC233" };

            // ---- Batiment : 5 niveaux qui tombent en place, du bas vers le haut, puis un trait de metre
            SplashBuild.Children.Clear();
            const int floors = 5; const double fw = 150, fh = 40, x0 = 60, ground = 270;
            var groundLine = new System.Windows.Shapes.Rectangle { Width = 220, Height = 1.5, Fill = SplashBrush("#6622E4FF"), Opacity = 0 };
            System.Windows.Controls.Canvas.SetLeft(groundLine, 10); System.Windows.Controls.Canvas.SetTop(groundLine, ground);
            SplashBuild.Children.Add(groundLine);
            groundLine.BeginAnimation(OpacityProperty, Anim(0, 1, 0.4, 0.3));
            // 0.169.0 : le trace du plan (contour en pointilles) se dessine avant que les etages ne tombent
            var plan = new System.Windows.Shapes.Rectangle
            {
                Width = fw, Height = floors * fh - 4, Stroke = SplashBrush("#8822E4FF"), StrokeThickness = 1, StrokeDashArray = new System.Windows.Media.DoubleCollection { 4, 3 },
                RadiusX = 2, RadiusY = 2, Opacity = 0
            };
            System.Windows.Controls.Canvas.SetLeft(plan, x0); System.Windows.Controls.Canvas.SetTop(plan, ground - floors * fh + 4);
            SplashBuild.Children.Add(plan);
            var planFade = new System.Windows.Media.Animation.DoubleAnimationUsingKeyFrames { BeginTime = System.TimeSpan.FromSeconds(0.25), Duration = new Duration(System.TimeSpan.FromSeconds(2.6)) };
            planFade.KeyFrames.Add(new System.Windows.Media.Animation.LinearDoubleKeyFrame(0, System.Windows.Media.Animation.KeyTime.FromPercent(0)));
            planFade.KeyFrames.Add(new System.Windows.Media.Animation.LinearDoubleKeyFrame(1, System.Windows.Media.Animation.KeyTime.FromPercent(0.12)));
            planFade.KeyFrames.Add(new System.Windows.Media.Animation.LinearDoubleKeyFrame(0.7, System.Windows.Media.Animation.KeyTime.FromPercent(0.7)));
            planFade.KeyFrames.Add(new System.Windows.Media.Animation.LinearDoubleKeyFrame(0, System.Windows.Media.Animation.KeyTime.FromPercent(1)));
            plan.BeginAnimation(OpacityProperty, planFade);
            plan.BeginAnimation(System.Windows.Shapes.Shape.StrokeDashOffsetProperty, Anim(40, 0, 2.6, 0.25));
            var land = new System.Windows.Media.Animation.BackEase { Amplitude = 0.4, EasingMode = System.Windows.Media.Animation.EasingMode.EaseOut };
            for (int i = 0; i < floors; i++)
            {
                double top = ground - (i + 1) * fh;
                double begin = 0.55 + 0.32 * i;
                var color = lotColors[i % lotColors.Length];
                var floor = new System.Windows.Controls.Border
                {
                    Width = fw, Height = fh - 4, CornerRadius = new CornerRadius(2), BorderThickness = new Thickness(1.2),
                    BorderBrush = SplashBrush("#AA22E4FF"), Background = SplashBrush("#1822E4FF"), Opacity = 0
                };
                // fenetres stylisees
                var win = new System.Windows.Controls.StackPanel { Orientation = System.Windows.Controls.Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
                for (int k = 0; k < 6; k++) win.Children.Add(new System.Windows.Shapes.Rectangle { Width = 12, Height = 14, Margin = new Thickness(5, 0, 5, 0), Fill = SplashBrush("#3322E4FF"), Stroke = SplashBrush("#6622E4FF"), StrokeThickness = 0.8 });
                floor.Child = win;
                var slab = new System.Windows.Shapes.Rectangle { Width = fw + 10, Height = 4, Fill = SplashBrush(color), Opacity = 0, RadiusX = 1.5, RadiusY = 1.5 };
                slab.Effect = new System.Windows.Media.Effects.DropShadowEffect { Color = ((System.Windows.Media.SolidColorBrush)slab.Fill).Color, BlurRadius = 10, ShadowDepth = 0, Opacity = 0.9 };
                var tag = new System.Windows.Controls.TextBlock { Text = "N" + i, FontFamily = new System.Windows.Media.FontFamily("Bahnschrift, Segoe UI"), FontSize = 11, Foreground = SplashBrush(color), Opacity = 0 };
                System.Windows.Controls.Canvas.SetLeft(floor, x0); System.Windows.Controls.Canvas.SetTop(floor, top + 4);
                System.Windows.Controls.Canvas.SetLeft(slab, x0 - 5); System.Windows.Controls.Canvas.SetTop(slab, top + fh - 4);
                System.Windows.Controls.Canvas.SetLeft(tag, x0 - 34); System.Windows.Controls.Canvas.SetTop(tag, top + 12);
                SplashBuild.Children.Add(floor); SplashBuild.Children.Add(slab); SplashBuild.Children.Add(tag);
                var drop = new System.Windows.Media.TranslateTransform(0, -36);
                floor.RenderTransform = drop;
                drop.BeginAnimation(System.Windows.Media.TranslateTransform.YProperty, Anim(-36, 0, 0.55, begin, false, land));
                floor.BeginAnimation(OpacityProperty, Anim(0, 1, 0.3, begin));
                slab.BeginAnimation(OpacityProperty, Anim(0, 1, 0.25, begin + 0.2));
                tag.BeginAnimation(OpacityProperty, Anim(0, 1, 0.3, begin + 0.25));
            }
            AddSplashCrane(x0, fw, ground, ground - floors * fh, outEase);
            // trait de metre : une ligne lumineuse qui balaie le batiment de bas en haut
            var gauge = new System.Windows.Shapes.Rectangle { Width = fw + 30, Height = 2, Opacity = 0 };
            var gaugeFill = new System.Windows.Media.LinearGradientBrush { StartPoint = new Point(0, 0), EndPoint = new Point(1, 0) };
            gaugeFill.GradientStops.Add(new System.Windows.Media.GradientStop(System.Windows.Media.Color.FromArgb(0, 0xFF, 0xB4, 0x5C), 0));
            gaugeFill.GradientStops.Add(new System.Windows.Media.GradientStop(System.Windows.Media.Color.FromArgb(0xFF, 0xFF, 0xB4, 0x5C), 0.5));
            gaugeFill.GradientStops.Add(new System.Windows.Media.GradientStop(System.Windows.Media.Color.FromArgb(0, 0xFF, 0xB4, 0x5C), 1));
            gauge.Fill = gaugeFill;
            gauge.Effect = new System.Windows.Media.Effects.DropShadowEffect { Color = System.Windows.Media.Color.FromRgb(0xFF, 0xB4, 0x5C), BlurRadius = 14, ShadowDepth = 0, Opacity = 1 };
            System.Windows.Controls.Canvas.SetLeft(gauge, x0 - 15);
            SplashBuild.Children.Add(gauge);
            double gaugeBegin = 0.55 + 0.32 * floors;
            gauge.BeginAnimation(System.Windows.Controls.Canvas.TopProperty, Anim(ground, ground - floors * fh, 0.9, gaugeBegin, false, new System.Windows.Media.Animation.SineEase { EasingMode = System.Windows.Media.Animation.EasingMode.EaseInOut }));
            var gfade = new System.Windows.Media.Animation.DoubleAnimationUsingKeyFrames { BeginTime = System.TimeSpan.FromSeconds(gaugeBegin), Duration = new Duration(System.TimeSpan.FromSeconds(1.1)) };
            gfade.KeyFrames.Add(new System.Windows.Media.Animation.LinearDoubleKeyFrame(0, System.Windows.Media.Animation.KeyTime.FromPercent(0)));
            gfade.KeyFrames.Add(new System.Windows.Media.Animation.LinearDoubleKeyFrame(1, System.Windows.Media.Animation.KeyTime.FromPercent(0.15)));
            gfade.KeyFrames.Add(new System.Windows.Media.Animation.LinearDoubleKeyFrame(1, System.Windows.Media.Animation.KeyTime.FromPercent(0.8)));
            gfade.KeyFrames.Add(new System.Windows.Media.Animation.LinearDoubleKeyFrame(0, System.Windows.Media.Animation.KeyTime.FromPercent(1)));
            gauge.BeginAnimation(OpacityProperty, gfade);

            // ---- Bordereau : les lots apparaissent et leur barre se remplit (longueurs decoratives, aucun chiffre)
            SplashBoq.Children.Clear();
            SplashBoqCard.BeginAnimation(OpacityProperty, Anim(0, 1, 0.5, 0.6));
            SplashBoq.Children.Add(new System.Windows.Controls.TextBlock
            {
                Text = "Bordereau des quantités", FontFamily = new System.Windows.Media.FontFamily("Bahnschrift SemiBold, Bahnschrift, Segoe UI"),
                FontSize = 13, Foreground = SplashBrush("#FFE6F1FF"), Margin = new Thickness(0, 0, 0, 10)
            });
            string[] lots = { "Terrassement", "Gros œuvre", "Maçonnerie", "Menuiseries", "Plomberie", "Finitions" };
            double[] fill = { 0.55, 1.0, 0.8, 0.45, 0.35, 0.7 };
            for (int i = 0; i < lots.Length; i++)
            {
                double begin = 0.9 + 0.3 * i;
                var row = new System.Windows.Controls.StackPanel { Margin = new Thickness(0, 0, 0, 7), Opacity = 0 };
                var name = new System.Windows.Controls.StackPanel { Orientation = System.Windows.Controls.Orientation.Horizontal };
                name.Children.Add(new System.Windows.Shapes.Rectangle { Width = 7, Height = 7, Fill = SplashBrush(lotColors[i]), Margin = new Thickness(0, 1, 7, 0), VerticalAlignment = VerticalAlignment.Center });
                name.Children.Add(new System.Windows.Controls.TextBlock { Text = lots[i], FontFamily = new System.Windows.Media.FontFamily("Bahnschrift, Segoe UI"), FontSize = 11.5, Foreground = SplashBrush("#FFB9CBE6") });
                row.Children.Add(name);
                var track = new System.Windows.Controls.Grid { Height = 4, Margin = new Thickness(14, 4, 0, 0) };
                track.Children.Add(new System.Windows.Controls.Border { CornerRadius = new CornerRadius(2), Background = SplashBrush("#1FFFFFFF") });
                var bar = new System.Windows.Controls.Border { CornerRadius = new CornerRadius(2), Background = SplashBrush(lotColors[i]), HorizontalAlignment = HorizontalAlignment.Left, Width = 0 };
                bar.Effect = new System.Windows.Media.Effects.DropShadowEffect { Color = ((System.Windows.Media.SolidColorBrush)bar.Background).Color, BlurRadius = 8, ShadowDepth = 0, Opacity = 0.8 };
                track.Children.Add(bar);
                row.Children.Add(track);
                SplashBoq.Children.Add(row);
                row.BeginAnimation(OpacityProperty, Anim(0, 1, 0.3, begin));
                bar.BeginAnimation(WidthProperty, Anim(0, 216 * fill[i], 0.6, begin + 0.1, false, outEase));
            }
            var total = new System.Windows.Controls.Border { BorderThickness = new Thickness(0, 1, 0, 0), BorderBrush = SplashBrush("#4422E4FF"), Padding = new Thickness(0, 7, 0, 0), Margin = new Thickness(0, 3, 0, 0), Opacity = 0 };
            total.Child = new System.Windows.Controls.TextBlock { Text = "Devis prêt  ✓", FontFamily = new System.Windows.Media.FontFamily("Bahnschrift SemiBold, Bahnschrift, Segoe UI"), FontSize = 12.5, Foreground = SplashBrush("#FF21E6A1") };
            SplashBoq.Children.Add(total);
            total.BeginAnimation(OpacityProperty, Anim(0, 1, 0.35, 0.9 + 0.3 * lots.Length + 0.2));

            // ---- Etapes qui s'allument au rythme de la barre
            SplashSteps.Children.Clear();
            string[] steps = { "Maquette", "Métré", "Prix", "Devis", "Planning 4D", "Suivi" };
            for (int i = 0; i < steps.Length; i++)
            {
                double at = 0.3 + SplashBarSeconds * (i + 0.5) / steps.Length;
                var chip = new System.Windows.Controls.Border
                {
                    CornerRadius = new CornerRadius(11), BorderThickness = new Thickness(1), Padding = new Thickness(10, 3, 10, 3), Margin = new Thickness(3, 0, 3, 4),
                    BorderBrush = SplashBrush("#33FFFFFF"), Background = SplashBrush("#0AFFFFFF")
                };
                var label = new System.Windows.Controls.TextBlock { Text = steps[i], FontFamily = new System.Windows.Media.FontFamily("Bahnschrift, Segoe UI"), FontSize = 11.5, Foreground = SplashBrush("#FF5F7AA3") };
                chip.Child = label;
                SplashSteps.Children.Add(chip);
                var on = SplashBrush(lotColors[i]).Color;
                var bb = new System.Windows.Media.SolidColorBrush(System.Windows.Media.Color.FromArgb(0x33, 0xFF, 0xFF, 0xFF)); chip.BorderBrush = bb;
                bb.BeginAnimation(System.Windows.Media.SolidColorBrush.ColorProperty, new System.Windows.Media.Animation.ColorAnimation(on, new Duration(System.TimeSpan.FromSeconds(0.3))) { BeginTime = System.TimeSpan.FromSeconds(at) });
                var bg = new System.Windows.Media.SolidColorBrush(System.Windows.Media.Color.FromArgb(0x0A, 0xFF, 0xFF, 0xFF)); chip.Background = bg;
                bg.BeginAnimation(System.Windows.Media.SolidColorBrush.ColorProperty, new System.Windows.Media.Animation.ColorAnimation(System.Windows.Media.Color.FromArgb(0x26, on.R, on.G, on.B), new Duration(System.TimeSpan.FromSeconds(0.3))) { BeginTime = System.TimeSpan.FromSeconds(at) });
                var fg = new System.Windows.Media.SolidColorBrush(System.Windows.Media.Color.FromRgb(0x5F, 0x7A, 0xA3)); label.Foreground = fg;
                fg.BeginAnimation(System.Windows.Media.SolidColorBrush.ColorProperty, new System.Windows.Media.Animation.ColorAnimation(System.Windows.Media.Colors.White, new Duration(System.TimeSpan.FromSeconds(0.3))) { BeginTime = System.TimeSpan.FromSeconds(at) });
                var pop = new System.Windows.Media.ScaleTransform(1, 1); chip.RenderTransform = pop; chip.RenderTransformOrigin = new Point(0.5, 0.5);
                var popAnim = new System.Windows.Media.Animation.DoubleAnimationUsingKeyFrames { BeginTime = System.TimeSpan.FromSeconds(at), Duration = new Duration(System.TimeSpan.FromSeconds(0.35)) };
                popAnim.KeyFrames.Add(new System.Windows.Media.Animation.LinearDoubleKeyFrame(1, System.Windows.Media.Animation.KeyTime.FromPercent(0)));
                popAnim.KeyFrames.Add(new System.Windows.Media.Animation.LinearDoubleKeyFrame(1.12, System.Windows.Media.Animation.KeyTime.FromPercent(0.4)));
                popAnim.KeyFrames.Add(new System.Windows.Media.Animation.LinearDoubleKeyFrame(1, System.Windows.Media.Animation.KeyTime.FromPercent(1)));
                pop.BeginAnimation(System.Windows.Media.ScaleTransform.ScaleXProperty, popAnim);
                pop.BeginAnimation(System.Windows.Media.ScaleTransform.ScaleYProperty, popAnim);
            }

            // ---- Texte d'etat qui suit les etapes
            string[] status =
            {
                "Lecture de la maquette Revit…", "Métré niveau par niveau…", "Application des prix unitaires…",
                "Préparation du devis…", "Planning 4D du chantier…", "Suivi de chantier prêt"
            };
            var text = new System.Windows.Media.Animation.ObjectAnimationUsingKeyFrames { Duration = new Duration(System.TimeSpan.FromSeconds(SplashBarSeconds + 1.0)) };
            text.KeyFrames.Add(new System.Windows.Media.Animation.DiscreteObjectKeyFrame("Préparation de l'espace de travail…", System.Windows.Media.Animation.KeyTime.FromTimeSpan(System.TimeSpan.Zero)));
            for (int i = 0; i < status.Length; i++)
            {
                double at = 0.3 + SplashBarSeconds * (i + 0.5) / status.Length;
                text.KeyFrames.Add(new System.Windows.Media.Animation.DiscreteObjectKeyFrame(status[i], System.Windows.Media.Animation.KeyTime.FromTimeSpan(System.TimeSpan.FromSeconds(at))));
            }
            text.FillBehavior = System.Windows.Media.Animation.FillBehavior.HoldEnd;
            SplashStatus.BeginAnimation(System.Windows.Controls.TextBlock.TextProperty, text);
        }

        /// <summary>
        /// 0.170.0 : effets supplementaires de l'ouverture (affichage seulement, tous arretes a la fermeture) :
        /// rayons de lumiere derriere l'embleme, points en orbite, sous-titre ecrit lettre par lettre,
        /// eclat de lumiere a la fin du chargement, grue a tour a cote du batiment.
        /// </summary>
        private void StartSplashExtras(System.Windows.Media.Animation.IEasingFunction outEase, System.Windows.Media.Animation.IEasingFunction inOut)
        {
            try
            {
                // ---- Rayons : 14 faisceaux fins partant du centre, degrade qui s'eteint vers l'exterieur
                var rays = new System.Windows.Media.PathGeometry();
                const int n = 14; const double c = 300, r = 300;
                for (int i = 0; i < n; i++)
                {
                    double a = 2 * System.Math.PI * i / n, half = 0.045 + (i % 3) * 0.02;
                    var f = new System.Windows.Media.PathFigure { StartPoint = new Point(c, c), IsClosed = true, IsFilled = true };
                    f.Segments.Add(new System.Windows.Media.LineSegment(new Point(c + r * System.Math.Cos(a - half), c + r * System.Math.Sin(a - half)), false));
                    f.Segments.Add(new System.Windows.Media.LineSegment(new Point(c + r * System.Math.Cos(a + half), c + r * System.Math.Sin(a + half)), false));
                    rays.Figures.Add(f);
                }
                SplashRays.Data = rays;
                var rayFill = new System.Windows.Media.RadialGradientBrush();
                rayFill.GradientStops.Add(new System.Windows.Media.GradientStop(System.Windows.Media.Color.FromArgb(0x30, 0x22, 0xE4, 0xFF), 0.12));
                rayFill.GradientStops.Add(new System.Windows.Media.GradientStop(System.Windows.Media.Color.FromArgb(0x16, 0x8B, 0x6C, 0xFF), 0.5));
                rayFill.GradientStops.Add(new System.Windows.Media.GradientStop(System.Windows.Media.Color.FromArgb(0x00, 0x8B, 0x6C, 0xFF), 1));
                rayFill.Freeze();
                SplashRays.Fill = rayFill;
                SplashRays.BeginAnimation(OpacityProperty, Anim(0, 1, 1.2, 0.4, false, outEase));
                SplashRaysSpin.BeginAnimation(System.Windows.Media.RotateTransform.AngleProperty, Anim(0, 360, 40, 0, true));

                // ---- Points en orbite (rayon 103, entre l'anneau gradue et les arcs)
                SplashOrbit.Children.Clear();
                string[] oc = { "#FF22E4FF", "#FF8B6CFF", "#FFFF8A00" };
                for (int i = 0; i < 3; i++)
                {
                    double a = 2 * System.Math.PI * i / 3, s = i == 0 ? 7 : 5;
                    var col = SplashBrush(oc[i]);
                    var dot = new System.Windows.Shapes.Ellipse { Width = s, Height = s, Fill = col };
                    dot.Effect = new System.Windows.Media.Effects.DropShadowEffect { Color = col.Color, BlurRadius = 12, ShadowDepth = 0, Opacity = 1 };
                    System.Windows.Controls.Canvas.SetLeft(dot, 103 * System.Math.Cos(a) - s / 2);
                    System.Windows.Controls.Canvas.SetTop(dot, 103 * System.Math.Sin(a) - s / 2);
                    SplashOrbit.Children.Add(dot);
                }
                SplashOrbit.BeginAnimation(OpacityProperty, Anim(0, 1, 0.6, 0.7, false, outEase));
                SplashOrbitSpin.BeginAnimation(System.Windows.Media.RotateTransform.AngleProperty, Anim(0, 360, 4.5, 0, true));

                // ---- Sous-titre ecrit lettre par lettre, avec un curseur, largeur figee (le texte ne bouge pas)
                string tag = SplashTagline.Tag as string ?? SplashTagline.Text;
                SplashTagline.Tag = tag;
                if (double.IsNaN(SplashTagline.Width))
                {
                    SplashTagline.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
                    SplashTagline.Width = SplashTagline.DesiredSize.Width + 10;
                    SplashTagline.TextAlignment = TextAlignment.Left;
                }
                double t0 = 0.95, step = 0.028;
                var type = new System.Windows.Media.Animation.ObjectAnimationUsingKeyFrames { FillBehavior = System.Windows.Media.Animation.FillBehavior.HoldEnd };
                type.KeyFrames.Add(new System.Windows.Media.Animation.DiscreteObjectKeyFrame(string.Empty, System.Windows.Media.Animation.KeyTime.FromTimeSpan(System.TimeSpan.Zero)));
                for (int i = 1; i <= tag.Length; i++)
                    type.KeyFrames.Add(new System.Windows.Media.Animation.DiscreteObjectKeyFrame(tag.Substring(0, i) + "▍", System.Windows.Media.Animation.KeyTime.FromTimeSpan(System.TimeSpan.FromSeconds(t0 + step * i))));
                double end = t0 + step * tag.Length;
                // le curseur clignote deux fois puis disparait
                for (int k = 0; k < 4; k++)
                    type.KeyFrames.Add(new System.Windows.Media.Animation.DiscreteObjectKeyFrame(k % 2 == 0 ? tag + " " : tag + "▍", System.Windows.Media.Animation.KeyTime.FromTimeSpan(System.TimeSpan.FromSeconds(end + 0.22 * (k + 1)))));
                type.KeyFrames.Add(new System.Windows.Media.Animation.DiscreteObjectKeyFrame(tag, System.Windows.Media.Animation.KeyTime.FromTimeSpan(System.TimeSpan.FromSeconds(end + 1.1))));
                SplashTagline.BeginAnimation(System.Windows.Controls.TextBlock.TextProperty, type);

                // ---- Eclat de lumiere au centre quand le chargement se termine (avec l'onde de choc)
                double at = SplashBarSeconds + 0.2;
                var bloom = new System.Windows.Media.Animation.DoubleAnimationUsingKeyFrames { BeginTime = System.TimeSpan.FromSeconds(at), Duration = new Duration(System.TimeSpan.FromSeconds(0.8)) };
                bloom.KeyFrames.Add(new System.Windows.Media.Animation.LinearDoubleKeyFrame(0, System.Windows.Media.Animation.KeyTime.FromPercent(0)));
                bloom.KeyFrames.Add(new System.Windows.Media.Animation.EasingDoubleKeyFrame(0.9, System.Windows.Media.Animation.KeyTime.FromPercent(0.18), outEase));
                bloom.KeyFrames.Add(new System.Windows.Media.Animation.EasingDoubleKeyFrame(0, System.Windows.Media.Animation.KeyTime.FromPercent(1), inOut));
                SplashBloom.BeginAnimation(OpacityProperty, bloom);
                SplashBloomScale.BeginAnimation(System.Windows.Media.ScaleTransform.ScaleXProperty, Anim(0.5, 1.7, 0.8, at, false, outEase));
                SplashBloomScale.BeginAnimation(System.Windows.Media.ScaleTransform.ScaleYProperty, Anim(0.5, 1.7, 0.8, at, false, outEase));
            }
            catch (System.Exception ex)
            {
                DanCI.BOQ.Core.Diagnostics.BoqLog.Warn("Écran d'ouverture, effets supplémentaires : " + ex.Message);
            }
        }

        /// <summary>0.170.0 : grue a tour a droite du batiment : le mat se dresse, la fleche apparait, le chariot et le crochet vont et viennent.</summary>
        private void AddSplashCrane(double x0, double fw, double ground, double topY, System.Windows.Media.Animation.IEasingFunction outEase)
        {
            var steel = SplashBrush("#FFFFC233");
            var dim = SplashBrush("#99FFC233");
            double mx = x0 + fw + 14, mastTop = topY - 26, jibLeft = x0 + 18, jibRight = mx + 12;
            var crane = new System.Windows.Controls.Canvas { Opacity = 0 };
            // mat en treillis (deux montants + diagonales)
            var mast = new System.Windows.Shapes.Path { Stroke = steel, StrokeThickness = 1.2 };
            var mg = new System.Windows.Media.PathGeometry();
            var m1 = new System.Windows.Media.PathFigure { StartPoint = new Point(mx - 4, ground) };
            m1.Segments.Add(new System.Windows.Media.LineSegment(new Point(mx - 4, mastTop), true));
            var m2 = new System.Windows.Media.PathFigure { StartPoint = new Point(mx + 4, ground) };
            m2.Segments.Add(new System.Windows.Media.LineSegment(new Point(mx + 4, mastTop), true));
            mg.Figures.Add(m1); mg.Figures.Add(m2);
            for (double y = ground; y > mastTop + 8; y -= 12)
            {
                var d = new System.Windows.Media.PathFigure { StartPoint = new Point(mx - 4, y) };
                d.Segments.Add(new System.Windows.Media.LineSegment(new Point(mx + 4, y - 12), true));
                mg.Figures.Add(d);
            }
            mast.Data = mg;
            var grow = new System.Windows.Media.ScaleTransform(1, 0) { CenterY = ground };
            mast.RenderTransform = grow;
            crane.Children.Add(mast);
            // fleche et contre-fleche
            var jib = new System.Windows.Shapes.Path { Stroke = steel, StrokeThickness = 1.4, Opacity = 0 };
            var jg = new System.Windows.Media.PathGeometry();
            var j1 = new System.Windows.Media.PathFigure { StartPoint = new Point(jibLeft, mastTop) };
            j1.Segments.Add(new System.Windows.Media.LineSegment(new Point(jibRight, mastTop), true));
            var j2 = new System.Windows.Media.PathFigure { StartPoint = new Point(jibLeft, mastTop) };
            j2.Segments.Add(new System.Windows.Media.LineSegment(new Point(mx, mastTop - 14), true));
            j2.Segments.Add(new System.Windows.Media.LineSegment(new Point(jibRight, mastTop), true));
            jg.Figures.Add(j1); jg.Figures.Add(j2);
            jib.Data = jg;
            crane.Children.Add(jib);
            var counter = new System.Windows.Shapes.Rectangle { Width = 8, Height = 6, Fill = dim, Opacity = 0 };
            System.Windows.Controls.Canvas.SetLeft(counter, jibRight - 9); System.Windows.Controls.Canvas.SetTop(counter, mastTop + 1);
            crane.Children.Add(counter);
            // chariot + cable + crochet, qui vont et viennent le long de la fleche
            var hook = new System.Windows.Controls.Canvas { Opacity = 0 };
            hook.Children.Add(new System.Windows.Shapes.Rectangle { Width = 6, Height = 3, Fill = steel });
            var cable = new System.Windows.Shapes.Rectangle { Width = 0.8, Height = 34, Fill = dim };
            System.Windows.Controls.Canvas.SetLeft(cable, 2.6); System.Windows.Controls.Canvas.SetTop(cable, 3);
            hook.Children.Add(cable);
            var hk = new System.Windows.Shapes.Rectangle { Width = 5, Height = 4, Fill = steel, RadiusX = 1, RadiusY = 1 };
            System.Windows.Controls.Canvas.SetLeft(hk, 0.5); System.Windows.Controls.Canvas.SetTop(hk, 37);
            hook.Children.Add(hk);
            System.Windows.Controls.Canvas.SetTop(hook, mastTop + 1);
            crane.Children.Add(hook);
            SplashBuild.Children.Add(crane);

            crane.BeginAnimation(OpacityProperty, Anim(0, 1, 0.3, 0.4));
            grow.BeginAnimation(System.Windows.Media.ScaleTransform.ScaleYProperty, Anim(0, 1, 0.8, 0.4, false, outEase));
            jib.BeginAnimation(OpacityProperty, Anim(0, 1, 0.35, 1.15));
            counter.BeginAnimation(OpacityProperty, Anim(0, 1, 0.35, 1.2));
            hook.BeginAnimation(OpacityProperty, Anim(0, 1, 0.3, 1.35));
            var travel = Anim(mx - 14, jibLeft + 8, 1.3, 1.35, true, new System.Windows.Media.Animation.SineEase { EasingMode = System.Windows.Media.Animation.EasingMode.EaseInOut });
            travel.AutoReverse = true;
            hook.BeginAnimation(System.Windows.Controls.Canvas.LeftProperty, travel);
            var lift = Anim(28, 40, 0.65, 1.35, true, new System.Windows.Media.Animation.SineEase { EasingMode = System.Windows.Media.Animation.EasingMode.EaseInOut });
            lift.AutoReverse = true;
            cable.BeginAnimation(HeightProperty, lift);
            var hookY = Anim(31, 43, 0.65, 1.35, true, new System.Windows.Media.Animation.SineEase { EasingMode = System.Windows.Media.Animation.EasingMode.EaseInOut });
            hookY.AutoReverse = true;
            hk.BeginAnimation(System.Windows.Controls.Canvas.TopProperty, hookY);
            splashForever.Add((hook, System.Windows.Controls.Canvas.LeftProperty));
            splashForever.Add((cable, HeightProperty));
            splashForever.Add((hk, System.Windows.Controls.Canvas.TopProperty));
        }

        /// <summary>Animations sans fin de l'ouverture, arretees a sa fermeture.</summary>
        private readonly System.Collections.Generic.List<(UIElement Element, DependencyProperty Property)> splashForever =
            new System.Collections.Generic.List<(UIElement, DependencyProperty)>();

        private void StopSplashEffects()
        {
            try
            {
                foreach (var (el, prop) in splashForever) el.BeginAnimation(prop, null);
                splashForever.Clear();
                SplashRaysSpin.BeginAnimation(System.Windows.Media.RotateTransform.AngleProperty, null);
                SplashOrbitSpin.BeginAnimation(System.Windows.Media.RotateTransform.AngleProperty, null);
                if (SplashTagline.Tag is string tagline) { SplashTagline.BeginAnimation(System.Windows.Controls.TextBlock.TextProperty, null); SplashTagline.Text = tagline; }
                splashDecode?.Stop();
                splashDecode = null;
                foreach (var child in SplashLetters.Children)
                {
                    if (child is System.Windows.Controls.TextBlock b && b.Tag is string final) b.Text = final;
                }
                SplashTicksSpin.BeginAnimation(System.Windows.Media.RotateTransform.AngleProperty, null);
                SplashAuroraAMove.BeginAnimation(System.Windows.Media.TranslateTransform.XProperty, null);
                SplashAuroraAMove.BeginAnimation(System.Windows.Media.TranslateTransform.YProperty, null);
                SplashAuroraBMove.BeginAnimation(System.Windows.Media.TranslateTransform.XProperty, null);
                SplashShineX.BeginAnimation(System.Windows.Media.TranslateTransform.XProperty, null);
                SplashArcsSpin.BeginAnimation(System.Windows.Media.RotateTransform.AngleProperty, null);
                foreach (var child in SplashParticles.Children)
                {
                    if (child is UIElement d)
                    {
                        d.BeginAnimation(System.Windows.Controls.Canvas.TopProperty, null);
                        d.BeginAnimation(OpacityProperty, null);
                    }
                }
                SplashParticles.Children.Clear();
                SplashBuild.Children.Clear();
                SplashBoq.Children.Clear();
                SplashSteps.Children.Clear();
                SplashStatus.BeginAnimation(System.Windows.Controls.TextBlock.TextProperty, null);
            }
            catch (System.Exception ex)
            {
                DanCI.BOQ.Core.Diagnostics.BoqLog.Warn("Écran d'ouverture, arrêt des effets : " + ex.Message);
            }
        }

        // ---- Grand titre de la page (0.120.0) : decodage des lettres, tuile qui se retourne, trait qui s'allonge.
        private System.Windows.Threading.DispatcherTimer titleTimer;
        private static readonly System.Random TitleRandom = new System.Random();
        private const string TitleGlyphs = "ABCDEFGHIJKLMNOPQRSTUVWXYZ0123456789#%&";

        private void InitPageTitle()
        {
            var vm = ViewModel;
            if (vm == null) return;
            PageTitleText.Text = vm.PageTitle;
            PaintPageTitle();
            vm.PropertyChanged += (s, e) =>
            {
                if (e.PropertyName == nameof(BoqWindowViewModel.PageTitle)) { AnimatePageTitle(vm.PageTitle); AnimatePageArrival(); }
            };
            if (DanciEmblem.AnimationsAllowed)
            {
                var breathe = new System.Windows.Media.Animation.DoubleAnimation(1, 1.12, new Duration(System.TimeSpan.FromSeconds(1.3)))
                {
                    AutoReverse = true,
                    RepeatBehavior = System.Windows.Media.Animation.RepeatBehavior.Forever,
                    EasingFunction = new System.Windows.Media.Animation.SineEase()
                };
                PageHaloScale.BeginAnimation(System.Windows.Media.ScaleTransform.ScaleXProperty, breathe);
                PageHaloScale.BeginAnimation(System.Windows.Media.ScaleTransform.ScaleYProperty, breathe);
            }
            SizeUnderline(vm.PageTitle, false);
        }

        /// <summary>
        /// Grand titre (0.127.0) : couleur du style choisi (fonce sur fond clair, clair sur fond sombre) et
        /// reflet qui passe toutes les 5 s, d'une teinte voisine pour rester lisible.
        /// </summary>
        private void PaintPageTitle()
        {
            try
            {
                bool light = DanCI.BOQ.UI.Themes.ThemeColors.IsClassic;
                Color ink = (TryFindResource("Fx.Chic.Title") as SolidColorBrush)?.Color ?? (light ? Color.FromRgb(0x12, 0x30, 0x5A) : Colors.White);
                Color shine = light ? Color.FromRgb(0x0A, 0x9C, 0xC4) : Color.FromRgb(0xBF, 0xF6, 0xFF);
                var move = new TranslateTransform(-1, 0);
                var brush = new LinearGradientBrush { StartPoint = new Point(0, 0), EndPoint = new Point(1, 0), RelativeTransform = move };
                brush.GradientStops.Add(new GradientStop(ink, 0.35));
                brush.GradientStops.Add(new GradientStop(shine, 0.5));
                brush.GradientStops.Add(new GradientStop(ink, 0.65));
                PageTitleText.Foreground = brush;
                if (!DanciEmblem.AnimationsAllowed) return;
                var sweep = new System.Windows.Media.Animation.DoubleAnimationUsingKeyFrames
                {
                    Duration = new Duration(System.TimeSpan.FromSeconds(5)),
                    RepeatBehavior = System.Windows.Media.Animation.RepeatBehavior.Forever
                };
                sweep.KeyFrames.Add(new System.Windows.Media.Animation.DiscreteDoubleKeyFrame(-1, System.Windows.Media.Animation.KeyTime.FromTimeSpan(System.TimeSpan.Zero)));
                sweep.KeyFrames.Add(new System.Windows.Media.Animation.LinearDoubleKeyFrame(-1, System.Windows.Media.Animation.KeyTime.FromTimeSpan(System.TimeSpan.FromSeconds(1.5))));
                sweep.KeyFrames.Add(new System.Windows.Media.Animation.LinearDoubleKeyFrame(1, System.Windows.Media.Animation.KeyTime.FromTimeSpan(System.TimeSpan.FromSeconds(3.3))));
                sweep.KeyFrames.Add(new System.Windows.Media.Animation.DiscreteDoubleKeyFrame(1, System.Windows.Media.Animation.KeyTime.FromTimeSpan(System.TimeSpan.FromSeconds(5))));
                move.BeginAnimation(TranslateTransform.XProperty, sweep);
            }
            catch (System.Exception ex)
            {
                DanCI.BOQ.Core.Diagnostics.BoqLog.Warn("Couleur du grand titre non appliquée : " + ex.Message);
                PageTitleText.SetResourceReference(System.Windows.Controls.TextBlock.ForegroundProperty, "Fx.Chic.Title");
            }
        }

        private void AnimatePageTitle(string title)
        {
            title = title ?? string.Empty;
            titleTimer?.Stop();
            if (!DanciEmblem.AnimationsAllowed || title.Length == 0)
            {
                PageTitleText.Text = title;
                SizeUnderline(title, false);
                return;
            }
            // Tuile : retournement rapide avec petit rebond.
            PageTileFlip.BeginAnimation(System.Windows.Media.ScaleTransform.ScaleXProperty,
                new System.Windows.Media.Animation.DoubleAnimation(-1, 1, new Duration(System.TimeSpan.FromSeconds(0.55)))
                { EasingFunction = new System.Windows.Media.Animation.BackEase { EasingMode = System.Windows.Media.Animation.EasingMode.EaseOut, Amplitude = 0.4 } });
            // Lettres : chaque caractere defile au hasard puis se pose, de gauche a droite.
            int frame = 0;
            titleTimer = new System.Windows.Threading.DispatcherTimer { Interval = System.TimeSpan.FromMilliseconds(24) };
            titleTimer.Tick += (s, e) =>
            {
                frame++;
                double settled = frame / 1.4;
                var chars = new char[title.Length];
                for (int i = 0; i < title.Length; i++)
                {
                    char c = title[i];
                    chars[i] = c == ' ' || i < settled ? c : TitleGlyphs[TitleRandom.Next(TitleGlyphs.Length)];
                }
                PageTitleText.Text = new string(chars);
                if (settled >= title.Length)
                {
                    titleTimer.Stop();
                    PageTitleText.Text = title;
                }
            };
            titleTimer.Start();
            SizeUnderline(title, true);
        }

        /// <summary>
        /// Arrivee de la page (0.144.0) : la nouvelle page apparait en fondu en glissant de quelques pixels vers le haut
        /// (0,28 s). Purement visuel ; sans animations (Bureau a distance, reglage Windows), rien ne bouge.
        /// </summary>
        private void AnimatePageArrival()
        {
            try
            {
                if (!DanciEmblem.AnimationsAllowed || PageTabs == null) return;
                var shift = PageTabs.RenderTransform as TranslateTransform;
                if (shift == null || shift.IsFrozen) { shift = new TranslateTransform(); PageTabs.RenderTransform = shift; }
                var ease = new System.Windows.Media.Animation.CubicEase { EasingMode = System.Windows.Media.Animation.EasingMode.EaseOut };
                var time = new Duration(System.TimeSpan.FromSeconds(0.28));
                var fade = new System.Windows.Media.Animation.DoubleAnimation(0.25, 1, time) { EasingFunction = ease, FillBehavior = System.Windows.Media.Animation.FillBehavior.Stop };
                var slide = new System.Windows.Media.Animation.DoubleAnimation(12, 0, time) { EasingFunction = ease, FillBehavior = System.Windows.Media.Animation.FillBehavior.Stop };
                PageTabs.BeginAnimation(OpacityProperty, fade);
                shift.BeginAnimation(TranslateTransform.YProperty, slide);
            }
            catch (System.Exception ex)
            {
                DanCI.BOQ.Core.Diagnostics.BoqLog.Warn("Animation de page ignorée : " + ex.Message);
            }
        }

        private void SizeUnderline(string title, bool animate)
        {
            double target = System.Math.Max(40, System.Math.Min(260, 30 + (title ?? string.Empty).Length * 7));
            if (!animate || !DanciEmblem.AnimationsAllowed)
            {
                PageUnderline.BeginAnimation(WidthProperty, null);
                PageUnderline.Width = target;
                return;
            }
            PageUnderline.BeginAnimation(WidthProperty,
                new System.Windows.Media.Animation.DoubleAnimation(0, target, new Duration(System.TimeSpan.FromSeconds(0.7)))
                { EasingFunction = new System.Windows.Media.Animation.CubicEase { EasingMode = System.Windows.Media.Animation.EasingMode.EaseOut } });
        }

        // ---- Recherche d'onglet dans la navigation (0.120.0) : filtre sans accents ni majuscules.
        private static string Fold(string text)
        {
            if (string.IsNullOrEmpty(text)) return string.Empty;
            var d = text.Normalize(System.Text.NormalizationForm.FormD);
            var sb = new System.Text.StringBuilder(d.Length);
            foreach (char c in d)
            {
                if (System.Globalization.CharUnicodeInfo.GetUnicodeCategory(c) != System.Globalization.UnicodeCategory.NonSpacingMark) sb.Append(char.ToLowerInvariant(c));
            }
            return sb.ToString();
        }

        private void NavSearch_TextChanged(object sender, System.Windows.Controls.TextChangedEventArgs e)
        {
            string q = Fold(NavSearch.Text.Trim());
            bool filtering = q.Length > 0;
            NavSearchHint.Visibility = NavSearch.Text.Length == 0 ? Visibility.Visible : Visibility.Collapsed;
            var groupStyle = TryFindResource("Fx.NavGroup");
            UIElement header = null;
            bool headerHasMatch = false, any = false;
            void CloseHeader()
            {
                if (header != null) header.Visibility = !filtering || headerHasMatch ? Visibility.Visible : Visibility.Collapsed;
            }
            // Les deux premiers enfants sont la recherche et le message « aucun onglet ».
            for (int i = 2; i < NavStack.Children.Count; i++)
            {
                var child = NavStack.Children[i];
                if (child is System.Windows.Controls.StackPanel sp && sp.Style == groupStyle)
                {
                    CloseHeader();
                    header = sp;
                    headerHasMatch = false;
                }
                else if (child is System.Windows.Controls.RadioButton rb)
                {
                    bool match = !filtering || Fold(System.Convert.ToString(rb.Content)).Contains(q);
                    rb.Visibility = match ? Visibility.Visible : Visibility.Collapsed;
                    headerHasMatch |= match && filtering;
                    any |= match;
                }
                else
                {
                    child.Visibility = filtering ? Visibility.Collapsed : Visibility.Visible;
                }
            }
            CloseHeader();
            NavSearchEmpty.Visibility = filtering && !any ? Visibility.Visible : Visibility.Collapsed;
        }

        private void NavSearch_PreviewKeyDown(object sender, System.Windows.Input.KeyEventArgs e)
        {
            if (e.Key == System.Windows.Input.Key.Escape)
            {
                NavSearch.Clear();
                e.Handled = true;
            }
            else if (e.Key == System.Windows.Input.Key.Enter)
            {
                foreach (var child in NavStack.Children)
                {
                    if (child is System.Windows.Controls.RadioButton rb && rb.Visibility == Visibility.Visible)
                    {
                        rb.IsChecked = true;
                        NavSearch.Clear();
                        break;
                    }
                }
                e.Handled = true;
            }
        }

        private void NavSearch_Focus(object sender, System.Windows.Input.KeyboardFocusChangedEventArgs e)
        {
            NavSearchFrame.BorderBrush = NavSearch.IsKeyboardFocusWithin
                ? (System.Windows.Media.Brush)(TryFindResource("Fx.Cyan") ?? System.Windows.Media.Brushes.Cyan)
                : (System.Windows.Media.Brush)TryFindResource("Fx.Line");
        }

        private void Window_PreviewKeyDown(object sender, System.Windows.Input.KeyEventArgs e)
        {
            if (e.Key == System.Windows.Input.Key.K && (System.Windows.Input.Keyboard.Modifiers & System.Windows.Input.ModifierKeys.Control) != 0)
            {
                NavSearch.Focus();
                NavSearch.SelectAll();
                e.Handled = true;
            }
        }

        private void Splash_Click(object sender, System.Windows.Input.MouseButtonEventArgs e) => HideSplash();

        // ---- Mode presentation (0.123.0) : plein ecran sans le menu de gauche ; un second clic revient.
        private bool presenting;
        private WindowState stateBeforePresenting;

        private void PresentationMode_Click(object sender, RoutedEventArgs e)
        {
            try
            {
                presenting = !presenting;
                if (presenting)
                {
                    stateBeforePresenting = WindowState;
                    NavColumn.Width = new GridLength(0);
                    WindowState = WindowState.Maximized;
                    PresentationText.Text = "✕  Quitter la présentation";
                }
                else
                {
                    NavColumn.Width = new GridLength(238);
                    WindowState = stateBeforePresenting;
                    PresentationText.Text = "▣  Mode présentation";
                }
            }
            catch (System.Exception ex) { DanCI.BOQ.Core.Diagnostics.BoqLog.Error("Mode présentation.", ex); }
        }

        // ---- Garde-fou (0.122.1) : la fenetre vit sur le fil de Revit. Une exception d'affichage non
        // interceptee (animation, dessin, liaison) fermerait Revit sans prevenir. Tant que la fenetre est
        // ouverte, ces exceptions sont journalisees (%AppData%\DanCI\BOQ\logs) et absorbees ; un message
        // s'affiche dans la barre d'etat. Rien n'est absorbe une fois la fenetre fermee.
        private int absorbed;

        private void GuardDispatcher()
        {
            System.Windows.Threading.DispatcherUnhandledExceptionEventHandler handler = (s, e) =>
            {
                absorbed++;
                if (absorbed <= 20)
                    DanCI.BOQ.Core.Diagnostics.BoqLog.Error("Fenêtre DanCI : exception d'affichage absorbée (Revit n'est pas fermé).", e.Exception);
                e.Handled = true;
                if (absorbed == 1 && DataContext is BoqWindowViewModel vm)
                {
                    try
                    {
                        vm.Status = "Un incident d'affichage a été évité (Revit reste ouvert). Détail dans le journal DanCI : " +
                                    (e.Exception?.GetType().Name ?? "exception") + " — " + (e.Exception?.Message ?? string.Empty);
                    }
                    catch (System.Exception) { /* la barre d'etat elle-meme ne doit jamais relancer l'incident */ }
                }
            };
            Dispatcher.UnhandledException += handler;
            Closed += (s, e) => Dispatcher.UnhandledException -= handler;
        }

        // ---- Bande defilante du tableau de bord : la liste est doublee, on la fait glisser de la moitie de sa
        // largeur puis on recommence (sans couture). Vitesse constante ; survol = pause.
        private System.Windows.Media.Animation.AnimationClock tickerClock;
        // Vitesses proposees par le bouton « 1× » (pixels par seconde) : normale, rapide, lente.
        private static readonly (double Speed, string Label)[] TickerSpeeds = { (55.0, "1×"), (110.0, "2×"), (28.0, "½×") };
        private int tickerSpeedIndex;
        private bool tickerPaused;          // pause demandee par le bouton (le survol ne la leve pas)
        private System.Windows.Threading.DispatcherTimer tickerClockTimer;

        private void TickerStrip_SizeChanged(object sender, SizeChangedEventArgs e)
        {
            if (!e.WidthChanged) return;
            RestartTicker();
            StartTickerClock();
        }

        /// <summary>Relance le defilement a la vitesse choisie (et le laisse en pause si l'utilisateur l'a demande).</summary>
        private void RestartTicker()
        {
            double half = TickerStrip.ActualWidth / 2;
            tickerClock?.Controller?.Stop();
            if (half < 10)
            {
                TickerShift.ApplyAnimationClock(System.Windows.Media.TranslateTransform.XProperty, null);
                return;
            }
            var anim = new System.Windows.Media.Animation.DoubleAnimation(0, -half,
                new Duration(System.TimeSpan.FromSeconds(half / TickerSpeeds[tickerSpeedIndex].Speed)))
            {
                RepeatBehavior = System.Windows.Media.Animation.RepeatBehavior.Forever
            };
            tickerClock = anim.CreateClock();
            TickerShift.ApplyAnimationClock(System.Windows.Media.TranslateTransform.XProperty, tickerClock);
            if (tickerPaused) tickerClock.Controller?.Pause();
        }

        /// <summary>Horloge de la bande LIVE : mise a jour chaque seconde, arretee a la fermeture.</summary>
        private void StartTickerClock()
        {
            if (tickerClockTimer != null) return;
            tickerClockTimer = new System.Windows.Threading.DispatcherTimer { Interval = System.TimeSpan.FromSeconds(1) };
            tickerClockTimer.Tick += (s, e) => TickerClock.Text = System.DateTime.Now.ToString("HH:mm:ss");
            TickerClock.Text = System.DateTime.Now.ToString("HH:mm:ss");
            tickerClockTimer.Start();
            Closed += (s, e) => tickerClockTimer?.Stop();
        }

        private void TickerPause_Click(object sender, RoutedEventArgs e)
        {
            tickerPaused = !tickerPaused;
            if (tickerPaused) tickerClock?.Controller?.Pause(); else tickerClock?.Controller?.Resume();
            // Icone : deux barres = pause ; triangle = lecture.
            TickerPauseIcon.Data = System.Windows.Media.Geometry.Parse(tickerPaused ? "M7,4 L19,12 L7,20 Z" : "M6,4 H10 V20 H6 Z M14,4 H18 V20 H14 Z");
            TickerPauseButton.ToolTip = tickerPaused ? "Reprendre le défilement" : "Mettre en pause le défilement";
        }

        private void TickerSpeed_Click(object sender, RoutedEventArgs e)
        {
            tickerSpeedIndex = (tickerSpeedIndex + 1) % TickerSpeeds.Length;
            TickerSpeedButton.Content = TickerSpeeds[tickerSpeedIndex].Label;
            RestartTicker();
        }

        private void Ticker_MouseEnter(object sender, System.Windows.Input.MouseEventArgs e) => tickerClock?.Controller?.Pause();

        private void Ticker_MouseLeave(object sender, System.Windows.Input.MouseEventArgs e)
        {
            if (!tickerPaused) tickerClock?.Controller?.Resume();
        }

        // ---- Guide illustre : vraies captures des onglets, puis guide PDF genere par l'extension.
        private static readonly (int Tab, string Key)[] GuideScreens =
        {
            (0, "fenetre"), (1, "boq"), (2, "audit"), (3, "forfaits"), (12, "bpu"), (13, "descriptif"), (14, "temps"), (15, "sousdetail"), (8, "planning"), (11, "parametres")
        };

        /// <summary>
        /// 0.180.0 : guide illustre lance depuis le ruban. Attend que la fenetre soit dessinee, passe l'ecran
        /// d'ouverture (sinon il apparaitrait sur les captures), puis fait comme le bouton « Guide illustré ».
        /// </summary>
        public void StartUserGuide()
        {
            if (splashPlayed)
            {
                SkipSplash();
                UserGuide_Click(this, null);
                return;
            }
            System.EventHandler handler = null;
            handler = (s, e) =>
            {
                ContentRendered -= handler;
                Dispatcher.BeginInvoke(System.Windows.Threading.DispatcherPriority.ApplicationIdle, new System.Action(() =>
                {
                    SkipSplash();
                    UserGuide_Click(this, null);
                }));
            };
            ContentRendered += handler;
        }

        private async void UserGuide_Click(object sender, RoutedEventArgs e)
        {
            var vm = ViewModel;
            int tab = vm.SelectedTab, sub = vm.SettingsSubTab;
            var shots = new System.Collections.Generic.Dictionary<string, byte[]>();
            try
            {
                vm.Status = "Guide illustré : capture des onglets en cours…";
                foreach (var (index, key) in GuideScreens)
                {
                    if (index == BoqWindowViewModel.SettingsTab) vm.SettingsSubTab = 6; // Parametres du projet > Reglages du metre
                    vm.SelectedTab = index;
                    // Laisser WPF afficher l'onglet (mise en page et rendu) avant la capture.
                    await Dispatcher.InvokeAsync(() => { }, System.Windows.Threading.DispatcherPriority.ApplicationIdle);
                    await System.Threading.Tasks.Task.Delay(350);
                    await Dispatcher.InvokeAsync(() => { }, System.Windows.Threading.DispatcherPriority.ApplicationIdle);
                    byte[] png = Capture();
                    if (png != null) shots[key] = png;
                }
            }
            catch (System.Exception ex)
            {
                vm.Status = "Guide illustré : captures incomplètes (" + ex.Message + "), le guide est créé avec les maquettes.";
            }
            finally
            {
                vm.SettingsSubTab = sub;
                vm.SelectedTab = tab;
            }
            vm.RequestUserGuide(shots);
        }

        /// <summary>Image PNG du contenu de la fenetre (resolution de l'ecran, limitee a 1600 px de large).</summary>
        private byte[] Capture()
        {
            var root = Content as FrameworkElement;
            if (root == null || root.ActualWidth < 10 || root.ActualHeight < 10) return null;
            var dpi = System.Windows.Media.VisualTreeHelper.GetDpi(this);
            double scale = System.Math.Min(dpi.DpiScaleX, 1600 / root.ActualWidth);
            int w = (int)(root.ActualWidth * scale), h = (int)(root.ActualHeight * scale);
            var bmp = new System.Windows.Media.Imaging.RenderTargetBitmap(w, h, 96 * scale, 96 * scale, System.Windows.Media.PixelFormats.Pbgra32);
            // Fond plein (sinon les zones transparentes sortent noires).
            var visual = new System.Windows.Media.DrawingVisual();
            using (var dc = visual.RenderOpen())
            {
                dc.DrawRectangle(Background ?? System.Windows.Media.Brushes.White, null, new Rect(0, 0, root.ActualWidth, root.ActualHeight));
                dc.DrawRectangle(new System.Windows.Media.VisualBrush(root), null, new Rect(0, 0, root.ActualWidth, root.ActualHeight));
            }
            bmp.Render(visual);
            var enc = new System.Windows.Media.Imaging.PngBitmapEncoder();
            enc.Frames.Add(System.Windows.Media.Imaging.BitmapFrame.Create(bmp));
            using (var ms = new System.IO.MemoryStream())
            {
                enc.Save(ms);
                return ms.ToArray();
            }
        }

        // ---- Gantt interactif : glisser une barre decale la tache ; un simple clic montre ses elements.
        private void GanttBar_DragDelta(object sender, System.Windows.Controls.Primitives.DragDeltaEventArgs e)
        {
            var thumb = (System.Windows.Controls.Primitives.Thumb)sender;
            var move = thumb.RenderTransform as System.Windows.Media.TranslateTransform;
            if (move == null)
            {
                move = new System.Windows.Media.TranslateTransform();
                thumb.RenderTransform = move;
            }
            move.X += e.HorizontalChange;
        }

        private void GanttBar_DragCompleted(object sender, System.Windows.Controls.Primitives.DragCompletedEventArgs e)
        {
            var thumb = (System.Windows.Controls.Primitives.Thumb)sender;
            double dx = (thumb.RenderTransform as System.Windows.Media.TranslateTransform)?.X ?? 0;
            thumb.RenderTransform = null;
            var row = thumb.DataContext as GanttRowView;
            if (System.Math.Abs(dx) < 3) ViewModel.SelectTaskCommand.Execute(row);
            else ViewModel.ShiftTask(row, dx);
        }

        /// <summary>Entree valide la duree saisie (comme Tab).</summary>
        private void DurationBox_KeyDown(object sender, System.Windows.Input.KeyEventArgs e)
        {
            if (e.Key != System.Windows.Input.Key.Enter) return;
            var box = (System.Windows.Controls.TextBox)sender;
            box.GetBindingExpression(System.Windows.Controls.TextBox.TextProperty)?.UpdateSource();
            e.Handled = true;
        }

        /// <summary>Message si le theme n'a pas pu etre charge (fenetre alors en controles standard).</summary>
        public static string ThemeError { get; private set; }

        /// <summary>
        /// Theme futuriste des controles. Un echec (ressource introuvable, conflit avec un autre
        /// add-in) ne bloque jamais la fenetre : elle s'ouvre avec les controles Windows standard.
        /// </summary>
        private DanCI.BOQ.UI.Themes.FuturisticTheme theme;

        /// <summary>
        /// Style futuriste : theme des controles ajoute. Style classique : controles Windows standard
        /// (comme les premieres versions). Un echec du theme ne bloque jamais la fenetre.
        /// </summary>
        private void ApplyTheme()
        {
            try
            {
                bool classic = DanCI.BOQ.UI.Themes.ThemeColors.IsClassic;
                if (classic && theme != null)
                {
                    Resources.MergedDictionaries.Remove(theme);
                    theme = null;
                }
                else if (!classic && theme == null)
                {
                    theme = new DanCI.BOQ.UI.Themes.FuturisticTheme();
                    Resources.MergedDictionaries.Add(theme);
                }
                ThemeError = null;
            }
            catch (System.Exception ex)
            {
                ThemeError = ex.GetType().Name + " : " + ex.Message;
            }
        }
    }
}

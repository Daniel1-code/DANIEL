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
            InstallSafetyNet(Dispatcher);
            UiLight.ApplyPending();   // 0.220.0 : choix « mode leger » fait dans Parametres
            InitializeComponent();
            DanCI.BOQ.UI.Localization.UiLanguage.Attach(this);
            DecorateNavGroups();
            Closed += OnWindowClosed;
            IsVisibleChanged += OnVisibleChanged;   // 0.255.0 : fenetre cachee (Revit) = effets en pause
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
            // 0.250.5 : boite noire et mode sans echec (apres une fermeture brutale de Revit).
            SourceInitialized += (s, e) => SoftwareRenderingIfSafe();
            ContentRendered += (s, e) => DanCI.BOQ.Core.Diagnostics.CrashGuard.Step("Fenêtre DanCI affichée" + (DanCI.BOQ.Core.Diagnostics.CrashGuard.SafeMode ? " (mode sans échec)" : string.Empty));
            // 0.212.0 : sommaire fixe du tableau de bord (affichage seulement).
            // 0.214.0 : sections rangees par chapitre (1 vue d'ensemble, 2 chantier, 3 couts).
            DashRail.Attach(DashScroll, new (string, FrameworkElement, int)[]
            {
                ("Synthèse", DashSecSummary, 1), ("Bâtiment", DashSecBuilding, 1),
                ("Météo", DashSecWeather, 2), ("Évolution", DashSecChanges, 2), ("Graphiques", DashSecCharts, 2),
                ("Extrait du BOQ", DashSecBoq, 3), ("Origine des montants", DashSecAmounts, 3), ("Lots", DashSecLots, 3), ("Pareto", DashSecPareto, 3)
            });
            // 0.214.0 : chapitres, cartouche et visite guidee apparaissent aussi en entrant a l'ecran.
            DashRail.AddRevealTargets(DashChap1, DashSecTiles, DashSecTour, DashChap2, DashChap3);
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

        /// <summary>0.201.0 : un bordereau cache au demarrage calculait ses colonnes « * » sur une largeur nulle
        /// (la designation etait ecrasee). On les recalcule quand il redevient visible. Affichage seulement.</summary>
        private void BoqGrid_IsVisibleChanged(object sender, DependencyPropertyChangedEventArgs e)
        {
            if (!(e.NewValue is bool shown) || !shown || !(sender is System.Windows.Controls.DataGrid grid)) return;
            grid.Dispatcher.BeginInvoke(new System.Action(() =>
            {
                foreach (var col in grid.Columns)
                {
                    if (!col.Width.IsStar) continue;
                    double stars = col.Width.Value;
                    col.Width = new System.Windows.Controls.DataGridLength(0);
                    col.Width = new System.Windows.Controls.DataGridLength(stars, System.Windows.Controls.DataGridLengthUnitType.Star);
                }
            }), System.Windows.Threading.DispatcherPriority.Loaded);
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
        // meme si Windows reduit les animations ; un clic le passe).
        // 0.194.0 : refait en une seule sequence ordonnee (voir le commentaire du XAML). Les effets qui se
        // superposaient (rayons, orbites, onde de choc, eclat, arcs, balayage, batiment, grue, bordereau,
        // ecriture lettre par lettre) sont retires. Affichage seulement.
        private bool splashPlayed;
        private System.Windows.Threading.DispatcherTimer splashTimer;

        // Rythme de la sequence (secondes depuis le debut).
        private const double SplashHorizonAt = 0.10;   // la ligne d'horizon s'etire
        // 0.209.0 : avant le cadre, la tour hologramme s'eleve (0,30 s) puis le laser la mesure (0,95 s).
        // 0.213.0 : le plan se trace d'abord au sol (0,20 s), la tour s'eleve ensuite dessus.
        private const double SplashPlanAt = 0.20;      // le plan au sol se dessine
        private const double SplashTowerAt = 0.75;     // la tour sort de l'horizon
        private const double SplashScanAt = 1.35;      // le plan laser la mesure
        private const double SplashFrameAt = 1.95;     // le cadre s'ouvre
        private const double SplashLettersAt = 2.30;   // les lettres se decodent
        private const double SplashStepsAt = 2.80;     // premiere etape
        /// <summary>Duree des six etapes (et du pourcentage).</summary>
        private const double SplashBarSeconds = 2.4;
        private static double SplashEndAt => SplashStepsAt + SplashBarSeconds;

        private static readonly string[] SplashStepNames = { "Maquette", "Métré", "Prix", "Devis", "Planning 4D", "Suivi" };
        private static readonly string[] SplashStepColors = { "#FF22E4FF", "#FF4DA3FF", "#FF21E6A1", "#FFFFC233", "#FF8B6CFF", "#FFFF8A00" };
        private static readonly string[] SplashStepStatus =
        {
            "Lecture de la maquette Revit…", "Métré niveau par niveau…", "Application des prix unitaires…",
            "Préparation du devis…", "Planning 4D du chantier…", "Prêt"
        };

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
                SplashCenter.Opacity = 0;
                SplashVersion.Text = "Version " + DanCI.BOQ.Core.ProductInfo.ApplicationVersion;
                // Filet de securite : jamais d'ecran d'ouverture bloque devant la fenetre.
                // 0.215.0 : il se declenche aussi si le minuteur de fin n'a pas pu passer (Revit occupe).
                var fallback = SplashClock(SplashEndAt + 4);
                fallback.Tick += (s, e) =>
                {
                    fallback.Stop();
                    if (!windowClosed && Splash.Visibility == Visibility.Visible && !portalRunning) HideSplash();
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
            DashRail.Arm(false);
        }

        private void ShowSplash()
        {
            if (splashPlayed || windowClosed) return;
            splashPlayed = true;
            try
            {
                DanCI.BOQ.Core.Diagnostics.BoqLog.Info("Écran d'ouverture DanCI : animation lancée" +
                    (DanciEmblem.AnimationsAllowed ? "." : " (Windows réduit les animations : écran court quand même)."));
                Splash.Visibility = Visibility.Visible;
                Splash.Opacity = 1;
                StartSplashEffects();
                splashTimer = SplashClock(SplashEndAt + 0.9);
                splashTimer.Tick += (s, e) => HideSplash();
                splashTimer.Start();
                // 0.215.0 : deuxieme declencheur porte par l'horloge des animations (celle qui fait avancer les
                // barres) : le tableau de bord s'ouvre tout seul meme si les minuteurs de Windows sont retardes.
                var endClock = new System.Windows.Media.Animation.DoubleAnimation(1, 1, new Duration(System.TimeSpan.FromSeconds(SplashEndAt + 0.9)));
                endClock.Completed += (s, e) => { if (!windowClosed && Splash.Visibility == Visibility.Visible && !portalRunning) HideSplash(); };
                SplashSeamScale.BeginAnimation(System.Windows.Media.ScaleTransform.ScaleYProperty, endClock);
            }
            catch (System.Exception ex)
            {
                DanCI.BOQ.Core.Diagnostics.BoqLog.Warn("Écran d'ouverture non animé : " + ex.Message);
                Splash.Visibility = Visibility.Collapsed;
            }
        }

        /// <summary>
        /// 0.214.0 — Sortie en deux volets : l'ecran d'ouverture se fend sur la ligne d'horizon, le volet du haut
        /// monte, celui du bas descend, une ligne de lumiere marque la jointure et le tableau de bord apparait
        /// derriere (0,9 s). Animations reduites ou mode calme : fondu simple, comme avant.
        /// </summary>
        private bool portalRunning;

        private bool PortalExit()
        {
            if (portalRunning) return true;
            if (!DanciEmblem.AnimationsAllowed || UiCalm.Active) return false;
            double w = Splash.ActualWidth, h = Splash.ActualHeight;
            if (w < 100 || h < 100) return false;
            try
            {
                SplashSeam.Visibility = Visibility.Visible;
                SplashSeam.Opacity = 0;
                var top = new System.Windows.Media.RectangleGeometry(new Rect(0, 0, w, h / 2));
                var bottom = new System.Windows.Media.RectangleGeometry(new Rect(0, h / 2, w, h / 2));
                var clip = new System.Windows.Media.GeometryGroup();
                clip.Children.Add(top);
                clip.Children.Add(bottom);
                Splash.Clip = clip;
                portalRunning = true;
                System.DateTime start = System.DateTime.Now;
                const double hold = 0.22, open = 0.75;
                System.EventHandler tick = null;
                tick = (s, e) =>
                {
                    if (windowClosed) { System.Windows.Media.CompositionTarget.Rendering -= tick; portalRunning = false; return; }
                    try { PortalFrame(); }
                    catch (System.Exception ex)
                    {
                        System.Windows.Media.CompositionTarget.Rendering -= tick;
                        portalRunning = false;
                        Splash.Clip = null;
                        Splash.Visibility = Visibility.Collapsed;
                        SplashSeam.Visibility = Visibility.Collapsed;
                        DanCI.BOQ.Core.Diagnostics.BoqLog.Warn("Écran d'ouverture, volets : " + ex.Message);
                        DashRail.Arm(false);
                    }
                };
                void PortalFrame()
                {
                    double el = (System.DateTime.Now - start).TotalSeconds;
                    // 1. la jointure s'allume et s'etire (0,22 s)
                    double a = System.Math.Min(1, el / hold);
                    SplashSeamScale.ScaleX = 0.2 + 0.8 * (1 - System.Math.Pow(1 - a, 3));
                    // 2. les volets s'ecartent (0,75 s), la jointure s'efface sur la fin
                    double t = System.Math.Max(0, System.Math.Min(1, (el - hold) / open));
                    double k = t < 0.5 ? 4 * t * t * t : 1 - System.Math.Pow(-2 * t + 2, 3) / 2;
                    double half = h / 2 * (1 - k), gap = h / 2 * k;
                    top.Rect = new Rect(0, -gap, w, h / 2);
                    bottom.Rect = new Rect(0, h / 2 + gap, w, h / 2);
                    SplashSeam.Opacity = el < hold ? a : System.Math.Max(0, 1 - t * 1.3);
                    if (half <= 0.5 && t >= 1)
                    {
                        System.Windows.Media.CompositionTarget.Rendering -= tick;
                        portalRunning = false;
                        Splash.Clip = null;
                        Splash.Visibility = Visibility.Collapsed;
                        SplashSeam.Visibility = Visibility.Collapsed;
                        StopSplashEffects();
                        DashRail.Arm(true);
                    }
                }
                // Le decor reste fixe : la decoupe s'ouvre depuis l'horizon, comme un sas.
                System.Windows.Media.CompositionTarget.Rendering += tick;
                return true;
            }
            catch (System.Exception ex)
            {
                DanCI.BOQ.Core.Diagnostics.BoqLog.Warn("Écran d'ouverture, sortie en deux volets : " + ex.Message);
                Splash.Clip = null;
                SplashSeam.Visibility = Visibility.Collapsed;
                return false;
            }
        }

        private void HideSplash()
        {
            splashTimer?.Stop();
            splashTimer = null;
            if (windowClosed) return;   // 0.219.0 : fenetre deja fermee, plus rien a montrer
            if (Splash.Visibility != Visibility.Visible) { DashRail.Arm(false); return; }
            if (PortalExit()) return;
            var fade = new System.Windows.Media.Animation.DoubleAnimation(0, new Duration(System.TimeSpan.FromSeconds(0.55)))
            { EasingFunction = new System.Windows.Media.Animation.SineEase { EasingMode = System.Windows.Media.Animation.EasingMode.EaseIn } };
            // Sortie : le cadre avance tres legerement vers vous pendant que tout s'efface, la ligne se replie.
            try
            {
                var zoomIn = new System.Windows.Media.Animation.CubicEase { EasingMode = System.Windows.Media.Animation.EasingMode.EaseIn };
                double cs = SplashCenterScale.ScaleX;
                SplashCenterScale.BeginAnimation(System.Windows.Media.ScaleTransform.ScaleXProperty, Anim(cs, 1.05, 0.55, 0, false, zoomIn));
                SplashCenterScale.BeginAnimation(System.Windows.Media.ScaleTransform.ScaleYProperty, Anim(SplashCenterScale.ScaleY, 1.05, 0.55, 0, false, zoomIn));
                SplashHorizonScale.BeginAnimation(System.Windows.Media.ScaleTransform.ScaleXProperty, Anim(SplashHorizonScale.ScaleX, 0, 0.5, 0, false, zoomIn));
            }
            catch (System.Exception ex) { DanCI.BOQ.Core.Diagnostics.BoqLog.Warn("Écran d'ouverture, sortie : " + ex.Message); }
            fade.Completed += (s, e) =>
            {
                Splash.Visibility = Visibility.Collapsed;
                StopSplashEffects();
                DashRail.Arm(true);
            };
            Splash.BeginAnimation(OpacityProperty, fade);
        }

        // ---- Effets de l'ecran d'ouverture (affichage seulement, tous arretes a sa fermeture).
        private System.Windows.Threading.DispatcherTimer splashDecode;

        private static System.Windows.Media.Animation.DoubleAnimation Anim(double from, double to, double seconds, double begin = 0, bool forever = false,
                                                                          System.Windows.Media.Animation.IEasingFunction ease = null)
        {
            var a = new System.Windows.Media.Animation.DoubleAnimation(from, to, new Duration(System.TimeSpan.FromSeconds(seconds)))
            { BeginTime = System.TimeSpan.FromSeconds(begin), EasingFunction = ease };
            if (forever) a.RepeatBehavior = System.Windows.Media.Animation.RepeatBehavior.Forever;
            return a;
        }

        private static System.Windows.Media.SolidColorBrush SplashBrush(string hex)
        {
            var b = (System.Windows.Media.SolidColorBrush)new System.Windows.Media.BrushConverter().ConvertFromString(hex);
            b.Freeze();
            return b;
        }

        private void StartSplashEffects()
        {
            try
            {
                double w = Splash.ActualWidth > 0 ? Splash.ActualWidth : ActualWidth;
                double h = Splash.ActualHeight > 0 ? Splash.ActualHeight : ActualHeight;
                var outEase = new System.Windows.Media.Animation.CubicEase { EasingMode = System.Windows.Media.Animation.EasingMode.EaseOut };
                var inOut = new System.Windows.Media.Animation.SineEase { EasingMode = System.Windows.Media.Animation.EasingMode.EaseInOut };

                // 0. Fond : aurores qui apparaissent puis derivent lentement (aller-retour)
                SplashAuroraA.BeginAnimation(OpacityProperty, Anim(0, 1, 1.4, 0, false, outEase));
                SplashAuroraB.BeginAnimation(OpacityProperty, Anim(0, 1, 1.4, 0.2, false, outEase));
                var driftA = Anim(-30, 50, 7, 0, true, inOut); driftA.AutoReverse = true;
                var driftB = Anim(30, -50, 8, 0, true, inOut); driftB.AutoReverse = true;
                SplashAuroraAMove.BeginAnimation(System.Windows.Media.TranslateTransform.XProperty, driftA);
                SplashAuroraBMove.BeginAnimation(System.Windows.Media.TranslateTransform.XProperty, driftB);

                // 0.208.0 : gyroscope holographique (trois orbites inclinees + cadran), eclat de lumiere,
                // ondes de choc et eclair final. Affichage seulement ; tout est arrete a la fermeture.
                SplashGyro.BeginAnimation(OpacityProperty, Anim(0, 0.75, 1.2, SplashTowerAt + 0.3, false, outEase));
                SplashGyroScale.BeginAnimation(System.Windows.Media.ScaleTransform.ScaleXProperty, Anim(0.8, 1, 2.0, SplashTowerAt + 0.3, false, outEase));
                SplashGyroScale.BeginAnimation(System.Windows.Media.ScaleTransform.ScaleYProperty, Anim(0.8, 1, 2.0, SplashTowerAt + 0.3, false, outEase));

                // 0.209.0 : tour hologramme posee sur l'horizon : elle s'eleve, le laser la mesure, puis elle
                // passe en fond quand le cadre s'ouvre devant elle.
                double towerH = System.Math.Max(220, System.Math.Min(400, h * 0.5 - 30));
                SplashTower.Height = towerH;
                SplashTower.Width = towerH * 1.15;
                SplashTower.Margin = new Thickness(0, -towerH, 0, 0);
                var towerFade = new System.Windows.Media.Animation.DoubleAnimationUsingKeyFrames { BeginTime = System.TimeSpan.FromSeconds(SplashPlanAt), Duration = new Duration(System.TimeSpan.FromSeconds(SplashFrameAt + 0.7 - SplashPlanAt)) };
                towerFade.KeyFrames.Add(new System.Windows.Media.Animation.LinearDoubleKeyFrame(0, System.Windows.Media.Animation.KeyTime.FromPercent(0)));
                towerFade.KeyFrames.Add(new System.Windows.Media.Animation.LinearDoubleKeyFrame(1, System.Windows.Media.Animation.KeyTime.FromTimeSpan(System.TimeSpan.FromSeconds(0.2))));
                towerFade.KeyFrames.Add(new System.Windows.Media.Animation.LinearDoubleKeyFrame(1, System.Windows.Media.Animation.KeyTime.FromTimeSpan(System.TimeSpan.FromSeconds(SplashFrameAt - SplashPlanAt))));
                towerFade.KeyFrames.Add(new System.Windows.Media.Animation.EasingDoubleKeyFrame(0.38, System.Windows.Media.Animation.KeyTime.FromPercent(1), outEase));
                SplashTower.BeginAnimation(OpacityProperty, towerFade);
                SplashTower.BeginAnimation(HoloBuilding.PlanProperty, Anim(0, 1, SplashTowerAt - SplashPlanAt, SplashPlanAt, false, inOut));
                SplashTower.BeginAnimation(HoloBuilding.BuildProperty, Anim(0, 1, SplashScanAt - SplashTowerAt + 0.1, SplashTowerAt, false, inOut));
                // 0.213.0 : equerres aux coins de l'ecran, filets le long des bords, nom et date tapes.
                SplashCorners.BeginAnimation(HudCorners.RevealProperty, Anim(0, 1, 1.2, 0.05, false, outEase));
                var scan = new System.Windows.Media.Animation.DoubleAnimationUsingKeyFrames { BeginTime = System.TimeSpan.FromSeconds(SplashScanAt), Duration = new Duration(System.TimeSpan.FromSeconds(0.75)) };
                scan.KeyFrames.Add(new System.Windows.Media.Animation.LinearDoubleKeyFrame(0.001, System.Windows.Media.Animation.KeyTime.FromPercent(0)));
                scan.KeyFrames.Add(new System.Windows.Media.Animation.EasingDoubleKeyFrame(1, System.Windows.Media.Animation.KeyTime.FromPercent(0.88), inOut));
                scan.KeyFrames.Add(new System.Windows.Media.Animation.DiscreteDoubleKeyFrame(2, System.Windows.Media.Animation.KeyTime.FromPercent(1)));
                SplashTower.BeginAnimation(HoloBuilding.ScanProperty, scan);
                SplashGyroA.BeginAnimation(System.Windows.Media.RotateTransform.AngleProperty, Anim(-16, 344, 16, 0, true));
                SplashGyroB.BeginAnimation(System.Windows.Media.RotateTransform.AngleProperty, Anim(28, -332, 22, 0, true));
                SplashGyroC.BeginAnimation(System.Windows.Media.RotateTransform.AngleProperty, Anim(72, 432, 28, 0, true));
                SplashDial.BeginAnimation(System.Windows.Media.RotateTransform.AngleProperty, Anim(0, -360, 60, 0, true));

                var flare = new System.Windows.Media.Animation.DoubleAnimationUsingKeyFrames { BeginTime = System.TimeSpan.FromSeconds(SplashHorizonAt), Duration = new Duration(System.TimeSpan.FromSeconds(1.6)) };
                flare.KeyFrames.Add(new System.Windows.Media.Animation.LinearDoubleKeyFrame(0, System.Windows.Media.Animation.KeyTime.FromPercent(0)));
                flare.KeyFrames.Add(new System.Windows.Media.Animation.LinearDoubleKeyFrame(1, System.Windows.Media.Animation.KeyTime.FromPercent(0.12)));
                flare.KeyFrames.Add(new System.Windows.Media.Animation.EasingDoubleKeyFrame(0.22, System.Windows.Media.Animation.KeyTime.FromPercent(1), outEase));
                SplashFlare.BeginAnimation(OpacityProperty, flare);
                SplashFlareCore.BeginAnimation(OpacityProperty, flare.Clone());
                SplashFlareScale.BeginAnimation(System.Windows.Media.ScaleTransform.ScaleXProperty, Anim(0.1, 1, 0.7, SplashHorizonAt, false, outEase));

                Wave(SplashWaveA, SplashWaveAScale, SplashFrameAt + 0.05);
                Wave(SplashWaveB, SplashWaveBScale, SplashEndAt);
                var flash = new System.Windows.Media.Animation.DoubleAnimationUsingKeyFrames { BeginTime = System.TimeSpan.FromSeconds(SplashEndAt), Duration = new Duration(System.TimeSpan.FromSeconds(0.6)) };
                flash.KeyFrames.Add(new System.Windows.Media.Animation.LinearDoubleKeyFrame(0, System.Windows.Media.Animation.KeyTime.FromPercent(0)));
                flash.KeyFrames.Add(new System.Windows.Media.Animation.LinearDoubleKeyFrame(0.16, System.Windows.Media.Animation.KeyTime.FromPercent(0.15)));
                flash.KeyFrames.Add(new System.Windows.Media.Animation.EasingDoubleKeyFrame(0, System.Windows.Media.Animation.KeyTime.FromPercent(1), outEase));
                SplashFlash.BeginAnimation(OpacityProperty, flash);

                // 1. Ligne d'horizon qui s'etire depuis le centre
                SplashHorizon.BeginAnimation(OpacityProperty, Anim(0, 1, 0.2, SplashHorizonAt));
                SplashHorizonScale.BeginAnimation(System.Windows.Media.ScaleTransform.ScaleXProperty, Anim(0, 1, 0.65, SplashHorizonAt, false, outEase));

                // 2. Le cadre s'ouvre a partir de la ligne (hauteur 0 -> 1), puis son contour s'allume
                SplashCenterScale.ScaleX = 1;
                SplashCenter.BeginAnimation(OpacityProperty, Anim(0, 1, 0.25, SplashFrameAt));
                SplashCenterScale.BeginAnimation(System.Windows.Media.ScaleTransform.ScaleYProperty, Anim(0.02, 1, 0.5, SplashFrameAt, false, outEase));
                var replay = SplashClock(SplashFrameAt + 0.1);
                replay.Tick += (s, e) => { replay.Stop(); if (windowClosed) return; try { SplashFrame.Replay(); } catch (System.Exception) { } };
                replay.Start();

                // 3. Embleme, anneau gradue, lettres, phrase
                // 0.196.0 : equerres de visee : elles arrivent des coins de l'ecran et se verrouillent autour du cadre
                var lockEase = new System.Windows.Media.Animation.CubicEase { EasingMode = System.Windows.Media.Animation.EasingMode.EaseInOut };
                var brackets = new (System.Windows.Shapes.Path P, double Dx, double Dy)[]
                {
                    (SplashLockTL, -1, -1), (SplashLockTR, 1, -1), (SplashLockBL, -1, 1), (SplashLockBR, 1, 1)
                };
                foreach (var (bp, dx, dy) in brackets)
                {
                    if (!(bp.RenderTransform is System.Windows.Media.TranslateTransform tt)) continue;
                    tt.BeginAnimation(System.Windows.Media.TranslateTransform.XProperty, Anim(dx * w * 0.32, 0, 0.75, SplashFrameAt - 0.5, false, lockEase));
                    tt.BeginAnimation(System.Windows.Media.TranslateTransform.YProperty, Anim(dy * h * 0.3, 0, 0.75, SplashFrameAt - 0.5, false, lockEase));
                    var blink = new System.Windows.Media.Animation.DoubleAnimationUsingKeyFrames { BeginTime = System.TimeSpan.FromSeconds(SplashFrameAt - 0.5), Duration = new Duration(System.TimeSpan.FromSeconds(1.2)) };
                    blink.KeyFrames.Add(new System.Windows.Media.Animation.LinearDoubleKeyFrame(0, System.Windows.Media.Animation.KeyTime.FromPercent(0)));
                    blink.KeyFrames.Add(new System.Windows.Media.Animation.LinearDoubleKeyFrame(0.9, System.Windows.Media.Animation.KeyTime.FromPercent(0.3)));
                    blink.KeyFrames.Add(new System.Windows.Media.Animation.DiscreteDoubleKeyFrame(1, System.Windows.Media.Animation.KeyTime.FromPercent(0.62)));
                    blink.KeyFrames.Add(new System.Windows.Media.Animation.DiscreteDoubleKeyFrame(0.3, System.Windows.Media.Animation.KeyTime.FromPercent(0.68)));
                    blink.KeyFrames.Add(new System.Windows.Media.Animation.DiscreteDoubleKeyFrame(1, System.Windows.Media.Animation.KeyTime.FromPercent(0.74)));
                    blink.KeyFrames.Add(new System.Windows.Media.Animation.LinearDoubleKeyFrame(0.55, System.Windows.Media.Animation.KeyTime.FromPercent(1)));
                    bp.BeginAnimation(OpacityProperty, blink);
                }

                // 0.196.0 : faisceau qui balaie le cadre une fois, juste apres son ouverture
                double frameH = SplashFrame.ActualHeight > 0 ? SplashFrame.ActualHeight : 330;
                SplashSweep.BeginAnimation(OpacityProperty, Anim(0, 1, 0.15, SplashFrameAt + 0.5));
                SplashSweepY.BeginAnimation(System.Windows.Media.TranslateTransform.YProperty, Anim(-70, frameH, 0.75, SplashFrameAt + 0.5, false, inOut));

                // les dalles de l'embleme tombent entre 0,35 s et 1,45 s (pendant que le cadre s'ouvre)
                // 0.209.0 : lancees juste avant l'ouverture du cadre (qui arrive maintenant apres la tour)
                var emblem = SplashClock(System.Math.Max(0.05, SplashFrameAt - 0.35));
                emblem.Tick += (s, e) => { emblem.Stop(); if (windowClosed) return; try { SplashEmblem.PlayBuild(force: true); } catch (System.Exception) { } };
                emblem.Start();
                SplashTicks.BeginAnimation(OpacityProperty, Anim(0, 1, 0.6, SplashFrameAt + 0.3, false, outEase));
                SplashTicksSpin.BeginAnimation(System.Windows.Media.RotateTransform.AngleProperty, Anim(0, 360, 30, 0, true));
                StartSplashLetters();
                StartSplashPercent();
                SplashTagline.BeginAnimation(OpacityProperty, Anim(0, 1, 0.45, SplashLettersAt + 0.55, false, outEase));
                SplashTaglineY.BeginAnimation(System.Windows.Media.TranslateTransform.YProperty, Anim(8, 0, 0.45, SplashLettersAt + 0.55, false, outEase));

                // 4. Etapes et texte d'etat
                StartSplashSteps(outEase);

                // 5. Reflet sur le nom quand tout est pret
                SplashShine.Opacity = 1;
                SplashShineX.BeginAnimation(System.Windows.Media.TranslateTransform.XProperty, Anim(-1.2, 1.2, 0.8, SplashEndAt + 0.05, false, inOut));

                // Quelques particules calmes, qui montent lentement
                SplashParticles.Children.Clear();
                var rnd = new System.Random(11);
                // 0.208.0 : flux de lumiere qui descendent le long des bords gauche et droit (pas de quadrillage)
                for (int i = 0; i < 16; i++)
                {
                    bool left = i % 2 == 0;
                    double len = 60 + rnd.NextDouble() * 110;
                    string col = rnd.Next(3) == 0 ? "8B6CFF" : "22E4FF";
                    var streakBrush = new System.Windows.Media.LinearGradientBrush(
                        (System.Windows.Media.Color)System.Windows.Media.ColorConverter.ConvertFromString("#00" + col),
                        (System.Windows.Media.Color)System.Windows.Media.ColorConverter.ConvertFromString("#CC" + col), 90);
                    streakBrush.Freeze();
                    var streak = new System.Windows.Shapes.Rectangle { Width = 1.3, Height = len, Fill = streakBrush, Opacity = 0.55, RadiusX = 0.6, RadiusY = 0.6 };
                    double x = left ? 24 + rnd.NextDouble() * w * 0.11 : w - 24 - rnd.NextDouble() * w * 0.11;
                    System.Windows.Controls.Canvas.SetLeft(streak, x);
                    System.Windows.Controls.Canvas.SetTop(streak, -len - 10);
                    SplashParticles.Children.Add(streak);
                    streak.BeginAnimation(System.Windows.Controls.Canvas.TopProperty,
                        Anim(-len - 10, h + 10, 1.8 + rnd.NextDouble() * 2.2, 0.3 + rnd.NextDouble() * 1.6, true));
                }
                for (int i = 0; i < 22; i++)
                {
                    double size = 1.4 + rnd.NextDouble() * 1.6;
                    var brush = SplashBrush(rnd.Next(4) == 0 ? "#FFC9B8FF" : "#FFBDF6FF");
                    var dot = new System.Windows.Shapes.Ellipse { Width = size, Height = size, Fill = brush, Opacity = 0 };
                    System.Windows.Controls.Canvas.SetLeft(dot, rnd.NextDouble() * w);
                    SplashParticles.Children.Add(dot);
                    double dur = 5 + rnd.NextDouble() * 4, begin = rnd.NextDouble() * 2;
                    double start = h * (0.2 + rnd.NextDouble() * 0.8);
                    dot.BeginAnimation(System.Windows.Controls.Canvas.TopProperty, Anim(start, start - 120, dur, begin, true));
                    var fade = new System.Windows.Media.Animation.DoubleAnimationUsingKeyFrames
                    { BeginTime = System.TimeSpan.FromSeconds(begin), RepeatBehavior = System.Windows.Media.Animation.RepeatBehavior.Forever, Duration = new Duration(System.TimeSpan.FromSeconds(dur)) };
                    fade.KeyFrames.Add(new System.Windows.Media.Animation.LinearDoubleKeyFrame(0, System.Windows.Media.Animation.KeyTime.FromPercent(0)));
                    fade.KeyFrames.Add(new System.Windows.Media.Animation.LinearDoubleKeyFrame(0.6, System.Windows.Media.Animation.KeyTime.FromPercent(0.4)));
                    fade.KeyFrames.Add(new System.Windows.Media.Animation.LinearDoubleKeyFrame(0, System.Windows.Media.Animation.KeyTime.FromPercent(1)));
                    dot.BeginAnimation(OpacityProperty, fade);
                }
            }
            catch (System.Exception ex)
            {
                DanCI.BOQ.Core.Diagnostics.BoqLog.Warn("Écran d'ouverture, effets : " + ex.Message);
            }
        }

        /// <summary>Minuteur de l'ecran d'ouverture en priorite normale : en priorite basse (par defaut), Revit
        /// occupe le retardait indefiniment (pourcentage fige a 0 % ou 70 %, clic necessaire pour entrer).</summary>
        private static System.Windows.Threading.DispatcherTimer SplashClock(double seconds) =>
            new System.Windows.Threading.DispatcherTimer(System.Windows.Threading.DispatcherPriority.Normal) { Interval = System.TimeSpan.FromSeconds(seconds) };

        /// <summary>
        /// 0.215.0 — Pourcentage porte par l'horloge des animations (comme les barres des etapes) : il monte de
        /// 0 a 100 % pendant les six etapes, sans minuteur. A 100 %, il s'allume et palpite une fois.
        /// </summary>
        private void StartSplashPercent()
        {
            var text = new System.Windows.Media.Animation.StringAnimationUsingKeyFrames
            {
                BeginTime = System.TimeSpan.FromSeconds(SplashStepsAt),
                Duration = new Duration(System.TimeSpan.FromSeconds(SplashBarSeconds + 0.05)),
                FillBehavior = System.Windows.Media.Animation.FillBehavior.HoldEnd
            };
            for (int i = 0; i <= 100; i++)
            {
                text.KeyFrames.Add(new System.Windows.Media.Animation.DiscreteStringKeyFrame(
                    i.ToString(System.Globalization.CultureInfo.InvariantCulture) + " %",
                    System.Windows.Media.Animation.KeyTime.FromTimeSpan(System.TimeSpan.FromSeconds(SplashBarSeconds * i / 100.0))));
            }
            SplashPercent.Text = "0 %";
            SplashPercent.BeginAnimation(System.Windows.Controls.TextBlock.TextProperty, text);
            var pulse = new System.Windows.Media.ScaleTransform(1, 1);
            SplashPercent.RenderTransformOrigin = new Point(1, 0.5);
            SplashPercent.RenderTransform = pulse;
            var beat = new System.Windows.Media.Animation.DoubleAnimationUsingKeyFrames { BeginTime = System.TimeSpan.FromSeconds(SplashEndAt), Duration = new Duration(System.TimeSpan.FromSeconds(0.5)) };
            beat.KeyFrames.Add(new System.Windows.Media.Animation.LinearDoubleKeyFrame(1, System.Windows.Media.Animation.KeyTime.FromPercent(0)));
            beat.KeyFrames.Add(new System.Windows.Media.Animation.EasingDoubleKeyFrame(1.3, System.Windows.Media.Animation.KeyTime.FromPercent(0.3),
                new System.Windows.Media.Animation.CubicEase { EasingMode = System.Windows.Media.Animation.EasingMode.EaseOut }));
            beat.KeyFrames.Add(new System.Windows.Media.Animation.EasingDoubleKeyFrame(1, System.Windows.Media.Animation.KeyTime.FromPercent(1),
                new System.Windows.Media.Animation.SineEase { EasingMode = System.Windows.Media.Animation.EasingMode.EaseInOut }));
            pulse.BeginAnimation(System.Windows.Media.ScaleTransform.ScaleXProperty, beat);
            pulse.BeginAnimation(System.Windows.Media.ScaleTransform.ScaleYProperty, beat.Clone());
            var glow = new System.Windows.Media.Effects.DropShadowEffect { Color = System.Windows.Media.Color.FromRgb(0x22, 0xE4, 0xFF), BlurRadius = 14, ShadowDepth = 0, Opacity = 0 };
            SplashPercent.Effect = glow;
            var shine = new System.Windows.Media.Animation.DoubleAnimationUsingKeyFrames { BeginTime = System.TimeSpan.FromSeconds(SplashEndAt), Duration = new Duration(System.TimeSpan.FromSeconds(0.9)) };
            shine.KeyFrames.Add(new System.Windows.Media.Animation.LinearDoubleKeyFrame(0, System.Windows.Media.Animation.KeyTime.FromPercent(0)));
            shine.KeyFrames.Add(new System.Windows.Media.Animation.LinearDoubleKeyFrame(1, System.Windows.Media.Animation.KeyTime.FromPercent(0.2)));
            shine.KeyFrames.Add(new System.Windows.Media.Animation.LinearDoubleKeyFrame(0.6, System.Windows.Media.Animation.KeyTime.FromPercent(1)));
            glow.BeginAnimation(System.Windows.Media.Effects.DropShadowEffect.OpacityProperty, shine);
            // Reflet de validation sur les six barres, de gauche a droite.
            double run = SplashSteps.ActualWidth > 0 ? SplashSteps.ActualWidth : 530;
            var glintFade = new System.Windows.Media.Animation.DoubleAnimationUsingKeyFrames { BeginTime = System.TimeSpan.FromSeconds(SplashEndAt - 0.05), Duration = new Duration(System.TimeSpan.FromSeconds(0.75)) };
            glintFade.KeyFrames.Add(new System.Windows.Media.Animation.LinearDoubleKeyFrame(1, System.Windows.Media.Animation.KeyTime.FromPercent(0)));
            glintFade.KeyFrames.Add(new System.Windows.Media.Animation.LinearDoubleKeyFrame(1, System.Windows.Media.Animation.KeyTime.FromPercent(0.8)));
            glintFade.KeyFrames.Add(new System.Windows.Media.Animation.LinearDoubleKeyFrame(0, System.Windows.Media.Animation.KeyTime.FromPercent(1)));
            SplashStepsGlint.BeginAnimation(OpacityProperty, glintFade);
            SplashStepsGlintX.BeginAnimation(System.Windows.Media.TranslateTransform.XProperty, Anim(-140, run + 20, 0.75, SplashEndAt - 0.05, false,
                new System.Windows.Media.Animation.SineEase { EasingMode = System.Windows.Media.Animation.EasingMode.EaseInOut }));
        }

        /// <summary>0.208.0 : onde de choc qui part du centre, s'agrandit et s'efface.</summary>
        private static void Wave(System.Windows.Shapes.Ellipse ring, System.Windows.Media.ScaleTransform scale, double at)
        {
            var ease = new System.Windows.Media.Animation.CubicEase { EasingMode = System.Windows.Media.Animation.EasingMode.EaseOut };
            scale.BeginAnimation(System.Windows.Media.ScaleTransform.ScaleXProperty, Anim(0.3, 2.6, 1.3, at, false, ease));
            scale.BeginAnimation(System.Windows.Media.ScaleTransform.ScaleYProperty, Anim(0.3, 2.6, 1.3, at, false, ease));
            var fade = new System.Windows.Media.Animation.DoubleAnimationUsingKeyFrames { BeginTime = System.TimeSpan.FromSeconds(at), Duration = new Duration(System.TimeSpan.FromSeconds(1.3)) };
            fade.KeyFrames.Add(new System.Windows.Media.Animation.LinearDoubleKeyFrame(0.95, System.Windows.Media.Animation.KeyTime.FromPercent(0)));
            fade.KeyFrames.Add(new System.Windows.Media.Animation.LinearDoubleKeyFrame(0, System.Windows.Media.Animation.KeyTime.FromPercent(1)));
            ring.BeginAnimation(OpacityProperty, fade);
        }

        /// <summary>Lettres de DanCI : elles apparaissent de gauche a droite et se « decodent » (signes au
        /// hasard puis la vraie lettre). Le meme minuteur fait avancer le pourcentage.</summary>
        private void StartSplashLetters()
        {
            var letters = new System.Collections.Generic.List<(System.Windows.Controls.TextBlock Block, string Final, double Lock, System.Windows.Media.Brush Ink)>();
            int k = 0;
            foreach (var child in SplashLetters.Children)
            {
                if (!(child is System.Windows.Controls.TextBlock b)) continue;
                string final = b.Tag as string ?? b.Text;
                b.Tag = final;
                // largeur figee sur la vraie lettre : le mot ne tremble pas pendant le decodage
                if (double.IsNaN(b.Width))
                {
                    b.Text = final;
                    b.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
                    b.Width = b.DesiredSize.Width;
                    b.TextAlignment = TextAlignment.Center;
                }
                double appear = SplashLettersAt + 0.07 * k;
                b.BeginAnimation(OpacityProperty, Anim(0, 1, 0.3, appear));
                if (!splashInk.TryGetValue(b, out System.Windows.Media.Brush ink)) { ink = b.Foreground; splashInk[b] = ink; }
                letters.Add((b, final, appear + 0.3 + 0.05 * k, ink));
                k++;
            }
            var started = System.DateTime.Now;
            // 0.208.0 : leger tremblement « signal » du mot pendant le decodage, immobile ensuite.
            var jitter = SplashLetters.RenderTransform as System.Windows.Media.TranslateTransform;
            if (jitter == null) { jitter = new System.Windows.Media.TranslateTransform(); SplashLetters.RenderTransform = jitter; }
            splashDecode?.Stop();
            splashDecode = new System.Windows.Threading.DispatcherTimer(System.Windows.Threading.DispatcherPriority.Normal) { Interval = System.TimeSpan.FromMilliseconds(45) };
            splashDecode.Tick += (s, e) =>
            {
                try
                {
                    double el = (System.DateTime.Now - started).TotalSeconds;
                    bool decoding = false;
                    foreach (var l in letters)
                    {
                        bool locked = el >= l.Lock;
                        if (!locked && el >= l.Lock - 0.35) decoding = true;
                        string t = locked ? l.Final : TitleGlyphs[TitleRandom.Next(TitleGlyphs.Length)].ToString();
                        if (l.Block.Text != t) l.Block.Text = t;
                        // 0.196.0 : couleurs qui scintillent pendant le decodage, vraie couleur a la fin
                        System.Windows.Media.Brush want = locked ? l.Ink : SplashGlitch[TitleRandom.Next(SplashGlitch.Length)];
                        if (!ReferenceEquals(l.Block.Foreground, want)) l.Block.Foreground = want;
                    }
                    jitter.X = decoding && TitleRandom.Next(3) == 0 ? TitleRandom.Next(-2, 3) : 0;
                    // 0.215.0 : le pourcentage n'est plus ici (voir StartSplashPercent) ; ce minuteur ne fait que les lettres.
                    if (el > SplashLettersAt + 2.5) { splashDecode?.Stop(); jitter.X = 0; }
                }
                catch (System.Exception) { splashDecode?.Stop(); }
            };
            splashDecode.Start();
        }

        /// <summary>Les six etapes de DanCI, l'une apres l'autre : le nom s'eclaire, son segment de barre se
        /// remplit dans sa couleur, le texte d'etat suit. Aucun chiffre du projet.</summary>
        private void StartSplashSteps(System.Windows.Media.Animation.IEasingFunction outEase)
        {
            SplashSteps.Children.Clear();
            int n = SplashStepNames.Length;
            double each = SplashBarSeconds / n;
            var font = DanCI.BOQ.UI.Themes.ThemeColors.BodyFont;
            for (int i = 0; i < n; i++)
            {
                double at = SplashStepsAt + each * i;
                var on = SplashBrush(SplashStepColors[i]).Color;
                var cell = new System.Windows.Controls.StackPanel { Margin = new Thickness(i == 0 ? 0 : 4, 0, i == n - 1 ? 0 : 4, 0) };
                var head = new System.Windows.Controls.StackPanel { Orientation = System.Windows.Controls.Orientation.Horizontal, Margin = new Thickness(0, 0, 0, 7) };
                var num = new System.Windows.Controls.TextBlock
                {
                    Text = (i + 1).ToString("00", System.Globalization.CultureInfo.InvariantCulture), FontFamily = font, FontSize = 10.5,
                    Margin = new Thickness(0, 0, 6, 0), VerticalAlignment = VerticalAlignment.Bottom
                };
                var label = new System.Windows.Controls.TextBlock { Text = SplashStepNames[i], FontFamily = font, FontSize = 12 };
                head.Children.Add(num);
                head.Children.Add(label);
                cell.Children.Add(head);
                var track = new System.Windows.Controls.Grid { Height = 3 };
                track.Children.Add(new System.Windows.Controls.Border { Background = SplashBrush("#1FFFFFFF") });
                var fill = new System.Windows.Controls.Border
                {
                    Background = new System.Windows.Media.SolidColorBrush(on),
                    RenderTransformOrigin = new Point(0, 0.5),
                    Effect = new System.Windows.Media.Effects.DropShadowEffect { Color = on, BlurRadius = 10, ShadowDepth = 0, Opacity = 0.9 }
                };
                var grow = new System.Windows.Media.ScaleTransform(0, 1);
                fill.RenderTransform = grow;
                track.Children.Add(fill);
                cell.Children.Add(track);
                SplashSteps.Children.Add(cell);

                // eclairage du nom et du numero, remplissage du segment
                var fg = new System.Windows.Media.SolidColorBrush(System.Windows.Media.Color.FromRgb(0x4F, 0x6A, 0x92));
                label.Foreground = fg;
                fg.BeginAnimation(System.Windows.Media.SolidColorBrush.ColorProperty,
                    new System.Windows.Media.Animation.ColorAnimation(System.Windows.Media.Color.FromRgb(0xEE, 0xF6, 0xFF), new Duration(System.TimeSpan.FromSeconds(0.25))) { BeginTime = System.TimeSpan.FromSeconds(at) });
                var nf = new System.Windows.Media.SolidColorBrush(System.Windows.Media.Color.FromRgb(0x3A, 0x50, 0x72));
                num.Foreground = nf;
                nf.BeginAnimation(System.Windows.Media.SolidColorBrush.ColorProperty,
                    new System.Windows.Media.Animation.ColorAnimation(on, new Duration(System.TimeSpan.FromSeconds(0.25))) { BeginTime = System.TimeSpan.FromSeconds(at) });
                grow.BeginAnimation(System.Windows.Media.ScaleTransform.ScaleXProperty, Anim(0, 1, each * 0.95, at, false, outEase));
            }

            var text = new System.Windows.Media.Animation.ObjectAnimationUsingKeyFrames { Duration = new Duration(System.TimeSpan.FromSeconds(SplashEndAt + 0.5)), FillBehavior = System.Windows.Media.Animation.FillBehavior.HoldEnd };
            text.KeyFrames.Add(new System.Windows.Media.Animation.DiscreteObjectKeyFrame("Préparation de l'espace de travail…", System.Windows.Media.Animation.KeyTime.FromTimeSpan(System.TimeSpan.Zero)));
            for (int i = 0; i < SplashStepStatus.Length; i++)
            {
                double at = i == SplashStepStatus.Length - 1 ? SplashEndAt : SplashStepsAt + each * i;
                text.KeyFrames.Add(new System.Windows.Media.Animation.DiscreteObjectKeyFrame(SplashStepStatus[i], System.Windows.Media.Animation.KeyTime.FromTimeSpan(System.TimeSpan.FromSeconds(at))));
            }
            SplashStatus.BeginAnimation(System.Windows.Controls.TextBlock.TextProperty, text);
        }

        private readonly System.Collections.Generic.Dictionary<System.Windows.Controls.TextBlock, System.Windows.Media.Brush> splashInk =
            new System.Collections.Generic.Dictionary<System.Windows.Controls.TextBlock, System.Windows.Media.Brush>();
        private static readonly System.Windows.Media.Brush[] SplashGlitch =
        {
            SplashBrush("#FF22E4FF"), SplashBrush("#FF8B6CFF"), SplashBrush("#FFFF4DF0"), SplashBrush("#FFE6FDFF")
        };

        private void StopSplashEffects()
        {
            try
            {
                foreach (var kv in splashInk) kv.Key.Foreground = kv.Value;
                splashDecode?.Stop();
                splashDecode = null;
                foreach (var child in SplashLetters.Children)
                {
                    if (child is System.Windows.Controls.TextBlock b && b.Tag is string final) b.Text = final;
                }
                SplashTicksSpin.BeginAnimation(System.Windows.Media.RotateTransform.AngleProperty, null);
                SplashGyroA.BeginAnimation(System.Windows.Media.RotateTransform.AngleProperty, null);
                SplashGyroB.BeginAnimation(System.Windows.Media.RotateTransform.AngleProperty, null);
                SplashGyroC.BeginAnimation(System.Windows.Media.RotateTransform.AngleProperty, null);
                SplashDial.BeginAnimation(System.Windows.Media.RotateTransform.AngleProperty, null);
                SplashTower.BeginAnimation(HoloBuilding.BuildProperty, null);
                SplashTower.BeginAnimation(HoloBuilding.ScanProperty, null);
                SplashTower.BeginAnimation(HoloBuilding.PlanProperty, null);
                SplashCorners.BeginAnimation(HudCorners.RevealProperty, null);
                if (SplashLetters.RenderTransform is System.Windows.Media.TranslateTransform jt && !jt.IsFrozen) jt.X = 0;
                SplashAuroraAMove.BeginAnimation(System.Windows.Media.TranslateTransform.XProperty, null);
                SplashAuroraBMove.BeginAnimation(System.Windows.Media.TranslateTransform.XProperty, null);
                SplashShineX.BeginAnimation(System.Windows.Media.TranslateTransform.XProperty, null);
                foreach (var child in SplashParticles.Children)
                {
                    if (child is UIElement d)
                    {
                        d.BeginAnimation(System.Windows.Controls.Canvas.TopProperty, null);
                        d.BeginAnimation(OpacityProperty, null);
                    }
                }
                SplashParticles.Children.Clear();
                SplashSteps.Children.Clear();
                SplashStatus.BeginAnimation(System.Windows.Controls.TextBlock.TextProperty, null);
                SplashPercent.BeginAnimation(System.Windows.Controls.TextBlock.TextProperty, null);
                SplashPercent.Text = "100 %";
                SplashSeamScale.BeginAnimation(System.Windows.Media.ScaleTransform.ScaleYProperty, null);
                SplashFrame.Sweep = false;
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
            PaintPageGlow(vm.PageAccent);
            vm.PropertyChanged += (s, e) =>
            {
                if (e.PropertyName == nameof(BoqWindowViewModel.PageTitle))
                {
                    if (!windowClosed) DanCI.BOQ.Core.Diagnostics.CrashGuard.Step("Fenêtre DanCI : page « " + vm.PageTitle + " »");
                    AnimatePageTitle(vm.PageTitle);
                    AnimatePageArrival();
                }
                if (e.PropertyName == nameof(BoqWindowViewModel.PageAccent)) PaintPageGlow(vm.PageAccent);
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

        /// <summary>
        /// 0.250.2 : lueur de la tuile et du trait du titre, de la couleur de la page. Posee par le code :
        /// une liaison sur un effet n'a pas d'element « parent » et WPF la signalait en erreur (autotest).
        /// </summary>
        private void PaintPageGlow(string accent)
        {
            try
            {
                Color c = string.IsNullOrWhiteSpace(accent) ? Color.FromRgb(0x2E, 0xE6, 0xFF) : (Color)ColorConverter.ConvertFromString(accent.Trim());
                PageTileGlow.Color = c;
                PageUnderlineGlow.Color = c;
            }
            catch (System.Exception ex)
            {
                DanCI.BOQ.Core.Diagnostics.BoqLog.Warn("Lueur du titre non appliquée : " + ex.Message);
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

        /// <summary>
        /// 0.217.0 (affichage seulement) : un trait de lumiere cyan vers violet prolonge chaque titre d'etape du
        /// menu de gauche. Le trait est coupe au bord du panneau (le groupe coupe ce qui depasse).
        /// </summary>
        private void DecorateNavGroups()
        {
            try
            {
                var groupStyle = TryFindResource("Fx.NavGroup");
                foreach (var child in NavStack.Children)
                {
                    if (!(child is System.Windows.Controls.StackPanel sp) || sp.Style != groupStyle) continue;
                    var rule = new LinearGradientBrush { StartPoint = new Point(0, 0), EndPoint = new Point(1, 0) };
                    rule.GradientStops.Add(new GradientStop(Color.FromArgb(0x90, 0x00, 0xE5, 0xFF), 0));
                    rule.GradientStops.Add(new GradientStop(Color.FromArgb(0x50, 0x8B, 0x6C, 0xFF), 0.35));
                    rule.GradientStops.Add(new GradientStop(Color.FromArgb(0x00, 0x8B, 0x6C, 0xFF), 0.8));
                    rule.Freeze();
                    sp.Children.Add(new System.Windows.Shapes.Rectangle
                    {
                        Width = 240, Height = 1, Fill = rule, Margin = new Thickness(10, 1, 0, 0),
                        VerticalAlignment = VerticalAlignment.Center, IsHitTestVisible = false
                    });
                }
            }
            catch { /* decoration seulement */ }
        }

        // ---- 0.219.0 : fermeture propre et garde-fou permanent.
        // Avant, fermer la fenetre laissait tourner des minuteries et des animations (ecran d'ouverture, horloge,
        // titre, bande defilante, ecouteur du panneau Diagramme). Une erreur de l'une d'elles, une fois la fenetre
        // fermee, n'etait plus interceptee : Revit se fermait. Tout est arrete ici a la fermeture.
        private bool windowClosed;

        private void OnWindowClosed(object sender, System.EventArgs e)
        {
            windowClosed = true;
            DanCI.BOQ.Core.Diagnostics.CrashGuard.Clear();   // 0.250.5 : fermeture normale (aussi la fenetre de l'autotest)
            void Safe(string what, System.Action act)
            {
                try { act(); }
                catch (System.Exception ex) { DanCI.BOQ.Core.Diagnostics.BoqLog.Warn("Fermeture de la fenêtre, " + what + " : " + ex.Message); }
            }
            Safe("minuteur de l'écran d'ouverture", () => { splashTimer?.Stop(); splashTimer = null; });
            Safe("lettres de l'écran d'ouverture", () => splashDecode?.Stop());
            Safe("effets de l'écran d'ouverture", () => { SplashSeamScale.BeginAnimation(System.Windows.Media.ScaleTransform.ScaleYProperty, null); StopSplashEffects(); });
            Safe("titre de page", () => titleTimer?.Stop());
            Safe("horloge", () => tickerClockTimer?.Stop());
            Safe("bande défilante", () => tickerClock?.Controller?.Stop());
            Safe("modèle de la fenêtre", () => (DataContext as BoqWindowViewModel)?.Detach());
            DanCI.BOQ.Core.Diagnostics.BoqLog.Info("Fenêtre DanCI fermée : minuteries et animations arrêtées.");
        }

        /// <summary>
        /// 0.255.0 : dans Revit, fermer la fenetre la cache (elle n'est plus recreee). Cachee, elle ne fait plus rien :
        /// horloge, bande defilante et simulation du tableau de bord en pause ; tout reprend a son retour.
        /// </summary>
        private void OnVisibleChanged(object sender, DependencyPropertyChangedEventArgs e)
        {
            if (windowClosed) return;
            try
            {
                if (IsVisible)
                {
                    tickerClockTimer?.Start();
                    if (!tickerPaused) tickerClock?.Controller?.Resume();
                }
                else
                {
                    tickerClockTimer?.Stop();
                    tickerClock?.Controller?.Pause();
                    (DataContext as BoqWindowViewModel)?.PauseWhileHidden();
                }
            }
            catch (System.Exception ex) { DanCI.BOQ.Core.Diagnostics.BoqLog.Warn("Fenêtre cachée ou réaffichée : " + ex.Message); }
        }

        private static bool safetyNet;
        private static int safetyAbsorbed;

        /// <summary>
        /// Garde-fou installe une seule fois et garde pour toute la session Revit : une erreur d'affichage qui
        /// vient du code DanCI (pile d'appel « DanCI.BOQ ») est journalisee et absorbee, meme fenetre fermee.
        /// Les erreurs de Revit ou d'autres extensions ne sont pas touchees.
        /// </summary>
        private static void InstallSafetyNet(System.Windows.Threading.Dispatcher dispatcher)
        {
            if (safetyNet || dispatcher == null) return;
            safetyNet = true;
            try
            {
                dispatcher.UnhandledException += (s, e) =>
                {
                    try
                    {
                        if (e.Handled || e.Exception == null) return;
                        if (e.Exception.ToString().IndexOf("DanCI.BOQ", System.StringComparison.Ordinal) < 0) return;
                        e.Handled = true;
                        safetyAbsorbed++;
                        if (safetyAbsorbed <= 20)
                            DanCI.BOQ.Core.Diagnostics.BoqLog.Error("DanCI : erreur d'affichage absorbée par le garde-fou permanent (Revit n'est pas fermé).", e.Exception);
                    }
                    catch (System.Exception) { /* le garde-fou ne doit jamais relancer */ }
                };
            }
            catch (System.Exception ex) { DanCI.BOQ.Core.Diagnostics.BoqLog.Warn("Garde-fou permanent non installé : " + ex.Message); }
        }

        /// <summary>
        /// 0.250.5 : en mode sans echec, la fenetre DanCI est dessinee par le processeur (pas par la carte graphique) :
        /// un pilote graphique qui plante fait fermer Revit sans aucun message. Seule cette fenetre est concernee.
        /// </summary>
        private void SoftwareRenderingIfSafe()
        {
            if (!DanCI.BOQ.Core.Diagnostics.CrashGuard.SafeMode) return;
            try
            {
                if (System.Windows.Interop.HwndSource.FromVisual(this) is System.Windows.Interop.HwndSource src && src.CompositionTarget != null)
                {
                    src.CompositionTarget.RenderMode = System.Windows.Interop.RenderMode.SoftwareOnly;
                    DanCI.BOQ.Core.Diagnostics.BoqLog.Info("Mode sans échec : fenêtre dessinée par le processeur, effets coupés.");
                }
            }
            catch (System.Exception ex) { DanCI.BOQ.Core.Diagnostics.BoqLog.Warn("Mode sans échec : dessin par le processeur impossible (" + ex.Message + ")."); }
        }

        private void SafeModeBox_Loaded(object sender, RoutedEventArgs e)
        {
            try { SafeModeBox.IsChecked = DanCI.BOQ.Core.Diagnostics.CrashGuard.SafeMode; } catch (System.Exception) { }
        }

        private void SafeModeBox_Click(object sender, RoutedEventArgs e)
        {
            bool on = SafeModeBox.IsChecked == true;
            DanCI.BOQ.Core.Diagnostics.CrashGuard.SetSafeMode(on);
            if (DataContext is BoqWindowViewModel vm)
                vm.Status = "Mode sans échec " + (on ? "activé" : "désactivé") + " : fermez puis rouvrez la fenêtre DanCI pour l'appliquer.";
        }

        // ---- 0.220.0 : case « Mode leger » (Parametres > Interface).
        private void LightModeBox_Loaded(object sender, RoutedEventArgs e)
        {
            try { LightModeBox.IsChecked = UiLight.Chosen; } catch (System.Exception) { }
        }

        private void LightModeBox_Click(object sender, RoutedEventArgs e)
        {
            bool light = LightModeBox.IsChecked == true;
            UiLight.Save(light);
            if (DataContext is BoqWindowViewModel vm)
                vm.Status = light == UiLight.Active
                    ? "Mode léger " + (light ? "activé" : "désactivé") + "."
                    : "Mode léger " + (light ? "activé" : "désactivé") + " : fermez puis rouvrez la fenêtre DanCI pour l'appliquer.";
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
        // ---- 0.210.0 : nettete du style classique (fond blanc).
        // Texte cale sur les pixels de l'ecran (rendu « Display » + ClearType), mise en page arrondie au pixel,
        // et retrait des ombres portees : un effet sur un conteneur rend son texte flou (lissage en gris).
        // Le style futuriste n'est pas touche ; l'ecran d'ouverture garde ses effets.
        private readonly System.Runtime.CompilerServices.ConditionalWeakTable<UIElement, System.Windows.Media.Effects.Effect> removedEffects =
            new System.Runtime.CompilerServices.ConditionalWeakTable<UIElement, System.Windows.Media.Effects.Effect>();
        private readonly System.Collections.Generic.List<System.WeakReference<UIElement>> removedList = new System.Collections.Generic.List<System.WeakReference<UIElement>>();
        private bool sharpHooked, sharpPending;

        private void ApplySharpness(bool classic)
        {
            try
            {
                TextOptions.SetTextFormattingMode(this, classic ? TextFormattingMode.Display : TextFormattingMode.Ideal);
                TextOptions.SetTextRenderingMode(this, classic ? TextRenderingMode.ClearType : TextRenderingMode.Auto);
                TextOptions.SetTextHintingMode(this, classic ? TextHintingMode.Fixed : TextHintingMode.Auto);
                System.Windows.Media.RenderOptions.SetClearTypeHint(this, classic ? System.Windows.Media.ClearTypeHint.Enabled : System.Windows.Media.ClearTypeHint.Auto);
                UseLayoutRounding = classic;
                if (!sharpHooked)
                {
                    sharpHooked = true;
                    // Nouveaux onglets ou sous-onglets affiches : on repasse sur ce qui vient d'etre cree.
                    AddHandler(System.Windows.Controls.Primitives.Selector.SelectionChangedEvent,
                        new System.Windows.Controls.SelectionChangedEventHandler((s, e) => ScheduleSharpEffects()), true);
                    Loaded += (s, e) => ScheduleSharpEffects();
                }
                if (classic) ScheduleSharpEffects();
                else RestoreEffects();
            }
            catch (System.Exception ex)
            {
                DanCI.BOQ.Core.Diagnostics.BoqLog.Warn("Netteté du style classique non appliquée : " + ex.Message);
            }
        }

        private void ScheduleSharpEffects()
        {
            if (sharpPending || !DanCI.BOQ.UI.Themes.ThemeColors.IsClassic) return;
            sharpPending = true;
            Dispatcher.BeginInvoke(new System.Action(() =>
            {
                sharpPending = false;
                try { if (DanCI.BOQ.UI.Themes.ThemeColors.IsClassic) StripEffects(this); }
                catch (System.Exception ex) { DanCI.BOQ.Core.Diagnostics.BoqLog.Warn("Netteté : " + ex.Message); }
            }), System.Windows.Threading.DispatcherPriority.Loaded);
        }

        private void StripEffects(DependencyObject node)
        {
            if (ReferenceEquals(node, Splash)) return;   // l'ecran d'ouverture garde ses lumieres
            if (node is UIElement el && (el.Effect is System.Windows.Media.Effects.DropShadowEffect || el.Effect is System.Windows.Media.Effects.BlurEffect))
            {
                if (!removedEffects.TryGetValue(el, out _))
                {
                    removedEffects.Add(el, el.Effect);
                    removedList.Add(new System.WeakReference<UIElement>(el));
                }
                el.Effect = null;
            }
            int n = System.Windows.Media.VisualTreeHelper.GetChildrenCount(node);
            for (int i = 0; i < n; i++) StripEffects(System.Windows.Media.VisualTreeHelper.GetChild(node, i));
        }

        private void RestoreEffects()
        {
            foreach (var w in removedList)
            {
                if (w.TryGetTarget(out UIElement el) && removedEffects.TryGetValue(el, out var fx))
                {
                    el.Effect = fx;
                    removedEffects.Remove(el);
                }
            }
            removedList.Clear();
        }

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
                ApplySharpness(classic);
                ThemeError = null;
            }
            catch (System.Exception ex)
            {
                ThemeError = ex.GetType().Name + " : " + ex.Message;
            }
        }
    }
}

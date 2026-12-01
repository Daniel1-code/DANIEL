using System.Windows;
using System.Windows.Markup;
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
            // Le tableau de bord reste un cockpit sombre, meme en style classique.
            DanCI.BOQ.UI.Themes.ThemeColors.Attach(DashboardRoot.Resources, darkOnly: true);
            System.EventHandler onStyle = (s, e) => ApplyTheme();
            DanCI.BOQ.UI.Themes.ThemeColors.StyleChanged += onStyle;
            Closed += (s, e) => DanCI.BOQ.UI.Themes.ThemeColors.StyleChanged -= onStyle;
            // Formats francais (1 234,56) dans toutes les liaisons.
            Language = XmlLanguage.GetLanguage("fr-FR");
            DataContext = viewModel;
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

        // ---- Bande defilante du tableau de bord : la liste est doublee, on la fait glisser de la moitie de sa
        // largeur puis on recommence (sans couture). Vitesse constante ; survol = pause.
        private System.Windows.Media.Animation.AnimationClock tickerClock;
        private const double TickerSpeed = 55.0; // pixels par seconde

        private void TickerStrip_SizeChanged(object sender, SizeChangedEventArgs e)
        {
            if (!e.WidthChanged) return;
            double half = TickerStrip.ActualWidth / 2;
            tickerClock?.Controller?.Stop();
            if (half < 10)
            {
                TickerShift.ApplyAnimationClock(System.Windows.Media.TranslateTransform.XProperty, null);
                return;
            }
            var anim = new System.Windows.Media.Animation.DoubleAnimation(0, -half, new Duration(System.TimeSpan.FromSeconds(half / TickerSpeed)))
            {
                RepeatBehavior = System.Windows.Media.Animation.RepeatBehavior.Forever
            };
            tickerClock = anim.CreateClock();
            TickerShift.ApplyAnimationClock(System.Windows.Media.TranslateTransform.XProperty, tickerClock);
        }

        private void Ticker_MouseEnter(object sender, System.Windows.Input.MouseEventArgs e) => tickerClock?.Controller?.Pause();

        private void Ticker_MouseLeave(object sender, System.Windows.Input.MouseEventArgs e) => tickerClock?.Controller?.Resume();

        // ---- Guide illustre : vraies captures des onglets, puis guide PDF genere par l'extension.
        private static readonly (int Tab, string Key)[] GuideScreens =
        {
            (0, "fenetre"), (1, "boq"), (2, "audit"), (3, "forfaits"), (12, "bpu"), (13, "descriptif"), (14, "temps"), (15, "sousdetail"), (8, "planning"), (11, "parametres")
        };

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

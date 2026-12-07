using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Animation;

namespace DanCI.BOQ.UI.Views
{
    /// <summary>Titre de section du tableau de bord : icone, titre, sous-titre, etiquette, ligne lumineuse.</summary>
    public partial class SectionTitle : UserControl
    {
        public static readonly DependencyProperty TitleProperty = Reg(nameof(Title), typeof(string), null);
        public static readonly DependencyProperty SubtitleProperty = Reg(nameof(Subtitle), typeof(string), null);
        public static readonly DependencyProperty ChipProperty = Reg(nameof(Chip), typeof(string), null);
        public static readonly DependencyProperty AccentProperty = Reg(nameof(Accent), typeof(Color), Color.FromRgb(0x22, 0xE4, 0xFF));
        public static readonly DependencyProperty IconProperty = Reg(nameof(Icon), typeof(Geometry), null);

        private static DependencyProperty Reg(string name, Type type, object def) =>
            DependencyProperty.Register(name, type, typeof(SectionTitle), new PropertyMetadata(def, (d, e) => ((SectionTitle)d).Refresh()));

        public string Title { get => (string)GetValue(TitleProperty); set => SetValue(TitleProperty, value); }
        public string Subtitle { get => (string)GetValue(SubtitleProperty); set => SetValue(SubtitleProperty, value); }
        public string Chip { get => (string)GetValue(ChipProperty); set => SetValue(ChipProperty, value); }
        public Color Accent { get => (Color)GetValue(AccentProperty); set => SetValue(AccentProperty, value); }
        public Geometry Icon { get => (Geometry)GetValue(IconProperty); set => SetValue(IconProperty, value); }

        public SectionTitle()
        {
            InitializeComponent();
            Refresh();
            Loaded += (s, e) => StartGlint();
            SizeChanged += (s, e) => { if (e.WidthChanged) StartGlint(); };
        }

        private void Refresh()
        {
            try { RefreshCore(); }
            catch (Exception ex) { DanCI.BOQ.Core.Diagnostics.BoqLog.Error("Titre de section non mis à jour.", ex); }
        }

        private void RefreshCore()
        {
            if (TitleText == null) return;
            Color c = Accent;
            TitleText.Text = Title ?? string.Empty;
            // 0.152.0 : titre dans la couleur du texte (la couleur de la section reste sur le pictogramme).
            SubtitleText.Text = Subtitle ?? string.Empty;
            SubtitleText.Visibility = string.IsNullOrEmpty(Subtitle) ? Visibility.Collapsed : Visibility.Visible;
            Tile.Background = new SolidColorBrush(Color.FromArgb(26, c.R, c.G, c.B));
            Tile.BorderBrush = new SolidColorBrush(Color.FromArgb(150, c.R, c.G, c.B));
            IconPath.Fill = new SolidColorBrush(c);
            TileGlow.Color = c;
            IconPath.Data = Icon;
            IconPath.Visibility = Icon == null ? Visibility.Collapsed : Visibility.Visible;
            Line.SetResourceReference(Border.BackgroundProperty, "Fx.Chic.Edge");   // filet fin et neutre (0.152.0)
            ChipText.Text = Chip ?? string.Empty;
            ChipText.Foreground = new SolidColorBrush(c);
            ChipBorder.BorderBrush = new SolidColorBrush(Color.FromArgb(110, c.R, c.G, c.B));
            ChipBorder.Background = new SolidColorBrush(Color.FromArgb(28, c.R, c.G, c.B));
            ChipBorder.Visibility = string.IsNullOrEmpty(Chip) ? Visibility.Collapsed : Visibility.Visible;
        }

        /// <summary>Un reflet traverse la ligne toutes les 6 secondes.</summary>
        private void StartGlint()
        {
            try { StartGlintCore(); }
            catch (Exception ex)
            {
                DanCI.BOQ.Core.Diagnostics.BoqLog.Error("Reflet du titre de section arrêté.", ex);
                try { Glint.Visibility = Visibility.Collapsed; } catch (Exception) { }
            }
        }

        private void StartGlintCore()
        {
            // 0.152.0 : plus de reflet qui traverse le filet (effet decoratif retire).
            if (Glint != null)
            {
                GlintMove.BeginAnimation(TranslateTransform.XProperty, null);
                Glint.Visibility = Visibility.Collapsed;
                return;
            }
            Glint.Visibility = Visibility.Visible;
            var a = new DoubleAnimationUsingKeyFrames { RepeatBehavior = RepeatBehavior.Forever, Duration = new Duration(TimeSpan.FromSeconds(6)) };
            a.KeyFrames.Add(new DiscreteDoubleKeyFrame(-80, KeyTime.FromTimeSpan(TimeSpan.Zero)));
            a.KeyFrames.Add(new EasingDoubleKeyFrame(ActualWidth + 10, KeyTime.FromTimeSpan(TimeSpan.FromSeconds(1.6)), new SineEase { EasingMode = EasingMode.EaseInOut }));
            a.KeyFrames.Add(new DiscreteDoubleKeyFrame(ActualWidth + 10, KeyTime.FromTimeSpan(TimeSpan.FromSeconds(6))));
            GlintMove.BeginAnimation(TranslateTransform.XProperty, a);
        }
    }
}

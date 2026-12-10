using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Shapes;
using DanCI.BOQ.UI.Themes;

namespace DanCI.BOQ.UI.Views
{
    /// <summary>
    /// 0.214.0 — CHAPITRE du tableau de bord : grand numero fin, titre, phrase courte, et un filet lumineux qui
    /// court jusqu'au bord droit (losange au depart, graduations a l'arrivee). Range les sections en trois
    /// chapitres (vue d'ensemble, chantier, couts). <see cref="Play"/> trace le filet et fait apparaitre le
    /// numero ; avant, <see cref="Prepare"/> les masque. Sans appel, tout est affiche normalement.
    /// Affichage seulement.
    /// </summary>
    public sealed class ChapterDivider : Grid
    {
        private readonly TextBlock number = new TextBlock { FontSize = 40, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, -6, 16, -6) };
        private readonly TextBlock title = new TextBlock { FontSize = 18 };
        private readonly TextBlock sub = new TextBlock { FontSize = 11.5, Margin = new Thickness(0, 2, 0, 0), TextTrimming = TextTrimming.CharacterEllipsis };
        private readonly StackPanel texts = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
        private readonly Border line = new Border { Height = 1, VerticalAlignment = VerticalAlignment.Center, RenderTransformOrigin = new Point(0, 0.5) };
        private readonly ScaleTransform lineScale = new ScaleTransform(1, 1);
        private readonly TranslateTransform numberMove = new TranslateTransform();
        private readonly Path diamond = new Path { Width = 8, Height = 8, Stretch = Stretch.Fill, Data = Geometry.Parse("M0.5,0 L1,0.5 0.5,1 0,0.5Z"), VerticalAlignment = VerticalAlignment.Center, HorizontalAlignment = HorizontalAlignment.Left, Margin = new Thickness(-4, 0, 0, 0) };
        private readonly StackPanel ticks = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Center };
        private readonly Border glint = new Border { Width = 120, Height = 3, HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Center, Opacity = 0 };
        private readonly TranslateTransform glintMove = new TranslateTransform();

        public string Number { get => number.Text; set => number.Text = value; }
        public string Title { get => title.Text; set => title.Text = value; }
        public string Subtitle { get => sub.Text; set => sub.Text = value; }

        public ChapterDivider()
        {
            Margin = new Thickness(2, 18, 0, 12);
            ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            number.RenderTransform = numberMove;
            Children.Add(number);
            texts.Children.Add(title);
            texts.Children.Add(sub);
            SetColumn(texts, 1);
            Children.Add(texts);
            var lineHost = new Grid { Margin = new Thickness(22, 0, 4, 0), ClipToBounds = false };
            line.RenderTransform = lineScale;
            glint.RenderTransform = glintMove;
            lineHost.Children.Add(line);
            lineHost.Children.Add(glint);
            lineHost.Children.Add(diamond);
            for (int i = 0; i < 3; i++) ticks.Children.Add(new Border { Width = i == 2 ? 14 : 2, Height = 5, Margin = new Thickness(i == 0 ? 0 : 4, 0, 0, 0) });
            lineHost.Children.Add(ticks);
            SetColumn(lineHost, 2);
            Children.Add(lineHost);
            Loaded += (s, e) => { ThemeColors.StyleChanged += OnStyle; Paint(); };
            Unloaded += (s, e) => ThemeColors.StyleChanged -= OnStyle;
        }

        private void OnStyle(object sender, EventArgs e) => Paint();

        private Color C(string key, Color fallback) => TryFindResource(key) is Color c ? c : fallback;

        private void Paint()
        {
            try
            {
                bool classic = ThemeColors.IsClassic;
                Color acc = C("Fx.AccentColor", Color.FromRgb(0x00, 0xE5, 0xFF));
                Color violet = Color.FromRgb(0x8B, 0x6C, 0xFF);
                number.SetResourceReference(TextBlock.FontFamilyProperty, "Fx.Font.Light");
                title.SetResourceReference(TextBlock.FontFamilyProperty, "Fx.Font.Title");
                sub.SetResourceReference(TextBlock.FontFamilyProperty, "Fx.Font.Body");
                title.SetResourceReference(TextBlock.ForegroundProperty, "Fx.Text");
                sub.SetResourceReference(TextBlock.ForegroundProperty, "Fx.Muted");
                number.Foreground = classic
                    ? (Brush)new SolidColorBrush(acc)
                    : new LinearGradientBrush(Color.FromArgb(255, acc.R, acc.G, acc.B), Color.FromArgb(200, violet.R, violet.G, violet.B), 90);
                number.Effect = classic ? null : new System.Windows.Media.Effects.DropShadowEffect { Color = acc, BlurRadius = 16, ShadowDepth = 0, Opacity = 0.45 };
                line.Background = new LinearGradientBrush
                {
                    StartPoint = new Point(0, 0), EndPoint = new Point(1, 0),
                    GradientStops =
                    {
                        new GradientStop(Color.FromArgb(classic ? (byte)160 : (byte)230, acc.R, acc.G, acc.B), 0),
                        new GradientStop(Color.FromArgb(classic ? (byte)70 : (byte)110, classic ? acc.R : violet.R, classic ? acc.G : violet.G, classic ? acc.B : violet.B), 0.55),
                        new GradientStop(Color.FromArgb(classic ? (byte)40 : (byte)50, classic ? acc.R : violet.R, classic ? acc.G : violet.G, classic ? acc.B : violet.B), 1)
                    }
                };
                diamond.Fill = new SolidColorBrush(acc);
                diamond.Effect = classic ? null : new System.Windows.Media.Effects.DropShadowEffect { Color = acc, BlurRadius = 8, ShadowDepth = 0, Opacity = 0.9 };
                foreach (object o in ticks.Children) if (o is Border b) b.Background = new SolidColorBrush(Color.FromArgb(170, acc.R, acc.G, acc.B));
                glint.Background = new LinearGradientBrush
                {
                    StartPoint = new Point(0, 0), EndPoint = new Point(1, 0),
                    GradientStops = { new GradientStop(Color.FromArgb(0, 255, 255, 255), 0), new GradientStop(Color.FromArgb(230, 0xF2, 0xFD, 0xFF), 0.55), new GradientStop(Color.FromArgb(0, 255, 255, 255), 1) }
                };
            }
            catch (Exception ex) { DanCI.BOQ.Core.Diagnostics.BoqLog.Error("Chapitre du tableau de bord non dessiné.", ex); }
        }

        /// <summary>Masque le numero, le texte et le filet en attendant <see cref="Play"/>.</summary>
        public void Prepare()
        {
            number.Opacity = 0;
            texts.Opacity = 0;
            lineScale.ScaleX = 0;
            ticks.Opacity = 0;
        }

        /// <summary>Le numero monte et s'allume, le texte suit, le filet court jusqu'au bord, un reflet le parcourt.</summary>
        public void Play()
        {
            try
            {
                var ease = new CubicEase { EasingMode = EasingMode.EaseOut };
                DoubleAnimation A(double from, double to, double s, double at) =>
                    new DoubleAnimation(from, to, new Duration(TimeSpan.FromSeconds(s))) { BeginTime = TimeSpan.FromSeconds(at), EasingFunction = ease };
                number.BeginAnimation(OpacityProperty, A(0, 1, 0.45, 0));
                numberMove.BeginAnimation(TranslateTransform.YProperty, A(10, 0, 0.5, 0));
                texts.BeginAnimation(OpacityProperty, A(0, 1, 0.45, 0.12));
                lineScale.BeginAnimation(ScaleTransform.ScaleXProperty, A(0, 1, 0.9, 0.15));
                ticks.BeginAnimation(OpacityProperty, A(0, 1, 0.3, 0.95));
                if (!ThemeColors.IsClassic && ActualWidth > 200)
                {
                    double run = Math.Max(200, ActualWidth - 260);
                    glint.BeginAnimation(OpacityProperty, A(1, 0, 0.3, 1.25));
                    glintMove.BeginAnimation(TranslateTransform.XProperty, A(-120, run, 1.1, 0.2));
                }
            }
            catch (Exception ex)
            {
                DanCI.BOQ.Core.Diagnostics.BoqLog.Error("Chapitre du tableau de bord non animé.", ex);
                Show();
            }
        }

        /// <summary>Affiche tout, sans animation.</summary>
        public void Show()
        {
            number.BeginAnimation(OpacityProperty, null);
            texts.BeginAnimation(OpacityProperty, null);
            lineScale.BeginAnimation(ScaleTransform.ScaleXProperty, null);
            ticks.BeginAnimation(OpacityProperty, null);
            number.Opacity = texts.Opacity = ticks.Opacity = 1;
            lineScale.ScaleX = 1;
        }
    }
}

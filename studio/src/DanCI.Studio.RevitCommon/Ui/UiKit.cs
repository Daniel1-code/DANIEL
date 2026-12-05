using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using DanCI.BOQ.UI.Themes;

namespace DanCI.Studio.RevitCommon.Ui
{
    /// <summary>
    /// Petits elements d'interface communs aux fenetres des extensions du Studio, au style DanCI (futuriste ou classique,
    /// choisi dans DanCI BOQ : Parametres &gt; Interface) par les ressources dynamiques Fx.* du BOQ.
    /// </summary>
    public static class UiKit
    {
        private static readonly DanCI.Studio.Common.StudioLog Log = new DanCI.Studio.Common.StudioLog("Studio");

        /// <summary>Applique le style DanCI a une fenetre et la rattache a Revit.</summary>
        public static void Themed(Window w)
        {
            try
            {
                if (!ThemeColors.IsClassic) w.Resources.MergedDictionaries.Add(new FuturisticTheme());
                ThemeColors.Attach(w.Resources);
            }
            catch (Exception ex)
            {
                Log.Warn("Thème non appliqué : " + ex.Message);
            }
            w.SetResourceReference(Control.BackgroundProperty, "Fx.Night");
            w.SetResourceReference(Control.ForegroundProperty, "Fx.Text");
            w.FontSize = 12.5;
            w.WindowStartupLocation = WindowStartupLocation.CenterScreen;
            try { new System.Windows.Interop.WindowInteropHelper(w).Owner = System.Diagnostics.Process.GetCurrentProcess().MainWindowHandle; } catch (Exception) { }
        }

        public static TextBlock Title(string text, double size = 20) => Ink(new TextBlock { Text = text, FontSize = size, FontWeight = FontWeights.Light, Margin = new Thickness(0, 0, 0, 4) }, "Fx.Ink.Strong");

        public static TextBlock Label(string text, bool muted = false) =>
            Ink(new TextBlock { Text = text, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 2, 0, 2) }, muted ? "Fx.Muted" : "Fx.Text");

        public static TextBlock Ink(TextBlock t, string key)
        {
            t.SetResourceReference(TextBlock.ForegroundProperty, key);
            return t;
        }

        public static Button Button(string text, RoutedEventHandler click, bool primary = false)
        {
            var b = new Button { Content = text, Padding = new Thickness(14, 6, 14, 6), Margin = new Thickness(0, 0, 8, 0), MinWidth = 90 };
            if (primary) b.FontWeight = FontWeights.SemiBold;
            b.Click += click;
            return b;
        }

        public static Border Card(UIElement content, string accent = null)
        {
            var b = new Border { Padding = new Thickness(12, 8, 12, 8), Margin = new Thickness(0, 0, 8, 8), CornerRadius = new CornerRadius(8), BorderThickness = new Thickness(1), Child = content };
            b.SetResourceReference(Border.BackgroundProperty, "Fx.Panel");
            b.SetResourceReference(Border.BorderBrushProperty, accent ?? "Fx.Line");
            return b;
        }

        /// <summary>Tuile de chiffre : « 12 / modifies ».</summary>
        public static Border Tile(string value, string caption, string inkKey)
        {
            var p = new StackPanel { MinWidth = 120 };
            p.Children.Add(Ink(new TextBlock { Text = value, FontSize = 22, FontWeight = FontWeights.SemiBold }, inkKey));
            p.Children.Add(Label(caption, true));
            return Card(p);
        }

        /// <summary>Bandeau d'avertissement (orange) ou d'information.</summary>
        public static Border Banner(string text, bool warning = true)
        {
            var t = Ink(new TextBlock { Text = (warning ? "⚠  " : "ⓘ  ") + text, TextWrapping = TextWrapping.Wrap }, warning ? "Fx.Ink.Amber" : "Fx.Ink.Cyan");
            var b = new Border { Padding = new Thickness(10, 6, 10, 6), Margin = new Thickness(0, 0, 0, 6), CornerRadius = new CornerRadius(6), BorderThickness = new Thickness(1), Child = t };
            b.SetResourceReference(Border.BackgroundProperty, "Fx.Panel2");
            b.SetResourceReference(Border.BorderBrushProperty, warning ? "Fx.Ink.Amber" : "Fx.Line");
            return b;
        }

        public static UIElement Row(params UIElement[] items)
        {
            var p = new WrapPanel { Margin = new Thickness(0, 4, 0, 4) };
            foreach (UIElement i in items) p.Children.Add(i);
            return p;
        }

        public static void Message(string title, string text, bool error = false) =>
            MessageBox.Show(text, title, MessageBoxButton.OK, error ? MessageBoxImage.Warning : MessageBoxImage.Information);
    }
}

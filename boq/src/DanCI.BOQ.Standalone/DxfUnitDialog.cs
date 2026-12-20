using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace DanCI.BOQ.Standalone
{
    /// <summary>
    /// 0.253.0 : le plan DXF ne dit pas son unite ($INSUNITS absent) : DanCI ne la suppose jamais, il la demande,
    /// en montrant la taille du dessin dans chaque unite pour aider a choisir.
    /// </summary>
    internal sealed class DxfUnitDialog : Window
    {
        public double? UnitToMeters { get; private set; }
        public string UnitName { get; private set; }

        private static readonly Brush Text = new SolidColorBrush(Color.FromRgb(0xE8, 0xF0, 0xFA));
        private static readonly Brush Sub = new SolidColorBrush(Color.FromRgb(0x9F, 0xB2, 0xCC));

        public DxfUnitDialog(string fileName, double width, double height)
        {
            Title = "DanCI — unité du plan DXF";
            SizeToContent = SizeToContent.WidthAndHeight;
            ResizeMode = ResizeMode.NoResize;
            WindowStartupLocation = WindowStartupLocation.CenterOwner;
            Background = new SolidColorBrush(Color.FromRgb(0x0B, 0x17, 0x2C));
            FontFamily = new FontFamily("Segoe UI");
            var fr = CultureInfo.GetCultureInfo("fr-FR");

            var panel = new StackPanel { Margin = new Thickness(22, 18, 22, 18), MaxWidth = 520 };
            panel.Children.Add(new TextBlock
            {
                Text = "Dans quelle unité est dessiné « " + fileName + " » ?",
                Foreground = Text, FontSize = 15, FontWeight = FontWeights.SemiBold, TextWrapping = TextWrapping.Wrap
            });
            panel.Children.Add(new TextBlock
            {
                Text = "Le fichier ne le précise pas. DanCI ne devine pas : une mauvaise unité fausserait toutes les longueurs et surfaces. " +
                       "Taille du dessin : " + width.ToString("#,##0.##", fr) + " × " + height.ToString("#,##0.##", fr) + " unités.",
                Foreground = Sub, FontSize = 12, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 6, 0, 12)
            });
            void Choice(string name, double factor)
            {
                var b = new Button
                {
                    Content = name + " — le dessin mesurerait " + (width * factor).ToString("#,##0.##", fr) + " m × " + (height * factor).ToString("#,##0.##", fr) + " m",
                    HorizontalContentAlignment = HorizontalAlignment.Left,
                    Padding = new Thickness(12, 7, 12, 8), Margin = new Thickness(0, 0, 0, 6), FontSize = 13,
                    Foreground = Text, Background = new SolidColorBrush(Color.FromArgb(0x30, 0x22, 0xE4, 0xFF)),
                    BorderBrush = new SolidColorBrush(Color.FromArgb(0x66, 0x22, 0xE4, 0xFF))
                };
                b.Click += (s, e) => { UnitToMeters = factor; UnitName = name.ToLowerInvariant(); DialogResult = true; };
                panel.Children.Add(b);
            }
            Choice("Millimètres", 0.001);
            Choice("Centimètres", 0.01);
            Choice("Mètres", 1.0);
            Choice("Pouces", 0.0254);
            Choice("Pieds", 0.3048);
            var cancel = new Button { Content = "Annuler", IsCancel = true, HorizontalAlignment = HorizontalAlignment.Right, Padding = new Thickness(14, 5, 14, 6), Margin = new Thickness(0, 6, 0, 0) };
            panel.Children.Add(cancel);
            Content = panel;
        }
    }
}

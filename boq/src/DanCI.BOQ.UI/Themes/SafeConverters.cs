using System;
using System.Globalization;
using System.Windows;
using System.Windows.Data;
using System.Windows.Media;

namespace DanCI.BOQ.UI.Themes
{
    /// <summary>
    /// 0.250.2 : couleur « sure ». Une couleur vide (null) ou illisible laisse la valeur par defaut,
    /// exactement comme avant, mais sans erreur de liaison dans le journal de WPF (relevee par l'autotest).
    /// </summary>
    public sealed class SafeBrushConverter : IValueConverter
    {
        private static readonly BrushConverter Parser = new BrushConverter();

        public object Convert(object value, Type targetType, object parameter, CultureInfo culture)
        {
            if (value is Brush brush) return brush;
            if (value is Color color) return new SolidColorBrush(color);
            if (value is string text && text.Trim().Length > 0)
            {
                try { return Parser.ConvertFromString(text.Trim()) ?? DependencyProperty.UnsetValue; }
                catch (FormatException) { return DependencyProperty.UnsetValue; }
                catch (NotSupportedException) { return DependencyProperty.UnsetValue; }
            }
            return DependencyProperty.UnsetValue;
        }

        public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture) => Binding.DoNothing;
    }

    /// <summary>0.250.2 : police « sure » (nom vide ou null : police par defaut, sans erreur de liaison).</summary>
    public sealed class SafeFontConverter : IValueConverter
    {
        public object Convert(object value, Type targetType, object parameter, CultureInfo culture)
        {
            if (value is FontFamily font) return font;
            if (value is string name && name.Trim().Length > 0) return new FontFamily(name.Trim());
            return DependencyProperty.UnsetValue;
        }

        public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture) => Binding.DoNothing;
    }
}

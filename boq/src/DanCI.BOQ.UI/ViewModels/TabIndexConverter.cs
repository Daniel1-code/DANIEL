using System;
using System.Globalization;
using System.Windows.Data;

namespace DanCI.BOQ.UI.ViewModels
{
    /// <summary>
    /// Navigation laterale : un bouton est coche quand la page affichee est la sienne (parametre = index de
    /// l'onglet) ; le cocher affiche sa page. Les index des onglets ne changent pas (code, captures, autotest).
    /// </summary>
    public sealed class TabIndexConverter : IValueConverter
    {
        public object Convert(object value, Type targetType, object parameter, CultureInfo culture) =>
            value is int i && int.TryParse(parameter as string, NumberStyles.Integer, CultureInfo.InvariantCulture, out int p) && i == p;

        public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture) =>
            value is bool b && b && int.TryParse(parameter as string, NumberStyles.Integer, CultureInfo.InvariantCulture, out int p) ? (object)p : Binding.DoNothing;
    }
}

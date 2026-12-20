using System;
using System.Globalization;
using System.Windows.Data;

namespace DanCI.BOQ.UI.ViewModels
{
    /// <summary>
    /// Etape du travail de la page affichee (0 = pilotage / projet, 1 a 5) comparee a une etape donnee.
    /// Parametre « n:mode » : is (vrai si meme etape), opacity (etapes atteintes pleines), width (pastille allongee sur l'etape en cours).
    /// </summary>
    public sealed class StepConverter : IValueConverter
    {
        public object Convert(object value, Type targetType, object parameter, CultureInfo culture)
        {
            int step = value is int v ? v : 0;
            string[] p = (parameter as string ?? "0:is").Split(':');
            int n = int.TryParse(p[0], NumberStyles.Integer, CultureInfo.InvariantCulture, out int x) ? x : 0;
            switch (p.Length > 1 ? p[1] : "is")
            {
                case "opacity": return step >= n ? 1.0 : 0.25;
                case "width": return step == n ? 22.0 : 8.0;
                default: return step == n;
            }
        }

        public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture) => Binding.DoNothing;
    }
}

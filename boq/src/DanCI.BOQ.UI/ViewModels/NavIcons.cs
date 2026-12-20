using System.Windows;
using System.Windows.Media;
using DanCI.BOQ.Core.Model;

namespace DanCI.BOQ.UI.ViewModels
{
    /// <summary>
    /// Icones de la navigation (geometries figees, partagees) et propriete attachee « Icon » portee par
    /// chaque bouton de navigation : vm:NavIcons.Icon="{x:Static vm:NavIcons.Audit}".
    /// </summary>
    public static class NavIcons
    {
        public static readonly Geometry Target = Make(UiIcons.Target);
        public static readonly Geometry Dashboard = Make(UiIcons.Dashboard);
        public static readonly Geometry Audit = Make(UiIcons.Audit);
        public static readonly Geometry Materials = Make(UiIcons.Materials);
        public static readonly Geometry Excluded = Make(UiIcons.Excluded);
        public static readonly Geometry Boq = Make(UiIcons.Boq);
        public static readonly Geometry Levels = Make(UiIcons.Levels);
        public static readonly Geometry Descriptive = Make(UiIcons.Descriptive);
        public static readonly Geometry Lumpsum = Make(UiIcons.Lumpsum);
        public static readonly Geometry Prices = Make(UiIcons.Prices);
        public static readonly Geometry SubDetail = Make(UiIcons.SubDetail);
        public static readonly Geometry Times = Make(UiIcons.Times);
        public static readonly Geometry Validation = Make(UiIcons.Validation);
        public static readonly Geometry Planning = Make(UiIcons.Planning);
        public static readonly Geometry Tracking = Make(UiIcons.Tracking);
        public static readonly Geometry Situations = Make(UiIcons.Situations);
        public static readonly Geometry Amendments = Make(UiIcons.Amendments);
        public static readonly Geometry Cashflow = Make(UiIcons.Cashflow);
        public static readonly Geometry Supply = Make(UiIcons.Supply);
        public static readonly Geometry Diary = Make(UiIcons.Diary);
        public static readonly Geometry Reserves = Make(UiIcons.Reserves);
        public static readonly Geometry Subcontracts = Make(UiIcons.Subcontracts);
        public static readonly Geometry Meetings = Make(UiIcons.Meetings);
        public static readonly Geometry SiteReport = Make(UiIcons.SiteReport);
        public static readonly Geometry Documents = Make(UiIcons.Documents);
        public static readonly Geometry Tender = Make(UiIcons.Tender);
        public static readonly Geometry Rooms = Make(UiIcons.Rooms);
        public static readonly Geometry Rebar = Make(UiIcons.Rebar);
        public static readonly Geometry Carbon = Make(UiIcons.Carbon);
        public static readonly Geometry HeatLoss = Make(UiIcons.HeatLoss);
        public static readonly Geometry Sheets = Make(UiIcons.Sheets);
        public static readonly Geometry Settings = Make(UiIcons.Settings);
        public static readonly Geometry Eye = Make(UiIcons.Eye);
        public static readonly Geometry Download = Make(UiIcons.Download);
        public static readonly Geometry Cube = Make(UiIcons.Cube);
        public static readonly Geometry Play = Make(UiIcons.Play);

        public static readonly DependencyProperty IconProperty = DependencyProperty.RegisterAttached(
            "Icon", typeof(Geometry), typeof(NavIcons), new PropertyMetadata(null));

        public static Geometry GetIcon(DependencyObject o) => (Geometry)o.GetValue(IconProperty);

        public static void SetIcon(DependencyObject o, Geometry value) => o.SetValue(IconProperty, value);

        private static Geometry Make(string path)
        {
            Geometry g = Geometry.Parse("F1 " + path);
            g.Freeze();
            return g;
        }
    }
}

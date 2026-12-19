using System;
using System.Windows;
using System.Windows.Controls;

namespace DanCI.BOQ.UI.Views
{
    /// <summary>
    /// Grille equilibree (0.129.0) : les elements remplissent toute la largeur, en rangees de meme longueur
    /// (9 tuiles sur un ecran de 7 = 5 + 4 et non 7 + 2), sans trou a droite. Largeur minimale d'un element :
    /// <see cref="MinItemWidth"/> ; au plus <see cref="MaxColumns"/> colonnes.
    /// </summary>
    public sealed class BalancedPanel : Panel
    {
        public static readonly DependencyProperty MinItemWidthProperty = DependencyProperty.Register(nameof(MinItemWidth), typeof(double), typeof(BalancedPanel),
            new FrameworkPropertyMetadata(190.0, FrameworkPropertyMetadataOptions.AffectsMeasure));
        public static readonly DependencyProperty MaxColumnsProperty = DependencyProperty.Register(nameof(MaxColumns), typeof(int), typeof(BalancedPanel),
            new FrameworkPropertyMetadata(8, FrameworkPropertyMetadataOptions.AffectsMeasure));

        public double MinItemWidth { get => (double)GetValue(MinItemWidthProperty); set => SetValue(MinItemWidthProperty, value); }
        public int MaxColumns { get => (int)GetValue(MaxColumnsProperty); set => SetValue(MaxColumnsProperty, value); }

        private int Columns(double width)
        {
            int n = 0;
            foreach (UIElement c in InternalChildren) if (c != null && c.Visibility != Visibility.Collapsed) n++;
            if (n == 0) return 1;
            double min = Math.Max(40, MinItemWidth);
            int fit = double.IsInfinity(width) || double.IsNaN(width) || width <= 0 ? n : Math.Max(1, (int)(width / min));
            fit = Math.Max(1, Math.Min(Math.Min(fit, Math.Max(1, MaxColumns)), n));
            int rows = (int)Math.Ceiling(n / (double)fit);
            return Math.Max(1, (int)Math.Ceiling(n / (double)rows));   // rangees equilibrees
        }

        protected override Size MeasureOverride(Size available)
        {
            int cols = Columns(available.Width);
            double w = double.IsInfinity(available.Width) ? Math.Max(40, MinItemWidth) : available.Width / cols;
            double total = 0, rowH = 0;
            int i = 0;
            foreach (UIElement c in InternalChildren)
            {
                if (c == null || c.Visibility == Visibility.Collapsed) continue;
                c.Measure(new Size(w, double.PositiveInfinity));
                rowH = Math.Max(rowH, c.DesiredSize.Height);
                if (++i % cols == 0)
                {
                    total += rowH;
                    rowH = 0;
                }
            }
            total += rowH;
            return new Size(double.IsInfinity(available.Width) ? w * cols : available.Width, total);
        }

        protected override Size ArrangeOverride(Size final)
        {
            int cols = Columns(final.Width);
            double w = final.Width / cols;
            // Hauteur de chaque rangee = l'element le plus haut de la rangee (cartes alignees).
            var visible = new System.Collections.Generic.List<UIElement>();
            foreach (UIElement c in InternalChildren) if (c != null && c.Visibility != Visibility.Collapsed) visible.Add(c);
            double y = 0;
            for (int start = 0; start < visible.Count; start += cols)
            {
                double h = 0;
                for (int k = start; k < Math.Min(visible.Count, start + cols); k++) h = Math.Max(h, visible[k].DesiredSize.Height);
                for (int k = start; k < Math.Min(visible.Count, start + cols); k++) visible[k].Arrange(new Rect((k - start) * w, y, w, h));
                y += h;
            }
            return final;
        }
    }
}

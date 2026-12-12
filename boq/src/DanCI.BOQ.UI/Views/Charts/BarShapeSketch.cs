using System;
using System.Globalization;
using System.Linq;
using System.Windows;
using System.Windows.Media;
using DanCI.BOQ.Core.Reinforcement;

namespace DanCI.BOQ.UI.Views.Charts
{
    /// <summary>
    /// Croquis de faconnage d'une barre (0.229.0) : la forme reelle lue dans Revit, a l'echelle, trait acier lumineux,
    /// longueur des parties droites en mm du cote exterieur. Sans forme lue : « forme non lue ». Affichage seulement.
    /// </summary>
    public sealed class BarShapeSketch : FrameworkElement
    {
        public static readonly DependencyProperty ShapeProperty = DependencyProperty.Register(nameof(Shape), typeof(BarShape), typeof(BarShapeSketch),
            new FrameworkPropertyMetadata(null, FrameworkPropertyMetadataOptions.AffectsRender));

        public BarShape Shape { get => (BarShape)GetValue(ShapeProperty); set => SetValue(ShapeProperty, value); }

        private static readonly Brush Steel = Freeze(new SolidColorBrush(Color.FromRgb(0xFF, 0x9F, 0x43)));
        private static readonly Brush Label = Freeze(new SolidColorBrush(Color.FromRgb(0xC9, 0xD6, 0xEA)));
        private static readonly Brush Muted = Freeze(new SolidColorBrush(Color.FromArgb(0x99, 0xC9, 0xD6, 0xEA)));
        private static readonly Brush Plate = Freeze(new SolidColorBrush(Color.FromArgb(0x1A, 0xFF, 0x9F, 0x43)));
        private static readonly Typeface Face = new Typeface("Segoe UI");

        private static Brush Freeze(Brush b) { b.Freeze(); return b; }

        protected override void OnRender(DrawingContext dc)
        {
            double w = ActualWidth, h = ActualHeight;
            if (w < 10 || h < 10) return;
            dc.DrawRoundedRectangle(Plate, null, new Rect(0, 0, w, h), 4, 4);
            double dpi = VisualTreeHelper.GetDpi(this).PixelsPerDip;
            BarShape s = Shape;
            if (s == null || s.IsEmpty)
            {
                var t = new FormattedText("forme non lue", CultureInfo.CurrentCulture, FlowDirection.LeftToRight, Face, 10, Muted, dpi);
                dc.DrawText(t, new Point((w - t.Width) / 2, (h - t.Height) / 2));
                return;
            }
            double margin = Math.Max(10, h * 0.24), sw = Math.Max(1, s.MaxX - s.MinX), sh = s.MaxY - s.MinY;
            // Schematique : retours courts agrandis en hauteur ; les longueurs ecrites restent les vraies.
            double fitY = sh > 1 ? (h - 2 * margin) / sh : double.MaxValue;
            double kx = Math.Min((w - 2 * (margin + 16)) / sw, fitY);   // place pour la cote des retours
            double ky = sh > 1 ? Math.Min(fitY, Math.Max(kx, 0.55 * fitY)) : 0;
            double ox = (w - sw * kx) / 2, oy = (h + sh * ky) / 2;
            Point P(double x, double y) => new Point(ox + (x - s.MinX) * kx, oy - (y - s.MinY) * ky);

            var geo = new StreamGeometry();
            using (StreamGeometryContext g = geo.Open())
            {
                g.BeginFigure(P(s.Points[0].X, s.Points[0].Y), false, false);
                g.PolyLineTo(s.Points.Skip(1).Select(p => P(p.X, p.Y)).ToList(), true, true);
            }
            geo.Freeze();
            var pen = new Pen(Steel, 2.4) { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round, LineJoin = PenLineJoin.Round };
            dc.DrawGeometry(null, pen, geo);

            Point c = P(s.Points.Average(p => p.X), s.Points.Average(p => p.Y));
            var used = new System.Collections.Generic.List<Rect>();
            foreach (BarSegment seg in s.Segments.Where(x => x.Labelled))
            {
                Point a = P(seg.X0, seg.Y0), b = P(seg.X1, seg.Y1);
                Vector d = b - a;
                if (d.Length < 1) continue;
                var n = new Vector(-d.Y, d.X);
                n.Normalize();
                Point m = a + d / 2;
                if (Vector.Multiply(m - c, n) < 0) n = -n;
                var t = new FormattedText(Math.Round(seg.LengthMm).ToString("0", CultureInfo.InvariantCulture), CultureInfo.CurrentCulture,
                    FlowDirection.LeftToRight, Face, 9.5, Label, dpi);
                Point at = m + n * (t.Height * 0.75 + 2) - new Vector(t.Width / 2, t.Height / 2);
                at = new Point(Math.Max(1, Math.Min(w - t.Width - 1, at.X)), Math.Max(0, Math.Min(h - t.Height, at.Y)));
                var box = new Rect(at, new Size(t.Width, t.Height));
                if (used.Any(r => r.IntersectsWith(box))) continue;
                used.Add(box);
                dc.DrawText(t, at);
            }
        }
    }
}

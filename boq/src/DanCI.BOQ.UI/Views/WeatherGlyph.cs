using System;
using System.Windows;
using System.Windows.Media;
using DanCI.BOQ.Core.Planning;

namespace DanCI.BOQ.UI.Views
{
    /// <summary>
    /// Icone meteo dessinee (0.181.0) : soleil, nuage, pluie, orage, vent, brouillard, chaleur, poussiere.
    /// Remplace les emojis de Windows (petits, plats, differents d'un PC a l'autre). Dessin vectoriel net a
    /// toutes les tailles, lisible en theme sombre comme en theme clair (nuages bordes d'un filet).
    /// </summary>
    public sealed class WeatherGlyph : FrameworkElement
    {
        public static readonly DependencyProperty KindProperty = DependencyProperty.Register(
            nameof(Kind), typeof(WeatherKind), typeof(WeatherGlyph),
            new FrameworkPropertyMetadata(WeatherKind.Unknown, FrameworkPropertyMetadataOptions.AffectsRender));

        public WeatherKind Kind
        {
            get => (WeatherKind)GetValue(KindProperty);
            set => SetValue(KindProperty, value);
        }

        private static readonly Brush SunFill = Radial("#FFFFF1A8", "#FFFFC233", "#FFF59E0B");
        private static readonly Brush HeatFill = Radial("#FFFFE08A", "#FFFF8A3D", "#FFE8442C");
        private static readonly Brush DustFill = Radial("#FFF3DDB0", "#FFD9A45B", "#FFB07A3A");
        private static readonly Brush CloudFill = Linear("#FFFFFFFF", "#FFD3DEEE");
        private static readonly Brush DarkCloudFill = Linear("#FFB7C4D8", "#FF7D8DA8");
        private static readonly Brush RainBrush = Solid("#FF4DA3FF");
        private static readonly Brush Bolt = Solid("#FFFFC233");
        private static readonly Brush Air = Solid("#FF8FD3FF");
        private static readonly Brush Mist = Solid("#FF9DB0CC");
        private static readonly Brush Grit = Solid("#FFC08A4A");
        private static readonly Pen CloudEdge = Edge("#998FA6C8", 1.1);
        private static readonly Pen UnknownEdge = Dashed("#FF6F82A6");

        protected override void OnRender(DrawingContext dc)
        {
            double size = Math.Min(ActualWidth, ActualHeight);
            if (size <= 0) return;
            // Tout est dessine dans un carre de 48 x 48, centre puis mis a l'echelle.
            dc.PushTransform(new TranslateTransform((ActualWidth - size) / 2, (ActualHeight - size) / 2));
            dc.PushTransform(new ScaleTransform(size / 48.0, size / 48.0));
            switch (Kind)
            {
                case WeatherKind.Sun:
                    Sun(dc, 24, 24, 10, SunFill, Solid("#FFFFC233"), 8);
                    break;
                case WeatherKind.Heat:
                    Sun(dc, 24, 24, 11, HeatFill, Solid("#FFFF8A3D"), 12);
                    break;
                case WeatherKind.Cloud:
                    Sun(dc, 31, 16, 7, SunFill, Solid("#FFFFC233"), 8);
                    Cloud(dc, 4, 18, 1.0, CloudFill);
                    break;
                case WeatherKind.Rain:
                    Cloud(dc, 4, 8, 1.0, CloudFill);
                    Drops(dc, new[] { 15.0, 24, 33 }, 34, 6);
                    break;
                case WeatherKind.HeavyRain:
                    Cloud(dc, 4, 6, 1.0, DarkCloudFill);
                    Drops(dc, new[] { 12.0, 19, 26, 33 }, 31, 9);
                    break;
                case WeatherKind.Storm:
                    Cloud(dc, 4, 6, 1.0, DarkCloudFill);
                    var bolt = Geometry.Parse("M 25,26 L 18,37 L 23.5,37 L 20,46 L 30,33 L 24.5,33 L 28,26 Z");
                    dc.DrawGeometry(Bolt, null, bolt);
                    Drops(dc, new[] { 12.0, 35 }, 31, 6);
                    break;
                case WeatherKind.Wind:
                    WindLines(dc, Air);
                    break;
                case WeatherKind.Fog:
                    Cloud(dc, 4, 4, 0.9, CloudFill);
                    for (int i = 0; i < 3; i++)
                        dc.DrawLine(Round(Mist, 3), new Point(8 + i * 3, 33 + i * 6), new Point(40 - i * 3, 33 + i * 6));
                    break;
                case WeatherKind.Dust:
                    Sun(dc, 24, 20, 9, DustFill, Grit, 0);
                    for (int i = 0; i < 3; i++)
                        dc.DrawLine(Round(Grit, 2.4), new Point(7 + i * 4, 34 + i * 5), new Point(41 - i * 2, 34 + i * 5));
                    break;
                default:
                    dc.DrawEllipse(null, UnknownEdge, new Point(24, 24), 15, 15);
                    dc.DrawLine(Round(Solid("#FF6F82A6"), 2.6), new Point(18, 24), new Point(30, 24));
                    break;
            }
            dc.Pop();
            dc.Pop();
        }

        private static void Sun(DrawingContext dc, double cx, double cy, double r, Brush fill, Brush ray, int rays)
        {
            var pen = Round(ray, 2.4);
            for (int i = 0; i < rays; i++)
            {
                double a = i * Math.PI * 2 / rays;
                dc.DrawLine(pen, new Point(cx + Math.Cos(a) * (r + 3.5), cy + Math.Sin(a) * (r + 3.5)),
                                 new Point(cx + Math.Cos(a) * (r + 7.5), cy + Math.Sin(a) * (r + 7.5)));
            }
            dc.DrawEllipse(fill, null, new Point(cx, cy), r, r);
        }

        /// <summary>Nuage arrondi (union de disques et d'une base), dans une boite d'environ 40 x 22 a partir de (x, y).</summary>
        private static void Cloud(DrawingContext dc, double x, double y, double s, Brush fill)
        {
            Geometry g = new EllipseGeometry(new Point(x + 13 * s, y + 13 * s), 8 * s, 8 * s);
            g = Geometry.Combine(g, new EllipseGeometry(new Point(x + 23 * s, y + 9 * s), 10 * s, 10 * s), GeometryCombineMode.Union, null);
            g = Geometry.Combine(g, new EllipseGeometry(new Point(x + 32 * s, y + 14 * s), 7 * s, 7 * s), GeometryCombineMode.Union, null);
            g = Geometry.Combine(g, new RectangleGeometry(new Rect(x + 6 * s, y + 12 * s, 32 * s, 10 * s), 5 * s, 5 * s), GeometryCombineMode.Union, null);
            dc.DrawGeometry(fill, CloudEdge, g);
        }

        private static void Drops(DrawingContext dc, double[] xs, double y, double len)
        {
            var pen = Round(RainBrush, 2.6);
            for (int i = 0; i < xs.Length; i++)
            {
                double dy = (i % 2) * 3;
                dc.DrawLine(pen, new Point(xs[i] + 2, y + dy), new Point(xs[i] - 1, y + dy + len));
            }
        }

        private static void WindLines(DrawingContext dc, Brush b)
        {
            var pen = Round(b, 3);
            dc.DrawGeometry(null, pen, Geometry.Parse("M 6,17 H 30 C 36,17 37,9 32,8 C 28,7.5 27,11 28,12.5"));
            dc.DrawGeometry(null, pen, Geometry.Parse("M 6,25 H 38 C 44,25 44,33 39,33.5 C 35.5,34 34.5,31 35,30"));
            dc.DrawGeometry(null, pen, Geometry.Parse("M 10,33 H 24"));
        }

        private static Pen Round(Brush b, double w)
        {
            var p = new Pen(b, w) { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round, LineJoin = PenLineJoin.Round };
            p.Freeze();
            return p;
        }

        private static Pen Edge(string c, double w)
        {
            var p = new Pen(Solid(c), w);
            p.Freeze();
            return p;
        }

        private static Pen Dashed(string c)
        {
            var p = new Pen(Solid(c), 2) { DashStyle = new DashStyle(new[] { 2.0, 2.0 }, 0), DashCap = PenLineCap.Round };
            p.Freeze();
            return p;
        }

        private static Color C(string s) => (Color)ColorConverter.ConvertFromString(s);

        private static Brush Solid(string c)
        {
            var b = new SolidColorBrush(C(c));
            b.Freeze();
            return b;
        }

        private static Brush Linear(string top, string bottom)
        {
            var b = new LinearGradientBrush(C(top), C(bottom), 90);
            b.Freeze();
            return b;
        }

        private static Brush Radial(string a, string b, string c)
        {
            var g = new RadialGradientBrush { GradientOrigin = new Point(0.35, 0.3) };
            g.GradientStops.Add(new GradientStop(C(a), 0));
            g.GradientStops.Add(new GradientStop(C(b), 0.6));
            g.GradientStops.Add(new GradientStop(C(c), 1));
            g.Freeze();
            return g;
        }
    }
}

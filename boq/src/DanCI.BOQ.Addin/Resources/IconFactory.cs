using System;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace DanCI.BOQ.Addin.Resources
{
    /// <summary>
    /// Icones du ruban dessinees en code (pas de fichier image a embarquer ni a perdre).
    /// Motif : une feuille de bordereau, en-tete colore et lignes de quantites.
    /// </summary>
    internal static class IconFactory
    {
        private static readonly Color DanciBlue = Color.FromRgb(0x1F, 0x4E, 0x79);
        private static readonly Color DanciOrange = Color.FromRgb(0xE0, 0x7B, 0x00);

        /// <summary>Bordereau et loupe : controle du metre.</summary>
        public static BitmapSource CreateDiagnosticIcon(int size)
        {
            double s = size;
            var visual = new DrawingVisual();
            using (DrawingContext dc = visual.RenderOpen())
            {
                var blue = new SolidColorBrush(DanciBlue);
                var sheet = new Rect(s * 0.08, s * 0.06, s * 0.6, s * 0.8);
                dc.DrawRectangle(Brushes.White, new Pen(blue, s / 16.0), sheet);
                var line = new Pen(blue, s / 24.0);
                for (int i = 0; i < 4; i++)
                {
                    double y = s * (0.22 + i * 0.13);
                    dc.DrawLine(line, new Point(s * 0.16, y), new Point(s * 0.58, y));
                }
                var lens = new Pen(new SolidColorBrush(DanciOrange), s / 10.0);
                dc.DrawEllipse(Brushes.White, lens, new Point(s * 0.62, s * 0.62), s * 0.17, s * 0.17);
                dc.DrawLine(lens, new Point(s * 0.75, s * 0.75), new Point(s * 0.94, s * 0.94));
            }
            var bitmap = new RenderTargetBitmap(size, size, 96, 96, PixelFormats.Pbgra32);
            bitmap.Render(visual);
            bitmap.Freeze();
            return bitmap;
        }

        /// <summary>
        /// 0.171.0 : icone d'un onglet de la fenetre : la meme forme que dans le menu de la fenetre (UiIcons, grille 24 x 24).
        /// 0.216.0 : style futuriste, comme la fenetre DanCI : tuile bleu nuit aux coins coupes (meme coupe que les
        /// cadres du tableau de bord), lueur de la couleur de l'onglet en haut a gauche, bord lumineux de la couleur
        /// de l'onglet vers le violet, pictogramme clair degrade vers la couleur de l'onglet avec un halo, et en 32 px
        /// deux equerres de visee. La tuile est sombre et son bord vif : lisible sur le ruban clair comme sombre.
        /// </summary>
        public static BitmapSource CreateTabIcon(string pathData, string color, int size)
        {
            double s = size;
            bool big = s >= 32;
            var visual = new DrawingVisual();
            using (DrawingContext dc = visual.RenderOpen())
            {
                var accent = (Color)ColorConverter.ConvertFromString(color);
                var violet = Color.FromRgb(0x8B, 0x6C, 0xFF);
                double pad = big ? 1 : 0.5, cut = s * (big ? 0.22 : 0.2);
                double l = pad, t = pad, r = s - pad, b = s - pad;
                // Tuile aux coins coupes (haut gauche et bas droit).
                var tile = new StreamGeometry();
                using (StreamGeometryContext g = tile.Open())
                {
                    g.BeginFigure(new Point(l + cut, t), true, true);
                    g.LineTo(new Point(r, t), true, false);
                    g.LineTo(new Point(r, b - cut), true, false);
                    g.LineTo(new Point(r - cut, b), true, false);
                    g.LineTo(new Point(l, b), true, false);
                    g.LineTo(new Point(l, t + cut), true, false);
                }
                tile.Freeze();
                var night = new LinearGradientBrush(Color.FromRgb(0x16, 0x2C, 0x55), Color.FromRgb(0x06, 0x0D, 0x20), new Point(0, 0), new Point(1, 1));
                dc.DrawGeometry(night, null, tile);
                // Lueur de la couleur de l'onglet, en haut a gauche.
                var glow = new RadialGradientBrush(Color.FromArgb(0x70, accent.R, accent.G, accent.B), Color.FromArgb(0, accent.R, accent.G, accent.B))
                { Center = new Point(0.25, 0.2), GradientOrigin = new Point(0.25, 0.2), RadiusX = 0.75, RadiusY = 0.75 };
                dc.PushClip(tile);
                dc.DrawRectangle(glow, null, new Rect(0, 0, s, s));
                // Reflet fin en diagonale (verre).
                var sheen = new LinearGradientBrush(Color.FromArgb(0x26, 0xFF, 0xFF, 0xFF), Color.FromArgb(0, 0xFF, 0xFF, 0xFF), new Point(0, 0), new Point(0.6, 0.6));
                dc.DrawRectangle(sheen, null, new Rect(0, 0, s, s * 0.5));
                dc.Pop();
                // Bord lumineux : couleur de l'onglet vers le violet.
                var edge = new LinearGradientBrush(accent, violet, new Point(0, 0), new Point(1, 1));
                dc.DrawGeometry(null, new Pen(edge, big ? 1.4 : 1), tile);

                // Pictogramme : halo, puis degrade clair vers la couleur de l'onglet.
                Geometry glyph = Geometry.Parse("F1 " + pathData).Clone();
                double inner = s * (big ? 0.6 : 0.7), k = inner / 24.0, off = (s - inner) / 2;
                var tg = new TransformGroup();
                tg.Children.Add(new ScaleTransform(k, k));
                tg.Children.Add(new TranslateTransform(off, off));
                glyph.Transform = tg;
                dc.DrawGeometry(null, new Pen(new SolidColorBrush(Color.FromArgb(big ? (byte)0x55 : (byte)0x40, accent.R, accent.G, accent.B)), s / (big ? 11.0 : 14.0))
                { LineJoin = PenLineJoin.Round }, glyph);
                var ink = new LinearGradientBrush(Color.FromRgb(0xF4, 0xFD, 0xFF), Mix(accent, Colors.White, 0.35), new Point(0, 0), new Point(0, 1));
                dc.DrawGeometry(ink, null, glyph);

                // Equerres de visee (32 px) : coin haut droit et coin bas gauche, les deux coins non coupes.
                if (big)
                {
                    var tick = new Pen(new SolidColorBrush(Color.FromArgb(0xE0, accent.R, accent.G, accent.B)), 1.3) { StartLineCap = PenLineCap.Square, EndLineCap = PenLineCap.Square };
                    double m = 3.5, L = 5;
                    dc.DrawLine(tick, new Point(r - m - L, t + m), new Point(r - m, t + m));
                    dc.DrawLine(tick, new Point(r - m, t + m), new Point(r - m, t + m + L));
                    dc.DrawLine(tick, new Point(l + m, b - m - L), new Point(l + m, b - m));
                    dc.DrawLine(tick, new Point(l + m, b - m), new Point(l + m + L, b - m));
                }
            }
            var bitmap = new RenderTargetBitmap(size, size, 96, 96, PixelFormats.Pbgra32);
            bitmap.Render(visual);
            bitmap.Freeze();
            return bitmap;
        }

        private static Color Mix(Color a, Color b, double t) => Color.FromRgb(
            (byte)(a.R + (b.R - a.R) * t), (byte)(a.G + (b.G - a.G) * t), (byte)(a.B + (b.B - a.B) * t));

        /// <summary>Cercle « i » : informations.</summary>
        public static BitmapSource CreateInfoIcon(int size)
        {
            double s = size;
            var visual = new DrawingVisual();
            using (DrawingContext dc = visual.RenderOpen())
            {
                dc.DrawEllipse(new SolidColorBrush(DanciBlue), null, new Point(s / 2, s / 2), s * 0.44, s * 0.44);
                var white = new Pen(Brushes.White, s / 8.0);
                dc.DrawEllipse(Brushes.White, null, new Point(s / 2, s * 0.28), s * 0.07, s * 0.07);
                dc.DrawLine(white, new Point(s / 2, s * 0.44), new Point(s / 2, s * 0.76));
            }
            var bitmap = new RenderTargetBitmap(size, size, 96, 96, PixelFormats.Pbgra32);
            bitmap.Render(visual);
            bitmap.Freeze();
            return bitmap;
        }

        public static BitmapSource CreateBoqIcon(int size)
        {
            double s = size;
            var visual = new DrawingVisual();
            using (DrawingContext dc = visual.RenderOpen())
            {
                var sheet = new Rect(s * 0.16, s * 0.06, s * 0.68, s * 0.88);
                dc.DrawRectangle(Brushes.White, new Pen(new SolidColorBrush(DanciBlue), s / 16.0), sheet);

                // En-tete du bordereau.
                dc.DrawRectangle(new SolidColorBrush(DanciBlue), null,
                    new Rect(sheet.X, sheet.Y, sheet.Width, s * 0.18));

                // Lignes de quantites et colonne des montants.
                var line = new Pen(new SolidColorBrush(DanciBlue), s / 24.0);
                for (int i = 0; i < 4; i++)
                {
                    double y = s * (0.38 + i * 0.13);
                    dc.DrawLine(line, new Point(s * 0.24, y), new Point(s * 0.56, y));
                }
                var amount = new Pen(new SolidColorBrush(DanciOrange), s / 16.0);
                for (int i = 0; i < 4; i++)
                {
                    double y = s * (0.38 + i * 0.13);
                    dc.DrawLine(amount, new Point(s * 0.62, y), new Point(s * 0.76, y));
                }
            }

            var bitmap = new RenderTargetBitmap(size, size, 96, 96, PixelFormats.Pbgra32);
            bitmap.Render(visual);
            bitmap.Freeze();
            return bitmap;
        }

        /// <summary>Jauge et barres lumineuses : tableau de bord.</summary>
        public static BitmapSource CreateDashboardIcon(int size)
        {
            double s = size;
            var visual = new DrawingVisual();
            using (DrawingContext dc = visual.RenderOpen())
            {
                var night = new SolidColorBrush(Color.FromRgb(0x07, 0x0D, 0x1A));
                dc.DrawRoundedRectangle(night, null, new Rect(0, 0, s, s), s * 0.14, s * 0.14);
                var cyan = new SolidColorBrush(Color.FromRgb(0x00, 0xE5, 0xFF));
                double[] heights = { 0.35, 0.6, 0.45, 0.75 };
                for (int i = 0; i < heights.Length; i++)
                {
                    double w = s * 0.14;
                    double x = s * (0.12 + i * 0.2);
                    dc.DrawRectangle(i == 3 ? new SolidColorBrush(DanciOrange) : cyan, null,
                        new Rect(x, s * (0.88 - heights[i]), w, s * heights[i]));
                }
            }
            var bitmap = new RenderTargetBitmap(size, size, 96, 96, PixelFormats.Pbgra32);
            bitmap.Render(visual);
            bitmap.Freeze();
            return bitmap;
        }

        /// <summary>Barres en perspective (isometrique) : diagramme 3D dans la vue.</summary>
        public static BitmapSource CreateChartIcon(int size)
        {
            double s = size;
            var visual = new DrawingVisual();
            using (DrawingContext dc = visual.RenderOpen())
            {
                Color[] colors = { Color.FromRgb(0x21, 0xE6, 0xA1), Color.FromRgb(0x00, 0xE5, 0xFF), DanciOrange };
                double[] heights = { 0.38, 0.62, 0.48 };
                double w = s * 0.2, d = s * 0.09;
                for (int i = 0; i < 3; i++)
                {
                    double x = s * (0.08 + i * 0.28), bottom = s * 0.92, top = bottom - s * heights[i];
                    var front = new SolidColorBrush(colors[i]);
                    var side = new SolidColorBrush(Color.FromRgb((byte)(colors[i].R * 0.6), (byte)(colors[i].G * 0.6), (byte)(colors[i].B * 0.6)));
                    var lid = new SolidColorBrush(Color.FromRgb((byte)Math.Min(255, colors[i].R + 60), (byte)Math.Min(255, colors[i].G + 60), (byte)Math.Min(255, colors[i].B + 60)));
                    dc.DrawRectangle(front, null, new Rect(x, top, w, bottom - top));
                    dc.DrawGeometry(side, null, Poly(new Point(x + w, top), new Point(x + w + d, top - d), new Point(x + w + d, bottom - d), new Point(x + w, bottom)));
                    dc.DrawGeometry(lid, null, Poly(new Point(x, top), new Point(x + d, top - d), new Point(x + w + d, top - d), new Point(x + w, top)));
                }
            }
            var bitmap = new RenderTargetBitmap(size, size, 96, 96, PixelFormats.Pbgra32);
            bitmap.Render(visual);
            bitmap.Freeze();
            return bitmap;
        }

        private static Geometry Poly(params Point[] p)
        {
            var g = new StreamGeometry();
            using (StreamGeometryContext c = g.Open())
            {
                c.BeginFigure(p[0], true, true);
                for (int i = 1; i < p.Length; i++) c.LineTo(p[i], false, false);
            }
            g.Freeze();
            return g;
        }

        /// <summary>Curseurs de reglage : parametres du projet.</summary>
        public static BitmapSource CreateSettingsIcon(int size)
        {
            double s = size;
            var visual = new DrawingVisual();
            using (DrawingContext dc = visual.RenderOpen())
            {
                var blue = new Pen(new SolidColorBrush(DanciBlue), s / 12.0);
                var knob = new SolidColorBrush(DanciOrange);
                double[] pos = { 0.3, 0.7, 0.45 };
                for (int i = 0; i < 3; i++)
                {
                    double y = s * (0.22 + i * 0.28);
                    dc.DrawLine(blue, new Point(s * 0.1, y), new Point(s * 0.9, y));
                    dc.DrawEllipse(knob, new Pen(Brushes.White, s / 24.0), new Point(s * pos[i], y), s * 0.11, s * 0.11);
                }
            }
            var bitmap = new RenderTargetBitmap(size, size, 96, 96, PixelFormats.Pbgra32);
            bitmap.Render(visual);
            bitmap.Freeze();
            return bitmap;
        }
    }
}

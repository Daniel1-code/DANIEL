using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.IO.Compression;
using System.Linq;
using DanCI.BOQ.Core.Reinforcement;

namespace DanCI.BOQ.Export.Excel
{
    /// <summary>
    /// Croquis de faconnage en image PNG (0.229.0), sans bibliotheque graphique : trait epais lisse (anti-crenelage),
    /// longueurs des parties droites en mm (petite police a points), encodage PNG maison (zlib de .NET).
    /// La forme vient de Revit ; le dessin est a l'echelle de la forme (proportions respectees).
    /// </summary>
    public static class BarShapeImage
    {
        private static readonly (byte R, byte G, byte B) Steel = (0x16, 0x32, 0x4F);
        private static readonly (byte R, byte G, byte B) Ink = (0xB4, 0x46, 0x0A);

        /// <summary>Image PNG du croquis (largeur × hauteur en pixels, deja agrandie pour l'ecran haute definition).</summary>
        public static byte[] Png(BarShape shape, int width = 440, int height = 132)
        {
            var px = new byte[width * height * 3];
            for (int i = 0; i < px.Length; i++) px[i] = 255;
            if (shape != null && !shape.IsEmpty)
            {
                double margin = height * 0.22, w = Math.Max(1, shape.MaxX - shape.MinX), h = shape.MaxY - shape.MinY;
                // Croquis schematique (comme une nomenclature d'aciers) : une barre longue a petits retours est agrandie
                // en hauteur pour que les retours se voient ; les longueurs ecrites restent les vraies.
                double fitY = h > 1 ? (height - 2 * margin) / h : double.MaxValue;
                double marginX = height * 0.4;   // place pour la cote des retours a gauche et a droite
                double sx = Math.Min((width - 2 * marginX) / w, fitY);
                double sy = h > 1 ? Math.Min(fitY, Math.Max(sx, 0.55 * fitY)) : 0;
                double ox = (width - w * sx) / 2, oy = (height + h * sy) / 2;   // y vers le haut
                (double X, double Y) P(double x, double y) => (ox + (x - shape.MinX) * sx, oy - (y - shape.MinY) * sy);
                double thick = Math.Max(2.5, height * 0.035);
                for (int i = 1; i < shape.Points.Count; i++)
                {
                    var a = P(shape.Points[i - 1].X, shape.Points[i - 1].Y);
                    var b = P(shape.Points[i].X, shape.Points[i].Y);
                    Line(px, width, height, a.X, a.Y, b.X, b.Y, thick, Steel);
                }
                // Longueurs, du cote exterieur de la forme.
                double cx = shape.Points.Average(p => p.X), cyy = shape.Points.Average(p => p.Y);
                var c = P(cx, cyy);
                int dot = Math.Max(2, height / 50);
                var placed = new List<(double X0, double Y0, double X1, double Y1)>();
                foreach (BarSegment s in shape.Segments.Where(s => s.Labelled))
                {
                    var a = P(s.X0, s.Y0);
                    var b = P(s.X1, s.Y1);
                    double mx = (a.X + b.X) / 2, my = (a.Y + b.Y) / 2;
                    double dx = b.X - a.X, dy = b.Y - a.Y, len = Math.Sqrt(dx * dx + dy * dy);
                    if (len < 1) continue;
                    double nx = -dy / len, ny = dx / len;
                    if ((mx - c.X) * nx + (my - c.Y) * ny < 0) { nx = -nx; ny = -ny; }
                    if (Math.Abs(nx) < 1e-6 && Math.Abs(ny) < 1e-6) ny = -1;
                    string text = Math.Round(s.LengthMm).ToString("0", CultureInfo.InvariantCulture);
                    int tw = TextWidth(text) * dot, th = 7 * dot;
                    double off = thick + th * 0.9;
                    double tx = mx + nx * off - tw / 2.0, ty = my + ny * off - th / 2.0;
                    tx = Math.Max(1, Math.Min(width - tw - 1, tx));
                    ty = Math.Max(1, Math.Min(height - th - 1, ty));
                    if (placed.Any(r => tx < r.X1 && tx + tw > r.X0 && ty < r.Y1 && ty + th > r.Y0)) continue;   // pas de chevauchement
                    placed.Add((tx - dot, ty - dot, tx + tw + dot, ty + th + dot));
                    Rect(px, width, height, (int)tx - dot, (int)ty - dot, tw + 2 * dot, th + 2 * dot, (255, 255, 255));
                    Text(px, width, height, text, (int)tx, (int)ty, dot, Ink);
                }
            }
            return Encode(px, width, height);
        }

        // ------------------------------------------------------------------ trait lisse
        private static void Line(byte[] px, int w, int h, double x0, double y0, double x1, double y1, double thick, (byte R, byte G, byte B) col)
        {
            double r = thick / 2;
            int minX = Math.Max(0, (int)Math.Floor(Math.Min(x0, x1) - r - 1)), maxX = Math.Min(w - 1, (int)Math.Ceiling(Math.Max(x0, x1) + r + 1));
            int minY = Math.Max(0, (int)Math.Floor(Math.Min(y0, y1) - r - 1)), maxY = Math.Min(h - 1, (int)Math.Ceiling(Math.Max(y0, y1) + r + 1));
            double dx = x1 - x0, dy = y1 - y0, l2 = dx * dx + dy * dy;
            for (int y = minY; y <= maxY; y++)
                for (int x = minX; x <= maxX; x++)
                {
                    double px0 = x + 0.5, py0 = y + 0.5;
                    double t = l2 > 0 ? Math.Max(0, Math.Min(1, ((px0 - x0) * dx + (py0 - y0) * dy) / l2)) : 0;
                    double ex = x0 + t * dx - px0, ey = y0 + t * dy - py0;
                    double d = Math.Sqrt(ex * ex + ey * ey);
                    double cov = Math.Max(0, Math.Min(1, r + 0.5 - d));
                    if (cov > 0) Blend(px, w, x, y, col, cov);
                }
        }

        private static void Blend(byte[] px, int w, int x, int y, (byte R, byte G, byte B) c, double a)
        {
            int i = (y * w + x) * 3;
            px[i] = (byte)Math.Round(px[i] * (1 - a) + c.R * a);
            px[i + 1] = (byte)Math.Round(px[i + 1] * (1 - a) + c.G * a);
            px[i + 2] = (byte)Math.Round(px[i + 2] * (1 - a) + c.B * a);
        }

        private static void Rect(byte[] px, int w, int h, int x0, int y0, int rw, int rh, (byte R, byte G, byte B) c)
        {
            for (int y = Math.Max(0, y0); y < Math.Min(h, y0 + rh); y++)
                for (int x = Math.Max(0, x0); x < Math.Min(w, x0 + rw); x++) Blend(px, w, x, y, c, 1);
        }

        // ------------------------------------------------------------------ chiffres 5 × 7
        private static readonly Dictionary<char, string[]> Glyphs = new Dictionary<char, string[]>
        {
            ['0'] = new[] { ".###.", "#...#", "#..##", "#.#.#", "##..#", "#...#", ".###." },
            ['1'] = new[] { "..#..", ".##..", "..#..", "..#..", "..#..", "..#..", ".###." },
            ['2'] = new[] { ".###.", "#...#", "....#", "...#.", "..#..", ".#...", "#####" },
            ['3'] = new[] { "####.", "....#", "....#", ".###.", "....#", "....#", "####." },
            ['4'] = new[] { "...#.", "..##.", ".#.#.", "#..#.", "#####", "...#.", "...#." },
            ['5'] = new[] { "#####", "#....", "####.", "....#", "....#", "#...#", ".###." },
            ['6'] = new[] { "..##.", ".#...", "#....", "####.", "#...#", "#...#", ".###." },
            ['7'] = new[] { "#####", "....#", "...#.", "..#..", ".#...", ".#...", ".#..." },
            ['8'] = new[] { ".###.", "#...#", "#...#", ".###.", "#...#", "#...#", ".###." },
            ['9'] = new[] { ".###.", "#...#", "#...#", ".####", "....#", "...#.", ".##.." }
        };

        private static int TextWidth(string s) => Math.Max(0, s.Length * 6 - 1);

        private static void Text(byte[] px, int w, int h, string s, int x, int y, int dot, (byte R, byte G, byte B) c)
        {
            foreach (char ch in s)
            {
                if (Glyphs.TryGetValue(ch, out string[] g))
                    for (int gy = 0; gy < 7; gy++)
                        for (int gx = 0; gx < 5; gx++)
                            if (g[gy][gx] == '#') Rect(px, w, h, x + gx * dot, y + gy * dot, dot, dot, c);
                x += 6 * dot;
            }
        }

        // ------------------------------------------------------------------ PNG
        private static byte[] Encode(byte[] rgb, int w, int h)
        {
            var raw = new byte[(w * 3 + 1) * h];
            for (int y = 0; y < h; y++)
            {
                raw[y * (w * 3 + 1)] = 0;
                Buffer.BlockCopy(rgb, y * w * 3, raw, y * (w * 3 + 1) + 1, w * 3);
            }
            byte[] z;
            using (var ms = new MemoryStream())
            {
                ms.WriteByte(0x78);
                ms.WriteByte(0x9C);
                using (var d = new DeflateStream(ms, CompressionLevel.Optimal, true)) d.Write(raw, 0, raw.Length);
                uint adler = Adler32(raw);
                ms.WriteByte((byte)(adler >> 24));
                ms.WriteByte((byte)(adler >> 16));
                ms.WriteByte((byte)(adler >> 8));
                ms.WriteByte((byte)adler);
                z = ms.ToArray();
            }
            using (var png = new MemoryStream())
            {
                png.Write(new byte[] { 137, 80, 78, 71, 13, 10, 26, 10 }, 0, 8);
                var ihdr = new byte[13];
                Be(ihdr, 0, (uint)w);
                Be(ihdr, 4, (uint)h);
                ihdr[8] = 8;   // 8 bits
                ihdr[9] = 2;   // RVB
                Chunk(png, "IHDR", ihdr);
                Chunk(png, "IDAT", z);
                Chunk(png, "IEND", new byte[0]);
                return png.ToArray();
            }
        }

        private static void Chunk(Stream s, string type, byte[] data)
        {
            var len = new byte[4];
            Be(len, 0, (uint)data.Length);
            s.Write(len, 0, 4);
            byte[] t = System.Text.Encoding.ASCII.GetBytes(type);
            s.Write(t, 0, 4);
            s.Write(data, 0, data.Length);
            uint crc = Crc(t, data);
            var c = new byte[4];
            Be(c, 0, crc);
            s.Write(c, 0, 4);
        }

        private static readonly uint[] CrcTable = Enumerable.Range(0, 256).Select(n =>
        {
            uint c = (uint)n;
            for (int k = 0; k < 8; k++) c = (c & 1) != 0 ? 0xEDB88320u ^ (c >> 1) : c >> 1;
            return c;
        }).ToArray();

        /// <summary>CRC-32 du type et des donnees du bloc (norme PNG).</summary>
        private static uint Crc(byte[] type, byte[] data)
        {
            uint c = 0xFFFFFFFF;
            foreach (byte b in type) c = CrcTable[(c ^ b) & 0xFF] ^ (c >> 8);
            foreach (byte b in data) c = CrcTable[(c ^ b) & 0xFF] ^ (c >> 8);
            return c ^ 0xFFFFFFFF;
        }

        private static uint Adler32(byte[] data)
        {
            uint a = 1, b = 0;
            foreach (byte x in data)
            {
                a = (a + x) % 65521;
                b = (b + a) % 65521;
            }
            return (b << 16) | a;
        }

        private static void Be(byte[] buf, int at, uint v)
        {
            buf[at] = (byte)(v >> 24);
            buf[at + 1] = (byte)(v >> 16);
            buf[at + 2] = (byte)(v >> 8);
            buf[at + 3] = (byte)v;
        }
    }
}

using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;

namespace DanCI.BOQ.Core.Reinforcement
{
    /// <summary>Partie droite d'une barre faconnee : extremites (mm, plan de la barre) et longueur.</summary>
    public sealed class BarSegment
    {
        public double X0 { get; set; }
        public double Y0 { get; set; }
        public double X1 { get; set; }
        public double Y1 { get; set; }
        public double LengthMm => Math.Sqrt((X1 - X0) * (X1 - X0) + (Y1 - Y0) * (Y1 - Y0));
        /// <summary>Vrai si la longueur est affichee sur le croquis (partie droite assez longue).</summary>
        public bool Labelled { get; set; }
    }

    /// <summary>
    /// Croquis de faconnage (0.229.0) : la vraie forme de la barre lue dans Revit (ligne moyenne, plis a angle vif,
    /// crochets compris), dans son plan, en mm. Sert au dessin dans la fenetre et dans Excel. Rien n'est invente :
    /// sans trace lue, pas de croquis.
    /// </summary>
    public sealed class BarShape
    {
        public List<(double X, double Y)> Points { get; } = new List<(double, double)>();
        public List<BarSegment> Segments { get; } = new List<BarSegment>();
        /// <summary>Forme hors d'un plan (spirale, barre gauche) : croquis projete.</summary>
        public bool Projected { get; set; }
        public double MinX => Points.Count == 0 ? 0 : Points.Min(p => p.X);
        public double MaxX => Points.Count == 0 ? 0 : Points.Max(p => p.X);
        public double MinY => Points.Count == 0 ? 0 : Points.Min(p => p.Y);
        public double MaxY => Points.Count == 0 ? 0 : Points.Max(p => p.Y);
        public double DevelopedMm => Segments.Sum(s => s.LengthMm);
        public bool IsEmpty => Points.Count < 2;

        /// <summary>Clef identique pour deux formes semblables (meme dessin) : sert a ne dessiner qu'une image par forme.</summary>
        public string Key => string.Join(" ", Points.Select(p => p.X.ToString("0", CultureInfo.InvariantCulture) + "," + p.Y.ToString("0", CultureInfo.InvariantCulture)));

        /// <summary>Lit « x,y x,y ... » (mm). Null si illisible ou moins de deux points.</summary>
        public static BarShape Parse(string trace, bool projected = false)
        {
            if (string.IsNullOrWhiteSpace(trace)) return null;
            var shape = new BarShape { Projected = projected };
            foreach (string part in trace.Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries))
            {
                string[] xy = part.Split(',');
                if (xy.Length != 2 || !double.TryParse(xy[0], NumberStyles.Float, CultureInfo.InvariantCulture, out double x) ||
                    !double.TryParse(xy[1], NumberStyles.Float, CultureInfo.InvariantCulture, out double y)) return null;
                if (double.IsNaN(x) || double.IsNaN(y) || double.IsInfinity(x) || double.IsInfinity(y)) return null;
                shape.Points.Add((x, y));
            }
            if (shape.Points.Count < 2) return null;
            shape.Orient();
            shape.BuildSegments();
            return shape;
        }

        /// <summary>
        /// Mise en page lisible : la plus grande dimension a l'horizontale, la forme « posee » (plus de matiere en bas),
        /// origine en (0,0). Une simple rotation / symetrie : les longueurs ne changent pas.
        /// </summary>
        private void Orient()
        {
            double w = MaxX - MinX, h = MaxY - MinY;
            if (h > w * 1.2)
                for (int i = 0; i < Points.Count; i++) Points[i] = (Points[i].Y, -Points[i].X);
            double cy = (MinY + MaxY) / 2, mean = Points.Average(p => p.Y);
            if (mean > cy + 1e-6)
                for (int i = 0; i < Points.Count; i++) Points[i] = (Points[i].X, -Points[i].Y);
            double mx = MinX, my = MinY;
            for (int i = 0; i < Points.Count; i++) Points[i] = (Points[i].X - mx, Points[i].Y - my);
        }

        private void BuildSegments()
        {
            // Points alignes fusionnes : une partie droite = un segment.
            var merged = new List<(double X, double Y)> { Points[0] };
            for (int i = 1; i < Points.Count; i++)
            {
                if (merged.Count >= 2)
                {
                    var a = merged[merged.Count - 2];
                    var b = merged[merged.Count - 1];
                    var c = Points[i];
                    double cross = (b.X - a.X) * (c.Y - b.Y) - (b.Y - a.Y) * (c.X - b.X);
                    double lab = Math.Sqrt((b.X - a.X) * (b.X - a.X) + (b.Y - a.Y) * (b.Y - a.Y));
                    double lbc = Math.Sqrt((c.X - b.X) * (c.X - b.X) + (c.Y - b.Y) * (c.Y - b.Y));
                    double dot = (b.X - a.X) * (c.X - b.X) + (b.Y - a.Y) * (c.Y - b.Y);
                    if (lab > 0 && lbc > 0 && Math.Abs(cross) / (lab * lbc) < 0.01 && dot > 0)
                    {
                        merged[merged.Count - 1] = c;
                        continue;
                    }
                }
                merged.Add(Points[i]);
            }
            double total = 0;
            for (int i = 1; i < merged.Count; i++)
            {
                var s = new BarSegment { X0 = merged[i - 1].X, Y0 = merged[i - 1].Y, X1 = merged[i].X, Y1 = merged[i].Y };
                total += s.LengthMm;
                Segments.Add(s);
            }
            // Longueur affichee : parties d'au moins 30 mm et 1 % du developpe (pas les petits morceaux d'un arc), 12 au plus.
            foreach (BarSegment s in Segments.Where(s => s.LengthMm >= 30 && s.LengthMm >= total * 0.01).OrderByDescending(s => s.LengthMm).Take(12))
                s.Labelled = true;
        }
    }
}

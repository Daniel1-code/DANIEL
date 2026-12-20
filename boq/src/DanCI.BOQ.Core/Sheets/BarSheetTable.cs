using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using DanCI.BOQ.Core.Reinforcement;

namespace DanCI.BOQ.Core.Sheets
{
    /// <summary>
    /// 0.249.0 : nomenclature d'aciers faconnes dessinee sur des feuilles, comme dans le classeur Ferraillage :
    /// une ligne par element porteur, puis ses barres (repere, forme, croquis de faconnage, diametre, nombre, longueurs,
    /// masse, cotes), le total et le recapitulatif par diametre. Croquis non a l'echelle. Aucune valeur n'est inventee :
    /// tout vient de la nomenclature calculee (BarSchedule). Les pages se remplissent dans la zone a gauche du cartouche.
    /// </summary>
    public static class BarSheetTable
    {
        private static readonly CultureInfo Fr = CultureInfo.GetCultureInfo("fr-FR");

        /// <summary>Colonnes du tableau (titre, poids de largeur).</summary>
        public static readonly (string Title, double Weight)[] Columns =
        {
            ("Repère", 0.9), ("Forme", 0.8), ("Croquis (non à l'échelle)", 2.4), ("Ø (mm)", 0.6), ("Nombre", 0.7),
            ("L. barre (m)", 0.95), ("L. totale (m)", 0.95), ("Masse (kg)", 0.95), ("Cotes (mm)", 2.3)
        };

        public sealed class Page
        {
            public List<DrawLine> Lines { get; } = new List<DrawLine>();
            public List<DrawText> Texts { get; } = new List<DrawText>();
            public List<DrawFill> Fills { get; } = new List<DrawFill>();
            public int BarRows { get; set; }
        }

        public static List<Page> Build(BarScheduleResult s, PaperFormat format, SheetPalette p, string projectTitle = null)
        {
            var pages = new List<Page>();
            if (s == null || format == null || p == null) return pages;
            List<BarHost> hosts = s.Hosts.Where(h => h.Bars.Any(b => !b.IsFabric)).ToList();
            if (hosts.Count == 0) return pages;

            PaperRect area = SheetPlanner.DrawingAreas(format).OrderByDescending(a => a.W * a.H).First();
            double k = Math.Max(0.9, Math.Min(1.35, area.W / 320.0));
            double size = 2.0 * k, small = 1.6 * k, headH = 7 * k, hostH = 5.5 * k, barH = 11 * k, totalH = 6 * k;
            double sumW = Columns.Sum(c => c.Weight);
            double[] colX = new double[Columns.Length + 1];
            colX[0] = area.X;
            for (int i = 0; i < Columns.Length; i++) colX[i + 1] = colX[i] + area.W * Columns[i].Weight / sumW;
            string dark = p.DarkBlocks ? p.Dark : p.Accent, onDark = p.DarkBlocks ? p.OnDark : "#FFFFFF";
            string tint = SheetDesign.Mix("#FFFFFF", p.Accent, 0.13);

            Page page = null;
            double y = 0;
            void Line(Page pg, double x1, double y1, double x2, double y2, string color, int w)
            {
                if (Math.Sqrt((x2 - x1) * (x2 - x1) + (y2 - y1) * (y2 - y1)) >= SheetDesign.MinEdgeMm)
                    pg.Lines.Add(new DrawLine { X1 = x1, Y1 = y1, X2 = x2, Y2 = y2, Color = color, Weight = w });
            }
            void Text(Page pg, double x, double top, string t, double sz, bool bold, string color)
            {
                if (!string.IsNullOrWhiteSpace(t)) pg.Texts.Add(new DrawText { X = x, YTop = top, Text = t, SizeMm = sz, Bold = bold, Color = color });
            }
            void Rect(Page pg, double x0, double y0, double x1, double y1, string color)
            {
                List<(double X, double Y)> pts = SheetDesign.CleanPolygon(new[] { (x0, y0), (x1, y0), (x1, y1), (x0, y1) });
                if (pts == null) return;
                var f = new DrawFill { Color = color };
                f.Points.AddRange(pts);
                pg.Fills.Add(f);
            }
            void Cell(Page pg, int col, double rowTop, double rowH, string t, bool bold, string color, bool right = false)
            {
                double w = colX[col + 1] - colX[col] - 2.2 * k;
                string v = SheetDesign.Fit(t, w, size);
                double x = right ? colX[col + 1] - 1.1 * k - Math.Min(w, v.Length * SheetDesign.CharWidth * size * 0.82) : colX[col] + 1.1 * k;
                Text(pg, x, rowTop - (rowH - size) / 2, v, size, bold, color);
            }
            void VLines(Page pg, double top, double bottom)
            {
                for (int i = 0; i <= Columns.Length; i++) Line(pg, colX[i], top, colX[i], bottom, p.Line, i == 0 || i == Columns.Length ? 2 : 1);
            }
            void NewPage()
            {
                page = new Page();
                pages.Add(page);
                double top = area.Top;
                Text(page, area.X, top, "Nomenclature d'aciers façonnés" + (string.IsNullOrWhiteSpace(projectTitle) ? string.Empty : " — " + projectTitle.Trim()), 4.2 * k, true, p.Text);
                Text(page, area.X, top - 4.2 * k * 1.6, "Barres modélisées dans Revit ; croquis de façonnage non à l'échelle, cotes en mm. Treillis soudés : voir le classeur Ferraillage.", small, false, p.Muted);
                Rect(page, area.X, top - 4.2 * k * 1.6 - small * 2.2 - 1.6 * k, area.X + 22 * k, top - 4.2 * k * 1.6 - small * 2.2 - 0.2 * k, p.Accent);
                y = top - 4.2 * k * 1.6 - small * 2.2 - 3 * k;
                Rect(page, area.X, y - headH, area.Right, y, dark);
                for (int i = 0; i < Columns.Length; i++) Cell(page, i, y, headH, Columns[i].Title, true, onDark);
                VLines(page, y, y - headH);
                y -= headH;
            }
            bool Room(double h) => y - h >= area.Y;

            foreach (BarHost h in hosts)
            {
                List<BarItem> bars = h.Bars.Where(b => !b.IsFabric).ToList();
                if (page == null || !Room(hostH + barH)) NewPage();
                // Ligne de l'element porteur.
                Rect(page, area.X, y - hostH, area.Right, y, tint);
                string title = string.Join(" — ", new[] { h.Level, h.Category, string.IsNullOrEmpty(h.Label) ? "(élément " + h.Key + ")" : h.Label }.Where(x => !string.IsNullOrWhiteSpace(x)));
                string ratio = h.RatioKgM3.HasValue ? "   béton " + h.ConcreteM3.Value.ToString("0.000", Fr) + " m³ · " + h.RatioKgM3.Value.ToString("0", Fr) + " kg/m³" : string.Empty;
                Text(page, colX[0] + 1.1 * k, y - (hostH - size) / 2, SheetDesign.Fit(title + ratio, colX[7] - colX[0] - 2 * k, size), size, true, p.Text);
                Cell(page, 7, y, hostH, bars.Sum(b => b.MassKg).ToString("0.0", Fr), true, p.Text, true);
                Line(page, area.X, y - hostH, area.Right, y - hostH, p.Line, 1);
                Line(page, area.X, y, area.X, y - hostH, p.Line, 2); Line(page, area.Right, y, area.Right, y - hostH, p.Line, 2);
                y -= hostH;
                foreach (BarItem b in bars)
                {
                    if (!Room(barH)) { NewPage(); }
                    double top = y, bottom = y - barH;
                    Cell(page, 0, top, barH, string.IsNullOrEmpty(b.Mark) ? "—" : b.Mark, true, p.Text);
                    Cell(page, 1, top, barH, b.Shape, false, p.Text);
                    Sketch(page, b.Sketch, colX[2] + 1.5 * k, bottom + 1.5 * k, colX[3] - colX[2] - 3 * k, barH - 3 * k, p.Accent);
                    if (b.Sketch == null || b.Sketch.IsEmpty) Cell(page, 2, top, barH, "forme non lue", false, p.Muted);
                    Cell(page, 3, top, barH, b.DiameterMm > 0 ? b.DiameterMm.ToString(Fr) : "—", true, p.Text, true);
                    Cell(page, 4, top, barH, b.Count.ToString(Fr), false, p.Text, true);
                    Cell(page, 5, top, barH, b.BarLengthM > 0 ? b.BarLengthM.ToString("0.000", Fr) + (b.VariableLength ? " ~" : string.Empty) : "—", false, p.Text, true);
                    Cell(page, 6, top, barH, b.TotalLengthM > 0 ? b.TotalLengthM.ToString("0.00", Fr) : "—", false, p.Text, true);
                    Cell(page, 7, top, barH, b.MassKg.ToString("0.0", Fr), true, p.Text, true);
                    Cell(page, 8, top, barH, string.IsNullOrWhiteSpace(b.Hooks) ? b.Dimensions : b.Dimensions + " · " + b.Hooks, false, p.Text);
                    Line(page, area.X, bottom, area.Right, bottom, p.Line, 1);
                    VLines(page, top, bottom);
                    page.BarRows++;
                    y = bottom;
                }
            }

            // Total des barres.
            if (!Room(totalH)) NewPage();
            Rect(page, area.X, y - totalH, area.Right, y, SheetDesign.Mix("#FFFFFF", p.Accent, 0.28));
            Cell(page, 0, y, totalH, "Total barres", true, p.Text);
            Cell(page, 4, y, totalH, s.BarCount.ToString(Fr), true, p.Text, true);
            Cell(page, 6, y, totalH, s.Items.Where(i => !i.IsFabric).Sum(i => i.TotalLengthM).ToString("0.00", Fr), true, p.Text, true);
            Cell(page, 7, y, totalH, s.BarMassKg.ToString("0.0", Fr), true, p.Text, true);
            Line(page, area.X, y - totalH, area.Right, y - totalH, p.Line, 3);
            VLines(page, y, y - totalH);
            y -= totalH;

            // Recapitulatif par diametre.
            if (s.ByDiameter.Count > 0)
            {
                string[] head = { "Ø", "kg/m", "Barres", "Longueur (m)", "Masse (kg)", "Barres de " + s.StockLengthM.ToString("0.#", Fr) + " m à commander" };
                double[] w = { 0.7, 0.8, 0.8, 1.1, 1.1, 2.0 };
                double tableW = Math.Min(area.W, 150 * k), tw = w.Sum();
                var cx = new double[w.Length + 1];
                cx[0] = area.X;
                for (int i = 0; i < w.Length; i++) cx[i + 1] = cx[i] + tableW * w[i] / tw;
                double need = 9 * k + headH + (s.ByDiameter.Count + 1) * totalH;
                if (!Room(need + 4 * k)) NewPage();
                y -= 5 * k;
                Text(page, area.X, y, "Récapitulatif par diamètre", 2.8 * k, true, p.Text);
                y -= 2.8 * k * 1.8;
                void RCell(int c, double top, double h, string t, bool bold, string color)
                {
                    string v = SheetDesign.Fit(t, cx[c + 1] - cx[c] - 2.2 * k, size);
                    Text(page, cx[c] + 1.1 * k, top - (h - size) / 2, v, size, bold, color);
                }
                void RLines(double top, double bottom)
                {
                    for (int i = 0; i <= w.Length; i++) Line(page, cx[i], top, cx[i], bottom, p.Line, i == 0 || i == w.Length ? 2 : 1);
                    Line(page, cx[0], bottom, cx[w.Length], bottom, p.Line, 1);
                }
                Rect(page, cx[0], y - headH, cx[w.Length], y, dark);
                for (int i = 0; i < head.Length; i++) RCell(i, y, headH, head[i], true, onDark);
                RLines(y, y - headH);
                y -= headH;
                foreach (DiameterTotal d in s.ByDiameter)
                {
                    RCell(0, y, totalH, "HA" + d.DiameterMm.ToString(Fr), true, p.Text);
                    RCell(1, y, totalH, d.KgPerM.ToString("0.000", Fr), false, p.Text);
                    RCell(2, y, totalH, d.Bars.ToString(Fr), false, p.Text);
                    RCell(3, y, totalH, d.TotalLengthM.ToString("0.00", Fr), false, p.Text);
                    RCell(4, y, totalH, d.MassKg.ToString("0.0", Fr), true, p.Text);
                    RCell(5, y, totalH, d.StockBars.ToString(Fr), false, p.Text);
                    RLines(y, y - totalH);
                    y -= totalH;
                }
                Rect(page, cx[0], y - totalH, cx[w.Length], y, SheetDesign.Mix("#FFFFFF", p.Accent, 0.28));
                RCell(0, y, totalH, "Total", true, p.Text);
                RCell(2, y, totalH, s.ByDiameter.Sum(d => d.Bars).ToString(Fr), true, p.Text);
                RCell(3, y, totalH, s.ByDiameter.Sum(d => d.TotalLengthM).ToString("0.00", Fr), true, p.Text);
                RCell(4, y, totalH, s.ByDiameter.Sum(d => d.MassKg).ToString("0.0", Fr), true, p.Text);
                RCell(5, y, totalH, s.ByDiameter.Sum(d => d.StockBars).ToString(Fr), true, p.Text);
                RLines(y, y - totalH);
                y -= totalH;
            }
            return pages;
        }

        /// <summary>Croquis de faconnage ajuste dans la case (proportions gardees, centre).</summary>
        private static void Sketch(Page pg, BarShape shape, double x, double y, double w, double h, string color)
        {
            if (shape == null || shape.IsEmpty || shape.Segments.Count == 0 || w <= 0 || h <= 0) return;
            double sw = shape.MaxX - shape.MinX, sh = shape.MaxY - shape.MinY;
            double scale = Math.Min(sw > 1e-6 ? w / sw : double.MaxValue, sh > 1e-6 ? h / sh : double.MaxValue);
            if (double.IsInfinity(scale) || scale == double.MaxValue) return;
            double ox = x + (w - sw * scale) / 2 - shape.MinX * scale, oy = y + (h - sh * scale) / 2 - shape.MinY * scale;
            foreach (BarSegment s in shape.Segments)
                if (s.LengthMm * scale >= SheetDesign.MinEdgeMm)          // petits crochets trop courts pour Revit : omis
                    pg.Lines.Add(new DrawLine { X1 = ox + s.X0 * scale, Y1 = oy + s.Y0 * scale, X2 = ox + s.X1 * scale, Y2 = oy + s.Y1 * scale, Color = color, Weight = 4 });
        }
    }
}

using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using DanCI.BOQ.Core.Dashboard;

namespace DanCI.BOQ.Core.Carbon
{
    /// <summary>Rectangle plein de la legende (millimetres papier, Y vers le bas).</summary>
    public sealed class LegendBox
    {
        public double X { get; set; }
        public double Y { get; set; }
        public double Width { get; set; }
        public double Height { get; set; }
        /// <summary>#RRGGBB.</summary>
        public string Color { get; set; }
    }

    /// <summary>Texte de la legende (coin haut gauche, millimetres papier, Y vers le bas).</summary>
    public sealed class LegendText
    {
        public double X { get; set; }
        public double Y { get; set; }
        public string Text { get; set; }
        /// <summary>Titre (gros, gras), En-tete (gras) ou texte courant.</summary>
        public LegendTextStyle Style { get; set; }
    }

    public enum LegendTextStyle { Body, Heading, Title, Note }

    public sealed class CarbonLegendDrawing
    {
        public List<LegendBox> Boxes { get; } = new List<LegendBox>();
        public List<LegendText> Texts { get; } = new List<LegendText>();
        public double Width { get; set; }
        public double Height { get; set; }
    }

    /// <summary>
    /// 0.240.0 : legende du bilan carbone dessinee dans Revit, dans le style de la legende de couleurs des pieces :
    /// un titre, puis une pastille de couleur et son libelle par classe (memes couleurs et memes classes que la vue 3D
    /// « DanCI — Bilan carbone »), puis deux diagrammes en barres (par lot, par niveau).
    /// Seulement de la mise en page : toutes les valeurs viennent du bilan calcule, rien n'est invente.
    /// </summary>
    public static class CarbonLegend
    {
        public const double SwatchWidth = 12, SwatchHeight = 5, Row = 7, BarMax = 70, LabelWidth = 62;
        public const int MaxBars = 8;
        public const string OtherLabel = "Autres";
        public const string BarColor = "#2F7FC1";

        private static readonly CultureInfo Fr = CultureInfo.GetCultureInfo("fr-FR");

        public static CarbonLegendDrawing Build(CarbonResult carbon, ColoringResult coloring, string projectTitle)
        {
            if (carbon == null) throw new ArgumentNullException(nameof(carbon));
            if (coloring == null) throw new ArgumentNullException(nameof(coloring));
            var d = new CarbonLegendDrawing();
            double y = 0;
            d.Texts.Add(new LegendText { X = 0, Y = y, Text = "Bilan carbone", Style = LegendTextStyle.Title });
            y += 9;
            // Valeur par defaut de Revit (« Nom du projet ») : rien a afficher.
            if (!string.IsNullOrWhiteSpace(projectTitle) && !IsRevitPlaceholder(projectTitle))
            {
                d.Texts.Add(new LegendText { X = 0, Y = y, Text = projectTitle.Trim(), Style = LegendTextStyle.Body });
                y += 5;
            }
            string total = "Total : " + Tonnes(carbon.TotalKg) + " CO2e" +
                           (carbon.KgPerM2.HasValue ? " — " + carbon.KgPerM2.Value.ToString("#,##0.0", Fr) + " kg CO2e/m²" : string.Empty);
            d.Texts.Add(new LegendText { X = 0, Y = y, Text = total, Style = LegendTextStyle.Body });
            y += 9;

            // Echelle : meme ordre et memes couleurs que la vue 3D.
            d.Texts.Add(new LegendText { X = 0, Y = y, Text = "Échelle — kg CO2e par élément", Style = LegendTextStyle.Heading });
            y += 6;
            foreach (var (label, color, count) in coloring.Legend)
            {
                d.Boxes.Add(new LegendBox { X = 0, Y = y, Width = SwatchWidth, Height = SwatchHeight, Color = color });
                d.Texts.Add(new LegendText { X = SwatchWidth + 4, Y = y, Text = label, Style = LegendTextStyle.Body });
                d.Texts.Add(new LegendText { X = SwatchWidth + 50, Y = y, Text = count.ToString("#,##0", Fr) + " élément(s)", Style = LegendTextStyle.Body });
                y += Row;
            }
            if (coloring.Legend.Count == 0)
            {
                d.Texts.Add(new LegendText { X = 0, Y = y, Text = "Aucun élément coloré.", Style = LegendTextStyle.Body });
                y += Row;
            }

            y = Bars(d, y + 5, "Par lot", carbon.ByLot, carbon.TotalKg);
            y = Bars(d, y + 5, "Par niveau", carbon.ByLevel, carbon.TotalKg);

            d.Texts.Add(new LegendText
            {
                X = 0, Y = y + 3,
                Text = "Facteurs indicatifs (modifiables dans le classeur du bilan carbone). Ordre de grandeur à vérifier. Légende DanCI " + ProductInfo.ApplicationVersion + ".",
                Style = LegendTextStyle.Note
            });
            d.Height = y + 8;
            d.Width = LabelWidth + 4 + BarMax + 40;
            return d;
        }

        /// <summary>Diagramme en barres horizontales ; au-dela de <see cref="MaxBars"/> groupes, le reste est regroupe en « Autres ».</summary>
        private static double Bars(CarbonLegendDrawing d, double y, string heading, IReadOnlyList<CarbonGroup> groups, decimal totalKg)
        {
            List<(string Label, decimal Kg)> rows = Rows(groups);
            if (rows.Count == 0) return y;
            d.Texts.Add(new LegendText { X = 0, Y = y, Text = heading, Style = LegendTextStyle.Heading });
            y += 6;
            decimal max = rows.Max(r => r.Kg);
            foreach (var (label, kg) in rows)
            {
                double length = max > 0 ? Math.Max(0.6, (double)(kg / max) * BarMax) : 0.6;
                d.Texts.Add(new LegendText { X = 0, Y = y, Text = Short(label), Style = LegendTextStyle.Body });
                d.Boxes.Add(new LegendBox { X = LabelWidth + 4, Y = y, Width = length, Height = SwatchHeight, Color = BarColor });
                string share = totalKg > 0 ? " — " + (kg / totalKg).ToString("0 %", Fr) : string.Empty;
                d.Texts.Add(new LegendText { X = LabelWidth + 4 + length + 3, Y = y, Text = Tonnes(kg) + share, Style = LegendTextStyle.Body });
                y += Row;
            }
            return y;
        }

        public static List<(string Label, decimal Kg)> Rows(IReadOnlyList<CarbonGroup> groups)
        {
            var sorted = (groups ?? new List<CarbonGroup>()).Where(g => g != null && g.Kg > 0)
                .OrderByDescending(g => g.Kg).ThenBy(g => g.Label, StringComparer.Ordinal)
                .Select(g => (string.IsNullOrWhiteSpace(g.Label) ? g.Key ?? "?" : g.Label, g.Kg)).ToList();
            if (sorted.Count <= MaxBars) return sorted;
            var kept = sorted.Take(MaxBars - 1).ToList();
            kept.Add((OtherLabel, sorted.Skip(MaxBars - 1).Sum(r => r.Kg)));
            return kept;
        }

        /// <summary>Echelles courantes (1:n) proposees pour la vue 3D sur la feuille.</summary>
        public static readonly int[] Scales = { 1, 2, 5, 10, 20, 25, 50, 75, 100, 125, 150, 200, 250, 300, 400, 500, 750, 1000, 1250, 1500, 2000, 2500, 5000, 10000 };

        /// <summary>
        /// 0.241.0 : echelle de la vue 3D pour qu'elle tienne dans la place laissee par la legende sur la feuille.
        /// <paramref name="width"/>/<paramref name="height"/> = taille de la vue sur la feuille a l'echelle <paramref name="scale"/>.
        /// Renvoie la plus petite echelle courante qui tient (la vue la plus grande possible).
        /// </summary>
        public static int FitScale(double width, double height, int scale, double availableWidth, double availableHeight)
        {
            if (width <= 0 || height <= 0 || scale <= 0 || availableWidth <= 0 || availableHeight <= 0) return scale;
            double needed = scale * Math.Max(width / availableWidth, height / availableHeight);
            foreach (int s in Scales) if (s >= needed - 1e-9) return s;
            return (int)Math.Ceiling(needed);
        }

        /// <summary>Masse en t (≥ 1 t) ou en kg.</summary>
        public static string Tonnes(decimal kg) =>
            Math.Abs(kg) >= 1000m ? (kg / 1000m).ToString("#,##0.0", Fr) + " t" : kg.ToString("#,##0", Fr) + " kg";

        private static string Short(string s) => s.Length <= 34 ? s : s.Substring(0, 33) + "…";

        public static bool IsRevitPlaceholder(string title)
        {
            string t = title.Trim();
            return string.Equals(t, "Nom du projet", StringComparison.OrdinalIgnoreCase) || string.Equals(t, "Project Name", StringComparison.OrdinalIgnoreCase);
        }
    }
}

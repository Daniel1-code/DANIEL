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

        /// <summary>0.243.0 : textes et unites de la legende (carbone par defaut, energie grise).</summary>
        public sealed class Units
        {
            public string Title { get; set; }
            public string ScaleHeading { get; set; }
            public Func<CarbonResult, string> Total { get; set; }
            public Func<decimal, string> Value { get; set; }
            public string Note { get; set; }
            /// <summary>0.244.0 : titre du premier diagramme (« Par lot » par defaut).</summary>
            public string GroupHeading { get; set; } = "Par lot";
        }

        public static readonly Units CarbonUnits = new Units
        {
            Title = "Bilan carbone",
            ScaleHeading = "Échelle — kg CO2e par élément",
            Total = c => "Total : " + Tonnes(c.TotalKg) + " CO2e" + (c.KgPerM2.HasValue ? " — " + c.KgPerM2.Value.ToString("#,##0.0", Fr) + " kg CO2e/m²" : string.Empty),
            Value = Tonnes,
            Note = "Facteurs indicatifs (modifiables dans le classeur du bilan carbone). Ordre de grandeur à vérifier."
        };

        public static readonly Units EnergyUnits = new Units
        {
            Title = "Énergie grise",
            ScaleHeading = "Échelle — MJ par élément",
            Total = e => "Total : " + EnergyBalance.MWh(e.TotalKg).ToString("#,##0.0", Fr) + " MWh" +
                         (EnergyBalance.KWhPerM2(e).HasValue ? " — " + EnergyBalance.KWhPerM2(e).Value.ToString("#,##0.0", Fr) + " kWh/m²" : string.Empty),
            Value = mj => EnergyBalance.MWh(mj).ToString("#,##0.0", Fr) + " MWh",
            Note = "Valeurs saisies dans le modèle des facteurs (FDES ou base ICE). Énergie de fabrication des matériaux (A1-A3)."
        };

        /// <summary>0.244.0 : deperditions de l'enveloppe (W/K par paroi, kWh/an si les degres-jours sont saisis).</summary>
        public static Units HeatLossUnits(DanCI.BOQ.Core.Thermal.HeatLossResult r) => new Units
        {
            Title = "Déperditions de l'enveloppe",
            ScaleHeading = "Échelle — W/K par paroi (U × surface)",
            GroupHeading = "Par type de paroi",
            Total = c => "H = " + (r?.TotalWPerK ?? c.TotalKg).ToString("#,##0", Fr) + " W/K" +
                         (r?.KWhPerYear.HasValue == true ? " — " + r.KWhPerYear.Value.ToString("#,##0", Fr) + " kWh/an" : string.Empty) +
                         (r?.PeakW.HasValue == true ? " — pointe " + (r.PeakW.Value / 1000m).ToString("#,##0.0", Fr) + " kW" : string.Empty),
            Value = w => w.ToString("#,##0", Fr) + " W/K",
            Note = "Couleurs : transmission par paroi (U × surface). H total = parois + ponts thermiques + air. U et λ de Revit, saisis ou normalisés, à vérifier."
        };

        public static CarbonLegendDrawing Build(CarbonResult carbon, ColoringResult coloring, string projectTitle) =>
            Build(carbon, coloring, projectTitle, CarbonUnits);

        public static CarbonLegendDrawing Build(CarbonResult carbon, ColoringResult coloring, string projectTitle, Units units)
        {
            units = units ?? CarbonUnits;
            if (carbon == null) throw new ArgumentNullException(nameof(carbon));
            if (coloring == null) throw new ArgumentNullException(nameof(coloring));
            var d = new CarbonLegendDrawing();
            double y = 0;
            d.Texts.Add(new LegendText { X = 0, Y = y, Text = units.Title, Style = LegendTextStyle.Title });
            y += 9;
            // Valeur par defaut de Revit (« Nom du projet ») : rien a afficher.
            if (!string.IsNullOrWhiteSpace(projectTitle) && !IsRevitPlaceholder(projectTitle))
            {
                d.Texts.Add(new LegendText { X = 0, Y = y, Text = projectTitle.Trim(), Style = LegendTextStyle.Body });
                y += 5;
            }
            string total = units.Total(carbon);
            d.Texts.Add(new LegendText { X = 0, Y = y, Text = total, Style = LegendTextStyle.Body });
            y += 9;

            // Echelle : meme ordre et memes couleurs que la vue 3D.
            d.Texts.Add(new LegendText { X = 0, Y = y, Text = units.ScaleHeading, Style = LegendTextStyle.Heading });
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

            y = Bars(d, y + 5, units.GroupHeading ?? "Par lot", carbon.ByLot, carbon.TotalKg, units.Value);
            y = Bars(d, y + 5, "Par niveau", carbon.ByLevel, carbon.TotalKg, units.Value);

            d.Texts.Add(new LegendText
            {
                X = 0, Y = y + 3,
                Text = units.Note + " Légende DanCI " + ProductInfo.ApplicationVersion + ".",
                Style = LegendTextStyle.Note
            });
            d.Height = y + 8;
            d.Width = LabelWidth + 4 + BarMax + 40;
            return d;
        }

        /// <summary>Diagramme en barres horizontales ; au-dela de <see cref="MaxBars"/> groupes, le reste est regroupe en « Autres ».</summary>
        private static double Bars(CarbonLegendDrawing d, double y, string heading, IReadOnlyList<CarbonGroup> groups, decimal totalKg, Func<decimal, string> value)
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
                d.Texts.Add(new LegendText { X = LabelWidth + 4 + length + 3, Y = y, Text = value(kg) + share, Style = LegendTextStyle.Body });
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

        /// <summary>Echelles courantes (1:n).</summary>
        public static readonly int[] Scales = { 20, 25, 50, 75, 100, 125, 150, 200, 250, 300, 400, 500 };

        /// <summary>Largeur d'un caractere plein « █ » en fraction de la taille du texte (Arial).</summary>
        public const double BlockAdvance = 0.71;
        public const char Block = '\u2588';

        /// <summary>
        /// 0.242.0 : echelle de la vue 3D pour que la legende, dessinee a cote du batiment, ait a peu pres sa hauteur
        /// (la plus grande echelle courante qui ne depasse pas). Entre 1:20 et 1:500 ; 1:100 si une mesure manque.
        /// </summary>
        public static int LegendScale(double buildingHeightMm, double legendHeightMm)
        {
            if (!(buildingHeightMm > 0) || !(legendHeightMm > 0)) return 100;
            double ratio = buildingHeightMm / legendHeightMm;
            int best = Scales[0];
            foreach (int s in Scales) if (s <= ratio + 1e-9) best = s;
            return best;
        }

        /// <summary>Barre ou pastille ecrite en caracteres pleins « █ » (Revit refuse les regions remplies en 3D).</summary>
        public static string Blocks(double widthMm, double textSizeMm)
        {
            int n = textSizeMm > 0 ? (int)Math.Round(widthMm / (textSizeMm * BlockAdvance)) : 1;
            return new string(Block, Math.Max(1, n));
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

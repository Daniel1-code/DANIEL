using System;
using System.Collections.Generic;
using DanCI.Structural.Steel.Configuration;

namespace DanCI.Structural.Steel.Generation
{
    /// <summary>
    /// Geometrie resolue du batiment, en <b>millimetres</b> : c'est ici, et seulement ici, que
    /// les longueurs du JSON sont converties. Tout ce qui se deduit (nombre de travees, pente,
    /// nombre de panneaux de ferme, lignes de pannes, niveaux de lisses) est calcule une fois
    /// et partage par tout le generateur.
    /// </summary>
    public sealed class HangarGeometry
    {
        public double LengthMm { get; private set; }
        public double SpanMm { get; private set; }
        public double EaveHeightMm { get; private set; }
        public double RoofRiseMm { get; private set; }

        /// <summary>Abscisses X des portiques, du premier au dernier (nombre de travees + 1 valeurs).</summary>
        public IReadOnlyList<double> FrameX { get; private set; }

        /// <summary>Nombre de panneaux par demi-ferme, ou par rampant pour le placement des pannes.</summary>
        public int PanelsPerHalf { get; private set; }

        /// <summary>Hauteurs Z des files de lisses, strictement entre le pied et l'egout.</summary>
        public IReadOnlyList<double> GirtLevels { get; private set; }

        public int BayCount
        {
            get { return FrameX.Count - 1; }
        }

        public int FrameCount
        {
            get { return FrameX.Count; }
        }

        public double HalfSpanMm
        {
            get { return SpanMm / 2.0; }
        }

        public double RidgeHeightMm
        {
            get { return EaveHeightMm + RoofRiseMm; }
        }

        /// <summary>Longueur d'un rampant, de l'egout au faitage, mm.</summary>
        public double SlopeLengthMm
        {
            get { return Math.Sqrt(HalfSpanMm * HalfSpanMm + RoofRiseMm * RoofRiseMm); }
        }

        public double RoofPitchDeg
        {
            get { return Math.Atan2(RoofRiseMm, HalfSpanMm) * 180.0 / Math.PI; }
        }

        public double BayWidth(int bay)
        {
            return FrameX[bay + 1] - FrameX[bay];
        }

        /// <summary>
        /// Resout la geometrie. La configuration doit avoir ete validee : cette methode ne
        /// refait pas les controles de plage, elle suppose des valeurs saines.
        /// </summary>
        public static HangarGeometry Resolve(SteelProjectConfig config, List<ConfigMessage> messages)
        {
            double k = UnitScale(config.Units);
            ProjectSection p = config.Project;

            var g = new HangarGeometry
            {
                LengthMm = p.Length * k,
                SpanMm = p.Span * k,
                EaveHeightMm = p.EaveHeight * k
            };

            g.RoofRiseMm = p.RoofRise.HasValue
                ? p.RoofRise.Value * k
                : Math.Tan(p.RoofPitchDeg.GetValueOrDefault() * Math.PI / 180.0) * g.HalfSpanMm;

            g.FrameX = ResolveFrames(p, k, g.LengthMm, messages);

            double purlinMax = config.Purlins.MaxSpacing * k;
            // Le nombre de panneaux impose ne vaut que pour une ferme ; sinon, et par defaut, il
            // decoule de l'espacement maximal des pannes pour que chaque panne tombe sur un noeud.
            bool imposed = config.Structure.System == StructuralSystem.SteelTruss
                           && config.Structure.TrussPanelsPerHalf.HasValue;
            g.PanelsPerHalf = imposed
                ? config.Structure.TrussPanelsPerHalf.Value
                : Math.Max(1, CeilingWithTolerance(g.SlopeLengthMm / purlinMax));

            double girtMax = config.SideGirts.MaxSpacing * k;
            int girtDivisions = Math.Max(1, CeilingWithTolerance(g.EaveHeightMm / girtMax));
            var levels = new List<double>();
            for (int i = 1; i < girtDivisions; i++) levels.Add(g.EaveHeightMm * i / girtDivisions);
            g.GirtLevels = levels;

            return g;
        }

        /// <summary>Facteur vers le millimetre de l'unite declaree.</summary>
        public static double UnitScale(string units)
        {
            string u = (units ?? "m").Trim().ToLowerInvariant();
            if (u == "m") return 1000.0;
            if (u == "mm") return 1.0;
            throw new ArgumentException("Unite non geree : " + units);
        }

        private static List<double> ResolveFrames(ProjectSection p, double k, double lengthMm, List<ConfigMessage> messages)
        {
            var xs = new List<double> { 0.0 };

            if (p.BayCount.HasValue)
            {
                int n = p.BayCount.Value;
                for (int i = 1; i <= n; i++) xs.Add(lengthMm * i / n);
                return xs;
            }

            double spacingMm = p.BaySpacing.GetValueOrDefault() * k;
            double ratio = lengthMm / spacingMm;
            bool exact = Math.Abs(ratio - Math.Round(ratio)) * spacingMm < 1.0; // a 1 mm pres

            if (exact || p.BayLayout == BayLayoutMode.Equal)
            {
                int n = exact ? (int)Math.Round(ratio) : CeilingWithTolerance(ratio);
                for (int i = 1; i <= n; i++) xs.Add(lengthMm * i / n);
                if (!exact && messages != null)
                {
                    messages.Add(new ConfigMessage(MessageSeverity.Warning, "project.bay_spacing",
                        string.Format(System.Globalization.CultureInfo.InvariantCulture,
                            "La longueur ({0:0.###} m) n'est pas un multiple de l'entraxe ({1:0.###} m) : " +
                            "{2} travees egales de {3:0.###} m. Choisir \"bay_layout\": \"fixed_with_end_remainder\" " +
                            "pour garder l'entraxe et reporter le reliquat sur la derniere travee.",
                            lengthMm / 1000.0, spacingMm / 1000.0, n, lengthMm / n / 1000.0)));
                }
                return xs;
            }

            // Travees courantes a l'entraxe demande, reliquat en derniere travee.
            int full = (int)Math.Floor(ratio + 1e-9);
            for (int i = 1; i <= full; i++) xs.Add(spacingMm * i);
            double remainder = lengthMm - xs[xs.Count - 1];
            if (remainder > 1.0) xs.Add(lengthMm);
            if (messages != null)
            {
                messages.Add(new ConfigMessage(MessageSeverity.Warning, "project.bay_layout",
                    string.Format(System.Globalization.CultureInfo.InvariantCulture,
                        "{0} travees de {1:0.###} m et une travee de rive de {2:0.###} m.",
                        full, spacingMm / 1000.0, remainder / 1000.0)));
            }
            return xs;
        }

        /// <summary>Arrondi superieur insensible au bruit flottant : 5,000000001 donne 5, pas 6.</summary>
        private static int CeilingWithTolerance(double value)
        {
            return (int)Math.Ceiling(value - 1e-9);
        }
    }
}

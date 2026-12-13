using System;

namespace DanCI.Structural.Core.Steel
{
    /// <summary>Familles de profiles lamines a chaud.</summary>
    public enum SectionFamily
    {
        IPE,
        HEA,
        HEB
    }

    /// <summary>
    /// Profile en I lamine a chaud, decrit par ses dimensions nominales (EN 10365) :
    /// hauteur h, largeur b, epaisseurs d'ame t_w et de semelle t_f, rayon de raccordement r.
    ///
    /// Les caracteristiques sont CALCULEES a partir de ces cinq dimensions, conges compris,
    /// et non recopiees d'un catalogue : une valeur recopiee peut etre fausse sans que rien
    /// ne le signale, une valeur calculee se verifie par test contre les tables publiees.
    ///
    /// Conventions : axe y-y = axe fort (parallele aux semelles), axe z-z = axe faible
    /// (dans le plan de l'ame), unites N, mm.
    /// </summary>
    public sealed class SteelSection
    {
        /// <summary>Distance du centre de gravite d'un conge a ses deux faces d'appui :
        /// r (10 - 3 pi) / (12 - 3 pi).</summary>
        private static readonly double FilletCentroidFactor = (10.0 - 3.0 * Math.PI) / (12.0 - 3.0 * Math.PI);

        public SteelSection(SectionFamily family, int size, double h, double b, double tw,
                            double tf, double r)
        {
            if (h <= 2 * tf || b <= tw || tw <= 0 || tf <= 0 || r < 0)
            {
                throw new ArgumentException("Dimensions de profile incoherentes.");
            }
            Family = family;
            Size = size;
            HeightMm = h;
            WidthMm = b;
            WebThicknessMm = tw;
            FlangeThicknessMm = tf;
            RootRadiusMm = r;
            ComputeProperties();
        }

        public SectionFamily Family { get; }
        public int Size { get; }

        /// <summary>Designation normalisee, par exemple « IPE 300 ».</summary>
        public string Name => Family + " " + Size;

        public double HeightMm { get; }
        public double WidthMm { get; }
        public double WebThicknessMm { get; }
        public double FlangeThicknessMm { get; }
        public double RootRadiusMm { get; }

        /// <summary>Aire A (mm2).</summary>
        public double AreaMm2 { get; private set; }

        /// <summary>Masse lineique (kg/m).</summary>
        public double MassKgPerM => AreaMm2 * 1e-6 * StructuralSteel.DensityKgPerM3;

        /// <summary>Moment d'inertie de flexion autour de l'axe fort I_y (mm4).</summary>
        public double IyMm4 { get; private set; }

        /// <summary>Moment d'inertie de flexion autour de l'axe faible I_z (mm4).</summary>
        public double IzMm4 { get; private set; }

        /// <summary>Module elastique W_el,y (mm3).</summary>
        public double WelyMm3 => IyMm4 / (HeightMm / 2.0);

        /// <summary>Module elastique W_el,z (mm3).</summary>
        public double WelzMm3 => IzMm4 / (WidthMm / 2.0);

        /// <summary>Module plastique W_pl,y (mm3).</summary>
        public double WplyMm3 { get; private set; }

        /// <summary>Module plastique W_pl,z (mm3).</summary>
        public double WplzMm3 { get; private set; }

        /// <summary>Rayon de giration i_y (mm).</summary>
        public double IyRadiusMm => Math.Sqrt(IyMm4 / AreaMm2);

        /// <summary>Rayon de giration i_z (mm).</summary>
        public double IzRadiusMm => Math.Sqrt(IzMm4 / AreaMm2);

        /// <summary>Inertie de torsion de Saint-Venant I_t (mm4).</summary>
        public double ItMm4 { get; private set; }

        /// <summary>Inertie de gauchissement I_w (mm6).</summary>
        public double IwMm6 { get; private set; }

        /// <summary>
        /// Aire de cisaillement A_v,z (mm2), EN 1993-1-1 6.2.6(3)a :
        /// A - 2 b t_f + (t_w + 2 r) t_f, au moins eta h_w t_w.
        /// </summary>
        public double ShearAreaZMm2 { get; private set; }

        /// <summary>Hauteur de l'ame entre semelles h_w = h - 2 t_f (mm).</summary>
        public double WebHeightMm => HeightMm - 2.0 * FlangeThicknessMm;

        /// <summary>Partie droite de l'ame c = h - 2 t_f - 2 r (mm), tableau 5.2.</summary>
        public double WebFlatMm => HeightMm - 2.0 * FlangeThicknessMm - 2.0 * RootRadiusMm;

        /// <summary>Debord de semelle comprime c = (b - t_w - 2 r) / 2 (mm), tableau 5.2.</summary>
        public double FlangeOutstandMm => (WidthMm - WebThicknessMm - 2.0 * RootRadiusMm) / 2.0;

        /// <summary>Coefficient eta de l'EN 1993-1-5, retenu a 1,0 (valeur prudente).</summary>
        public const double ShearAreaEta = 1.0;

        private void ComputeProperties()
        {
            double h = HeightMm, b = WidthMm, tw = WebThicknessMm, tf = FlangeThicknessMm,
                   r = RootRadiusMm;
            double hw = h - 2 * tf;

            // Un conge = carre r x r moins un quart de disque.
            double filletArea = (1.0 - Math.PI / 4.0) * r * r;
            double c = FilletCentroidFactor * r;
            // Inertie propre d'un conge autour de son centre de gravite :
            // (1 - 5 pi / 16) r^4 autour de la face d'appui, transportee au centre de gravite.
            double filletOwnInertia = (1.0 - 5.0 * Math.PI / 16.0) * Math.Pow(r, 4)
                                      - filletArea * c * c;

            AreaMm2 = 2 * b * tf + hw * tw + 4 * filletArea;

            double filletArmY = h / 2.0 - tf - c;
            IyMm4 = (b * Math.Pow(h, 3) - (b - tw) * Math.Pow(hw, 3)) / 12.0
                    + 4 * (filletOwnInertia + filletArea * filletArmY * filletArmY);

            double filletArmZ = tw / 2.0 + c;
            IzMm4 = (2 * tf * Math.Pow(b, 3) + hw * Math.Pow(tw, 3)) / 12.0
                    + 4 * (filletOwnInertia + filletArea * filletArmZ * filletArmZ);

            WplyMm3 = b * tf * (h - tf) + tw * hw * hw / 4.0 + 4 * filletArea * filletArmY;
            WplzMm3 = tf * b * b / 2.0 + hw * tw * tw / 4.0 + 4 * filletArea * filletArmZ;

            // Torsion : formule d'El Darwish et Johnston, raccordements ame-semelle compris.
            double alpha = -0.042 + 0.2204 * tw / tf + 0.1355 * r / tf
                           - 0.0865 * r * tw / (tf * tf) - 0.0725 * tw * tw / (tf * tf);
            double d = ((tf + r) * (tf + r) + tw * (r + tw / 4.0)) / (2 * r + tf);
            ItMm4 = 2.0 / 3.0 * b * Math.Pow(tf, 3) + (h - 2 * tf) * Math.Pow(tw, 3) / 3.0
                    + 2 * alpha * Math.Pow(d, 4) - 0.420 * Math.Pow(tf, 4);

            // Gauchissement d'une section bisymetrique : I_z (h - t_f)^2 / 4.
            IwMm6 = IzMm4 * (h - tf) * (h - tf) / 4.0;

            double av = AreaMm2 - 2 * b * tf + (tw + 2 * r) * tf;
            ShearAreaZMm2 = Math.Max(av, ShearAreaEta * hw * tw);
        }

        public override string ToString() => Name;
    }
}

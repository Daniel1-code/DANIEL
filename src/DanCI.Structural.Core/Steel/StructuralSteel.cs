using System;

namespace DanCI.Structural.Core.Steel
{
    /// <summary>Nuances d'acier de construction de l'EN 10025-2.</summary>
    public enum SteelGrade
    {
        S235,
        S275,
        S355
    }

    /// <summary>
    /// Acier de construction : limite d'elasticite et resistance a la traction selon
    /// l'EN 1993-1-1 tableau 3.1 (produits lamines a chaud, EN 10025-2), modules de
    /// l'article 3.2.6. La limite d'elasticite depend de l'epaisseur nominale de la paroi :
    /// pour un profile, c'est l'epaisseur de semelle qui gouverne.
    /// </summary>
    public sealed class StructuralSteel
    {
        /// <summary>Module d'elasticite E (MPa), EN 1993-1-1 3.2.6(1).</summary>
        public const double ElasticModulusMPa = 210000.0;

        /// <summary>Module de cisaillement G (MPa), EN 1993-1-1 3.2.6(1).</summary>
        public const double ShearModulusMPa = 81000.0;

        /// <summary>Masse volumique (kg/m3), EN 1991-1-1 tableau A.4.</summary>
        public const double DensityKgPerM3 = 7850.0;

        public SteelGrade Grade { get; }

        public StructuralSteel(SteelGrade grade)
        {
            Grade = grade;
        }

        public string Name => Grade.ToString();

        /// <summary>
        /// Limite d'elasticite f_y (MPa) pour une epaisseur t (mm), EN 1993-1-1 tableau 3.1.
        /// </summary>
        public double YieldStrength(double thicknessMm)
        {
            if (thicknessMm > 80.0)
            {
                throw new ArgumentOutOfRangeException(nameof(thicknessMm),
                    "EN 1993-1-1 tableau 3.1 : epaisseurs au-dela de 80 mm non couvertes.");
            }
            bool thin = thicknessMm <= 40.0;
            switch (Grade)
            {
                case SteelGrade.S235: return thin ? 235.0 : 215.0;
                case SteelGrade.S275: return thin ? 275.0 : 255.0;
                default: return thin ? 355.0 : 335.0;
            }
        }

        /// <summary>Resistance a la traction f_u (MPa), EN 1993-1-1 tableau 3.1.</summary>
        public double UltimateStrength(double thicknessMm)
        {
            bool thin = thicknessMm <= 40.0;
            switch (Grade)
            {
                case SteelGrade.S235: return 360.0;
                case SteelGrade.S275: return thin ? 430.0 : 410.0;
                default: return thin ? 490.0 : 470.0;
            }
        }

        /// <summary>epsilon = sqrt(235 / f_y), EN 1993-1-1 tableau 5.2.</summary>
        public static double Epsilon(double fyMPa)
        {
            return Math.Sqrt(235.0 / fyMPa);
        }
    }
}

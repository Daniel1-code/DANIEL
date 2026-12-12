using DanCI.Structural.Eurocodes.NationalAnnex;

namespace DanCI.Structural.Eurocodes.EC3
{
    /// <summary>
    /// Parametres determines au niveau national de l'EN 1993-1-1 utilises par le moteur.
    /// L'Annexe Nationale francaise (NF EN 1993-1-1/NA) retient pour les batiments les
    /// valeurs recommandees des coefficients partiels : gamma_M0 = gamma_M1 = 1,00 et
    /// gamma_M2 = 1,25.
    /// </summary>
    public sealed class Ec3Parameters
    {
        public string Name { get; private set; }

        /// <summary>Resistance des sections transversales, 6.1(1).</summary>
        public double GammaM0 { get; private set; }

        /// <summary>Resistance des barres aux instabilites, 6.1(1).</summary>
        public double GammaM1 { get; private set; }

        /// <summary>Resistance des sections nettes en traction et des assemblages, 6.1(1).</summary>
        public double GammaM2 { get; private set; }

        /// <summary>
        /// Elancement reduit en dessous duquel le deversement est negligeable,
        /// 6.3.2.2(4). Le moteur applique le cas general (6.3.2.2) avec 0,2, valeur
        /// la plus prudente : la methode specifique aux profiles lamines (6.3.2.3) n'est
        /// pas utilisee.
        /// </summary>
        public double LtbPlateauSlenderness { get; private set; }

        public static Ec3Parameters For(NationalAnnexKind kind)
        {
            return new Ec3Parameters
            {
                Name = kind == NationalAnnexKind.France
                    ? "NF EN 1993-1-1/NA (France)"
                    : "EN 1993-1-1, valeurs recommandees",
                GammaM0 = 1.00,
                GammaM1 = 1.00,
                GammaM2 = 1.25,
                LtbPlateauSlenderness = 0.2
            };
        }

        public static Ec3Parameters France => For(NationalAnnexKind.France);
    }
}

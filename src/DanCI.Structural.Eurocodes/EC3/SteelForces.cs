namespace DanCI.Structural.Eurocodes.EC3
{
    /// <summary>
    /// Sollicitations de calcul d'une barre en flexion dans le plan de l'ame.
    /// Convention : effort normal POSITIF EN COMPRESSION ; les valeurs de flexion et
    /// d'effort tranchant sont prises en valeur absolue par les verifications.
    /// </summary>
    public sealed class SteelForces
    {
        /// <summary>Effort normal N_Ed (N), positif en compression.</summary>
        public double AxialN { get; set; }

        /// <summary>Moment de flexion autour de l'axe fort M_y,Ed (N.mm).</summary>
        public double MomentYNmm { get; set; }

        /// <summary>Effort tranchant dans le plan de l'ame V_z,Ed (N).</summary>
        public double ShearZN { get; set; }

        /// <summary>Nom de la combinaison qui a produit ces efforts.</summary>
        public string Combination { get; set; }

        public bool IsCompression => AxialN > 0;
    }
}

using System;
using DanCI.Structural.Steel.Configuration;

namespace DanCI.Structural.Steel.Profiles
{
    public enum ProfileShape
    {
        /// <summary>Profil en I ou en H lamine a ailes paralleles (IPE, HEA, HEB...).</summary>
        [JsonName("i_section")]
        ISection,

        /// <summary>Tube rond.</summary>
        [JsonName("circular_hollow")]
        CircularHollow,

        /// <summary>Tube carre ou rectangulaire.</summary>
        [JsonName("rectangular_hollow")]
        RectangularHollow
    }

    /// <summary>
    /// Section d'un profil du catalogue. Dimensions en mm.
    /// <para>
    /// L'aire et la masse tabulees font foi si elles sont renseignees ; sinon elles sont
    /// calculees a partir des dimensions nominales (<see cref="ComputedAreaMm2"/>). Les tests
    /// recoupent les deux pour chaque profil fourni : une coquille de saisie dans le catalogue
    /// ne passe pas.
    /// </para>
    /// </summary>
    public sealed class SteelProfile
    {
        /// <summary>Masse volumique de l'acier, EN 1991-1-1 tableau A.4.</summary>
        public const double SteelDensityKgPerM3 = 7850.0;

        /// <summary>Nom canonique, par exemple "IPE 400".</summary>
        public string Name { get; set; }

        /// <summary>Famille, par exemple "IPE".</summary>
        public string Family { get; set; }

        public ProfileShape Shape { get; set; }

        /// <summary>Hauteur (ou diametre exterieur pour un tube rond).</summary>
        public double H { get; set; }

        /// <summary>Largeur.</summary>
        public double B { get; set; }

        /// <summary>Epaisseur d'ame (profils en I).</summary>
        public double Tw { get; set; }

        /// <summary>Epaisseur d'aile (profils en I).</summary>
        public double Tf { get; set; }

        /// <summary>Rayon de raccordement ame-aile (profils en I).</summary>
        public double R { get; set; }

        /// <summary>Epaisseur de paroi (tubes).</summary>
        public double T { get; set; }

        /// <summary>Aire tabulee, cm2. Optionnelle.</summary>
        public double? AreaCm2 { get; set; }

        /// <summary>Masse lineique tabulee, kg/m. Optionnelle.</summary>
        public double? MassKgPerM { get; set; }

        /// <summary>
        /// Aire calculee sur les dimensions nominales, mm2.
        /// <list type="bullet">
        /// <item>I : 2 b tf + (h - 2 tf) tw + (4 - pi) r2 (les quatre conges).</item>
        /// <item>Tube rond : pi t (D - t).</item>
        /// <item>Tube rectangulaire fini a chaud, EN 10210-2 : 2 t (b + h - 2 t) - (4 - pi)(ro2 - ri2),
        /// avec ro = 1,5 t et ri = t.</item>
        /// </list>
        /// </summary>
        public double ComputedAreaMm2
        {
            get
            {
                switch (Shape)
                {
                    case ProfileShape.ISection:
                        return 2.0 * B * Tf + (H - 2.0 * Tf) * Tw + (4.0 - Math.PI) * R * R;
                    case ProfileShape.CircularHollow:
                        return Math.PI * T * (H - T);
                    case ProfileShape.RectangularHollow:
                        double ro = 1.5 * T;
                        double ri = T;
                        return 2.0 * T * (B + H - 2.0 * T) - (4.0 - Math.PI) * (ro * ro - ri * ri);
                    default:
                        throw new NotSupportedException("Forme de profil non geree : " + Shape);
                }
            }
        }

        /// <summary>Aire retenue, mm2 : tabulee si connue, sinon calculee.</summary>
        public double AreaMm2
        {
            get { return AreaCm2.HasValue ? AreaCm2.Value * 100.0 : ComputedAreaMm2; }
        }

        /// <summary>Masse lineique retenue, kg/m : tabulee si connue, sinon aire x 7 850 kg/m3.</summary>
        public double MassPerMetre
        {
            get { return MassKgPerM ?? AreaMm2 * 1e-6 * SteelDensityKgPerM3; }
        }

        /// <summary>Vrai si la section a un axe fort, donc une orientation qui compte.</summary>
        public bool HasStrongAxis
        {
            get
            {
                if (Shape == ProfileShape.ISection) return true;
                if (Shape == ProfileShape.RectangularHollow) return Math.Abs(H - B) > 1e-6;
                return false;
            }
        }

        public override string ToString()
        {
            return Name;
        }
    }
}

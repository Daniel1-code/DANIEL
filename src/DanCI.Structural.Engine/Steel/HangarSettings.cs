using System;
using DanCI.Structural.Core.Steel;
using DanCI.Structural.Engine.Analysis;

namespace DanCI.Structural.Engine.Steel
{
    /// <summary>
    /// Parametres d'un hangar a portiques a deux versants. Toutes les longueurs en mm, les
    /// charges surfaciques en kN/m2 (valeurs caracteristiques), les angles en degres.
    /// </summary>
    public sealed class HangarSettings
    {
        // --- Geometrie ---

        /// <summary>Portee entre axes de poteaux (mm).</summary>
        public double SpanMm { get; set; } = 20000;

        /// <summary>Nombre de travees : le hangar compte NombreTravees + 1 portiques.</summary>
        public int BayCount { get; set; } = 5;

        /// <summary>Entraxe des portiques (mm).</summary>
        public double BaySpacingMm { get; set; } = 6000;

        /// <summary>Hauteur des poteaux, du dessus de fondation a l'axe de la traverse (mm).</summary>
        public double EavesHeightMm { get; set; } = 6000;

        /// <summary>Pente de toiture (degres).</summary>
        public double RoofPitchDeg { get; set; } = 10;

        public SupportKind BaseKind { get; set; } = SupportKind.Pinned;

        // --- Profiles et acier ---

        public SteelGrade Grade { get; set; } = SteelGrade.S235;
        public string ColumnSection { get; set; } = "IPE 400";
        public string RafterSection { get; set; } = "IPE 360";
        public string PurlinSection { get; set; } = "IPE 140";
        public string SideRailSection { get; set; } = "IPE 120";
        public string GablePostSection { get; set; } = "IPE 200";
        public string EavesBeamSection { get; set; } = "IPE 160";

        /// <summary>Diametre des tirants de contreventement en croix de Saint-Andre (mm).</summary>
        public double BracingRodDiameterMm { get; set; } = 20;

        /// <summary>Classe des tiges d'ancrage des pieds de poteaux.</summary>
        public DanCI.Structural.Eurocodes.EC3.AnchorBoltGrade AnchorGrade { get; set; } = DanCI.Structural.Eurocodes.EC3.AnchorBoltGrade.Grade4_6;

        /// <summary>Classe des boulons des jarrets.</summary>
        public DanCI.Structural.Eurocodes.EC3.BoltGrade JointBoltGrade { get; set; } = DanCI.Structural.Eurocodes.EC3.BoltGrade.Grade8_8;

        /// <summary>Jarret de faitage : hauteur ajoutee sous les traverses au faitage (0 = aucun).</summary>
        public double ApexHaunchDepthMm { get; set; }

        /// <summary>Hauteur de jarret effectivement retenue (mm).</summary>
        public double EffectiveHaunchDepthMm => HaunchDepthMm > 0 ? HaunchDepthMm : SectionCatalog.Get(RafterSection).HeightMm;

        /// <summary>Resistance du beton de fondation f_ck (MPa).</summary>
        public double FoundationConcreteFckMPa { get; set; } = 25;

        // --- Disposition ---

        /// <summary>Longueur de jarret rapportee a la portee (0,10 = 10 %).</summary>
        public double HaunchLengthRatio { get; set; } = 0.10;

        /// <summary>Hauteur de jarret ajoutee sous la traverse (mm) ; 0 = hauteur de la traverse.</summary>
        public double HaunchDepthMm { get; set; }

        public double PurlinSpacingMaxMm { get; set; } = 1800;
        public double SideRailSpacingMaxMm { get; set; } = 2000;
        public double GablePostSpacingMaxMm { get; set; } = 6000;

        /// <summary>Espacement des bracons sous les pannes, maintenant la semelle inferieure
        /// de la traverse en zone de moment negatif (mm) ; 0 = un bracon toutes les deux pannes.</summary>
        public double FlyBraceSpacingMm { get; set; }

        /// <summary>Longueur entre maintiens de la semelle interieure des poteaux (mm) ;
        /// 0 = hauteur du poteau (aucun bracon, valeur prudente).</summary>
        public double ColumnInnerFlangeRestraintMm { get; set; }

        // --- Charges caracteristiques ---

        /// <summary>Couverture, pannes et equipements suspendus (kN/m2 de toiture).</summary>
        public double RoofDeadLoadKNm2 { get; set; } = 0.25;

        /// <summary>Charge de neige au sol s_k (kN/m2), selon la region et l'altitude
        /// (NF EN 1991-1-3/NA).</summary>
        public double SnowGroundKNm2 { get; set; } = 0.45;

        /// <summary>Pression dynamique de pointe q_p(z) a la hauteur du faitage (kN/m2),
        /// selon la region de vent et la categorie de terrain (NF EN 1991-1-4/NA).</summary>
        public double WindPeakPressureKNm2 { get; set; } = 0.60;

        /// <summary>c_pe du long-pan au vent (zone D).</summary>
        public double CpeWindwardWall { get; set; } = 0.7;

        /// <summary>c_pe du long-pan sous le vent (zone E).</summary>
        public double CpeLeewardWall { get; set; } = -0.3;

        /// <summary>c_pe de toiture, applique aux deux versants (soulevement).</summary>
        public double CpeRoof { get; set; } = -0.6;

        /// <summary>c_pi en surpression (le plus defavorable pour le soulevement).</summary>
        public double CpiPositive { get; set; } = 0.2;

        /// <summary>c_pi en depression (le plus defavorable pour les long-pans).</summary>
        public double CpiNegative { get; set; } = -0.3;

        // --- Etats limites de service ---

        /// <summary>Fleche verticale admissible de la traverse : portee / valeur.</summary>
        public double RafterDeflectionLimit { get; set; } = 200;

        /// <summary>Deplacement horizontal admissible en tete de poteau : hauteur / valeur.</summary>
        public double SwayLimit { get; set; } = 150;

        /// <summary>Fleche admissible des pannes : portee / valeur.</summary>
        public double PurlinDeflectionLimit { get; set; } = 200;

        /// <summary>Fleche des lisses et potelets sous vent : L / valeur (a confirmer selon les DPM et le bardage).</summary>
        public double CladdingDeflectionLimit { get; set; } = 150;

        // --- Grandeurs derivees ---

        public double LengthMm => BayCount * BaySpacingMm;
        public double PitchRad => RoofPitchDeg * Math.PI / 180.0;
        public double RiseMm => SpanMm / 2.0 * Math.Tan(PitchRad);
        public double RidgeHeightMm => EavesHeightMm + RiseMm;
        public double RafterLengthMm => SpanMm / 2.0 / Math.Cos(PitchRad);

        public HangarSettings Clone()
        {
            return (HangarSettings)MemberwiseClone();
        }

        /// <summary>Controle de coherence ; rend null si tout est valable.</summary>
        public string Validate()
        {
            if (SpanMm < 4000 || SpanMm > 60000) return "Portee hors du domaine traite (4 a 60 m).";
            if (BayCount < 1 || BayCount > 40) return "Nombre de travees hors du domaine traite (1 a 40).";
            if (BaySpacingMm < 3000 || BaySpacingMm > 12000) return "Entraxe des portiques hors du domaine traite (3 a 12 m).";
            if (EavesHeightMm < 2500 || EavesHeightMm > 20000) return "Hauteur des poteaux hors du domaine traite (2,5 a 20 m).";
            if (RoofPitchDeg < 3 || RoofPitchDeg > 30) return "Pente hors du domaine traite (3 a 30 degres).";
            if (PurlinSpacingMaxMm < 600) return "Espacement des pannes trop faible.";
            if (ApexHaunchDepthMm < 0 || ApexHaunchDepthMm > 1000) return "Jarret de faitage hors du domaine traite (0 a 1000 mm).";
            if (HaunchDepthMm < 0 || HaunchDepthMm > 1500) return "Hauteur de jarret hors du domaine traite (0 a 1500 mm).";
            if (FoundationConcreteFckMPa < 20 || FoundationConcreteFckMPa > 50) return "Beton de fondation hors du domaine traite (C20 a C50).";
            foreach (string name in new[] { ColumnSection, RafterSection, PurlinSection, SideRailSection, GablePostSection, EavesBeamSection })
            {
                if (SectionCatalog.Find(name) == null) return "Profile inconnu du catalogue : " + name;
            }
            return null;
        }
    }
}

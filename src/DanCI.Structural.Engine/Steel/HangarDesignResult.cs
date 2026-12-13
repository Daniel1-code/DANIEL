using System.Collections.Generic;
using System.Linq;
using DanCI.Structural.Core.Results;
using DanCI.Structural.Eurocodes.EC3;

namespace DanCI.Structural.Engine.Steel
{
    /// <summary>Verifications d'un type de barre (poteaux, traverses, pannes).</summary>
    public sealed class MemberDesign
    {
        public string Role { get; set; }
        public string Section { get; set; }
        public double MassKgPerM { get; set; }
        public List<CheckResult> Checks { get; } = new List<CheckResult>();

        public double MaxUtilization =>
            Checks.Where(c => c.Status != CheckStatus.NotApplicable && !double.IsNaN(c.Utilization)
                              && !c.Clause.StartsWith("5.5.2"))
                  .Select(c => c.Utilization).DefaultIfEmpty(0).Max();

        public bool IsValid => Checks.All(c => c.Status != CheckStatus.Fail);
    }

    /// <summary>
    /// Action du pied de poteau d'un portique courant SUR SA FONDATION (kN, kN.m) : ce sont
    /// les valeurs a reporter dans le module Footing.
    /// </summary>
    public sealed class BaseReaction
    {
        public string Case { get; set; }
        /// <summary>Gauche ou droite.</summary>
        public string Base { get; set; }
        /// <summary>Effort horizontal dans le plan du portique, positif vers l'exterieur du batiment
        /// (poussee du portique sous charges de gravite).</summary>
        public double HorizontalKN { get; set; }
        /// <summary>Effort vertical, positif vers le bas (compression sur la fondation),
        /// negatif en soulevement.</summary>
        public double VerticalKN { get; set; }
        /// <summary>Moment d'encastrement (pieds encastres seulement), positif quand il fait
        /// basculer la fondation vers l'exterieur, dans le meme sens qu'un effort H positif.</summary>
        public double MomentKNm { get; set; }
        /// <summary>Vrai pour une combinaison ELU, faux pour un cas caracteristique.</summary>
        public bool IsDesign { get; set; }
    }

    public sealed class HangarDesignResult
    {
        public HangarSettings Settings { get; set; }
        public HangarLayout Layout { get; set; }

        public MemberDesign Columns { get; set; }
        public MemberDesign Rafters { get; set; }
        public MemberDesign Purlins { get; set; }

        /// <summary>Verifications globales : stabilite du portique (alpha_cr), ELS.</summary>
        public List<CheckResult> FrameChecks { get; } = new List<CheckResult>();

        public List<BaseReaction> BaseReactions { get; } = new List<BaseReaction>();

        /// <summary>Pied de poteau dimensionne (EN 1993-1-8) sous les reactions ELU.</summary>
        public ColumnBaseResult ColumnBase { get; set; }

        /// <summary>Efforts au droit des angles du portique, par combinaison ELU (deux angles).</summary>
        public List<EavesJointAction> EavesActions { get; } = new List<EavesJointAction>();

        /// <summary>Assemblage d'angle a jarret (EN 1993-1-8).</summary>
        public EavesJointResult EavesJoint { get; set; }

        /// <summary>Efforts au faitage par combinaison ELU.</summary>
        public List<ApexJointAction> ApexActions { get; } = new List<ApexJointAction>();

        /// <summary>Assemblage de faitage (EN 1993-1-8).</summary>
        public ApexJointResult ApexJoint { get; set; }

        /// <summary>Reactions des pannes sur une traverse intermediaire, par combinaison ELU.</summary>
        public List<PurlinCleatAction> PurlinCleatActions { get; } = new List<PurlinCleatAction>();

        /// <summary>Echantignolle (EN 1993-1-8).</summary>
        public PurlinCleatResult PurlinCleat { get; set; }

        /// <summary>Structure secondaire et stabilite longitudinale.</summary>
        public MemberDesign SideRails { get; set; }
        public MemberDesign GablePosts { get; set; }
        public MemberDesign EavesBeams { get; set; }
        public MemberDesign BracingRods { get; set; }
        public BracingForces Bracing { get; set; }

        /// <summary>Elements secondaires calcules (non nuls).</summary>
        public IEnumerable<MemberDesign> SecondaryMembers =>
            new[] { SideRails, GablePosts, EavesBeams, BracingRods }.Where(m => m != null);

        /// <summary>Plus petit facteur d'amplification critique alpha_cr parmi les combinaisons ELU.</summary>
        public double AlphaCr { get; set; }

        /// <summary>Plus grand moment de traverse (valeur absolue, ELU, kN.m) : effort de semelle pour 5.3.3.</summary>
        public double RafterMaxMomentKNm { get; set; }

        /// <summary>Hypotheses et limites a reporter dans la note.</summary>
        public List<string> Notes { get; } = new List<string>();

        public IEnumerable<CheckResult> AllChecks =>
            FrameChecks.Concat(Columns.Checks).Concat(Rafters.Checks).Concat(Purlins.Checks)
                       .Concat(ColumnBase?.Checks ?? Enumerable.Empty<CheckResult>())
                       .Concat(EavesJoint?.Checks ?? Enumerable.Empty<CheckResult>())
                       .Concat(ApexJoint?.Checks ?? Enumerable.Empty<CheckResult>())
                       .Concat(PurlinCleat?.Checks ?? Enumerable.Empty<CheckResult>())
                       .Concat(SecondaryMembers.SelectMany(m => m.Checks));

        public bool IsValid => AllChecks.All(c => c.Status != CheckStatus.Fail);

        public double MaxUtilization => new[] { Columns, Rafters, Purlins }.Concat(SecondaryMembers).Max(m => m.MaxUtilization);

        /// <summary>Masse d'acier des portiques et des pannes (kg).</summary>
        public double SteelMassKg { get; set; }
    }
}

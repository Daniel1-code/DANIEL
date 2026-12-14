using System.Collections.Generic;
using System.Text.Json.Serialization;

namespace DanCI.Structural.Steel.Configuration
{
    /// <summary>
    /// Configuration complete d'une charpente, telle qu'elle est lue et ecrite en JSON.
    /// <para>
    /// Les longueurs sont exprimees dans l'unite declaree par <see cref="Units"/> (le metre par
    /// defaut) ; le moteur les convertit une seule fois en millimetres
    /// (<see cref="DanCI.Structural.Steel.Generation.HangarGeometry"/>). Les noms JSON sont en
    /// snake_case, comme dans le cahier des charges.
    /// </para>
    /// <para>
    /// Les profils renseignes sont des <b>hypotheses de modelisation</b>, jamais des sections
    /// verifiees : la generation geometrique ne dimensionne rien.
    /// </para>
    /// </summary>
    public sealed class SteelProjectConfig
    {
        /// <summary>Version du format. Incrementee si un champ change de sens.</summary>
        public const int CurrentSchemaVersion = 1;

        public int SchemaVersion { get; set; } = CurrentSchemaVersion;

        /// <summary>"m" (defaut) ou "mm". S'applique a toutes les longueurs du fichier.</summary>
        public string Units { get; set; } = "m";

        public ProjectSection Project { get; set; } = new ProjectSection();

        public StructureSection Structure { get; set; } = new StructureSection();

        public ComponentsSection Components { get; set; } = new ComponentsSection();

        public PurlinSection Purlins { get; set; } = new PurlinSection();

        public SideGirtSection SideGirts { get; set; } = new SideGirtSection();

        public BracingSection Bracing { get; set; } = new BracingSection();

        /// <summary>Le hangar de demonstration du cahier des charges (§13).</summary>
        public static SteelProjectConfig CreateDemoHangar()
        {
            return new SteelProjectConfig
            {
                Project = new ProjectSection
                {
                    Name = "Hangar Industriel",
                    Length = 43.0,
                    Span = 20.0,
                    EaveHeight = 6.0,
                    RoofRise = 3.0,
                    BaySpacing = 5.5,
                    BayLayout = BayLayoutMode.Equal
                },
                Structure = new StructureSection
                {
                    System = StructuralSystem.SteelTruss,
                    TrussType = TrussType.Pratt,
                    ColumnProfile = "HEB 300",
                    RafterProfile = "IPE 400",
                    BottomChordProfile = "IPE 300",
                    WebProfile = "SHS 100x100x6",
                    SteelGrade = "S275"
                },
                Components = new ComponentsSection
                {
                    Purlins = true,
                    Bracing = true,
                    SideGirts = true,
                    BasePlates = true,
                    Connections = true
                }
            };
        }
    }

    public sealed class ProjectSection
    {
        public string Name { get; set; } = "Nouveau projet";

        /// <summary>Longueur du batiment, suivant X (direction des pannes).</summary>
        public double Length { get; set; }

        /// <summary>Portee transversale, entre axes des poteaux, suivant Y.</summary>
        public double Span { get; set; }

        /// <summary>Hauteur a l'egout : du pied de poteau a l'axe de l'arbaletrier au droit du poteau.</summary>
        public double EaveHeight { get; set; }

        /// <summary>Releve du faitage au-dessus de l'egout. Exclusif de <see cref="RoofPitchDeg"/>.</summary>
        public double? RoofRise { get; set; }

        /// <summary>Pente de toiture en degres. Exclusive de <see cref="RoofRise"/>.</summary>
        public double? RoofPitchDeg { get; set; }

        /// <summary>Entraxe souhaite des portiques.</summary>
        public double? BaySpacing { get; set; }

        /// <summary>Nombre de travees impose. S'il est donne, l'entraxe vaut longueur / nombre.</summary>
        public int? BayCount { get; set; }

        /// <summary>Que faire quand la longueur n'est pas un multiple de l'entraxe.</summary>
        public BayLayoutMode BayLayout { get; set; } = BayLayoutMode.Equal;
    }

    [JsonConverter(typeof(JsonNamedEnumConverter<BayLayoutMode>))]
    public enum BayLayoutMode
    {
        /// <summary>Travees toutes egales : n = arrondi superieur de L / e, entraxe reel = L / n.</summary>
        [JsonName("equal")]
        Equal,

        /// <summary>Travees courantes a l'entraxe demande, la derniere recoit le reliquat.</summary>
        [JsonName("fixed_with_end_remainder")]
        FixedWithEndRemainder
    }

    [JsonConverter(typeof(JsonNamedEnumConverter<StructuralSystem>))]
    public enum StructuralSystem
    {
        /// <summary>Portique a ame pleine : poteaux et arbaletriers.</summary>
        [JsonName("portal_frame")]
        PortalFrame,

        /// <summary>Ferme triangulee posee sur poteaux.</summary>
        [JsonName("steel_truss")]
        SteelTruss,

        /// <summary>Prevu, pas encore genere.</summary>
        [JsonName("space_frame")]
        SpaceFrame,

        /// <summary>Prevu, pas encore genere.</summary>
        [JsonName("composite")]
        Composite,

        /// <summary>Prevu, pas encore genere.</summary>
        [JsonName("custom_truss")]
        CustomTruss
    }

    [JsonConverter(typeof(JsonNamedEnumConverter<TrussType>))]
    public enum TrussType
    {
        [JsonName("Pratt")]
        Pratt,

        [JsonName("Howe")]
        Howe,

        [JsonName("Warren")]
        Warren
    }

    public sealed class StructureSection
    {
        public StructuralSystem System { get; set; } = StructuralSystem.SteelTruss;

        /// <summary>Type de triangulation, pour <see cref="StructuralSystem.SteelTruss"/>.</summary>
        public TrussType TrussType { get; set; } = TrussType.Pratt;

        /// <summary>
        /// Nombre de panneaux par demi-ferme. Absent : deduit de l'espacement maximal des pannes,
        /// pour que chaque panne tombe sur un noeud de la ferme.
        /// </summary>
        public int? TrussPanelsPerHalf { get; set; }

        public string ColumnProfile { get; set; } = "HEB 300";

        /// <summary>Arbaletrier du portique, ou membrure superieure de la ferme.</summary>
        public string RafterProfile { get; set; } = "IPE 400";

        /// <summary>Membrure inferieure (entrait) de la ferme.</summary>
        public string BottomChordProfile { get; set; } = "IPE 300";

        /// <summary>Montants et diagonales de la ferme.</summary>
        public string WebProfile { get; set; } = "SHS 100x100x6";

        /// <summary>Nuance d'acier EN 10025-2 : S235, S275, S355, S420 ou S460.</summary>
        public string SteelGrade { get; set; } = "S275";
    }

    public sealed class ComponentsSection
    {
        public bool Purlins { get; set; } = true;

        public bool Bracing { get; set; } = true;

        public bool SideGirts { get; set; } = true;

        /// <summary>Hors perimetre de cette version : accepte pour compatibilite, ignore.</summary>
        public bool BasePlates { get; set; }

        /// <summary>Hors perimetre de cette version : accepte pour compatibilite, ignore.</summary>
        public bool Connections { get; set; }
    }

    public sealed class PurlinSection
    {
        public string Profile { get; set; } = "IPE 160";

        /// <summary>Espacement maximal des pannes, mesure le long du rampant.</summary>
        public double MaxSpacing { get; set; } = 2.0;
    }

    public sealed class SideGirtSection
    {
        public string Profile { get; set; } = "IPE 120";

        /// <summary>Espacement vertical maximal des lisses.</summary>
        public double MaxSpacing { get; set; } = 2.0;
    }

    public sealed class BracingSection
    {
        /// <summary>Diagonales de la poutre au vent (plan de toiture).</summary>
        public string RoofProfile { get; set; } = "CHS 60.3x3.2";

        /// <summary>Croix de stabilite des longs pans.</summary>
        public string WallProfile { get; set; } = "CHS 76.1x3.2";

        /// <summary>
        /// Indices (base 0) des travees contreventees. Absent : la premiere et la derniere.
        /// </summary>
        public List<int> BracedBays { get; set; }
    }
}

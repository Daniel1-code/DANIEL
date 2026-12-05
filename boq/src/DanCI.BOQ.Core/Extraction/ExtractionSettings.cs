using System;
using System.Linq;
using DanCI.BOQ.Core.Model;
using System.Collections.Generic;
using System.Text.Json.Serialization;
using DanCI.BOQ.Core.Rules;

namespace DanCI.BOQ.Core.Extraction
{
    /// <summary>Regle de deduction des ouvertures dans les surfaces de maconnerie.</summary>
    public enum OpeningDeductionMode
    {
        /// <summary>Toutes les ouvertures sont deduites.</summary>
        Toutes,
        /// <summary>Seules les ouvertures de surface STRICTEMENT superieure au seuil sont deduites.</summary>
        AuDelaDuSeuil,
        /// <summary>Aucune ouverture n'est deduite (surface brute).</summary>
        Aucune
    }

    /// <summary>Face du mur sur laquelle la surface de maconnerie est mesuree.</summary>
    public enum MasonryMeasureFace
    {
        /// <summary>Moyenne des faces exterieure et interieure : equivaut a la surface a l'axe.</summary>
        Moyenne,
        Exterieure,
        Interieure
    }

    /// <summary>
    /// Contenu de extraction.json : comment l'adaptateur Revit transforme la maquette en
    /// quantites. Ce sont des conventions de metre, donc des choix explicites et modifiables.
    /// </summary>
    public sealed class ExtractionSettings
    {
        [JsonPropertyName("schemaVersion")] public int SchemaVersion { get; set; } = 1;

        /// <summary>
        /// Motifs de nom de materiau reconnus comme beton QUAND le materiau n'a pas d'actif
        /// structurel de classe Beton ni de classe de materiau « Béton/Concrete ».
        /// </summary>
        [JsonPropertyName("materiauxBeton")]
        public PatternList ConcreteMaterialNames { get; set; } =
            new PatternList(new[] { "*béton*", "*beton*", "*concrete*", "*C??/??*" });

        [JsonPropertyName("deductionOuvertures")]
        public OpeningDeductionMode OpeningDeduction { get; set; } = OpeningDeductionMode.AuDelaDuSeuil;

        /// <summary>Seuil en m² (mode AuDelaDuSeuil).</summary>
        [JsonPropertyName("seuilDeductionM2")]
        public decimal OpeningDeductionThresholdM2 { get; set; } = 0.5m;

        [JsonPropertyName("faceMesureMaconnerie")]
        public MasonryMeasureFace MasonryFace { get; set; } = MasonryMeasureFace.Moyenne;

        /// <summary>Valeurs du parametre DanCI_BOQ_Exclure qui excluent l'element.</summary>
        [JsonPropertyName("valeursExclusion")]
        public List<string> ExcludeValues { get; set; } = new List<string> { "Oui", "Yes", "1", "Vrai", "True" };

        [JsonPropertyName("coffrage")] public FormworkSettings Formwork { get; set; } = new FormworkSettings();

        /// <summary>Murs structurels (beton arme) et murs architecturaux (blocs de ciment creux).</summary>
        [JsonPropertyName("murs")] public WallSettings Walls { get; set; } = new WallSettings();

        /// <summary>
        /// Ratios d'armatures (kg/m³ de beton) appliques aux elements en beton SANS armature
        /// modelisee. Une categorie sans ratio produit une quantite MANQUANTE, jamais une
        /// quantite inventee.
        /// </summary>
        [JsonPropertyName("ratiosArmatures")] public List<RebarRatio> RebarRatios { get; set; } = new List<RebarRatio>();

        [JsonPropertyName("acier")] public SteelSettings Steel { get; set; } = new SteelSettings();

        [JsonPropertyName("finitions")] public FinishSettings Finishes { get; set; } = new FinishSettings();

        [JsonPropertyName("terrassement")] public ExcavationSettings Excavation { get; set; } = new ExcavationSettings();

        [JsonPropertyName("betonProprete")] public BlindingSettings Blinding { get; set; } = new BlindingSettings();

        /// <summary>Pieux : reconnus par le nom de famille ou de type (fondations).</summary>
        [JsonPropertyName("pieux")] public PileSettings Piles { get; set; } = new PileSettings();

        /// <summary>Terrassements generaux : decapage, pleine masse, remblai, evacuation.</summary>
        [JsonPropertyName("terrassementsGeneraux")] public GeneralEarthworkSettings GeneralEarthworks { get; set; } = new GeneralEarthworkSettings();

        /// <summary>VRD : sols exterieurs (voiries, parkings, trottoirs) et clotures, reconnus par leur type.</summary>
        [JsonPropertyName("vrd")] public VrdSettings Vrd { get; set; } = new VrdSettings();
        [JsonPropertyName("couches")] public LayerSettings Layers { get; set; } = new LayerSettings();
        [JsonPropertyName("inventaire")] public InventorySettings Inventory { get; set; } = new InventorySettings();
        [JsonPropertyName("fouillesSousMurs")] public WallTrenchSettings WallTrenches { get; set; } = new WallTrenchSettings();

        /// <summary>Second oeuvre : garde-corps, gouttieres, bandeaux, plinthes, faux-plafonds, murs-rideaux.</summary>
        [JsonPropertyName("secondOeuvre")] public SecondWorkSettings SecondWork { get; set; } = new SecondWorkSettings();

        /// <summary>Finitions estimees quand la maquette ne les modelise pas (carrelage, enduits, peinture, faience).</summary>
        [JsonPropertyName("finitionsEstimees")] public EstimatedFinishSettings EstimatedFinishes { get; set; } = new EstimatedFinishSettings();

        /// <summary>Dallages sur terre-plein : herissonnage et polyane.</summary>
        [JsonPropertyName("dallages")] public SlabOnGradeSettings SlabsOnGrade { get; set; } = new SlabOnGradeSettings();

        /// <summary>Charpente bois de la toiture : pieces de bois MODELISEES (m3).</summary>
        [JsonPropertyName("charpenteBois")] public TimberSettings Timber { get; set; } = new TimberSettings();

        /// <summary>Menuiseries et huisseries (cadres) comptees separement.</summary>
        [JsonPropertyName("menuiseries")] public JoinerySettings Joinery { get; set; } = new JoinerySettings();
    }

    /// <summary>
    /// Charpente bois : poutres, poteaux, fermes (ossatures) en bois et couches en bois des toits.
    /// Bois reconnu par la classe du materiau (Bois / Wood), le type structurel bois de la famille,
    /// ou le nom du materiau. Rien n'est estime : sans bois modelise, pas de charpente bois au BOQ.
    /// </summary>
    public sealed class TimberSettings
    {
        [JsonPropertyName("actif")] public bool Enabled { get; set; } = true;
        [JsonPropertyName("motifsBois")] public PatternList WoodMaterials { get; set; } = new PatternList(new[]
        {
            "*bois*", "*wood*", "*timber*", "*sapin*", "*chêne*", "*chene*", "*iroko*", "*azobé*", "*azobe*", "*okoumé*", "*okoume*",
            "*sipo*", "*padouk*", "*bilinga*", "*lamellé*", "*lamelle*", "*madrier*", "*chevron*", "*liteau*", "*volige*"
        });
        /// <summary>Modeles generiques comptes comme charpente (nom de famille ou de type), s'ils sont en bois.</summary>
        [JsonPropertyName("motifsModelesGeneriques")] public PatternList GenericPatterns { get; set; } = new PatternList(new[]
        {
            "*charpente*", "*chevron*", "*panne*", "*ferme*", "*arbalétrier*", "*arbaletrier*", "*entrait*", "*poinçon*", "*poincon*",
            "*liteau*", "*volige*", "*sablière*", "*sabliere*", "*truss*", "*rafter*", "*purlin*"
        });

        /// <summary>Vrai si le materiau (nom ou classe) est du bois.</summary>
        public bool IsWood(string materialName, string materialClass = null)
        {
            if (!string.IsNullOrWhiteSpace(materialClass))
            {
                string c = materialClass.Trim();
                if (c.Equals("Bois", System.StringComparison.OrdinalIgnoreCase) || c.Equals("Wood", System.StringComparison.OrdinalIgnoreCase)) return true;
            }
            return !string.IsNullOrWhiteSpace(materialName) && WoodMaterials != null && !WoodMaterials.IsEmpty && WoodMaterials.IsMatch(materialName);
        }
    }

    /// <summary>Huisseries (cadres, dormants) separees des menuiseries (vantaux, chassis).</summary>
    public sealed class JoinerySettings
    {
        /// <summary>Une huisserie par porte modelisee (lot Huisserie).</summary>
        [JsonPropertyName("huisseriesPortes")] public bool DoorFrames { get; set; } = true;
        /// <summary>Une huisserie (dormant) par fenetre modelisee : desactive par defaut (le chassis comprend son cadre).</summary>
        [JsonPropertyName("huisseriesFenetres")] public bool WindowFrames { get; set; }
    }

    /// <summary>
    /// Reconnaissance des materiaux de finition par leur NOM (couches des murs, sols, plafonds,
    /// toits, et peintures appliquees avec l'outil Peindre). Premiere famille qui correspond.
    /// </summary>
    public sealed class FinishSettings
    {
        [JsonPropertyName("enduit")] public PatternList Plaster { get; set; } = new PatternList(new[] { "*enduit*", "*crépi*", "*crepi*", "*plâtre*", "*platre*", "*mortier*", "*plaster*" });
        [JsonPropertyName("peinture")] public PatternList Paint { get; set; } = new PatternList(new[] { "*peinture*", "*paint*", "*badigeon*" });
        [JsonPropertyName("revetementSol")] public PatternList FloorFinish { get; set; } = new PatternList(new[] { "*carrelage*", "*carreau*", "*tile*", "*parquet*", "*granito*", "*chape*", "*revêtement*", "*revetement*", "*faïence*", "*faience*" });
        [JsonPropertyName("etancheite")] public PatternList Waterproofing { get; set; } = new PatternList(new[] { "*étanch*", "*etanch*", "*membrane*", "*bitum*", "*waterproof*" });
        [JsonPropertyName("couverture")] public PatternList Roofing { get; set; } = new PatternList(new[] { "*tôle*", "*tole*", "*bac acier*", "*bac alu*", "*tuile*", "*ardoise*", "*roofing*", "*metal deck*" });

        /// <summary>
        /// Revetement de sol MODELISE (couche d'un sol) reparti PIECE PAR PIECE : surface de chaque piece posee sur ce sol,
        /// au lieu de la surface de la couche. Les sols sans piece gardent la surface de leur couche.
        /// </summary>
        [JsonPropertyName("solsParPiece")] public bool FloorFinishByRoom { get; set; } = true;
    }

    /// <summary>
    /// Fouilles des fondations : la maquette ne modelise pas les fouilles, le volume est donc
    /// toujours ESTIME a partir de la fondation, d'une surlargeur de travail, d'un talus et de la
    /// cote du terrain naturel (niveau designe par son nom).
    /// </summary>
    public sealed class ExcavationSettings
    {
        /// <summary>Nom du niveau du terrain naturel (ex. « TN »). Absent : fouilles non calculees (quantite manquante).</summary>
        [JsonPropertyName("niveauTerrainNaturel")] public string NaturalGroundLevel { get; set; }

        /// <summary>Decalage du terrain naturel par rapport a ce niveau (m, positif vers le haut).</summary>
        [JsonPropertyName("decalageM")] public double OffsetM { get; set; }

        /// <summary>Surlargeur de travail de chaque cote de la fondation (m).</summary>
        [JsonPropertyName("surlargeurM")] public double WorkingMarginM { get; set; } = 0.30;

        /// <summary>Talus : fruit horizontal par metre de hauteur (0 = parois verticales).</summary>
        [JsonPropertyName("talusHsurV")] public double SlopeHorizontalPerVertical { get; set; }

        /// <summary>La fouille descend aussi sous le beton de proprete.</summary>
        [JsonPropertyName("inclureProprete")] public bool IncludeBlinding { get; set; } = true;

        /// <summary>Excavation des volumes enterres : volume de chaque element situe sous le terrain naturel (hors fondations).</summary>
        [JsonPropertyName("volumesEnterres")] public bool BuriedVolumes { get; set; }

        /// <summary>
        /// Fouilles des fondations (ESTIMEES, non modelisees) : desactive par defaut. Seuls le coffrage et les
        /// armatures des elements porteurs en beton arme sont estimes ; rien d'autre qui ne soit dans le modele.
        /// </summary>
        [JsonPropertyName("fouillesFondations")] public bool FoundationPits { get; set; }
    }

    /// <summary>Beton de proprete sous les fondations : face inferieure x epaisseur, avec debord.</summary>
    public sealed class GeneralEarthworkSettings
    {
        /// <summary>Decapage de terre vegetale sous l'emprise (sols du niveau le plus bas + debord).</summary>
        [JsonPropertyName("decapage")] public bool Stripping { get; set; }
        [JsonPropertyName("decapageEpaisseurM")] public double StrippingThicknessM { get; set; } = 0.20;
        [JsonPropertyName("decapageDebordM")] public double StrippingMarginM { get; set; } = 1.0;
        /// <summary>Fouille en pleine masse sous les sols situes sous le terrain naturel (sous-sols).</summary>
        [JsonPropertyName("pleineMasse")] public bool BulkExcavation { get; set; }
        /// <summary>Remblai des fouilles = fouille - beton enterre - beton de proprete.</summary>
        [JsonPropertyName("remblai")] public bool Backfill { get; set; }
        /// <summary>Evacuation des terres excedentaires, foisonnees.</summary>
        [JsonPropertyName("evacuation")] public bool SpoilRemoval { get; set; }
        [JsonPropertyName("coefficientFoisonnement")] public double BulkingFactor { get; set; } = 1.25;
        /// <summary>La terre vegetale decapee est evacuee (sinon : stockee et reutilisee sur place).</summary>
        [JsonPropertyName("evacuerTerreVegetale")] public bool RemoveTopsoil { get; set; } = true;
    }

    /// <summary>
    /// Fouilles en rigole sous les murs du niveau bas, sur tout leur trace (murs sans semelle filante
    /// modelisee). TOUJOURS ESTIMEES : largeur et profondeur sont des hypotheses.
    /// </summary>
    public sealed class WallTrenchSettings
    {
        [JsonPropertyName("actif")] public bool Enabled { get; set; }
        /// <summary>Profondeur du fond de fouille sous le terrain naturel (ou sous la base du mur sans TN), m.</summary>
        [JsonPropertyName("profondeurM")] public double DepthM { get; set; } = 0.80;
        /// <summary>Surlargeur de chaque cote du mur, m.</summary>
        [JsonPropertyName("surlargeurParCoteM")] public double SideMarginM { get; set; } = 0.20;
        /// <summary>Largeur minimale de la rigole, m.</summary>
        [JsonPropertyName("largeurMinM")] public double MinWidthM { get; set; } = 0.40;
        /// <summary>Murs porteurs seulement (faux : tous les murs du niveau bas, cloisons comprises).</summary>
        [JsonPropertyName("murPorteursSeulement")] public bool StructuralOnly { get; set; }
        /// <summary>Ne pas creuser sous un mur qui porte deja une semelle filante modelisee (sa fouille est comptee avec la semelle).</summary>
        [JsonPropertyName("exclureSiSemelleFilante")] public bool SkipWithWallFoundation { get; set; } = true;
    }

    /// <summary>Decomposition des murs, sols, toits et plafonds composites, couche par couche.</summary>
    public sealed class LayerSettings
    {
        [JsonPropertyName("actif")] public bool Enabled { get; set; } = true;
        /// <summary>Isolants (motifs sur le nom du materiau), en plus des couches de fonction « Isolation ».</summary>
        [JsonPropertyName("motifsIsolation")] public PatternList InsulationMaterials { get; set; } = new PatternList(new[]
        {
            "*isolant*", "*isolation*", "*laine*", "*polystyr*", "*polyurétha*", "*polyuretha*", "*xps*", "*insulation*", "*liège*", "*liege*"
        });
        /// <summary>Couches d'isolation vers le BOQ (article Isolation) ; faux : decomposition seulement.</summary>
        [JsonPropertyName("isolationAuDevis")] public bool InsulationToBoq { get; set; } = true;
        /// <summary>
        /// Chaque materiau de chaque couche des MURS va au BOQ (m², article « couche de mur ») quand il n'y est pas
        /// deja : l'ame (fonction Structure) est metree en maconnerie / beton, les enduits, peintures et carrelages
        /// reconnus par leur nom en finitions, les isolants en isolation, les lames d'air jamais.
        /// </summary>
        [JsonPropertyName("couchesMursAuDevis")] public bool WallLayersToBoq { get; set; } = true;
    }

    public sealed class VrdSettings
    {
        /// <summary>Classer en VRD les sols et clotures d'apres le nom de leur type (faux : seuls stationnements, plantations et site).</summary>
        [JsonPropertyName("parNomDeType")] public bool ByTypeName { get; set; } = true;
        /// <summary>Types JAMAIS classes en VRD, meme si leur nom correspond (motifs ou noms exacts).</summary>
        [JsonPropertyName("typesExclus")] public PatternList ExcludedTypes { get; set; } = new PatternList(new string[0]);
        /// <summary>Types de sols exterieurs (motifs sur le nom du type).</summary>
        [JsonPropertyName("motifsSols")] public PatternList ExteriorFloorTypes { get; set; } = new PatternList(new[]
        {
            "*voirie*", "*chaussée*", "*chaussee*", "*enrobé*", "*enrobe*", "*pavé*", "*pave*", "*trottoir*", "*parking*", "*allée*", "*allee*"
        });
        /// <summary>Types de garde-corps qui sont des clotures (motifs sur le nom du type).</summary>
        [JsonPropertyName("motifsClotures")] public PatternList FenceTypes { get; set; } = new PatternList(new[]
        {
            "*clôture*", "*cloture*", "*grillage*", "*fence*", "*portail*"
        });
    }

    public sealed class SecondWorkSettings
    {
        [JsonPropertyName("gardeCorps")] public bool Railings { get; set; } = true;
        [JsonPropertyName("gouttieresEtBandeaux")] public bool GuttersAndFascias { get; set; } = true;
        [JsonPropertyName("fauxPlafonds")] public bool Ceilings { get; set; } = true;
        [JsonPropertyName("mursRideaux")] public bool CurtainWalls { get; set; } = true;
        /// <summary>
        /// Plinthes ESTIMEES par piece (perimetre - portes) : desactive par defaut, rien n'est estime qui ne soit
        /// dans le modele. Les plinthes MODELISEES (profils en relief, familles « plinthe ») sont lues par « plinthesModelisees ».
        /// </summary>
        [JsonPropertyName("plinthes")] public bool Skirtings { get; set; }
        /// <summary>Plinthes modelisees : profils de mur (wall sweeps) et familles / types dont le nom correspond aux motifs, en ml.</summary>
        [JsonPropertyName("plinthesModelisees")] public bool ModeledSkirtings { get; set; } = true;
        [JsonPropertyName("motifsPlinthes")] public PatternList SkirtingPatterns { get; set; } =
            new PatternList(new[] { "*plinthe*", "*skirting*", "*baseboard*" });
        /// <summary>Pieces sans plinthes (motifs sur le nom de la piece).</summary>
        [JsonPropertyName("plinthesExclurePieces")] public PatternList SkirtingExcludedRooms { get; set; } =
            new PatternList(new[] { "*gaine*", "*vide*", "*shaft*", "*terrasse*", "*balcon*", "*toiture*" });
    }

    public sealed class PileSettings
    {
        /// <summary>Motifs sur le nom de famille OU de type d'une fondation.</summary>
        [JsonPropertyName("motifs")] public PatternList Patterns { get; set; } = new PatternList(new[] { "*pieu*", "*pile*", "*micropieu*" });

        /// <summary>Exclusions : semelles sur pieux, chevetres, massifs (« pile cap » contient « pile »).</summary>
        [JsonPropertyName("exclure")] public PatternList Exclude { get; set; } =
            new PatternList(new[] { "*cap*", "*chev*tre*", "*semelle*", "*massif*", "*longrine*", "*radier*" });
    }

    public sealed class SlabOnGradeSettings
    {
        /// <summary>Produire le herissonnage (m³) sous les dallages sur terre-plein.</summary>
        [JsonPropertyName("herissonnage")] public bool Hardcore { get; set; }
        [JsonPropertyName("herissonnageEpaisseurM")] public double HardcoreThicknessM { get; set; } = 0.20;
        /// <summary>Produire le film polyane (m²) sous les dallages sur terre-plein.</summary>
        [JsonPropertyName("polyane")] public bool Polythene { get; set; }

        /// <summary>
        /// Herisson et polyane MODELISES comme couches d'un sol (materiau reconnu par son nom) : herisson en m³
        /// (volume de la couche), polyane en m² (surface de la couche). Mesures, jamais estimes.
        /// </summary>
        [JsonPropertyName("motifsHerisson")] public PatternList HardcoreMaterials { get; set; } =
            new PatternList(new[] { "*hérisson*", "*herisson*", "*hardcore*", "*tout-venant*", "*tout venant*", "*pierre cassée*", "*pierres cassées*", "*moellon*" });
        [JsonPropertyName("motifsPolyane")] public PatternList PolytheneMaterials { get; set; } =
            new PatternList(new[] { "*polyane*", "*polyéthylène*", "*polyethylene*", "*film plastique*", "*pare-vapeur*", "*pare vapeur*" });

        /// <summary>Dallage sur terre-plein (type reconnu, ou sol du premier niveau) : pas d'armatures estimees par ratio.</summary>
        [JsonPropertyName("sansArmatures")] public bool NoRebarRatio { get; set; } = true;
        /// <summary>
        /// Considerer aussi comme dallages sur terre-plein les sols du niveau le plus bas (en plus des
        /// types de coffrage.typesSurTerrePlein). Hypothese signalee sur chaque quantite.
        /// </summary>
        [JsonPropertyName("niveauLePlusBas")] public bool LowestLevel { get; set; }
    }

    public sealed class BlindingSettings
    {
        /// <summary>Beton de proprete ESTIME sous les fondations : desactive par defaut (rien d'estime hors coffrage et armatures).</summary>
        [JsonPropertyName("actif")] public bool Enabled { get; set; }
        [JsonPropertyName("epaisseurM")] public double ThicknessM { get; set; } = 0.05;
        [JsonPropertyName("debordM")] public double OverhangM { get; set; } = 0.05;
    }

    /// <summary>Conventions de metre du coffrage.</summary>
    public sealed class FormworkSettings
    {
        /// <summary>
        /// Une face dont la pente sur l'horizontale est INFERIEURE a cet angle et qui regarde
        /// vers le haut n'est pas coffree (dessus de dalle, de semelle, de poutre).
        /// </summary>
        [JsonPropertyName("penteMaxDessusNonCoffreDeg")] public double MaxUncoveredTopSlopeDeg { get; set; } = 30.0;

        /// <summary>Sous-faces des fondations (sur sol ou beton de proprete) : non coffrees.</summary>
        [JsonPropertyName("exclureSousFacesFondations")] public bool ExcludeFoundationBottoms { get; set; } = true;

        /// <summary>Fondations coulees pleine fouille : leurs faces laterales ne sont pas coffrees non plus.</summary>
        [JsonPropertyName("fondationsPleineFouille")] public bool FoundationsCastAgainstSoil { get; set; }

        /// <summary>Types de sols poses sur terre-plein (motifs) : sous-face non coffree.</summary>
        [JsonPropertyName("typesSurTerrePlein")]
        public PatternList SlabOnGradeTypes { get; set; } = new PatternList(new[] { "*terre*plein*", "*dallage*" });

        /// <summary>
        /// Sols du PREMIER niveau (le plus bas portant des sols) : poses sur le terrain, seules les rives (abords)
        /// sont coffrees, jamais la sous-face. Ils sont aussi traites en dallage pour les armatures (dallages.sansArmatures).
        /// </summary>
        [JsonPropertyName("solsPremierNiveauSurTerrePlein")] public bool LowestLevelFloorsOnGrade { get; set; } = true;

        /// <summary>Deduire les surfaces en contact avec un autre element (poutre contre poteau, voile sous dalle...).</summary>
        [JsonPropertyName("deduireContacts")] public bool DeductContacts { get; set; } = true;

        /// <summary>
        /// Coffrage sur l'ossature : poteaux, poutres, dalles (et rives), fondations, escaliers, toitures-terrasses,
        /// tout element declare structurel dans Revit, et les murs STRUCTURELS (pieds-droits, voiles porteurs).
        /// Les murs non structurels (architecturaux, en blocs) ne recoivent ni coffrage ni armatures.
        /// </summary>
        [JsonPropertyName("ossatureSeulement")] public bool FrameworkOnly { get; set; } = true;

        /// <summary>Categories de l'ossature, toujours coffrees (quand l'element est en beton). Murs : selon « murs ».</summary>
        [JsonPropertyName("categoriesOssature")] public List<string> FrameworkCategories { get; set; } = new List<string>
        {
            "OST_StructuralColumns", "OST_StructuralFraming", "OST_Floors", "OST_EdgeSlab", "OST_StructuralFoundation",
            "OST_Stairs", "OST_StairsRuns", "OST_StairsLandings", "OST_Roofs"
        };
    }

    /// <summary>
    /// Murs : un mur n'est metre en beton arme (volume, coffrage, armatures) que s'il est STRUCTUREL
    /// (case « Structurel » de Revit, usage porteur, ou type reconnu : pied-droit, voile...). Un mur
    /// non structurel est un mur architectural : maconnerie de blocs de ciment creux de 15 ou de 20 cm.
    /// </summary>
    public sealed class WallSettings
    {
        /// <summary>Types de murs toujours structurels (motifs sur le nom du type).</summary>
        [JsonPropertyName("typesStructurels")]
        public PatternList StructuralTypes { get; set; } = new PatternList(new[] { "*pied*droit*", "*piedroit*", "*voile*", "*porteur*" });

        /// <summary>Mur non structurel modelise en beton : metre en maconnerie de blocs (vrai) ou en beton (faux).</summary>
        [JsonPropertyName("murNonStructurelEnMaconnerie")] public bool NonStructuralAsMasonry { get; set; } = true;

        /// <summary>Epaisseur maximale (mm) d'un mur en blocs de 15 ; au-dela : blocs de 20.</summary>
        [JsonPropertyName("epaisseurMaxBloc15Mm")] public double MaxBlock15Mm { get; set; } = 175;
    }

    /// <summary>Regles pures des murs (testables sans Revit).</summary>
    public static class WallRules
    {
        public const string StructuralParameter = "Structurel";

        /// <summary>Mur structurel : case Structurel, usage porteur / contreventement, ou type reconnu.</summary>
        public static bool IsStructural(bool structuralFlag, bool bearingUsage, string typeName, WallSettings s) =>
            structuralFlag || bearingUsage ||
            (s?.StructuralTypes != null && !s.StructuralTypes.IsEmpty && !string.IsNullOrWhiteSpace(typeName) && s.StructuralTypes.IsMatch(typeName));

        /// <summary>Blocs de ciment creux : 15 jusqu'a l'epaisseur maximale, 20 au-dela.</summary>
        public static int BlockCm(double thicknessMm, WallSettings s) => thicknessMm <= (s?.MaxBlock15Mm ?? 175) ? 15 : 20;
    }

    /// <summary>Regle pure : un element en beton recoit-il un coffrage ?</summary>
    public static class FormworkScope
    {
        /// <param name="declaredStructural">Pour un MUR : mur structurel (pied-droit, voile porteur). Ignore pour les autres categories.</param>
        public static bool IsFramework(string category, bool declaredStructural, FormworkSettings s)
        {
            if (s == null || !s.FrameworkOnly) return true;
            if (category == "OST_Walls") return declaredStructural; // pied-droit / voile porteur ; mur architectural = blocs
            return declaredStructural || (category != null && (s.FrameworkCategories ?? new List<string>()).Contains(category));
        }
    }

    /// <summary>Ratio d'armatures pour une categorie Revit (motif sur le nom BuiltInCategory).</summary>
    public sealed class RebarRatio
    {
        [JsonPropertyName("categorie")] public PatternList Category { get; set; }
        [JsonPropertyName("designation")] public string Designation { get; set; }
        [JsonPropertyName("kgParM3")] public decimal KgPerM3 { get; set; }
        [JsonPropertyName("source")] public string Source { get; set; }
        [JsonPropertyName("aValider")] public bool NeedsValidation { get; set; } = true;
    }

    /// <summary>Conventions de metre de la charpente metallique.</summary>
    public sealed class SteelSettings
    {
        [JsonPropertyName("masseVolumiqueKgM3")] public decimal DensityKgPerM3 { get; set; } = 7850m;

        /// <summary>Assemblages et boulonnerie, en part de la masse des profiles (0,10 = 10 %). 0 : pas de ligne.</summary>
        [JsonPropertyName("assemblagesPart")] public decimal ConnectionsShare { get; set; }

        [JsonPropertyName("assemblagesSource")] public string ConnectionsSource { get; set; }

        /// <summary>Reconnaitre les assemblages MODELISES (assemblages acier Revit, platines, boulons, familles d'assemblage).</summary>
        [JsonPropertyName("assemblagesModelises")] public bool ModeledConnections { get; set; } = true;

        /// <summary>Familles / types reconnus comme pieces d'assemblage (nom de famille OU de type).</summary>
        [JsonPropertyName("motifsAssemblages")] public PatternList ConnectionPatterns { get; set; } = new PatternList(new[]
        {
            "*platine*", "*gousset*", "*jarret*", "*éclisse*", "*eclisse*", "*raidisseur*", "*boulon*", "*tige*ancrage*", "*tige d'ancrage*",
            "*pied de poteau*", "*about*", "*base plate*", "*baseplate*", "*gusset*", "*haunch*", "*splice*", "*stiffener*", "*bolt*",
            "*anchor*", "*end plate*", "*connection*", "*assemblage*"
        });

        /// <summary>Categories ou chercher les familles d'assemblage par leur nom.</summary>
        [JsonPropertyName("categoriesAssemblages")] public List<string> ConnectionCategories { get; set; } = new List<string>
        {
            "OST_StructConnections", "OST_GenericModel", "OST_StructuralFraming", "OST_StructuralColumns", "OST_StructuralStiffener", "OST_SpecialityEquipment"
        };

        /// <summary>Garder l'estimation en % meme quand des assemblages sont modelises (risque de double compte). Defaut : non.</summary>
        [JsonPropertyName("garderEstimationSiModelises")] public bool KeepShareWhenModeled { get; set; }
    }

    /// <summary>
    /// Assemblages de charpente metallique : quantites modelisees et retrait de l'estimation en %
    /// (pas de double compte). Calcul pur, testable.
    /// </summary>
    public static class SteelConnectionRules
    {
        /// <summary>Pseudo-parametre « Assemblage » : oui (assemblage), boulonnerie (boulons, tiges, goujons), piece (platine, soudure...).</summary>
        public const string Parameter = "Assemblage";
        public const string Connection = "oui";
        public const string Fastener = "boulonnerie";
        public const string Part = "piece";
        /// <summary>Elements relies a un assemblage (ElementId separes par « , »), quand Revit le sait.</summary>
        public const string ConnectedParameter = "Relie";
        public const string ShareMethod = "SHARE_OF_STEEL_MASS";

        public static bool IsModeled(ElementQuantity q) =>
            q.Parameters != null && q.Parameters.ContainsKey(Parameter);

        /// <summary>
        /// Retire les estimations « % de la masse » quand les assemblages sont modelises :
        /// - profile relie a un assemblage acier Revit : estimation retiree pour ce profile ;
        /// - document avec des assemblages modelises sans lien connu (familles, platines...) : toutes
        ///   les estimations de ce document sont retirees (les assemblages y sont modelises).
        /// Retourne le nombre d'estimations retirees.
        /// </summary>
        public static int Reconcile(List<ElementQuantity> quantities, SteelSettings settings, List<BoqIssue> notes)
        {
            if (quantities == null || settings == null || settings.KeepShareWhenModeled) return 0;
            var modeled = quantities.Where(IsModeled).ToList();
            if (modeled.Count == 0) return 0;
            var linked = new HashSet<string>(StringComparer.Ordinal);
            var docsWithoutLinks = new HashSet<string>(StringComparer.Ordinal);
            foreach (ElementQuantity q in modeled)
            {
                string doc = q.SourceDocument ?? string.Empty;
                if (q.Parameters.TryGetValue(ConnectedParameter, out string ids) && !string.IsNullOrWhiteSpace(ids))
                {
                    foreach (string id in ids.Split(new[] { ',' }, StringSplitOptions.RemoveEmptyEntries)) linked.Add(doc + "|" + id.Trim());
                }
                else
                {
                    docsWithoutLinks.Add(doc);
                }
            }
            int removed = quantities.RemoveAll(q => q.Kind == QuantityKinds.SteelConnections && q.MethodCode == ShareMethod &&
                (docsWithoutLinks.Contains(q.SourceDocument ?? string.Empty) ||
                 linked.Contains((q.SourceDocument ?? string.Empty) + "|" + q.ElementId.ToString(System.Globalization.CultureInfo.InvariantCulture))));
            if (removed > 0)
            {
                notes?.Add(new BoqIssue(IssueSeverity.Info, "ASSEMBLAGES_MODELISES",
                    modeled.Count + " assemblage(s) / pièce(s) d'assemblage modélisé(s) reconnu(s) : l'estimation « % de la masse » est retirée pour " +
                    removed + " profilé(s) (pas de double compte)."));
            }
            return removed;
        }
    }
}

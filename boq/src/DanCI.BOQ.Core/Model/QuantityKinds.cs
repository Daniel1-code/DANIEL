namespace DanCI.BOQ.Core.Model
{
    /// <summary>
    /// Nature d'une quantite. Un meme element produit plusieurs quantites (un poteau donne un
    /// volume de beton, une surface de coffrage, une masse d'armatures) : les regles de mapping
    /// les distinguent par leur nature, jamais par leur seule categorie Revit.
    /// Les regles peuvent utiliser d'autres valeurs ; celles-ci sont celles que produit
    /// l'adaptateur Revit (un avertissement signale une nature inconnue dans une regle).
    /// </summary>
    public static class QuantityKinds
    {
        public const string Excavation = "Terrassement";
        public const string BlindingConcrete = "BetonProprete";
        public const string ConcreteVolume = "VolumeBeton";
        public const string Formwork = "Coffrage";
        public const string Reinforcement = "Armature";
        public const string StructuralSteel = "AcierCharpente";
        public const string SteelConnections = "AssemblagesAcier";
        public const string Masonry = "Maconnerie";
        public const string Plaster = "Enduit";
        public const string Paint = "Peinture";
        public const string FloorFinish = "RevetementSol";
        public const string Waterproofing = "Etancheite";
        public const string Roofing = "Couverture";
        public const string Count = "Comptage";
        public const string Length = "Longueur";
        public const string Volume = "Volume";
        /// <summary>Decapage de terre vegetale (m²).</summary>
        public const string Stripping = "Decapage";
        /// <summary>Fouille en pleine masse sous un sous-sol ou une plateforme (m³ en place).</summary>
        public const string BulkExcavation = "PleineMasse";
        /// <summary>Remblai des fouilles (m³ compacte).</summary>
        public const string Backfill = "Remblai";
        /// <summary>Evacuation des terres excedentaires (m³ foisonne).</summary>
        public const string SpoilRemoval = "Evacuation";
        /// <summary>Surface d'un ouvrage (faux-plafond, mur-rideau...), m².</summary>
        public const string Area = "Surface";
        /// <summary>Herisson (pierres cassees) sous dallage sur terre-plein, m³ (epaisseur hypothese).</summary>
        public const string Hardcore = "Herissonnage";
        /// <summary>Film polyane sous dallage sur terre-plein, m².</summary>
        public const string Polythene = "Polyane";

        /// <summary>Couche d'un mur, sol, toit ou plafond composite (decomposition par materiau), m³ ; informatif, hors BOQ.</summary>
        public const string Layer = "Couche";
        /// <summary>Couche isolante (fonction Isolation ou materiau isolant), m².</summary>
        public const string Insulation = "Isolation";
        /// <summary>Couche d'un mur qui n'est ni l'ame, ni une finition reconnue, ni un isolant (parement, plaque, mortier...), m².</summary>
        public const string WallLayer = "CoucheMur";
        /// <summary>Bois de charpente modelise (poutres, poteaux, fermes, couches bois des toits), m³.</summary>
        public const string Timber = "BoisCharpente";
        /// <summary>Huisserie (cadre, dormant) d'une porte ou d'une fenetre modelisee, U.</summary>
        public const string DoorFrame = "Huisserie";

        public static readonly string[] All =
        {
            Excavation, BlindingConcrete, ConcreteVolume, Formwork, Reinforcement, StructuralSteel,
            SteelConnections, Masonry, Plaster, Paint, FloorFinish, Waterproofing, Roofing, Count,
            Length, Volume, Hardcore, Polythene, Area, Stripping, BulkExcavation, Backfill, SpoilRemoval, Insulation, WallLayer, Timber, DoorFrame
        };
    }
}

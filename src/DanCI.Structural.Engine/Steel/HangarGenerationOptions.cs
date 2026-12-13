namespace DanCI.Structural.Engine.Steel
{
    /// <summary>Ce que la couche Revit doit creer a partir d'un hangar dimensionne.</summary>
    public sealed class HangarGenerationOptions
    {
        public bool CreateGrids { get; set; } = true;
        public bool CreateFrames { get; set; } = true;
        public bool CreatePurlins { get; set; } = true;
        public bool CreateSideRails { get; set; } = true;
        public bool CreateGablePosts { get; set; } = true;
        public bool CreateBracing { get; set; } = true;
        public bool CreateFootings { get; set; } = true;

        /// <summary>Pieds de poteaux : famille parametrique DanCI generee et posee sous chaque poteau.</summary>
        public bool CreateColumnBases { get; set; } = true;

        /// <summary>Jarrets boulonnes : famille parametrique DanCI generee et posee a chaque angle.</summary>
        public bool CreateEavesJoints { get; set; } = true;

        /// <summary>Faitages boulonnes : famille parametrique DanCI generee et posee au faitage de chaque portique.</summary>
        public bool CreateApexJoints { get; set; } = true;

        /// <summary>Echantignolles : famille parametrique DanCI generee et posee a chaque croisement panne-traverse.</summary>
        public bool CreatePurlinCleats { get; set; } = true;

        /// <summary>Type de semelle isolee a placer (« Famille : Type ») ; null = aucun.</summary>
        public string FootingType { get; set; }

        /// <summary>Profondeur du dessus de semelle sous le niveau de reference (mm).</summary>
        public double FootingTopDepthMm { get; set; } = 0;

        public HangarGenerationOptions Clone() => (HangarGenerationOptions)MemberwiseClone();
    }
}

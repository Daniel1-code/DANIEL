using System.Collections.Generic;
using System.Linq;
using System.Text.Json.Serialization;

namespace DanCI.BOQ.Core.Extraction
{
    /// <summary>
    /// Reglages du metre propres a un projet (Parametres du projet > Reglages du metre). Chaque
    /// valeur absente (null) garde celle de l'installation (config\extraction.json). Ils agissent
    /// a l'EXTRACTION : une nouvelle analyse est necessaire pour les voir.
    /// </summary>
    public sealed class ProjectExtraction
    {
        /// <summary>
        /// Version des reglages enregistres. 2 (0.117.0) : « rien n'est estime hors coffrage et armatures ».
        /// Les reglages enregistres AVANT (sans version) recopiaient toutes les cases « estimer » cochees par defaut :
        /// ces cases-la sont ignorees (valeurs de l'installation), les autres reglages du projet sont gardes.
        /// </summary>
        public const int CurrentVersion = 2;
        [JsonPropertyName("version")] public int? Version { get; set; }

        /// <summary>Vrai apres ApplyTo si des cases « estimer » d'un ancien enregistrement ont ete ignorees.</summary>
        [JsonIgnore] public bool LegacyEstimatesIgnored { get; private set; }

        [JsonPropertyName("niveauTerrainNaturel")] public string NaturalGroundLevel { get; set; }
        [JsonPropertyName("decalageTerrainNaturelM")] public double? NaturalGroundOffsetM { get; set; }
        [JsonPropertyName("coefficientFoisonnement")] public double? BulkingFactor { get; set; }
        [JsonPropertyName("decapage")] public bool? Stripping { get; set; }
        [JsonPropertyName("decapageEpaisseurM")] public double? StrippingThicknessM { get; set; }
        [JsonPropertyName("pleineMasse")] public bool? BulkExcavation { get; set; }
        [JsonPropertyName("herissonnageEpaisseurM")] public double? HardcoreThicknessM { get; set; }
        /// <summary>Fouilles en rigole sous les murs du premier niveau : activees, profondeur et surlargeur par cote (m).</summary>
        [JsonPropertyName("fouillesSousMurs")] public bool? WallTrenches { get; set; }
        [JsonPropertyName("fouillesSousMursProfondeurM")] public double? WallTrenchDepthM { get; set; }
        [JsonPropertyName("fouillesSousMursSurlargeurM")] public double? WallTrenchMarginM { get; set; }
        [JsonPropertyName("volumesEnterres")] public bool? BuriedVolumes { get; set; }
        [JsonPropertyName("dallagesNiveauLePlusBas")] public bool? SlabsOnLowestLevel { get; set; }
        [JsonPropertyName("gardeCorps")] public bool? Railings { get; set; }
        [JsonPropertyName("gouttieresEtBandeaux")] public bool? GuttersAndFascias { get; set; }
        [JsonPropertyName("fauxPlafonds")] public bool? Ceilings { get; set; }
        [JsonPropertyName("mursRideaux")] public bool? CurtainWalls { get; set; }
        [JsonPropertyName("plinthes")] public bool? Skirtings { get; set; }
        [JsonPropertyName("vrdParNomDeType")] public bool? VrdByTypeName { get; set; }
        /// <summary>Types jamais VRD, separes par « ; » (noms exacts ou motifs avec *).</summary>
        [JsonPropertyName("vrdTypesExclus")] public string VrdExcludedTypes { get; set; }
        /// <summary>Coffrage seulement sur l'ossature et les elements structurels.</summary>
        [JsonPropertyName("coffrageOssatureSeulement")] public bool? FormworkFrameworkOnly { get; set; }
        /// <summary>Finitions estimees (carrelage, enduits, peinture, faience) quand la maquette ne les modelise pas.</summary>
        [JsonPropertyName("finitionsEstimees")] public bool? EstimatedFinishes { get; set; }
        [JsonPropertyName("faienceHauteurM")] public double? WallTilingHeightM { get; set; }
        /// <summary>Ratios d'armatures (kg/m³) par designation (« poteaux », « poutres »...), pour ce projet.</summary>
        [JsonPropertyName("ratiosArmatures")] public Dictionary<string, decimal> RebarRatios { get; set; }

        /// <summary>Applique les valeurs renseignees sur les reglages de l'installation (modifies en place).</summary>
        public void ApplyTo(ExtractionSettings s)
        {
            if (s == null) return;
            s.Excavation = s.Excavation ?? new ExcavationSettings();
            s.GeneralEarthworks = s.GeneralEarthworks ?? new GeneralEarthworkSettings();
            s.SlabsOnGrade = s.SlabsOnGrade ?? new SlabOnGradeSettings();
            s.SecondWork = s.SecondWork ?? new SecondWorkSettings();
            bool current = (Version ?? 0) >= CurrentVersion;
            LegacyEstimatesIgnored = !current && (Stripping == true || BulkExcavation == true || WallTrenches == true || BuriedVolumes == true ||
                                                  Skirtings == true || EstimatedFinishes == true);
            if (NaturalGroundLevel != null) s.Excavation.NaturalGroundLevel = NaturalGroundLevel.Length == 0 ? null : NaturalGroundLevel;
            if (NaturalGroundOffsetM.HasValue) s.Excavation.OffsetM = NaturalGroundOffsetM.Value;
            if (BulkingFactor.HasValue) s.GeneralEarthworks.BulkingFactor = BulkingFactor.Value;
            if (current && Stripping.HasValue) s.GeneralEarthworks.Stripping = Stripping.Value;
            if (StrippingThicknessM.HasValue) s.GeneralEarthworks.StrippingThicknessM = StrippingThicknessM.Value;
            if (current && BulkExcavation.HasValue) s.GeneralEarthworks.BulkExcavation = BulkExcavation.Value;
            if (HardcoreThicknessM.HasValue) s.SlabsOnGrade.HardcoreThicknessM = HardcoreThicknessM.Value;
            s.WallTrenches = s.WallTrenches ?? new WallTrenchSettings();
            if (current && WallTrenches.HasValue) s.WallTrenches.Enabled = WallTrenches.Value;
            if (current && BuriedVolumes.HasValue) s.Excavation.BuriedVolumes = BuriedVolumes.Value;
            if (WallTrenchDepthM.HasValue && WallTrenchDepthM.Value > 0) s.WallTrenches.DepthM = WallTrenchDepthM.Value;
            if (WallTrenchMarginM.HasValue && WallTrenchMarginM.Value >= 0) s.WallTrenches.SideMarginM = WallTrenchMarginM.Value;
            if (SlabsOnLowestLevel.HasValue) s.SlabsOnGrade.LowestLevel = SlabsOnLowestLevel.Value;
            if (Railings.HasValue) s.SecondWork.Railings = Railings.Value;
            if (GuttersAndFascias.HasValue) s.SecondWork.GuttersAndFascias = GuttersAndFascias.Value;
            if (Ceilings.HasValue) s.SecondWork.Ceilings = Ceilings.Value;
            if (CurtainWalls.HasValue) s.SecondWork.CurtainWalls = CurtainWalls.Value;
            if (current && Skirtings.HasValue) s.SecondWork.Skirtings = Skirtings.Value;
            s.Vrd = s.Vrd ?? new VrdSettings();
            if (VrdByTypeName.HasValue) s.Vrd.ByTypeName = VrdByTypeName.Value;
            s.Formwork = s.Formwork ?? new FormworkSettings();
            if (FormworkFrameworkOnly.HasValue) s.Formwork.FrameworkOnly = FormworkFrameworkOnly.Value;
            s.EstimatedFinishes = s.EstimatedFinishes ?? new EstimatedFinishSettings();
            if (current && EstimatedFinishes.HasValue) s.EstimatedFinishes.Enabled = EstimatedFinishes.Value;
            if (WallTilingHeightM.HasValue && WallTilingHeightM.Value >= 0) s.EstimatedFinishes.WallTilingHeightM = WallTilingHeightM.Value;
            if (RebarRatios != null)
            {
                foreach (RebarRatio r in s.RebarRatios ?? new List<RebarRatio>())
                {
                    if (r.Designation != null && RebarRatios.TryGetValue(r.Designation, out decimal kg) && kg >= 0) r.KgPerM3 = kg;
                }
            }
            if (VrdExcludedTypes != null) s.Vrd.ExcludedTypes = new DanCI.BOQ.Core.Rules.PatternList(SplitTypes(VrdExcludedTypes));
        }

        /// <summary>Saisie de depart : les valeurs de l'installation.</summary>
        public static ProjectExtraction From(ExtractionSettings s)
        {
            s = s ?? new ExtractionSettings();
            return new ProjectExtraction
            {
                Version = CurrentVersion,
                NaturalGroundLevel = s.Excavation?.NaturalGroundLevel ?? string.Empty,
                NaturalGroundOffsetM = s.Excavation?.OffsetM ?? 0,
                BulkingFactor = s.GeneralEarthworks?.BulkingFactor ?? 1.25,
                Stripping = s.GeneralEarthworks?.Stripping ?? false,
                StrippingThicknessM = s.GeneralEarthworks?.StrippingThicknessM ?? 0.20,
                BulkExcavation = s.GeneralEarthworks?.BulkExcavation ?? false,
                HardcoreThicknessM = s.SlabsOnGrade?.HardcoreThicknessM ?? 0.20,
                WallTrenches = s.WallTrenches?.Enabled ?? false,
                BuriedVolumes = s.Excavation?.BuriedVolumes ?? false,
                WallTrenchDepthM = s.WallTrenches?.DepthM ?? 0.80,
                WallTrenchMarginM = s.WallTrenches?.SideMarginM ?? 0.20,
                SlabsOnLowestLevel = s.SlabsOnGrade?.LowestLevel ?? false,
                Railings = s.SecondWork?.Railings ?? true,
                GuttersAndFascias = s.SecondWork?.GuttersAndFascias ?? true,
                Ceilings = s.SecondWork?.Ceilings ?? true,
                CurtainWalls = s.SecondWork?.CurtainWalls ?? true,
                Skirtings = s.SecondWork?.Skirtings ?? false,
                VrdByTypeName = s.Vrd?.ByTypeName ?? true,
                FormworkFrameworkOnly = s.Formwork?.FrameworkOnly ?? true,
                EstimatedFinishes = s.EstimatedFinishes?.Enabled ?? false,
                WallTilingHeightM = s.EstimatedFinishes?.WallTilingHeightM ?? 2.10,
                RebarRatios = (s.RebarRatios ?? new List<RebarRatio>()).Where(r => !string.IsNullOrEmpty(r.Designation))
                    .GroupBy(r => r.Designation).ToDictionary(g => g.Key, g => g.First().KgPerM3),
                VrdExcludedTypes = string.Join("; ", s.Vrd?.ExcludedTypes?.Items.Select(i => i.Pattern) ?? Enumerable.Empty<string>())
            };
        }

        /// <summary>« A; B ;C » vers la liste des noms (vides ignores).</summary>
        public static IEnumerable<string> SplitTypes(string text) =>
            (text ?? string.Empty).Split(';').Select(t => t.Trim()).Where(t => t.Length > 0).Distinct();
    }
}

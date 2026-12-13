using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using DanCI.BOQ.Core.Materials;
using DanCI.BOQ.Core.Model;

namespace DanCI.BOQ.Core.Carbon
{
    /// <summary>
    /// Facteur d'emission d'un ouvrage (carbone « intrinseque » des materiaux, modules A1-A3 :
    /// extraction, transport a l'usine, fabrication). Exprime dans l'UNITE DU METRE (m³, m², kg…).
    /// </summary>
    public sealed class CarbonFactor
    {
        /// <summary>Identifiant court (BETON, ACIER_HA…), unique.</summary>
        public string Key { get; set; }
        public string Designation { get; set; }
        /// <summary>Natures du metre (QuantityKinds), separees par « ; ». Vide = par codes d'articles seulement.</summary>
        public string Natures { get; set; }
        /// <summary>Codes d'articles du BOQ (prioritaires sur les natures), separes par « ; ».</summary>
        public string Articles { get; set; }
        /// <summary>Mot-cle cherche dans le materiau, le type ou la designation (vide = tous).</summary>
        public string Keyword { get; set; }
        /// <summary>Symbole de l'unite du metre (m³, m², kg, ml, U).</summary>
        public string Unit { get; set; }
        /// <summary>kg CO2e par unite ; null = facteur a renseigner.</summary>
        public decimal? KgPerUnit { get; set; }
        /// <summary>Vrai : ouvrage volontairement hors du bilan (terrassement, coffrage reemploye…).</summary>
        public bool OutOfScope { get; set; }
        /// <summary>Calcul du facteur en clair : rien n'est cache.</summary>
        public string Calculation { get; set; }
        public string Source { get; set; }
        /// <summary>Coche par l'utilisateur apres verification sur la base officielle ou la FDES.</summary>
        public bool Verified { get; set; }

        /// <summary>
        /// 0.243.0 : energie grise (energie primaire totale de fabrication, A1-A3) en MJ par unite du metre ;
        /// null = a renseigner (aucune valeur de depart : a prendre dans la FDES, indicateur « utilisation totale
        /// des ressources d'energie primaire », ou dans la base ICE).
        /// </summary>
        public decimal? MjPerUnit { get; set; }
        public string EnergySource { get; set; }
        public bool EnergyVerified { get; set; }

        public IEnumerable<string> NatureList => Split(Natures);
        public IEnumerable<string> ArticleList => Split(Articles);

        internal static IEnumerable<string> Split(string s) =>
            (s ?? string.Empty).Split(new[] { ';', ',' }, StringSplitOptions.RemoveEmptyEntries).Select(x => x.Trim()).Where(x => x.Length > 0);
    }

    /// <summary>
    /// Facteurs de DEPART, derives de valeurs generiques de la base ICE (Inventory of Carbon and Energy,
    /// Circular Ecology / Universite de Bath) et des dosages de config\materiaux.json. Ce sont des valeurs
    /// INDICATIVES, toutes marquees « non verifiees » : a confirmer sur la base ICE officielle, ou a
    /// remplacer par les FDES / fiches de vos fournisseurs dans le modele Excel des facteurs.
    /// </summary>
    public static class CarbonDefaults
    {
        public const string IceSource = "ICE (Circular Ecology / Univ. de Bath), valeur générique indicative, à vérifier sur la base officielle";

        // Valeurs de base, kg CO2e par kg de materiau (A1-A3).
        public const decimal CementCemI = 0.912m;
        public const decimal Aggregate = 0.0052m;
        public const decimal Rebar = 1.99m;
        public const decimal SectionSteel = 1.55m;
        public const decimal CeramicTile = 0.78m;
        public const decimal Polyethylene = 2.54m;
        public const decimal Paint = 2.91m;
        public const decimal Softwood = 0.263m;

        // Hypotheses de conversion (a verifier, modifiables dans le modele Excel).
        public const decimal AggregateBulkDensity = 1600m;   // kg/m³ de sable ou de gravier en vrac
        public const decimal HardcoreDensity = 1700m;        // kg/m³ de herisson compacte
        public const decimal CementPerBlockKg = 1.4m;        // environ un sac de 50 kg pour 35 blocs
        public const decimal AggregatePerBlockKg = 15m;
        public const decimal TileKgPerM2 = 20m;
        public const decimal PolytheneKgPerM2 = 0.14m;       // film de 150 µm
        public const decimal PaintKgPerL = 1.3m;
        public const decimal SoftwoodDensity = 500m;

        private static readonly CultureInfo Fr = CultureInfo.GetCultureInfo("fr-FR");

        public static List<CarbonFactor> Build(MaterialSettings s)
        {
            s = s ?? new MaterialSettings();
            ConcreteMix concrete = s.Concretes?.FirstOrDefault() ?? new ConcreteMix { CementKg = 350m, SandM3 = 0.43m, GravelM3 = 0.83m };
            ConcreteMix blinding = s.Blinding ?? new ConcreteMix { CementKg = 150m, SandM3 = 0.45m, GravelM3 = 0.85m };
            MortarMix plaster = s.PlasterMortar ?? new MortarMix { CementKg = 400m, SandM3 = 1.1m };
            MortarMix laying = s.LayingMortar ?? new MortarMix { CementKg = 300m, SandM3 = 1.1m };

            var list = new List<CarbonFactor>
            {
                Concrete("BETON", "Béton armé ou non (" + N(concrete.CementKg) + " kg de ciment/m³)", QuantityKinds.ConcreteVolume, concrete),
                Concrete("BETON_PROPRETE", "Béton de propreté (" + N(blinding.CementKg) + " kg de ciment/m³)", QuantityKinds.BlindingConcrete, blinding),
                new CarbonFactor
                {
                    Key = "ACIER_HA", Designation = "Acier d'armature (barres HA, treillis)", Natures = QuantityKinds.Reinforcement, Unit = "kg",
                    KgPerUnit = Rebar, Calculation = N(Rebar) + " kg CO2e/kg (moyenne mondiale)", Source = IceSource
                },
                new CarbonFactor
                {
                    Key = "ACIER_CHARPENTE", Designation = "Acier de charpente et assemblages (profilés)",
                    Natures = QuantityKinds.StructuralSteel + ";" + QuantityKinds.SteelConnections, Unit = "kg",
                    KgPerUnit = SectionSteel, Calculation = N(SectionSteel) + " kg CO2e/kg (moyenne mondiale)", Source = IceSource
                }
            };

            decimal mortarPerM3 = Mortar(laying);
            decimal block = CementPerBlockKg * CementCemI + AggregatePerBlockKg * Aggregate;
            decimal masonry = s.BlocksPerM2 * block + s.LayingMortarM3PerM2 * mortarPerM3;
            list.Add(new CarbonFactor
            {
                Key = "MACONNERIE", Designation = "Maçonnerie de blocs de ciment, mortier de pose compris", Natures = QuantityKinds.Masonry, Unit = "m²",
                KgPerUnit = R(masonry),
                Calculation = N(s.BlocksPerM2) + " blocs/m² × (" + N(CementPerBlockKg) + " kg ciment × " + N(CementCemI) + " + " + N(AggregatePerBlockKg) +
                              " kg granulats × " + N(Aggregate) + ") + " + N(s.LayingMortarM3PerM2) + " m³ de mortier × " + N(R(mortarPerM3)) + " kg CO2e/m³",
                Source = IceSource + " ; ciment par bloc : hypothèse DanCI"
            });

            decimal plasterPerM3 = Mortar(plaster);
            list.Add(new CarbonFactor
            {
                Key = "ENDUIT", Designation = "Enduit au mortier de ciment (" + N(s.PlasterThicknessM * 1000m) + " mm)", Natures = QuantityKinds.Plaster, Unit = "m²",
                KgPerUnit = R(s.PlasterThicknessM * plasterPerM3),
                Calculation = N(s.PlasterThicknessM) + " m³/m² × (" + N(plaster.CementKg) + " kg ciment × " + N(CementCemI) + " + " + N(plaster.SandM3) +
                              " m³ sable × " + N(AggregateBulkDensity) + " kg/m³ × " + N(Aggregate) + ")",
                Source = IceSource
            });

            if (s.PaintCoverageM2PerL > 0m)
            {
                decimal kgPerM2 = s.PaintCoats / s.PaintCoverageM2PerL * PaintKgPerL;
                list.Add(new CarbonFactor
                {
                    Key = "PEINTURE", Designation = "Peinture (" + N(s.PaintCoats) + " couches)", Natures = QuantityKinds.Paint, Unit = "m²",
                    KgPerUnit = R(kgPerM2 * Paint),
                    Calculation = N(s.PaintCoats) + " couches ÷ " + N(s.PaintCoverageM2PerL) + " m²/L × " + N(PaintKgPerL) + " kg/L × " + N(Paint) + " kg CO2e/kg",
                    Source = IceSource
                });
            }

            list.Add(new CarbonFactor
            {
                Key = "CARRELAGE", Designation = "Carrelage céramique", Natures = QuantityKinds.FloorFinish + ";" + QuantityKinds.Layer + ";" + QuantityKinds.WallLayer,
                Keyword = "carrel", Unit = "m²", KgPerUnit = R(TileKgPerM2 * CeramicTile),
                Calculation = N(TileKgPerM2) + " kg/m² × " + N(CeramicTile) + " kg CO2e/kg (colle non comprise)", Source = IceSource
            });
            list.Add(new CarbonFactor
            {
                Key = "HERISSON", Designation = "Hérissonnage en pierres ou gravier", Natures = QuantityKinds.Hardcore, Unit = "m³",
                KgPerUnit = R(HardcoreDensity * Aggregate), Calculation = N(HardcoreDensity) + " kg/m³ × " + N(Aggregate) + " kg CO2e/kg", Source = IceSource
            });
            list.Add(new CarbonFactor
            {
                Key = "POLYANE", Designation = "Film polyéthylène (polyane)", Natures = QuantityKinds.Polythene, Unit = "m²",
                KgPerUnit = R(PolytheneKgPerM2 * Polyethylene), Calculation = N(PolytheneKgPerM2) + " kg/m² × " + N(Polyethylene) + " kg CO2e/kg", Source = IceSource
            });
            list.Add(new CarbonFactor
            {
                Key = "BOIS", Designation = "Bois de charpente (résineux)", Natures = QuantityKinds.Timber, Unit = "m³",
                KgPerUnit = R(SoftwoodDensity * Softwood),
                Calculation = N(SoftwoodDensity) + " kg/m³ × " + N(Softwood) + " kg CO2e/kg (stockage de carbone biogénique non déduit)", Source = IceSource
            });

            // Hors perimetre : pas de materiau fabrique (engins, main-d'oeuvre) ou materiel reemploye.
            list.Add(new CarbonFactor
            {
                Key = "HORS_TERRASSEMENT", Designation = "Terrassements, remblais, évacuations (énergie des engins, hors matériaux A1-A3)",
                Natures = string.Join(";", QuantityKinds.Excavation, QuantityKinds.BulkExcavation, QuantityKinds.Backfill, QuantityKinds.Stripping, QuantityKinds.SpoilRemoval),
                OutOfScope = true, Calculation = "Non compté : le bilan A1-A3 ne couvre que la fabrication des matériaux.", Source = "Choix de méthode DanCI"
            });
            list.Add(new CarbonFactor
            {
                Key = "HORS_COFFRAGE", Designation = "Coffrages (matériel réemployé)", Natures = QuantityKinds.Formwork, OutOfScope = true,
                Calculation = "Non compté : panneaux réemployés, part par chantier faible et très variable.", Source = "Choix de méthode DanCI"
            });
            return list;
        }

        private static CarbonFactor Concrete(string key, string designation, string nature, ConcreteMix mix)
        {
            decimal aggregates = (mix.SandM3 + mix.GravelM3) * AggregateBulkDensity;
            return new CarbonFactor
            {
                Key = key, Designation = designation, Natures = nature, Unit = "m³",
                KgPerUnit = R(mix.CementKg * CementCemI + aggregates * Aggregate),
                Calculation = N(mix.CementKg) + " kg ciment CEM I × " + N(CementCemI) + " + (" + N(mix.SandM3) + " + " + N(mix.GravelM3) + ") m³ granulats × " +
                              N(AggregateBulkDensity) + " kg/m³ × " + N(Aggregate) + " (acier compté à part)",
                Source = IceSource + " ; dosage de config\\materiaux.json"
            };
        }

        private static decimal Mortar(MortarMix m) => m.CementKg * CementCemI + m.SandM3 * AggregateBulkDensity * Aggregate;

        private static decimal R(decimal v) => Math.Round(v, 3, MidpointRounding.AwayFromZero);

        private static string N(decimal v) => v.ToString("#,##0.####", Fr);
    }
}

using System;
using System.Collections.Generic;
using System.Linq;
using DanCI.BOQ.Core.Licensing;

namespace DanCI.Studio.Common
{
    /// <summary>Etat d'avancement d'une extension du Studio.</summary>
    public enum ModuleStatus
    {
        /// <summary>Pas encore commencee.</summary>
        Planned,
        /// <summary>En cours de developpement : premiere version livree, non encore validee dans Revit.</summary>
        InProgress,
        /// <summary>Validee dans Revit sur des maquettes reelles.</summary>
        Available
    }

    /// <summary>Une extension de DanCI Studio.</summary>
    public sealed class StudioModule
    {
        public StudioModule(string number, string code, string name, string nameFr, string folder, int wave, ModuleStatus status, string summaryFr)
        {
            Number = number;
            Code = code;
            Name = name;
            NameFr = nameFr;
            Folder = folder;
            Wave = wave;
            Status = status;
            SummaryFr = summaryFr;
        }

        /// <summary>Numero a deux chiffres : « 06 ».</summary>
        public string Number { get; }
        /// <summary>Code court, stable : « change-tracker ».</summary>
        public string Code { get; }
        /// <summary>Nom commercial : « Change Tracker ».</summary>
        public string Name { get; }
        /// <summary>Nom en francais simple : « Suivi des modifications ».</summary>
        public string NameFr { get; }
        /// <summary>Dossier de l'extension (installation, licence, journal) : « ChangeTracker ».</summary>
        public string Folder { get; }
        /// <summary>Vague de developpement conseillee (1, 2 ou 3).</summary>
        public int Wave { get; }
        public ModuleStatus Status { get; }
        public string SummaryFr { get; }

        /// <summary>Nom signe dans la licence : « DanCI Studio — 06 Change Tracker ». Ne doit jamais changer.</summary>
        public string Product => LicenseProducts.Studio(Number, Name);

        /// <summary>Produits dont la licence ouvre cette extension : la sienne et le pack complet.</summary>
        public IReadOnlyList<string> AcceptedProducts => new[] { Product, LicenseProducts.StudioPack };

        public override string ToString() => Number + " " + Name;
    }

    /// <summary>
    /// Les 10 extensions de DanCI Studio. L'ordre de developpement conseille est donne par <see cref="StudioModule.Wave"/>
    /// puis par <see cref="DevelopmentOrder"/> : une extension terminee avant de commencer la suivante.
    /// </summary>
    public static class StudioCatalog
    {
        public static readonly StudioModule BimDoctor = new StudioModule("01", "bim-doctor", "BIM Doctor", "Audit et correction des maquettes", "BimDoctor", 1, ModuleStatus.InProgress,
            "Doublons, éléments mal connectés, paramètres manquants, incohérences, conformité à la charte BIM.");
        public static readonly StudioModule AutoDocumentation = new StudioModule("02", "auto-documentation", "Auto Documentation", "Plans automatiques", "AutoDocumentation", 2, ModuleStatus.Planned,
            "Cotations, coupes, élévations, annotations, détails, mise en page et export, avec gabarits réglables.");
        public static readonly StudioModule Planning = new StudioModule("03", "bim-planning", "BIM Planning 4D & 5D", "Planning et suivi financier", "Planning", 2, ModuleStatus.InProgress,
            "Planning depuis la maquette, ressources, simulation, suivi financier, prévu / réel (repris de DanCI BOQ).");
        public static readonly StudioModule Coordination = new StudioModule("04", "smart-coordination", "Smart Coordination", "Coordination des corps d'état", "Coordination", 2, ModuleStatus.Planned,
            "Conflits architecture / structure / MEP, réservations automatiques pour les réseaux.");
        public static readonly StudioModule StructuralDetailing = new StudioModule("05", "structural-detailing", "Structural Detailing", "Détails de structure", "StructuralDetailing", 3, ModuleStatus.Planned,
            "Ferraillage, coffrage, assemblages, nomenclatures d'armatures (règles à faire valider par un ingénieur).");
        public static readonly StudioModule ChangeTracker = new StudioModule("06", "change-tracker", "Change Tracker", "Suivi des modifications", "ChangeTracker", 1, ModuleStatus.InProgress,
            "Comparaison de deux versions d'une maquette (ajouts, suppressions, modifications) et coût de l'écart avec les prix du BOQ.");
        public static readonly StudioModule FamilyGenerator = new StudioModule("07", "family-generator", "Family Generator", "Générateur de familles", "FamilyGenerator", 3, ModuleStatus.Planned,
            "Familles paramétriques à partir de tableaux de dimensions, puis de texte ou de fiches fabricants.");
        public static readonly StudioModule EnergyCarbon = new StudioModule("08", "energy-carbon", "Energy & Carbon", "Énergie et carbone", "EnergyCarbon", 3, ModuleStatus.Planned,
            "Énergie, carbone des matériaux, besoins thermiques, photovoltaïque, comparaison de variantes (climat chaud sec ou humide).");
        public static readonly StudioModule FacilityManagement = new StudioModule("09", "facility-management", "Facility Management", "Exploitation et maintenance", "FacilityManagement", 3, ModuleStatus.Planned,
            "Maquette vers base d'exploitation : équipements, maintenance, garanties, durée de vie ; export Excel ou COBie d'abord.");
        public static readonly StudioModule RegulatoryChecker = new StudioModule("10", "regulatory-checker", "Regulatory Checker", "Aide à la vérification réglementaire", "RegulatoryChecker", 3, ModuleStatus.Planned,
            "Accessibilité, évacuation, surfaces minimales, circulations, escaliers. Aide à la vérification, jamais une certification.");

        /// <summary>Les 10 extensions, par numero.</summary>
        public static IReadOnlyList<StudioModule> All { get; } = new[]
        {
            BimDoctor, AutoDocumentation, Planning, Coordination, StructuralDetailing,
            ChangeTracker, FamilyGenerator, EnergyCarbon, FacilityManagement, RegulatoryChecker
        };

        /// <summary>Ordre de developpement conseille : 06, 01 ; puis 03, 04, 02 ; puis 05, 10, 08, 07, 09.</summary>
        public static IReadOnlyList<StudioModule> DevelopmentOrder { get; } = new[]
        {
            ChangeTracker, BimDoctor,
            Planning, Coordination, AutoDocumentation,
            StructuralDetailing, RegulatoryChecker, EnergyCarbon, FamilyGenerator, FacilityManagement
        };

        public static StudioModule ByNumber(string number) => All.FirstOrDefault(m => m.Number == (number ?? string.Empty).Trim().PadLeft(2, '0'));

        public static StudioModule ByProduct(string product) => All.FirstOrDefault(m => string.Equals(m.Product, product, StringComparison.Ordinal));

        /// <summary>Mention obligatoire des outils de verification (10, 05, 08...) et de leurs exports.</summary>
        public const string NotACertificationFr = "Aide à la vérification, pas une certification.";
        public const string NotACertificationEn = "A checking aid, not a certification.";
    }
}

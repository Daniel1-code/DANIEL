using System;
using System.Collections.Generic;

namespace DanCI.BimDoctor.Core
{
    /// <summary>Reference d'un element de la maquette (pour le selectionner dans Revit et l'ecrire dans le rapport).</summary>
    public sealed class ElementFact
    {
        public ElementFact() { }

        public ElementFact(long id, string uniqueId, string label)
        {
            Id = id;
            UniqueId = uniqueId;
            Label = label;
        }

        public long Id { get; set; }
        public string UniqueId { get; set; }
        /// <summary>« Murs : Mur parpaing 20 (RDC) ».</summary>
        public string Label { get; set; }
    }

    /// <summary>Un avertissement de Revit (Gerer &gt; Avertissements).</summary>
    public sealed class WarningFact
    {
        public string Description { get; set; }
        /// <summary>Vrai pour une erreur, faux pour un avertissement.</summary>
        public bool IsError { get; set; }
        public List<ElementFact> Elements { get; set; } = new List<ElementFact>();
    }

    public sealed class FamilyFact
    {
        public string Name { get; set; }
        public string Category { get; set; }
        public bool InPlace { get; set; }
        public int Instances { get; set; }
        /// <summary>Instances (limitees, pour la selection).</summary>
        public List<ElementFact> Elements { get; set; } = new List<ElementFact>();
    }

    /// <summary>Fichier DAO (DWG, DXF, DGN...) importe ou lie.</summary>
    public sealed class CadFact
    {
        public ElementFact Element { get; set; }
        public string Name { get; set; }
        /// <summary>Lie (fichier externe) ; faux = importe dans la maquette.</summary>
        public bool IsLinked { get; set; }
        /// <summary>Vue proprietaire si l'import est propre a une vue, sinon null (visible dans toutes les vues).</summary>
        public string OwnerView { get; set; }
        public bool Pinned { get; set; }
    }

    public sealed class LinkFact
    {
        public string Name { get; set; }
        public bool Loaded { get; set; }
        public List<ElementFact> Instances { get; set; } = new List<ElementFact>();
        public int UnpinnedInstances { get; set; }
    }

    public enum ViewKind
    {
        Plan,
        Ceiling,
        Section,
        Elevation,
        ThreeD,
        Drafting,
        Legend,
        Schedule,
        Other
    }

    public sealed class ViewFact
    {
        public ElementFact Element { get; set; }
        public string Name { get; set; }
        public ViewKind Kind { get; set; }
        public bool IsTemplate { get; set; }
        public bool HasTemplate { get; set; }
        public bool OnSheet { get; set; }
    }

    public sealed class SheetFact
    {
        public ElementFact Element { get; set; }
        public string Number { get; set; }
        public string Name { get; set; }
        public int Views { get; set; }
    }

    public sealed class RoomFact
    {
        public ElementFact Element { get; set; }
        public string Number { get; set; }
        public string Name { get; set; }
        public string Level { get; set; }
        /// <summary>Placee dans le plan (sinon : pièce non placée, sans emplacement).</summary>
        public bool Placed { get; set; }
        /// <summary>Surface en m² (0 pour une pièce placée mais non fermée).</summary>
        public double AreaM2 { get; set; }
    }

    /// <summary>Niveau ou quadrillage.</summary>
    public sealed class DatumFact
    {
        public ElementFact Element { get; set; }
        public string Name { get; set; }
        /// <summary>Altitude en metres (niveaux).</summary>
        public double? ElevationM { get; set; }
        public bool Pinned { get; set; }
    }

    public sealed class GroupFact
    {
        public string Name { get; set; }
        public bool IsDetail { get; set; }
        public int Instances { get; set; }
        public ElementFact Type { get; set; }
    }

    public sealed class WorksetFact
    {
        public string Name { get; set; }
        public int Elements { get; set; }
    }

    /// <summary>
    /// Ce que BIM Doctor lit dans la maquette (lecture seule). Rempli par l'extension Revit, controle ici sans Revit.
    /// Une information impossible a lire reste null : le controle correspondant est alors « non disponible », jamais devine.
    /// </summary>
    public sealed class ModelFacts
    {
        public int Schema { get; set; } = 1;
        public string ModelName { get; set; }
        public string ModelPath { get; set; }
        public DateTime CollectedAt { get; set; } = DateTime.Now;
        public string RevitVersion { get; set; }

        public long? FileSizeBytes { get; set; }
        public bool IsWorkshared { get; set; }

        /// <summary>Elements de modele (instances placees, hors vues, annotations, types).</summary>
        public int ElementCount { get; set; }
        public Dictionary<string, int> CountByCategory { get; set; } = new Dictionary<string, int>();
        /// <summary>Elements de la categorie « Modeles generiques » (pour la selection, limites).</summary>
        public List<ElementFact> GenericModels { get; set; } = new List<ElementFact>();

        public List<WarningFact> Warnings { get; set; } = new List<WarningFact>();
        public List<FamilyFact> Families { get; set; } = new List<FamilyFact>();
        public List<CadFact> CadFiles { get; set; } = new List<CadFact>();
        public List<LinkFact> RevitLinks { get; set; } = new List<LinkFact>();
        public List<ViewFact> Views { get; set; } = new List<ViewFact>();
        public List<SheetFact> Sheets { get; set; } = new List<SheetFact>();
        public List<RoomFact> Rooms { get; set; } = new List<RoomFact>();
        public List<DatumFact> Levels { get; set; } = new List<DatumFact>();
        public List<DatumFact> Grids { get; set; } = new List<DatumFact>();
        public List<GroupFact> GroupTypes { get; set; } = new List<GroupFact>();
        public List<WorksetFact> Worksets { get; set; } = new List<WorksetFact>();
        public int DesignOptions { get; set; }

        /// <summary>Elements purgeables (types et familles inutilises) ; null si la version de Revit ne le donne pas.</summary>
        public int? PurgeableCount { get; set; }

        /// <summary>Informations du projet : cle (name, number, client, address, status, issue_date) -&gt; valeur.</summary>
        public Dictionary<string, string> ProjectInfo { get; set; } = new Dictionary<string, string>();

        /// <summary>Problemes de lecture (une partie de la maquette illisible) : ecrits dans le rapport.</summary>
        public List<string> Notes { get; set; } = new List<string>();
    }
}

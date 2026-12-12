using System;
using System.Collections.Generic;
using DanCI.BOQ.Core.Model;

namespace DanCI.BOQ.RevitAdapter.Extraction
{
    /// <summary>Resultat d'une extraction : quantites, et tout ce qui n'a pas pu etre mesure.</summary>
    public sealed class ExtractionReport
    {
        public List<ElementQuantity> Quantities { get; } = new List<ElementQuantity>();

        /// <summary>Decomposition des elements composites couche par couche (informatif, hors BOQ).</summary>
        public List<ElementQuantity> Layers { get; } = new List<ElementQuantity>();

        /// <summary>Inventaire de tous les materiaux modelises, element par element (informatif, hors BOQ).</summary>
        public List<ElementQuantity> Materials { get; } = new List<ElementQuantity>();

        /// <summary>Pieces lues pour le carnet des pieces (0.223.0), informatif, hors BOQ.</summary>
        public List<DanCI.BOQ.Core.Rooms.RoomRecord> Rooms { get; } = new List<DanCI.BOQ.Core.Rooms.RoomRecord>();

        /// <summary>Anomalies d'extraction (element sans materiau, echec de lecture...).</summary>
        public List<BoqIssue> Notes { get; } = new List<BoqIssue>();

        /// <summary>Totaux calcules par Revit pour le recoupement (nombres d'elements, longueurs), modele hote.</summary>
        public Dictionary<string, double> RevitTotals { get; } = new Dictionary<string, double>();

        /// <summary>Nombre d'elements parcourus par extracteur.</summary>
        public Dictionary<string, int> ElementsScanned { get; } = new Dictionary<string, int>();

        /// <summary>Nombre d'elements ignores et pourquoi (option de conception secondaire...).</summary>
        public Dictionary<string, int> Skipped { get; } = new Dictionary<string, int>();

        public TimeSpan Duration { get; set; }

        internal void Count(Dictionary<string, int> map, string key)
        {
            map.TryGetValue(key, out int n);
            map[key] = n + 1;
        }

        /// <summary>Document en cours d'extraction (vide = hote) et son instance de lien : poses sur chaque constat.</summary>
        internal string CurrentSource { get; set; } = string.Empty;
        internal long? CurrentLinkInstance { get; set; }

        internal void Note(IssueSeverity severity, string code, string message, long elementId)
        {
            var issue = new BoqIssue(severity, code,
                string.IsNullOrEmpty(CurrentSource) ? message : "[lien " + CurrentSource + "] " + message)
            {
                LinkInstanceId = CurrentLinkInstance
            };
            issue.ElementIds.Add(elementId);
            Notes.Add(issue);
        }
    }
}

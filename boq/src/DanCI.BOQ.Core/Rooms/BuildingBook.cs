using System;
using System.Collections.Generic;
using System.Linq;
using DanCI.BOQ.Core.Model;

namespace DanCI.BOQ.Core.Rooms
{
    /// <summary>Ligne du « Buildingbook » : un type d'element, une nature de quantite, un niveau.</summary>
    public sealed class BuildingBookRow
    {
        public string Category { get; set; }
        public string Type { get; set; }
        public string Work { get; set; }
        public string Level { get; set; }
        public int Elements { get; set; }
        public double Quantity { get; set; }
        public BoqUnit Unit { get; set; }
        public bool Estimated { get; set; }
    }

    /// <summary>
    /// « Buildingbook » (0.224.0, inspire de l'extension Autodesk) : le metre DanCI range par categorie, type et niveau.
    /// Memes quantites que le BOQ (rien d'ajoute) ; les elements exclus par l'utilisateur ne comptent pas.
    /// </summary>
    public static class BuildingBook
    {
        public static List<BuildingBookRow> Build(IEnumerable<ElementQuantity> quantities, IReadOnlyList<string> levelOrder = null)
        {
            var rank = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
            if (levelOrder != null) for (int i = 0; i < levelOrder.Count; i++) if (levelOrder[i] != null && !rank.ContainsKey(levelOrder[i])) rank[levelOrder[i]] = i;
            return (quantities ?? Enumerable.Empty<ElementQuantity>())
                .Where(q => q != null && !q.ExcludedByUser && q.Value != 0)
                .GroupBy(q => (Category: Label(q), Type: TypeOf(q), Work: WorkLabel(q.Kind), Level: q.Level ?? string.Empty, q.Unit))
                .Select(g => new BuildingBookRow
                {
                    Category = g.Key.Category, Type = g.Key.Type, Work = g.Key.Work, Level = g.Key.Level, Unit = g.Key.Unit,
                    Elements = g.Select(q => (q.SourceDocument ?? string.Empty) + "|" + q.ElementId).Distinct().Count(),
                    Quantity = Math.Round(g.Sum(q => q.Value), 3),
                    Estimated = g.Any(q => q.Reliability != Reliability.Measured)
                })
                .OrderBy(r => r.Category, StringComparer.OrdinalIgnoreCase)
                .ThenBy(r => r.Type, StringComparer.OrdinalIgnoreCase)
                .ThenBy(r => r.Work, StringComparer.OrdinalIgnoreCase)
                .ThenBy(r => rank.TryGetValue(r.Level, out int i) ? i : int.MaxValue)
                .ThenBy(r => r.Level, StringComparer.OrdinalIgnoreCase)
                .ToList();
        }

        private static string Label(ElementQuantity q) =>
            !string.IsNullOrWhiteSpace(q.CategoryLabel) ? q.CategoryLabel.Trim() : string.IsNullOrWhiteSpace(q.Category) ? "(sans catégorie)" : q.Category;

        private static string TypeOf(ElementQuantity q)
        {
            string f = q.Family?.Trim() ?? string.Empty, t = q.TypeName?.Trim() ?? string.Empty;
            if (f.Length > 0 && t.Length > 0 && !string.Equals(f, t, StringComparison.OrdinalIgnoreCase)) return f + " : " + t;
            return t.Length > 0 ? t : f.Length > 0 ? f : "(sans type)";
        }

        /// <summary>Nature de la quantite en clair.</summary>
        public static string WorkLabel(string kind)
        {
            switch (kind)
            {
                case QuantityKinds.Excavation: return "Fouille";
                case QuantityKinds.BlindingConcrete: return "Béton de propreté";
                case QuantityKinds.ConcreteVolume: return "Béton";
                case QuantityKinds.Formwork: return "Coffrage";
                case QuantityKinds.Reinforcement: return "Armatures";
                case QuantityKinds.StructuralSteel: return "Charpente métallique";
                case QuantityKinds.SteelConnections: return "Assemblages acier";
                case QuantityKinds.Masonry: return "Maçonnerie";
                case QuantityKinds.Plaster: return "Enduit";
                case QuantityKinds.Paint: return "Peinture";
                case QuantityKinds.FloorFinish: return "Revêtement";
                case QuantityKinds.Waterproofing: return "Étanchéité";
                case QuantityKinds.Roofing: return "Couverture";
                case QuantityKinds.Count: return "Nombre";
                case QuantityKinds.Length: return "Longueur";
                case QuantityKinds.Volume: return "Volume";
                case QuantityKinds.Stripping: return "Décapage";
                case QuantityKinds.BulkExcavation: return "Fouille en pleine masse";
                case QuantityKinds.Backfill: return "Remblai";
                case QuantityKinds.SpoilRemoval: return "Évacuation des terres";
                case QuantityKinds.Area: return "Surface";
                case QuantityKinds.Hardcore: return "Hérisson";
                case QuantityKinds.Polythene: return "Film polyane";
                case QuantityKinds.Insulation: return "Isolation";
                case QuantityKinds.Timber: return "Charpente bois";
                case QuantityKinds.DoorFrame: return "Huisserie";
                default: return string.IsNullOrEmpty(kind) ? "Quantité" : kind;
            }
        }
    }
}

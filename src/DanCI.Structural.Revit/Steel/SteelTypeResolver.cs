using System;
using System.Collections.Generic;
using System.Linq;
using Autodesk.Revit.DB;
using DanCI.Structural.Core.Steel;

namespace DanCI.Structural.Revit.Steel
{
    /// <summary>
    /// Retrouve dans le projet les types de familles correspondant aux profiles du moteur.
    /// La correspondance se fait sur la designation normalisee (lettres et chiffres) du
    /// nom de type, seul ou precede du nom de famille : « IPE300 », « IPE 300 »,
    /// famille « IPE » et type « 300 », « HEA 200 - S235 »... Le plugin n'invente aucun
    /// type : un profile introuvable est signale, avec la famille a charger.
    /// </summary>
    public sealed class SteelTypeResolver
    {
        private readonly List<FamilySymbol> _framing;
        private readonly List<FamilySymbol> _columns;
        private readonly List<FamilySymbol> _foundations;

        public SteelTypeResolver(Document document)
        {
            _framing = Symbols(document, BuiltInCategory.OST_StructuralFraming);
            _columns = Symbols(document, BuiltInCategory.OST_StructuralColumns);
            _foundations = Symbols(document, BuiltInCategory.OST_StructuralFoundation);
        }

        /// <summary>Designations demandees mais introuvables, par categorie.</summary>
        public SortedSet<string> MissingFraming { get; } = new SortedSet<string>();
        public SortedSet<string> MissingColumns { get; } = new SortedSet<string>();

        public FamilySymbol Framing(string designation)
        {
            FamilySymbol s = Find(_framing, Candidates(designation));
            if (s == null) MissingFraming.Add(designation);
            return s;
        }

        public FamilySymbol Column(string designation)
        {
            FamilySymbol s = Find(_columns, Candidates(designation));
            if (s == null) MissingColumns.Add(designation);
            return s;
        }

        /// <summary>Types de semelles isolees disponibles, sous la forme « Famille : Type ».</summary>
        public List<string> FootingTypeNames()
        {
            return _foundations.Where(IsIsolatedFooting).Select(Label).Distinct().OrderBy(n => n).ToList();
        }

        public FamilySymbol Footing(string label)
        {
            return _foundations.FirstOrDefault(s => Label(s) == label);
        }

        public static string Label(FamilySymbol s) => s.FamilyName + " : " + s.Name;

        /// <summary>Formes acceptees pour une designation : « Rond 20 » accepte aussi RD20, D20, Ø20.</summary>
        private static IEnumerable<string> Candidates(string designation)
        {
            string key = SectionCatalog.Normalize(designation);
            yield return key;
            if (key.StartsWith("ROND", StringComparison.Ordinal))
            {
                string d = key.Substring(4);
                yield return "RD" + d;
                yield return "D" + d;
                yield return "Ø" + d;
                yield return "ROUNDBAR" + d;
                yield return "RB" + d;
            }
        }

        private static FamilySymbol Find(List<FamilySymbol> symbols, IEnumerable<string> candidates)
        {
            var keys = candidates.ToList();
            // 1. Nom de type exact ; 2. famille + type ; 3. nom de type commencant par la
            // designation, suivi d'un caractere qui n'est pas un chiffre (« IPE300S235 »
            // convient, « IPE3000 » non).
            foreach (string key in keys)
            {
                FamilySymbol exact = symbols.FirstOrDefault(s => SectionCatalog.Normalize(s.Name) == key)
                    ?? symbols.FirstOrDefault(s => SectionCatalog.Normalize(s.FamilyName + s.Name) == key);
                if (exact != null) return exact;
            }
            foreach (string key in keys)
            {
                FamilySymbol prefix = symbols.FirstOrDefault(s => StartsWithDesignation(SectionCatalog.Normalize(s.Name), key));
                if (prefix != null) return prefix;
            }
            return null;
        }

        private static bool StartsWithDesignation(string name, string key)
        {
            if (!name.StartsWith(key, StringComparison.Ordinal)) return false;
            return name.Length == key.Length || !char.IsDigit(name[key.Length]);
        }

        private static bool IsIsolatedFooting(FamilySymbol s)
        {
            // Les semelles filantes et radiers ne sont pas des FamilySymbol de fondation isolee.
            return s.Family != null && s.Family.FamilyPlacementType == FamilyPlacementType.OneLevelBased;
        }

        private static List<FamilySymbol> Symbols(Document document, BuiltInCategory category)
        {
            return new FilteredElementCollector(document)
                .OfClass(typeof(FamilySymbol))
                .OfCategory(category)
                .Cast<FamilySymbol>()
                .ToList();
        }
    }
}

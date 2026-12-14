using System;
using System.Collections.Generic;
using System.Linq;
using DanCI.Structural.Steel.Configuration;
using DanCI.Structural.Steel.Generation;

namespace DanCI.Structural.Steel.Model
{
    /// <summary>
    /// Resultat d'une generation : la liste des barres, la geometrie resolue qui les a
    /// produites et les messages emis. C'est l'unique source consommee par l'ecriture Revit,
    /// l'apercu et le quantitatif theorique.
    /// </summary>
    public sealed class SteelStructureModel
    {
        private readonly List<StructuralMember> _members = new List<StructuralMember>();
        private readonly Dictionary<string, StructuralMember> _byKey = new Dictionary<string, StructuralMember>(StringComparer.Ordinal);

        public HangarGeometry Geometry { get; }

        public IReadOnlyList<StructuralMember> Members
        {
            get { return _members; }
        }

        public List<ConfigMessage> Messages { get; } = new List<ConfigMessage>();

        public SteelStructureModel(HangarGeometry geometry)
        {
            Geometry = geometry;
        }

        /// <summary>Ajoute une barre. Une cle deja presente est une erreur de programmation du generateur.</summary>
        public void Add(StructuralMember member)
        {
            if (_byKey.ContainsKey(member.Key))
                throw new InvalidOperationException("Cle de generation en double : " + member.Key);
            _byKey[member.Key] = member;
            _members.Add(member);
        }

        public StructuralMember Find(string key)
        {
            _byKey.TryGetValue(key, out StructuralMember member);
            return member;
        }

        public IEnumerable<StructuralMember> OfRole(MemberRole role)
        {
            return _members.Where(m => m.Role == role);
        }

        public int Count(MemberRole role)
        {
            return _members.Count(m => m.Role == role);
        }
    }
}

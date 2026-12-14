using System;
using System.Collections.Generic;
using System.Linq;
using DanCI.Structural.Steel.Model;

namespace DanCI.Structural.Steel.Synchronisation
{
    /// <summary>
    /// Ce que le modele Revit contient deja pour un projet : pour chaque cle de generation,
    /// la signature enregistree dans l'element lors de sa derniere ecriture. La couche Revit
    /// le construit en lisant l'Extensible Storage des elements DanCI ; les tests le
    /// construisent a la main.
    /// </summary>
    public sealed class ExistingElement
    {
        public string Key { get; }

        public string Signature { get; }

        /// <summary>Identifiant Revit, opaque pour le moteur (ElementId.Value).</summary>
        public long ElementId { get; }

        public ExistingElement(string key, string signature, long elementId)
        {
            Key = key;
            Signature = signature;
            ElementId = elementId;
        }
    }

    public enum SyncAction
    {
        /// <summary>Cle absente du modele : creer l'element.</summary>
        Create,
        /// <summary>Cle presente, signature differente : modifier l'element en place (geometrie, type, orientation).</summary>
        Update,
        /// <summary>Cle presente, signature identique : ne pas toucher l'element.</summary>
        Keep,
        /// <summary>Element du modele dont la cle n'est plus generee : le supprimer.</summary>
        Delete
    }

    public sealed class SyncItem
    {
        public SyncAction Action { get; }

        public string Key { get; }

        /// <summary>Barre cible ; null pour une suppression.</summary>
        public StructuralMember Member { get; }

        /// <summary>Element Revit existant ; null pour une creation.</summary>
        public ExistingElement Existing { get; }

        public SyncItem(SyncAction action, string key, StructuralMember member, ExistingElement existing)
        {
            Action = action;
            Key = key;
            Member = member;
            Existing = existing;
        }
    }

    /// <summary>
    /// Plan de mise a jour : compare la generation nouvelle a ce que le modele contient.
    /// <para>
    /// C'est la piece qui garantit qu'une regeneration <b>ne duplique jamais</b> : une cle donne
    /// au plus un element. Un element Revit est modifie en place tant que sa cle survit, ce qui
    /// conserve son identifiant, ses cotes, ses etiquettes et ses parametres saisis a la main.
    /// </para>
    /// <para>
    /// Le moteur ne decide pas seul d'une suppression massive : <see cref="RequiresConfirmation"/>
    /// signale a l'interface qu'il faut demander l'accord de l'utilisateur.
    /// </para>
    /// </summary>
    public sealed class SyncPlan
    {
        public IReadOnlyList<SyncItem> Items { get; }

        /// <summary>
        /// Elements existants partageant une meme cle (modele edite a la main, copier-coller) :
        /// le premier est rattache, les autres sont a supprimer. Signale a part car anormal.
        /// </summary>
        public IReadOnlyList<ExistingElement> Duplicates { get; }

        private SyncPlan(IReadOnlyList<SyncItem> items, IReadOnlyList<ExistingElement> duplicates)
        {
            Items = items;
            Duplicates = duplicates;
        }

        public int Count(SyncAction action)
        {
            return Items.Count(i => i.Action == action);
        }

        public IEnumerable<SyncItem> Of(SyncAction action)
        {
            return Items.Where(i => i.Action == action);
        }

        /// <summary>Vrai si le plan ne modifie rien.</summary>
        public bool IsEmpty
        {
            get { return Items.All(i => i.Action == SyncAction.Keep) && Duplicates.Count == 0; }
        }

        /// <summary>
        /// Vrai si le plan supprime des elements, ou en modifie plus du quart : l'interface doit
        /// alors montrer le bilan et demander confirmation avant d'ouvrir la transaction.
        /// </summary>
        public bool RequiresConfirmation
        {
            get
            {
                int existing = Items.Count(i => i.Existing != null);
                return Count(SyncAction.Delete) > 0 || Duplicates.Count > 0 ||
                       (existing > 0 && Count(SyncAction.Update) * 4 > existing);
            }
        }

        public static SyncPlan Build(SteelStructureModel target, IEnumerable<ExistingElement> existing)
        {
            if (target == null) throw new ArgumentNullException(nameof(target));

            var byKey = new Dictionary<string, ExistingElement>(StringComparer.Ordinal);
            var duplicates = new List<ExistingElement>();
            foreach (ExistingElement e in existing ?? Enumerable.Empty<ExistingElement>())
            {
                if (byKey.ContainsKey(e.Key)) duplicates.Add(e);
                else byKey[e.Key] = e;
            }

            var items = new List<SyncItem>();
            var used = new HashSet<string>(StringComparer.Ordinal);
            foreach (StructuralMember member in target.Members)
            {
                used.Add(member.Key);
                if (!byKey.TryGetValue(member.Key, out ExistingElement current))
                    items.Add(new SyncItem(SyncAction.Create, member.Key, member, null));
                else if (string.Equals(current.Signature, member.Signature, StringComparison.Ordinal))
                    items.Add(new SyncItem(SyncAction.Keep, member.Key, member, current));
                else
                    items.Add(new SyncItem(SyncAction.Update, member.Key, member, current));
            }

            foreach (ExistingElement e in byKey.Values.Where(e => !used.Contains(e.Key)).OrderBy(e => e.Key, StringComparer.Ordinal))
                items.Add(new SyncItem(SyncAction.Delete, e.Key, null, e));

            return new SyncPlan(items, duplicates);
        }
    }
}

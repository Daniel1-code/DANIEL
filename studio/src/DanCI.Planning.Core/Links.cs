using System;
using System.Collections.Generic;
using System.Linq;

namespace DanCI.Planning.Core
{
    /// <summary>Facon de rattacher des elements de la maquette a une tache.</summary>
    public enum LinkKind
    {
        /// <summary>Niveau et/ou categorie (« murs du RDC »).</summary>
        LevelCategory,
        /// <summary>Phase de creation Revit (« Phase 2 - Extension »).</summary>
        Phase,
        /// <summary>Valeur d'un parametre (« Commentaires = GO-RDC-01 », ou un parametre partage du projet).</summary>
        Parameter,
        /// <summary>Elements choisis a la main dans Revit (UniqueId).</summary>
        Manual
    }

    /// <summary>Regle de rattachement d'elements a une tache. Les criteres vides ne filtrent pas.</summary>
    public sealed class LinkRule
    {
        public string TaskCode { get; set; }
        public LinkKind Kind { get; set; }
        /// <summary>Nom du niveau (vide = tous).</summary>
        public string Level { get; set; }
        /// <summary>Categorie Revit (BuiltInCategory, ex. OST_Walls ; vide = toutes).</summary>
        public string Category { get; set; }
        public string Phase { get; set; }
        public string ParameterName { get; set; }
        public string ParameterValue { get; set; }
        public List<string> UniqueIds { get; set; } = new List<string>();

        public bool Matches(ModelElementInfo e)
        {
            switch (Kind)
            {
                case LinkKind.LevelCategory:
                    if (string.IsNullOrWhiteSpace(Level) && string.IsNullOrWhiteSpace(Category)) return false; // une regle vide ne prend pas toute la maquette
                    return (string.IsNullOrWhiteSpace(Level) || Same(Level, e.Level)) && (string.IsNullOrWhiteSpace(Category) || Same(Category, e.Category));
                case LinkKind.Phase:
                    return !string.IsNullOrWhiteSpace(Phase) && Same(Phase, e.PhaseCreated);
                case LinkKind.Parameter:
                    return !string.IsNullOrWhiteSpace(ParameterName) && !string.IsNullOrWhiteSpace(ParameterValue)
                           && e.Parameters != null && e.Parameters.TryGetValue(ParameterName, out string v) && Same(ParameterValue, v);
                case LinkKind.Manual:
                    return UniqueIds != null && UniqueIds.Contains(e.UniqueId);
                default:
                    return false;
            }
        }

        private static bool Same(string a, string b) => string.Equals((a ?? string.Empty).Trim(), (b ?? string.Empty).Trim(), StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>Element de la maquette tel que lu par l'extension (aucune dependance Revit).</summary>
    public sealed class ModelElementInfo
    {
        public string UniqueId { get; set; }
        public long Id { get; set; }
        public string Category { get; set; }
        public string CategoryName { get; set; }
        public string Level { get; set; }
        public string PhaseCreated { get; set; }
        public string Label { get; set; }
        /// <summary>Valeurs des parametres utilises par les regles (nom -&gt; valeur affichee).</summary>
        public Dictionary<string, string> Parameters { get; set; } = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
    }

    /// <summary>Rattachement calcule : taches de chaque element, elements de chaque tache, controles.</summary>
    public sealed class LinkResult
    {
        public Dictionary<string, List<string>> TasksByElement { get; } = new Dictionary<string, List<string>>(StringComparer.Ordinal);
        public Dictionary<string, List<ModelElementInfo>> ElementsByTask { get; } = new Dictionary<string, List<ModelElementInfo>>(StringComparer.OrdinalIgnoreCase);
        public List<ModelElementInfo> Unlinked { get; } = new List<ModelElementInfo>();
        public List<ModelElementInfo> MultiLinked { get; } = new List<ModelElementInfo>();
        public List<PlanActivity> TasksWithoutElements { get; } = new List<PlanActivity>();
        /// <summary>Regles dont la tache n'existe plus dans le planning (apres un nouvel import).</summary>
        public List<LinkRule> OrphanRules { get; } = new List<LinkRule>();
        /// <summary>Elements choisis a la main qui n'existent plus dans la maquette.</summary>
        public int MissingManualElements { get; set; }
        public int ElementCount { get; set; }

        public int LinkedCount => ElementCount - Unlinked.Count;
        public double LinkedPercent => ElementCount == 0 ? 0 : Math.Round(100.0 * LinkedCount / ElementCount, 1);
    }

    public static class Linker
    {
        public static LinkResult Resolve(PlanSchedule schedule, IReadOnlyList<LinkRule> rules, IReadOnlyList<ModelElementInfo> elements)
        {
            var r = new LinkResult { ElementCount = elements?.Count ?? 0 };
            schedule = schedule ?? new PlanSchedule();
            rules = rules ?? new List<LinkRule>();
            elements = elements ?? new List<ModelElementInfo>();
            var known = new HashSet<string>(schedule.Activities.Select(a => a.Code), StringComparer.OrdinalIgnoreCase);
            var live = rules.Where(x => x != null && known.Contains(x.TaskCode ?? string.Empty)).ToList();
            r.OrphanRules.AddRange(rules.Where(x => x != null && !known.Contains(x.TaskCode ?? string.Empty)));
            var uids = new HashSet<string>(elements.Select(e => e.UniqueId), StringComparer.Ordinal);
            r.MissingManualElements = live.Where(x => x.Kind == LinkKind.Manual).SelectMany(x => x.UniqueIds ?? new List<string>()).Distinct().Count(u => !uids.Contains(u));

            foreach (ModelElementInfo e in elements)
            {
                var codes = live.Where(x => x.Matches(e)).Select(x => schedule.Find(x.TaskCode).Code).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
                if (codes.Count == 0)
                {
                    r.Unlinked.Add(e);
                    continue;
                }
                r.TasksByElement[e.UniqueId] = codes;
                if (codes.Count > 1) r.MultiLinked.Add(e);
                foreach (string c in codes)
                {
                    if (!r.ElementsByTask.TryGetValue(c, out List<ModelElementInfo> list)) r.ElementsByTask[c] = list = new List<ModelElementInfo>();
                    list.Add(e);
                }
            }
            r.TasksWithoutElements.AddRange(schedule.Activities.Where(a => !a.IsMilestone && !r.ElementsByTask.ContainsKey(a.Code)));
            return r;
        }
    }
}

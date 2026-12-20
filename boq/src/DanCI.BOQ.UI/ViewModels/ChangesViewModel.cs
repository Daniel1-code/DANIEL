using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using DanCI.BOQ.Core.Revisions;

namespace DanCI.BOQ.UI.ViewModels
{
    /// <summary>Une ligne du panneau « Ce qui a changé ».</summary>
    public sealed class ChangeRow
    {
        public string Code { get; set; }
        public string Designation { get; set; }
        public string Cause { get; set; }
        public string Before { get; set; }
        public string After { get; set; }
        public string DeltaText { get; set; }
        public string Arrow { get; set; }
        public string Color { get; set; }
        /// <summary>Faux pour une ligne supprimee : elle n'existe plus dans le BOQ.</summary>
        public bool InBoq { get; set; }
    }

    /// <summary>
    /// « CE QUI A CHANGÉ » (0.122.0) : écarts entre l'analyse courante et la précédente analyse
    /// différente du même périmètre (historique à côté du fichier projet). Rien n'est estimé : ce sont
    /// les lignes du BOQ des deux analyses, comparées article par article.
    /// </summary>
    public sealed class ChangesViewModel
    {
        private static readonly CultureInfo Fr = CultureInfo.GetCultureInfo("fr-FR");
        public const int MaxRows = 10;

        public static ChangesViewModel Empty { get; } = new ChangesViewModel
        {
            Message = "Lancez l'analyse : DanCI mémorise chaque analyse et montre ici ce qui a changé depuis la précédente."
        };

        public bool HasRows => Rows.Count > 0;
        public string Message { get; private set; } = string.Empty;
        public bool HasMessage => !string.IsNullOrEmpty(Message);
        public string Header { get; private set; } = string.Empty;
        public string DeltaText { get; private set; } = string.Empty;
        public string DeltaColor { get; private set; } = Neon.Muted;
        public string Chip { get; private set; } = string.Empty;
        public string Counts { get; private set; } = string.Empty;
        public string MoreText { get; private set; } = string.Empty;
        public List<ChangeRow> Rows { get; } = new List<ChangeRow>();

        /// <param name="cmp">Comparaison (null = première analyse de ce périmètre).</param>
        /// <param name="note">Problème d'historique à signaler (fichier illisible...), ou null.</param>
        public static ChangesViewModel From(RevisionComparison cmp, string note = null)
        {
            if (cmp == null)
            {
                return new ChangesViewModel
                {
                    Message = note ?? "Première analyse enregistrée pour ce périmètre : la prochaine analyse montrera ici ce qui a changé.",
                    Chip = note == null ? "1re analyse" : "—"
                };
            }
            var vm = new ChangesViewModel
            {
                Header = "Avant : analyse du " + cmp.A.Date.ToString("dd/MM/yyyy HH:mm", Fr) + "   ·   Maintenant : analyse du " + cmp.B.Date.ToString("dd/MM/yyyy HH:mm", Fr)
            };
            if (!AnalysisHistory.Differs(cmp))
            {
                vm.Message = "Aucun changement : même métré et mêmes montants que l'analyse du " + cmp.A.Date.ToString("dd/MM/yyyy HH:mm", Fr) + ".";
                vm.Chip = "identique";
                vm.DeltaText = "± 0";
                return vm;
            }
            if (!cmp.SameCurrency)
            {
                vm.Message = "La devise a changé (" + cmp.A.Currency + " → " + cmp.B.Currency + ") : les écarts de montant ne sont pas comparables.";
            }
            string sign = cmp.DeltaTtc > 0 ? "+" : cmp.DeltaTtc < 0 ? "−" : "±";
            vm.DeltaText = "TTC " + sign + " " + Math.Abs(cmp.DeltaTtc).ToString("N2", Fr) + " " + cmp.B.Currency +
                           (cmp.DeltaPercent.HasValue ? " (" + sign + Math.Abs(cmp.DeltaPercent.Value * 100m).ToString("0.0", Fr) + " %)" : string.Empty);
            vm.DeltaColor = cmp.DeltaTtc > 0 ? Neon.Yellow : cmp.DeltaTtc < 0 ? Neon.Green : Neon.Muted;

            List<LineChange> changed = cmp.Lines.Where(l => l.Kind != ChangeKind.Unchanged).ToList();
            int up = changed.Count(l => l.Delta > 0), down = changed.Count(l => l.Delta < 0);
            int added = changed.Count(l => l.Kind == ChangeKind.Added), removed = changed.Count(l => l.Kind == ChangeKind.Removed);
            vm.Chip = up + " ▲  " + down + " ▼";
            vm.Counts = changed.Count + " ligne(s) changée(s) : " + changed.Count(l => l.Kind == ChangeKind.Modified) + " modifiée(s), " +
                        added + " ajoutée(s), " + removed + " supprimée(s)" +
                        (cmp.SameModel ? " — métré identique : seuls des prix ou des paramètres ont changé." : " — la maquette a changé.");
            if (changed.Count == 0 && !cmp.SameModel)
            {
                vm.Message = "La maquette a changé, mais aucune ligne du devis n'est différente.";
            }

            foreach (LineChange l in changed.OrderByDescending(l => Math.Abs(l.Delta)).ThenBy(l => l.Code, StringComparer.Ordinal).Take(MaxRows))
            {
                string unit = string.IsNullOrEmpty(l.Unit) ? string.Empty : " " + l.Unit;
                vm.Rows.Add(new ChangeRow
                {
                    Code = l.Code,
                    Designation = l.Designation,
                    Cause = l.Cause,
                    Before = l.QuantityA.HasValue ? l.QuantityA.Value.ToString("N2", Fr) + unit : "—",
                    After = l.QuantityB.HasValue ? l.QuantityB.Value.ToString("N2", Fr) + unit : "—",
                    DeltaText = l.Delta == 0m ? "± 0" : (l.Delta > 0 ? "+ " : "− ") + Math.Abs(l.Delta).ToString("N2", Fr),
                    Arrow = l.Kind == ChangeKind.Added ? "＋" : l.Kind == ChangeKind.Removed ? "−" : l.Delta > 0 ? "▲" : l.Delta < 0 ? "▼" : "•",
                    Color = l.Delta > 0 ? Neon.Yellow : l.Delta < 0 ? Neon.Green : Neon.Cyan,
                    InBoq = l.Kind != ChangeKind.Removed
                });
            }
            if (changed.Count > MaxRows) vm.MoreText = "… et " + (changed.Count - MaxRows) + " autre(s) ligne(s) (les plus gros écarts sont en tête).";
            return vm;
        }
    }
}

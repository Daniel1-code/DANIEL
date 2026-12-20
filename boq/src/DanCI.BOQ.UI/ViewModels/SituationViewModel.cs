using System;
using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Globalization;
using System.Linq;
using System.Windows.Data;
using System.Windows.Input;
using DanCI.BOQ.Core.Model;
using DanCI.BOQ.Core.Planning;
using DanCI.BOQ.UI.Mvvm;

namespace DanCI.BOQ.UI.ViewModels
{
    /// <summary>Ligne de la situation : un article, avancement cumule corrigeable.</summary>
    public sealed class SituationLineRow : ObservableObject
    {
        private static readonly CultureInfo Fr = CultureInfo.GetCultureInfo("fr-FR");
        private readonly Action<SituationLineRow, decimal?> onSet;
        private string input;

        public SituationLineRow(SituationLine line, Action<SituationLineRow, decimal?> onSet)
        {
            Line = line;
            this.onSet = onSet;
            input = line.CumulativePercent.ToString("0.#", Fr);
        }

        public SituationLine Line { get; }
        public string Group => "LOT " + Line.Lot + " — " + Line.LotDesignation;
        public string Code => Line.Code;
        public string Designation => Line.Designation;
        public string Unit => Line.Unit.Symbol();
        public string Quantity => Line.Quantity.ToString("N2", Fr);
        public string UnitPrice => Line.UnitPrice.HasValue ? Line.UnitPrice.Value.ToString("N2", Fr) : "—";
        public string Amount => Line.Amount.ToString("N2", Fr);
        public string FromTracking => Line.PlannedFromTracking.ToString("0.#", Fr) + " %";
        public string CumulativeQuantity => Line.CumulativeQuantity.ToString("N2", Fr);
        public string CumulativeAmount => Line.CumulativeAmount.ToString("N2", Fr);
        public string PreviousAmount => Line.PreviousAmount.ToString("N2", Fr);
        public string PeriodAmount => Line.PeriodAmount.ToString("N2", Fr);
        public string PeriodColor => Line.PeriodAmount < 0m ? "#FFF0306E" : Line.PeriodAmount > 0m ? "#FF2EBD6B" : "#FF8FA6C8";
        public bool IsOverridden => Line.IsOverridden;
        public string OverrideHint => Line.IsOverridden ? "corrigé (suivi : " + FromTracking + ")" : "du suivi";
        public double Bar => (double)Math.Max(0m, Math.Min(100m, Line.CumulativePercent)) * 0.9;

        /// <summary>Avancement cumule (%) : saisie libre ; vide = revenir au % du suivi.</summary>
        public string Input
        {
            get => input;
            set
            {
                if (input == value) return;
                input = value;
                Raise(nameof(Input));
                string t = (value ?? string.Empty).Replace('%', ' ').Trim().Replace('.', ',');
                if (t.Length == 0) { onSet?.Invoke(this, null); return; }
                if (decimal.TryParse(t, NumberStyles.Number, Fr, out decimal p)) onSet?.Invoke(this, Math.Max(0m, Math.Min(100m, p)));
            }
        }
    }

    /// <summary>Ligne du decompte (libelle, montant).</summary>
    public sealed class SituationTotalRow
    {
        public string Label { get; set; }
        public string Value { get; set; }
        public bool IsStrong { get; set; }
        public string Color { get; set; } = "#FFE6EDF8";
    }

    public partial class BoqWindowViewModel
    {
        private SituationData savedSituations = new SituationData();
        private ICommand saveSituationCommand, deleteSituationCommand, resetSituationCommand;

        public ObservableCollection<SituationLineRow> SituationLines { get; } = new ObservableCollection<SituationLineRow>();
        public ObservableCollection<SituationTotalRow> SituationTotals { get; } = new ObservableCollection<SituationTotalRow>();
        public ObservableCollection<SituationRecord> SituationHistory { get; } = new ObservableCollection<SituationRecord>();
        public ICollectionView SituationLinesView { get; private set; }
        public SituationReport Situation { get; private set; }

        public string SituationTitle { get; private set; } = "Situation de travaux";
        public string SituationDueText { get; private set; } = "—";
        public string SituationCumulText { get; private set; } = "—";
        public string SituationPeriodText { get; private set; } = "—";
        public string SituationStatus { get; private set; } = "Renseignez l'avancement dans l'onglet Suivi de chantier : la situation se calcule toute seule.";
        public string SituationNotes { get; private set; } = string.Empty;
        public bool HasSituation => Situation != null;

        // --------------------------------------------------- clauses du marche (enregistrees dans le projet)
        private static readonly CultureInfo FrS = CultureInfo.GetCultureInfo("fr-FR");
        private static string D(decimal v) => v.ToString("0.###", FrS);
        private static decimal? Parse(string s)
        {
            string t = (s ?? string.Empty).Replace('%', ' ').Trim().Replace('.', ',');
            return decimal.TryParse(t, NumberStyles.Number, FrS, out decimal v) ? v : (decimal?)null;
        }

        private void SetClause(string value, Action<decimal> apply, decimal min, decimal max)
        {
            decimal? v = Parse(value);
            if (!v.HasValue) return;
            apply(Math.Max(min, Math.Min(max, v.Value)));
            RefreshSituation();
            SaveTracking(null);
        }

        public string SituationRetention
        {
            get => D(savedSituations.Settings.RetentionPercent);
            set => SetClause(value, v => savedSituations.Settings.RetentionPercent = v, 0m, 100m);
        }
        public string SituationAdvance
        {
            get => D(savedSituations.Settings.AdvancePercent);
            set => SetClause(value, v => savedSituations.Settings.AdvancePercent = v, 0m, 100m);
        }
        public string SituationRepayStart
        {
            get => D(savedSituations.Settings.AdvanceRepayStart);
            set => SetClause(value, v => savedSituations.Settings.AdvanceRepayStart = v, 0m, 100m);
        }
        public string SituationRepayEnd
        {
            get => D(savedSituations.Settings.AdvanceRepayEnd);
            set => SetClause(value, v => savedSituations.Settings.AdvanceRepayEnd = v, 0m, 100m);
        }
        public string SituationRevision
        {
            get => D(Situation?.RevisionCoefficient ?? savedSituations.RevisionCoefficient);
            set => SetClause(value, v => savedSituations.RevisionCoefficient = v, 0.5m, 2m);
        }
        public string SituationPenalties
        {
            get => D(Situation?.PenaltiesPeriod ?? savedSituations.Penalties);
            set => SetClause(value, v => savedSituations.Penalties = v, 0m, decimal.MaxValue);
        }

        /// <summary>Enregistre (fige) la situation a la date d'etat ; elle sera deduite de la suivante.</summary>
        public ICommand SaveSituationCommand => saveSituationCommand ?? (saveSituationCommand = new RelayCommand(_ =>
        {
            if (Situation == null) return;
            int n = Situation.Number;
            if (!WorkSituations.Save(savedSituations, Situation))
            {
                Status = "Situation non enregistrée : une situation n° " + n + " (autre date) ou une situation suivante existe déjà. Supprimez d'abord la dernière, ou choisissez une date d'état après la dernière situation.";
                return;
            }
            RefreshSituation();
            SaveTracking("Situation n° " + n + " du " + trackingDate.ToString("dd/MM/yyyy", FrS) + " enregistrée : elle sera déduite de la suivante.");
        }));

        /// <summary>Supprime la derniere situation enregistree.</summary>
        public ICommand DeleteSituationCommand => deleteSituationCommand ?? (deleteSituationCommand = new RelayCommand(_ =>
        {
            SituationRecord last = savedSituations.History.OrderBy(h => h.Number).LastOrDefault();
            if (last == null) return;
            savedSituations.History.Remove(last);
            RefreshSituation();
            SaveTracking("Situation n° " + last.Number + " supprimée.");
        }));

        /// <summary>Retire toutes les corrections manuelles : chaque article reprend le % du suivi.</summary>
        public ICommand ResetSituationCommand => resetSituationCommand ?? (resetSituationCommand = new RelayCommand(_ =>
        {
            savedSituations.Overrides.Clear();
            RefreshSituation();
            SaveTracking("Corrections retirées : les articles reprennent l'avancement du suivi.");
        }));

        private void OnSituationLine(SituationLineRow row, decimal? percent)
        {
            if (row == null) return;
            if (percent.HasValue && percent.Value == row.Line.PlannedFromTracking) percent = null;
            // Premiere saisie sur une situation deja enregistree : on reprend ses corrections pour ne pas les perdre.
            if (savedSituations.Overrides.Count == 0 && Situation != null && Situation.IsSaved)
                foreach (SituationLine l in Situation.Lines.Where(x => x.IsOverridden)) savedSituations.Overrides[l.Code] = l.CumulativePercent;
            if (percent.HasValue) savedSituations.Overrides[row.Code] = percent.Value;
            else savedSituations.Overrides.Remove(row.Code);
            string code = row.Code;
            System.Windows.Application.Current?.Dispatcher.BeginInvoke(new Action(() =>
            {
                RefreshSituation();
                SaveTracking(null);
                Status = "Article " + code + " : avancement cumulé " + (percent.HasValue ? percent.Value.ToString("0.#", FrS) + " % (corrigé)" : "repris du suivi") + ".";
            }));
        }

        /// <summary>Recalcule la situation a la date d'etat du suivi.</summary>
        private void RefreshSituation()
        {
            if (SituationLinesView == null)
            {
                SituationLinesView = CollectionViewSource.GetDefaultView(SituationLines);
                SituationLinesView.GroupDescriptions.Add(new PropertyGroupDescription(nameof(SituationLineRow.Group)));
                Raise(nameof(SituationLinesView));
            }
            SituationLines.Clear();
            SituationTotals.Clear();
            SituationHistory.Clear();
            foreach (SituationRecord h in savedSituations.History.OrderBy(h => h.Number)) SituationHistory.Add(h);
            Situation = null;
            if (WorkPlan == null || WorkPlan.Tasks.Count == 0 || outcome?.Boq == null)
            {
                SituationStatus = "Lancez l'analyse puis renseignez l'avancement dans l'onglet Suivi de chantier : la situation se calcule toute seule.";
                RaiseSituation();
                return;
            }
            Situation = WorkSituations.Build(outcome.Boq, WorkPlan, savedSituations, trackingDate);
            SituationReport r = Situation;
            string cur = r.Currency;
            string M(decimal v) => v.ToString("N2", FrS) + " " + cur;
            foreach (SituationLine l in r.Lines) SituationLines.Add(new SituationLineRow(l, OnSituationLine));

            SituationTitle = "Situation n° " + r.Number + " au " + r.Date.ToString("dd/MM/yyyy", FrS) + (r.IsSaved ? "  ·  enregistrée" : "  ·  projet");
            SituationDueText = M(r.DueTTC);
            SituationCumulText = (r.CumulativeShare * 100m).ToString("0.#", FrS) + " %  ·  " + M(r.CumulativeHT);
            SituationPeriodText = M(r.PeriodHT);
            SituationStatus = r.HasLaterSituation
                ? "Une situation suivante (ou de même numéro à une autre date) est déjà enregistrée : cette situation ne peut pas être enregistrée."
                : r.IsSaved ? "Situation enregistrée. Vous pouvez encore la corriger et l'enregistrer de nouveau tant que la suivante n'existe pas."
                : "Projet de situation : vérifiez les avancements, puis cliquez « Enregistrer la situation ».";
            SituationNotes = string.Join("  ", r.Notes);

            const string Ink = "#FFE6EDF8", Minus = "#FFFF8FA3", Strong = "#FF00E5FF";
            void T(string label, decimal v, string color = Ink, bool strong = false) =>
                SituationTotals.Add(new SituationTotalRow { Label = label, Value = M(v), Color = color, IsStrong = strong });
            T("Marché HT (" + M(r.MarketWorks) + " de travaux × " + r.MarkupFactor.ToString("0.####", FrS) + ")", r.MarketHT);
            T("Travaux cumulés HT à fin de période", r.CumulativeHT, Ink, true);
            T("dont situations précédentes", r.PreviousCumulativeHT);
            T("dont travaux de la période", r.PeriodHT);
            if (r.RevisionCumulative != 0m) T("Révision des prix cumulée (K = " + r.RevisionCoefficient.ToString("0.####", FrS) + " sur la période)", r.RevisionCumulative);
            T("Montant cumulé révisé HT", r.CumulativeRevisedHT, Ink, true);
            T("− Retenue de garantie " + r.Settings.RetentionPercent.ToString("0.##", FrS) + " %", -r.Retention, Minus);
            if (r.Advance != 0m) T("− Remboursement de l'avance (avance : " + M(r.Advance) + ")", -r.AdvanceRepaid, Minus);
            if (r.PenaltiesCumulative != 0m) T("− Pénalités cumulées", -r.PenaltiesCumulative, Minus);
            T("Net cumulé HT", r.NetHT, Ink, true);
            T("TVA " + r.VatPercent.ToString("0.##", FrS) + " %", r.Vat);
            T("Net cumulé TTC", r.NetTTC, Ink, true);
            T("− Déjà payé (situations précédentes)", -r.PreviousNetTTC, Minus);
            T("MONTANT À PAYER TTC — situation n° " + r.Number, r.DueTTC, Strong, true);
            RaiseSituation();
        }

        private void RaiseSituation()
        {
            foreach (string n in new[] { nameof(Situation), nameof(HasSituation), nameof(SituationTitle), nameof(SituationDueText), nameof(SituationCumulText),
                                         nameof(SituationPeriodText), nameof(SituationStatus), nameof(SituationNotes), nameof(SituationRetention), nameof(SituationAdvance),
                                         nameof(SituationRepayStart), nameof(SituationRepayEnd), nameof(SituationRevision), nameof(SituationPenalties) })
                Raise(n);
        }
    }
}

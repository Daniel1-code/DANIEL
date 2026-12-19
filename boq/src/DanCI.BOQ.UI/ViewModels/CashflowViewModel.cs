using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Globalization;
using System.Linq;
using System.Windows.Input;
using DanCI.BOQ.Core.Contract;
using DanCI.BOQ.Core.Diagnostics;
using DanCI.BOQ.Core.Model;
using DanCI.BOQ.UI.Mvvm;

namespace DanCI.BOQ.UI.ViewModels
{
    /// <summary>Ligne mensuelle affichee dans l'onglet Tresorerie.</summary>
    public sealed class CashflowRow
    {
        public string Month { get; set; }
        public string Works { get; set; }
        public string Billed { get; set; }
        public string Actual { get; set; }
        public string Received { get; set; }
        public string Spent { get; set; }
        public string Balance { get; set; }
        public string Cash { get; set; }
        public string CashColor { get; set; } = "#FFE6EDF8";
        /// <summary>Largeur de la barre (encaissements) et de la barre (depenses), en pixels.</summary>
        public double ReceivedBar { get; set; }
        public double SpentBar { get; set; }
    }

    /// <summary>Onglet « Tresorerie » (0.134.0) : prevision mensuelle des encaissements et des depenses du chantier.</summary>
    public partial class BoqWindowViewModel
    {
        public const int CashflowTab = 17;
        private const double CashBarMax = 120d;
        private static readonly CultureInfo FrC = CultureInfo.GetCultureInfo("fr-FR");

        private CashflowSettings cashSettings = new CashflowSettings();
        private string cashSettingsPath;
        private CashflowForecastResult cashForecast;
        private ICommand exportCashflowCommand;

        public ObservableCollection<CashflowRow> CashflowRows { get; } = new ObservableCollection<CashflowRow>();
        public string CashMarketText { get; private set; } = "—";
        public string CashAdvanceText { get; private set; } = "—";
        public string CashReceivedText { get; private set; } = "—";
        public string CashSpentText { get; private set; } = "—";
        public string CashPeakText { get; private set; } = "—";
        public string CashPeakColor { get; private set; } = "#FFE6EDF8";
        public string CashPeakMonthText { get; private set; } = string.Empty;
        public string CashFinalText { get; private set; } = "—";
        public string CashNotes { get; private set; } = string.Empty;
        public string CashStatus { get; private set; } = string.Empty;

        public ICommand ExportCashflowCommand => exportCashflowCommand ?? (exportCashflowCommand = new RelayCommand(_ => ExportCashflow(),
            _ => cashForecast != null && cashForecast.Months.Count > 0 && !string.IsNullOrEmpty(ProjectFilePath)));

        private static decimal? ParseCash(string s)
        {
            string t = (s ?? string.Empty).Replace('%', ' ').Replace(" ", string.Empty).Replace(" ", string.Empty).Replace(" ", string.Empty).Replace('.', ',').Trim();
            return decimal.TryParse(t, NumberStyles.Number, FrC, out decimal v) ? v : (decimal?)null;
        }

        private void SetCash(Action apply)
        {
            apply();
            SaveCashSettings();
            RefreshCashflow();
        }

        public string CashClientDelay
        {
            get => cashSettings.ClientDelayDays.ToString(FrC);
            set { decimal? v = ParseCash(value); if (v.HasValue) SetCash(() => cashSettings.ClientDelayDays = (int)Math.Max(0m, Math.Min(730m, Math.Round(v.Value)))); }
        }

        /// <summary>Vide : depenses non calculees (aucun cout suppose).</summary>
        public string CashCostPercent
        {
            get => cashSettings.CostPercent?.ToString("0.##", FrC) ?? string.Empty;
            set
            {
                if (string.IsNullOrWhiteSpace(value)) { SetCash(() => cashSettings.CostPercent = null); return; }
                decimal? v = ParseCash(value);
                if (v.HasValue) SetCash(() => cashSettings.CostPercent = Math.Max(0m, Math.Min(200m, v.Value)));
            }
        }

        public string CashSupplierDelay
        {
            get => cashSettings.SupplierDelayDays.ToString(FrC);
            set { decimal? v = ParseCash(value); if (v.HasValue) SetCash(() => cashSettings.SupplierDelayDays = (int)Math.Max(0m, Math.Min(730m, Math.Round(v.Value)))); }
        }

        public string CashStartingCash
        {
            get => cashSettings.StartingCash.ToString("N0", FrC);
            set { decimal? v = ParseCash(value); if (v.HasValue) SetCash(() => cashSettings.StartingCash = v.Value); }
        }

        /// <summary>Vide : restitution de la retenue non prevue.</summary>
        public string CashRetentionRelease
        {
            get => cashSettings.RetentionReleaseMonths?.ToString(FrC) ?? string.Empty;
            set
            {
                if (string.IsNullOrWhiteSpace(value)) { SetCash(() => cashSettings.RetentionReleaseMonths = null); return; }
                decimal? v = ParseCash(value);
                if (v.HasValue) SetCash(() => cashSettings.RetentionReleaseMonths = (int)Math.Max(0m, Math.Min(60m, Math.Round(v.Value))));
            }
        }

        private void LoadCashSettings()
        {
            string path = string.IsNullOrEmpty(ProjectFilePath) ? null : CashflowSettingsStore.PathFor(ProjectFilePath);
            if (string.Equals(path, cashSettingsPath, StringComparison.OrdinalIgnoreCase)) return;
            cashSettingsPath = path;
            cashSettings = new CashflowSettings();
            CashStatus = string.Empty;
            if (path == null) return;
            try
            {
                var issues = new List<BoqIssue>();
                CashflowSettings s = CashflowSettingsStore.Load(path, issues);
                if (s != null) cashSettings = s;
                else CashStatus = "Fichier des hypothèses de trésorerie illisible : valeurs vides utilisées (le fichier n'est pas remplacé tant que vous ne modifiez rien).";
            }
            catch (Exception ex)
            {
                BoqLog.Error("Hypothèses de trésorerie non lues.", ex);
                CashStatus = "Hypothèses de trésorerie non lues : " + ex.Message;
            }
            foreach (string n in new[] { nameof(CashClientDelay), nameof(CashCostPercent), nameof(CashSupplierDelay), nameof(CashStartingCash), nameof(CashRetentionRelease) })
                Raise(n);
        }

        private void SaveCashSettings()
        {
            if (string.IsNullOrEmpty(cashSettingsPath))
            {
                CashStatus = "Hypothèses non enregistrées : enregistrez d'abord le projet (elles seront perdues à la fermeture).";
                return;
            }
            try
            {
                CashflowSettingsStore.Save(cashSettingsPath, cashSettings);
                CashStatus = "Hypothèses enregistrées : " + System.IO.Path.GetFileName(cashSettingsPath);
            }
            catch (Exception ex)
            {
                BoqLog.Error("Hypothèses de trésorerie non enregistrées.", ex);
                CashStatus = "Hypothèses NON enregistrées : " + ex.Message;
            }
        }

        /// <summary>Recalcule la prevision (lecture seule : rien n'est modifie dans la maquette ni dans les situations).</summary>
        private void RefreshCashflow()
        {
            try
            {
                LoadCashSettings();
                CashflowRows.Clear();
                cashForecast = null;
                BoqResult boq = outcome?.Boq;
                if (boq != null && WorkPlan != null)
                {
                    decimal validated = amendments != null ? amendments.ValidatedWorksTotal : 0m;
                    cashForecast = CashflowForecast.Build(WorkPlan.CashFlow(), boq.WorksTotal, boq.TotalExcludingVat, boq.Currency.ToString(),
                        savedSituations?.Settings, cashSettings, validated, savedSituations?.History);
                }
                FillCashflow();
            }
            catch (Exception ex)
            {
                BoqLog.Error("Trésorerie non calculée.", ex);
                cashForecast = null;
                CashflowRows.Clear();
                CashNotes = string.Empty;
                CashStatus = "Trésorerie non calculée : " + ex.Message;
                FillCashflow();
            }
        }

        private void FillCashflow()
        {
            CashflowForecastResult f = cashForecast;
            string cur = f?.Currency ?? string.Empty;
            string M(decimal v) => v.ToString("N0", FrC);
            if (f != null && f.Months.Count > 0)
            {
                decimal max = Math.Max(1m, f.Months.Max(m => Math.Max(Math.Abs(m.Received), m.Spent ?? 0m)));
                foreach (CashflowMonth m in f.Months)
                {
                    CashflowRows.Add(new CashflowRow
                    {
                        Month = FrC.TextInfo.ToTitleCase(m.Month.ToString("MMM yyyy", FrC)),
                        Works = m.PlannedWorks == 0m ? string.Empty : M(m.PlannedWorks),
                        Billed = m.PlannedWorks == 0m && m.Billed == 0m ? string.Empty : M(m.Billed),
                        Actual = m.ActualBilled.HasValue ? M(m.ActualBilled.Value) : string.Empty,
                        Received = m.Received == 0m ? string.Empty : M(m.Received) + (m.AdvanceReceived > 0m ? " (dont avance)" : m.RetentionReleased > 0m ? " (dont retenue)" : string.Empty),
                        Spent = m.Spent.HasValue ? (m.Spent.Value == 0m ? string.Empty : M(m.Spent.Value)) : "—",
                        Balance = m.Balance.HasValue ? M(m.Balance.Value) : "—",
                        Cash = m.Cash.HasValue ? M(m.Cash.Value) : "—",
                        CashColor = m.Cash.HasValue && m.Cash.Value < 0m ? "#FFFF4D6D" : "#FF21E6A1",
                        ReceivedBar = (double)(Math.Max(0m, m.Received) / max) * CashBarMax,
                        SpentBar = (double)((m.Spent ?? 0m) / max) * CashBarMax
                    });
                }
            }
            CashMarketText = f != null && f.MarketHT > 0m ? M(f.MarketHT) + " " + cur : "—";
            CashAdvanceText = f != null && f.Advance > 0m ? M(f.Advance) + " " + cur : "aucune";
            CashReceivedText = f != null && f.Months.Count > 0 ? M(f.TotalReceived) + " " + cur : "—";
            CashSpentText = f?.TotalSpent.HasValue == true ? M(f.TotalSpent.Value) + " " + cur : "coût de revient à saisir";
            CashflowMonth low = f?.Lowest;
            CashPeakText = low == null ? "—" : (low.Cash.Value < 0m ? M(-low.Cash.Value) + " " + cur : "aucun");
            CashPeakColor = low != null && low.Cash.Value < 0m ? "#FFFF4D6D" : "#FF21E6A1";
            CashPeakMonthText = low == null ? string.Empty : (low.Cash.Value < 0m ? "au plus bas en " + low.Month.ToString("MMMM yyyy", FrC) : "la trésorerie reste positive");
            CashFinalText = f?.FinalCash.HasValue == true ? M(f.FinalCash.Value) + " " + cur : "—";
            CashNotes = f == null
                ? "Lancez l'analyse : la trésorerie se calcule à partir du planning (onglet Planning), des clauses (onglet Situations) et des avenants validés."
                : string.Join(Environment.NewLine, f.Notes.Select(n => "• " + n));
            foreach (string n in new[] { nameof(CashMarketText), nameof(CashAdvanceText), nameof(CashReceivedText), nameof(CashSpentText), nameof(CashPeakText),
                                         nameof(CashPeakColor), nameof(CashPeakMonthText), nameof(CashFinalText), nameof(CashNotes), nameof(CashStatus) })
                Raise(n);
            CommandManager.InvalidateRequerySuggested();
        }

        private void ExportCashflow()
        {
            if (cashForecast == null) return;
            host.RequestCashflowExport(new CashflowExportRequest
            {
                ProjectFilePath = ProjectFilePath,
                ProjectTitle = ProjectIdentity?.Name ?? outcome?.DocumentTitle,
                Settings = cashSettings,
                Forecast = cashForecast
            });
        }
    }
}

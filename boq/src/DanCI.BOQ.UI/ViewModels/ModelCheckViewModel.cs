using System.Collections.ObjectModel;
using System.Globalization;
using System.Linq;
using System.Windows.Input;
using DanCI.BOQ.Core.Audit;
using DanCI.BOQ.UI.Mvvm;

namespace DanCI.BOQ.UI.ViewModels
{
    /// <summary>Un critere de la charte dans la fenetre (etat, mesure, elements a selectionner).</summary>
    public sealed class CharterCheckRow
    {
        public CharterCheckRow(CharterCheck c) { Check = c; }
        public CharterCheck Check { get; }
        public string Number => Check.Rule.Number.ToString(CultureInfo.InvariantCulture);
        public string Title => Check.Rule.Title;
        public string Theme => Check.Rule.Theme;
        public string Measure => Check.Measure;
        public string StatusLabel => Check.StatusLabel;
        public string StatusColor => Check.StatusColor;
        public string Weight => "poids " + Check.Rule.Weight;
        public bool CanSelect => Check.Elements.Count > 0;
        public string Tooltip => "Exigence : " + Check.Rule.Requirement + "\nPourquoi : " + Check.Rule.Why + "\nDans Revit : " + Check.Rule.HowToFix;
    }

    public partial class BoqWindowViewModel
    {
        private ICommand openCharterCommand, selectCharterCommand;

        public ObservableCollection<CharterCheckRow> CharterChecks { get; } = new ObservableCollection<CharterCheckRow>();
        public ModelCheckReport ModelCheck { get; private set; }
        public string ModelCheckScore => ModelCheck == null ? "—" : ModelCheck.Score + " / 100";
        public string ModelCheckVerdict => ModelCheck == null ? "Lancez l'analyse : la maquette est contrôlée selon la charte de modélisation DanCI." : ModelCheck.Verdict;
        public string ModelCheckColor => ModelCheck?.VerdictColor ?? "#FF8FA6C8";
        public string ModelCheckSummary => ModelCheck == null ? string.Empty
            : ModelCheck.ElementCount + " élément(s) contrôlé(s) · " + ModelCheck.Failed + " exigence(s) à corriger · " + ModelCheck.Warnings + " à vérifier";
        public double ModelCheckBar => ModelCheck == null ? 0 : ModelCheck.Score * 1.6;

        /// <summary>Ouvre la charte de modelisation (PDF) avec le controle de la maquette.</summary>
        public ICommand OpenCharterCommand => openCharterCommand ?? (openCharterCommand = new RelayCommand(_ =>
        {
            Status = "Charte de modélisation : création du PDF…";
            host.RequestCharter();
        }));

        /// <summary>Selectionne dans Revit les elements d'un critere non conforme.</summary>
        public ICommand SelectCharterCommand => selectCharterCommand ?? (selectCharterCommand = new RelayCommand(
            p => { if (p is CharterCheckRow r && r.CanSelect) { Select(r.Check.Elements.ToList()); } },
            p => p is CharterCheckRow r && r.CanSelect));

        private void LoadModelCheck(AnalysisOutcome result)
        {
            CharterChecks.Clear();
            ModelCheck = result?.Quantities == null || result.Quantities.Count == 0 ? null
                : ModelCharter.Check(result.Quantities, result.Audit, result.LevelElevations);
            if (ModelCheck != null)
            {
                // Les points a corriger d'abord, puis a verifier, puis conformes.
                foreach (CharterCheck c in ModelCheck.Checks.OrderBy(c => c.Status == CharterStatus.Failed ? 0 : c.Status == CharterStatus.Warning ? 1 : 2).ThenBy(c => c.Rule.Number))
                    CharterChecks.Add(new CharterCheckRow(c));
            }
            foreach (string n in new[] { nameof(ModelCheck), nameof(ModelCheckScore), nameof(ModelCheckVerdict), nameof(ModelCheckColor), nameof(ModelCheckSummary), nameof(ModelCheckBar) })
                Raise(n);
        }
    }
}

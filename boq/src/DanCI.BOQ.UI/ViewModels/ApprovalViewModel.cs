using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Linq;
using System.Windows.Input;
using DanCI.BOQ.Core.Validation;
using DanCI.BOQ.UI.Mvvm;

namespace DanCI.BOQ.UI.ViewModels
{
    /// <summary>Une etape du circuit dans la fenetre.</summary>
    public sealed class ApprovalStepRow
    {
        public ApprovalStepRow(StepState s, string who) { State = s; Who = who; }
        public StepState State { get; }
        public ApprovalStep Step => State.Step;
        public string Number => ((int)State.Step).ToString();
        public string Title => ApprovalWorkflow.StepName(State.Step);
        public string Role => "Rôle : " + ApprovalWorkflow.RoleName(State.Step) + (string.IsNullOrWhiteSpace(Who) ? " (toute personne)" : " — " + Who);
        public string Who { get; }
        public string Text => State.Text;
        public string Color => State.Color;
        public string StatusLabel => State.Status == StepStatus.Done ? "Visé" : State.Status == StepStatus.Stale ? "Périmé" : State.Status == StepStatus.Rejected ? "Correction demandée" : "À faire";
    }

    public partial class BoqWindowViewModel
    {
        private ApprovalData savedApproval = new ApprovalData();
        private string approvalComment, approvalSummary = "Circuit de validation : lancez l'analyse.", approvalColor = "#FF8FA6C8";
        private string teamPreparers, teamEconomists, teamApprovers;
        private bool teamFourEyes = true;
        private ICommand approveCommand, rejectCommand, saveTeamCommand;

        public ObservableCollection<ApprovalStepRow> ApprovalSteps { get; } = new ObservableCollection<ApprovalStepRow>();
        public ObservableCollection<string> ApprovalJournal { get; } = new ObservableCollection<string>();
        public string ApprovalComment { get => approvalComment; set => Set(ref approvalComment, value); }
        public string ApprovalSummary { get => approvalSummary; private set => Set(ref approvalSummary, value); }
        public string ApprovalColor { get => approvalColor; private set => Set(ref approvalColor, value); }
        public string ApprovalUser => Environment.UserName;
        public string TeamPreparers { get => teamPreparers; set => Set(ref teamPreparers, value); }
        public string TeamEconomists { get => teamEconomists; set => Set(ref teamEconomists, value); }
        public string TeamApprovers { get => teamApprovers; set => Set(ref teamApprovers, value); }
        public bool TeamFourEyes { get => teamFourEyes; set => Set(ref teamFourEyes, value); }

        private string CurrentFingerprint => outcome == null ? null : QuantityFingerprint.Compute(outcome.Quantities);
        private string CurrentPriceHash => ApprovalWorkflow.PriceHash(outcome?.Boq);

        /// <summary>Vise l'etape (parametre : ApprovalStepRow).</summary>
        public ICommand ApproveCommand => approveCommand ?? (approveCommand = new RelayCommand(p => Act(p as ApprovalStepRow, reject: false), p => p is ApprovalStepRow && outcome?.Boq != null));

        /// <summary>Demande une correction sur l'etape (commentaire obligatoire).</summary>
        public ICommand RejectCommand => rejectCommand ?? (rejectCommand = new RelayCommand(p => Act(p as ApprovalStepRow, reject: true), p => p is ApprovalStepRow && outcome?.Boq != null));

        public ICommand SaveTeamCommand => saveTeamCommand ?? (saveTeamCommand = new RelayCommand(_ =>
        {
            List<string> Split(string s) => (s ?? string.Empty).Split(new[] { ',', ';', ' ' }, StringSplitOptions.RemoveEmptyEntries).Select(x => x.Trim()).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
            ProjectTeam before = savedApproval.Team;
            bool wasDefined = before.IsDefined;
            if (wasDefined && !before.Approvers.Any(a => string.Equals(a, Environment.UserName, StringComparison.OrdinalIgnoreCase)))
            {
                Status = "Équipe NON modifiée : seul un responsable du projet (" + string.Join(", ", before.Approvers) + ") peut changer les rôles.";
                LoadTeamFields();
                return;
            }
            savedApproval.Team = new ProjectTeam { Preparers = Split(TeamPreparers), Economists = Split(TeamEconomists), Approvers = Split(TeamApprovers), FourEyes = TeamFourEyes };
            RefreshApproval();
            SaveTracking("Équipe du projet enregistrée (métreurs, économistes, responsables).");
        }));

        private void Act(ApprovalStepRow row, bool reject)
        {
            if (row == null || outcome?.Boq == null) return;
            string refused = ApprovalWorkflow.Record(savedApproval, row.Step, Environment.UserName, reject, ApprovalComment, CurrentFingerprint, CurrentPriceHash,
                outcome.Boq.TotalExcludingVat, outcome.Boq.TotalIncludingVat, ProjectIdentity?.Revision, DateTime.Now);
            if (refused != null)
            {
                Status = (reject ? "Demande de correction" : "Visa") + " refusé : " + refused;
                return;
            }
            ApprovalComment = string.Empty;
            RefreshApproval();
            SaveTracking((reject ? "Correction demandée sur « " : "Étape « ") + ApprovalWorkflow.StepName(row.Step) + (reject ? " »." : " » visée par " + Environment.UserName + "."));
        }

        private void LoadTeamFields()
        {
            TeamPreparers = string.Join(", ", savedApproval.Team.Preparers);
            TeamEconomists = string.Join(", ", savedApproval.Team.Economists);
            TeamApprovers = string.Join(", ", savedApproval.Team.Approvers);
            TeamFourEyes = savedApproval.Team.FourEyes;
        }

        /// <summary>Etat du circuit pour le devis de la derniere analyse.</summary>
        private void RefreshApproval()
        {
            ApprovalSteps.Clear();
            ApprovalJournal.Clear();
            LoadTeamFields();
            string cur = outcome?.Boq?.Currency.ToString();
            foreach (ApprovalEvent e in savedApproval.Events.OrderByDescending(e => e.Date).Take(30)) ApprovalJournal.Add(ApprovalWorkflow.Describe(e, cur));
            if (outcome?.Boq == null)
            {
                ApprovalSummary = "Circuit de validation : lancez l'analyse.";
                ApprovalColor = "#FF8FA6C8";
                return;
            }
            ApprovalState s = ApprovalWorkflow.Evaluate(savedApproval, CurrentFingerprint, CurrentPriceHash);
            foreach (StepState st in s.Steps)
                ApprovalSteps.Add(new ApprovalStepRow(st, string.Join(", ", savedApproval.Team.For(st.Step))));
            ApprovalSummary = s.Summary;
            ApprovalColor = s.IsApproved ? "#FF2EBD6B" : "#FFFFC21A";
        }
    }
}

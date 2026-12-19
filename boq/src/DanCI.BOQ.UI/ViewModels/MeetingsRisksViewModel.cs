using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Windows.Input;
using DanCI.BOQ.Core.Diagnostics;
using DanCI.BOQ.Core.Model;
using DanCI.BOQ.Core.Planning;
using DanCI.BOQ.UI.Mvvm;

namespace DanCI.BOQ.UI.ViewModels
{
    /// <summary>Ligne de la liste des reunions.</summary>
    public sealed class MeetingRow : ObservableObject
    {
        private static readonly CultureInfo Fr = CultureInfo.GetCultureInfo("fr-FR");
        private readonly MeetingRiskRegister reg;
        public MeetingRow(Meeting m, MeetingRiskRegister reg) { Meeting = m; this.reg = reg; }
        public Meeting Meeting { get; }
        public string Number => "R" + Meeting.Number.ToString("00");
        public string Date => Meeting.Date.ToString("ddd dd/MM/yyyy", Fr);
        public string Kind => Meeting.Kind ?? string.Empty;
        public string Present => Meeting.Attendees.Count(a => a.Present).ToString(Fr);
        public string Actions => reg.Actions.Count(a => a.MeetingNumber == Meeting.Number).ToString(Fr);
        public string State => Meeting.IsValidated ? "Diffusé" : "Projet";
        public string StateColor => Meeting.IsValidated ? "#FF21E6A1" : "#FFFFC233";
        public void Update() { foreach (string n in new[] { nameof(Date), nameof(Kind), nameof(Present), nameof(Actions), nameof(State), nameof(StateColor) }) Raise(n); }
    }

    /// <summary>Participant modifiable sur place (DataGrid).</summary>
    public sealed class AttendeeRow : ObservableObject
    {
        private readonly Action changed;
        public AttendeeRow(MeetingAttendee a, Action changed) { Attendee = a; this.changed = changed; }
        public MeetingAttendee Attendee { get; }
        private static string N(string s) => string.IsNullOrWhiteSpace(s) ? null : s.Trim();
        public string Name { get => Attendee.Name; set { Attendee.Name = N(value); Raise(); changed(); } }
        public string Company { get => Attendee.Company; set { Attendee.Company = N(value); Raise(); changed(); } }
        public string Role { get => Attendee.Role; set { Attendee.Role = N(value); Raise(); changed(); } }
        public bool Present { get => Attendee.Present; set { Attendee.Present = value; Raise(); changed(); } }
    }

    /// <summary>Ligne d'action.</summary>
    public sealed class ActionRow : ObservableObject
    {
        private static readonly CultureInfo Fr = CultureInfo.GetCultureInfo("fr-FR");
        public ActionRow(ActionItem a) { Action = a; }
        public ActionItem Action { get; }
        public string Number => "A" + Action.Number.ToString("000");
        public string Text => Action.Text ?? string.Empty;
        public string Owner => (Action.Owner ?? string.Empty) + (string.IsNullOrWhiteSpace(Action.Company) ? string.Empty : " (" + Action.Company + ")");
        public string Due => Action.DueDate?.ToString("dd/MM/yyyy", Fr) ?? string.Empty;
        public string Origin => (Action.MeetingNumber.HasValue ? "R" + Action.MeetingNumber.Value.ToString("00") : string.Empty) +
                                (Action.RiskNumber.HasValue ? " K" + Action.RiskNumber.Value.ToString("00") : string.Empty);
        public string Status => Action.StatusText + (Action.IsOverdue(DateTime.Today) ? " — EN RETARD" : Action.DoneOn.HasValue ? " le " + Action.DoneOn.Value.ToString("dd/MM", Fr) : string.Empty);
        public string StatusColor => Action.IsOverdue(DateTime.Today) ? "#FFFF4D6D" : Action.Status == ActionStatus.Done ? "#FF21E6A1" : Action.Status == ActionStatus.Cancelled ? "#FF9AA7B8" : "#FFFFC233";
        public void Update() { foreach (string n in new[] { nameof(Text), nameof(Owner), nameof(Due), nameof(Origin), nameof(Status), nameof(StatusColor) }) Raise(n); }
    }

    /// <summary>Ligne de risque.</summary>
    public sealed class RiskRow : ObservableObject
    {
        public RiskRow(RiskItem r) { Risk = r; }
        public RiskItem Risk { get; }
        public string Number => "K" + Risk.Number.ToString("00");
        public string Title => Risk.Title ?? string.Empty;
        public string Category => Risk.Category ?? string.Empty;
        public string Score => Risk.Score + " — " + Risk.LevelText;
        public string ScoreColor => Risk.Status == RiskStatus.Closed ? "#FF9AA7B8" : Risk.Score >= 12 ? "#FFFF4D6D" : Risk.Score >= 8 ? "#FFFF8A00" : Risk.Score >= 4 ? "#FF5CC8FF" : "#FF21E6A1";
        public string Owner => Risk.Owner ?? string.Empty;
        public string Status => Risk.StatusText + (Risk.IsOverdue(DateTime.Today) ? " — échéance dépassée" : string.Empty);
        public void Update() { foreach (string n in new[] { nameof(Title), nameof(Category), nameof(Score), nameof(ScoreColor), nameof(Owner), nameof(Status) }) Raise(n); }
    }

    /// <summary>
    /// Onglet « Risques et réunions » (0.139.0) : comptes rendus de reunion, actions a suivre, registre des risques.
    /// Tout est saisi par l'utilisateur ; fichier a cote du projet ; la maquette n'est jamais modifiee.
    /// </summary>
    public sealed class MeetingsRisksViewModel : ObservableObject
    {
        private static readonly CultureInfo Fr = CultureInfo.GetCultureInfo("fr-FR");
        public static readonly string[] ActionFilters = { "À faire", "En retard", "Faites", "Toutes" };
        public static readonly string[] Scale = { "1", "2", "3", "4" };
        public static readonly string[] RiskStatuses = { "Ouvert", "Sous surveillance", "Clos" };
        public static IReadOnlyList<string> MeetingKinds => MeetingRiskBook.MeetingKinds;
        public static IReadOnlyList<string> RiskCategories => MeetingRiskBook.RiskCategories;

        private readonly Action<MeetingRiskExportRequest> export;
        private MeetingRiskRegister register = new MeetingRiskRegister();
        private string registerPath, projectPath, projectTitle, currency;
        private bool loading;

        public MeetingsRisksViewModel(Action<MeetingRiskExportRequest> export)
        {
            this.export = export;
            NewMeetingCommand = new RelayCommand(_ => NewMeeting(), _ => CanSave);
            DeleteMeetingCommand = new RelayCommand(_ => Do(() => MeetingRiskBook.DeleteMeeting(register, meeting), "Réunion supprimée.", () => FillMeetings(null)), _ => CanSave && meeting != null && !meeting.IsValidated);
            ValidateMeetingCommand = new RelayCommand(_ => Do(() => MeetingRiskBook.ValidateMeeting(meeting, validateName, DateTime.Now), "Compte rendu diffusé : il n'est plus modifiable.", () => FillMeetings(meeting)),
                _ => CanSave && meeting != null && !meeting.IsValidated);
            AddAttendeeCommand = new RelayCommand(_ => AddAttendee(), _ => CanSave && MeetingEditable);
            RemoveAttendeeCommand = new RelayCommand(_ => RemoveAttendee(), _ => CanSave && MeetingEditable && SelectedAttendee != null);
            AddMeetingActionCommand = new RelayCommand(_ => AddAction(meeting, null, newMeetingAction, () => NewMeetingAction = string.Empty), _ => CanSave && MeetingEditable);
            MinutesCommand = new RelayCommand(_ => DoExport(meeting?.Number), _ => export != null && meeting != null && !string.IsNullOrEmpty(projectPath));
            ExportCommand = new RelayCommand(_ => DoExport(null), _ => export != null && !string.IsNullOrEmpty(projectPath) &&
                                                                       (register.Risks.Count + register.Actions.Count + register.Meetings.Count) > 0);

            NewActionCommand = new RelayCommand(_ => AddAction(null, null, newActionText, () => NewActionText = string.Empty), _ => CanSave);
            ActionDoneCommand = new RelayCommand(_ => SetAction(ActionStatus.Done), _ => CanSave && action != null && action.Status != ActionStatus.Done);
            ActionCancelCommand = new RelayCommand(_ => SetAction(ActionStatus.Cancelled), _ => CanSave && action != null && action.Status != ActionStatus.Cancelled);
            ActionReopenCommand = new RelayCommand(_ => SetAction(ActionStatus.Open), _ => CanSave && action != null && action.Status != ActionStatus.Open);
            DeleteActionCommand = new RelayCommand(_ => Do(() => MeetingRiskBook.DeleteAction(register, action), "Action supprimée.", () => { FillActions(null); FillMeetingActions(); RefreshMeetingRows(); }),
                _ => CanSave && action != null);

            NewRiskCommand = new RelayCommand(_ => NewRisk(), _ => CanSave);
            DeleteRiskCommand = new RelayCommand(_ => Do(() => MeetingRiskBook.DeleteRisk(register, risk), "Risque supprimé.", () => FillRisks(null)), _ => CanSave && risk != null);
            RiskActionCommand = new RelayCommand(_ => AddAction(null, risk, newRiskAction, () => NewRiskAction = string.Empty), _ => CanSave && risk != null);
        }

        private bool CanSave => !string.IsNullOrEmpty(registerPath);

        public ICommand NewMeetingCommand { get; }
        public ICommand DeleteMeetingCommand { get; }
        public ICommand ValidateMeetingCommand { get; }
        public ICommand AddAttendeeCommand { get; }
        public ICommand RemoveAttendeeCommand { get; }
        public ICommand AddMeetingActionCommand { get; }
        public ICommand MinutesCommand { get; }
        public ICommand ExportCommand { get; }
        public ICommand NewActionCommand { get; }
        public ICommand ActionDoneCommand { get; }
        public ICommand ActionCancelCommand { get; }
        public ICommand ActionReopenCommand { get; }
        public ICommand DeleteActionCommand { get; }
        public ICommand NewRiskCommand { get; }
        public ICommand DeleteRiskCommand { get; }
        public ICommand RiskActionCommand { get; }

        public ObservableCollection<MeetingRow> MeetingRows { get; } = new ObservableCollection<MeetingRow>();
        public ObservableCollection<AttendeeRow> Attendees { get; } = new ObservableCollection<AttendeeRow>();
        public ObservableCollection<ActionRow> MeetingActions { get; } = new ObservableCollection<ActionRow>();
        public ObservableCollection<ActionRow> ActionRows { get; } = new ObservableCollection<ActionRow>();
        public ObservableCollection<RiskRow> RiskRows { get; } = new ObservableCollection<RiskRow>();
        public ObservableCollection<string> Lots { get; } = new ObservableCollection<string>();

        private string status = string.Empty;
        public string Status { get => status; private set => Set(ref status, value); }

        // ------------------------------------------------------------------ sections
        private int section;
        public bool IsMeetings { get => section == 0; set { if (value) SetSection(0); } }
        public bool IsActions { get => section == 1; set { if (value) SetSection(1); } }
        public bool IsRisks { get => section == 2; set { if (value) SetSection(2); } }
        private void SetSection(int s)
        {
            section = s;
            Raise(nameof(IsMeetings)); Raise(nameof(IsActions)); Raise(nameof(IsRisks));
            if (s == 1) FillActions(action);
        }

        // ------------------------------------------------------------------ resume
        private string risksText = "0", criticalText = "0", costText = "—", actionsText = "0", overdueText = "0", meetingsText = "0";
        public string RisksText { get => risksText; private set => Set(ref risksText, value); }
        public string CriticalText { get => criticalText; private set => Set(ref criticalText, value); }
        public string CostText { get => costText; private set => Set(ref costText, value); }
        public string ActionsText { get => actionsText; private set => Set(ref actionsText, value); }
        public string OverdueText { get => overdueText; private set => Set(ref overdueText, value); }
        public string MeetingsText { get => meetingsText; private set => Set(ref meetingsText, value); }

        private void Summarize()
        {
            MeetingRiskSummary s = MeetingRiskBook.Summarize(register, DateTime.Today);
            string c = string.IsNullOrWhiteSpace(currency) ? string.Empty : " " + currency;
            RisksText = s.RisksOpen.ToString(Fr);
            CriticalText = s.RisksCritical + " / " + s.RisksHigh;
            CostText = s.OpenRiskCost.ToString("N0", Fr) + c + (s.OpenRisksWithoutCost > 0 ? " (+" + s.OpenRisksWithoutCost + " non estimé)" : string.Empty);
            ActionsText = s.ActionsOpen.ToString(Fr);
            OverdueText = s.ActionsOverdue.ToString(Fr);
            MeetingsText = s.Meetings.ToString(Fr);
            Raise(nameof(RiskActionsText));   // actions liees au risque choisi
        }

        // ------------------------------------------------------------------ utilitaires
        private static string N(string s) => string.IsNullOrWhiteSpace(s) ? null : s.Trim();
        private static DateTime? ParseDate(string s) =>
            DateTime.TryParseExact((s ?? string.Empty).Trim(), new[] { "dd/MM/yyyy", "d/M/yyyy", "dd/MM/yy" }, Fr, DateTimeStyles.None, out DateTime d) ? d.Date : (DateTime?)null;
        private static string Day(DateTime? d) => d?.ToString("dd/MM/yyyy", Fr) ?? string.Empty;

        /// <summary>Date facultative : vide = effacee ; invalide = message, rien ne change.</summary>
        private bool TryDate(string value, out DateTime? d)
        {
            d = null;
            string t = (value ?? string.Empty).Trim();
            if (t.Length == 0) return true;
            d = ParseDate(t);
            if (d.HasValue) return true;
            if (!loading) Status = "Date invalide : écrivez-la comme 06/12/2026.";
            return false;
        }

        private void Do(Func<string> act, string ok, Action after)
        {
            string err = act();
            if (err != null) { Status = err; return; }
            Save();
            after();
            Summarize();
            Status = ok;
            CommandManager.InvalidateRequerySuggested();
        }

        private void Changed()
        {
            if (loading) return;
            Save();
            Summarize();
        }

        // ------------------------------------------------------------------ chargement
        public void Refresh(string path, string title, string currencyCode, IEnumerable<string> lots)
        {
            try
            {
                projectTitle = title;
                currency = currencyCode;
                var lotList = (lots ?? Enumerable.Empty<string>()).Where(v => !string.IsNullOrWhiteSpace(v)).Distinct().ToList();
                if (!Lots.SequenceEqual(lotList)) { Lots.Clear(); foreach (string l in lotList) Lots.Add(l); }
                if (!string.Equals(path, projectPath, StringComparison.OrdinalIgnoreCase))
                {
                    string p = string.IsNullOrEmpty(path) ? null : MeetingRiskStore.PathFor(path);
                    projectPath = path;
                    registerPath = p;
                    register = new MeetingRiskRegister();
                    Status = p == null ? "Enregistrez d'abord le projet : risques et réunions sont gardés à côté du fichier projet." : string.Empty;
                    if (p != null)
                    {
                        MeetingRiskRegister r = MeetingRiskStore.Load(p, new List<BoqIssue>());
                        if (r != null) register = r;
                        else
                        {
                            registerPath = null;   // ne jamais ecraser un fichier illisible
                            Status = "Fichier des risques et réunions illisible : corrigez ou renommez « " + Path.GetFileName(p) + " ». Rien ne sera enregistré.";
                        }
                    }
                    FillMeetings(register.Meetings.OrderByDescending(m => m.Date).ThenByDescending(m => m.Number).FirstOrDefault());
                    FillActions(null);
                    FillRisks(null);
                }
                else
                {
                    foreach (ActionRow a in ActionRows) a.Update();
                    foreach (RiskRow k in RiskRows) k.Update();
                }
                Summarize();
            }
            catch (Exception ex)
            {
                BoqLog.Error("Risques et réunions non chargés.", ex);
                Status = "Risques et réunions non chargés : " + ex.Message;
            }
        }

        private void Save()
        {
            if (string.IsNullOrEmpty(registerPath))
            {
                if (string.IsNullOrEmpty(projectPath)) Status = "Non enregistré : enregistrez d'abord le projet.";
                return;
            }
            try { MeetingRiskStore.Save(registerPath, register); }
            catch (Exception ex)
            {
                BoqLog.Error("Risques et réunions non enregistrés.", ex);
                Status = "NON enregistré : " + ex.Message;
            }
        }

        private void DoExport(int? meetingNumber)
        {
            export?.Invoke(new MeetingRiskExportRequest
            {
                ProjectFilePath = projectPath, ProjectTitle = projectTitle, Currency = currency, Today = DateTime.Today, Register = register, MeetingNumber = meetingNumber
            });
        }

        // ================================================================== REUNIONS
        private Meeting meeting;
        private MeetingRow selectedMeeting;
        public MeetingRow SelectedMeeting
        {
            get => selectedMeeting;
            set { if (Set(ref selectedMeeting, value)) { meeting = value?.Meeting; LoadMeeting(); } }
        }

        public bool HasMeeting => meeting != null;
        public bool MeetingEditable => meeting != null && !meeting.IsValidated;
        public string MeetingTitle => meeting == null ? "Choisissez une réunion ou cliquez « Nouvelle réunion »"
            : "Réunion R" + meeting.Number.ToString("00") + " du " + meeting.Date.ToString("dddd dd MMMM yyyy", Fr) +
              (meeting.IsValidated ? " — diffusée le " + meeting.ValidatedOn.Value.ToString("dd/MM/yyyy", Fr) + " par " + meeting.ValidatedBy : " — projet");

        private void PutMeeting(Action<Meeting> apply, [System.Runtime.CompilerServices.CallerMemberName] string name = null)
        {
            if (loading || meeting == null || meeting.IsValidated) return;
            apply(meeting);
            Raise(name);
            Changed();
            selectedMeeting?.Update();
            Raise(nameof(MeetingTitle));
        }

        public string MeetingDate
        {
            get => meeting == null ? string.Empty : meeting.Date.ToString("dd/MM/yyyy", Fr);
            set { if (TryDate(value, out DateTime? d) && d.HasValue) PutMeeting(m => m.Date = d.Value); }
        }
        public string MeetingKind { get => meeting?.Kind ?? string.Empty; set => PutMeeting(m => m.Kind = N(value)); }
        public string MeetingPlace { get => meeting?.Place ?? string.Empty; set => PutMeeting(m => m.Place = N(value)); }
        public string MeetingNotes { get => meeting?.Notes ?? string.Empty; set => PutMeeting(m => m.Notes = value); }
        public string NextMeeting
        {
            get => Day(meeting?.NextMeeting);
            set { if (TryDate(value, out DateTime? d)) PutMeeting(m => m.NextMeeting = d); }
        }

        private string newMeetingDate = DateTime.Today.ToString("dd/MM/yyyy", CultureInfo.GetCultureInfo("fr-FR"));
        public string NewMeetingDate { get => newMeetingDate; set => Set(ref newMeetingDate, value); }
        private bool copyAttendees = true;
        public bool CopyAttendees { get => copyAttendees; set => Set(ref copyAttendees, value); }
        private string validateName = string.Empty;
        public string ValidateName { get => validateName; set => Set(ref validateName, value); }
        private string newMeetingAction = string.Empty;
        public string NewMeetingAction { get => newMeetingAction; set => Set(ref newMeetingAction, value); }
        private AttendeeRow selectedAttendee;
        public AttendeeRow SelectedAttendee { get => selectedAttendee; set { Set(ref selectedAttendee, value); CommandManager.InvalidateRequerySuggested(); } }

        private void FillMeetings(Meeting keep)
        {
            MeetingRows.Clear();
            foreach (Meeting m in register.Meetings.OrderByDescending(m => m.Date).ThenByDescending(m => m.Number)) MeetingRows.Add(new MeetingRow(m, register));
            selectedMeeting = null;
            SelectedMeeting = keep == null ? null : MeetingRows.FirstOrDefault(r => r.Meeting == keep);
            if (selectedMeeting == null) { meeting = null; LoadMeeting(); }
        }

        private void RefreshMeetingRows() { foreach (MeetingRow r in MeetingRows) r.Update(); }

        private void LoadMeeting()
        {
            loading = true;
            try
            {
                Attendees.Clear();
                if (meeting != null) foreach (MeetingAttendee a in meeting.Attendees) Attendees.Add(new AttendeeRow(a, AttendeeChanged));
                FillMeetingActions();
                foreach (string n in new[] { nameof(HasMeeting), nameof(MeetingEditable), nameof(MeetingTitle), nameof(MeetingDate), nameof(MeetingKind),
                                             nameof(MeetingPlace), nameof(MeetingNotes), nameof(NextMeeting) })
                    Raise(n);
            }
            finally { loading = false; }
            CommandManager.InvalidateRequerySuggested();
        }

        private void FillMeetingActions()
        {
            MeetingActions.Clear();
            foreach (ActionItem a in MeetingRiskBook.ActionsFor(register, meeting)) MeetingActions.Add(new ActionRow(a));
        }

        private void AttendeeChanged()
        {
            if (loading || meeting == null || meeting.IsValidated) return;
            Changed();
            selectedMeeting?.Update();
        }

        private void NewMeeting()
        {
            DateTime? d = ParseDate(newMeetingDate);
            if (!d.HasValue) { Status = "Date de la réunion invalide : écrivez-la comme 06/12/2026."; return; }
            Meeting m = MeetingRiskBook.CreateMeeting(register, d.Value, copyAttendees);
            Save();
            FillMeetings(m);
            Summarize();
            Status = "Réunion R" + m.Number.ToString("00") + " créée" + (m.Attendees.Count > 0 ? " avec les participants de la précédente (cochez les absents)." : ".") +
                     " Les actions encore à faire des réunions précédentes sont reprises dans le compte rendu.";
        }

        private void AddAttendee()
        {
            var a = new MeetingAttendee { Name = "Nouveau participant" };
            meeting.Attendees.Add(a);
            var row = new AttendeeRow(a, AttendeeChanged);
            Attendees.Add(row);
            SelectedAttendee = row;
            Changed();
            selectedMeeting?.Update();
        }

        private void RemoveAttendee()
        {
            meeting.Attendees.Remove(selectedAttendee.Attendee);
            Attendees.Remove(selectedAttendee);
            Changed();
            selectedMeeting?.Update();
        }

        private void AddAction(Meeting m, RiskItem k, string text, Action clear)
        {
            string err = MeetingRiskBook.AddAction(register, text, m, k, DateTime.Today, out ActionItem a);
            if (err != null) { Status = err; return; }
            Save();
            clear();
            FillMeetingActions();
            RefreshMeetingRows();
            FillActions(a);
            Summarize();
            Status = "Action A" + a.Number.ToString("000") + " créée : indiquez le responsable et l'échéance dans « Actions ».";
        }

        // ================================================================== ACTIONS
        private ActionItem action;
        private ActionRow selectedAction;
        public ActionRow SelectedAction
        {
            get => selectedAction;
            set { if (Set(ref selectedAction, value)) { action = value?.Action; LoadAction(); } }
        }

        private string actionFilter = ActionFilters[0];
        public string ActionFilter { get => actionFilter; set { if (Set(ref actionFilter, value)) FillActions(action); } }
        private string newActionText = string.Empty;
        public string NewActionText { get => newActionText; set => Set(ref newActionText, value); }
        private string actionDate = DateTime.Today.ToString("dd/MM/yyyy", CultureInfo.GetCultureInfo("fr-FR"));
        public string ActionDate { get => actionDate; set => Set(ref actionDate, value); }

        public bool HasAction => action != null;
        public bool ActionTextEditable => action != null && register.MeetingOf(action.MeetingNumber)?.IsValidated != true;
        public string ActionTitle => action == null ? "Choisissez une action" : "Action A" + action.Number.ToString("000") + " — " + action.StatusText +
            (action.MeetingNumber.HasValue ? " — décidée en réunion R" + action.MeetingNumber.Value.ToString("00") : string.Empty) +
            (action.RiskNumber.HasValue ? " — risque K" + action.RiskNumber.Value.ToString("00") : string.Empty);

        private void PutAction(Action<ActionItem> apply, [System.Runtime.CompilerServices.CallerMemberName] string name = null)
        {
            if (loading || action == null) return;
            apply(action);
            Raise(name);
            Changed();
            selectedAction?.Update();
            foreach (ActionRow r in MeetingActions.Where(r => r.Action == action)) r.Update();
        }

        public string ActionText
        {
            get => action?.Text ?? string.Empty;
            set { if (!ActionTextEditable) return; if (string.IsNullOrWhiteSpace(value)) { Status = "Le texte de l'action ne peut pas être vide."; return; } PutAction(a => a.Text = value.Trim()); }
        }
        public string ActionOwner { get => action?.Owner ?? string.Empty; set => PutAction(a => a.Owner = N(value)); }
        public string ActionCompany { get => action?.Company ?? string.Empty; set => PutAction(a => a.Company = N(value)); }
        public string ActionNote { get => action?.Note ?? string.Empty; set => PutAction(a => a.Note = N(value)); }
        public string ActionDue
        {
            get => Day(action?.DueDate);
            set { if (TryDate(value, out DateTime? d)) PutAction(a => a.DueDate = d); }
        }

        private bool MatchesAction(ActionItem a)
        {
            switch (Array.IndexOf(ActionFilters, actionFilter))
            {
                case 0: return a.IsOpen;
                case 1: return a.IsOverdue(DateTime.Today);
                case 2: return a.Status == ActionStatus.Done;
                default: return true;
            }
        }

        private void FillActions(ActionItem keep)
        {
            ActionRows.Clear();
            foreach (ActionItem a in register.Actions.Where(MatchesAction).OrderBy(a => a.DueDate ?? DateTime.MaxValue).ThenBy(a => a.Number)) ActionRows.Add(new ActionRow(a));
            ActionRow row = keep == null ? null : ActionRows.FirstOrDefault(r => r.Action == keep);
            if (row == null && keep != null && register.Actions.Contains(keep)) { row = new ActionRow(keep); ActionRows.Add(row); }
            selectedAction = null;
            SelectedAction = row;
            if (row == null) { action = null; LoadAction(); }
        }

        private void LoadAction()
        {
            loading = true;
            try
            {
                foreach (string n in new[] { nameof(HasAction), nameof(ActionTextEditable), nameof(ActionTitle), nameof(ActionText), nameof(ActionOwner),
                                             nameof(ActionCompany), nameof(ActionNote), nameof(ActionDue) })
                    Raise(n);
            }
            finally { loading = false; }
            CommandManager.InvalidateRequerySuggested();
        }

        private void SetAction(ActionStatus st)
        {
            DateTime when = ParseDate(actionDate) ?? DateTime.Today;
            ActionItem keep = action;
            Do(() => MeetingRiskBook.SetActionStatus(keep, st, when), "Action A" + keep.Number.ToString("000") + " : " + (st == ActionStatus.Done ? "faite." : st == ActionStatus.Cancelled ? "annulée." : "rouverte."),
               () => { FillActions(keep); FillMeetingActions(); });
        }

        // ================================================================== RISQUES
        private RiskItem risk;
        private RiskRow selectedRisk;
        public RiskRow SelectedRisk
        {
            get => selectedRisk;
            set { if (Set(ref selectedRisk, value)) { risk = value?.Risk; LoadRisk(); } }
        }

        public bool HasRisk => risk != null;
        public string RiskTitle => risk == null ? "Choisissez un risque ou cliquez « Nouveau risque »"
            : "Risque K" + risk.Number.ToString("00") + " — note " + risk.Score + " (" + risk.LevelText + ") — " + risk.StatusText;
        private string newRiskAction = string.Empty;
        public string NewRiskAction { get => newRiskAction; set => Set(ref newRiskAction, value); }
        public string RiskActionsText => risk == null ? string.Empty : string.Join(Environment.NewLine,
            register.Actions.Where(a => a.RiskNumber == risk.Number).Select(a => "A" + a.Number.ToString("000") + " · " + a.StatusText + " · " + a.Text));

        private void PutRisk(Action<RiskItem> apply, [System.Runtime.CompilerServices.CallerMemberName] string name = null)
        {
            if (loading || risk == null) return;
            apply(risk);
            Raise(name);
            Changed();
            selectedRisk?.Update();
            Raise(nameof(RiskTitle));
        }

        public string RiskName { get => risk?.Title ?? string.Empty; set => PutRisk(k => k.Title = N(value) ?? "Sans titre"); }
        public string RiskDescription { get => risk?.Description ?? string.Empty; set => PutRisk(k => k.Description = N(value)); }
        public string RiskCategory { get => risk?.Category ?? string.Empty; set => PutRisk(k => k.Category = N(value)); }
        public string RiskLot { get => risk?.Lot ?? string.Empty; set => PutRisk(k => k.Lot = N(value)); }
        public string RiskOwner { get => risk?.Owner ?? string.Empty; set => PutRisk(k => k.Owner = N(value)); }
        public string RiskMitigation { get => risk?.Mitigation ?? string.Empty; set => PutRisk(k => k.Mitigation = N(value)); }
        public string RiskProbability
        {
            get => risk == null ? Scale[0] : RiskItem.Clamp(risk.Probability).ToString(Fr);
            set { if (int.TryParse(value, out int v) && v >= 1 && v <= 4) PutRisk(k => k.Probability = v); }
        }
        public string RiskImpact
        {
            get => risk == null ? Scale[0] : RiskItem.Clamp(risk.Impact).ToString(Fr);
            set { if (int.TryParse(value, out int v) && v >= 1 && v <= 4) PutRisk(k => k.Impact = v); }
        }
        public string RiskDue
        {
            get => Day(risk?.DueDate);
            set { if (TryDate(value, out DateTime? d)) PutRisk(k => k.DueDate = d); }
        }
        public string RiskCost
        {
            get => risk?.CostImpact?.ToString("N0", Fr) ?? string.Empty;
            set
            {
                string t = (value ?? string.Empty).Replace(" ", string.Empty).Replace(" ", string.Empty).Replace(" ", string.Empty).Trim();
                if (t.Length == 0) { PutRisk(k => k.CostImpact = null); return; }
                if ((decimal.TryParse(t, NumberStyles.Number, Fr, out decimal v) || decimal.TryParse(t, NumberStyles.Number, CultureInfo.InvariantCulture, out v)) && v >= 0m)
                    PutRisk(k => k.CostImpact = v);
                else if (!loading) Status = "Coût invalide : un nombre positif, ou vide si non estimé.";
            }
        }
        public string RiskDelay
        {
            get => risk?.DelayDays?.ToString(Fr) ?? string.Empty;
            set
            {
                string t = (value ?? string.Empty).Trim();
                if (t.Length == 0) PutRisk(k => k.DelayDays = null);
                else if (int.TryParse(t, NumberStyles.Integer, Fr, out int d) && d >= 0) PutRisk(k => k.DelayDays = d);
                else if (!loading) Status = "Retard invalide : un nombre de jours, ou vide si non estimé.";
            }
        }
        public string RiskStatusChoice
        {
            get => risk == null ? RiskStatuses[0] : RiskStatuses[(int)risk.Status];
            set
            {
                int i = Array.IndexOf(RiskStatuses, value);
                if (i < 0 || loading || risk == null) return;
                MeetingRiskBook.SetRiskStatus(risk, (RiskStatus)i, DateTime.Today);
                Raise();
                Changed();
                selectedRisk?.Update();
                Raise(nameof(RiskTitle));
            }
        }

        private void FillRisks(RiskItem keep)
        {
            RiskRows.Clear();
            foreach (RiskItem k in register.Risks.OrderBy(k => k.Status == RiskStatus.Closed ? 1 : 0).ThenByDescending(k => k.Score).ThenBy(k => k.Number)) RiskRows.Add(new RiskRow(k));
            selectedRisk = null;
            SelectedRisk = keep == null ? null : RiskRows.FirstOrDefault(r => r.Risk == keep);
            if (selectedRisk == null) { risk = null; LoadRisk(); }
        }

        private void LoadRisk()
        {
            loading = true;
            try
            {
                foreach (string n in new[] { nameof(HasRisk), nameof(RiskTitle), nameof(RiskName), nameof(RiskDescription), nameof(RiskCategory), nameof(RiskLot),
                                             nameof(RiskOwner), nameof(RiskMitigation), nameof(RiskProbability), nameof(RiskImpact), nameof(RiskDue), nameof(RiskCost),
                                             nameof(RiskDelay), nameof(RiskStatusChoice), nameof(RiskActionsText) })
                    Raise(n);
            }
            finally { loading = false; }
            CommandManager.InvalidateRequerySuggested();
        }

        private void NewRisk()
        {
            RiskItem k = MeetingRiskBook.CreateRisk(register, DateTime.Today);
            Save();
            FillRisks(k);
            Summarize();
            Status = "Risque K" + k.Number.ToString("00") + " créé : donnez un titre, la probabilité et la gravité (1 à 4), les mesures et un responsable.";
        }
    }
}

using System;
using System.Collections.Generic;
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
    /// <summary>Ligne de l'onglet Suivi : niveau, lot ou tache.</summary>
    public sealed class TrackingRowView : ObservableObject
    {
        private static readonly CultureInfo Fr = CultureInfo.GetCultureInfo("fr-FR");
        private readonly Action<TrackingRowView, string> onCost;
        private string costInput;

        public TrackingRowView(string section, TrackingRow row, IReadOnlyList<PlanTask> tasks, Action<TrackingRowView, string> onCost = null)
        {
            Section = section;
            Row = row;
            Tasks = tasks ?? new PlanTask[0];
            this.onCost = onCost;
            costInput = row.Actual.HasValue ? row.Actual.Value.ToString("0.##", Fr) : string.Empty;
        }

        public string Section { get; }
        public TrackingRow Row { get; }
        /// <summary>Taches couvertes par la ligne (leurs elements sont marques ensemble).</summary>
        public IReadOnlyList<PlanTask> Tasks { get; }
        public string Label => Row.Label;
        public string Budget => Row.Budget.ToString("N0", Fr);
        public string Planned => Row.Planned.ToString("N0", Fr);
        public string Earned => Row.Earned.ToString("N0", Fr);
        public string PlannedPercent => Row.PlannedPercent.ToString("0", Fr) + " %";
        public string ActualPercent => Row.ActualPercent.ToString("0", Fr) + " %";
        public double PlannedBar => Math.Max(0, Math.Min(100, Row.PlannedPercent)) * 1.2;
        public double ActualBar => Math.Max(0, Math.Min(100, Row.ActualPercent)) * 1.2;
        public string Variance => (Row.ScheduleVariance >= 0 ? "+" : string.Empty) + Row.ScheduleVariance.ToString("N0", Fr);
        public string VarianceColor => Row.ScheduleVariance < -0.5m ? "#FFFF4D6D" : Row.ScheduleVariance > 0.5m ? "#FF3DDC84" : "#FF8FA6C8";
        public string Spi => Row.Spi.HasValue ? Row.Spi.Value.ToString("0.00", Fr) : "—";
        public string ElementsText => Row.ElementsDone + " réalisé(s) · " + Row.ElementsInProgress + " en cours · " + Row.ElementsLate + " en retard / " + Row.Elements;
        public bool IsLot => Section == SectionLots;
        public string Cpi => Row.Cpi.HasValue ? Row.Cpi.Value.ToString("0.00", Fr) : "—";

        /// <summary>Depenses reelles du lot (saisie).</summary>
        public string CostInput
        {
            get => costInput;
            set
            {
                if (!IsLot || !Set(ref costInput, value)) return;
                onCost?.Invoke(this, value);
            }
        }

        public const string SectionLevels = "PAR NIVEAU";
        public const string SectionLots = "PAR LOT — saisissez les dépenses réelles pour le suivi des coûts";
        public const string SectionTasks = "PAR TÂCHE (niveau · lot)";
    }

    /// <summary>Segment du diagramme « fait / reste a faire » de l'onglet Suivi.</summary>
    public sealed class TrackingSegment
    {
        public string Label { get; set; }
        public string Color { get; set; }
        public double Width { get; set; }
        public string Percent { get; set; }
        public string Detail { get; set; }
        public string Tooltip => Label + " : " + Percent + " — " + Detail;
        public bool HasWidth => Width >= 1;
    }

    /// <summary>
    /// Ligne du suivi SIMPLE : une tache du planning. L'utilisateur dit le % realise (0, 10, 50, 100...) ; DanCI
    /// en deduit l'etat (realise, en cours, en retard, pas encore fait, non realise a la fin du projet).
    /// </summary>
    public sealed class TrackingTaskRow : ObservableObject
    {
        private static readonly CultureInfo Fr = CultureInfo.GetCultureInfo("fr-FR");
        private readonly Action<TrackingTaskRow, double?> onSet;
        private string input;

        public TrackingTaskRow(string level, PlanTask task, double plannedPercent, double? actualPercent, TrackingState state, Action<TrackingTaskRow, double?> onSet)
        {
            Level = level;
            Task = task;
            PlannedPercentValue = plannedPercent;
            ActualPercentValue = actualPercent;
            State = state;
            this.onSet = onSet;
            input = actualPercent.HasValue ? actualPercent.Value.ToString("0.#", Fr) : string.Empty;
            SetCommand = new RelayCommand(p =>
            {
                string v = p as string;
                onSet?.Invoke(this, v == "-" ? (double?)null : double.Parse(v, CultureInfo.InvariantCulture));
            });
        }

        public string Level { get; }
        public PlanTask Task { get; }
        public double PlannedPercentValue { get; }
        public double? ActualPercentValue { get; }
        public TrackingState State { get; }
        public ICommand SetCommand { get; }

        /// <summary>Nom de la tache sans le niveau (deja dans l'en-tete du groupe).</summary>
        public string Name
        {
            get
            {
                string n = Task.Name ?? Task.LotDesignation ?? string.Empty;
                if (Task.Level != null && n.StartsWith(Task.Level + " · ", StringComparison.Ordinal)) n = n.Substring(Task.Level.Length + 3);
                return n;
            }
        }
        public string Lot => "Lot " + Task.Lot;
        public string LotColor => "#FF" + (Task.Color ?? "#8FA6C8").TrimStart('#');
        public string Dates => Task.Start.ToString("dd/MM/yy", Fr) + " → " + Task.Finish.ToString("dd/MM/yy", Fr);
        public string Planned => PlannedPercentValue.ToString("0", Fr) + " %";
        public double PlannedBar => Math.Max(0, Math.Min(100, PlannedPercentValue)) * 1.2;
        public double ActualBar => Math.Max(0, Math.Min(100, ActualPercentValue ?? 0)) * 1.2;
        public string StateLabel => TrackingReport.Label(State);
        public string StateColor => "#FF" + TrackingReport.Color(State).TrimStart('#');
        public string Gap
        {
            get
            {
                double d = (ActualPercentValue ?? 0) - PlannedPercentValue;
                return Math.Abs(d) < 0.5 ? "=" : (d > 0 ? "+" : string.Empty) + d.ToString("0", Fr) + " pts";
            }
        }
        public string GapColor => (ActualPercentValue ?? 0) + 5 < PlannedPercentValue ? "#FFFF4D6D" : (ActualPercentValue ?? 0) > PlannedPercentValue + 0.5 ? "#FF3DDC84" : "#FF8FA6C8";
        public int ElementCount => Task.Elements.Count;

        /// <summary>% realise saisi (vide = rien n'est fait).</summary>
        public string Input
        {
            get => input;
            set
            {
                if (!Set(ref input, value)) return;
                string t = (value ?? string.Empty).Replace("%", string.Empty).Replace(',', '.').Trim();
                if (t.Length == 0) { onSet?.Invoke(this, null); return; }
                if (double.TryParse(t, NumberStyles.Float, CultureInfo.InvariantCulture, out double v) && v >= 0 && v <= 100) onSet?.Invoke(this, v);
            }
        }
    }

    /// <summary>
    /// SUIVI DE CHANTIER (onglet « Suivi ») : releve de ce qui est realise sur le terrain, par element de la
    /// maquette (selection Revit ou tache entiere), compare au planning et au budget a la date d'etat ;
    /// vue 3D coloree dans Revit.
    /// </summary>
    public sealed partial class BoqWindowViewModel
    {
        private SiteProgressData savedProgress = new SiteProgressData();
        private DateTime trackingDate = DateTime.Today;
        private string inProgressPercent = "50";
        private TrackingRowView selectedTrackingRow;
        private ICommand markSelectionCommand, markRowCommand, trackingViewCommand, selectLateCommand;

        public ObservableCollection<TrackingRowView> TrackingRows { get; } = new ObservableCollection<TrackingRowView>();
        /// <summary>Taches du planning a renseigner (suivi simple), groupees par niveau.</summary>
        public ObservableCollection<TrackingTaskRow> TrackingTasks { get; } = new ObservableCollection<TrackingTaskRow>();
        /// <summary>Diagramme « fait / reste a faire » (part du montant du projet).</summary>
        public ObservableCollection<TrackingSegment> TrackingSegments { get; } = new ObservableCollection<TrackingSegment>();
        public const double TrackingBarWidth = 1000;
        public double TrackingBarTotal => TrackingBarWidth;
        /// <summary>Position du trait « prevu a la date » sur le diagramme.</summary>
        public double TrackingPlannedMarker { get; private set; }
        public string TrackingPlannedMarkerText { get; private set; } = string.Empty;
        public string TrackingDoneHeadline { get; private set; } = string.Empty;
        public ICollectionView TrackingTasksView { get; private set; }
        private TrackingTaskRow selectedTrackingTask;

        // ------------------------------------------------ consultation : filtres rapides et resume repliable
        private string trackingFilter = "all";
        private bool trackingShowSummary;

        /// <summary>Vrai : le resume detaille (legende, explications, notes) est deplie.</summary>
        public bool TrackingShowSummary
        {
            get => trackingShowSummary;
            set => Set(ref trackingShowSummary, value);
        }

        public bool TrackingFilterAll { get => trackingFilter == "all"; set { if (value) SetTrackingFilter("all"); } }
        public bool TrackingFilterLate { get => trackingFilter == "late"; set { if (value) SetTrackingFilter("late"); } }
        public bool TrackingFilterRunning { get => trackingFilter == "running"; set { if (value) SetTrackingFilter("running"); } }
        public bool TrackingFilterUpcoming { get => trackingFilter == "upcoming"; set { if (value) SetTrackingFilter("upcoming"); } }
        public bool TrackingFilterDone { get => trackingFilter == "done"; set { if (value) SetTrackingFilter("done"); } }

        public string TrackingCountAll => "Toutes  " + TrackingTasks.Count;
        public string TrackingCountLate => "En retard  " + TrackingTasks.Count(t => IsLate(t.State));
        public string TrackingCountRunning => "En cours  " + TrackingTasks.Count(t => t.State == TrackingState.InProgress);
        public string TrackingCountUpcoming => "Pas encore fait  " + TrackingTasks.Count(t => t.State == TrackingState.Upcoming);
        public string TrackingCountDone => "Réalisé  " + TrackingTasks.Count(t => IsDone(t.State));

        private static bool IsLate(TrackingState s) => s == TrackingState.Late || s == TrackingState.NotDone;
        private static bool IsDone(TrackingState s) => s == TrackingState.Done || s == TrackingState.DoneAhead;

        private void SetTrackingFilter(string f)
        {
            if (trackingFilter == f) return;
            trackingFilter = f;
            foreach (string n in new[] { nameof(TrackingFilterAll), nameof(TrackingFilterLate), nameof(TrackingFilterRunning), nameof(TrackingFilterUpcoming), nameof(TrackingFilterDone) })
                Raise(n);
            TrackingTasksView?.Refresh();
        }

        private bool TrackingTaskVisible(object o)
        {
            if (!(o is TrackingTaskRow r)) return true;
            switch (trackingFilter)
            {
                case "late": return IsLate(r.State);
                case "running": return r.State == TrackingState.InProgress;
                case "upcoming": return r.State == TrackingState.Upcoming;
                case "done": return IsDone(r.State);
                default: return true;
            }
        }
        private ICommand showTaskCommand;

        public TrackingTaskRow SelectedTrackingTask
        {
            get => selectedTrackingTask;
            set => Set(ref selectedTrackingTask, value);
        }

        /// <summary>Double-clic sur une tache : ses elements selectionnes dans Revit.</summary>
        public ICommand ShowTaskCommand => showTaskCommand ?? (showTaskCommand = new RelayCommand(p =>
        {
            var row = p as TrackingTaskRow ?? SelectedTrackingTask;
            if (row == null || row.Task.Elements.Count == 0) { Status = "Cette tâche n'a pas d'élément dans la maquette."; return; }
            host.RequestSelection(row.Task.Elements.Distinct().ToList());
            Status = row.Task.Name + " : " + row.Task.Elements.Count + " élément(s) sélectionné(s) dans Revit.";
        }));

        /// <summary>% realise d'une tache : enregistre dans le planning du projet (meme donnee que la colonne Reel % du Gantt).</summary>
        private void OnTaskProgress(TrackingTaskRow row, double? percent)
        {
            if (row?.Task == null) return;
            var fr = CultureInfo.GetCultureInfo("fr-FR");
            if (percent.HasValue) savedPlanning.Progress[row.Task.Id] = Math.Max(0, Math.Min(100, percent.Value));
            else if (!savedPlanning.Progress.Remove(row.Task.Id)) return;
            savedProgress.StatusDate = trackingDate;
            string name = row.Task.Name;
            System.Windows.Application.Current?.Dispatcher.BeginInvoke(new Action(() =>
                PlanningChanged(name + " : " + (percent.HasValue ? percent.Value.ToString("0.#", fr) + " % réalisé" : "relevé effacé") + " au " + trackingDate.ToString("dd/MM/yyyy", fr) + ".")));
        }
        public ICollectionView TrackingView { get; private set; }
        public TrackingReport Tracking { get; private set; }

        public string TrackingBudgetText { get; private set; } = "—";
        public string TrackingPlannedText { get; private set; } = "—";
        public string TrackingEarnedText { get; private set; } = "—";
        public string TrackingSpiText { get; private set; } = "—";
        public string TrackingVarianceText { get; private set; } = "—";
        public string TrackingCostText { get; private set; } = "—";
        public string TrackingForecastText { get; private set; } = "—";
        public string TrackingLateText { get; private set; } = "—";
        public string TrackingSummary { get; private set; } = "Lancez l'analyse : le suivi compare le chantier au planning et au budget calculés à partir du modèle.";
        public string TrackingNotes { get; private set; } = string.Empty;
        public string TrackingLegend { get; private set; } = string.Empty;

        /// <summary>Date d'etat du suivi (releve du chantier).</summary>
        public DateTime TrackingDate
        {
            get => trackingDate;
            set
            {
                if (trackingDate == value.Date) return;
                trackingDate = value.Date;
                savedProgress.StatusDate = trackingDate;
                Raise(nameof(TrackingDate));
                RefreshTracking();
                SaveTracking(null);
            }
        }

        /// <summary>Avancement des elements marques « en cours » (%).</summary>
        public string InProgressPercent
        {
            get => inProgressPercent;
            set => Set(ref inProgressPercent, value);
        }

        public TrackingRowView SelectedTrackingRow
        {
            get => selectedTrackingRow;
            set => Set(ref selectedTrackingRow, value);
        }

        /// <summary>Marque la selection Revit : parametre « R » realise, « C » en cours, « N » non commence.</summary>
        public ICommand MarkSelectionCommand => markSelectionCommand ?? (markSelectionCommand = new RelayCommand(p =>
        {
            ElementProgressState state = State(p as string);
            Status = "Lecture de la sélection dans Revit…";
            host.RequestSelectionForTracking((refs, note) =>
            {
                if (refs == null || refs.Count == 0)
                {
                    Status = "Aucun élément sélectionné dans Revit : sélectionnez les éléments réalisés (ou en cours), puis recliquez." + (note != null ? " " + note : string.Empty);
                    return;
                }
                ApplyMarks(refs, state, "sélection Revit (" + refs.Count + " élément(s))", note);
            });
        }, _ => WorkPlan != null && WorkPlan.Tasks.Count > 0));

        /// <summary>Marque tous les elements de la ligne choisie (tache, lot ou niveau).</summary>
        public ICommand MarkRowCommand => markRowCommand ?? (markRowCommand = new RelayCommand(p =>
        {
            TrackingRowView row = SelectedTrackingRow;
            if (row == null) return;
            var refs = row.Tasks.SelectMany(t => t.Elements).Distinct().ToList();
            if (refs.Count == 0)
            {
                Status = row.Label + " : aucun élément Revit rattaché ; saisissez son avancement dans le Gantt (colonne Réel %).";
                return;
            }
            ApplyMarks(refs, State(p as string), row.Label, null);
        }, _ => SelectedTrackingRow != null));

        /// <summary>Vue 3D « DanCI — Suivi de chantier » coloree par etat.</summary>
        public ICommand TrackingViewCommand => trackingViewCommand ?? (trackingViewCommand = new RelayCommand(_ =>
        {
            if (Tracking == null) return;
            var colors = Tracking.States.ToDictionary(kv => kv.Key, kv => TrackingReport.Color(kv.Value));
            host.RequestTrackingView(colors, TrackingLegend);
        }, _ => Tracking != null && Tracking.States.Count > 0));

        /// <summary>Selectionne dans Revit les elements en retard (prevus, non commences).</summary>
        public ICommand SelectLateCommand => selectLateCommand ?? (selectLateCommand = new RelayCommand(_ =>
        {
            var late = Tracking?.States.Where(kv => kv.Value == TrackingState.Late).Select(kv => kv.Key).ToList() ?? new List<ElementRef>();
            if (late.Count == 0) { Status = "Aucun élément en retard au " + trackingDate.ToString("dd/MM/yyyy", CultureInfo.GetCultureInfo("fr-FR")) + "."; return; }
            host.RequestSelection(late);
            Status = late.Count + " élément(s) en retard sélectionné(s) dans Revit.";
        }, _ => Tracking != null));

        private static ElementProgressState State(string code) =>
            code == "R" ? ElementProgressState.Done : code == "C" ? ElementProgressState.InProgress : ElementProgressState.NotStarted;

        private void ApplyMarks(IReadOnlyCollection<ElementRef> refs, ElementProgressState state, string what, string note)
        {
            var fr = CultureInfo.GetCultureInfo("fr-FR");
            double? pct = null;
            if (state == ElementProgressState.InProgress)
            {
                string t = (inProgressPercent ?? string.Empty).Replace("%", string.Empty).Replace(',', '.').Trim();
                if (double.TryParse(t, NumberStyles.Float, CultureInfo.InvariantCulture, out double v) && v > 0 && v < 100) pct = v;
            }
            // Seuls les elements du planning comptent ; les autres sont signales.
            var planned = new HashSet<ElementRef>(WorkPlan?.Tasks.SelectMany(x => x.Elements) ?? Enumerable.Empty<ElementRef>());
            var inPlan = refs.Where(planned.Contains).ToList();
            int outside = refs.Count - inPlan.Count;
            int n = savedProgress.Mark(inPlan, state, trackingDate, pct);
            savedProgress.StatusDate = trackingDate;
            string verb = state == ElementProgressState.Done ? "réalisé(s)" : state == ElementProgressState.InProgress ? "en cours" + (pct.HasValue ? " (" + pct.Value.ToString("0", fr) + " %)" : " (50 %)") : "non commencé(s) (relevé effacé)";
            RefreshTracking();
            LoadPlanning(outcome, keepStatus: true); // Gantt : avancement reel et retards
            SaveTracking(what + " : " + n + " élément(s) " + verb + " au " + trackingDate.ToString("dd/MM/yyyy", fr) +
                         (outside > 0 ? " — " + outside + " élément(s) hors planning ignoré(s)" : string.Empty) + (note != null ? " — " + note : string.Empty) + ".");
        }

        private void OnActualCost(TrackingRowView row, string text)
        {
            if (row?.Row?.Lot == null) return;
            string t = (text ?? string.Empty).Replace(" ", string.Empty).Replace(' '.ToString(), string.Empty).Replace(',', '.').Trim();
            if (t.Length == 0) savedProgress.ActualCosts.Remove(row.Row.Lot);
            else if (decimal.TryParse(t, NumberStyles.Number, CultureInfo.InvariantCulture, out decimal v) && v >= 0) savedProgress.ActualCosts[row.Row.Lot] = v;
            else { Status = "Dépense « " + text + " » : saisissez un montant."; return; }
            RefreshTracking();
            SaveTracking("Dépenses réelles du lot " + row.Row.Lot + " enregistrées.");
        }

        private void SaveTracking(string message)
        {
            if (!string.IsNullOrEmpty(ProjectFilePath)) host.RequestSaveProject(BuildProjectFile());
            if (message != null) Status = message + (string.IsNullOrEmpty(ProjectFilePath) ? " (fichier projet absent : relevé non enregistré)" : " Enregistré dans le projet.");
        }

        /// <summary>Recalcule le suivi a la date d'etat.</summary>
        private void RefreshTracking()
        {
            var fr = CultureInfo.GetCultureInfo("fr-FR");
            if (TrackingView == null)
            {
                TrackingView = CollectionViewSource.GetDefaultView(TrackingRows);
                TrackingView.GroupDescriptions.Add(new PropertyGroupDescription(nameof(TrackingRowView.Section)));
                Raise(nameof(TrackingView));
            }
            TrackingRows.Clear();
            Tracking = null;
            if (WorkPlan == null || WorkPlan.Tasks.Count == 0 || outcome?.Boq == null)
            {
                DanCI.BOQ.UI.Chart.ViewChartViewModel.Current.SetTracking(null);
                TrackingTasks.Clear();
                Raise(nameof(Tracking));
                RefreshSituation();
                return;
            }
            Tracking = SiteTracking.Build(WorkPlan, outcome.Boq, savedProgress, trackingDate);
            DanCI.BOQ.UI.Chart.ViewChartViewModel.Current.SetTracking(Tracking); // panneau « Diagramme » de Revit, mode Suivi
            string cur = outcome.Boq.Currency.ToString();
            TrackingRow p = Tracking.Project;
            TrackingBudgetText = p.Budget.ToString("N0", fr) + " " + cur;
            TrackingPlannedText = p.PlannedPercent.ToString("0", fr) + " %  ·  " + p.Planned.ToString("N0", fr) + " " + cur;
            TrackingEarnedText = p.ActualPercent.ToString("0", fr) + " %  ·  " + p.Earned.ToString("N0", fr) + " " + cur;
            int lateTasks = Tracking.TaskStates.Values.Count(v => v == TrackingState.Late || v == TrackingState.NotDone);
            TrackingLateText = lateTasks + " / " + WorkPlan.Tasks.Count;
            TrackingSpiText = p.Spi.HasValue ? p.Spi.Value.ToString("0.00", fr) + (p.Spi.Value >= 0.98 ? " · dans les temps" : " · en retard") : "—";
            double gapPts = p.ActualPercent - p.PlannedPercent;
            TrackingVarianceText = (gapPts >= 0 ? "+" : string.Empty) + gapPts.ToString("0", fr) + " pts  ·  " + (p.ScheduleVariance >= 0 ? "+" : string.Empty) + p.ScheduleVariance.ToString("N0", fr) + " " + cur;
            TrackingCostText = p.Actual.HasValue
                ? p.Actual.Value.ToString("N0", fr) + " " + cur + " · CPI " + (p.Cpi.HasValue ? p.Cpi.Value.ToString("0.00", fr) : "—") +
                  (Tracking.EstimateAtCompletion.HasValue ? " · fin estimée " + Tracking.EstimateAtCompletion.Value.ToString("N0", fr) : string.Empty)
                : "non saisies";
            TrackingForecastText = Tracking.ForecastFinish.HasValue ? Tracking.ForecastFinish.Value.ToString("dd/MM/yyyy", fr) + " (prévue " + WorkPlan.FinishDate.ToString("dd/MM/yyyy", fr) + ")" : "—";
            var counts = Tracking.States.GroupBy(kv => kv.Value).ToDictionary(g => g.Key, g => g.Count());
            TrackingLegend = string.Join(" · ", new[] { TrackingState.Done, TrackingState.DoneAhead, TrackingState.InProgress, TrackingState.Late, TrackingState.Upcoming, TrackingState.NotDone }
                .Select(s => TrackingReport.Label(s) + " (" + (counts.TryGetValue(s, out int c) ? c : 0) + ")"));
            TrackingSummary = "Date d'état : " + trackingDate.ToString("dddd dd MMMM yyyy", fr) + " (jour " + Tracking.StatusDay + " / " + WorkPlan.TotalDays + ")  ·  " +
                              Tracking.ReportedTasks + " tâche(s) renseignée(s) sur " + WorkPlan.Tasks.Count + "  ·  " + TrackingLegend;
            TrackingNotes = string.Join("  ", Tracking.Notes);

            // Diagramme « fait / reste a faire » : part de chaque etat dans le montant du projet (a defaut, dans les durees).
            TrackingSegments.Clear();
            {
                bool byAmount = WorkPlan.Tasks.Sum(t => t.Amount) > 0m;
                double Weight(PlanTask t) => byAmount ? (double)t.Amount : Math.Max(1, t.DurationDays);
                double total = WorkPlan.Tasks.Sum(Weight);
                double done = 0, prog = 0, late = 0, todo = 0, notDone = 0;
                foreach (PlanTask t in WorkPlan.Tasks)
                {
                    double w = Weight(t);
                    double a = (Tracking.TaskActualPercent.TryGetValue(t.Id, out double ap) ? ap : 0) / 100.0;
                    done += w * a;
                    double rest = w * (1 - a);
                    switch (Tracking.TaskStates.TryGetValue(t.Id, out TrackingState st) ? st : TrackingState.Upcoming)
                    {
                        case TrackingState.Late: late += rest; break;
                        case TrackingState.NotDone: notDone += rest; break;
                        case TrackingState.InProgress: prog += rest; break;
                        default: todo += rest; break;
                    }
                }
                string unit = byAmount ? " " + cur : " j";
                void Seg(string label, string color, double v, string detail)
                {
                    double share = total > 0 ? v / total : 0;
                    TrackingSegments.Add(new TrackingSegment
                    {
                        Label = label, Color = color, Width = share * TrackingBarWidth, Percent = (share * 100).ToString("0", fr) + " %",
                        Detail = detail + " (" + v.ToString("N0", fr) + unit + ")"
                    });
                }
                Seg("Fait", "#FF2EBD6B", done, "ce qui est réalisé sur le chantier");
                Seg("Reste — en cours", "#FFFFC21A", prog, "reste à faire sur les tâches commencées, dans les temps");
                Seg("Reste — en retard", "#FFF0306E", late, "reste à faire sur les tâches en retard");
                Seg("Pas encore fait", "#FF5F7AA0", todo, "tâches prévues plus tard, pas encore commencées");
                if (notDone > 0) Seg("Non réalisé (fin du projet)", "#FF8B1E3F", notDone, "ce qui n'a pas été fait à la fin du projet");
                double plannedShare = total > 0 ? WorkPlan.Tasks.Sum(t => Weight(t) * (Tracking.TaskPlannedPercent.TryGetValue(t.Id, out double pp) ? pp : 0) / 100.0) / total : 0;
                TrackingPlannedMarker = plannedShare * TrackingBarWidth;
                TrackingPlannedMarkerText = "prévu à la date : " + (plannedShare * 100).ToString("0", fr) + " %";
                double doneShare = total > 0 ? done / total : 0;
                TrackingDoneHeadline = (doneShare * 100).ToString("0", fr) + " % fait  ·  " + ((1 - doneShare) * 100).ToString("0", fr) + " % reste à faire" +
                                       (byAmount ? "  (part du montant du projet)" : "  (part des durées)");
            }

            // Suivi simple : une ligne par tache du planning, niveau par niveau.
            if (TrackingTasksView == null)
            {
                TrackingTasksView = CollectionViewSource.GetDefaultView(TrackingTasks);
                TrackingTasksView.GroupDescriptions.Add(new PropertyGroupDescription(nameof(TrackingTaskRow.Level)));
                TrackingTasksView.Filter = TrackingTaskVisible;
                Raise(nameof(TrackingTasksView));
            }
            TrackingTasks.Clear();
            var levelsOrdered = PlanLevels.Build(WorkPlan, outcome.LevelElevations);
            string LevelHeader(PlanTask t)
            {
                string lv = PlanLevels.LevelOf(WorkPlan, t);
                var l = levelsOrdered.FirstOrDefault(x => x.Name == lv);
                return l == null ? "INSTALLATION ET LOTS GÉNÉRAUX" : ("NIVEAU " + l.Number + " — " + l.Label).ToUpperInvariant();
            }
            int LevelRank(PlanTask t)
            {
                string lv = PlanLevels.LevelOf(WorkPlan, t);
                int i = levelsOrdered.FindIndex(x => x.Name == lv);
                return i < 0 ? (t.Lot == "00" ? -1 : 999) : i;
            }
            foreach (PlanTask t in WorkPlan.Tasks.OrderBy(LevelRank).ThenBy(t => t.StartDay).ThenBy(t => t.Lot, StringComparer.Ordinal))
            {
                double planned = Tracking.TaskPlannedPercent.TryGetValue(t.Id, out double pp) ? pp : 0;
                double? actual = savedPlanning.Progress.TryGetValue(t.Id, out double ap) ? ap : (double?)null;
                TrackingState st = Tracking.TaskStates.TryGetValue(t.Id, out TrackingState s0) ? s0 : TrackingState.Upcoming;
                TrackingTasks.Add(new TrackingTaskRow(LevelHeader(t), t, planned, actual, st, OnTaskProgress));
            }

            foreach (TrackingRow r in Tracking.Levels)
            {
                string level = r.Key.StartsWith("niv:", StringComparison.Ordinal) ? r.Key.Substring(4) : null;
                TrackingRows.Add(new TrackingRowView(TrackingRowView.SectionLevels, r,
                    WorkPlan.Tasks.Where(t => level == "-" ? PlanLevels.LevelOf(WorkPlan, t) == null : PlanLevels.LevelOf(WorkPlan, t) == level).ToList()));
            }
            foreach (TrackingRow r in Tracking.Lots)
                TrackingRows.Add(new TrackingRowView(TrackingRowView.SectionLots, r, WorkPlan.Tasks.Where(t => t.Lot == r.Lot).ToList(), OnActualCost));
            foreach (TrackingRow r in Tracking.Tasks)
                TrackingRows.Add(new TrackingRowView(TrackingRowView.SectionTasks, r, WorkPlan.Tasks.Where(t => t.Id == r.Key).ToList()));
            foreach (string n in new[] { nameof(Tracking), nameof(TrackingBudgetText), nameof(TrackingPlannedText), nameof(TrackingEarnedText), nameof(TrackingSpiText),
                                         nameof(TrackingVarianceText), nameof(TrackingCostText), nameof(TrackingForecastText), nameof(TrackingLateText), nameof(TrackingPlannedMarker), nameof(TrackingPlannedMarkerText), nameof(TrackingDoneHeadline), nameof(TrackingSummary), nameof(TrackingNotes), nameof(TrackingLegend),
                                         nameof(TrackingCountAll), nameof(TrackingCountLate), nameof(TrackingCountRunning), nameof(TrackingCountUpcoming), nameof(TrackingCountDone) })
                Raise(n);
            RefreshSituation();
        }
    }
}

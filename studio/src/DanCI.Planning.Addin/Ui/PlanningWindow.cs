using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Media;
using DanCI.Planning.Addin.Revit;
using DanCI.Planning.Core;
using DanCI.Planning.Export;
using DanCI.Studio.Common;
using DanCI.Studio.RevitCommon.Ui;
using UIDocument = Autodesk.Revit.UI.UIDocument;

namespace DanCI.Planning.Addin.Ui
{
    /// <summary>
    /// Fenetre de BIM Planning : import du planning, regles de rattachement par tache, controles, date et mode 4D,
    /// couleurs dans la vue active, selection, rapports. Tout est enregistre a cote de la maquette.
    /// </summary>
    internal sealed class PlanningWindow : Window
    {
        private readonly UIDocument uidoc;
        private readonly Localizer tr;
        private readonly StudioProjectSettings settings;
        private readonly string projectPath;
        private PlanningProject project;
        private List<ModelElementInfo> elements = new List<ModelElementInfo>();
        private ModelChoices choices = new ModelChoices();
        private LinkResult links = new LinkResult();
        private readonly List<LocalText> importNotes = new List<LocalText>();

        private readonly StackPanel banners = new StackPanel();
        private readonly TextBlock sourceText;
        private readonly DataGrid tasks = new DataGrid();
        private readonly StackPanel rulePanel = new StackPanel { Margin = new Thickness(12, 0, 0, 0) };
        private readonly DatePicker datePicker = new DatePicker { Width = 130, Margin = new Thickness(0, 0, 8, 0) };
        private readonly Slider slider = new Slider { Width = 360, Margin = new Thickness(0, 4, 8, 0), IsSnapToTickEnabled = true, TickFrequency = 1 };
        private readonly ComboBox step = new ComboBox { Width = 110, Margin = new Thickness(0, 0, 8, 0) };
        private readonly ComboBox mode = new ComboBox { Width = 190, Margin = new Thickness(0, 0, 8, 0) };
        private readonly TextBlock legend;
        private readonly TextBlock status;
        private bool syncing;

        public PlanningWindow(UIDocument uidoc, Localizer tr, StudioProjectSettings settings)
        {
            this.uidoc = uidoc;
            this.tr = tr;
            this.settings = settings;
            projectPath = PlanningProject.PathFor(uidoc.Document.PathName);
            Title = tr.T("plan.window.title") + " — " + uidoc.Document.Title;
            Width = 1240;
            Height = 820;
            UiKit.Themed(this);
            sourceText = UiKit.Label(string.Empty, true);
            legend = UiKit.Label(string.Empty);
            status = UiKit.Label(string.Empty, true);

            var root = new DockPanel { Margin = new Thickness(18) };
            var top = new StackPanel();
            top.Children.Add(UiKit.Title(tr.T("plan.window.title")));
            top.Children.Add(UiKit.Label(tr.T("plan.window.intro"), true));
            top.Children.Add(UiKit.Row(UiKit.Button(tr.T("plan.window.import"), (s, e) => Import(), true),
                                       UiKit.Button(tr.T("plan.window.reread"), (s, e) => ReadModel()), sourceText));
            top.Children.Add(banners);
            DockPanel.SetDock(top, Dock.Top);
            root.Children.Add(top);

            var bottom = new StackPanel();
            step.Items.Add(tr.T("plan.step.day"));
            step.Items.Add(tr.T("plan.step.week"));
            step.Items.Add(tr.T("plan.step.month"));
            step.SelectedIndex = 1;
            mode.Items.Add(tr.T("plan.mode.planned"));
            mode.Items.Add(tr.T("plan.mode.actual"));
            mode.SelectionChanged += (s, e) =>
            {
                if (syncing || project == null) return;
                project.Mode = mode.SelectedIndex == 1 ? FourDMode.Actual : FourDMode.Planned;
                Save();
                RefreshStates();
            };
            datePicker.SelectedDateChanged += (s, e) =>
            {
                if (syncing || datePicker.SelectedDate == null) return;
                SetDate(datePicker.SelectedDate.Value);
            };
            slider.ValueChanged += (s, e) =>
            {
                if (syncing || project?.Schedule?.FirstDate == null) return;
                SetDate(project.Schedule.FirstDate.Value.Date.AddDays(slider.Value));
            };
            bottom.Children.Add(UiKit.Row(UiKit.Label(tr.T("plan.window.date")), datePicker, slider,
                UiKit.Button("◀", (s, e) => Step(-1)), UiKit.Button("▶", (s, e) => Step(1)), step, mode));
            bottom.Children.Add(legend);
            bottom.Children.Add(UiKit.Row(
                UiKit.Button(tr.T("plan.window.paint"), (s, e) => Paint(), true),
                UiKit.Button(tr.T("plan.window.clear"), (s, e) => ClearColors()),
                UiKit.Button(tr.T("plan.window.select_task"), (s, e) => SelectTask()),
                UiKit.Button(tr.T("plan.window.select_unlinked"), (s, e) => SelectUnlinked()),
                UiKit.Button(tr.T("plan.window.excel"), (s, e) => Export(true)),
                UiKit.Button(tr.T("plan.window.csv"), (s, e) => Export(false)),
                UiKit.Button(tr.T("plan.window.close"), (s, e) => Close())));
            bottom.Children.Add(status);
            DockPanel.SetDock(bottom, Dock.Bottom);
            root.Children.Add(bottom);

            var body = new Grid { Margin = new Thickness(0, 6, 0, 6) };
            body.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(3, GridUnitType.Star) });
            body.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(2, GridUnitType.Star) });
            SetupTasks();
            body.Children.Add(tasks);
            var scroll = new ScrollViewer { Content = rulePanel, VerticalScrollBarVisibility = ScrollBarVisibility.Auto };
            Grid.SetColumn(scroll, 1);
            body.Children.Add(scroll);
            root.Children.Add(body);
            Content = root;
            Loaded += (s, e) => Start();
        }

        // ------------------------------------------------------------------ chargement

        private void Start()
        {
            var problems = new List<string>();
            project = PlanningProject.Load(projectPath, problems);
            foreach (string p in problems) Host.Log.Warn("Projet 4D : " + p);
            if (projectPath == null) banners.Children.Add(UiKit.Banner(tr.T("plan.window.unsaved_model")));
            ReadModel();
        }

        private void ReadModel()
        {
            try
            {
                choices = new ModelChoices();
                using (var progress = DanCI.BOQ.UI.Progress.ProgressDialog.Start("DanCI BIM Planning"))
                    elements = ElementReader.Read(uidoc.Document, project.ParametersToRead(), choices, progress);
                Host.Log.Info("Éléments lus : " + elements.Count);
                Refresh();
            }
            catch (OperationCanceledException)
            {
                status.Text = string.Empty;
            }
            catch (Exception ex)
            {
                Host.Log.Error("Lecture de la maquette.", ex);
                UiKit.Message(Title, tr.T("plan.window.failed", ex.Message, Host.Log.CurrentFile), true);
            }
        }

        private void Import()
        {
            var dlg = new Microsoft.Win32.OpenFileDialog { Filter = tr.T("plan.window.import_filter") };
            if (dlg.ShowDialog(this) != true) return;
            try
            {
                ImportResult r = PlanImporter.ReadFile(dlg.FileName);
                importNotes.Clear();
                importNotes.AddRange(r.Problems);
                if (r.Schedule.Activities.Count == 0)
                {
                    UiKit.Message(Title, tr.T("plan.window.import_empty", string.Join(Environment.NewLine, r.Problems.Select(p => p.Render(tr)))), true);
                    return;
                }
                project.ReplaceSchedule(r.Schedule);
                Save();
                Host.Log.Info("Planning importé : " + dlg.FileName + " (" + r.Schedule.Activities.Count + " tâches, " + r.Problems.Count + " remarque(s)).");
                status.Text = tr.T("plan.window.imported", r.Schedule.Activities.Count, r.Problems.Count);
                Refresh();
            }
            catch (NotSupportedException)
            {
                UiKit.Message(Title, tr.T("plan.window.import_format"), true);
            }
            catch (Exception ex)
            {
                Host.Log.Error("Import du planning.", ex);
                UiKit.Message(Title, tr.T("plan.window.import_failed", ex.Message), true);
            }
        }

        private void Save()
        {
            if (projectPath == null) return;
            try { project.Save(projectPath); }
            catch (Exception ex)
            {
                Host.Log.Warn("Projet 4D non enregistré : " + ex.Message);
                status.Text = ex.Message;
            }
        }

        // ------------------------------------------------------------------ affichage

        private sealed class TaskRow
        {
            public PlanActivity Activity { get; set; }
            public FourDState State { get; set; }
            public string Code { get; set; }
            public string Name { get; set; }
            public string Start { get; set; }
            public string Finish { get; set; }
            public string Percent { get; set; }
            public int Elements { get; set; }
            public string StateText { get; set; }
        }

        private void SetupTasks()
        {
            tasks.AutoGenerateColumns = false;
            tasks.IsReadOnly = true;
            tasks.SelectionMode = DataGridSelectionMode.Single;
            tasks.HeadersVisibility = DataGridHeadersVisibility.Column;
            tasks.CanUserAddRows = false;
            foreach (var (key, path, star) in new[] { ("plan.col.code", "Code", false), ("plan.col.name", "Name", true), ("plan.col.start", "Start", false),
                                                     ("plan.col.finish", "Finish", false), ("plan.col.percent", "Percent", false), ("plan.col.elements", "Elements", false),
                                                     ("plan.col.state", "StateText", false) })
                tasks.Columns.Add(new DataGridTextColumn { Header = tr.T(key), Binding = new Binding(path), Width = star ? new DataGridLength(1, DataGridLengthUnitType.Star) : DataGridLength.Auto });
            tasks.LoadingRow += (s, e) =>
            {
                if (e.Row.Item is TaskRow r) e.Row.Background = Brush(r.State);
            };
            tasks.SelectionChanged += (s, e) => ShowRules();
        }

        private static Brush Brush(FourDState s)
        {
            Color c = s == FourDState.Done ? Color.FromArgb(45, 46, 160, 90) : s == FourDState.InProgress ? Color.FromArgb(55, 255, 152, 0)
                    : s == FourDState.Late ? Color.FromArgb(55, 220, 50, 90) : Color.FromArgb(0, 0, 0, 0);
            var b = new SolidColorBrush(c);
            b.Freeze();
            return b;
        }

        private DateTime CurrentDate => project?.LastDate ?? project?.Schedule?.StatusDate ?? project?.Schedule?.FirstDate ?? DateTime.Today;

        private void Refresh()
        {
            banners.Children.Clear();
            if (projectPath == null) banners.Children.Add(UiKit.Banner(tr.T("plan.window.unsaved_model")));
            PlanSchedule s = project.Schedule;
            if (s == null)
            {
                sourceText.Text = tr.T("plan.window.no_schedule");
                tasks.ItemsSource = null;
                rulePanel.Children.Clear();
                legend.Text = tr.T("plan.window.elements_read", elements.Count);
                return;
            }
            links = Linker.Resolve(s, project.Rules, elements);
            sourceText.Text = tr.T("plan.window.source", s.SourceFile ?? "?", tr.T("plan.format." + s.Format.ToString().ToLowerInvariant()), s.Activities.Count,
                                   s.StatusDate.HasValue ? s.StatusDate.Value.ToString("dd/MM/yyyy", CultureInfo.InvariantCulture) : tr.T("plan.report.none"));
            foreach (LocalText n in Notes().Take(8)) banners.Children.Add(UiKit.Banner(n.Render(tr)));
            syncing = true;
            try
            {
                mode.SelectedIndex = project.Mode == FourDMode.Actual ? 1 : 0;
                if (s.FirstDate.HasValue && s.LastDate.HasValue)
                {
                    slider.Minimum = 0;
                    slider.Maximum = Math.Max(1, (s.LastDate.Value.Date - s.FirstDate.Value.Date).TotalDays);
                }
            }
            finally
            {
                syncing = false;
            }
            RefreshStates();
        }

        /// <summary>Remarques : import et controles du rattachement.</summary>
        private List<LocalText> Notes()
        {
            var n = new List<LocalText>(importNotes);
            if (links.Unlinked.Count > 0) n.Add(new LocalText("plan.check.unlinked_n", links.Unlinked.Count, links.ElementCount));
            if (links.MultiLinked.Count > 0) n.Add(new LocalText("plan.check.multi_n", links.MultiLinked.Count));
            if (links.TasksWithoutElements.Count > 0) n.Add(new LocalText("plan.check.empty_tasks_n", links.TasksWithoutElements.Count));
            if (links.OrphanRules.Count > 0) n.Add(new LocalText("plan.check.orphans_n", links.OrphanRules.Count, string.Join(", ", links.OrphanRules.Select(r => r.TaskCode).Distinct().Take(10))));
            if (links.MissingManualElements > 0) n.Add(new LocalText("plan.check.missing_manual_n", links.MissingManualElements));
            if (project.Mode == FourDMode.Actual && project.Schedule?.StatusDate != null && CurrentDate.Date > project.Schedule.StatusDate.Value.Date)
                n.Add(new LocalText("plan.check.after_status", project.Schedule.StatusDate.Value.ToString("dd/MM/yyyy", CultureInfo.InvariantCulture)));
            return n;
        }

        private void RefreshStates()
        {
            PlanSchedule s = project.Schedule;
            if (s == null) return;
            DateTime date = CurrentDate;
            syncing = true;
            try
            {
                datePicker.SelectedDate = date;
                if (s.FirstDate.HasValue) slider.Value = Math.Max(slider.Minimum, Math.Min(slider.Maximum, (date.Date - s.FirstDate.Value.Date).TotalDays));
            }
            finally
            {
                syncing = false;
            }
            string selected = (tasks.SelectedItem as TaskRow)?.Code;
            var rows = s.Activities.Select(a =>
            {
                FourDState st = FourDEngine.StateOf(a, date, project.Mode, s.StatusDate);
                return new TaskRow
                {
                    Activity = a,
                    State = st,
                    Code = a.Code,
                    Name = a.Name + (string.IsNullOrWhiteSpace(a.Wbs) ? string.Empty : "  (" + a.Wbs + ")"),
                    Start = a.Start?.ToString("dd/MM/yyyy", CultureInfo.InvariantCulture),
                    Finish = a.Finish?.ToString("dd/MM/yyyy", CultureInfo.InvariantCulture),
                    Percent = a.PercentComplete.HasValue ? a.PercentComplete.Value.ToString("0", CultureInfo.InvariantCulture) + " %" : string.Empty,
                    Elements = links.ElementsByTask.TryGetValue(a.Code, out var list) ? list.Count : 0,
                    StateText = PlanningWorkbook.StateLabel(st, tr)
                };
            }).ToList();
            tasks.ItemsSource = rows;
            TaskRow again = rows.FirstOrDefault(r => r.Code == selected) ?? rows.FirstOrDefault();
            if (again != null) tasks.SelectedItem = again;
            Dictionary<FourDState, int> count = FourDEngine.Count(FourDEngine.ElementStates(s, links, date, project.Mode));
            legend.Text = tr.T("plan.window.legend", count[FourDState.Done], count[FourDState.InProgress], count[FourDState.Late], count[FourDState.NotStarted],
                               links.Unlinked.Count, links.LinkedPercent.ToString("0.#", tr.Culture));
        }

        private void SetDate(DateTime d)
        {
            project.LastDate = d.Date;
            Save();
            RefreshStates();
        }

        private void Step(int direction)
        {
            DateTime d = CurrentDate;
            d = step.SelectedIndex == 0 ? d.AddDays(direction) : step.SelectedIndex == 1 ? d.AddDays(7 * direction) : d.AddMonths(direction);
            SetDate(d);
            if (FourDPainter.CanPaint(uidoc.Document.ActiveView)) Paint();
        }

        // ------------------------------------------------------------------ regles

        private PlanActivity SelectedTask => (tasks.SelectedItem as TaskRow)?.Activity;

        private void ShowRules()
        {
            rulePanel.Children.Clear();
            PlanActivity a = SelectedTask;
            if (a == null) return;
            rulePanel.Children.Add(UiKit.Title(a.Code + " — " + a.Name, 15));
            if (!string.IsNullOrWhiteSpace(a.Wbs)) rulePanel.Children.Add(UiKit.Label(a.Wbs, true));
            int linked = links.ElementsByTask.TryGetValue(a.Code, out var list) ? list.Count : 0;
            rulePanel.Children.Add(UiKit.Label(tr.T("plan.window.task_elements", linked)));
            rulePanel.Children.Add(UiKit.Ink(new TextBlock { Text = tr.T("plan.window.rules"), FontWeight = FontWeights.SemiBold, Margin = new Thickness(0, 10, 0, 4) }, "Fx.Ink.Strong"));
            var mine = project.Rules.Where(r => string.Equals(r.TaskCode, a.Code, StringComparison.OrdinalIgnoreCase)).ToList();
            if (mine.Count == 0) rulePanel.Children.Add(UiKit.Label(tr.T("plan.window.no_rule"), true));
            foreach (LinkRule r in mine)
            {
                LinkRule rule = r;
                var remove = UiKit.Button("✕", (s, e) => { project.Rules.Remove(rule); Changed(); });
                remove.MinWidth = 30;
                remove.Padding = new Thickness(6, 2, 6, 2);
                rulePanel.Children.Add(UiKit.Row(remove, UiKit.Label(Describe(rule))));
            }

            rulePanel.Children.Add(UiKit.Ink(new TextBlock { Text = tr.T("plan.window.add_rule"), FontWeight = FontWeights.SemiBold, Margin = new Thickness(0, 12, 0, 4) }, "Fx.Ink.Strong"));
            var level = Combo(new[] { (string.Empty, tr.T("plan.window.any_level")) }.Concat(choices.Levels.Select(l => (l, l))));
            var category = Combo(new[] { (string.Empty, tr.T("plan.window.any_category")) }.Concat(choices.Categories));
            rulePanel.Children.Add(UiKit.Row(level, category, UiKit.Button(tr.T("plan.window.add"), (s, e) =>
            {
                string l = (level.SelectedItem as Item)?.Code, c = (category.SelectedItem as Item)?.Code;
                if (string.IsNullOrEmpty(l) && string.IsNullOrEmpty(c)) { status.Text = tr.T("plan.window.rule_empty"); return; }
                Add(new LinkRule { TaskCode = a.Code, Kind = LinkKind.LevelCategory, Level = l, Category = c });
            })));
            if (choices.Phases.Count > 0)
            {
                var phase = Combo(choices.Phases.Select(p => (p, p)));
                rulePanel.Children.Add(UiKit.Row(UiKit.Label(tr.T("plan.window.phase")), phase, UiKit.Button(tr.T("plan.window.add"), (s, e) =>
                {
                    if (phase.SelectedItem is Item it) Add(new LinkRule { TaskCode = a.Code, Kind = LinkKind.Phase, Phase = it.Code });
                })));
            }
            var pname = new TextBox { Width = 150, Margin = new Thickness(0, 0, 8, 0), ToolTip = tr.T("plan.window.param_name") };
            var pvalue = new TextBox { Width = 120, Margin = new Thickness(0, 0, 8, 0), ToolTip = tr.T("plan.window.param_value"), Text = a.Code };
            rulePanel.Children.Add(UiKit.Row(UiKit.Label(tr.T("plan.window.parameter")), pname, UiKit.Label("="), pvalue, UiKit.Button(tr.T("plan.window.add"), (s, e) =>
            {
                if (string.IsNullOrWhiteSpace(pname.Text) || string.IsNullOrWhiteSpace(pvalue.Text)) { status.Text = tr.T("plan.window.rule_empty"); return; }
                bool known = project.ParametersToRead().Contains(pname.Text.Trim(), StringComparer.OrdinalIgnoreCase);
                project.Rules.Add(new LinkRule { TaskCode = a.Code, Kind = LinkKind.Parameter, ParameterName = pname.Text.Trim(), ParameterValue = pvalue.Text.Trim() });
                Save();
                if (known) Changed();
                else ReadModel(); // nouveau parametre : il faut le lire dans la maquette
            })));
            rulePanel.Children.Add(UiKit.Label(tr.T("plan.window.param_hint"), true));
            rulePanel.Children.Add(UiKit.Row(UiKit.Button(tr.T("plan.window.attach_selection"), (s, e) => AttachSelection(a)),
                                             UiKit.Button(tr.T("plan.window.detach_selection"), (s, e) => DetachSelection(a))));
        }

        private string Describe(LinkRule r)
        {
            switch (r.Kind)
            {
                case LinkKind.LevelCategory:
                    string cat = string.IsNullOrWhiteSpace(r.Category) ? tr.T("plan.window.any_category") : choices.Categories.FirstOrDefault(c => c.Code == r.Category).Name ?? r.Category;
                    return tr.T("plan.rule.level_category", string.IsNullOrWhiteSpace(r.Level) ? tr.T("plan.window.any_level") : r.Level, cat);
                case LinkKind.Phase:
                    return tr.T("plan.rule.phase", r.Phase);
                case LinkKind.Parameter:
                    return tr.T("plan.rule.parameter", r.ParameterName, r.ParameterValue);
                default:
                    return tr.T("plan.rule.manual", r.UniqueIds?.Count ?? 0);
            }
        }

        private void Add(LinkRule r)
        {
            project.Rules.Add(r);
            Changed();
        }

        private void Changed()
        {
            Save();
            links = Linker.Resolve(project.Schedule, project.Rules, elements);
            Refresh();
        }

        private void AttachSelection(PlanActivity a)
        {
            List<string> sel = FourDPainter.SelectedUniqueIds(uidoc);
            if (sel.Count == 0) { status.Text = tr.T("plan.window.nothing_selected"); return; }
            LinkRule manual = project.Rules.FirstOrDefault(r => r.Kind == LinkKind.Manual && string.Equals(r.TaskCode, a.Code, StringComparison.OrdinalIgnoreCase));
            if (manual == null) project.Rules.Add(manual = new LinkRule { TaskCode = a.Code, Kind = LinkKind.Manual });
            int before = manual.UniqueIds.Count;
            manual.UniqueIds = manual.UniqueIds.Concat(sel).Distinct().ToList();
            status.Text = tr.T("plan.window.attached", manual.UniqueIds.Count - before, a.Code);
            Changed();
        }

        private void DetachSelection(PlanActivity a)
        {
            List<string> sel = FourDPainter.SelectedUniqueIds(uidoc);
            LinkRule manual = project.Rules.FirstOrDefault(r => r.Kind == LinkKind.Manual && string.Equals(r.TaskCode, a.Code, StringComparison.OrdinalIgnoreCase));
            if (manual == null || sel.Count == 0) { status.Text = tr.T("plan.window.nothing_selected"); return; }
            int before = manual.UniqueIds.Count;
            manual.UniqueIds = manual.UniqueIds.Except(sel).ToList();
            if (manual.UniqueIds.Count == 0) project.Rules.Remove(manual);
            status.Text = tr.T("plan.window.detached", before - manual.UniqueIds.Count, a.Code);
            Changed();
        }

        private ComboBox Combo(IEnumerable<(string Code, string Text)> items)
        {
            var c = new ComboBox { MinWidth = 150, Margin = new Thickness(0, 0, 8, 0), DisplayMemberPath = "Text" };
            c.ItemsSource = items.Select(i => new Item(i.Code, i.Text)).ToList();
            c.SelectedIndex = 0;
            return c;
        }

        private sealed class Item
        {
            public Item(string code, string text)
            {
                Code = code;
                Text = text;
            }

            public string Code { get; }
            public string Text { get; }
        }

        // ------------------------------------------------------------------ Revit et rapports

        private void Paint()
        {
            if (project.Schedule == null) return;
            if (!FourDPainter.CanPaint(uidoc.Document.ActiveView)) { UiKit.Message(Title, tr.T("plan.window.view_not_paintable")); return; }
            try
            {
                int n = FourDPainter.Paint(uidoc, FourDEngine.ElementStates(project.Schedule, links, CurrentDate, project.Mode));
                status.Text = tr.T("plan.window.painted", n, CurrentDate.ToString("dd/MM/yyyy", CultureInfo.InvariantCulture));
            }
            catch (Exception ex)
            {
                Host.Log.Error("Couleurs 4D.", ex);
                UiKit.Message(Title, ex.Message, true);
            }
        }

        private void ClearColors()
        {
            try { status.Text = tr.T("plan.window.cleared", FourDPainter.Clear(uidoc)); }
            catch (Exception ex)
            {
                Host.Log.Error("Effacer les couleurs.", ex);
                UiKit.Message(Title, ex.Message, true);
            }
        }

        private void SelectTask()
        {
            PlanActivity a = SelectedTask;
            if (a == null || !links.ElementsByTask.TryGetValue(a.Code, out var list)) { status.Text = tr.T("plan.window.nothing_to_select"); return; }
            status.Text = tr.T("plan.window.selected", FourDPainter.Select(uidoc, list.Select(e => e.UniqueId)));
        }

        private void SelectUnlinked()
        {
            if (links.Unlinked.Count == 0) { status.Text = tr.T("plan.window.nothing_to_select"); return; }
            status.Text = tr.T("plan.window.selected", FourDPainter.Select(uidoc, links.Unlinked.Select(e => e.UniqueId)));
        }

        private void Export(bool excel)
        {
            if (project.Schedule == null) return;
            string name = Path.GetFileNameWithoutExtension(uidoc.Document.Title) + "_BIM-Planning_" + CurrentDate.ToString("yyyyMMdd", CultureInfo.InvariantCulture);
            var dlg = new Microsoft.Win32.SaveFileDialog { FileName = name + (excel ? ".xlsx" : ".csv"), Filter = excel ? "Excel (*.xlsx)|*.xlsx" : "CSV (*.csv)|*.csv" };
            if (dlg.ShowDialog(this) != true) return;
            try
            {
                if (excel)
                {
                    var ctx = new ReportContext
                    {
                        Tr = tr,
                        LicenseNotice = Host.Shared.Gate.ExportNotice,
                        Licensee = Host.Shared.Gate.Licensee,
                        ToolVersion = "BIM Planning " + Host.Shared.Version,
                        CountryName = Host.Shared.Market.Country(settings?.Country)?.Name(tr.Language),
                        ProjectCurrency = settings?.Currency
                    };
                    PlanningWorkbook.WriteExcel(dlg.FileName, project.Schedule, links, CurrentDate, project.Mode, Notes(), ctx);
                }
                else
                {
                    PlanningWorkbook.WriteCsv(dlg.FileName, links, tr);
                }
                Host.Log.Info("Rapport : " + dlg.FileName);
                status.Text = tr.T("plan.window.saved", dlg.FileName);
            }
            catch (Exception ex)
            {
                Host.Log.Error("Rapport.", ex);
                UiKit.Message(Title, tr.T("plan.window.save_failed", ex.Message), true);
            }
        }
    }
}

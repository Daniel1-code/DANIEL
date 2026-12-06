using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Collections.Specialized;
using System.ComponentModel;
using System.Globalization;
using System.Linq;
using System.Windows.Input;
using DanCI.BOQ.Core.Diagnostics;
using DanCI.BOQ.Core.Model;
using DanCI.BOQ.Core.Planning;
using DanCI.BOQ.UI.Mvvm;

namespace DanCI.BOQ.UI.ViewModels
{
    /// <summary>Ligne de la liste des pages du journal (mise a jour sur place).</summary>
    public sealed class DiaryPageRow : ObservableObject
    {
        private static readonly CultureInfo Fr = CultureInfo.GetCultureInfo("fr-FR");
        public DiaryPageRow(DiaryEntry e) { Entry = e; Update(); }
        public DiaryEntry Entry { get; }
        public string DateText => Entry.Date.ToString("ddd dd/MM/yyyy", Fr);
        public string Weather => Entry.Weather ?? string.Empty;
        public string Workforce => Entry.Workforce > 0 ? Entry.Workforce.ToString(Fr) : string.Empty;
        public string Lost => (Entry.LostHours ?? 0m) > 0m ? Entry.LostHours.Value.ToString("0.##", Fr) + " h" : string.Empty;
        public string Visa => Entry.IsValidated ? "visée" : "à viser";
        public string VisaColor => Entry.IsValidated ? "#FF21E6A1" : "#FFFFC233";

        public void Update()
        {
            foreach (string n in new[] { nameof(DateText), nameof(Weather), nameof(Workforce), nameof(Lost), nameof(Visa), nameof(VisaColor) }) Raise(n);
        }
    }

    /// <summary>Equipe presente (ligne editable).</summary>
    public sealed class DiaryCrewRow : ObservableObject
    {
        private string company, trade, count = "0";
        public string Company { get => company; set => Set(ref company, value); }
        public string Trade { get => trade; set => Set(ref trade, value); }
        public string Count { get => count; set => Set(ref count, value); }
    }

    /// <summary>
    /// Onglet « Journal de chantier » (0.136.0) : une page par jour, saisie par l'utilisateur ; rappel des taches prevues au
    /// planning et des livraisons pointees ce jour-la (lecture seule). Aucune valeur n'est deduite ni estimee.
    /// </summary>
    public sealed class SiteDiaryViewModel : ObservableObject
    {
        private static readonly CultureInfo Fr = CultureInfo.GetCultureInfo("fr-FR");
        private readonly Action<DiaryExportRequest> export;
        private readonly Func<DateTime, IReadOnlyList<string>> deliveredOn;
        private SiteDiary diary = new SiteDiary();
        private string diaryPath, projectPath, projectTitle;
        private WorkPlan plan;
        private DiaryPageRow selectedPage;
        private DiaryEntry entry;
        private bool loading;

        public SiteDiaryViewModel(Action<DiaryExportRequest> export, Func<DateTime, IReadOnlyList<string>> deliveredOn = null)
        {
            this.export = export;
            this.deliveredOn = deliveredOn;
            Crews.CollectionChanged += OnCrewsChanged;
            OpenCommand = new RelayCommand(_ => OpenDay(), _ => CanSave);
            TodayCommand = new RelayCommand(_ => { NewDate = DateTime.Today.ToString("dd/MM/yyyy", Fr); OpenDay(); }, _ => CanSave);
            DeleteCommand = new RelayCommand(_ => DeletePage(), _ => CanSave && entry != null && !entry.IsValidated);
            ValidateCommand = new RelayCommand(_ => ValidatePage(), _ => CanSave && entry != null && !entry.IsValidated);
            ExportCommand = new RelayCommand(_ => DoExport(), _ => export != null && diary.Entries.Count > 0 && !string.IsNullOrEmpty(projectPath));
        }

        public static IReadOnlyList<string> WeatherChoices => SiteDiaryBook.WeatherChoices;
        public ObservableCollection<DiaryPageRow> Pages { get; } = new ObservableCollection<DiaryPageRow>();
        public ObservableCollection<DiaryCrewRow> Crews { get; } = new ObservableCollection<DiaryCrewRow>();
        public ICommand OpenCommand { get; }
        public ICommand TodayCommand { get; }
        public ICommand DeleteCommand { get; }
        public ICommand ValidateCommand { get; }
        public ICommand ExportCommand { get; }

        private bool CanSave => !string.IsNullOrEmpty(diaryPath);

        private string newDate = DateTime.Today.ToString("dd/MM/yyyy", CultureInfo.GetCultureInfo("fr-FR"));
        public string NewDate { get => newDate; set => Set(ref newDate, value); }
        private bool copyCrews = true;
        public bool CopyCrews { get => copyCrews; set => Set(ref copyCrews, value); }
        private string validator = string.Empty;
        public string Validator { get => validator; set => Set(ref validator, value); }

        private string status = string.Empty;
        public string Status { get => status; private set => Set(ref status, value); }

        // ------------------------------------------------------------------ resume
        private string pagesText = "0", lostText = "—", stoppedText = "—", crewText = "—", missingText = "—", missingTip = string.Empty;
        public string PagesText { get => pagesText; private set => Set(ref pagesText, value); }
        public string LostText { get => lostText; private set => Set(ref lostText, value); }
        public string StoppedText { get => stoppedText; private set => Set(ref stoppedText, value); }
        public string CrewText { get => crewText; private set => Set(ref crewText, value); }
        public string MissingText { get => missingText; private set => Set(ref missingText, value); }
        public string MissingTip { get => missingTip; private set => Set(ref missingTip, value); }

        public string HoursPerDay
        {
            get => diary.HoursPerDay.ToString("0.##", Fr);
            set
            {
                if (!decimal.TryParse((value ?? string.Empty).Replace('.', ','), NumberStyles.Number, Fr, out decimal v) || v <= 0m || v > 24m || v == diary.HoursPerDay) return;
                diary.HoursPerDay = v;
                Save();
                Summarize();
            }
        }

        // ------------------------------------------------------------------ page choisie
        public DiaryPageRow SelectedPage
        {
            get => selectedPage;
            set
            {
                if (!Set(ref selectedPage, value)) return;
                entry = value?.Entry;
                LoadEditor();
            }
        }

        public bool HasPage => entry != null;
        public bool IsEditable => entry != null && !entry.IsValidated;
        public string PageTitle => entry == null ? "Choisissez ou ouvrez un jour" : Fr.TextInfo.ToTitleCase(entry.Date.ToString("dddd dd MMMM yyyy", Fr));
        public string PageVisa => entry == null ? string.Empty : entry.IsValidated
            ? "Page visée par " + entry.ValidatedBy + " le " + entry.ValidatedOn.Value.ToString("dd/MM/yyyy", Fr) + " : elle n'est plus modifiable."
            : "Page non visée : modifiable.";
        public string PlannedText { get; private set; } = string.Empty;
        public string DeliveredText { get; private set; } = string.Empty;

        private string Get(Func<DiaryEntry, string> f) => entry == null ? string.Empty : f(entry) ?? string.Empty;

        private void Put(Action<DiaryEntry> apply, [System.Runtime.CompilerServices.CallerMemberName] string name = null)
        {
            if (loading || entry == null || entry.IsValidated) return;
            apply(entry);
            Raise(name);
            Save();
            RefreshRow();
        }

        private static string N(string s) => string.IsNullOrWhiteSpace(s) ? null : s.Trim();

        public string Weather { get => Get(e => e.Weather); set => Put(e => e.Weather = N(value)); }
        public string Temperature { get => Get(e => e.Temperature); set => Put(e => e.Temperature = N(value)); }
        public string LostHours
        {
            get => entry?.LostHours?.ToString("0.##", Fr) ?? string.Empty;
            set
            {
                string t = (value ?? string.Empty).Replace('.', ',').Trim();
                if (t.Length == 0) { Put(e => e.LostHours = null); return; }
                if (decimal.TryParse(t, NumberStyles.Number, Fr, out decimal v)) Put(e => e.LostHours = Math.Max(0m, Math.Min(24m, v)));
            }
        }
        public string StopCause { get => Get(e => e.StopCause); set => Put(e => e.StopCause = N(value)); }
        public string Equipment { get => Get(e => e.Equipment); set => Put(e => e.Equipment = N(value)); }
        public string WorkDone { get => Get(e => e.WorkDone); set => Put(e => e.WorkDone = N(value)); }
        public string Deliveries { get => Get(e => e.Deliveries); set => Put(e => e.Deliveries = N(value)); }
        public string Events { get => Get(e => e.Events); set => Put(e => e.Events = N(value)); }
        public string Visitors { get => Get(e => e.Visitors); set => Put(e => e.Visitors = N(value)); }
        public string Instructions { get => Get(e => e.Instructions); set => Put(e => e.Instructions = N(value)); }
        public string Author { get => Get(e => e.Author); set => Put(e => e.Author = N(value)); }

        // ------------------------------------------------------------------ chargement
        public void Refresh(WorkPlan workPlan, string path, string title)
        {
            try
            {
                plan = workPlan;
                projectTitle = title;
                string p = string.IsNullOrEmpty(path) ? null : SiteDiaryStore.PathFor(path);
                if (!string.Equals(p, diaryPath, StringComparison.OrdinalIgnoreCase) || !string.Equals(path, projectPath, StringComparison.OrdinalIgnoreCase))
                {
                    projectPath = path;
                    diaryPath = p;
                    diary = new SiteDiary();
                    Status = p == null ? "Enregistrez d'abord le projet : le journal est gardé à côté du fichier projet." : string.Empty;
                    if (p != null)
                    {
                        SiteDiary d = SiteDiaryStore.Load(p, new List<BoqIssue>());
                        if (d != null) diary = d;
                        else
                        {
                            diaryPath = null;   // ne jamais ecraser un fichier illisible
                            Status = "Journal illisible : corrigez ou renommez « " + System.IO.Path.GetFileName(p) + " ». Rien ne sera enregistré.";
                        }
                    }
                    Raise(nameof(HoursPerDay));
                    FillPages(diary.Entries.LastOrDefault());
                }
                else LoadEditor();
                Summarize();
            }
            catch (Exception ex)
            {
                BoqLog.Error("Journal de chantier non chargé.", ex);
                Status = "Journal de chantier non chargé : " + ex.Message;
            }
        }

        private void FillPages(DiaryEntry select)
        {
            Pages.Clear();
            foreach (DiaryEntry e in diary.Entries.OrderByDescending(x => x.Date)) Pages.Add(RowOf(e));
            SelectedPage = select == null ? null : Pages.FirstOrDefault(r => r.Entry == select);
            if (SelectedPage == null) { entry = null; LoadEditor(); }
        }

        private static DiaryPageRow RowOf(DiaryEntry e) => new DiaryPageRow(e);

        private void RefreshRow()
        {
            selectedPage?.Update();
            Summarize();
        }

        private void LoadEditor()
        {
            loading = true;
            try
            {
                Crews.Clear();
                if (entry != null)
                    foreach (DiaryCrew c in entry.Crews.Where(c => c != null))
                        Crews.Add(Watch(new DiaryCrewRow { Company = c.Company, Trade = c.Trade, Count = c.Count.ToString(Fr) }));
                foreach (string n in new[] { nameof(HasPage), nameof(IsEditable), nameof(PageTitle), nameof(PageVisa), nameof(Weather), nameof(Temperature), nameof(LostHours),
                                             nameof(StopCause), nameof(Equipment), nameof(WorkDone), nameof(Deliveries), nameof(Events), nameof(Visitors), nameof(Instructions), nameof(Author) })
                    Raise(n);
                PlannedText = entry == null ? string.Empty : PlannedOn(entry.Date);
                DeliveredText = entry == null ? string.Empty : DeliveredOn(entry.Date);
                Raise(nameof(PlannedText));
                Raise(nameof(DeliveredText));
            }
            finally { loading = false; }
            CommandManager.InvalidateRequerySuggested();
        }

        private string PlannedOn(DateTime d)
        {
            List<PlanTask> tasks = SiteDiaryBook.PlannedOn(plan, d);
            if (plan == null) return "Pas de planning (lancez l'analyse).";
            return tasks.Count == 0 ? "Aucune tâche prévue au planning ce jour." : string.Join(Environment.NewLine, tasks.Take(12).Select(t => "• " + t.Name)) +
                   (tasks.Count > 12 ? Environment.NewLine + "… et " + (tasks.Count - 12) + " autre(s)" : string.Empty);
        }

        private string DeliveredOn(DateTime d)
        {
            IReadOnlyList<string> list = null;
            try { list = deliveredOn?.Invoke(d); } catch (Exception ex) { BoqLog.Error("Livraisons du jour non lues.", ex); }
            return list == null || list.Count == 0 ? "Aucune livraison pointée ce jour dans l'onglet Approvisionnements." : string.Join(Environment.NewLine, list.Select(x => "• " + x));
        }

        // ------------------------------------------------------------------ effectifs
        private DiaryCrewRow Watch(DiaryCrewRow r)
        {
            r.PropertyChanged -= OnCrewEdited;
            r.PropertyChanged += OnCrewEdited;
            return r;
        }

        private void OnCrewsChanged(object sender, NotifyCollectionChangedEventArgs e)
        {
            if (e.NewItems != null) foreach (DiaryCrewRow r in e.NewItems) Watch(r);
            if (!loading) SaveCrews();
        }

        private void OnCrewEdited(object sender, PropertyChangedEventArgs e)
        {
            if (!loading) SaveCrews();
        }

        private void SaveCrews()
        {
            if (entry == null || entry.IsValidated) return;
            entry.Crews = Crews.Where(r => r != null && (!string.IsNullOrWhiteSpace(r.Company) || !string.IsNullOrWhiteSpace(r.Trade) || ParseCount(r.Count) > 0))
                .Select(r => new DiaryCrew { Company = N(r.Company), Trade = N(r.Trade), Count = ParseCount(r.Count) }).ToList();
            Save();
            RefreshRow();
        }

        private static int ParseCount(string s) => int.TryParse((s ?? string.Empty).Trim(), NumberStyles.Integer, Fr, out int v) ? Math.Max(0, Math.Min(10000, v)) : 0;

        // ------------------------------------------------------------------ commandes
        private void OpenDay()
        {
            if (!DateTime.TryParseExact((newDate ?? string.Empty).Trim(), new[] { "dd/MM/yyyy", "d/M/yyyy", "dd/MM/yy" }, Fr, DateTimeStyles.None, out DateTime d))
            {
                Status = "Date invalide : écrivez-la comme 06/12/2026.";
                return;
            }
            bool existed = diary.On(d) != null;
            DiaryEntry e = SiteDiaryBook.Open(diary, d, copyCrews);
            if (!existed) Save();
            FillPages(e);
            Summarize();
            if (existed) Status = "Page du " + d.ToString("dd/MM/yyyy", Fr) + " ouverte.";
        }

        private void DeletePage()
        {
            string err = SiteDiaryBook.Delete(diary, entry);
            if (err != null) { Status = err; return; }
            Save();
            FillPages(diary.Entries.LastOrDefault());
            Summarize();
        }

        private void ValidatePage()
        {
            string err = SiteDiaryBook.Validate(entry, validator, DateTime.Today);
            if (err != null) { Status = err; return; }
            Save();
            DiaryEntry e = entry;
            FillPages(e);
            Summarize();
        }

        private void Save()
        {
            if (string.IsNullOrEmpty(diaryPath))
            {
                if (string.IsNullOrEmpty(projectPath)) Status = "Non enregistré : enregistrez d'abord le projet.";
                return;
            }
            try
            {
                SiteDiaryStore.Save(diaryPath, diary);
                Status = "Enregistré : " + System.IO.Path.GetFileName(diaryPath);
            }
            catch (Exception ex)
            {
                BoqLog.Error("Journal de chantier non enregistré.", ex);
                Status = "NON enregistré : " + ex.Message;
            }
        }

        private void Summarize()
        {
            DiarySummary s = SiteDiaryBook.Summarize(diary, plan);
            PagesText = s.Pages + (s.Pages > 0 ? " (" + s.ValidatedPages + " visées)" : string.Empty);
            LostText = s.Pages == 0 ? "—" : s.LostHours.ToString("0.##", Fr) + " h · " + s.LostDays.ToString("0.##", Fr) + " j";
            StoppedText = s.Pages == 0 ? "—" : s.StoppedDays.ToString(Fr);
            CrewText = s.PeakWorkforce == 0 ? "—" : s.AverageWorkforce.ToString("0.#", Fr) + " / " + s.PeakWorkforce;
            MissingText = plan == null || s.Pages == 0 ? "—" : s.MissingDays.Count.ToString(Fr);
            MissingTip = s.MissingDays.Count == 0 ? "Aucun jour ouvré sans page." : "Jours ouvrés du planning sans page : " +
                string.Join(", ", s.MissingDays.Take(30).Select(d => d.ToString("dd/MM", Fr))) + (s.MissingDays.Count > 30 ? "…" : string.Empty);
        }

        private void DoExport()
        {
            export?.Invoke(new DiaryExportRequest
            {
                ProjectFilePath = projectPath, ProjectTitle = projectTitle, Diary = diary, Summary = SiteDiaryBook.Summarize(diary, plan)
            });
        }
    }
}

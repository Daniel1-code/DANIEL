using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using DanCI.BOQ.Core.Diagnostics;
using DanCI.BOQ.Core.Model;
using DanCI.BOQ.Core.Planning;
using DanCI.BOQ.UI.Mvvm;

namespace DanCI.BOQ.UI.ViewModels
{
    /// <summary>Ligne de la liste des reserves (mise a jour sur place).</summary>
    public sealed class ReserveRow : ObservableObject
    {
        private static readonly CultureInfo Fr = CultureInfo.GetCultureInfo("fr-FR");
        private readonly Func<DateTime> today;
        public ReserveRow(ReserveRecord r, Func<DateTime> today) { Record = r; this.today = today; }
        public ReserveRecord Record { get; }
        public string Number => "R" + Record.Number.ToString("000");
        public string Date => Record.Date.ToString("dd/MM/yyyy", Fr);
        public string Level => Record.Level ?? string.Empty;
        public string Location => Record.Location ?? string.Empty;
        public string Company => Record.Company ?? string.Empty;
        public string Description => Record.Description ?? string.Empty;
        public string Severity => Record.SeverityText;
        public string SeverityColor => Record.Severity == ReserveSeverity.Blocking ? "#FFFF4D6D" : Record.Severity == ReserveSeverity.Major ? "#FFFFC233" : "#FF9AA7B8";
        public string Due => Record.DueDate?.ToString("dd/MM/yyyy", Fr) ?? string.Empty;
        public string Status => Record.StatusText + (Record.IsOverdue(today()) ? " — EN RETARD" : string.Empty);
        public string StatusColor => Record.IsOverdue(today()) ? "#FFFF4D6D" : Record.Status == ReserveStatus.Accepted ? "#FF21E6A1" : Record.Status == ReserveStatus.Lifted ? "#FF5CC8FF" : "#FFFF8A00";
        public string Photos => Record.Photos.Count > 0 ? Record.Photos.Count.ToString(Fr) : string.Empty;

        public void Update()
        {
            foreach (string n in new[] { nameof(Date), nameof(Level), nameof(Location), nameof(Company), nameof(Description), nameof(Severity), nameof(SeverityColor),
                                         nameof(Due), nameof(Status), nameof(StatusColor), nameof(Photos) })
                Raise(n);
        }
    }

    /// <summary>
    /// Onglet « Reserves » (0.137.0) : liste des defauts a corriger, entreprise responsable, photos, elements Revit lies,
    /// levee par l'entreprise puis acceptation ou refus. Lecture seule sur la maquette.
    /// </summary>
    public sealed class ReservesViewModel : ObservableObject
    {
        private static readonly CultureInfo Fr = CultureInfo.GetCultureInfo("fr-FR");
        public const string AllCompanies = "Toutes les entreprises";
        public static readonly string[] StatusFilters = { "Non closes", "À lever", "Levées, à contrôler", "Levées acceptées", "En retard", "Toutes" };
        public static readonly string[] Severities = { "Mineure", "Majeure", "Bloquante" };

        private readonly Action<IReadOnlyCollection<ElementRef>> select;
        private readonly Action<Action<IReadOnlyCollection<ElementRef>, string>> readSelection;
        private readonly Action<ReserveExportRequest> export;
        private ReserveRegister register = new ReserveRegister();
        private string registerPath, projectPath, projectTitle;
        private ReserveRow selected;
        private ReserveRecord rec;
        private bool loading;

        public ReservesViewModel(Action<IReadOnlyCollection<ElementRef>> select, Action<Action<IReadOnlyCollection<ElementRef>, string>> readSelection,
            Action<ReserveExportRequest> export)
        {
            this.select = select;
            this.readSelection = readSelection;
            this.export = export;
            NewCommand = new RelayCommand(_ => NewReserve(), _ => CanSave);
            DeleteCommand = new RelayCommand(_ => Run(() => ReserveBook.Delete(register, rec), reselect: false), _ => CanSave && rec != null && !rec.IsClosed);
            LiftCommand = new RelayCommand(_ => Run(() => ReserveBook.MarkLifted(rec, ActionDateValue ?? DateTime.Today, actionNote)), _ => CanSave && rec?.Status == ReserveStatus.Open);
            AcceptCommand = new RelayCommand(_ => Run(() => ReserveBook.Accept(rec, actionName, ActionDateValue ?? DateTime.Today)), _ => CanSave && rec != null && !rec.IsClosed);
            RejectCommand = new RelayCommand(_ => Run(() => ReserveBook.Reject(rec, actionNote, ActionDateValue ?? DateTime.Today)), _ => CanSave && rec?.Status == ReserveStatus.Lifted);
            AddPhotoCommand = new RelayCommand(_ => AddPhotos(), _ => CanSave && rec != null && !rec.IsClosed);
            OpenPhotoCommand = new RelayCommand(_ => OpenPhoto(), _ => !string.IsNullOrEmpty(selectedPhoto));
            RemovePhotoCommand = new RelayCommand(_ => RemovePhoto(), _ => CanSave && rec != null && !rec.IsClosed && !string.IsNullOrEmpty(selectedPhoto));
            LinkSelectionCommand = new RelayCommand(_ => LinkSelection(), _ => CanSave && readSelection != null && rec != null && !rec.IsClosed);
            ShowCommand = new RelayCommand(_ => select?.Invoke(rec.Elements.Select(e => e.ToRef()).ToList()), _ => rec != null && rec.Elements.Count > 0);
            ExportCommand = new RelayCommand(_ => DoExport(null), _ => export != null && register.Reserves.Count > 0 && !string.IsNullOrEmpty(projectPath));
            ExportCompanyCommand = new RelayCommand(_ => DoExport(companyFilter), _ => export != null && companyFilter != null && companyFilter != AllCompanies && !string.IsNullOrEmpty(projectPath));
        }

        private bool CanSave => !string.IsNullOrEmpty(registerPath);

        public ObservableCollection<ReserveRow> Rows { get; } = new ObservableCollection<ReserveRow>();
        public ObservableCollection<string> Companies { get; } = new ObservableCollection<string>();
        public ObservableCollection<string> CompanyFilters { get; } = new ObservableCollection<string> { AllCompanies };
        public ObservableCollection<string> Levels { get; } = new ObservableCollection<string>();
        public ObservableCollection<string> Lots { get; } = new ObservableCollection<string>();
        public ObservableCollection<string> PhotoNames { get; } = new ObservableCollection<string>();
        public static IReadOnlyList<string> Origins => ReserveBook.Origins;

        public ICommand NewCommand { get; }
        public ICommand DeleteCommand { get; }
        public ICommand LiftCommand { get; }
        public ICommand AcceptCommand { get; }
        public ICommand RejectCommand { get; }
        public ICommand AddPhotoCommand { get; }
        public ICommand OpenPhotoCommand { get; }
        public ICommand RemovePhotoCommand { get; }
        public ICommand LinkSelectionCommand { get; }
        public ICommand ShowCommand { get; }
        public ICommand ExportCommand { get; }
        public ICommand ExportCompanyCommand { get; }

        private string status = string.Empty;
        public string Status { get => status; private set => Set(ref status, value); }

        // ------------------------------------------------------------------ filtres et resume
        private string statusFilter = StatusFilters[0];
        public string StatusFilter { get => statusFilter; set { if (Set(ref statusFilter, value)) FillRows(rec); } }
        private string companyFilter = AllCompanies;
        public string CompanyFilter { get => companyFilter; set { if (Set(ref companyFilter, value ?? AllCompanies)) FillRows(rec); } }
        private bool includeClosedInExport = true;
        public bool IncludeClosedInExport { get => includeClosedInExport; set => Set(ref includeClosedInExport, value); }

        private string totalText = "0", openText = "0", liftedText = "0", acceptedText = "0", overdueText = "0", blockingText = "0", byCompanyText = string.Empty;
        public string TotalText { get => totalText; private set => Set(ref totalText, value); }
        public string OpenText { get => openText; private set => Set(ref openText, value); }
        public string LiftedText { get => liftedText; private set => Set(ref liftedText, value); }
        public string AcceptedText { get => acceptedText; private set => Set(ref acceptedText, value); }
        public string OverdueText { get => overdueText; private set => Set(ref overdueText, value); }
        public string BlockingText { get => blockingText; private set => Set(ref blockingText, value); }
        public string ByCompanyText { get => byCompanyText; private set => Set(ref byCompanyText, value); }

        // ------------------------------------------------------------------ reserve choisie
        public ReserveRow Selected
        {
            get => selected;
            set
            {
                if (!Set(ref selected, value)) return;
                rec = value?.Record;
                LoadEditor();
            }
        }

        public bool HasReserve => rec != null;
        public bool IsEditable => rec != null && !rec.IsClosed;
        public string Title => rec == null ? "Choisissez une réserve ou cliquez « Nouvelle réserve »" : "Réserve R" + rec.Number.ToString("000") + " — " + rec.StatusText;
        public string History
        {
            get
            {
                if (rec == null) return string.Empty;
                var lines = new List<string> { "Constatée le " + rec.Date.ToString("dd/MM/yyyy", Fr) };
                lines.AddRange(rec.Rejections.Select(x => "Levée refusée le " + x));
                if (rec.LiftedOn.HasValue) lines.Add("Levée le " + rec.LiftedOn.Value.ToString("dd/MM/yyyy", Fr) + (string.IsNullOrWhiteSpace(rec.LiftNote) ? string.Empty : " : " + rec.LiftNote));
                if (rec.AcceptedOn.HasValue) lines.Add("Acceptée le " + rec.AcceptedOn.Value.ToString("dd/MM/yyyy", Fr) + " par " + rec.AcceptedBy);
                return string.Join(Environment.NewLine, lines);
            }
        }
        public string ElementsText => rec == null ? string.Empty : rec.Elements.Count == 0 ? "Aucun élément Revit lié." : rec.Elements.Count + " élément(s) Revit lié(s).";

        private string Get(Func<ReserveRecord, string> f) => rec == null ? string.Empty : f(rec) ?? string.Empty;

        private void Put(Action<ReserveRecord> apply, [System.Runtime.CompilerServices.CallerMemberName] string name = null)
        {
            if (loading || rec == null || rec.IsClosed) return;
            apply(rec);
            Raise(name);
            Save();
            selected?.Update();
            Summarize();
        }

        private static string N(string s) => string.IsNullOrWhiteSpace(s) ? null : s.Trim();

        public string Origin { get => Get(r => r.Origin); set => Put(r => r.Origin = N(value)); }
        public string Level { get => Get(r => r.Level); set => Put(r => r.Level = N(value)); }
        public string Location { get => Get(r => r.Location); set => Put(r => r.Location = N(value)); }
        public string Lot { get => Get(r => r.Lot); set => Put(r => r.Lot = N(value)); }
        public string Company
        {
            get => Get(r => r.Company);
            set { if (loading || rec == null || rec.IsClosed) return; Put(r => r.Company = N(value)); RefreshCompanies(); }
        }
        public string Description { get => Get(r => r.Description); set => Put(r => r.Description = N(value)); }
        public string Severity
        {
            get => rec == null ? Severities[0] : Severities[(int)rec.Severity];
            set { int i = Array.IndexOf(Severities, value); if (i >= 0) Put(r => r.Severity = (ReserveSeverity)i); }
        }
        public string DueDate
        {
            get => rec?.DueDate?.ToString("dd/MM/yyyy", Fr) ?? string.Empty;
            set
            {
                string t = (value ?? string.Empty).Trim();
                if (t.Length == 0) { Put(r => r.DueDate = null); return; }
                DateTime? d = ParseDate(t);
                if (d.HasValue) Put(r => r.DueDate = d);
                else Status = "Date invalide : écrivez-la comme 06/12/2026.";
            }
        }

        // ------------------------------------------------------------------ actions
        private string actionDate = DateTime.Today.ToString("dd/MM/yyyy", CultureInfo.GetCultureInfo("fr-FR"));
        public string ActionDate { get => actionDate; set => Set(ref actionDate, value); }
        private DateTime? ActionDateValue => ParseDate(actionDate);
        private string actionNote = string.Empty;
        public string ActionNote { get => actionNote; set => Set(ref actionNote, value); }
        private string actionName = string.Empty;
        public string ActionName { get => actionName; set => Set(ref actionName, value); }

        private string selectedPhoto;
        public string SelectedPhoto
        {
            get => selectedPhoto;
            set { if (Set(ref selectedPhoto, value)) Raise(nameof(PhotoPreview)); }
        }

        /// <summary>Apercu de la photo choisie (lu en memoire : le fichier n'est pas verrouille).</summary>
        public ImageSource PhotoPreview
        {
            get
            {
                string p = PhotoPath(selectedPhoto);
                if (p == null || !File.Exists(p)) return null;
                try
                {
                    var bmp = new BitmapImage();
                    bmp.BeginInit();
                    bmp.CacheOption = BitmapCacheOption.OnLoad;
                    bmp.DecodePixelWidth = 480;
                    bmp.UriSource = new Uri(p);
                    bmp.EndInit();
                    bmp.Freeze();
                    return bmp;
                }
                catch (Exception ex)
                {
                    BoqLog.Warn("Aperçu de photo impossible : " + ex.Message);
                    return null;
                }
            }
        }

        private static DateTime? ParseDate(string s) =>
            DateTime.TryParseExact((s ?? string.Empty).Trim(), new[] { "dd/MM/yyyy", "d/M/yyyy", "dd/MM/yy" }, Fr, DateTimeStyles.None, out DateTime d) ? d.Date : (DateTime?)null;

        private string PhotoPath(string name) => string.IsNullOrEmpty(name) || string.IsNullOrEmpty(projectPath)
            ? null : Path.Combine(ReserveRegisterStore.PhotoFolderFor(projectPath), name);

        // ------------------------------------------------------------------ chargement
        public void Refresh(string path, string title, IEnumerable<string> levels, IEnumerable<string> lots)
        {
            try
            {
                projectTitle = title;
                Replace(Levels, levels);
                Replace(Lots, lots);
                string p = string.IsNullOrEmpty(path) ? null : ReserveRegisterStore.PathFor(path);
                if (!string.Equals(path, projectPath, StringComparison.OrdinalIgnoreCase))
                {
                    projectPath = path;
                    registerPath = p;
                    register = new ReserveRegister();
                    Status = p == null ? "Enregistrez d'abord le projet : les réserves sont gardées à côté du fichier projet." : string.Empty;
                    if (p != null)
                    {
                        ReserveRegister r = ReserveRegisterStore.Load(p, new List<BoqIssue>());
                        if (r != null) register = r;
                        else
                        {
                            registerPath = null;   // ne jamais ecraser un fichier illisible
                            Status = "Fichier des réserves illisible : corrigez ou renommez « " + Path.GetFileName(p) + " ». Rien ne sera enregistré.";
                        }
                    }
                    RefreshCompanies();
                    FillRows(null);
                }
                Summarize();
            }
            catch (Exception ex)
            {
                BoqLog.Error("Réserves non chargées.", ex);
                Status = "Réserves non chargées : " + ex.Message;
            }
        }

        private static void Replace(ObservableCollection<string> target, IEnumerable<string> values)
        {
            var list = (values ?? Enumerable.Empty<string>()).Where(v => !string.IsNullOrWhiteSpace(v)).Distinct().ToList();
            if (target.SequenceEqual(list)) return;
            target.Clear();
            foreach (string v in list) target.Add(v);
        }

        private void RefreshCompanies()
        {
            var names = register.Reserves.Select(r => r.Company).Where(c => !string.IsNullOrWhiteSpace(c)).Select(c => c.Trim())
                .Distinct(StringComparer.OrdinalIgnoreCase).OrderBy(c => c, StringComparer.OrdinalIgnoreCase).ToList();
            Replace(Companies, names);
            string keep = companyFilter;
            var filters = new[] { AllCompanies }.Concat(names).ToList();
            if (!CompanyFilters.SequenceEqual(filters))
            {
                CompanyFilters.Clear();
                foreach (string f in filters) CompanyFilters.Add(f);
            }
            companyFilter = filters.FirstOrDefault(f => string.Equals(f, keep, StringComparison.OrdinalIgnoreCase)) ?? AllCompanies;
            Raise(nameof(CompanyFilter));
        }

        private bool Matches(ReserveRecord r)
        {
            if (companyFilter != null && companyFilter != AllCompanies && !string.Equals((r.Company ?? string.Empty).Trim(), companyFilter, StringComparison.OrdinalIgnoreCase)) return false;
            switch (Array.IndexOf(StatusFilters, statusFilter))
            {
                case 0: return !r.IsClosed;
                case 1: return r.Status == ReserveStatus.Open;
                case 2: return r.Status == ReserveStatus.Lifted;
                case 3: return r.Status == ReserveStatus.Accepted;
                case 4: return r.IsOverdue(DateTime.Today);
                default: return true;
            }
        }

        private void FillRows(ReserveRecord keep)
        {
            Rows.Clear();
            foreach (ReserveRecord r in register.Reserves.Where(Matches).OrderBy(r => r.Number)) Rows.Add(new ReserveRow(r, () => DateTime.Today));
            ReserveRow row = keep == null ? null : Rows.FirstOrDefault(x => x.Record == keep);
            if (row == null && keep != null)
            {
                // la reserve choisie ne passe plus le filtre : on la montre quand meme pour finir la saisie
                row = new ReserveRow(keep, () => DateTime.Today);
                Rows.Add(row);
            }
            selected = null;
            Selected = row;
            if (row == null) { rec = null; LoadEditor(); }
        }

        private void LoadEditor()
        {
            loading = true;
            try
            {
                PhotoNames.Clear();
                if (rec != null) foreach (string p in rec.Photos) PhotoNames.Add(p);
                SelectedPhoto = PhotoNames.FirstOrDefault();
                foreach (string n in new[] { nameof(HasReserve), nameof(IsEditable), nameof(Title), nameof(History), nameof(ElementsText), nameof(Origin), nameof(Level),
                                             nameof(Location), nameof(Lot), nameof(Company), nameof(Description), nameof(Severity), nameof(DueDate), nameof(PhotoPreview) })
                    Raise(n);
            }
            finally { loading = false; }
            CommandManager.InvalidateRequerySuggested();
        }

        // ------------------------------------------------------------------ commandes
        private void NewReserve()
        {
            ReserveRecord r = ReserveBook.Create(register, ActionDateValue ?? DateTime.Today);
            if (companyFilter != null && companyFilter != AllCompanies) r.Company = companyFilter;
            Save();
            if (Array.IndexOf(StatusFilters, statusFilter) > 1) statusFilter = StatusFilters[0];
            Raise(nameof(StatusFilter));
            FillRows(r);
            Summarize();
            Status = "Réserve R" + r.Number.ToString("000") + " créée : décrivez-la, indiquez l'entreprise et la date limite.";
        }

        private void Run(Func<string> action, bool reselect = true)
        {
            ReserveRecord keep = rec;
            string err = action();
            if (err != null) { Status = err; return; }
            Save();
            ActionNote = string.Empty;
            RefreshCompanies();
            FillRows(reselect ? keep : null);
            Summarize();
        }

        private void AddPhotos()
        {
            var dlg = new Microsoft.Win32.OpenFileDialog
            {
                Title = "Photos de la réserve",
                Filter = "Photos (*.jpg;*.jpeg;*.png)|*.jpg;*.jpeg;*.png|Tous les fichiers (*.*)|*.*",
                Multiselect = true
            };
            if (dlg.ShowDialog() != true) return;
            int added = 0;
            foreach (string f in dlg.FileNames)
            {
                try
                {
                    rec.Photos.Add(ReserveRegisterStore.ImportPhoto(projectPath, rec.Number, f));
                    added++;
                }
                catch (Exception ex)
                {
                    BoqLog.Error("Photo non ajoutée : " + f, ex);
                    Status = "Photo non ajoutée (" + Path.GetFileName(f) + ") : " + ex.Message;
                }
            }
            if (added == 0) return;
            Save();
            selected?.Update();
            LoadEditor();
            SelectedPhoto = PhotoNames.LastOrDefault();
            Status = added + " photo(s) copiée(s) dans « " + Path.GetFileName(ReserveRegisterStore.PhotoFolderFor(projectPath)) + " ».";
        }

        private void OpenPhoto()
        {
            string p = PhotoPath(selectedPhoto);
            if (p == null || !File.Exists(p)) { Status = "Photo introuvable : " + selectedPhoto; return; }
            try { System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(p) { UseShellExecute = true }); }
            catch (Exception ex) { Status = "Photo non ouverte : " + ex.Message; }
        }

        private void RemovePhoto()
        {
            string name = selectedPhoto;
            if (rec == null || name == null) return;
            rec.Photos.Remove(name);
            Save();
            selected?.Update();
            LoadEditor();
            Status = "Photo retirée de la réserve (le fichier reste dans le dossier des photos).";
        }

        private void LinkSelection()
        {
            ReserveRecord target = rec;
            Status = "Lecture de la sélection dans Revit…";
            readSelection((refs, note) =>
            {
                if (refs == null || refs.Count == 0)
                {
                    Status = "Aucun élément sélectionné dans Revit : sélectionnez les éléments concernés, puis recliquez." + (note != null ? " " + note : string.Empty);
                    return;
                }
                if (target == null || target.IsClosed) return;
                target.Elements = refs.Distinct().Select(ReserveElement.Of).ToList();
                Save();
                if (target == rec) Raise(nameof(ElementsText));
                Status = refs.Count + " élément(s) Revit lié(s) à la réserve R" + target.Number.ToString("000") + "." + (note != null ? " " + note : string.Empty);
                CommandManager.InvalidateRequerySuggested();
            });
        }

        private void Save()
        {
            if (string.IsNullOrEmpty(registerPath))
            {
                if (string.IsNullOrEmpty(projectPath)) Status = "Non enregistré : enregistrez d'abord le projet.";
                return;
            }
            try
            {
                ReserveRegisterStore.Save(registerPath, register);
            }
            catch (Exception ex)
            {
                BoqLog.Error("Réserves non enregistrées.", ex);
                Status = "NON enregistré : " + ex.Message;
            }
        }

        private void Summarize()
        {
            ReserveSummary s = ReserveBook.Summarize(register.Reserves, DateTime.Today);
            TotalText = s.Total.ToString(Fr);
            OpenText = s.Open.ToString(Fr);
            LiftedText = s.Lifted.ToString(Fr);
            AcceptedText = s.Accepted.ToString(Fr) + (s.Total > 0 ? " (" + (s.ClosedShare * 100).ToString("0", Fr) + " %)" : string.Empty);
            OverdueText = s.Overdue.ToString(Fr);
            BlockingText = s.BlockingNotClosed.ToString(Fr);
            ByCompanyText = s.ByCompany.Count == 0 ? "Aucune réserve non close." : "Non closes par entreprise : " + string.Join("  ·  ", s.ByCompany.Select(k => k.Key + " " + k.Value));
        }

        /// <summary>Reserves non closes d'une entreprise (rappel pour l'onglet Sous-traitants, 0.138.0).</summary>
        public int OpenFor(string company)
        {
            string k = (company ?? string.Empty).Trim();
            return k.Length == 0 ? 0 : register.Reserves.Count(r => !r.IsClosed && string.Equals((r.Company ?? string.Empty).Trim(), k, StringComparison.OrdinalIgnoreCase));
        }

        private void DoExport(string company)
        {
            export?.Invoke(new ReserveExportRequest
            {
                ProjectFilePath = projectPath, ProjectTitle = projectTitle, Today = DateTime.Today, Register = register,
                Company = company, IncludeClosed = includeClosedInExport
            });
        }
    }
}

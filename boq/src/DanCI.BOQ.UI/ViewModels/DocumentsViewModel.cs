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
    /// <summary>Ligne de la liste des documents.</summary>
    public sealed class DocRow : ObservableObject
    {
        private static readonly CultureInfo Fr = CultureInfo.GetCultureInfo("fr-FR");
        private readonly Func<int?> delay;
        public DocRow(ProjectDocument d, Func<int?> delay) { Document = d; this.delay = delay; }
        public ProjectDocument Document { get; }
        public string Code => string.IsNullOrWhiteSpace(Document.Code) ? "D" + Document.Number.ToString("000") : Document.Code;
        public string Title => Document.Title ?? string.Empty;
        public string Lot => Document.Lot ?? string.Empty;
        public string Index => Document.Current?.Index ?? "—";
        public string Issued => Document.Current?.IssuedOn.ToString("dd/MM/yyyy", Fr) ?? string.Empty;
        private bool Late => Document.IsVisaLate(DateTime.Today, delay());
        public string Visa => Document.Current == null ? "—" : Document.Current.VisaText + (Late ? " — EN RETARD" : string.Empty);
        public string VisaColor
        {
            get
            {
                DocRevision c = Document.Current;
                if (c == null) return "#FF9AA7B8";
                if (Late) return "#FFFF4D6D";
                switch (c.Visa)
                {
                    case DocVisa.Approved: return "#FF21E6A1";
                    case DocVisa.ApprovedWithComments: return "#FF5CC8FF";
                    case DocVisa.Rejected: return "#FFFF4D6D";
                    case DocVisa.ForInfo: return "#FF9AA7B8";
                    default: return "#FFFFC233";
                }
            }
        }
        public void Update() { foreach (string n in new[] { nameof(Code), nameof(Title), nameof(Lot), nameof(Index), nameof(Issued), nameof(Visa), nameof(VisaColor) }) Raise(n); }
    }

    /// <summary>Ligne de l'historique des indices du document choisi.</summary>
    public sealed class RevRow
    {
        private static readonly CultureInfo Fr = CultureInfo.GetCultureInfo("fr-FR");
        public RevRow(DocRevision r) { Revision = r; }
        public DocRevision Revision { get; }
        public string Index => Revision.Index;
        public string Issued => Revision.IssuedOn.ToString("dd/MM/yyyy", Fr);
        public string Note => Revision.Note ?? string.Empty;
        public string Visa => Revision.VisaText;
        public string VisaInfo => (Revision.VisaOn.HasValue ? Revision.VisaOn.Value.ToString("dd/MM/yyyy", Fr) : string.Empty) +
                                  (string.IsNullOrWhiteSpace(Revision.VisaBy) ? string.Empty : " — " + Revision.VisaBy);
        public string Comments => Revision.Comments ?? string.Empty;
    }

    /// <summary>
    /// Onglet « Plans et documents » (0.143.0) : registre des plans, notes de calcul, fiches techniques... indice par indice,
    /// avec les visas (VSO, VAO, refus) et les visas en retard. Tout est saisi ; fichier a cote du projet ; maquette jamais modifiee.
    /// </summary>
    public sealed class DocumentsViewModel : ObservableObject
    {
        private static readonly CultureInfo Fr = CultureInfo.GetCultureInfo("fr-FR");
        public static readonly string[] Filters = { "Tous", "En attente de visa", "Visas en retard", "Refusés", "Bons pour exécution" };
        public static IReadOnlyList<string> Kinds => DocumentBook.Kinds;
        public static readonly DocVisa[] VisaValues = { DocVisa.Approved, DocVisa.ApprovedWithComments, DocVisa.Rejected, DocVisa.ForInfo, DocVisa.Pending };
        public static IReadOnlyList<string> VisaChoices { get; } = VisaValues.Select(DocumentBook.VisaName).ToList();

        private readonly Action<DocumentExportRequest> export;
        private DocumentRegisterFile register = new DocumentRegisterFile();
        private string registerPath, projectPath, projectTitle;
        private bool loading;

        public DocumentsViewModel(Action<DocumentExportRequest> export)
        {
            this.export = export;
            NewDocumentCommand = new RelayCommand(_ => NewDocument(), _ => CanSave);
            DeleteDocumentCommand = new RelayCommand(_ => Do(() => DocumentBook.Delete(register, doc), "Document supprimé.", () => Fill(null)), _ => CanSave && doc != null);
            NewRevisionCommand = new RelayCommand(_ => NewRevision(), _ => CanSave && doc != null);
            DeleteRevisionCommand = new RelayCommand(_ => Do(() => DocumentBook.DeleteLastRevision(doc), "Dernier indice supprimé.", () => Fill(doc)), _ => CanSave && doc != null && doc.Revisions.Count > 1);
            VisaCommand = new RelayCommand(_ => ApplyVisa(), _ => CanSave && doc?.Current != null);
            ExportCommand = new RelayCommand(_ => export?.Invoke(new DocumentExportRequest { ProjectFilePath = projectPath, ProjectTitle = projectTitle, Today = DateTime.Today, Register = register }),
                _ => export != null && !string.IsNullOrEmpty(projectPath) && register.Documents.Count > 0);
        }

        private bool CanSave => !string.IsNullOrEmpty(registerPath);

        public ICommand NewDocumentCommand { get; }
        public ICommand DeleteDocumentCommand { get; }
        public ICommand NewRevisionCommand { get; }
        public ICommand DeleteRevisionCommand { get; }
        public ICommand VisaCommand { get; }
        public ICommand ExportCommand { get; }

        public ObservableCollection<DocRow> Rows { get; } = new ObservableCollection<DocRow>();
        public ObservableCollection<RevRow> Revisions { get; } = new ObservableCollection<RevRow>();
        public ObservableCollection<string> Lots { get; } = new ObservableCollection<string>();
        public ObservableCollection<string> Levels { get; } = new ObservableCollection<string>();

        private string status = string.Empty;
        public string Status { get => status; private set => Set(ref status, value); }

        // ------------------------------------------------------------------ resume
        private string totalText = "0", forConstructionText = "0", pendingText = "0", lateText = "0", rejectedText = "0";
        public string TotalText { get => totalText; private set => Set(ref totalText, value); }
        public string ForConstructionText { get => forConstructionText; private set => Set(ref forConstructionText, value); }
        public string PendingText { get => pendingText; private set => Set(ref pendingText, value); }
        public string LateText { get => lateText; private set => Set(ref lateText, value); }
        public string RejectedText { get => rejectedText; private set => Set(ref rejectedText, value); }

        private void Summarize()
        {
            DocumentSummary s = DocumentBook.Summarize(register, DateTime.Today);
            TotalText = s.Total.ToString(Fr);
            ForConstructionText = s.ForConstruction + (s.WithComments > 0 ? " (dont " + s.WithComments + " VAO)" : string.Empty);
            PendingText = s.Pending.ToString(Fr);
            LateText = register.VisaDelayDays.HasValue ? s.Late.ToString(Fr) : "délai non saisi";
            RejectedText = s.Rejected.ToString(Fr);
        }

        // ------------------------------------------------------------------ utilitaires
        private static string N(string s) => string.IsNullOrWhiteSpace(s) ? null : s.Trim();
        private static DateTime? ParseDate(string s) =>
            DateTime.TryParseExact((s ?? string.Empty).Trim(), new[] { "dd/MM/yyyy", "d/M/yyyy", "dd/MM/yy" }, Fr, DateTimeStyles.None, out DateTime d) ? d.Date : (DateTime?)null;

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

        // ------------------------------------------------------------------ chargement
        public void Refresh(string path, string title, IEnumerable<string> lots, IEnumerable<string> levels)
        {
            try
            {
                projectTitle = title;
                void Sync(ObservableCollection<string> target, IEnumerable<string> values)
                {
                    var list = (values ?? Enumerable.Empty<string>()).Where(v => !string.IsNullOrWhiteSpace(v)).Distinct().ToList();
                    if (target.SequenceEqual(list)) return;
                    target.Clear();
                    foreach (string v in list) target.Add(v);
                }
                Sync(Lots, lots);
                Sync(Levels, levels);
                if (!string.Equals(path, projectPath, StringComparison.OrdinalIgnoreCase))
                {
                    string p = string.IsNullOrEmpty(path) ? null : DocumentStore.PathFor(path);
                    projectPath = path;
                    registerPath = p;
                    register = new DocumentRegisterFile();
                    Status = p == null ? "Enregistrez d'abord le projet : le registre est gardé à côté du fichier projet." : string.Empty;
                    if (p != null)
                    {
                        DocumentRegisterFile r = DocumentStore.Load(p, new List<BoqIssue>());
                        if (r != null) register = r;
                        else
                        {
                            registerPath = null;   // ne jamais ecraser un fichier illisible
                            Status = "Registre des documents illisible : corrigez ou renommez « " + Path.GetFileName(p) + " ». Rien ne sera enregistré.";
                        }
                    }
                    loading = true;
                    Raise(nameof(VisaDelay));
                    loading = false;
                    Fill(null);
                }
                else
                {
                    foreach (DocRow row in Rows) row.Update();
                }
                Summarize();
            }
            catch (Exception ex)
            {
                BoqLog.Error("Registre des documents non chargé.", ex);
                Status = "Registre des documents non chargé : " + ex.Message;
            }
        }

        private void Save()
        {
            if (string.IsNullOrEmpty(registerPath))
            {
                if (string.IsNullOrEmpty(projectPath)) Status = "Non enregistré : enregistrez d'abord le projet.";
                return;
            }
            try { DocumentStore.Save(registerPath, register); }
            catch (Exception ex)
            {
                BoqLog.Error("Registre des documents non enregistré.", ex);
                Status = "NON enregistré : " + ex.Message;
            }
        }

        /// <summary>Delai de visa en jours (vide = aucun retard calcule).</summary>
        public string VisaDelay
        {
            get => register.VisaDelayDays?.ToString(Fr) ?? string.Empty;
            set
            {
                if (loading) return;
                string t = (value ?? string.Empty).Trim();
                if (t.Length == 0) register.VisaDelayDays = null;
                else if (int.TryParse(t, NumberStyles.Integer, Fr, out int d) && d > 0 && d <= 365) register.VisaDelayDays = d;
                else { Status = "Délai de visa : un nombre de jours entre 1 et 365, ou vide."; Raise(); return; }
                Raise();
                Save();
                Summarize();
                foreach (DocRow row in Rows) row.Update();
                Status = register.VisaDelayDays.HasValue ? "Délai de visa : " + register.VisaDelayDays + " jours." : "Délai de visa effacé : aucun retard n'est calculé.";
            }
        }

        // ------------------------------------------------------------------ liste
        private int filter;
        public int FilterIndex { get => filter; set { if (Set(ref filter, value)) Fill(doc); } }

        private bool Matches(ProjectDocument d)
        {
            switch (filter)
            {
                case 1: return d.Current?.Visa == DocVisa.Pending;
                case 2: return d.IsVisaLate(DateTime.Today, register.VisaDelayDays);
                case 3: return d.Current?.Visa == DocVisa.Rejected;
                case 4: return d.IsForConstruction;
                default: return true;
            }
        }

        private void Fill(ProjectDocument keep)
        {
            Rows.Clear();
            foreach (ProjectDocument d in register.Documents.Where(Matches).OrderBy(x => x.Lot ?? "~").ThenBy(x => x.Code ?? "~").ThenBy(x => x.Number))
                Rows.Add(new DocRow(d, () => register.VisaDelayDays));
            SelectedRow = Rows.FirstOrDefault(r => ReferenceEquals(r.Document, keep));
        }

        private ProjectDocument doc;
        private DocRow selectedRow;
        public DocRow SelectedRow
        {
            get => selectedRow;
            set { if (Set(ref selectedRow, value)) { doc = value?.Document; LoadDocument(); } }
        }

        public bool HasDocument => doc != null;
        public string DocumentTitle => doc == null ? "Choisissez un document ou cliquez « Nouveau document »" : doc.Label;

        private void LoadDocument()
        {
            loading = true;
            try
            {
                foreach (string n in new[] { nameof(HasDocument), nameof(DocumentTitle), nameof(Code), nameof(Title), nameof(Kind), nameof(Lot), nameof(Level), nameof(Author), nameof(Reviewer) }) Raise(n);
                Revisions.Clear();
                if (doc != null) foreach (DocRevision v in Enumerable.Reverse(doc.Revisions)) Revisions.Add(new RevRow(v));
                VisaIndex = doc?.Current == null ? 0 : Math.Max(0, Array.IndexOf(VisaValues, doc.Current.Visa));
                VisaBy = doc?.Current?.VisaBy ?? doc?.Reviewer ?? string.Empty;
                VisaDate = (doc?.Current?.VisaOn ?? DateTime.Today).ToString("dd/MM/yyyy", Fr);
                VisaComments = doc?.Current?.Comments ?? string.Empty;
                Raise(nameof(CurrentText));
            }
            finally { loading = false; }
        }

        private void Put(Action<ProjectDocument> apply, [System.Runtime.CompilerServices.CallerMemberName] string name = null)
        {
            if (loading || doc == null) return;
            apply(doc);
            Raise(name);
            Save();
            selectedRow?.Update();
            Raise(nameof(DocumentTitle));
        }

        public string Code { get => doc?.Code ?? string.Empty; set => Put(d => d.Code = N(value)); }
        public string Title { get => doc?.Title ?? string.Empty; set => Put(d => d.Title = N(value)); }
        public string Kind { get => doc?.Kind ?? string.Empty; set => Put(d => d.Kind = N(value)); }
        public string Lot { get => doc?.Lot ?? string.Empty; set => Put(d => d.Lot = N(value)); }
        public string Level { get => doc?.Level ?? string.Empty; set => Put(d => d.Level = N(value)); }
        public string Author { get => doc?.Author ?? string.Empty; set => Put(d => d.Author = N(value)); }
        public string Reviewer { get => doc?.Reviewer ?? string.Empty; set => Put(d => d.Reviewer = N(value)); }

        public string CurrentText
        {
            get
            {
                DocRevision c = doc?.Current;
                if (c == null) return string.Empty;
                DateTime? due = doc.VisaDue(register.VisaDelayDays);
                return "Indice " + c.Index + " envoyé le " + c.IssuedOn.ToString("dd/MM/yyyy", Fr) + " — " + c.VisaText +
                       (due.HasValue ? " — visa attendu le " + due.Value.ToString("dd/MM/yyyy", Fr) + (due.Value < DateTime.Today ? " (EN RETARD)" : string.Empty) : string.Empty);
            }
        }

        // ------------------------------------------------------------------ actions
        private string newDocDate = DateTime.Today.ToString("dd/MM/yyyy", CultureInfo.GetCultureInfo("fr-FR"));
        public string NewDocDate { get => newDocDate; set => Set(ref newDocDate, value); }

        private void NewDocument()
        {
            DateTime? d = ParseDate(newDocDate);
            if (!d.HasValue) { Status = "Date d'envoi invalide : écrivez-la comme 06/12/2026."; return; }
            ProjectDocument created = DocumentBook.Create(register, d.Value);
            Save();
            filter = 0;
            Raise(nameof(FilterIndex));
            Fill(created);
            Summarize();
            Status = "Document D" + created.Number.ToString("000") + " créé (indice A envoyé le " + d.Value.ToString("dd/MM/yyyy", Fr) + ") : saisissez son code, son titre et le viseur.";
        }

        private string newRevDate = DateTime.Today.ToString("dd/MM/yyyy", CultureInfo.GetCultureInfo("fr-FR")), newRevNote = string.Empty;
        public string NewRevDate { get => newRevDate; set => Set(ref newRevDate, value); }
        public string NewRevNote { get => newRevNote; set => Set(ref newRevNote, value); }

        private void NewRevision()
        {
            DateTime? d = ParseDate(newRevDate);
            if (!d.HasValue) { Status = "Date d'envoi invalide : écrivez-la comme 06/12/2026."; return; }
            DocRevision added = null;
            Do(() => DocumentBook.AddRevision(doc, d.Value, newRevNote, out added), "Nouvel indice envoyé.", () => { NewRevNote = string.Empty; Fill(doc); });
            if (added != null) Status = "Indice " + added.Index + " envoyé le " + d.Value.ToString("dd/MM/yyyy", Fr) + " : en attente de visa.";
        }

        private int visaIndex;
        public int VisaIndex { get => visaIndex; set => Set(ref visaIndex, value); }
        private string visaBy = string.Empty, visaDate = string.Empty, visaComments = string.Empty;
        public string VisaBy { get => visaBy; set => Set(ref visaBy, value); }
        public string VisaDate { get => visaDate; set => Set(ref visaDate, value); }
        public string VisaComments { get => visaComments; set => Set(ref visaComments, value); }

        private void ApplyVisa()
        {
            DateTime? d = ParseDate(visaDate);
            if (!d.HasValue) { Status = "Date du visa invalide : écrivez-la comme 06/12/2026."; return; }
            DocVisa v = VisaValues[Math.Max(0, Math.Min(VisaValues.Length - 1, visaIndex))];
            Do(() => DocumentBook.SetVisa(doc, v, visaBy, d.Value, visaComments), "Visa enregistré : " + DocumentBook.VisaName(v) + ".", () => Fill(doc));
        }
    }
}

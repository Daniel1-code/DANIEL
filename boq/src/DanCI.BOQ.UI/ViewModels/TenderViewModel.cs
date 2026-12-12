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
    /// <summary>Ligne de la liste des pièces (offre ou dossier).</summary>
    public sealed class TenderPieceRow : ObservableObject
    {
        private static readonly CultureInfo Fr = CultureInfo.GetCultureInfo("fr-FR");
        private readonly TenderViewModel owner;
        public TenderPieceRow(TenderPiece p, TenderViewModel owner) { Piece = p; this.owner = owner; }
        public TenderPiece Piece { get; }

        public string Name
        {
            get => Piece.Name;
            set { if (string.IsNullOrWhiteSpace(value)) return; Piece.Name = value.Trim(); owner.Changed(); }
        }

        public bool Provided
        {
            get => Piece.Provided;
            set { Piece.Provided = value; Raise(nameof(Provided)); Update(); owner.Changed(); }
        }

        public string ValidUntilText
        {
            get => Piece.ValidUntil?.ToString("dd/MM/yyyy", Fr) ?? string.Empty;
            set { Piece.ValidUntil = TenderViewModel.ParseDate(value); Raise(nameof(ValidUntilText)); Update(); owner.Changed(); }
        }

        public string Note
        {
            get => Piece.Note ?? string.Empty;
            set { Piece.Note = string.IsNullOrWhiteSpace(value) ? null : value.Trim(); owner.Changed(); }
        }

        private bool Expired => TenderBook.IsExpired(Piece, owner.File, DateTime.Today);
        public string State => !Piece.Provided ? "À fournir" : Expired ? "PÉRIMÉE" : "Fournie";
        public string StateColor => !Piece.Provided ? "#FFFFC233" : Expired ? "#FFFF4D6D" : "#FF21E6A1";
        public void Update() { Raise(nameof(State)); Raise(nameof(StateColor)); }
    }

    /// <summary>Ligne des contrôles.</summary>
    public sealed class TenderCheckRow
    {
        public TenderCheckRow(TenderCheck c) { Text = c.Text; IsBlocking = c.IsBlocking; }
        public string Text { get; }
        public bool IsBlocking { get; }
        public string Tag => IsBlocking ? "BLOQUANT" : "À vérifier";
        public string Color => IsBlocking ? "#FFFF4D6D" : "#FFFFC233";
    }

    /// <summary>
    /// Onglet « Appel d'offres » (0.168.0), marchés publics ou réglementés (modèle Afrique francophone).
    /// Deux usages : PRÉPARER le dossier d'appel d'offres (DAO) avec un BPU / DQE à prix vides, ou RÉPONDRE à un appel
    /// d'offres avec une offre chiffrée aux prix du BOQ. Tout est saisi par l'utilisateur et gardé à côté du projet ;
    /// rien n'est inventé (cadre juridique, garanties, critères restent « à compléter » tant qu'ils ne sont pas saisis).
    /// </summary>
    public sealed class TenderViewModel : ObservableObject
    {
        private static readonly CultureInfo Fr = CultureInfo.GetCultureInfo("fr-FR");
        public static IReadOnlyList<string> Procedures => TenderBook.Procedures;

        private readonly Action<TenderExportRequest> export;
        private TenderFile file = TenderBook.NewFile();
        private string filePath, projectPath, projectTitle;
        private BoqResult boq;
        private ProjectInfo project;
        private bool loading;

        public TenderViewModel(Action<TenderExportRequest> export)
        {
            this.export = export;
            ExportDossierCommand = new RelayCommand(_ => Export(true), _ => CanExport);
            ExportOfferCommand = new RelayCommand(_ => Export(false), _ => CanExport);
            AddPieceCommand = new RelayCommand(_ => AddPiece(), _ => CanSave);
            RemovePieceCommand = new RelayCommand(p => RemovePiece(p as TenderPieceRow), p => CanSave && p is TenderPieceRow);
            AllProvidedCommand = new RelayCommand(_ => { foreach (TenderPieceRow r in Pieces) r.Provided = true; }, _ => CanSave && Pieces.Count > 0);
            StandardPiecesCommand = new RelayCommand(_ => AddStandardPieces(), _ => CanSave);
        }

        internal TenderFile File => file;
        private bool CanSave => !string.IsNullOrEmpty(filePath);
        private bool CanExport => export != null && !string.IsNullOrEmpty(projectPath) && boq != null;

        public ICommand ExportDossierCommand { get; }
        public ICommand ExportOfferCommand { get; }
        public ICommand AddPieceCommand { get; }
        public ICommand RemovePieceCommand { get; }
        public ICommand AllProvidedCommand { get; }
        public ICommand StandardPiecesCommand { get; }

        public ObservableCollection<TenderPieceRow> Pieces { get; } = new ObservableCollection<TenderPieceRow>();
        public ObservableCollection<TenderCheckRow> Checks { get; } = new ObservableCollection<TenderCheckRow>();

        private string status = string.Empty;
        public string Status { get => status; private set => Set(ref status, value); }

        // ------------------------------------------------------------------ mode
        private bool isOffer;
        /// <summary>Faux : je prépare le dossier (maître d'ouvrage). Vrai : je réponds (entreprise).</summary>
        public bool IsOffer
        {
            get => isOffer;
            set { if (Set(ref isOffer, value)) { Raise(nameof(IsDossier)); Raise(nameof(OfferChip)); Raise(nameof(ModeHint)); Recheck(); } }
        }
        /// <summary>Puces du mode : cliquer la puce déjà active ne change rien.</summary>
        public bool IsDossier { get => !isOffer; set { if (value) IsOffer = false; else Raise(nameof(IsDossier)); } }
        public bool OfferChip { get => isOffer; set { if (value) IsOffer = true; else Raise(nameof(OfferChip)); } }
        public string ModeHint => isOffer
            ? "Vous RÉPONDEZ à un appel d'offres : recopiez les données du DAO reçu, cochez les pièces jointes, puis créez l'offre chiffrée aux prix du BOQ."
            : "Vous PRÉPAREZ le dossier pour le maître d'ouvrage : avis, instructions, CCAP, CCTP, BPU et DQE à prix vides, formulaires.";

        // ------------------------------------------------------------------ champs (texte libre, enregistrement immediat)
        private string Get(Func<TenderFile, string> f) => f(file) ?? string.Empty;
        private void Put(Action<TenderFile, string> f, string value, string name)
        {
            f(file, string.IsNullOrWhiteSpace(value) ? null : value.Trim());
            Raise(name);
            Changed();
        }

        public string Authority { get => Get(f => f.Authority); set => Put((f, v) => f.Authority = v, value, nameof(Authority)); }
        public string Reference { get => Get(f => f.Reference); set => Put((f, v) => f.Reference = v, value, nameof(Reference)); }
        public string Subject { get => Get(f => f.Subject); set => Put((f, v) => f.Subject = v, value, nameof(Subject)); }
        public string Financing { get => Get(f => f.Financing); set => Put((f, v) => f.Financing = v, value, nameof(Financing)); }
        public string Procedure { get => Get(f => f.Procedure); set => Put((f, v) => f.Procedure = v, value, nameof(Procedure)); }
        public string LegalFramework { get => Get(f => f.LegalFramework); set => Put((f, v) => f.LegalFramework = v, value, nameof(LegalFramework)); }
        public string Lots { get => Get(f => f.Lots); set => Put((f, v) => f.Lots = v, value, nameof(Lots)); }
        public string SubmissionPlace { get => Get(f => f.SubmissionPlace); set => Put((f, v) => f.SubmissionPlace = v, value, nameof(SubmissionPlace)); }
        public string SiteVisit { get => Get(f => f.SiteVisit); set => Put((f, v) => f.SiteVisit = v, value, nameof(SiteVisit)); }
        public string BidSecurity { get => Get(f => f.BidSecurity); set => Put((f, v) => f.BidSecurity = v, value, nameof(BidSecurity)); }
        public string LatePenalty { get => Get(f => f.LatePenalty); set => Put((f, v) => f.LatePenalty = v, value, nameof(LatePenalty)); }
        public string AwardCriteria { get => Get(f => f.AwardCriteria); set => Put((f, v) => f.AwardCriteria = v, value, nameof(AwardCriteria)); }
        public string Qualifications { get => Get(f => f.Qualifications); set => Put((f, v) => f.Qualifications = v, value, nameof(Qualifications)); }
        public string Signatory { get => Get(f => f.Signatory); set => Put((f, v) => f.Signatory = v, value, nameof(Signatory)); }
        public string SignatoryRole { get => Get(f => f.SignatoryRole); set => Put((f, v) => f.SignatoryRole = v, value, nameof(SignatoryRole)); }

        public string DeadlineText
        {
            get => file.Deadline?.ToString("dd/MM/yyyy HH:mm", Fr) ?? string.Empty;
            set { file.Deadline = ParseDateTime(value); Raise(nameof(DeadlineText)); Raise(nameof(Countdown)); Raise(nameof(CountdownColor)); Changed(); }
        }
        public string OpeningText
        {
            get => file.OpeningDate?.ToString("dd/MM/yyyy HH:mm", Fr) ?? string.Empty;
            set { file.OpeningDate = ParseDateTime(value); Raise(nameof(OpeningText)); Changed(); }
        }

        public string ExecutionDaysText { get => IntText(file.ExecutionDays); set { file.ExecutionDays = ParseInt(value); Raise(nameof(ExecutionDaysText)); Changed(); } }
        public string BidValidityDaysText { get => IntText(file.BidValidityDays); set { file.BidValidityDays = ParseInt(value); Raise(nameof(BidValidityDaysText)); Changed(); } }
        public string ProposedDaysText { get => IntText(file.ProposedDays); set { file.ProposedDays = ParseInt(value); Raise(nameof(ProposedDaysText)); Changed(); } }
        public string PerformanceSecurityText { get => PctText(file.PerformanceSecurityPct); set { file.PerformanceSecurityPct = ParsePct(value); Raise(nameof(PerformanceSecurityText)); Changed(); } }
        public string RetentionText { get => PctText(file.RetentionPct); set { file.RetentionPct = ParsePct(value); Raise(nameof(RetentionText)); Changed(); } }
        public string AdvanceText { get => PctText(file.AdvancePct); set { file.AdvancePct = ParsePct(value); Raise(nameof(AdvanceText)); Changed(); } }

        // ------------------------------------------------------------------ resume
        public string Countdown => file.Deadline == null ? "Date limite non saisie" : TenderBook.Countdown(file, DateTime.Now);
        public string CountdownColor => file.Deadline == null ? "#FF9AA7B8" : file.Deadline < DateTime.Now ? "#FFFF4D6D" : (file.Deadline.Value - DateTime.Now).TotalDays <= 3 ? "#FFFFC233" : "#FF21E6A1";
        public string PiecesSummary => TenderBook.PiecesSummary(file, DateTime.Today);

        private string boqText = "Aucune analyse : lancez l'analyse pour remplir le BPU et le DQE.";
        public string BoqText { get => boqText; private set => Set(ref boqText, value); }
        private string companyText = string.Empty;
        public string CompanyText { get => companyText; private set => Set(ref companyText, value); }

        private string checksTitle = string.Empty, checksColor = "#FF9AA7B8";
        public string ChecksTitle { get => checksTitle; private set => Set(ref checksTitle, value); }
        public string ChecksColor { get => checksColor; private set => Set(ref checksColor, value); }

        // ------------------------------------------------------------------ utilitaires
        private static string IntText(int? v) => v?.ToString(Fr) ?? string.Empty;
        private static string PctText(decimal? v) => v?.ToString("0.##", Fr) ?? string.Empty;
        private static int? ParseInt(string s) => int.TryParse((s ?? string.Empty).Trim(), NumberStyles.Integer, Fr, out int v) && v >= 0 ? v : (int?)null;
        private static decimal? ParsePct(string s)
        {
            string t = (s ?? string.Empty).Replace("%", string.Empty).Trim().Replace('.', ',');
            return decimal.TryParse(t, NumberStyles.Number, Fr, out decimal v) && v >= 0 && v <= 100 ? v : (decimal?)null;
        }
        internal static DateTime? ParseDate(string s) =>
            DateTime.TryParseExact((s ?? string.Empty).Trim(), new[] { "dd/MM/yyyy", "d/M/yyyy", "dd/MM/yy" }, Fr, DateTimeStyles.None, out DateTime d) ? d.Date : (DateTime?)null;
        private static DateTime? ParseDateTime(string s) =>
            DateTime.TryParseExact((s ?? string.Empty).Trim(), new[] { "dd/MM/yyyy HH:mm", "dd/MM/yyyy H:mm", "d/M/yyyy HH:mm", "dd/MM/yyyy HH'h'mm", "dd/MM/yyyy" },
                Fr, DateTimeStyles.None, out DateTime d) ? d : (DateTime?)null;

        // ------------------------------------------------------------------ chargement
        public void Refresh(string path, string title, BoqResult result, ProjectInfo identity)
        {
            try
            {
                projectTitle = title;
                boq = result;
                project = identity;
                int quantified = boq?.AllLines.Count(l => l.Quantity > 0) ?? 0;
                int unpriced = boq?.AllLines.Count(l => l.Quantity > 0 && !l.UnitPrice.HasValue) ?? 0;
                BoqText = boq == null ? "Aucune analyse : lancez l'analyse pour remplir le BPU et le DQE."
                    : quantified + " article" + (quantified > 1 ? "s" : string.Empty) + " quantifié" + (quantified > 1 ? "s" : string.Empty) + " dans " +
                      boq.Lots.Count(l => l.Lines.Any(x => x.Quantity > 0)) + " lot(s)" +
                      (unpriced > 0 ? " — " + unpriced + " sans prix" : " — tous chiffrés") +
                      " — total " + boq.TotalIncludingVat.ToString("N2", Fr) + " " + boq.Currency + " TTC" + (boq.IsComplete ? string.Empty : " (incomplet)");
                CompanyText = identity?.Company == null || identity.Company.IsEmpty ? "Notre entreprise : non renseignée (Paramètres du projet)" : "Soumissionnaire : " + identity.Company.DisplayShort;

                if (!string.Equals(path, projectPath, StringComparison.OrdinalIgnoreCase))
                {
                    projectPath = path;
                    filePath = string.IsNullOrEmpty(path) ? null : TenderStore.PathFor(path);
                    file = TenderBook.NewFile();
                    Status = filePath == null ? "Enregistrez d'abord le projet : l'appel d'offres est gardé à côté du fichier projet." : string.Empty;
                    if (filePath != null)
                    {
                        var issues = new List<BoqIssue>();
                        TenderFile f = TenderStore.Load(filePath, issues);
                        if (f != null) file = f;
                        else
                        {
                            Status = "Fichier d'appel d'offres illisible : il n'a pas été modifié. " + string.Join(" ", issues.Select(i => i.Message));
                            filePath = null;   // ne jamais ecraser un fichier illisible
                        }
                    }
                    loading = true;
                    Pieces.Clear();
                    foreach (TenderPiece p in file.Pieces) Pieces.Add(new TenderPieceRow(p, this));
                    loading = false;
                    foreach (var prop in GetType().GetProperties().Where(p => p.PropertyType == typeof(string) && p.Name != nameof(Status))) Raise(prop.Name);
                }
                Recheck();
            }
            catch (Exception ex)
            {
                loading = false;
                BoqLog.Error("Appel d'offres non chargé.", ex);
                Status = "Appel d'offres non chargé : " + ex.Message;
            }
        }

        internal void Changed()
        {
            if (loading) return;
            Save();
            Recheck();
        }

        private void Save()
        {
            if (string.IsNullOrEmpty(filePath))
            {
                if (string.IsNullOrEmpty(projectPath)) Status = "Non enregistré : enregistrez d'abord le projet.";
                return;
            }
            try { TenderStore.Save(filePath, file); }
            catch (Exception ex)
            {
                BoqLog.Error("Appel d'offres non enregistré.", ex);
                Status = "NON enregistré : " + ex.Message;
            }
        }

        private void Recheck()
        {
            List<TenderCheck> list = isOffer ? TenderBook.CheckOffer(file, boq, project?.Company, DateTime.Now) : TenderBook.CheckDossier(file, boq);
            Checks.Clear();
            foreach (TenderCheck c in list.OrderByDescending(c => c.IsBlocking)) Checks.Add(new TenderCheckRow(c));
            int blocking = list.Count(c => c.IsBlocking);
            ChecksTitle = list.Count == 0 ? (isOffer ? "Offre prête à déposer" : "Dossier prêt à diffuser")
                : blocking > 0 ? blocking + " point" + (blocking > 1 ? "s" : string.Empty) + " bloquant" + (blocking > 1 ? "s" : string.Empty) + (list.Count > blocking ? ", " + (list.Count - blocking) + " à vérifier" : string.Empty)
                : list.Count + " point" + (list.Count > 1 ? "s" : string.Empty) + " à vérifier";
            ChecksColor = list.Count == 0 ? "#FF21E6A1" : blocking > 0 ? "#FFFF4D6D" : "#FFFFC233";
            Raise(nameof(PiecesSummary));
            Raise(nameof(Countdown));
            Raise(nameof(CountdownColor));
            foreach (TenderPieceRow r in Pieces) r.Update();
        }

        // ------------------------------------------------------------------ pieces
        private void AddPiece()
        {
            var p = new TenderPiece { Name = "Nouvelle pièce" };
            file.Pieces.Add(p);
            Pieces.Add(new TenderPieceRow(p, this));
            Changed();
            Status = "Pièce ajoutée : renommez-la dans la liste.";
        }

        private void RemovePiece(TenderPieceRow row)
        {
            if (row == null) return;
            file.Pieces.Remove(row.Piece);
            Pieces.Remove(row);
            Changed();
            Status = "Pièce retirée : " + row.Piece.Name + ".";
        }

        private void AddStandardPieces()
        {
            int added = 0;
            foreach (string n in TenderBook.StandardPieces)
            {
                if (file.Pieces.Any(p => string.Equals(p.Name, n, StringComparison.OrdinalIgnoreCase))) continue;
                var p = new TenderPiece { Name = n };
                file.Pieces.Add(p);
                Pieces.Add(new TenderPieceRow(p, this));
                added++;
            }
            Changed();
            Status = added == 0 ? "La liste type est déjà complète." : added + " pièce(s) de la liste type ajoutée(s).";
        }

        // ------------------------------------------------------------------ export
        private void Export(bool dossier)
        {
            int blocking = (dossier ? TenderBook.CheckDossier(file, boq) : TenderBook.CheckOffer(file, boq, project?.Company, DateTime.Now)).Count(c => c.IsBlocking);
            export?.Invoke(new TenderExportRequest
            {
                IsDossier = dossier, ProjectFilePath = projectPath, ProjectTitle = projectTitle, Today = DateTime.Today,
                Tender = file, Boq = boq, Project = project
            });
            Status = (dossier ? "Dossier d'appel d'offres" : "Offre") + " en cours de création (Word + Excel, à côté du projet)." +
                     (blocking > 0 ? " Attention : " + blocking + " point(s) bloquant(s) restent à corriger avant " + (dossier ? "diffusion." : "dépôt.") : string.Empty);
        }
    }
}

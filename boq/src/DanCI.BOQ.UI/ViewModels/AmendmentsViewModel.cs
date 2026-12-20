using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Globalization;
using System.Linq;
using System.Windows.Input;
using DanCI.BOQ.Core.Contract;
using DanCI.BOQ.Core.Diagnostics;
using DanCI.BOQ.Core.Model;
using DanCI.BOQ.Core.Revisions;
using DanCI.BOQ.UI.Mvvm;

namespace DanCI.BOQ.UI.ViewModels
{
    public sealed class AmendmentLineRow
    {
        public string Code { get; set; }
        public string Lot { get; set; }
        public string Designation { get; set; }
        public string Cause { get; set; }
        public string ContractQuantity { get; set; }
        public string CurrentQuantity { get; set; }
        public string DeltaQuantity { get; set; }
        public string ContractUnitPrice { get; set; }
        public string Amount { get; set; }
        public string Note { get; set; }
        public string Color { get; set; }
        public bool InModel { get; set; }
        /// <summary>Article sans PU au marche : un prix nouveau convenu peut etre saisi (0.133.0).</summary>
        public bool IsNewPrice { get; set; }
        /// <summary>Saisie du prix nouveau convenu (vide = a saisir).</summary>
        public string AgreedInput { get; set; }
    }

    /// <summary>Un avenant numerote dans la liste (0.133.0).</summary>
    public sealed class AmendmentRecordRow
    {
        public AmendmentRecord Record { get; set; }
        public string Number { get; set; }
        public string Title { get; set; }
        public string Date { get; set; }
        public string Status { get; set; }
        public string Total { get; set; }
        public string ToPrice { get; set; }
        public string Decision { get; set; }
        public string Color { get; set; }
    }

    public sealed class AmendmentLotRow
    {
        public string Lot { get; set; }
        public string Lines { get; set; }
        public string Amount { get; set; }
        public string ToPrice { get; set; }
        public string Color { get; set; }
    }

    public sealed class AmendmentLevelRow
    {
        public string Level { get; set; }
        public int Added { get; set; }
        public int Removed { get; set; }
        public int Modified { get; set; }
    }

    public sealed class AmendmentElementRow
    {
        public string Change { get; set; }
        public string Level { get; set; }
        public string Category { get; set; }
        public string TypeName { get; set; }
        public string Article { get; set; }
        public string Before { get; set; }
        public string After { get; set; }
        public string Delta { get; set; }
        public string Color { get; set; }
        public long ElementId { get; set; }
    }

    /// <summary>
    /// Onglet « Avenants » (0.132.0) : on fige le marche signe, puis chaque analyse de la maquette est
    /// comparee a lui. Ecarts chiffres aux PU DU MARCHE ; article nouveau ou sans prix = « prix à saisir ».
    /// Lit et ecrit seulement le fichier « &lt;projet&gt;_DanCI_marche.json » : la maquette n'est jamais touchee.
    /// Toute erreur est affichee dans l'onglet, sans jamais interrompre l'analyse ni Revit.
    /// </summary>
    public sealed class AmendmentsViewModel : ObservableObject
    {
        private static readonly CultureInfo Fr = CultureInfo.GetCultureInfo("fr-FR");
        public const int MaxElementRows = 500;

        private readonly Action<IReadOnlyCollection<ElementRef>> select;
        private readonly Action<AmendmentExportRequest> export;
        private AmendmentRegister register;
        private AmendmentComparison comparison;
        private AmendmentRecordRow selectedRecord;
        private AnalysisOutcome outcome;
        private string projectPath;
        private ProjectInfo identity;
        private ContractBaseline baseline;
        private AmendmentLineRow selectedLine;

        public AmendmentsViewModel(Action<IReadOnlyCollection<ElementRef>> select, Action<AmendmentExportRequest> export = null)
        {
            this.select = select;
            this.export = export;
            SavePricesCommand = new RelayCommand(_ => SavePrices(), _ => register != null && baseline != null && Lines.Any(l => l.IsNewPrice));
            CreateCommand = new RelayCommand(_ => Create(), _ => register != null && comparison != null && pendingCount > 0);
            ValidateCommand = new RelayCommand(_ => Decide(true), _ => register != null && selectedRecord?.Record.Status == AmendmentStatus.Proposed);
            RefuseCommand = new RelayCommand(_ => Decide(false), _ => register != null && selectedRecord?.Record.Status == AmendmentStatus.Proposed);
            DeleteCommand = new RelayCommand(_ => DeleteLast(), _ => register != null && register.Amendments.Count > 0);
            ExportCommand = new RelayCommand(_ => Export(), _ => export != null && selectedRecord != null && baseline != null && !string.IsNullOrEmpty(projectPath));
            FreezeCommand = new RelayCommand(_ => Freeze(), _ => outcome?.Boq != null && !string.IsNullOrEmpty(projectPath));
            SelectLineCommand = new RelayCommand(_ => SelectLine(), _ => selectedLine != null && selectedLine.InModel && outcome?.Boq != null);
        }

        public ICommand FreezeCommand { get; }
        public ICommand SelectLineCommand { get; }
        public ICommand SavePricesCommand { get; }
        public ICommand CreateCommand { get; }
        public ICommand ValidateCommand { get; }
        public ICommand RefuseCommand { get; }
        public ICommand DeleteCommand { get; }
        public ICommand ExportCommand { get; }

        public ObservableCollection<AmendmentRecordRow> Records { get; } = new ObservableCollection<AmendmentRecordRow>();

        public AmendmentRecordRow SelectedRecord
        {
            get => selectedRecord;
            set => Set(ref selectedRecord, value);
        }

        private int pendingCount;
        private string newTitle = string.Empty, decisionBy = Environment.UserName ?? string.Empty, refuseReason = string.Empty;
        private string initialText = "—", validatedText = "—", proposedText = "—", updatedText = "—", pendingText = "—", contractSummaryText = string.Empty;

        /// <summary>Objet du prochain avenant (vide = « Avenant n° k »).</summary>
        public string NewTitle { get => newTitle; set => Set(ref newTitle, value); }
        /// <summary>Nom de la personne qui valide ou refuse.</summary>
        public string DecisionBy { get => decisionBy; set => Set(ref decisionBy, value); }
        public string RefuseReason { get => refuseReason; set => Set(ref refuseReason, value); }
        public string InitialText { get => initialText; private set => Set(ref initialText, value); }
        public string ValidatedText { get => validatedText; private set => Set(ref validatedText, value); }
        public string ProposedText { get => proposedText; private set => Set(ref proposedText, value); }
        public string UpdatedText { get => updatedText; private set => Set(ref updatedText, value); }
        public string PendingText { get => pendingText; private set => Set(ref pendingText, value); }

        /// <summary>Resume du marche (Situations, bande du tableau de bord) ; vide sans marche de reference.</summary>
        public string ContractSummaryText
        {
            get => contractSummaryText;
            private set { if (Set(ref contractSummaryText, value)) Raise(nameof(HasContractSummary)); }
        }

        public bool HasContractSummary => !string.IsNullOrEmpty(ContractSummaryText);

        public ObservableCollection<AmendmentLineRow> Lines { get; } = new ObservableCollection<AmendmentLineRow>();
        public ObservableCollection<AmendmentLotRow> Lots { get; } = new ObservableCollection<AmendmentLotRow>();
        public ObservableCollection<AmendmentLevelRow> Levels { get; } = new ObservableCollection<AmendmentLevelRow>();
        public ObservableCollection<AmendmentElementRow> Elements { get; } = new ObservableCollection<AmendmentElementRow>();

        public AmendmentLineRow SelectedLine
        {
            get => selectedLine;
            set => Set(ref selectedLine, value);
        }

        private string baselineText = "Aucun marché de référence : analysez la maquette du marché signé, puis cliquez « Figer comme marché signé ».";
        private string deltaText = "—", increaseText = "—", decreaseText = "—", toPriceText = "—", message = string.Empty, status = string.Empty, elementsHeader = "Éléments modifiés";
        private string deltaColor = Neon.Muted;
        private bool hasBaseline;

        public bool HasBaseline { get => hasBaseline; private set => Set(ref hasBaseline, value); }

        /// <summary>Total HT (travaux, prix du marche) des avenants valides ; 0 sans registre (utilise par la tresorerie, 0.134.0).</summary>
        public decimal ValidatedWorksTotal => register?.ValidatedTotal ?? 0m;
        public string BaselineText { get => baselineText; private set => Set(ref baselineText, value); }
        public string DeltaText { get => deltaText; private set => Set(ref deltaText, value); }
        public string DeltaColor { get => deltaColor; private set => Set(ref deltaColor, value); }
        public string IncreaseText { get => increaseText; private set => Set(ref increaseText, value); }
        public string DecreaseText { get => decreaseText; private set => Set(ref decreaseText, value); }
        public string ToPriceText { get => toPriceText; private set => Set(ref toPriceText, value); }
        public string ElementsHeader { get => elementsHeader; private set => Set(ref elementsHeader, value); }

        public string Message
        {
            get => message;
            private set { if (Set(ref message, value)) Raise(nameof(HasMessage)); }
        }

        public bool HasMessage => !string.IsNullOrEmpty(Message);
        public string Status { get => status; private set => Set(ref status, value); }

        /// <summary>Nouvelle analyse ou nouveau projet : relit le marche et recalcule les ecarts.</summary>
        public void Refresh(AnalysisOutcome result, string path, ProjectInfo project)
        {
            try
            {
                outcome = result;
                projectPath = path;
                identity = project;
                baseline = null;
                register = null;
                comparison = null;
                if (!string.IsNullOrEmpty(path))
                {
                    var issues = new List<BoqIssue>();
                    baseline = ContractBaselineStore.Load(ContractBaselineStore.PathFor(path), issues);
                    if (issues.Count > 0)
                    {
                        Clear("Le fichier du marché de référence est illisible (" + issues[0].Message + "). Il n'a pas été modifié ; vous pouvez figer à nouveau le marché.");
                        RefreshRecords();
                        return;
                    }
                    register = AmendmentRegisterStore.Load(AmendmentRegisterStore.PathFor(path), issues);
                    if (register == null)
                    {
                        Status = "Le registre des avenants est illisible (" + (issues.Count > 0 ? issues[0].Message : "?") + ") : il n'a pas été modifié ; les avenants sont bloqués tant qu'il n'est pas réparé.";
                    }
                }
                Compute();
                RefreshRecords();
            }
            catch (Exception ex)
            {
                BoqLog.Error("Avenants : comparaison au marché non calculée (Revit continue).", ex);
                Clear("Comparaison au marché impossible (" + ex.Message + ").");
            }
        }

        private void Compute()
        {
            HasBaseline = baseline != null;
            if (baseline == null)
            {
                Clear(string.IsNullOrEmpty(projectPath)
                    ? "Enregistrez d'abord le projet Revit : le marché de référence est rangé à côté de son fichier."
                    : outcome?.Boq == null
                        ? "Lancez l'analyse de la maquette du marché signé, puis cliquez « Figer comme marché signé »."
                        : "Aucun marché de référence. Si la maquette analysée est celle du marché signé, cliquez « Figer comme marché signé ».");
                BaselineText = "Aucun marché de référence.";
                return;
            }
            BoqSnapshot s = baseline.Snapshot;
            BaselineText = baseline.Label + " — figé le " + baseline.Date.ToString("dd/MM/yyyy HH:mm", Fr) +
                           " — travaux " + s.WorksTotal.ToString("N2", Fr) + " " + s.Currency + " HT" +
                           (string.IsNullOrEmpty(baseline.Scope) ? string.Empty : " — portée : " + baseline.Scope) +
                           (s.IsComplete ? string.Empty : " — devis du marché incomplet (des prix manquaient)");
            if (outcome?.Boq == null)
            {
                Clear("Lancez l'analyse de la maquette actuelle pour voir les écarts avec le marché.");
                return;
            }

            BoqSnapshot current = BoqSnapshot.From(outcome.Boq, identity, DanCI.BOQ.Core.Validation.QuantityFingerprint.Compute(outcome.Quantities), DateTime.Now);
            AmendmentComparison c = AmendmentComparer.Compare(baseline, current, ContractElement.From(outcome.Boq), outcome.ScopeDescription, register?.AgreedPriceMap());
            comparison = c;
            string cur = s.Currency;

            Lines.Clear();
            foreach (AmendmentLine l in c.Changed.OrderBy(l => l.NeedsPrice ? 0 : 1).ThenByDescending(l => Math.Abs(l.Amount ?? 0m)).ThenBy(l => l.Code, StringComparer.Ordinal))
            {
                string unit = string.IsNullOrEmpty(l.Unit) ? string.Empty : " " + l.Unit;
                Lines.Add(new AmendmentLineRow
                {
                    Code = l.Code, Lot = l.Lot, Designation = l.Designation, Cause = l.Cause,
                    ContractQuantity = l.ContractQuantity.HasValue ? l.ContractQuantity.Value.ToString("N2", Fr) + unit : "—",
                    CurrentQuantity = l.CurrentQuantity.HasValue ? l.CurrentQuantity.Value.ToString("N2", Fr) + unit : "—",
                    DeltaQuantity = Signed(l.DeltaQuantity) + unit,
                    ContractUnitPrice = l.ContractUnitPrice.HasValue ? l.ContractUnitPrice.Value.ToString("N2", Fr) : "—",
                    Amount = l.Amount.HasValue ? Signed(l.Amount.Value) : "PRIX À SAISIR",
                    Note = l.NeedsPrice
                        ? (l.CurrentUnitPrice.HasValue ? "Prix nouveau à convenir (PU du devis actuel, pour information : " + l.CurrentUnitPrice.Value.ToString("N2", Fr) + ")" : "Prix nouveau à convenir")
                        : l.UsesAgreedPrice ? "Prix nouveau convenu" : string.Empty,
                    Color = l.NeedsPrice ? Neon.Red : l.DeltaQuantity > 0m ? Neon.Yellow : Neon.Green,
                    InModel = l.CurrentQuantity.HasValue,
                    IsNewPrice = !l.ContractUnitPrice.HasValue,
                    AgreedInput = l.AgreedUnitPrice.HasValue ? l.AgreedUnitPrice.Value.ToString("0.##", Fr) : string.Empty
                });
            }
            Lots.Clear();
            foreach (AmendmentLot lot in c.Lots)
            {
                Lots.Add(new AmendmentLotRow
                {
                    Lot = lot.Code + " — " + lot.Designation, Lines = lot.ChangedLines.ToString(Fr),
                    Amount = Signed(lot.PricedAmount) + " " + cur, ToPrice = lot.LinesToPrice == 0 ? "—" : lot.LinesToPrice.ToString(Fr),
                    Color = lot.LinesToPrice > 0 ? Neon.Red : lot.PricedAmount > 0m ? Neon.Yellow : lot.PricedAmount < 0m ? Neon.Green : Neon.Muted
                });
            }
            Levels.Clear();
            foreach (AmendmentLevel lv in c.Levels)
            {
                Levels.Add(new AmendmentLevelRow { Level = lv.Level, Added = lv.Added, Removed = lv.Removed, Modified = lv.Modified });
            }
            Elements.Clear();
            foreach (AmendmentElement e in c.Elements.OrderBy(e => e.Level ?? string.Empty, StringComparer.CurrentCulture).ThenBy(e => e.LineCode, StringComparer.Ordinal).Take(MaxElementRows))
            {
                string unit = string.IsNullOrEmpty(e.Unit) ? string.Empty : " " + e.Unit;
                Elements.Add(new AmendmentElementRow
                {
                    Change = e.Kind == ChangeKind.Added ? "Ajouté" : e.Kind == ChangeKind.Removed ? "Supprimé" : "Modifié",
                    Level = e.Level ?? "(sans niveau)", Category = e.Category, TypeName = e.TypeName, Article = e.LineCode,
                    Before = e.ContractValue.HasValue ? e.ContractValue.Value.ToString("N3", Fr) + unit : "—",
                    After = e.CurrentValue.HasValue ? e.CurrentValue.Value.ToString("N3", Fr) + unit : "—",
                    Delta = Signed((decimal)Math.Round(e.Delta, 3), "N3") + unit,
                    Color = e.Kind == ChangeKind.Added ? Neon.Yellow : e.Kind == ChangeKind.Removed ? Neon.Green : Neon.Cyan,
                    ElementId = e.ElementId
                });
            }
            ElementsHeader = c.Elements.Count == 0 ? "Éléments modifiés (aucun)" :
                "Éléments modifiés (" + c.Elements.Count + (c.Elements.Count > MaxElementRows ? ", " + MaxElementRows + " premiers affichés" : string.Empty) + ")";

            decimal delta = c.PricedDelta;
            DeltaText = Signed(delta) + " " + cur + " HT";
            DeltaColor = c.LinesToPrice > 0 ? Neon.Red : delta > 0m ? Neon.Yellow : delta < 0m ? Neon.Green : Neon.Muted;
            IncreaseText = Signed(c.PricedIncrease) + " " + cur;
            DecreaseText = Signed(c.PricedDecrease) + " " + cur;
            ToPriceText = c.LinesToPrice == 0 ? "aucun" : c.LinesToPrice + " article(s)";

            var notes = new List<string>();
            if (!c.HasChanges)
            {
                notes.Add(c.SameModel
                    ? "Aucun écart : le métré est identique au marché signé."
                    : "La maquette a changé, mais aucune quantité du devis n'est différente du marché.");
            }
            if (c.LinesToPrice > 0) notes.Add(c.LinesToPrice + " article(s) sans prix au marché : le montant de l'avenant n'est PAS complet tant que ces prix nouveaux ne sont pas convenus.");
            if (!c.SameCurrency) notes.Add("ATTENTION : la devise a changé (" + s.Currency + " → " + current.Currency + ") ; les écarts sont chiffrés dans la devise du marché.");
            if (c.ScopeDiffers) notes.Add("ATTENTION : la portée de l'analyse (« " + outcome.ScopeDescription + " ») n'est pas celle du marché (« " + baseline.Scope + " ») : analysez le même périmètre pour un avenant juste.");
            if (c.PriceOnlyChanges > 0) notes.Add(c.PriceOnlyChanges + " article(s) ont un PU différent dans le devis actuel : hors avenant, les prix du marché restent ceux du contrat.");
            notes.Add("Montants HT des travaux, aux prix unitaires du marché, avant frais et marges éventuels du devis.");
            Message = string.Join("\n", notes);
        }

        // ------------------------------------------------------------------ avenants numerotes (0.133.0)

        /// <summary>Liste des avenants, montants du marche, ecarts restant a passer en avenant.</summary>
        private void RefreshRecords()
        {
            try
            {
                int keep = selectedRecord?.Record.Number ?? -1;
                Records.Clear();
                string cur = baseline?.Snapshot?.Currency ?? string.Empty;
                foreach (AmendmentRecord a in (register?.Amendments ?? new List<AmendmentRecord>()).OrderBy(a => a.Number))
                {
                    Records.Add(new AmendmentRecordRow
                    {
                        Record = a,
                        Number = "n° " + a.Number,
                        Title = a.Title,
                        Date = a.Date.ToString("dd/MM/yyyy", Fr),
                        Status = a.StatusText,
                        Total = Signed(a.Total) + " " + (a.Currency ?? cur),
                        ToPrice = a.LinesToPrice == 0 ? "—" : a.LinesToPrice.ToString(Fr),
                        Decision = a.DecisionDate.HasValue ? a.DecisionDate.Value.ToString("dd/MM/yyyy", Fr) + " · " + a.DecidedBy + (string.IsNullOrEmpty(a.Reason) ? string.Empty : " · " + a.Reason) : string.Empty,
                        Color = a.Status == AmendmentStatus.Validated ? Neon.Green : a.Status == AmendmentStatus.Refused ? Neon.Red : Neon.Yellow
                    });
                }
                SelectedRecord = Records.FirstOrDefault(r => r.Record.Number == keep) ?? Records.LastOrDefault();

                pendingCount = comparison != null && register != null ? AmendmentBook.Pending(comparison, register).Count : 0;
                PendingText = comparison == null ? "—" : pendingCount == 0 ? "aucun" : pendingCount + " article(s)";
                if (baseline == null)
                {
                    InitialText = ValidatedText = ProposedText = UpdatedText = "—";
                    ContractSummaryText = string.Empty;
                    return;
                }
                decimal initial = baseline.Snapshot.WorksTotal;
                decimal validated = register?.ValidatedTotal ?? 0m;
                decimal proposed = register?.ProposedTotal ?? 0m;
                InitialText = initial.ToString("N2", Fr) + " " + cur;
                ValidatedText = Signed(validated) + " " + cur;
                ProposedText = Signed(proposed) + " " + cur;
                UpdatedText = (initial + validated).ToString("N2", Fr) + " " + cur;
                int nValid = register?.Amendments.Count(a => a.Status == AmendmentStatus.Validated) ?? 0;
                ContractSummaryText = "Marché initial " + InitialText + " HT · avenants validés (" + nValid + ") " + ValidatedText +
                                      " · marché actualisé " + UpdatedText + " HT" + (proposed != 0m ? " · en attente " + ProposedText : string.Empty);
            }
            catch (Exception ex)
            {
                BoqLog.Error("Avenants : liste non calculée (Revit continue).", ex);
                Status = "Liste des avenants non calculée : " + ex.Message;
            }
        }

        private bool SaveRegister()
        {
            try
            {
                AmendmentRegisterStore.Save(AmendmentRegisterStore.PathFor(projectPath), register);
                return true;
            }
            catch (Exception ex)
            {
                BoqLog.Error("Avenants : registre non enregistré.", ex);
                Status = "Registre des avenants NON enregistré : " + ex.Message;
                return false;
            }
        }

        /// <summary>Lit les prix nouveaux saisis dans la liste des articles, les enregistre et recalcule.</summary>
        private void SavePrices()
        {
            if (register == null || string.IsNullOrEmpty(projectPath)) return;
            var bad = new List<string>();
            int n = 0;
            foreach (AmendmentLineRow row in Lines.Where(l => l.IsNewPrice))
            {
                string text = (row.AgreedInput ?? string.Empty).Trim().Replace(" ", string.Empty).Replace("\u00A0", string.Empty).Replace("\u202F", string.Empty);
                if (text.Length == 0) continue;
                if (!decimal.TryParse(text.Replace('.', ','), NumberStyles.Number, Fr, out decimal pu) || pu < 0m)
                {
                    bad.Add(row.Code);
                    continue;
                }
                register.AgreedPrices.RemoveAll(p => string.Equals(p.Code, row.Code, StringComparison.Ordinal));
                register.AgreedPrices.Add(new AgreedPrice { Code = row.Code, UnitPrice = pu, Date = DateTime.Now });
                n++;
            }
            int filled = AmendmentBook.ApplyAgreedPrices(register);
            if (!SaveRegister()) return;
            Compute();
            RefreshRecords();
            Status = n + " prix nouveau(x) enregistré(s)" + (filled > 0 ? ", " + filled + " ligne(s) d'avenant proposé complétée(s)" : string.Empty) +
                     (bad.Count > 0 ? ". Prix illisible(s), non enregistré(s) : " + string.Join(", ", bad) : ".");
        }

        private void Create()
        {
            try
            {
                if (register == null || comparison == null) return;
                AmendmentRecord a = AmendmentBook.CreateNext(comparison, register, NewTitle, DateTime.Now);
                if (a == null)
                {
                    Status = "Aucun écart nouveau : tout est déjà passé en avenant.";
                    return;
                }
                if (!SaveRegister())
                {
                    register.Amendments.Remove(a);
                    return;
                }
                NewTitle = string.Empty;
                RefreshRecords();
                SelectedRecord = Records.FirstOrDefault(r => r.Record == a);
                Status = "Avenant n° " + a.Number + " créé (proposé) : " + a.Lines.Count + " article(s), " + Signed(a.Total) + " " + a.Currency + " HT" +
                         (a.IsComplete ? "." : " — " + a.LinesToPrice + " prix nouveau(x) à saisir avant validation.");
            }
            catch (Exception ex)
            {
                BoqLog.Error("Avenants : création impossible.", ex);
                Status = "Avenant non créé : " + ex.Message;
            }
        }

        private void Decide(bool validate)
        {
            AmendmentRecord a = selectedRecord?.Record;
            if (a == null || register == null) return;
            AmendmentStatus before = a.Status;
            string by = a.DecidedBy, reason = a.Reason;
            DateTime? when = a.DecisionDate;
            string error = validate ? AmendmentBook.Validate(a, DecisionBy, DateTime.Now) : AmendmentBook.Refuse(a, DecisionBy, RefuseReason, DateTime.Now);
            if (error != null)
            {
                Status = error;
                return;
            }
            if (!SaveRegister())
            {
                a.Status = before; a.DecidedBy = by; a.Reason = reason; a.DecisionDate = when;
                return;
            }
            RefuseReason = string.Empty;
            RefreshRecords();
            Status = "Avenant n° " + a.Number + (validate ? " validé" : " refusé") + " par " + a.DecidedBy + ".";
        }

        private void DeleteLast()
        {
            if (register == null) return;
            AmendmentRecord last = register.Amendments.OrderByDescending(a => a.Number).FirstOrDefault();
            if (last == null) return;
            if (last.Status == AmendmentStatus.Proposed &&
                System.Windows.MessageBox.Show(DanCI.BOQ.UI.Localization.UiLanguage.T("Supprimer l'avenant n° " + last.Number + " (proposé) ?"), DanCI.BOQ.UI.Localization.UiLanguage.T("DanCI — avenants"),
                    System.Windows.MessageBoxButton.YesNo, System.Windows.MessageBoxImage.Question, System.Windows.MessageBoxResult.No) != System.Windows.MessageBoxResult.Yes) return;
            string error = AmendmentBook.DeleteLastProposed(register);
            if (error != null)
            {
                Status = error;
                return;
            }
            if (!SaveRegister())
            {
                register.Amendments.Add(last);
                return;
            }
            RefreshRecords();
            Status = "Avenant n° " + last.Number + " supprimé.";
        }

        private void Export()
        {
            AmendmentRecord a = selectedRecord?.Record;
            if (a == null || baseline == null) return;
            export?.Invoke(new AmendmentExportRequest
            {
                ProjectFilePath = projectPath,
                ProjectTitle = identity?.Name ?? outcome?.DocumentTitle ?? baseline.Snapshot.Project,
                Client = identity?.Client,
                Contractor = identity?.Contractor,
                BaselineLabel = baseline.Label,
                BaselineDate = baseline.Date,
                InitialWorks = baseline.Snapshot.WorksTotal,
                PreviousValidated = register?.Amendments.Where(x => x.Status == AmendmentStatus.Validated && x.Number < a.Number).Sum(x => x.Total) ?? 0m,
                Currency = a.Currency ?? baseline.Snapshot.Currency,
                Amendment = a
            });
            Status = "Avenant n° " + a.Number + " : PDF et Excel en cours de création…";
        }

        private void Clear(string note)
        {
            comparison = null;
            Lines.Clear();
            Lots.Clear();
            Levels.Clear();
            Elements.Clear();
            DeltaText = "—";
            DeltaColor = Neon.Muted;
            IncreaseText = "—";
            DecreaseText = "—";
            ToPriceText = "—";
            ElementsHeader = "Éléments modifiés";
            Message = note ?? string.Empty;
        }

        private void Freeze()
        {
            try
            {
                if (outcome?.Boq == null || string.IsNullOrEmpty(projectPath)) return;
                string path = ContractBaselineStore.PathFor(projectPath);
                string question = baseline == null
                    ? "Figer l'analyse actuelle comme MARCHÉ SIGNÉ ?\n\nTous les avenants seront calculés par rapport à ce métré et à ces prix unitaires."
                    : "Un marché de référence existe déjà (" + baseline.Label + ", figé le " + baseline.Date.ToString("dd/MM/yyyy HH:mm", Fr) + ").\n\n" +
                      "Le REMPLACER par l'analyse actuelle ? Les écarts seront alors recalculés depuis zéro.\n(L'ancien fichier est gardé en copie « .ancien.json ».)" +
                      ((register?.Amendments.Count ?? 0) > 0 ? "\n\nATTENTION : " + register.Amendments.Count + " avenant(s) existent déjà ; ils restent dans le registre mais se rapportaient à l'ancien marché." : string.Empty);
                if (System.Windows.MessageBox.Show(DanCI.BOQ.UI.Localization.UiLanguage.T(question), DanCI.BOQ.UI.Localization.UiLanguage.T("DanCI — marché de référence"), System.Windows.MessageBoxButton.YesNo,
                        System.Windows.MessageBoxImage.Question, System.Windows.MessageBoxResult.No) != System.Windows.MessageBoxResult.Yes) return;
                if (baseline != null && System.IO.File.Exists(path))
                {
                    System.IO.File.Copy(path, path.Substring(0, path.Length - ".json".Length) + ".ancien.json", true);
                }
                ContractBaseline b = ContractBaseline.From(outcome.Boq, identity,
                    DanCI.BOQ.Core.Validation.QuantityFingerprint.Compute(outcome.Quantities), outcome.ScopeDescription, "Marché signé", DateTime.Now);
                ContractBaselineStore.Save(path, b);
                baseline = b;
                Compute();
                RefreshRecords();
                Status = "Marché de référence enregistré : " + System.IO.Path.GetFileName(path) + " (à côté du fichier projet).";
            }
            catch (Exception ex)
            {
                BoqLog.Error("Avenants : marché de référence non enregistré (Revit continue).", ex);
                Status = "Marché de référence NON enregistré : " + ex.Message;
            }
        }

        private void SelectLine()
        {
            try
            {
                BoqLine line = outcome?.Boq?.AllLines.FirstOrDefault(l => string.Equals(l.Code, selectedLine?.Code, StringComparison.Ordinal));
                if (line == null || line.ElementRefs.Count == 0)
                {
                    Status = "Cet article n'a pas d'élément dans la maquette actuelle (article supprimé ou forfait).";
                    return;
                }
                select?.Invoke(line.ElementRefs);
            }
            catch (Exception ex)
            {
                BoqLog.Error("Avenants : sélection impossible.", ex);
                Status = "Sélection impossible : " + ex.Message;
            }
        }

        private static string Signed(decimal v, string format = "N2") =>
            v == 0m ? "± 0" : (v > 0m ? "+ " : "− ") + Math.Abs(v).ToString(format, Fr);
    }
}

using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Windows.Input;
using DanCI.BOQ.Core.Contract;
using DanCI.BOQ.Core.Diagnostics;
using DanCI.BOQ.Core.Model;
using DanCI.BOQ.UI.Mvvm;

namespace DanCI.BOQ.UI.ViewModels
{
    /// <summary>Ligne de la liste des contrats (mise a jour sur place).</summary>
    public sealed class SubcontractRow : ObservableObject
    {
        private static readonly CultureInfo Fr = CultureInfo.GetCultureInfo("fr-FR");
        public SubcontractRow(Subcontract c) { Contract = c; }
        public Subcontract Contract { get; }
        public string Number => "ST" + Contract.Number.ToString("00");
        public string Company => Contract.Company ?? string.Empty;
        public string Trade => Contract.Trade ?? string.Empty;
        public string Amount => Contract.UpdatedAmount.HasValue ? Contract.UpdatedAmount.Value.ToString("N0", Fr) : "à saisir";
        public string Executed => Contract.ExecutedShare.HasValue ? (Contract.ExecutedShare.Value * 100m).ToString("0", Fr) + " %" : string.Empty;
        public string Paid => Contract.TotalPaid.ToString("N0", Fr);
        public string Unpaid => Contract.Unpaid > 0m ? Contract.Unpaid.ToString("N0", Fr) : string.Empty;
        public string Status => Contract.StatusText;
        public string StatusColor
        {
            get
            {
                List<SubcontractAlert> a = SubcontractBook.Alerts(Contract, DateTime.Today);
                return a.Any(x => x.IsSerious) ? "#FFFF4D6D" : a.Count > 0 ? "#FFFFC233"
                    : Contract.Status == SubcontractStatus.Finished ? "#FF21E6A1" : Contract.Status == SubcontractStatus.Active ? "#FF5CC8FF" : "#FF9AA7B8";
            }
        }

        public void Update()
        {
            foreach (string n in new[] { nameof(Company), nameof(Trade), nameof(Amount), nameof(Executed), nameof(Paid), nameof(Unpaid), nameof(Status), nameof(StatusColor) })
                Raise(n);
        }
    }

    /// <summary>Ligne (lecture seule) d'un decompte du contrat choisi.</summary>
    public sealed class SubcontractStatementRow
    {
        private static readonly CultureInfo Fr = CultureInfo.GetCultureInfo("fr-FR");
        public SubcontractStatementRow(Subcontract c, SubcontractStatement s)
        {
            Statement = s;
            Number = s.Number.ToString(Fr);
            Date = s.Date.ToString("dd/MM/yyyy", Fr);
            Cumulative = s.CumulativeWorks.ToString("N2", Fr);
            Retention = s.CumulativeRetention.ToString("N2", Fr);
            Advance = s.CumulativeAdvanceRepaid.ToString("N2", Fr);
            Net = s.NetDue.ToString("N2", Fr);
            bool late = c.IsLate(s, DateTime.Today);
            Due = (c.DueDate(s)?.ToString("dd/MM/yyyy", Fr) ?? "—") + (late ? " — EN RETARD" : string.Empty);
            Paid = s.IsPaid ? (s.PaidAmount ?? s.NetDue).ToString("N2", Fr) + " le " + s.PaidOn.Value.ToString("dd/MM/yyyy", Fr) : "non payé";
            Color = late ? "#FFFF4D6D" : s.IsPaid ? "#FF21E6A1" : "#FFFFC233";
        }

        public SubcontractStatement Statement { get; }
        public string Number { get; }
        public string Date { get; }
        public string Cumulative { get; }
        public string Retention { get; }
        public string Advance { get; }
        public string Net { get; }
        public string Due { get; }
        public string Paid { get; }
        public string Color { get; }
    }

    /// <summary>
    /// Onglet « Sous-traitants » (0.138.0) : contrats, assurance et agrement, decomptes mensuels, paiements et retenues.
    /// Tous les montants sont saisis ; rien n'est deduit du devis. Fichier a cote du projet ; la maquette n'est jamais modifiee.
    /// </summary>
    public sealed class SubcontractsViewModel : ObservableObject
    {
        private static readonly CultureInfo Fr = CultureInfo.GetCultureInfo("fr-FR");
        public static readonly string[] StatusChoices = { "En préparation", "En cours", "Terminé", "Résilié" };

        private readonly Action<SubcontractExportRequest> export;
        private readonly Func<Subcontract, string> context;
        private SubcontractRegister register = new SubcontractRegister();
        private string registerPath, projectPath, projectTitle, currency;
        private SubcontractRow selected;
        private Subcontract rec;
        private bool loading;

        /// <param name="context">Rappel en lecture seule pour un contrat (planning et suivi de ses lots, reserves ouvertes) ; peut etre null.</param>
        public SubcontractsViewModel(Action<SubcontractExportRequest> export, Func<Subcontract, string> context)
        {
            this.export = export;
            this.context = context;
            NewCommand = new RelayCommand(_ => NewContract(), _ => CanSave);
            DeleteCommand = new RelayCommand(_ => { if (Run(() => SubcontractBook.Delete(register, rec), reselect: false)) Status = "Sous-traitant supprimé."; }, _ => CanSave && rec != null);
            AddStatementCommand = new RelayCommand(_ => AddStatement(), _ => CanSave && rec != null);
            MarkPaidCommand = new RelayCommand(_ => MarkPaid(), _ => CanSave && selectedStatement != null && !selectedStatement.Statement.IsPaid);
            CancelPaymentCommand = new RelayCommand(_ => CancelPayment(), _ => CanSave && selectedStatement != null && selectedStatement.Statement.IsPaid);
            DeleteStatementCommand = new RelayCommand(_ => { if (Run(() => SubcontractBook.DeleteLastStatement(rec))) Status = "Dernier décompte supprimé."; }, _ => CanSave && rec != null && rec.Statements.Count > 0);
            AddLotCommand = new RelayCommand(_ => AddLot(), _ => CanSave && rec != null && !string.IsNullOrWhiteSpace(lotToAdd));
            ExportCommand = new RelayCommand(_ => DoExport(), _ => export != null && register.Contracts.Count > 0 && !string.IsNullOrEmpty(projectPath));
        }

        private bool CanSave => !string.IsNullOrEmpty(registerPath);

        public ObservableCollection<SubcontractRow> Rows { get; } = new ObservableCollection<SubcontractRow>();
        public ObservableCollection<SubcontractStatementRow> Statements { get; } = new ObservableCollection<SubcontractStatementRow>();
        public ObservableCollection<string> LotChoices { get; } = new ObservableCollection<string>();
        public ObservableCollection<string> Alerts { get; } = new ObservableCollection<string>();

        public ICommand NewCommand { get; }
        public ICommand DeleteCommand { get; }
        public ICommand AddStatementCommand { get; }
        public ICommand MarkPaidCommand { get; }
        public ICommand CancelPaymentCommand { get; }
        public ICommand DeleteStatementCommand { get; }
        public ICommand AddLotCommand { get; }
        public ICommand ExportCommand { get; }

        private string status = string.Empty;
        public string Status { get => status; private set => Set(ref status, value); }

        // ------------------------------------------------------------------ resume
        private string contractedText = "—", executedText = "—", paidText = "—", unpaidText = "—", retentionText = "—", alertsText = "0";
        public string ContractedText { get => contractedText; private set => Set(ref contractedText, value); }
        public string ExecutedText { get => executedText; private set => Set(ref executedText, value); }
        public string PaidText { get => paidText; private set => Set(ref paidText, value); }
        public string UnpaidText { get => unpaidText; private set => Set(ref unpaidText, value); }
        public string RetentionText { get => retentionText; private set => Set(ref retentionText, value); }
        public string AlertsText { get => alertsText; private set => Set(ref alertsText, value); }
        public bool HasAlerts => Alerts.Count > 0;

        // ------------------------------------------------------------------ contrat choisi
        public SubcontractRow Selected
        {
            get => selected;
            set
            {
                if (!Set(ref selected, value)) return;
                rec = value?.Contract;
                LoadEditor();
            }
        }

        public bool HasContract => rec != null;
        public string Title => rec == null ? "Choisissez un sous-traitant ou cliquez « Nouveau sous-traitant »" : "ST" + rec.Number.ToString("00") + " — " + (rec.Company ?? string.Empty) + " — " + rec.StatusText;
        public string ContextText => rec == null || context == null ? string.Empty : SafeContext();
        public string Totals
        {
            get
            {
                if (rec == null) return string.Empty;
                string c = string.IsNullOrWhiteSpace(currency) ? string.Empty : " " + currency;
                return "Montant actualisé : " + (rec.UpdatedAmount.HasValue ? rec.UpdatedAmount.Value.ToString("N2", Fr) + c : "à saisir") +
                       "   ·   Exécuté : " + rec.Executed.ToString("N2", Fr) + c + (rec.ExecutedShare.HasValue ? " (" + (rec.ExecutedShare.Value * 100m).ToString("0.#", Fr) + " %)" : string.Empty) +
                       Environment.NewLine + "Payé : " + rec.TotalPaid.ToString("N2", Fr) + c + "   ·   Reste à payer : " + rec.Unpaid.ToString("N2", Fr) + c +
                       "   ·   Retenue détenue : " + rec.RetentionHeld.ToString("N2", Fr) + c;
            }
        }

        private string SafeContext()
        {
            try { return context(rec) ?? string.Empty; }
            catch (Exception ex) { BoqLog.Warn("Rappel planning/réserves indisponible : " + ex.Message); return string.Empty; }
        }

        private string Get(Func<Subcontract, string> f) => rec == null ? string.Empty : f(rec) ?? string.Empty;

        private void Put(Action<Subcontract> apply, [System.Runtime.CompilerServices.CallerMemberName] string name = null)
        {
            if (loading || rec == null) return;
            apply(rec);
            Raise(name);
            Save();
            selected?.Update();
            Raise(nameof(Title));
            Raise(nameof(Totals));
            Summarize();
        }

        private static string N(string s) => string.IsNullOrWhiteSpace(s) ? null : s.Trim();

        private static DateTime? ParseDate(string s) =>
            DateTime.TryParseExact((s ?? string.Empty).Trim(), new[] { "dd/MM/yyyy", "d/M/yyyy", "dd/MM/yy" }, Fr, DateTimeStyles.None, out DateTime d) ? d.Date : (DateTime?)null;

        private static decimal? ParseMoney(string s)
        {
            string t = (s ?? string.Empty).Replace(" ", string.Empty).Replace(" ", string.Empty).Replace(" ", string.Empty).Trim();
            if (t.Length == 0) return null;
            if (decimal.TryParse(t, NumberStyles.Number, Fr, out decimal v)) return v;
            if (decimal.TryParse(t, NumberStyles.Number, CultureInfo.InvariantCulture, out v)) return v;
            return null;
        }

        private static string Money(decimal? v) => v.HasValue ? v.Value.ToString("N2", Fr) : string.Empty;
        private static string Day(DateTime? d) => d?.ToString("dd/MM/yyyy", Fr) ?? string.Empty;

        /// <summary>Saisie d'une date facultative : vide = efface ; invalide = message, rien ne change.</summary>
        private void PutDate(string value, Action<Subcontract, DateTime?> apply, [System.Runtime.CompilerServices.CallerMemberName] string name = null)
        {
            string t = (value ?? string.Empty).Trim();
            if (t.Length == 0) { Put(c => apply(c, null), name); return; }
            DateTime? d = ParseDate(t);
            if (d.HasValue) Put(c => apply(c, d), name);
            else if (!loading) Status = "Date invalide : écrivez-la comme 06/12/2026.";
        }

        /// <summary>Saisie d'un montant : vide = 0 (ou « a saisir » si nullable) ; invalide ou negatif = message.</summary>
        private void PutMoney(string value, Action<Subcontract, decimal?> apply, [System.Runtime.CompilerServices.CallerMemberName] string name = null)
        {
            string t = (value ?? string.Empty).Trim();
            if (t.Length == 0) { Put(c => apply(c, null), name); return; }
            decimal? v = ParseMoney(t);
            if (v.HasValue && v.Value >= 0m) Put(c => apply(c, v), name);
            else if (!loading) Status = "Montant invalide : écrivez un nombre positif, par exemple 12 500,00.";
        }

        public string Company { get => Get(c => c.Company); set => Put(c => c.Company = N(value) ?? "Sans nom"); }
        public string Trade { get => Get(c => c.Trade); set => Put(c => c.Trade = N(value)); }
        public string Contact { get => Get(c => c.Contact); set => Put(c => c.Contact = N(value)); }
        public string Phone { get => Get(c => c.Phone); set => Put(c => c.Phone = N(value)); }
        public string Email { get => Get(c => c.Email); set => Put(c => c.Email = N(value)); }
        public string Scope { get => Get(c => c.Scope); set => Put(c => c.Scope = N(value)); }
        public string Note { get => Get(c => c.Note); set => Put(c => c.Note = N(value)); }
        public string LotsText
        {
            get => rec == null ? string.Empty : string.Join(", ", rec.Lots);
            set => Put(c => c.Lots = (value ?? string.Empty).Split(new[] { ',', ';' }, StringSplitOptions.RemoveEmptyEntries)
                .Select(x => x.Trim()).Where(x => x.Length > 0).Distinct(StringComparer.OrdinalIgnoreCase).ToList());
        }
        private string lotToAdd;
        public string LotToAdd { get => lotToAdd; set => Set(ref lotToAdd, value); }

        public string ContractAmount { get => rec == null ? string.Empty : Money(rec.ContractAmount); set => PutMoney(value, (c, v) => c.ContractAmount = v); }
        public string AmendmentsAmount { get => rec == null ? string.Empty : Money(rec.AmendmentsAmount); set => PutMoney(value, (c, v) => c.AmendmentsAmount = v ?? 0m); }
        public string AdvanceAmount { get => rec == null ? string.Empty : Money(rec.AdvanceAmount); set => PutMoney(value, (c, v) => c.AdvanceAmount = v ?? 0m); }
        public string RetentionPercent
        {
            get => rec == null ? string.Empty : rec.RetentionPercent.ToString("0.##", Fr);
            set
            {
                decimal? v = ParseMoney(value);
                if (string.IsNullOrWhiteSpace(value)) Put(c => c.RetentionPercent = 0m);
                else if (v.HasValue && v.Value >= 0m && v.Value <= 100m) Put(c => c.RetentionPercent = v.Value);
                else if (!loading) Status = "Retenue invalide : un pourcentage entre 0 et 100.";
            }
        }
        public string PaymentDelayDays
        {
            get => rec?.PaymentDelayDays?.ToString(Fr) ?? string.Empty;
            set
            {
                string t = (value ?? string.Empty).Trim();
                if (t.Length == 0) Put(c => c.PaymentDelayDays = null);
                else if (int.TryParse(t, NumberStyles.Integer, Fr, out int d) && d >= 0 && d <= 365) Put(c => c.PaymentDelayDays = d);
                else if (!loading) Status = "Délai invalide : un nombre de jours entre 0 et 365.";
            }
        }
        public string SignedOn { get => Day(rec?.SignedOn); set => PutDate(value, (c, d) => c.SignedOn = d); }
        public string Start { get => Day(rec?.Start); set => PutDate(value, (c, d) => c.Start = d); }
        public string End { get => Day(rec?.End); set => PutDate(value, (c, d) => c.End = d); }
        public string InsuranceUntil { get => Day(rec?.InsuranceUntil); set => PutDate(value, (c, d) => c.InsuranceUntil = d); }
        public string ApprovedOn { get => Day(rec?.ApprovedOn); set => PutDate(value, (c, d) => c.ApprovedOn = d); }
        public string StatusChoice
        {
            get => rec == null ? StatusChoices[0] : StatusChoices[(int)rec.Status];
            set { int i = Array.IndexOf(StatusChoices, value); if (i >= 0) Put(c => c.Status = (SubcontractStatus)i); }
        }

        // ------------------------------------------------------------------ decomptes
        private string statementDate = DateTime.Today.ToString("dd/MM/yyyy", CultureInfo.GetCultureInfo("fr-FR"));
        public string StatementDate { get => statementDate; set => Set(ref statementDate, value); }
        private string statementCumulative = string.Empty;
        public string StatementCumulative { get => statementCumulative; set => Set(ref statementCumulative, value); }
        private string paidDate = DateTime.Today.ToString("dd/MM/yyyy", CultureInfo.GetCultureInfo("fr-FR"));
        public string PaidDate { get => paidDate; set => Set(ref paidDate, value); }
        private string paidAmount = string.Empty;
        public string PaidAmount { get => paidAmount; set => Set(ref paidAmount, value); }

        private SubcontractStatementRow selectedStatement;
        public SubcontractStatementRow SelectedStatement
        {
            get => selectedStatement;
            set
            {
                if (!Set(ref selectedStatement, value)) return;
                PaidAmount = value == null ? string.Empty : (value.Statement.PaidAmount ?? value.Statement.NetDue).ToString("N2", Fr);
                CommandManager.InvalidateRequerySuggested();
            }
        }

        // ------------------------------------------------------------------ chargement
        public void Refresh(string path, string title, string currencyCode, IEnumerable<string> lots)
        {
            try
            {
                projectTitle = title;
                currency = currencyCode;
                var lotList = (lots ?? Enumerable.Empty<string>()).Where(v => !string.IsNullOrWhiteSpace(v)).Distinct().ToList();
                if (!LotChoices.SequenceEqual(lotList))
                {
                    LotChoices.Clear();
                    foreach (string l in lotList) LotChoices.Add(l);
                }
                string p = string.IsNullOrEmpty(path) ? null : SubcontractStore.PathFor(path);
                if (!string.Equals(path, projectPath, StringComparison.OrdinalIgnoreCase))
                {
                    projectPath = path;
                    registerPath = p;
                    register = new SubcontractRegister();
                    Status = p == null ? "Enregistrez d'abord le projet : les sous-traitants sont gardés à côté du fichier projet." : string.Empty;
                    if (p != null)
                    {
                        SubcontractRegister r = SubcontractStore.Load(p, new List<BoqIssue>());
                        if (r != null) register = r;
                        else
                        {
                            registerPath = null;   // ne jamais ecraser un fichier illisible
                            Status = "Fichier des sous-traitants illisible : corrigez ou renommez « " + Path.GetFileName(p) + " ». Rien ne sera enregistré.";
                        }
                    }
                    FillRows(null);
                }
                else
                {
                    foreach (SubcontractRow row in Rows) row.Update();
                    Raise(nameof(ContextText));
                    Raise(nameof(Totals));
                }
                Summarize();
            }
            catch (Exception ex)
            {
                BoqLog.Error("Sous-traitants non chargés.", ex);
                Status = "Sous-traitants non chargés : " + ex.Message;
            }
        }

        private void FillRows(Subcontract keep)
        {
            Rows.Clear();
            foreach (Subcontract c in register.Contracts.OrderBy(c => c.Number)) Rows.Add(new SubcontractRow(c));
            SubcontractRow row = keep == null ? null : Rows.FirstOrDefault(x => x.Contract == keep);
            selected = null;
            Selected = row;
            if (row == null) { rec = null; LoadEditor(); }
        }

        private void FillStatements()
        {
            SubcontractStatement keep = selectedStatement?.Statement;
            Statements.Clear();
            if (rec != null) foreach (SubcontractStatement s in rec.Statements.OrderBy(s => s.Number)) Statements.Add(new SubcontractStatementRow(rec, s));
            SelectedStatement = Statements.FirstOrDefault(s => s.Statement == keep) ?? Statements.LastOrDefault();
        }

        private void LoadEditor()
        {
            loading = true;
            try
            {
                FillStatements();
                StatementCumulative = string.Empty;
                foreach (string n in new[] { nameof(HasContract), nameof(Title), nameof(ContextText), nameof(Totals), nameof(Company), nameof(Trade), nameof(Contact),
                                             nameof(Phone), nameof(Email), nameof(Scope), nameof(Note), nameof(LotsText), nameof(ContractAmount), nameof(AmendmentsAmount),
                                             nameof(AdvanceAmount), nameof(RetentionPercent), nameof(PaymentDelayDays), nameof(SignedOn), nameof(Start), nameof(End),
                                             nameof(InsuranceUntil), nameof(ApprovedOn), nameof(StatusChoice) })
                    Raise(n);
            }
            finally { loading = false; }
            CommandManager.InvalidateRequerySuggested();
        }

        // ------------------------------------------------------------------ commandes
        private void NewContract()
        {
            Subcontract c = SubcontractBook.Create(register, null);
            Save();
            FillRows(c);
            Summarize();
            Status = "Sous-traitant ST" + c.Number.ToString("00") + " créé : saisissez l'entreprise, le montant du contrat, l'assurance et l'agrément.";
        }

        private bool Run(Func<string> action, bool reselect = true)
        {
            Subcontract keep = rec;
            string err = action();
            if (err != null) { Status = err; return false; }
            Save();
            FillRows(reselect ? keep : null);
            Summarize();
            return true;
        }

        private void AddLot()
        {
            string code = (lotToAdd ?? string.Empty).Split(new[] { " · " }, StringSplitOptions.None)[0].Trim();
            if (code.Length == 0 || rec == null) return;
            if (rec.Lots.Any(l => string.Equals(l, code, StringComparison.OrdinalIgnoreCase))) { Status = "Le lot " + code + " est déjà confié à ce sous-traitant."; return; }
            Put(c => c.Lots.Add(code), nameof(LotsText));
            Raise(nameof(ContextText));
        }

        private void AddStatement()
        {
            DateTime? d = ParseDate(statementDate);
            if (!d.HasValue) { Status = "Date du décompte invalide : écrivez-la comme 06/12/2026."; return; }
            decimal? v = ParseMoney(statementCumulative);
            if (!v.HasValue) { Status = "Saisissez le montant HT CUMULÉ des travaux exécutés depuis le début (pas seulement ce mois)."; return; }
            Subcontract keep = rec;
            string err = SubcontractBook.AddStatement(rec, d.Value, v.Value, out SubcontractStatement s);
            if (err != null) { Status = err; return; }
            Save();
            FillRows(keep);
            Summarize();
            Status = "Décompte n° " + s.Number + " ajouté : net à payer " + s.NetDue.ToString("N2", Fr) + (string.IsNullOrWhiteSpace(currency) ? string.Empty : " " + currency) + ".";
        }

        private void MarkPaid()
        {
            DateTime? d = ParseDate(paidDate);
            if (!d.HasValue) { Status = "Date de paiement invalide : écrivez-la comme 06/12/2026."; return; }
            decimal? amount = string.IsNullOrWhiteSpace(paidAmount) ? null : ParseMoney(paidAmount);
            if (!string.IsNullOrWhiteSpace(paidAmount) && !amount.HasValue) { Status = "Montant payé invalide."; return; }
            SubcontractStatement s = selectedStatement.Statement;
            if (Run(() => SubcontractBook.MarkPaid(s, d.Value, amount))) Status = "Décompte n° " + s.Number + " pointé payé le " + d.Value.ToString("dd/MM/yyyy", Fr) + ".";
        }

        private void CancelPayment()
        {
            SubcontractStatement s = selectedStatement.Statement;
            if (Run(() => { s.PaidOn = null; s.PaidAmount = null; return null; })) Status = "Paiement du décompte n° " + s.Number + " annulé.";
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
                SubcontractStore.Save(registerPath, register);
            }
            catch (Exception ex)
            {
                BoqLog.Error("Sous-traitants non enregistrés.", ex);
                Status = "NON enregistré : " + ex.Message;
            }
        }

        private void Summarize()
        {
            SubcontractSummary s = SubcontractBook.Summarize(register.Contracts, DateTime.Today);
            string c = string.IsNullOrWhiteSpace(currency) ? string.Empty : " " + currency;
            ContractedText = s.Count == 0 ? "—" : s.Contracted.ToString("N0", Fr) + c + (s.WithoutAmount > 0 ? " (+" + s.WithoutAmount + " à saisir)" : string.Empty);
            ExecutedText = s.Executed.ToString("N0", Fr) + c;
            PaidText = s.Paid.ToString("N0", Fr) + c;
            UnpaidText = s.Unpaid.ToString("N0", Fr) + c;
            RetentionText = s.RetentionHeld.ToString("N0", Fr) + c;
            Alerts.Clear();
            foreach (SubcontractAlert a in s.Alerts.OrderByDescending(a => a.IsSerious)) Alerts.Add((a.IsSerious ? "⚠ " : "• ") + a.Text);
            AlertsText = s.Alerts.Count(a => a.IsSerious) + " grave(s) / " + s.Alerts.Count;
            Raise(nameof(HasAlerts));
        }

        private void DoExport()
        {
            export?.Invoke(new SubcontractExportRequest
            {
                ProjectFilePath = projectPath, ProjectTitle = projectTitle, Currency = currency, Today = DateTime.Today, Register = register
            });
        }
    }
}

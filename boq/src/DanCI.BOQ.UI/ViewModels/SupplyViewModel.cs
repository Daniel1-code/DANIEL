using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Globalization;
using System.Linq;
using System.Windows.Input;
using DanCI.BOQ.Core.Diagnostics;
using DanCI.BOQ.Core.Model;
using DanCI.BOQ.Core.Planning;
using DanCI.BOQ.UI.Mvvm;

namespace DanCI.BOQ.UI.ViewModels
{
    /// <summary>Article regroupe : reglages saisis (delai, pertes, fournisseur) et resume.</summary>
    public sealed class SupplyArticleRow : ObservableObject
    {
        private readonly SupplyViewModel owner;
        internal SupplyArticleRow(SupplyViewModel owner) { this.owner = owner; }

        public string Code { get; set; }
        public string Designation { get; set; }
        public string Unit { get; set; }
        private string quantity, orderQuantity, firstNeed, firstOrderBy, deliveries;
        public string Quantity { get => quantity; set => Set(ref quantity, value); }
        public string OrderQuantity { get => orderQuantity; set => Set(ref orderQuantity, value); }
        public string Deliveries { get => deliveries; set => Set(ref deliveries, value); }
        public string FirstNeed { get => firstNeed; set => Set(ref firstNeed, value); }
        public string FirstOrderBy { get => firstOrderBy; set => Set(ref firstOrderBy, value); }

        private string leadInput, wasteInput, supplierInput;
        public string LeadInput
        {
            get => leadInput;
            set { if (Set(ref leadInput, value)) owner.OnArticleEdited(this); }
        }
        public string WasteInput
        {
            get => wasteInput;
            set { if (Set(ref wasteInput, value)) owner.OnArticleEdited(this); }
        }
        public string SupplierInput
        {
            get => supplierInput;
            set { if (Set(ref supplierInput, value)) owner.OnArticleEdited(this); }
        }

        internal void Load(SupplyArticle a)
        {
            var fr = CultureInfo.GetCultureInfo("fr-FR");
            Quantity = a.Quantity.ToString("N2", fr);
            OrderQuantity = a.OrderQuantity.ToString("N2", fr);
            Deliveries = a.Deliveries.ToString(fr);
            FirstNeed = a.FirstNeed.ToString("dd/MM/yyyy", fr);
            FirstOrderBy = a.FirstOrderBy?.ToString("dd/MM/yyyy", fr) ?? "délai à saisir";
        }

        internal void SetInputsSilently(SupplyArticle a)
        {
            var fr = CultureInfo.GetCultureInfo("fr-FR");
            leadInput = a.LeadDays?.ToString(fr) ?? string.Empty;
            wasteInput = a.WastePercent?.ToString("0.##", fr) ?? string.Empty;
            supplierInput = a.Supplier ?? string.Empty;
            Raise(nameof(LeadInput));
            Raise(nameof(WasteInput));
            Raise(nameof(SupplierInput));
        }
    }

    /// <summary>Une commande (article × tache du planning).</summary>
    public sealed class SupplyLineRow
    {
        public SupplyLine Line { get; set; }
        public string OrderBy { get; set; }
        public string Status { get; set; }
        public string StatusColor { get; set; }
        public string Code { get; set; }
        public string Designation { get; set; }
        public string Level { get; set; }
        public string Task { get; set; }
        public string Quantity { get; set; }
        public string NeedDate { get; set; }
        public string WorkStart { get; set; }
        public string Supplier { get; set; }
        public string OrderedOn { get; set; }
        public string DeliveredOn { get; set; }
    }

    /// <summary>
    /// Onglet « Approvisionnements » (0.135.0) : quoi commander, combien et quand, a partir du planning et du devis.
    /// Les delais, pertes et fournisseurs sont saisis ; les commandes et livraisons sont pointees. Lecture seule sur le modele.
    /// </summary>
    public sealed class SupplyViewModel : ObservableObject
    {
        private static readonly CultureInfo Fr = CultureInfo.GetCultureInfo("fr-FR");
        private readonly Action<IReadOnlyCollection<ElementRef>> select;
        private readonly Action<SupplyExportRequest> export;
        private WorkPlan plan;
        private SupplyBook book = new SupplyBook();
        private string bookPath, projectPath, projectTitle;
        private SupplyPlan result;
        private bool loading, hideDelivered;
        private SupplyLineRow selectedLine;
        private string actionDate = DateTime.Today.ToString("dd/MM/yyyy", CultureInfo.GetCultureInfo("fr-FR"));

        public SupplyViewModel(Action<IReadOnlyCollection<ElementRef>> select, Action<SupplyExportRequest> export)
        {
            this.select = select;
            this.export = export;
            OrderedCommand = new RelayCommand(_ => Mark(true), _ => selectedLine != null && CanSave);
            DeliveredCommand = new RelayCommand(_ => Mark(false), _ => selectedLine != null && CanSave);
            ClearCommand = new RelayCommand(_ => ClearMarks(), _ => selectedLine != null && CanSave && (selectedLine.Line.OrderedOn.HasValue || selectedLine.Line.DeliveredOn.HasValue));
            SelectCommand = new RelayCommand(_ => SelectInRevit(), _ => selectedLine != null);
            ExportCommand = new RelayCommand(_ => DoExport(), _ => export != null && result != null && result.Lines.Count > 0 && !string.IsNullOrEmpty(projectPath));
        }

        public ObservableCollection<SupplyArticleRow> Articles { get; } = new ObservableCollection<SupplyArticleRow>();
        public ObservableCollection<SupplyLineRow> Lines { get; } = new ObservableCollection<SupplyLineRow>();
        public ICommand OrderedCommand { get; }
        public ICommand DeliveredCommand { get; }
        public ICommand ClearCommand { get; }
        public ICommand SelectCommand { get; }
        public ICommand ExportCommand { get; }

        private bool CanSave => !string.IsNullOrEmpty(bookPath);

        public SupplyLineRow SelectedLine { get => selectedLine; set => Set(ref selectedLine, value); }

        public string ActionDate { get => actionDate; set => Set(ref actionDate, value); }

        public bool HideDelivered
        {
            get => hideDelivered;
            set { if (Set(ref hideDelivered, value)) FillLines(); }
        }

        public string SafetyDays
        {
            get => book.SafetyDays.ToString(Fr);
            set
            {
                if (!int.TryParse((value ?? string.Empty).Trim(), NumberStyles.Integer, Fr, out int v)) return;
                v = Math.Max(0, Math.Min(365, v));
                if (v == book.SafetyDays) return;
                book.SafetyDays = v;
                Save();
                Compute();
            }
        }

        private string status = string.Empty, notes = string.Empty;
        public string Status { get => status; private set => Set(ref status, value); }
        public string Notes { get => notes; private set => Set(ref notes, value); }

        private string countText = "—", lateText = "—", soonText = "—", noLeadText = "—", orderedText = "—", deliveredText = "—";
        public string CountText { get => countText; private set => Set(ref countText, value); }
        public string LateText { get => lateText; private set => Set(ref lateText, value); }
        public string SoonText { get => soonText; private set => Set(ref soonText, value); }
        public string NoLeadText { get => noLeadText; private set => Set(ref noLeadText, value); }
        public string OrderedText { get => orderedText; private set => Set(ref orderedText, value); }
        public string DeliveredText { get => deliveredText; private set => Set(ref deliveredText, value); }

        /// <summary>Livraisons pointees ce jour-la (pour le journal de chantier, 0.136.0).</summary>
        public IReadOnlyList<string> DeliveredOn(DateTime day) =>
            (result?.Lines ?? new List<SupplyLine>()).Where(l => l.DeliveredOn.HasValue && l.DeliveredOn.Value.Date == day.Date)
                .Select(l => l.Code + " " + l.Designation + " — " + l.OrderQuantity.ToString("N2", Fr) + " " + l.Unit.Symbol() +
                             (string.IsNullOrEmpty(l.Level) ? string.Empty : " (" + l.Level + ")") + (string.IsNullOrEmpty(l.Supplier) ? string.Empty : " · " + l.Supplier))
                .ToList();

        /// <summary>Nouveau planning ou nouveau projet. Toutes les erreurs sont absorbees.</summary>
        public void Refresh(WorkPlan workPlan, string path, string title)
        {
            try
            {
                plan = workPlan;
                projectTitle = title;
                string p = string.IsNullOrEmpty(path) ? null : SupplyBookStore.PathFor(path);
                if (!string.Equals(p, bookPath, StringComparison.OrdinalIgnoreCase))
                {
                    projectPath = path;
                    bookPath = p;
                    book = new SupplyBook();
                    Status = p == null ? "Enregistrez le projet pour garder les délais, les pertes et le pointage des commandes." : string.Empty;
                    if (p != null)
                    {
                        var issues = new List<BoqIssue>();
                        SupplyBook b = SupplyBookStore.Load(p, issues);
                        if (b != null) book = b;
                        else
                        {
                            bookPath = null;   // ne jamais ecraser un fichier illisible
                            Status = "Fichier des approvisionnements illisible : corrigez ou renommez « " + System.IO.Path.GetFileName(p) + " ». Rien ne sera enregistré.";
                        }
                    }
                    Raise(nameof(SafetyDays));
                }
                Compute();
            }
            catch (Exception ex)
            {
                BoqLog.Error("Approvisionnements non calculés.", ex);
                Status = "Approvisionnements non calculés : " + ex.Message;
            }
        }

        private void Compute()
        {
            result = SupplyPlanner.Build(plan, book, DateTime.Today);
            loading = true;
            try
            {
                var existing = Articles.ToDictionary(a => a.Code, StringComparer.Ordinal);
                bool same = existing.Count == result.Articles.Count && result.Articles.All(a => existing.ContainsKey(a.Code));
                if (!same)
                {
                    Articles.Clear();
                    foreach (SupplyArticle a in result.Articles)
                    {
                        var row = new SupplyArticleRow(this) { Code = a.Code, Designation = a.Designation, Unit = a.Unit.Symbol() };
                        row.SetInputsSilently(a);
                        row.Load(a);
                        Articles.Add(row);
                    }
                }
                else
                {
                    foreach (SupplyArticle a in result.Articles) existing[a.Code].Load(a);
                }
            }
            finally { loading = false; }
            FillLines();
            CountText = result.Lines.Count.ToString(Fr);
            LateText = result.LateCount.ToString(Fr);
            SoonText = result.Count(SupplyStatus.OrderSoon).ToString(Fr);
            NoLeadText = result.Articles.Count(a => !a.LeadDays.HasValue).ToString(Fr);
            OrderedText = (result.Count(SupplyStatus.Ordered) + result.Count(SupplyStatus.DeliveryLate)).ToString(Fr);
            DeliveredText = result.Count(SupplyStatus.Delivered).ToString(Fr);
            Notes = string.Join(Environment.NewLine, result.Notes.Select(n => "• " + n));
            CommandManager.InvalidateRequerySuggested();
        }

        private void FillLines()
        {
            string key = selectedLine?.Line.Key;
            Lines.Clear();
            if (result == null) return;
            foreach (SupplyLine l in result.Lines.Where(x => !hideDelivered || x.Status != SupplyStatus.Delivered))
            {
                Lines.Add(new SupplyLineRow
                {
                    Line = l,
                    OrderBy = l.OrderBy?.ToString("dd/MM/yyyy", Fr) ?? "—",
                    Status = l.StatusText,
                    StatusColor = ColorOf(l.Status),
                    Code = l.Code,
                    Designation = l.Designation,
                    Level = l.Level ?? string.Empty,
                    Task = l.TaskName,
                    Quantity = l.OrderQuantity.ToString("N2", Fr) + " " + l.Unit.Symbol(),
                    NeedDate = l.NeedDate.ToString("dd/MM/yyyy", Fr),
                    WorkStart = l.WorkStart.ToString("dd/MM/yyyy", Fr),
                    Supplier = l.Supplier ?? string.Empty,
                    OrderedOn = l.OrderedOn?.ToString("dd/MM/yyyy", Fr) ?? string.Empty,
                    DeliveredOn = l.DeliveredOn?.ToString("dd/MM/yyyy", Fr) ?? string.Empty
                });
            }
            SelectedLine = key == null ? null : Lines.FirstOrDefault(r => r.Line.Key == key);
        }

        private static string ColorOf(SupplyStatus s)
        {
            switch (s)
            {
                case SupplyStatus.Late:
                case SupplyStatus.DeliveryLate: return "#FFFF4D6D";
                case SupplyStatus.OrderSoon: return "#FFFFC233";
                case SupplyStatus.NoLeadTime: return "#FFFF8A00";
                case SupplyStatus.Ordered: return "#FF5CC8FF";
                case SupplyStatus.Delivered: return "#FF21E6A1";
                default: return "#FF9AA7B8";
            }
        }

        internal void OnArticleEdited(SupplyArticleRow row)
        {
            if (loading || row == null) return;
            SupplyItem item = book.ItemOrNew(row.Code);
            string lead = (row.LeadInput ?? string.Empty).Trim();
            if (lead.Length == 0) item.LeadDays = null;
            else if (int.TryParse(lead, NumberStyles.Integer, Fr, out int d)) item.LeadDays = Math.Max(0, Math.Min(730, d));
            string waste = (row.WasteInput ?? string.Empty).Replace('%', ' ').Replace('.', ',').Trim();
            if (waste.Length == 0) item.WastePercent = null;
            else if (decimal.TryParse(waste, NumberStyles.Number, Fr, out decimal w)) item.WastePercent = Math.Max(0m, Math.Min(100m, w));
            item.Supplier = string.IsNullOrWhiteSpace(row.SupplierInput) ? null : row.SupplierInput.Trim();
            Save();
            Compute();
        }

        private DateTime? ParseActionDate()
        {
            if (DateTime.TryParseExact((actionDate ?? string.Empty).Trim(), new[] { "dd/MM/yyyy", "d/M/yyyy", "dd/MM/yy" }, Fr, DateTimeStyles.None, out DateTime d)) return d.Date;
            Status = "Date invalide : écrivez-la comme 06/12/2026.";
            return null;
        }

        private void Mark(bool ordered)
        {
            SupplyLineRow row = selectedLine;
            DateTime? d = ParseActionDate();
            if (row == null || !d.HasValue) return;
            SupplyOrder o = book.OrderOrNew(row.Line.Key);
            if (ordered) o.OrderedOn = d;
            else
            {
                o.DeliveredOn = d;
                if (!o.OrderedOn.HasValue) o.OrderedOn = d;
            }
            Save();
            Compute();
        }

        private void ClearMarks()
        {
            SupplyLineRow row = selectedLine;
            if (row == null) return;
            book.Orders.RemoveAll(o => o.Key == row.Line.Key);
            Save();
            Compute();
        }

        private void Save()
        {
            if (string.IsNullOrEmpty(bookPath))
            {
                if (string.IsNullOrEmpty(projectPath)) Status = "Non enregistré : enregistrez d'abord le projet.";
                return;
            }
            try
            {
                SupplyBookStore.Save(bookPath, book);
                Status = "Enregistré : " + System.IO.Path.GetFileName(bookPath);
            }
            catch (Exception ex)
            {
                BoqLog.Error("Approvisionnements non enregistrés.", ex);
                Status = "NON enregistré : " + ex.Message;
            }
        }

        private void SelectInRevit()
        {
            SupplyLine l = selectedLine?.Line;
            PlanTask t = plan?.Tasks.FirstOrDefault(x => x.Id == l?.TaskId);
            if (t == null) return;
            List<ElementRef> ids = t.SubTasks.Where(s => s.Code == l.Code).SelectMany(s => s.Elements).Distinct().ToList();
            select?.Invoke(ids.Count > 0 ? ids : t.Elements.Distinct().ToList());
        }

        private void DoExport()
        {
            if (result == null) return;
            export?.Invoke(new SupplyExportRequest { ProjectFilePath = projectPath, ProjectTitle = projectTitle, Today = DateTime.Today, Plan = result });
        }
    }
}

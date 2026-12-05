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
        private AnalysisOutcome outcome;
        private string projectPath;
        private ProjectInfo identity;
        private ContractBaseline baseline;
        private AmendmentLineRow selectedLine;

        public AmendmentsViewModel(Action<IReadOnlyCollection<ElementRef>> select)
        {
            this.select = select;
            FreezeCommand = new RelayCommand(_ => Freeze(), _ => outcome?.Boq != null && !string.IsNullOrEmpty(projectPath));
            SelectLineCommand = new RelayCommand(_ => SelectLine(), _ => selectedLine != null && selectedLine.InModel && outcome?.Boq != null);
        }

        public ICommand FreezeCommand { get; }
        public ICommand SelectLineCommand { get; }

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
                if (!string.IsNullOrEmpty(path))
                {
                    var issues = new List<BoqIssue>();
                    baseline = ContractBaselineStore.Load(ContractBaselineStore.PathFor(path), issues);
                    if (issues.Count > 0)
                    {
                        Clear("Le fichier du marché de référence est illisible (" + issues[0].Message + "). Il n'a pas été modifié ; vous pouvez figer à nouveau le marché.");
                        return;
                    }
                }
                Compute();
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
            AmendmentComparison c = AmendmentComparer.Compare(baseline, current, ContractElement.From(outcome.Boq), outcome.ScopeDescription);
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
                        : string.Empty,
                    Color = l.NeedsPrice ? Neon.Red : l.DeltaQuantity > 0m ? Neon.Yellow : Neon.Green,
                    InModel = l.CurrentQuantity.HasValue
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

        private void Clear(string note)
        {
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
                      "Le REMPLACER par l'analyse actuelle ? Les écarts seront alors recalculés depuis zéro.\n(L'ancien fichier est gardé en copie « .ancien.json ».)";
                if (System.Windows.MessageBox.Show(question, "DanCI — marché de référence", System.Windows.MessageBoxButton.YesNo,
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

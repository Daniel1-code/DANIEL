using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Globalization;
using System.Linq;
using System.Windows.Input;
using DanCI.BOQ.Core.Model;
using DanCI.BOQ.Core.Reinforcement;
using DanCI.BOQ.UI.Mvvm;

namespace DanCI.BOQ.UI.ViewModels
{
    /// <summary>Element porteur dans la liste de gauche.</summary>
    public sealed class BarHostRow
    {
        private static readonly CultureInfo Fr = CultureInfo.GetCultureInfo("fr-FR");
        public BarHostRow(BarHost h) { Host = h; }
        public BarHost Host { get; }
        public string Level => Host.Level;
        public string Category => Host.Category;
        public string Label => string.IsNullOrEmpty(Host.Label) ? "(élément " + Host.Key + ")" : Host.Label;
        public int Sets => Host.Bars.Count;
        public string Mass => Host.MassKg.ToString("#,##0.0", Fr);
        public string Ratio => Host.RatioKgM3.HasValue ? Host.RatioKgM3.Value.ToString("0", Fr) : "—";
        public bool IsProblem => Host.Bars.Any(b => b.Problems.Count > 0);
        public string StateColor => IsProblem ? "#FFFFC233" : "#FF21E6A1";
        public string State => IsProblem ? Host.Bars.Count(b => b.Problems.Count > 0) + " à vérifier" : "OK";
        public string Search => (Level + " " + Category + " " + Label + " " + string.Join(" ", Host.Bars.Select(b => b.Mark + " HA" + b.DiameterMm))).ToLowerInvariant();
        public IReadOnlyCollection<ElementRef> Refs
        {
            get
            {
                var refs = new List<ElementRef>();
                if (Host.ElementId > 0)
                {
                    BarItem any = Host.Bars.FirstOrDefault(b => b.Source != null);
                    refs.Add(new ElementRef(Host.ElementId, any != null ? ElementRef.Of(any.Source).LinkInstanceId : null));
                }
                refs.AddRange(Host.Bars.Where(b => b.Source != null).Select(b => ElementRef.Of(b.Source)));
                return refs;
            }
        }
    }

    /// <summary>Jeu de barres de l'element choisi.</summary>
    public sealed class BarItemRow
    {
        private static readonly CultureInfo Fr = CultureInfo.GetCultureInfo("fr-FR");
        public BarItemRow(BarItem b) { Item = b; }
        public BarItem Item { get; }
        public string Mark => Item.IsFabric ? "Treillis" : (string.IsNullOrEmpty(Item.Mark) ? "—" : Item.Mark);
        public string Diameter => Item.IsFabric ? Item.FabricType : (Item.DiameterMm > 0 ? "HA" + Item.DiameterMm : "?");
        public string Shape => string.IsNullOrEmpty(Item.Shape) ? "—" : Item.Shape;
        public string Count => Item.IsFabric ? "1" : Item.Count.ToString(Fr);
        public string Length => Item.IsFabric || Item.BarLengthM <= 0 ? "—" : (Item.VariableLength ? "~" : string.Empty) + Item.BarLengthM.ToString("0.00", Fr) + " m";
        public string Mass => Item.MassKg.ToString("#,##0.0", Fr) + " kg";
        public string Dimensions => string.IsNullOrEmpty(Item.Dimensions) ? string.Empty : Item.Dimensions + " mm";
        public string Problems => string.Join(" · ", Item.Problems);
        /// <summary>Croquis de faconnage lu dans Revit (0.229.0).</summary>
        public BarShape Sketch => Item.IsFabric ? null : Item.Sketch;
        public bool HasSketchSlot => !Item.IsFabric;
        public bool HasProblems => Item.Problems.Count > 0;
        public ElementRef Ref => ElementRef.Of(Item.Source);
    }

    /// <summary>Ligne du recapitulatif par diametre (barre proportionnelle).</summary>
    public sealed class DiameterRow
    {
        private static readonly CultureInfo Fr = CultureInfo.GetCultureInfo("fr-FR");
        public DiameterRow(DiameterTotal t, double max) { Total = t; Share = max > 0 ? Math.Max(0.02, t.MassKg / max) : 0; }
        public DiameterTotal Total { get; }
        public string Name => "HA" + Total.DiameterMm;
        public string Mass => Total.MassKg.ToString("#,##0", Fr) + " kg";
        public string Detail => Total.Bars.ToString("#,##0", Fr) + " barres · " + Total.TotalLengthM.ToString("#,##0", Fr) + " m";
        public string Order => Total.StockBars.ToString("#,##0", Fr) + " barres de " + Total.StockLengthM.ToString("0.#", Fr) + " m · chutes " + Total.OffcutPercent.ToString("0", Fr) + " %"
                               + (Total.LongBars > 0 ? " · " + Total.LongBars + " > " + Total.StockLengthM.ToString("0.#", Fr) + " m" : string.Empty);
        public double Share { get; }
        public double BarWidth => 200 * Share;
    }

    /// <summary>
    /// Page « Ferraillage » (0.228.0) : nomenclature d'aciers faconnes des armatures MODELISEES dans Revit.
    /// A gauche les elements porteurs (masse, ratio reel), a droite les barres de l'element choisi et le recapitulatif
    /// par diametre avec la commande en barres de 12 m. Lecture seule ; double-clic = element et barres dans Revit.
    /// </summary>
    public sealed class BarScheduleViewModel : ObservableObject
    {
        public const string AllLevels = "Tous les niveaux";
        private static readonly CultureInfo Fr = CultureInfo.GetCultureInfo("fr-FR");
        private readonly Action export;
        private readonly Action<IReadOnlyCollection<ElementRef>> select;
        private List<BarHostRow> all = new List<BarHostRow>();
        private BarScheduleResult result = new BarScheduleResult();
        private string level = AllLevels;
        private string search = string.Empty;
        private bool problemsOnly;
        private BarHostRow selected;

        public BarScheduleViewModel(Action export, Action<IReadOnlyCollection<ElementRef>> select)
        {
            this.export = export;
            this.select = select;
            ExportCommand = new RelayCommand(_ => this.export?.Invoke(), _ => HasBars);
            SelectInRevitCommand = new RelayCommand(p =>
            {
                if (p is BarItemRow b) { this.select?.Invoke(new[] { b.Ref }); return; }
                var h = (p as BarHostRow) ?? Selected;
                if (h != null) this.select?.Invoke(h.Refs);
            });
            SelectProblemsCommand = new RelayCommand(_ =>
                this.select?.Invoke(result.Items.Concat(result.Fabric).Where(b => b.Problems.Count > 0 && b.Source != null).Select(b => ElementRef.Of(b.Source)).ToList()),
                _ => result.ProblemCount > 0);
        }

        public ObservableCollection<BarHostRow> Hosts { get; } = new ObservableCollection<BarHostRow>();
        public ObservableCollection<BarItemRow> Bars { get; } = new ObservableCollection<BarItemRow>();
        public ObservableCollection<DiameterRow> Diameters { get; } = new ObservableCollection<DiameterRow>();
        public ObservableCollection<string> Levels { get; } = new ObservableCollection<string> { AllLevels };

        public ICommand ExportCommand { get; }
        public ICommand SelectInRevitCommand { get; }
        public ICommand SelectProblemsCommand { get; }

        public bool HasBars => !result.IsEmpty;
        public bool IsEmpty => result.IsEmpty;
        public string EmptyText => result.EstimatedHosts > 0
            ? "Aucune armature modélisée : l'acier du métré (" + result.EstimatedMassKg.ToString("#,##0", Fr) + " kg sur " + result.EstimatedHosts +
              " élément(s)) est ESTIMÉ par ratio. Modélisez les barres dans Revit (Structure → Armature), puis relancez l'analyse."
            : "Aucune armature dans l'analyse. Modélisez les barres dans Revit (Structure → Armature), puis relancez l'analyse.";
        public string TotalMass => result.TotalMassKg.ToString("#,##0", Fr) + " kg";
        public string BarCount => result.BarCount.ToString("#,##0", Fr);
        public string DiameterText => result.ByDiameter.Count == 0 ? "—" : string.Join(" · ", result.ByDiameter.Select(d => d.DiameterMm.ToString(Fr)));
        public string OrderText => result.ByDiameter.Sum(d => d.StockBars).ToString("#,##0", Fr) + " × " + result.StockLengthM.ToString("0.#", Fr) + " m";
        public string ModelledText => (result.ModelledShare * 100).ToString("0", Fr) + " %";
        public string ModelledHint => result.EstimatedHosts == 0
            ? "Tout l'acier du métré vient de barres modélisées."
            : result.EstimatedHosts + " élément(s) encore estimé(s) par ratio (" + result.EstimatedMassKg.ToString("#,##0", Fr) + " kg) : ils ne sont pas dans la nomenclature.";
        public int ProblemCount => result.ProblemCount;
        public string ProblemText => ProblemCount == 0 ? "Rien à vérifier" : ProblemCount + " jeu(x) à vérifier";
        public string ShownText => Hosts.Count == all.Count ? all.Count + " élément(s)" : Hosts.Count + " sur " + all.Count + " élément(s)";

        public string Level { get => level; set { if (Set(ref level, value ?? AllLevels)) Filter(); } }
        public string SearchText { get => search; set { if (Set(ref search, value ?? string.Empty)) Filter(); } }
        public bool ProblemsOnly { get => problemsOnly; set { if (Set(ref problemsOnly, value)) Filter(); } }

        public BarHostRow Selected
        {
            get => selected;
            set
            {
                if (!Set(ref selected, value)) return;
                Bars.Clear();
                if (value != null) foreach (BarItem b in value.Host.Bars) Bars.Add(new BarItemRow(b));
                Raise(nameof(SelectedTitle));
                Raise(nameof(SelectedHint));
            }
        }

        public string SelectedTitle => selected == null ? "Choisissez un élément" : selected.Label;
        public string SelectedHint
        {
            get
            {
                if (selected == null) return "Ses barres (repère, forme, Ø, nombre, longueur, cotes) s'affichent ici. Double-clic : dans Revit.";
                BarHost h = selected.Host;
                string s = string.Join(" · ", new[] { h.Level, h.Category }.Where(x => !string.IsNullOrEmpty(x)));
                s += (s.Length > 0 ? " — " : string.Empty) + h.MassKg.ToString("#,##0.0", Fr) + " kg";
                if (h.ConcreteM3.HasValue) s += " pour " + h.ConcreteM3.Value.ToString("0.000", Fr) + " m³ de béton";
                if (h.RatioKgM3.HasValue) s += ", soit " + h.RatioKgM3.Value.ToString("0", Fr) + " kg/m³ (réel)";
                return s + ".";
            }
        }

        public void Load(IReadOnlyList<ElementQuantity> quantities, IReadOnlyList<string> levelOrder)
        {
            result = BarSchedule.Build(quantities, levelOrder?.ToList());
            all = result.Hosts.Select(h => new BarHostRow(h)).ToList();
            Levels.Clear();
            Levels.Add(AllLevels);
            foreach (string l in result.Hosts.Select(h => h.Level).Where(l => !string.IsNullOrEmpty(l)).Distinct()) Levels.Add(l);
            if (!Levels.Contains(level)) level = AllLevels;
            Diameters.Clear();
            double max = result.ByDiameter.Count == 0 ? 0 : result.ByDiameter.Max(d => d.MassKg);
            foreach (DiameterTotal d in result.ByDiameter) Diameters.Add(new DiameterRow(d, max));
            Selected = null;
            Filter();
            foreach (string n in new[] { nameof(Level), nameof(HasBars), nameof(IsEmpty), nameof(EmptyText), nameof(TotalMass), nameof(BarCount), nameof(DiameterText),
                         nameof(OrderText), nameof(ModelledText), nameof(ModelledHint), nameof(ProblemCount), nameof(ProblemText) }) Raise(n);
        }

        private void Filter()
        {
            string q = search.Trim().ToLowerInvariant();
            Hosts.Clear();
            foreach (BarHostRow r in all)
            {
                if (level != AllLevels && !string.Equals(r.Level, level, StringComparison.OrdinalIgnoreCase)) continue;
                if (problemsOnly && !r.IsProblem) continue;
                if (q.Length > 0 && !r.Search.Contains(q)) continue;
                Hosts.Add(r);
            }
            Raise(nameof(ShownText));
        }
    }
}

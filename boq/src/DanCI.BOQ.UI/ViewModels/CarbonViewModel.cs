using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Globalization;
using System.Linq;
using System.Windows.Input;
using DanCI.BOQ.Core.Carbon;
using DanCI.BOQ.Core.Model;
using DanCI.BOQ.UI.Mvvm;

namespace DanCI.BOQ.UI.ViewModels
{
    /// <summary>Barre d'une repartition (lot, niveau, ouvrage).</summary>
    public sealed class CarbonBarRow
    {
        private static readonly CultureInfo Fr = CultureInfo.GetCultureInfo("fr-FR");
        public CarbonBarRow(CarbonGroup g, decimal max)
        {
            Name = g.Label;
            Value = (g.Kg / 1000m).ToString("#,##0.0", Fr) + " t";
            Share = (g.Share * 100m).ToString("0", Fr) + " %";
            BarWidth = max > 0m ? (double)(g.Kg / max) * 260.0 : 0.0;
        }
        public string Name { get; }
        public string Value { get; }
        public string Share { get; }
        public double BarWidth { get; }
    }

    /// <summary>Ligne du BOQ dans le detail du bilan.</summary>
    public sealed class CarbonLineRow
    {
        private static readonly CultureInfo Fr = CultureInfo.GetCultureInfo("fr-FR");
        public CarbonLineRow(CarbonLine l) { Source = l; }
        public CarbonLine Source { get; }
        public string Lot => Source.LotCode;
        public string Code => Source.Line.Code;
        public string Designation => Source.Line.Designation;
        public string Quantity => Source.Quantity.ToString("#,##0.##", Fr) + " " + Source.Line.Unit.Symbol();
        public string Factor => Source.Factor == null || Source.Factor.OutOfScope || !Source.Factor.KgPerUnit.HasValue
            ? "—" : Source.Factor.KgPerUnit.Value.ToString("#,##0.###", Fr) + " /" + Source.Line.Unit.Symbol();
        public string FactorName => Source.Factor?.Designation ?? "aucun facteur pour cet ouvrage";
        public string Kg => Source.Kg.HasValue ? Source.Kg.Value.ToString("#,##0", Fr) : "—";
        public decimal KgValue => Source.Kg ?? 0m;
        public string State => Source.StateText;
        public string StateColor => Source.State == CarbonState.NoFactor ? "#FFFF4D6D"
            : Source.State == CarbonState.OutOfScope ? "#FF94A3B8" : Source.Factor.Verified ? "#FF21E6A1" : "#FFFFC233";
        public IReadOnlyCollection<ElementRef> Refs => Source.Line.ElementRefs;
        public string Search => (Lot + " " + Code + " " + Designation + " " + FactorName + " " + State).ToLowerInvariant();
    }

    /// <summary>
    /// Onglet « Bilan carbone » (0.231.0) : carbone des materiaux (A1-A3), quantite du BOQ × facteur de l'ouvrage.
    /// Calcule par l'hote (facteurs lus dans le modele Excel de l'utilisateur ou facteurs de depart ICE).
    /// </summary>
    public sealed class CarbonViewModel : ObservableObject
    {
        private static readonly CultureInfo Fr = CultureInfo.GetCultureInfo("fr-FR");
        private CarbonResult result = new CarbonResult();
        private List<CarbonLineRow> all = new List<CarbonLineRow>();
        private string origin = string.Empty;
        private string problems = string.Empty;
        private string search = string.Empty;
        private bool missingOnly;

        public CarbonViewModel(Action export, Action openFactors, Action reload, Action colorize, Action<IReadOnlyCollection<ElementRef>> select)
        {
            ExportCommand = new RelayCommand(_ => export?.Invoke(), _ => HasData);
            OpenFactorsCommand = new RelayCommand(_ => openFactors?.Invoke());
            ReloadCommand = new RelayCommand(_ => reload?.Invoke(), _ => HasData);
            ColorizeCommand = new RelayCommand(_ => colorize?.Invoke(), _ => result.PerElement.Count > 0);
            SelectMissingCommand = new RelayCommand(_ => select?.Invoke(result.NoFactorElements.ToList()), _ => result.NoFactorElements.Count > 0);
            SelectInRevitCommand = new RelayCommand(p =>
            {
                if (p is CarbonLineRow r && r.Refs.Count > 0) select?.Invoke(r.Refs);
            });
        }

        public ICommand ExportCommand { get; }
        public ICommand OpenFactorsCommand { get; }
        public ICommand ReloadCommand { get; }
        public ICommand ColorizeCommand { get; }
        public ICommand SelectMissingCommand { get; }
        public ICommand SelectInRevitCommand { get; }

        public ObservableCollection<CarbonBarRow> ByLot { get; } = new ObservableCollection<CarbonBarRow>();
        public ObservableCollection<CarbonBarRow> ByLevel { get; } = new ObservableCollection<CarbonBarRow>();
        public ObservableCollection<CarbonBarRow> ByFactor { get; } = new ObservableCollection<CarbonBarRow>();
        public ObservableCollection<CarbonLineRow> Lines { get; } = new ObservableCollection<CarbonLineRow>();

        public CarbonResult Result => result;
        public bool HasData => result.HasData;
        public bool IsEmpty => !result.HasData;
        public string EmptyText => "Lancez une analyse : le bilan carbone se calcule à partir des quantités du BOQ.";
        public string TotalText => (result.TotalKg / 1000m).ToString("#,##0.0", Fr) + " t CO2e";
        public string PerM2Text => result.KgPerM2.HasValue ? result.KgPerM2.Value.ToString("#,##0", Fr) + " kg/m²" : "—";
        public string PerM2Hint => result.KgPerM2.HasValue
            ? "Total ÷ " + result.FloorAreaM2.Value.ToString("#,##0.0", Fr) + " m² de pièces placées dans le modèle."
            : "Aucune pièce placée dans le modèle : ratio par m² non calculé.";
        public string UnverifiedText => result.TotalKg > 0m ? (result.UnverifiedKg / result.TotalKg * 100m).ToString("0", Fr) + " %" : "—";
        public string MissingText => result.NoFactorLines == 0 ? "Aucune" : result.NoFactorLines + " ligne(s)";
        public string OutOfScopeText => result.OutOfScopeLines + " ligne(s)";
        public string TopText => result.ByFactor.Count == 0 ? "—" : result.ByFactor[0].Label + " : " + (result.ByFactor[0].Share * 100m).ToString("0", Fr) + " % du total";
        public string Origin => origin;
        public string Problems => problems;
        public bool HasProblems => problems.Length > 0;
        public string ShownText => Lines.Count == all.Count ? all.Count + " ligne(s)" : Lines.Count + " sur " + all.Count + " ligne(s)";

        public string SearchText { get => search; set { if (Set(ref search, value ?? string.Empty)) Filter(); } }
        public bool MissingOnly { get => missingOnly; set { if (Set(ref missingOnly, value)) Filter(); } }

        public void Load(CarbonResult r, string factorsOrigin, IEnumerable<string> issues)
        {
            result = r ?? new CarbonResult();
            origin = factorsOrigin ?? string.Empty;
            problems = string.Join(Environment.NewLine, issues ?? Enumerable.Empty<string>());
            all = result.Lines.Select(l => new CarbonLineRow(l)).OrderByDescending(l => l.KgValue).ThenBy(l => l.Code, StringComparer.Ordinal).ToList();
            Fill(ByLot, result.ByLot);
            Fill(ByLevel, result.ByLevel);
            Fill(ByFactor, result.ByFactor);
            Filter();
            foreach (string n in new[] { nameof(Result), nameof(HasData), nameof(IsEmpty), nameof(TotalText), nameof(PerM2Text), nameof(PerM2Hint), nameof(UnverifiedText),
                         nameof(MissingText), nameof(OutOfScopeText), nameof(TopText), nameof(Origin), nameof(Problems), nameof(HasProblems) }) Raise(n);
        }

        private static void Fill(ObservableCollection<CarbonBarRow> target, List<CarbonGroup> groups)
        {
            target.Clear();
            decimal max = groups.Count == 0 ? 0m : groups.Max(g => g.Kg);
            foreach (CarbonGroup g in groups) target.Add(new CarbonBarRow(g, max));
        }

        private void Filter()
        {
            string q = search.Trim().ToLowerInvariant();
            Lines.Clear();
            foreach (CarbonLineRow r in all)
            {
                if (missingOnly && r.Source.State != CarbonState.NoFactor) continue;
                if (q.Length > 0 && !r.Search.Contains(q)) continue;
                Lines.Add(r);
            }
            Raise(nameof(ShownText));
        }
    }
}

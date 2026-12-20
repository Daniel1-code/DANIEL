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
        public CarbonBarRow(CarbonGroup g, decimal max) : this(g, max, null) { }

        /// <summary>0.243.0 : <paramref name="value"/> ecrit la valeur (energie grise : MWh) ; null = tonnes.</summary>
        public CarbonBarRow(CarbonGroup g, decimal max, Func<decimal, string> value)
        {
            Name = g.Label;
            Value = value != null ? value(g.Kg) : (g.Kg / 1000m).ToString("#,##0.0", Fr) + " t";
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
        private readonly string unit;
        public CarbonLineRow(CarbonLine l) : this(l, "kg CO2e") { }
        /// <summary>0.243.0 : <paramref name="unit"/> = « kg CO2e » ou « MJ ».</summary>
        public CarbonLineRow(CarbonLine l, string unit) { Source = l; this.unit = unit; }
        public CarbonLine Source { get; }
        public string Lot => Source.LotCode;
        public string Code => Source.Line.Code;
        public string Designation => Source.Line.Designation;
        public string Quantity => Source.Quantity.ToString("#,##0.##", Fr) + " " + Source.Line.Unit.Symbol();
        public string Factor => Source.Factor == null || Source.Factor.OutOfScope || !Source.Factor.KgPerUnit.HasValue
            ? "—" : Source.Factor.KgPerUnit.Value.ToString("#,##0.###", Fr) + " /" + Source.Line.Unit.Symbol();
        public string FactorName => Source.Factor?.Designation ?? "aucun facteur pour cet ouvrage";
        public string Unit => unit;
        public string Kg => Source.Kg.HasValue ? Source.Kg.Value.ToString("#,##0", Fr) + " " + unit : "—";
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
        private CarbonResult carbonResult = new CarbonResult();
        private CarbonResult energyResult = new CarbonResult();
        private string carbonOrigin = string.Empty, energyOrigin = string.Empty, carbonProblems = string.Empty;
        private bool showEnergy;
        private List<CarbonLineRow> all = new List<CarbonLineRow>();
        private string origin = string.Empty;
        private string problems = string.Empty;
        private string search = string.Empty;
        private bool missingOnly;

        public CarbonViewModel(Action export, Action openFactors, Action reload, Action colorize, Action<IReadOnlyCollection<ElementRef>> select)
            : this(export, openFactors, reload, colorize, select, null, null) { }

        /// <summary>0.243.0 : <paramref name="exportEnergy"/> et <paramref name="colorizeEnergy"/> servent quand « Énergie grise » est choisi.</summary>
        public CarbonViewModel(Action export, Action openFactors, Action reload, Action colorize, Action<IReadOnlyCollection<ElementRef>> select,
            Action exportEnergy, Action colorizeEnergy)
        {
            ExportCommand = new RelayCommand(_ => (showEnergy ? exportEnergy : export)?.Invoke(), _ => HasData);
            OpenFactorsCommand = new RelayCommand(_ => openFactors?.Invoke());
            ReloadCommand = new RelayCommand(_ => reload?.Invoke(), _ => HasData);
            ColorizeCommand = new RelayCommand(_ => (showEnergy ? colorizeEnergy : colorize)?.Invoke(), _ => result.PerElement.Count > 0 || result.NoFactorElements.Count > 0 && showEnergy);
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
        public CarbonResult CarbonResult => carbonResult;
        public CarbonResult EnergyResult => energyResult;
        /// <summary>Origine des facteurs carbone (pour le rapport du bilan carbone).</summary>
        public string CarbonOrigin => carbonOrigin;
        public string EnergyOrigin => energyOrigin;

        /// <summary>0.243.0 : la page montre le carbone (faux) ou l'energie grise (vrai). Affichage seulement.</summary>
        public bool ShowEnergy
        {
            get => showEnergy;
            set { if (Set(ref showEnergy, value)) { Raise(nameof(ShowCarbon)); Show(); } }
        }

        public bool ShowCarbon
        {
            get => !showEnergy;
            set { if (value) ShowEnergy = false; else Raise(nameof(ShowCarbon)); }
        }

        public bool ShowEnergyChip
        {
            get => showEnergy;
            set { if (value) ShowEnergy = true; else Raise(nameof(ShowEnergyChip)); }
        }

        private string Unit => showEnergy ? "MJ" : "kg CO2e";
        public string TitleText => showEnergy ? "Énergie grise" : "Bilan carbone";
        public string SubtitleText => showEnergy
            ? "L'énergie pour fabriquer les matériaux (A1-A3) : quantité de chaque ligne du BOQ × MJ par unité de son ouvrage. DanCI ne donne aucune valeur de départ : remplissez la colonne « MJ / unité » du modèle des facteurs (FDES ou base ICE). Une ligne sans valeur n'est jamais comptée à zéro."
            : "Le carbone des matériaux, de l'extraction à la sortie d'usine (A1-A3) : quantité de chaque ligne du BOQ × facteur de son ouvrage. Les facteurs de départ sont des valeurs génériques ICE à vérifier ; remplacez-les par vos FDES dans le modèle Excel. Une ligne sans facteur n'est jamais comptée à zéro en silence.";
        public string ExportText => showEnergy ? "Énergie grise Excel" : "Bilan carbone Excel";
        public bool HasData => result.HasData;
        public bool IsEmpty => !result.HasData;
        public string EmptyText => "Lancez une analyse : le bilan carbone se calcule à partir des quantités du BOQ.";
        public string TotalText => showEnergy ? EnergyBalance.MWh(result.TotalKg).ToString("#,##0.0", Fr) + " MWh" : (result.TotalKg / 1000m).ToString("#,##0.0", Fr) + " t CO2e";
        public string PerM2Text => showEnergy
            ? (EnergyBalance.KWhPerM2(result).HasValue ? EnergyBalance.KWhPerM2(result).Value.ToString("#,##0", Fr) + " kWh/m²" : "—")
            : result.KgPerM2.HasValue ? result.KgPerM2.Value.ToString("#,##0", Fr) + " kg/m²" : "—";
        public string PerM2Hint => !result.KgPerM2.HasValue ? "Aucune pièce placée dans le modèle : ratio par m² non calculé."
            : showEnergy ? "Total en kWh (1 kWh = 3,6 MJ) ÷ " + result.FloorAreaM2.Value.ToString("#,##0.0", Fr) + " m² de pièces placées dans le modèle."
            : result.KgPerM2.HasValue
            ? "Total ÷ " + result.FloorAreaM2.Value.ToString("#,##0.0", Fr) + " m² de pièces placées dans le modèle."
            : "Aucune pièce placée dans le modèle : ratio par m² non calculé.";
        public string UnverifiedText => result.TotalKg > 0m ? (result.UnverifiedKg / result.TotalKg * 100m).ToString("0", Fr) + " %" : "—";
        public string MissingText => result.NoFactorLines == 0 ? "Aucune" : result.NoFactorLines + " ligne(s)";
        public string MissingLabel => showEnergy ? "Sans valeur" : "Sans facteur";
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
            carbonResult = r ?? new CarbonResult();
            carbonOrigin = factorsOrigin ?? string.Empty;
            carbonProblems = string.Join(Environment.NewLine, issues ?? Enumerable.Empty<string>());
            Show();
        }

        /// <summary>0.243.0 : energie grise (meme lignes, valeurs en MJ).</summary>
        public void LoadEnergy(CarbonResult energy, string valuesOrigin)
        {
            energyResult = energy ?? new CarbonResult();
            energyOrigin = valuesOrigin ?? string.Empty;
            if (showEnergy) Show();
        }

        private void Show()
        {
            result = showEnergy ? energyResult : carbonResult;
            origin = showEnergy ? energyOrigin : carbonOrigin;
            problems = carbonProblems;
            string unit = Unit;
            all = result.Lines.Select(l => new CarbonLineRow(l, unit)).OrderByDescending(l => l.KgValue).ThenBy(l => l.Code, StringComparer.Ordinal).ToList();
            Func<decimal, string> value = showEnergy ? (Func<decimal, string>)(mj => EnergyBalance.MWh(mj).ToString("#,##0.0", Fr) + " MWh") : null;
            Fill(ByLot, result.ByLot, value);
            Fill(ByLevel, result.ByLevel, value);
            Fill(ByFactor, result.ByFactor, value);
            Filter();
            foreach (string n in new[] { nameof(Result), nameof(HasData), nameof(IsEmpty), nameof(TotalText), nameof(PerM2Text), nameof(PerM2Hint), nameof(UnverifiedText),
                         nameof(MissingText), nameof(OutOfScopeText), nameof(TopText), nameof(Origin), nameof(Problems), nameof(HasProblems),
                         nameof(TitleText), nameof(SubtitleText), nameof(ExportText), nameof(MissingLabel), nameof(ShowEnergyChip), nameof(ShowCarbon) }) Raise(n);
            System.Windows.Input.CommandManager.InvalidateRequerySuggested();
        }

        private static void Fill(ObservableCollection<CarbonBarRow> target, List<CarbonGroup> groups, Func<decimal, string> value)
        {
            target.Clear();
            decimal max = groups.Count == 0 ? 0m : groups.Max(g => g.Kg);
            foreach (CarbonGroup g in groups) target.Add(new CarbonBarRow(g, max, value));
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

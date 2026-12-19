using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Globalization;
using System.Linq;
using System.Windows.Input;
using DanCI.BOQ.Core.Model;
using DanCI.BOQ.Core.Thermal;
using DanCI.BOQ.UI.Mvvm;

namespace DanCI.BOQ.UI.ViewModels
{
    /// <summary>Barre d'une repartition des deperditions (type de paroi, niveau).</summary>
    public sealed class HeatLossBarRow
    {
        private static readonly CultureInfo Fr = CultureInfo.GetCultureInfo("fr-FR");
        public HeatLossBarRow(HeatLossGroup g, decimal max)
        {
            Name = g.Label;
            Value = g.WPerK.ToString("#,##0", Fr) + " W/K";
            Share = (g.Share * 100m).ToString("0", Fr) + " %";
            Detail = (g.AreaM2 > 0m ? g.AreaM2.ToString("#,##0.0", Fr) + " m²" : string.Empty) + (g.MeanU.HasValue ? " · U moyen " + g.MeanU.Value.ToString("0.00", Fr) : string.Empty) +
                     (g.NoU > 0 ? " · " + g.NoU + " sans valeur" : string.Empty);
            BarWidth = max > 0m ? (double)(g.WPerK / max) * 260.0 : 0.0;
        }
        public string Name { get; }
        public string Value { get; }
        public string Share { get; }
        public string Detail { get; }
        public double BarWidth { get; }
    }

    /// <summary>Un type de paroi (une ligne du tableau).</summary>
    public sealed class HeatLossTypeRow
    {
        private static readonly CultureInfo Fr = CultureInfo.GetCultureInfo("fr-FR");
        public HeatLossTypeRow(IGrouping<string, HeatLossLine> g)
        {
            HeatLossLine f = g.First();
            Kind = HeatLoss.KindLabel(f.Item.Kind);
            TypeName = f.Item.TypeName;
            Count = g.Select(l => l.Item.ElementId).Distinct().Count();
            decimal area = g.Sum(l => l.AreaM2);
            Area = area.ToString("#,##0.0", Fr) + " m²";
            U = f.U.HasValue ? f.U.Value.ToString("0.000", Fr) : "—";
            decimal w = g.Sum(l => l.WPerK ?? 0m);
            WValue = w;
            W = f.U.HasValue ? w.ToString("#,##0.0", Fr) + " W/K" : "—";
            State = f.StateText;
            StateColor = !f.U.HasValue ? "#FFFF4D6D" : f.Verified ? "#FF21E6A1" : "#FFFFC233";
            Refs = g.Select(l => new ElementRef(l.Item.ElementId)).Distinct().ToList();
            Search = (Kind + " " + TypeName + " " + State).ToLowerInvariant();
            Missing = !f.U.HasValue;
        }
        public string Kind { get; }
        public string TypeName { get; }
        public int Count { get; }
        public string Area { get; }
        public string U { get; }
        public string W { get; }
        public decimal WValue { get; }
        public string State { get; }
        public string StateColor { get; }
        public bool Missing { get; }
        public IReadOnlyCollection<ElementRef> Refs { get; }
        public string Search { get; }
    }

    /// <summary>
    /// Onglet « Déperditions » (0.244.0) : deperditions par transmission de l'enveloppe lue dans la maquette.
    /// Calculees par l'hote (U de Revit ou saisis, climat saisi). Affichage seulement.
    /// </summary>
    public sealed class HeatLossViewModel : ObservableObject
    {
        private static readonly CultureInfo Fr = CultureInfo.GetCultureInfo("fr-FR");
        private HeatLossResult result = new HeatLossResult();
        private List<HeatLossTypeRow> all = new List<HeatLossTypeRow>();
        private string origin = string.Empty;
        private string problems = string.Empty;
        private string search = string.Empty;
        private bool missingOnly;

        public HeatLossViewModel(Action export, Action openUValues, Action reload, Action colorize, Action<IReadOnlyCollection<ElementRef>> select)
        {
            ExportCommand = new RelayCommand(_ => export?.Invoke(), _ => HasData);
            OpenUValuesCommand = new RelayCommand(_ => openUValues?.Invoke());
            ReloadCommand = new RelayCommand(_ => reload?.Invoke());
            ColorizeCommand = new RelayCommand(_ => colorize?.Invoke(), _ => HasData);
            SelectMissingCommand = new RelayCommand(_ => select?.Invoke(result.NoUElements.Select(id => new ElementRef(id)).ToList()), _ => result.NoULines > 0);
            SelectInRevitCommand = new RelayCommand(p =>
            {
                if (p is HeatLossTypeRow r && r.Refs.Count > 0) select?.Invoke(r.Refs);
            });
        }

        public ICommand ExportCommand { get; }
        public ICommand OpenUValuesCommand { get; }
        public ICommand ReloadCommand { get; }
        public ICommand ColorizeCommand { get; }
        public ICommand SelectMissingCommand { get; }
        public ICommand SelectInRevitCommand { get; }

        public ObservableCollection<HeatLossBarRow> ByKind { get; } = new ObservableCollection<HeatLossBarRow>();
        public ObservableCollection<HeatLossBarRow> ByLevel { get; } = new ObservableCollection<HeatLossBarRow>();
        /// <summary>0.245.0 : composition de H (parois, ponts thermiques, air).</summary>
        public ObservableCollection<HeatLossBarRow> Composition { get; } = new ObservableCollection<HeatLossBarRow>();
        public ObservableCollection<HeatLossTypeRow> Types { get; } = new ObservableCollection<HeatLossTypeRow>();

        public HeatLossResult Result => result;
        public string Origin => origin;
        public string Problems => problems;
        public bool HasProblems => problems.Length > 0;
        public bool HasData => result.HasData;
        public bool IsEmpty => !result.HasData;
        public string EmptyText => "Lancez une analyse : DanCI lit dans la maquette les murs extérieurs, toitures, planchers bas, fenêtres et portes extérieures. Aucune paroi trouvée ? Vérifiez la fonction « Extérieur » des types de murs.";

        public string TotalText => result.TotalWPerK.ToString("#,##0", Fr) + " W/K";
        public string TotalHint => "H = parois " + result.TransmissionWPerK.ToString("#,##0", Fr) + " + ponts thermiques " + result.BridgesWPerK.ToString("#,##0", Fr) +
                                   " + air " + (result.AirWPerK ?? 0m).ToString("#,##0", Fr) + " W/K. Parois : Σ U × surface sur " + result.CountedAreaM2.ToString("#,##0.0", Fr) + " m²" +
                                   (result.MeanU.HasValue ? ", U moyen " + result.MeanU.Value.ToString("0.00", Fr) + " W/m².K." : ".") +
                                   (result.MissingPsi > 0 ? " " + result.MissingPsi + " liaison(s) sans ψ non comptée(s)." : string.Empty) +
                                   (result.AirWPerK.HasValue ? string.Empty : " Air non compté (taux à saisir).");
        public string NeedLabel => result.Climate.Cooling ? "Besoin de froid / an" : "Besoin de chaleur / an";
        public string NeedText => result.NeedKWh.HasValue ? result.NeedKWh.Value.ToString("#,##0", Fr) + " kWh" : "Climat à saisir";
        public string NeedHint => !result.NeedKWh.HasValue ? YearHint
            : "Échanges " + result.KWhPerYear.Value.ToString("#,##0", Fr) + " kWh/an " + (result.Climate.Cooling ? "+" : "−") +
              (result.Utilization.HasValue ? " η " + result.Utilization.Value.ToString("0.00", Fr) + " ×" : string.Empty) +
              " (apports solaires " + (result.SolarKWh ?? 0m).ToString("#,##0", Fr) + " + internes " + (result.InternalKWh ?? 0m).ToString("#,##0", Fr) + " kWh). " +
              (result.Climate.Cooling ? string.Empty : result.Utilization.HasValue
                  ? "η : part des apports utile au chauffage, d'après l'inertie « " + result.Climate.InertiaClass + " » (EN ISO 13790). "
                  : "Inertie non choisie : tous les apports sont déduits (η = 1). ") +
              "Méthode simplifiée." + (result.KWhPerM2.HasValue ? " Échanges : " + result.KWhPerM2.Value.ToString("#,##0.0", Fr) + " kWh/m².an." : string.Empty);
        public string InternalText => result.InternalKWh.HasValue ? result.InternalKWh.Value.ToString("#,##0", Fr) + " kWh" : "—";
        public string InternalHint => result.InternalKWh.HasValue
            ? result.Climate.InternalGainsWPerM2.Value.ToString("0.#", Fr) + " W/m² × " + result.FloorAreaM2.Value.ToString("#,##0", Fr) + " m² de pièces × " +
              result.Climate.SeasonDays.Value.ToString("0", Fr) + " jours × 24 / 1000 (occupants, appareils, éclairage)."
            : "Non comptés : " + result.InternalMissing + ". Saisissez-les dans la feuille « Climat » du modèle des U.";
        public string SolarText => result.SolarKWh.HasValue ? result.SolarKWh.Value.ToString("#,##0", Fr) + " kWh" : "—";
        public string SolarHint => result.SolarKWh.HasValue
            ? "Surface × g × ombrage × ensoleillement de l'orientation, pour " + result.Solar.Count(x => x.KWh.HasValue) + " fenêtre(s) sur " + result.Solar.Count + "."
            : "Saisissez l'ensoleillement par orientation (feuille « Climat ») et le facteur solaire g des fenêtres si Revit ne l'a pas.";
        public string YearText => result.KWhPerYear.HasValue ? result.KWhPerYear.Value.ToString("#,##0", Fr) + " kWh/an" : "Climat à saisir";
        public string YearHint => result.KWhPerYear.HasValue
            ? "H × " + result.Climate.DegreeDays.Value.ToString("#,##0", Fr) + " degrés-jours × 24 / 1000" + (string.IsNullOrWhiteSpace(result.Climate.Site) ? "." : " (" + result.Climate.Site + ").") +
              (result.KWhPerM2.HasValue ? " Soit " + result.KWhPerM2.Value.ToString("#,##0.0", Fr) + " kWh/m².an de pièces." : string.Empty)
            : "Saisissez les degrés-jours de votre site dans la feuille « Climat » du modèle des U (« Coefficients U (Excel)… »), puis « Relire ». DanCI n'invente aucun climat.";
        public string PeakText => result.PeakW.HasValue ? (result.PeakW.Value / 1000m).ToString("#,##0.0", Fr) + " kW" : "—";
        public string PeakHint => result.PeakW.HasValue
            ? "H × (" + result.Climate.IndoorC.Value.ToString("0.#", Fr) + " − " + result.Climate.OutdoorBaseC.Value.ToString("0.#", Fr) + ") °C, sans renouvellement d'air."
            : "Facultatif : températures intérieure et extérieure de base dans la feuille « Climat ».";
        public string MeanUText => result.MeanU.HasValue ? result.MeanU.Value.ToString("0.00", Fr) + " W/m².K" : "—";
        public string MissingText => result.NoULines == 0 ? "Aucune" : result.NoULines + " paroi(s)";
        public string MissingHint => result.NoULines == 0 ? "Toutes les parois ont un U." :
            result.NoUAreaM2.ToString("#,##0.0", Fr) + " m² non comptés : saisissez leur U dans le modèle des U, ou renseignez les propriétés thermiques du type dans Revit.";
        public string ShownText => Types.Count == all.Count ? all.Count + " type(s)" : Types.Count + " sur " + all.Count + " type(s)";

        public string SearchText
        {
            get => search;
            set { if (Set(ref search, value ?? string.Empty)) Filter(); }
        }

        public bool MissingOnly
        {
            get => missingOnly;
            set { if (Set(ref missingOnly, value)) Filter(); }
        }

        public void Load(HeatLossResult r, string originText, IEnumerable<string> problemList)
        {
            result = r ?? new HeatLossResult();
            origin = originText ?? string.Empty;
            problems = string.Join("  ·  ", (problemList ?? new string[0]).Take(6));
            all = result.Lines.GroupBy(l => l.Item.Key).Select(g => new HeatLossTypeRow(g)).OrderByDescending(t => t.WValue).ThenByDescending(t => t.Missing).ToList();
            ByKind.Clear();
            foreach (HeatLossGroup g in result.ByKind) ByKind.Add(new HeatLossBarRow(g, result.ByKind.Max(x => x.WPerK)));
            ByLevel.Clear();
            foreach (HeatLossGroup g in result.ByLevel) ByLevel.Add(new HeatLossBarRow(g, result.ByLevel.Max(x => x.WPerK)));
            Composition.Clear();
            var parts = new List<HeatLossGroup>
            {
                new HeatLossGroup { Label = "Parois (U × surface)", WPerK = result.TransmissionWPerK, AreaM2 = result.CountedAreaM2, MeanU = result.MeanU, NoU = result.NoULines },
                new HeatLossGroup { Label = "Ponts thermiques (ψ × longueur)", WPerK = result.BridgesWPerK, NoU = result.MissingPsi },
                new HeatLossGroup { Label = "Renouvellement d'air", WPerK = result.AirWPerK ?? 0m }
            };
            foreach (HeatLossGroup g in parts)
            {
                g.Share = result.TotalWPerK > 0m ? g.WPerK / result.TotalWPerK : 0m;
                Composition.Add(new HeatLossBarRow(g, parts.Max(x => x.WPerK)));
            }
            Filter();
            foreach (string n in new[] { nameof(Result), nameof(Origin), nameof(Problems), nameof(HasProblems), nameof(HasData), nameof(IsEmpty),
                         nameof(TotalText), nameof(TotalHint), nameof(YearText), nameof(YearHint), nameof(PeakText), nameof(PeakHint),
                         nameof(MeanUText), nameof(MissingText), nameof(MissingHint), nameof(NeedLabel), nameof(NeedText), nameof(NeedHint),
                         nameof(SolarText), nameof(SolarHint), nameof(InternalText), nameof(InternalHint) }) Raise(n);
            CommandManager.InvalidateRequerySuggested();
        }

        private void Filter()
        {
            string q = search.Trim().ToLowerInvariant();
            Types.Clear();
            foreach (HeatLossTypeRow t in all.Where(t => (!missingOnly || t.Missing) && (q.Length == 0 || t.Search.Contains(q)))) Types.Add(t);
            Raise(nameof(ShownText));
        }
    }
}

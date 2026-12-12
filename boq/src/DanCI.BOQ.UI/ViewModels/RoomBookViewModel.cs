using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Globalization;
using System.Linq;
using System.Windows.Input;
using DanCI.BOQ.Core.Model;
using DanCI.BOQ.Core.Rooms;
using DanCI.BOQ.UI.Mvvm;

namespace DanCI.BOQ.UI.ViewModels
{
    /// <summary>Ligne du carnet des pieces dans la fenetre.</summary>
    public sealed class RoomRow
    {
        private static readonly CultureInfo Fr = CultureInfo.GetCultureInfo("fr-FR");

        public RoomRow(RoomBookRow row) { Row = row; }
        public RoomBookRow Row { get; }
        public string Level => Row.Room.Level ?? string.Empty;
        public string Number => Row.Room.Number ?? string.Empty;
        public string Name => Row.Room.Name ?? string.Empty;
        public string Department => Row.Room.Department ?? string.Empty;
        public string Area => M(Row.Room.AreaM2, "0.00");
        public string Perimeter => M(Row.Room.PerimeterM, "0.00");
        public string Height => M(Row.Room.HeightM, "0.00");
        public string Volume => M(Row.Room.VolumeM3, "0.00");
        public string GrossWalls => Row.GrossWallAreaM2.HasValue ? Row.GrossWallAreaM2.Value.ToString("0.00", Fr) : "—";
        public string FinishFloor => Row.Room.FinishFloor ?? "—";
        public string FinishWall => Row.Room.FinishWall ?? "—";
        public string FinishCeiling => Row.Room.FinishCeiling ?? "—";
        public string FinishBase => Row.Room.FinishBase ?? "—";
        public string Openings => Row.Room.Doors + " / " + Row.Room.Windows;
        public string State => Row.StateText;
        public bool IsProblem => Row.State != RoomState.Ok;
        public string StateColor => Row.State == RoomState.Ok ? "#FF21E6A1" : Row.State == RoomState.DuplicateNumber ? "#FFFFC233" : "#FFFF4D6D";
        public string Works => Row.Finishes.Count == 0 ? "—" : Row.Finishes.Count + " ouvrage(s)";
        public ElementRef Ref => new ElementRef(Row.Room.ElementId, Row.Room.LinkInstanceId);
        public string Search => (Level + " " + Number + " " + Name + " " + Department + " " + FinishFloor + " " + FinishWall + " " + FinishCeiling).ToLowerInvariant();

        private static string M(double v, string f) => v > 0 ? v.ToString(f, Fr) : "—";
    }

    /// <summary>Ouvrage du metre rattache a la piece choisie.</summary>
    public sealed class RoomWorkRow
    {
        private static readonly CultureInfo Fr = CultureInfo.GetCultureInfo("fr-FR");
        public RoomWorkRow(RoomFinishLine l) { Line = l; }
        public RoomFinishLine Line { get; }
        public string Work => Line.Work;
        public string Material => string.IsNullOrEmpty(Line.Material) ? "—" : Line.Material;
        public string Quantity => Line.Value.ToString("#,##0.00", Fr) + " " + Line.UnitSymbol;
        public string Reliability => Line.ReliabilityText;
        public string ReliabilityColor => Line.Reliability == Core.Model.Reliability.Measured ? "#FF21E6A1" : "#FFFFC233";
    }

    /// <summary>Total d'un groupe (niveau, finition de sol) affiche en barre proportionnelle.</summary>
    public sealed class RoomTotalRow
    {
        private static readonly CultureInfo Fr = CultureInfo.GetCultureInfo("fr-FR");
        public RoomTotalRow(RoomBookTotal t, double max) { Total = t; Share = max > 0 ? Math.Max(0.02, t.AreaM2 / max) : 0; }
        public RoomBookTotal Total { get; }
        public string Key => Total.Key;
        public string Area => Total.AreaM2.ToString("#,##0.00", Fr) + " m²";
        public string Rooms => Total.Rooms + " pièce" + (Total.Rooms > 1 ? "s" : string.Empty);
        /// <summary>Part de la plus grande surface (0..1), largeur de la barre.</summary>
        public double Share { get; }
        public double BarWidth => 180 * Share;
    }

    /// <summary>
    /// Page « Carnet des pièces » (0.223.0, inspiree de Roombook / Areabook) : une ligne par piece Revit,
    /// totaux par niveau et par finition de sol, pieces a corriger, ouvrages du metre de la piece choisie.
    /// Lecture seule : rien n'est ecrit dans le modele ; double-clic = selection de la piece dans Revit.
    /// </summary>
    public sealed class RoomBookViewModel : ObservableObject
    {
        public const string AllLevels = "Tous les niveaux";
        private static readonly CultureInfo Fr = CultureInfo.GetCultureInfo("fr-FR");
        private readonly Action<bool> export;
        private readonly Action<IReadOnlyCollection<ElementRef>> select;
        private List<RoomRow> all = new List<RoomRow>();
        private RoomBookResult book = new RoomBookResult();
        private string level = AllLevels;
        private string search = string.Empty;
        private bool problemsOnly;
        private RoomRow selected;

        public RoomBookViewModel(Action<bool> export, Action<IReadOnlyCollection<ElementRef>> select)
        {
            this.export = export;
            this.select = select;
            ExportCommand = new RelayCommand(_ => this.export?.Invoke(false), _ => HasRooms);
            ExportRoombookCommand = new RelayCommand(_ => this.export?.Invoke(true), _ => HasRooms);
            SelectInRevitCommand = new RelayCommand(p =>
            {
                var r = (p as RoomRow) ?? Selected;
                if (r != null) this.select?.Invoke(new[] { r.Ref });
            });
            SelectProblemsCommand = new RelayCommand(_ =>
                this.select?.Invoke(all.Where(r => r.IsProblem && r.Row.State != RoomState.NotPlaced).Select(r => r.Ref).ToList()), _ => ProblemCount > 0);
        }

        public ObservableCollection<RoomRow> Rows { get; } = new ObservableCollection<RoomRow>();
        public ObservableCollection<RoomWorkRow> Works { get; } = new ObservableCollection<RoomWorkRow>();
        public ObservableCollection<RoomTotalRow> LevelTotals { get; } = new ObservableCollection<RoomTotalRow>();
        public ObservableCollection<RoomTotalRow> FloorFinishTotals { get; } = new ObservableCollection<RoomTotalRow>();
        public ObservableCollection<string> Levels { get; } = new ObservableCollection<string> { AllLevels };

        public ICommand ExportCommand { get; }
        /// <summary>Classeur façon Roombook (0.224.0).</summary>
        public ICommand ExportRoombookCommand { get; }
        public ICommand SelectInRevitCommand { get; }
        public ICommand SelectProblemsCommand { get; }

        public bool HasRooms => all.Count > 0;
        public bool IsEmpty => all.Count == 0;
        public int RoomCount => all.Count;
        public int ProblemCount => book.Problems;
        public bool HasProblems => ProblemCount > 0;
        public string TotalArea => book.ByLevel.Sum(t => t.AreaM2).ToString("#,##0.00", Fr);
        public string TotalVolume
        {
            get
            {
                double v = book.ByLevel.Sum(t => t.VolumeM3);
                return v > 0 ? v.ToString("#,##0", Fr) + " m³" : "non calculé";
            }
        }
        public string MissingFinishText
        {
            get
            {
                int n = all.Count(r => r.Row.MissingFinishes.Length > 0);
                return n == 0 ? "toutes renseignées" : n + " pièce(s) incomplète(s)";
            }
        }
        public string ProblemText => ProblemCount == 0 ? "Aucune pièce à corriger" : ProblemCount + " pièce(s) à corriger";
        public string ShownText => Rows.Count == all.Count ? all.Count + " pièce(s)" : Rows.Count + " sur " + all.Count + " pièce(s)";

        public string Level { get => level; set { if (Set(ref level, value ?? AllLevels)) Filter(); } }
        public string SearchText { get => search; set { if (Set(ref search, value ?? string.Empty)) Filter(); } }
        public bool ProblemsOnly { get => problemsOnly; set { if (Set(ref problemsOnly, value)) Filter(); } }

        public RoomRow Selected
        {
            get => selected;
            set
            {
                if (!Set(ref selected, value)) return;
                Works.Clear();
                if (value != null) foreach (RoomFinishLine l in value.Row.Finishes) Works.Add(new RoomWorkRow(l));
                Raise(nameof(SelectedTitle));
                Raise(nameof(SelectedHint));
                Raise(nameof(HasSelection));
            }
        }

        public bool HasSelection => selected != null;
        public string SelectedTitle => selected == null ? "Choisissez une pièce" : (selected.Number.Length > 0 ? selected.Number + " · " : string.Empty) + selected.Name;
        public string SelectedHint
        {
            get
            {
                if (selected == null) return "Ses ouvrages métrés par DanCI s'affichent ici.";
                string s = selected.Row.MissingFinishes.Length > 0 ? "Finitions non saisies dans Revit : " + selected.Row.MissingFinishes + ". " : string.Empty;
                if (selected.IsProblem) s += RoomBook.Remedy(selected.Row.State) + " ";
                return s + (Works.Count == 0 ? "Aucun ouvrage du métré n'est porté par cette pièce." : Works.Count + " ouvrage(s) du métré, mêmes chiffres que le BOQ.");
            }
        }

        public void Load(IReadOnlyList<RoomRecord> rooms, IReadOnlyList<ElementQuantity> quantities, IReadOnlyList<string> levelOrder)
        {
            book = RoomBook.Build(rooms, quantities, levelOrder);
            all = book.Rows.Select(r => new RoomRow(r)).ToList();
            Levels.Clear();
            Levels.Add(AllLevels);
            foreach (string l in book.Rows.Select(r => r.Room.Level).Where(l => !string.IsNullOrEmpty(l)).Distinct()) Levels.Add(l);
            if (!Levels.Contains(level)) level = AllLevels;
            Fill(LevelTotals, book.ByLevel);
            Fill(FloorFinishTotals, book.ByFloorFinish.Take(8));
            Selected = null;
            Filter();
            foreach (string n in new[] { nameof(Level), nameof(HasRooms), nameof(IsEmpty), nameof(RoomCount), nameof(ProblemCount), nameof(HasProblems),
                         nameof(TotalArea), nameof(TotalVolume), nameof(MissingFinishText), nameof(ProblemText) }) Raise(n);
        }

        private static void Fill(ObservableCollection<RoomTotalRow> target, IEnumerable<RoomBookTotal> totals)
        {
            List<RoomBookTotal> list = totals.ToList();
            double max = list.Count == 0 ? 0 : list.Max(t => t.AreaM2);
            target.Clear();
            foreach (RoomBookTotal t in list) target.Add(new RoomTotalRow(t, max));
        }

        private void Filter()
        {
            string q = search.Trim().ToLowerInvariant();
            Rows.Clear();
            foreach (RoomRow r in all)
            {
                if (level != AllLevels && !string.Equals(r.Level, level, StringComparison.OrdinalIgnoreCase)) continue;
                if (problemsOnly && !r.IsProblem) continue;
                if (q.Length > 0 && !r.Search.Contains(q)) continue;
                Rows.Add(r);
            }
            Raise(nameof(ShownText));
        }
    }
}

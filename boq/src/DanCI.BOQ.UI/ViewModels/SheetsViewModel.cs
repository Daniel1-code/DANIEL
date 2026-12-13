using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Linq;
using System.Windows.Input;
using DanCI.BOQ.Core.Model;
using DanCI.BOQ.Core.Sheets;
using DanCI.BOQ.UI.Mvvm;

namespace DanCI.BOQ.UI.ViewModels
{
    /// <summary>Une ligne de l'apercu du cartouche.</summary>
    public sealed class TitleFieldRow
    {
        public string Field { get; set; }
        public string Value { get; set; }
        public bool IsEmpty => Value == TitleBlockLayout.Empty;
        public string ValueColor => IsEmpty ? "#FFFFC233" : "#FFE8F1FF";
    }

    /// <summary>
    /// Onglet « Feuilles » (0.247.0) : plans, coupes, elevations et vue 3D mis en feuille, a l'echelle et centres,
    /// avec le cartouche DanCI (projet, maitre d'ouvrage, bureau d'etudes et leurs logos).
    /// </summary>
    public sealed class SheetsViewModel : ObservableObject
    {
        private readonly Func<ProjectInfo> info;
        private string format = "A3";
        private string scale = Auto;
        private bool plans = true, sections = true, createSections = true, elevations = true, view3D = true;
        private string resultTitle = string.Empty, problems = string.Empty, missing = string.Empty;
        public const string Auto = "Auto";

        public SheetsViewModel(Func<ProjectInfo> info, Action<SheetOptions, ProjectInfo> create, Action<ProjectInfo> update)
        {
            this.info = info;
            CreateCommand = new RelayCommand(_ => { RefreshPreview(); create?.Invoke(Options(), Info()); }, _ => plans || sections || elevations || view3D);
            UpdateCommand = new RelayCommand(_ => { RefreshPreview(); update?.Invoke(Info()); });
            RefreshCommand = new RelayCommand(_ => RefreshPreview());
            RefreshPreview();
        }

        public ICommand CreateCommand { get; }
        public ICommand UpdateCommand { get; }
        public ICommand RefreshCommand { get; }

        public IReadOnlyList<string> Formats { get; } = PaperFormat.All.Select(f => f.Name).ToList();
        public IReadOnlyList<string> Scales { get; } = new[] { Auto, "1:20", "1:50", "1:75", "1:100", "1:200", "1:500" };

        public string Format { get => format; set { if (Set(ref format, value)) { RefreshPreview(); Raise(nameof(FormatHint)); } } }
        public string Scale { get => scale; set => Set(ref scale, value); }
        public bool Plans { get => plans; set => Set(ref plans, value); }
        public bool Sections { get => sections; set => Set(ref sections, value); }
        public bool CreateSections { get => createSections; set => Set(ref createSections, value); }
        public bool Elevations { get => elevations; set => Set(ref elevations, value); }
        public bool View3D { get => view3D; set => Set(ref view3D, value); }

        public string FormatHint
        {
            get
            {
                PaperFormat f = PaperFormat.Find(format);
                return f.WidthMm.ToString("0") + " × " + f.HeightMm.ToString("0") + " mm, paysage. Cadre : 20 mm à gauche (reliure), 10 mm ailleurs. Cartouche 180 × 78 mm en bas à droite.";
            }
        }

        public ObservableCollection<TitleFieldRow> Preview { get; } = new ObservableCollection<TitleFieldRow>();
        public ObservableCollection<string> Results { get; } = new ObservableCollection<string>();
        public string ResultTitle { get => resultTitle; private set => Set(ref resultTitle, value); }
        public string Problems { get => problems; private set { if (Set(ref problems, value)) Raise(nameof(HasProblems)); } }
        public bool HasProblems => !string.IsNullOrEmpty(problems);
        public string Missing { get => missing; private set { if (Set(ref missing, value)) Raise(nameof(HasMissing)); } }
        public bool HasMissing => !string.IsNullOrEmpty(missing);
        public string LogosText { get; private set; } = string.Empty;

        public SheetOptions Options()
        {
            int? s = null;
            if (scale != null && scale.StartsWith("1:", StringComparison.Ordinal) && int.TryParse(scale.Substring(2), out int d) && d > 0) s = d;
            return new SheetOptions { Format = format, Scale = s, Plans = plans, Sections = sections, CreateSections = createSections, Elevations = elevations, View3D = view3D };
        }

        private ProjectInfo Info()
        {
            try { return info?.Invoke() ?? new ProjectInfo(); }
            catch (Exception) { return new ProjectInfo(); }
        }

        /// <summary>Apercu de ce que DanCI ecrira dans le cartouche (feuille type « P01 »).</summary>
        public void RefreshPreview()
        {
            ProjectInfo i = Info();
            TitleBlockContent c = TitleBlockLayout.Build(i, "P01", "Plan — RDC (exemple)", "1:100", format, DateTime.Today);
            Preview.Clear();
            foreach (var (field, value) in TitleBlockLayout.Preview(c)) Preview.Add(new TitleFieldRow { Field = field, Value = value });
            Missing = c.Missing.Count == 0 ? string.Empty : "Vides (affichés « — ») : " + string.Join(", ", c.Missing) + ". Complétez-les dans Paramètres › Identité du projet et fiches.";
            var logos = new List<string>();
            logos.Add(string.IsNullOrWhiteSpace(i.Company?.Logo) ? "logo du bureau d'études : aucun" : "logo du bureau d'études : " + System.IO.Path.GetFileName(i.Company.Logo) + (System.IO.File.Exists(i.Company.Logo) ? string.Empty : " (INTROUVABLE)"));
            logos.Add(string.IsNullOrWhiteSpace(i.ClientParty?.Logo) ? "logo du maître d'ouvrage : aucun" : "logo du maître d'ouvrage : " + System.IO.Path.GetFileName(i.ClientParty.Logo) + (System.IO.File.Exists(i.ClientParty.Logo) ? string.Empty : " (INTROUVABLE)"));
            LogosText = string.Join(" · ", logos);
            Raise(nameof(LogosText));
        }

        /// <summary>Compte rendu de l'hote apres creation ou mise a jour.</summary>
        public void SetResult(string title, IEnumerable<string> sheets, IEnumerable<string> problemList, IEnumerable<string> missingList)
        {
            ResultTitle = title ?? string.Empty;
            Results.Clear();
            foreach (string s in sheets ?? Enumerable.Empty<string>()) Results.Add(s);
            List<string> p = (problemList ?? Enumerable.Empty<string>()).ToList();
            Problems = p.Count == 0 ? string.Empty : "• " + string.Join(Environment.NewLine + "• ", p);
            List<string> m = (missingList ?? Enumerable.Empty<string>()).ToList();
            if (m.Count > 0) Missing = "Vides (affichés « — ») : " + string.Join(", ", m) + ". Complétez-les dans Paramètres › Identité du projet et fiches.";
        }
    }
}

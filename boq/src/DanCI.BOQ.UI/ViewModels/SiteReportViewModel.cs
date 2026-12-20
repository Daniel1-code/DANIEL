using System;
using System.Collections.ObjectModel;
using System.Globalization;
using System.Linq;
using System.Windows.Input;
using DanCI.BOQ.Core.Diagnostics;
using DanCI.BOQ.Core.Planning;
using DanCI.BOQ.UI.Mvvm;

namespace DanCI.BOQ.UI.ViewModels
{
    /// <summary>Une partie du rapport dans l'apercu (titre, chiffres, lignes ou message « pas de donnees »).</summary>
    public sealed class ReportSectionRow
    {
        public ReportSectionRow(ReportSection s) { Section = s; }
        public ReportSection Section { get; }
        public string Title => Section.Title;
        public bool HasData => Section.HasData;
        public bool IsEmpty => !Section.HasData;
        public string Empty => Section.Empty ?? string.Empty;
        public ReportFigure[] Figures => Section.Figures.ToArray();
        public string Lines => string.Join(Environment.NewLine, Section.Lines);
        public bool HasLines => Section.Lines.Count > 0;
        public string Accent => !Section.HasData ? "#FF9AA7B8" : Section.Alerts.Count > 0 ? "#FFFF4D6D" : "#FF21E6A1";
    }

    /// <summary>
    /// Onglet « Rapport de chantier » (0.141.0) : choisit une periode, montre un apercu et cree le PDF.
    /// Lecture seule des autres onglets : rien n'est modifie, ni la maquette ni les fichiers des onglets.
    /// </summary>
    public sealed class SiteReportViewModel : ObservableObject
    {
        private static readonly CultureInfo Fr = CultureInfo.GetCultureInfo("fr-FR");
        private readonly Action<SiteReportRequest> export;
        private string projectPath, title, currency;
        private WorkPlan plan;
        private string from, to, author, comment, status, highlights;

        public SiteReportViewModel(Action<SiteReportRequest> export)
        {
            this.export = export;
            DateTime today = DateTime.Today;
            to = today.ToString("dd/MM/yyyy", Fr);
            from = today.AddDays(-6).ToString("dd/MM/yyyy", Fr);
            WeekCommand = new RelayCommand(_ => SetPeriod(DateTime.Today.AddDays(-6), DateTime.Today));
            MonthCommand = new RelayCommand(_ => SetPeriod(new DateTime(DateTime.Today.Year, DateTime.Today.Month, 1), DateTime.Today));
            PreviewCommand = new RelayCommand(_ => Preview());
            ExportCommand = new RelayCommand(_ => Export(), _ => !string.IsNullOrEmpty(projectPath));
        }

        public ObservableCollection<ReportSectionRow> Sections { get; } = new ObservableCollection<ReportSectionRow>();
        public ICommand WeekCommand { get; }
        public ICommand MonthCommand { get; }
        public ICommand PreviewCommand { get; }
        public ICommand ExportCommand { get; }

        public string From { get => from; set { if (Set(ref from, value)) Preview(); } }
        public string To { get => to; set { if (Set(ref to, value)) Preview(); } }
        public string Author { get => author; set => Set(ref author, value); }
        public string Comment { get => comment; set => Set(ref comment, value); }
        public string Status { get => status; private set => Set(ref status, value); }
        public string Highlights { get => highlights; private set => Set(ref highlights, value); }
        public bool HasProject => !string.IsNullOrEmpty(projectPath);

        /// <summary>Appele a l'ouverture de l'onglet et apres une analyse : on garde la periode choisie.</summary>
        public void Refresh(string projectFilePath, string projectTitle, string currencyCode, WorkPlan workPlan)
        {
            projectPath = projectFilePath;
            title = projectTitle;
            currency = currencyCode;
            plan = workPlan;
            Raise(nameof(HasProject));
            Preview();
        }

        private void SetPeriod(DateTime a, DateTime b)
        {
            from = a.ToString("dd/MM/yyyy", Fr);
            to = b.ToString("dd/MM/yyyy", Fr);
            Raise(nameof(From));
            Raise(nameof(To));
            Preview();
        }

        private static bool TryDate(string s, out DateTime d) =>
            DateTime.TryParseExact((s ?? string.Empty).Trim(), new[] { "dd/MM/yyyy", "d/M/yyyy", "dd/MM/yy" }, Fr, DateTimeStyles.None, out d);

        private SiteReportRequest Request()
        {
            if (!TryDate(from, out DateTime a) || !TryDate(to, out DateTime b))
            {
                Status = "Dates à écrire comme 05/03/2027.";
                return null;
            }
            if (Math.Abs((b - a).TotalDays) > 366)
            {
                Status = "Période trop longue : un an au maximum.";
                return null;
            }
            return new SiteReportRequest
            {
                ProjectFilePath = projectPath, ProjectTitle = title, Currency = currency, From = a, To = b, Plan = plan,
                Author = string.IsNullOrWhiteSpace(author) ? null : author.Trim(),
                Comment = string.IsNullOrWhiteSpace(comment) ? null : comment.Trim()
            };
        }

        /// <summary>Apercu : relit les onglets (lecture seule) et affiche les parties du rapport.</summary>
        public void Preview()
        {
            try
            {
                SiteReportRequest r = Request();
                if (r == null) return;
                SiteReport report = SiteReportBuilder.Build(r);
                Sections.Clear();
                foreach (ReportSection s in report.Sections) Sections.Add(new ReportSectionRow(s));
                var h = report.Highlights;
                Highlights = h.Count == 0 ? "Aucun point d'attention relevé dans les onglets." : string.Join(Environment.NewLine, h.Select(x => "• " + x));
                Status = HasProject
                    ? "Aperçu du " + report.From.ToString("dd/MM/yyyy", Fr) + " au " + report.To.ToString("dd/MM/yyyy", Fr) + " — " + report.Sections.Count(s => s.HasData) + " partie(s) avec des données."
                    : "Enregistrez le projet pour que le rapport retrouve les onglets du chantier.";
            }
            catch (Exception ex)
            {
                BoqLog.Error("Aperçu du rapport de chantier impossible.", ex);
                Status = "Aperçu impossible : " + ex.Message;
            }
        }

        private void Export()
        {
            SiteReportRequest r = Request();
            if (r == null) return;
            export?.Invoke(r);
            Status = "Création du PDF demandée : le dossier du projet s'ouvrira.";
        }
    }
}

using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using DanCI.BOQ.Core.Contract;
using DanCI.BOQ.Core.Model;

namespace DanCI.BOQ.Core.Planning
{
    /// <summary>Un chiffre du rapport (« Pages du journal : 6 »), en rouge si c'est une alerte.</summary>
    public sealed class ReportFigure
    {
        public string Label { get; set; }
        public string Value { get; set; }
        public bool Alert { get; set; }
    }

    /// <summary>Une partie du rapport (planning, journal, approvisionnements...).</summary>
    public sealed class ReportSection
    {
        public string Title { get; set; }
        /// <summary>Message quand il n'y a pas de donnees (onglet jamais rempli, fichier illisible...) ; null sinon.</summary>
        public string Empty { get; set; }
        public List<ReportFigure> Figures { get; } = new List<ReportFigure>();
        public List<string> Lines { get; } = new List<string>();
        public List<string> Alerts { get; } = new List<string>();
        public bool HasData => Empty == null;
    }

    /// <summary>Rapport de chantier d'une periode (0.141.0) : ce que disent tous les onglets du chantier, rien d'autre.</summary>
    public sealed class SiteReport
    {
        public string ProjectTitle { get; set; }
        public DateTime From { get; set; }
        public DateTime To { get; set; }
        public string Author { get; set; }
        public string Comment { get; set; }
        public List<ReportSection> Sections { get; } = new List<ReportSection>();
        /// <summary>Points d'attention de toutes les parties (alertes), dans l'ordre des parties.</summary>
        public List<string> Highlights => Sections.SelectMany(s => s.Alerts.Select(a => s.Title + " — " + a)).ToList();
    }

    /// <summary>Demande de rapport : periode, auteur, commentaire ; le planning est passe tel qu'il est affiche.</summary>
    public sealed class SiteReportRequest
    {
        public string ProjectFilePath { get; set; }
        public string ProjectTitle { get; set; }
        public string Currency { get; set; }
        public DateTime From { get; set; }
        public DateTime To { get; set; }
        public string Author { get; set; }
        public string Comment { get; set; }
        public WorkPlan Plan { get; set; }

        public string FileStem
        {
            get
            {
                string stem = Path.GetFileName(ProjectFilePath ?? "projet");
                if (stem.EndsWith(ProjectFile.Extension, StringComparison.OrdinalIgnoreCase)) stem = stem.Substring(0, stem.Length - ProjectFile.Extension.Length);
                return stem + "_Rapport_chantier_" + (To > From ? To : From).ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
            }
        }
    }

    /// <summary>
    /// Construit le rapport de chantier (0.141.0) en RELISANT les fichiers des onglets (journal, approvisionnements, reserves,
    /// sous-traitants, risques et reunions) et le planning affiche. Lecture seule : aucun fichier n'est modifie.
    /// Rien n'est suppose : une partie sans donnees le dit.
    /// </summary>
    public static class SiteReportBuilder
    {
        private static readonly CultureInfo Fr = CultureInfo.GetCultureInfo("fr-FR");
        public const int MaxLines = 12;

        private static string D(DateTime d) => d.ToString("dd/MM/yyyy", Fr);
        private static string N(decimal v) => v.ToString("N0", Fr);
        private static bool In(DateTime d, DateTime from, DateTime to) => d.Date >= from.Date && d.Date <= to.Date;
        private static bool In(DateTime? d, DateTime from, DateTime to) => d.HasValue && In(d.Value, from, to);
        private static void F(ReportSection s, string label, string value, bool alert = false) => s.Figures.Add(new ReportFigure { Label = label, Value = value, Alert = alert });

        private static void Cap(ReportSection s, IEnumerable<string> lines, string more)
        {
            var list = lines.ToList();
            s.Lines.AddRange(list.Take(MaxLines));
            if (list.Count > MaxLines) s.Lines.Add("… et " + (list.Count - MaxLines) + " " + more + " de plus.");
        }

        public static SiteReport Build(SiteReportRequest r)
        {
            if (r == null) throw new ArgumentNullException(nameof(r));
            DateTime from = r.From.Date, to = r.To.Date;
            if (to < from) { DateTime x = from; from = to; to = x; }
            var report = new SiteReport { ProjectTitle = r.ProjectTitle, From = from, To = to, Author = r.Author, Comment = r.Comment };
            string path = r.ProjectFilePath;
            report.Sections.Add(Safe("Planning", () => Planning(r.Plan, from, to)));
            report.Sections.Add(Safe("Journal de chantier", () => Diary(path, from, to)));
            report.Sections.Add(Safe("Approvisionnements", () => Supply(path, r.Plan, from, to)));
            report.Sections.Add(Safe("Réserves", () => Reserves(path, from, to)));
            report.Sections.Add(Safe("Sous-traitants", () => Subcontracts(path, r.Currency, from, to)));
            report.Sections.Add(Safe("Réunions, actions et risques", () => Meetings(path, r.Currency, from, to)));
            report.Sections.Add(Safe("Plans et documents", () => Documents(path, from, to)));   // 0.143.0
            return report;
        }

        private static ReportSection Safe(string title, Func<ReportSection> build)
        {
            try
            {
                ReportSection s = build();
                s.Title = title;
                return s;
            }
            catch (Exception ex)
            {
                return new ReportSection { Title = title, Empty = "Partie non lue : " + ex.Message };
            }
        }

        /// <summary>Charge un fichier d'onglet : null + message si absent (onglet pas encore utilise) ou illisible.</summary>
        private static T Load<T>(string projectPath, Func<string, string> pathFor, Func<string, List<BoqIssue>, T> load, out string empty) where T : class
        {
            empty = null;
            if (string.IsNullOrEmpty(projectPath)) { empty = "Projet non enregistré : rien à relire."; return null; }
            string p = pathFor(projectPath);
            if (!File.Exists(p)) { empty = "Onglet pas encore utilisé pour ce projet."; return null; }
            T value = load(p, new List<BoqIssue>());
            if (value == null) empty = "Fichier « " + Path.GetFileName(p) + " » illisible : partie non reprise.";
            return value;
        }

        // ------------------------------------------------------------------ planning
        public static ReportSection Planning(WorkPlan plan, DateTime from, DateTime to)
        {
            var s = new ReportSection();
            if (plan == null || plan.Tasks.Count == 0) { s.Empty = "Pas de planning : lancez l'analyse."; return s; }
            var cal = new WorkCalendar(plan.StartDate, plan.WorkingDaysPerWeek, plan.Holidays);
            int day = to < plan.StartDate.Date ? -1 : cal.IndexOfLastOnOrBefore(to);
            decimal total = plan.Tasks.Sum(t => t.Amount);
            double planned = day < 0 ? 0 : total > 0m
                ? (double)plan.Tasks.Sum(t => t.Amount * (decimal)WorkPlan.ProgressAt(t, day)) / (double)total
                : plan.Tasks.Average(t => WorkPlan.ProgressAt(t, day));
            F(s, "Avancement prévu au " + D(to), (planned * 100).ToString("0", Fr) + " %");
            var withActual = plan.Tasks.Where(t => t.ActualPercent.HasValue).ToList();
            if (withActual.Count == 0) F(s, "Avancement réel", "non saisi");
            else
            {
                decimal w = withActual.Sum(t => t.Amount);
                double actual = w > 0m ? (double)withActual.Sum(t => t.Amount * (decimal)t.ActualPercent.Value) / (double)w : withActual.Average(t => t.ActualPercent.Value);
                F(s, "Avancement réel saisi", actual.ToString("0", Fr) + " % (" + withActual.Count + "/" + plan.Tasks.Count + " tâches)");
            }
            if (plan.FinishDate > DateTime.MinValue) F(s, "Fin prévue", D(plan.FinishDate));
            int? slip = plan.Tasks.Where(t => t.SlipDays.HasValue).Select(t => t.SlipDays).DefaultIfEmpty(null).Max();
            if (slip.HasValue && slip.Value > 0) { F(s, "Glissement maximal / référence", slip.Value + " j", true); s.Alerts.Add("glissement jusqu'à " + slip.Value + " jour(s) par rapport au planning de référence."); }

            var late = day < 0 ? new List<PlanTask>() : plan.Tasks.Where(t => t.ActualPercent.HasValue && t.ActualPercent.Value + 5 < WorkPlan.ProgressAt(t, day) * 100).ToList();
            F(s, "Tâches en retard (avancement saisi)", late.Count.ToString(Fr), late.Count > 0);
            if (late.Count > 0) s.Alerts.Add(late.Count + " tâche(s) en retard sur l'avancement prévu.");
            var running = plan.Tasks.Where(t => t.Start.Date <= to && t.Finish.Date >= from).OrderBy(t => t.Start).ToList();
            F(s, "Tâches prévues sur la période", running.Count.ToString(Fr));
            s.Lines.Add("Prévu sur la période :");
            Cap(s, running.Select(t => "  " + t.Lot + " · " + (t.Level ?? "—") + " · " + t.Name + " — du " + D(t.Start) + " au " + D(t.Finish) +
                                       (t.ActualPercent.HasValue ? " — réel " + t.ActualPercent.Value.ToString("0", Fr) + " %" : string.Empty) +
                                       (late.Contains(t) ? " — EN RETARD" : string.Empty) + (t.IsCritical ? " (critique)" : string.Empty)), "tâche(s)");
            var next = plan.Tasks.Where(t => t.Start.Date > to && t.Start.Date <= to.AddDays(14)).OrderBy(t => t.Start).ToList();
            if (next.Count > 0)
            {
                s.Lines.Add("À démarrer dans les 2 semaines :");
                Cap(s, next.Select(t => "  " + t.Lot + " · " + (t.Level ?? "—") + " · " + t.Name + " — début le " + D(t.Start) + (t.IsCritical ? " (critique)" : string.Empty)), "tâche(s)");
            }
            return s;
        }

        // ------------------------------------------------------------------ journal
        public static ReportSection Diary(string projectPath, DateTime from, DateTime to)
        {
            var s = new ReportSection();
            SiteDiary diary = Load(projectPath, SiteDiaryStore.PathFor, SiteDiaryStore.Load, out string empty);
            if (diary == null) { s.Empty = empty; return s; }
            var pages = diary.Entries.Where(e => In(e.Date, from, to)).OrderBy(e => e.Date).ToList();
            if (pages.Count == 0) { s.Empty = "Aucune page du journal sur la période."; return s; }
            DiarySummary sum = SiteDiaryBook.Summarize(new SiteDiary { HoursPerDay = diary.HoursPerDay, Entries = pages });
            F(s, "Pages du journal", sum.Pages + (sum.ValidatedPages < sum.Pages ? " (" + sum.ValidatedPages + " visée(s))" : " (toutes visées)"));
            F(s, "Heures perdues", sum.LostHours.ToString("0.#", Fr) + " h (" + sum.LostDays.ToString("0.##", Fr) + " j)", sum.LostHours > 0m);
            F(s, "Effectif moyen / maximum", sum.PeakWorkforce > 0 ? sum.AverageWorkforce.ToString("0.#", Fr) + " / " + sum.PeakWorkforce : "non saisi");
            if (sum.StoppedDays > 0) s.Alerts.Add(sum.StoppedDays + " jour(s) avec arrêt, " + sum.LostHours.ToString("0.#", Fr) + " h perdues.");
            var notes = new List<string>();
            foreach (DiaryEntry e in pages)
            {
                if ((e.LostHours ?? 0m) > 0m) notes.Add("  " + D(e.Date) + " — arrêt " + e.LostHours.Value.ToString("0.#", Fr) + " h" + (string.IsNullOrWhiteSpace(e.StopCause) ? string.Empty : " : " + e.StopCause.Trim()));
                if (!string.IsNullOrWhiteSpace(e.Events)) notes.Add("  " + D(e.Date) + " — événement : " + e.Events.Trim());
                if (!string.IsNullOrWhiteSpace(e.Instructions)) notes.Add("  " + D(e.Date) + " — instruction : " + e.Instructions.Trim());
                if (!string.IsNullOrWhiteSpace(e.Visitors)) notes.Add("  " + D(e.Date) + " — visite : " + e.Visitors.Trim());
            }
            if (notes.Count > 0) { s.Lines.Add("Faits marquants :"); Cap(s, notes, "fait(s)"); }
            return s;
        }

        // ------------------------------------------------------------------ approvisionnements
        public static ReportSection Supply(string projectPath, WorkPlan plan, DateTime from, DateTime to)
        {
            var s = new ReportSection();
            if (plan == null || plan.Tasks.Count == 0) { s.Empty = "Pas de planning : les dates de commande ne sont pas calculées."; return s; }
            SupplyBook book = Load(projectPath, SupplyBookStore.PathFor, SupplyBookStore.Load, out string empty);
            if (book == null) { s.Empty = empty; return s; }
            SupplyPlan p = SupplyPlanner.Build(plan, book, to);
            int late = p.Count(SupplyStatus.Late), lateDelivery = p.Count(SupplyStatus.DeliveryLate), soon = p.Count(SupplyStatus.OrderSoon), noLead = p.Count(SupplyStatus.NoLeadTime);
            F(s, "Commandes en retard", late.ToString(Fr), late > 0);
            F(s, "Livraisons en retard", lateDelivery.ToString(Fr), lateDelivery > 0);
            F(s, "À commander dans les 7 jours", soon.ToString(Fr));
            F(s, "Livrées sur la période", p.Lines.Count(l => In(l.DeliveredOn, from, to)).ToString(Fr));
            if (noLead > 0) F(s, "Sans délai de livraison saisi", noLead.ToString(Fr));
            if (late > 0) s.Alerts.Add(late + " commande(s) à passer en retard.");
            if (lateDelivery > 0) s.Alerts.Add(lateDelivery + " livraison(s) en retard sur le début des travaux.");
            var urgent = p.Lines.Where(l => l.Status == SupplyStatus.Late || l.Status == SupplyStatus.DeliveryLate || l.Status == SupplyStatus.OrderSoon).ToList();
            if (urgent.Count > 0)
            {
                s.Lines.Add("À traiter :");
                Cap(s, urgent.Select(l => "  " + l.Code + " " + l.Designation + " (" + l.Level + ") — " + l.OrderQuantity.ToString("N2", Fr) + " " + l.Unit +
                                          (l.Status == SupplyStatus.DeliveryLate ? " — LIVRAISON EN RETARD" : l.Status == SupplyStatus.Late ? " — commander au plus tard le " + D(l.OrderBy.Value) + " (dépassé)"
                                              : " — commander avant le " + D(l.OrderBy.Value))), "ligne(s)");
            }
            return s;
        }

        // ------------------------------------------------------------------ reserves
        public static ReportSection Reserves(string projectPath, DateTime from, DateTime to)
        {
            var s = new ReportSection();
            ReserveRegister reg = Load(projectPath, ReserveRegisterStore.PathFor, ReserveRegisterStore.Load, out string empty);
            if (reg == null) { s.Empty = empty; return s; }
            if (reg.Reserves.Count == 0) { s.Empty = "Aucune réserve."; return s; }
            var known = reg.Reserves.Where(x => x.Date.Date <= to).ToList();
            ReserveSummary sum = ReserveBook.Summarize(known, to);
            F(s, "Nouvelles sur la période", known.Count(x => In(x.Date, from, to)).ToString(Fr));
            F(s, "Levées sur la période", known.Count(x => In(x.LiftedOn, from, to)).ToString(Fr));
            F(s, "Acceptées sur la période", known.Count(x => In(x.AcceptedOn, from, to)).ToString(Fr));
            F(s, "Non closes", sum.Open + sum.Lifted + " / " + sum.Total);
            F(s, "En retard", sum.Overdue.ToString(Fr), sum.Overdue > 0);
            F(s, "Bloquantes non levées", sum.BlockingNotClosed.ToString(Fr), sum.BlockingNotClosed > 0);
            if (sum.Overdue > 0) s.Alerts.Add(sum.Overdue + " réserve(s) non levée(s) après leur date limite.");
            if (sum.BlockingNotClosed > 0) s.Alerts.Add(sum.BlockingNotClosed + " réserve(s) bloquante(s) non levée(s).");
            if (sum.ByCompany.Count > 0) s.Lines.Add("Non closes par entreprise : " + string.Join("  ·  ", sum.ByCompany.Select(k => k.Key + " " + k.Value)));
            return s;
        }

        // ------------------------------------------------------------------ sous-traitants
        public static ReportSection Subcontracts(string projectPath, string currency, DateTime from, DateTime to)
        {
            var s = new ReportSection();
            SubcontractRegister reg = Load(projectPath, SubcontractStore.PathFor, SubcontractStore.Load, out string empty);
            if (reg == null) { s.Empty = empty; return s; }
            if (reg.Contracts.Count == 0) { s.Empty = "Aucun contrat de sous-traitance."; return s; }
            string c = string.IsNullOrWhiteSpace(currency) ? string.Empty : " " + currency;
            SubcontractSummary sum = SubcontractBook.Summarize(reg.Contracts, to);
            var statements = reg.Contracts.SelectMany(k => k.Statements.Select(st => (K: k, S: st))).ToList();
            var newOnes = statements.Where(x => In(x.S.Date, from, to)).ToList();
            var paid = statements.Where(x => In(x.S.PaidOn, from, to)).ToList();
            F(s, "Contrats", reg.Contracts.Count + " — " + N(sum.Contracted) + c + (sum.WithoutAmount > 0 ? " (+" + sum.WithoutAmount + " à saisir)" : string.Empty));
            F(s, "Décomptes sur la période", newOnes.Count + " — " + N(newOnes.Sum(x => x.S.NetDue)) + c + " net");
            F(s, "Payé sur la période", N(paid.Sum(x => x.S.PaidAmount ?? x.S.NetDue)) + c);
            F(s, "Reste à payer", N(sum.Unpaid) + c);
            int serious = sum.Alerts.Count(a => a.IsSerious);
            F(s, "Alertes graves", serious.ToString(Fr), serious > 0);
            foreach (SubcontractAlert a in sum.Alerts.Where(a => a.IsSerious)) s.Alerts.Add(a.Text);
            var other = sum.Alerts.Where(a => !a.IsSerious).Select(a => "  " + a.Text).ToList();
            if (other.Count > 0) { s.Lines.Add("À surveiller :"); Cap(s, other, "point(s)"); }
            return s;
        }

        // ------------------------------------------------------------------ plans et documents (0.143.0)
        public static ReportSection Documents(string projectPath, DateTime from, DateTime to)
        {
            var s = new ReportSection();
            DocumentRegisterFile reg = Load(projectPath, DocumentStore.PathFor, DocumentStore.Load, out string empty);
            if (reg == null) { s.Empty = empty; return s; }
            if (reg.Documents.Count == 0) { s.Empty = "Aucun document au registre."; return s; }
            var revs = reg.Documents.SelectMany(d => d.Revisions.Select(v => (D: d, V: v))).ToList();
            DocumentSummary sum = DocumentBook.Summarize(reg, to);
            F(s, "Indices envoyés sur la période", revs.Count(x => In(x.V.IssuedOn, from, to)).ToString(Fr));
            F(s, "Visas reçus sur la période", revs.Count(x => In(x.V.VisaOn, from, to)).ToString(Fr));
            F(s, "Bons pour exécution", sum.ForConstruction + " / " + sum.Total);
            F(s, "En attente de visa", sum.Pending.ToString(Fr));
            F(s, "Visas en retard", reg.VisaDelayDays.HasValue ? sum.Late.ToString(Fr) : "délai non saisi", sum.Late > 0);
            F(s, "Refusés à reprendre", sum.Rejected.ToString(Fr), sum.Rejected > 0);
            if (sum.Late > 0) s.Alerts.Add(sum.Late + " visa(s) en retard.");
            if (sum.Rejected > 0) s.Alerts.Add(sum.Rejected + " document(s) refusé(s) à reprendre.");
            var visas = revs.Where(x => In(x.V.VisaOn, from, to)).OrderBy(x => x.V.VisaOn).ToList();
            if (visas.Count > 0)
            {
                s.Lines.Add("Visas reçus :");
                Cap(s, visas.Select(x => "  " + x.D.Label + " ind. " + x.V.Index + " — " + x.V.VisaText + " le " + D(x.V.VisaOn.Value) +
                                         (string.IsNullOrWhiteSpace(x.V.Comments) ? string.Empty : " : " + x.V.Comments.Trim())), "visa(s)");
            }
            var late = reg.Documents.Where(d => d.IsVisaLate(to, reg.VisaDelayDays)).ToList();
            if (late.Count > 0)
            {
                s.Lines.Add("Visas en retard :");
                Cap(s, late.Select(d => "  " + d.Label + " ind. " + d.Current.Index + " — attendu le " + D(d.VisaDue(reg.VisaDelayDays).Value) + " — EN RETARD"), "document(s)");
            }
            return s;
        }

        // ------------------------------------------------------------------ reunions, actions, risques
        public static ReportSection Meetings(string projectPath, string currency, DateTime from, DateTime to)
        {
            var s = new ReportSection();
            MeetingRiskRegister reg = Load(projectPath, MeetingRiskStore.PathFor, MeetingRiskStore.Load, out string empty);
            if (reg == null) { s.Empty = empty; return s; }
            if (reg.Meetings.Count + reg.Actions.Count + reg.Risks.Count == 0) { s.Empty = "Aucune réunion, action ni risque."; return s; }
            var meetings = reg.Meetings.Where(m => In(m.Date, from, to)).OrderBy(m => m.Date).ToList();
            var overdue = reg.Actions.Where(a => a.CreatedOn.Date <= to && a.IsOverdue(to)).OrderBy(a => a.DueDate).ToList();
            MeetingRiskSummary sum = MeetingRiskBook.Summarize(reg, to);
            F(s, "Réunions sur la période", meetings.Count.ToString(Fr));
            F(s, "Actions décidées / faites", reg.Actions.Count(a => In(a.CreatedOn, from, to)) + " / " + reg.Actions.Count(a => In(a.DoneOn, from, to)));
            F(s, "Actions en retard", overdue.Count.ToString(Fr), overdue.Count > 0);
            F(s, "Risques critiques / élevés", sum.RisksCritical + " / " + sum.RisksHigh, sum.RisksCritical > 0);
            foreach (Meeting m in meetings)
                s.Lines.Add("Réunion R" + m.Number.ToString("00") + " du " + D(m.Date) + " — " + (m.Kind ?? "réunion") + " — " + m.Attendees.Count(a => a.Present) + " présent(s)" +
                            (m.IsValidated ? string.Empty : " (compte rendu non diffusé)"));
            if (overdue.Count > 0)
            {
                s.Alerts.Add(overdue.Count + " action(s) en retard.");
                s.Lines.Add("Actions en retard :");
                Cap(s, overdue.Select(a => "  A" + a.Number.ToString("000") + " " + a.Text + " — " + (a.Owner ?? "sans responsable") + " — échéance " + D(a.DueDate.Value)), "action(s)");
            }
            var top = reg.Risks.Where(k => k.Status != RiskStatus.Closed && k.Score >= 8).OrderByDescending(k => k.Score).ThenBy(k => k.Number).ToList();
            if (top.Count > 0)
            {
                foreach (RiskItem k in top.Where(k => k.Score >= 12)) s.Alerts.Add("risque critique K" + k.Number.ToString("00") + " : " + k.Title + ".");
                s.Lines.Add("Risques élevés et critiques :");
                Cap(s, top.Select(k => "  K" + k.Number.ToString("00") + " " + k.LevelText + " (" + k.Score + ") — " + k.Title + " — mesures : " + (k.Mitigation ?? "à définir") +
                                       (k.CostImpact.HasValue ? " — coût possible " + N(k.CostImpact.Value) + (string.IsNullOrWhiteSpace(currency) ? string.Empty : " " + currency) : string.Empty)), "risque(s)");
            }
            return s;
        }
    }
}

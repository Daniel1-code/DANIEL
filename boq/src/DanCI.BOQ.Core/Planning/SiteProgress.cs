using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text.Json.Serialization;
using DanCI.BOQ.Core.Model;

namespace DanCI.BOQ.Core.Planning
{
    /// <summary>Etat REEL d'un element sur le chantier.</summary>
    public enum ElementProgressState
    {
        NotStarted = 0,
        InProgress = 1,
        Done = 2
    }

    /// <summary>Releve de chantier d'un element : etat, date du constat, avancement (en cours).</summary>
    public sealed class ElementProgressMark
    {
        /// <summary>« R » realise, « C » en cours (absent = non commence).</summary>
        [JsonPropertyName("e")] public string State { get; set; }
        /// <summary>Date du constat sur le chantier.</summary>
        [JsonPropertyName("d")] public DateTime Date { get; set; }
        /// <summary>Avancement d'un element en cours (0..100) ; null = 50 %.</summary>
        [JsonPropertyName("p")] public double? Percent { get; set; }

        [JsonIgnore]
        public ElementProgressState Kind => State == "R" ? ElementProgressState.Done : State == "C" ? ElementProgressState.InProgress : ElementProgressState.NotStarted;

        /// <summary>Part realisee 0..1.</summary>
        [JsonIgnore]
        public double Factor => Kind == ElementProgressState.Done ? 1.0 : Kind == ElementProgressState.InProgress ? Math.Max(0, Math.Min(100, Percent ?? 50)) / 100.0 : 0.0;
    }

    /// <summary>
    /// Suivi d'execution du projet (« suivi » dans le fichier projet) : date d'etat, releve par element,
    /// depenses reelles par lot (facultatives).
    /// </summary>
    public sealed class SiteProgressData
    {
        [JsonPropertyName("dateEtat")] public DateTime? StatusDate { get; set; }
        /// <summary>Releve par element : cle « id » (modele hote) ou « lien/id » (element d'un lien).</summary>
        [JsonPropertyName("elements")] public Dictionary<string, ElementProgressMark> Elements { get; set; } = new Dictionary<string, ElementProgressMark>(StringComparer.Ordinal);
        /// <summary>Depenses reelles engagees par lot (montant HT, monnaie du devis) ; facultatif.</summary>
        [JsonPropertyName("depensesReelles")] public Dictionary<string, decimal> ActualCosts { get; set; } = new Dictionary<string, decimal>(StringComparer.Ordinal);

        public static string Key(ElementRef r) =>
            r.LinkInstanceId.HasValue ? r.LinkInstanceId.Value.ToString(CultureInfo.InvariantCulture) + "/" + r.ElementId.ToString(CultureInfo.InvariantCulture)
                                      : r.ElementId.ToString(CultureInfo.InvariantCulture);

        public ElementProgressMark MarkOf(ElementRef r) =>
            Elements != null && Elements.TryGetValue(Key(r), out ElementProgressMark m) ? m : null;

        /// <summary>Applique un releve a des elements (NotStarted = efface le releve). Renvoie le nombre d'elements modifies.</summary>
        public int Mark(IEnumerable<ElementRef> elements, ElementProgressState state, DateTime date, double? percent = null)
        {
            if (Elements == null) Elements = new Dictionary<string, ElementProgressMark>(StringComparer.Ordinal);
            int n = 0;
            foreach (ElementRef r in elements.Distinct())
            {
                string k = Key(r);
                if (state == ElementProgressState.NotStarted)
                {
                    if (Elements.Remove(k)) n++;
                    continue;
                }
                Elements[k] = new ElementProgressMark
                {
                    State = state == ElementProgressState.Done ? "R" : "C",
                    Date = date.Date,
                    Percent = state == ElementProgressState.InProgress ? percent : null
                };
                n++;
            }
            return n;
        }
    }

    /// <summary>Etat compare d'un element (couleur de la vue 3D du suivi).</summary>
    public enum TrackingState
    {
        /// <summary>Realise, comme prevu ou en retard rattrape.</summary>
        Done,
        /// <summary>Realise alors que le planning ne le prevoyait pas encore.</summary>
        DoneAhead,
        /// <summary>En cours sur le chantier.</summary>
        InProgress,
        /// <summary>Prevu commence (ou termine) a la date d'etat mais pas commence sur le chantier.</summary>
        Late,
        /// <summary>Ni prevu ni commence a la date d'etat.</summary>
        Upcoming,
        /// <summary>Projet termine (date d'etat a la fin du planning ou apres) et non realise a 100 %.</summary>
        NotDone
    }

    /// <summary>Ligne du suivi : une tache, un niveau, un lot ou le projet.</summary>
    public sealed class TrackingRow
    {
        public string Key { get; set; }
        public string Label { get; set; }
        public string Level { get; set; }
        public string Lot { get; set; }
        /// <summary>Budget a l'achevement (montant HT du devis).</summary>
        public decimal Budget { get; set; }
        /// <summary>Valeur planifiee a la date d'etat (budget × avancement prevu).</summary>
        public decimal Planned { get; set; }
        /// <summary>Valeur acquise (budget des ouvrages realises).</summary>
        public decimal Earned { get; set; }
        /// <summary>Depenses reelles saisies (lot) ; null = non saisies.</summary>
        public decimal? Actual { get; set; }
        public int Elements { get; set; }
        public int ElementsDone { get; set; }
        public int ElementsInProgress { get; set; }
        public int ElementsLate { get; set; }
        public double PlannedPercent => Budget > 0 ? (double)(Planned / Budget) * 100 : 0;
        public double ActualPercent => Budget > 0 ? (double)(Earned / Budget) * 100 : 0;
        /// <summary>Ecart de delai en valeur (acquis − planifie) : negatif = retard.</summary>
        public decimal ScheduleVariance => Earned - Planned;
        /// <summary>Indice de performance des delais (acquis / planifie) ; null si rien de planifie.</summary>
        public double? Spi => Planned > 0 ? (double)(Earned / Planned) : (double?)null;
        /// <summary>Ecart de cout (acquis − depense) : negatif = depassement.</summary>
        /// <summary>Valeur acquise des seuls lots dont la depense est saisie (projet) ; null = <see cref="Earned"/>.</summary>
        public decimal? CostEarned { get; set; }
        public decimal? CostVariance => Actual.HasValue ? (CostEarned ?? Earned) - Actual.Value : (decimal?)null;
        public double? Cpi => Actual.HasValue && Actual.Value > 0 ? (double)((CostEarned ?? Earned) / Actual.Value) : (double?)null;
    }

    /// <summary>Resultat du suivi a une date d'etat.</summary>
    public sealed class TrackingReport
    {
        public DateTime StatusDate { get; set; }
        public int StatusDay { get; set; }
        public TrackingRow Project { get; set; } = new TrackingRow { Key = "projet", Label = "Projet" };
        public List<TrackingRow> Tasks { get; } = new List<TrackingRow>();
        public List<TrackingRow> Levels { get; } = new List<TrackingRow>();
        public List<TrackingRow> Lots { get; } = new List<TrackingRow>();
        /// <summary>Etat compare de chaque element du planning.</summary>
        public Dictionary<ElementRef, TrackingState> States { get; } = new Dictionary<ElementRef, TrackingState>();
        /// <summary>Avancement reel calcule par tache (0..100), pour les taches qui ont au moins un releve.</summary>
        public Dictionary<string, double> TaskActualPercent { get; } = new Dictionary<string, double>(StringComparer.Ordinal);
        /// <summary>Etat de chaque tache du planning a la date d'etat.</summary>
        public Dictionary<string, TrackingState> TaskStates { get; } = new Dictionary<string, TrackingState>(StringComparer.Ordinal);
        /// <summary>Avancement prevu de chaque tache a la date d'etat (0..100).</summary>
        public Dictionary<string, double> TaskPlannedPercent { get; } = new Dictionary<string, double>(StringComparer.Ordinal);

        /// <summary>
        /// Etat d'une tache : 100 % = realise (en avance si le planning ne l'avait pas commencee) ; projet termine et moins
        /// de 100 % = non realise ; reel inferieur au prevu de plus de 5 points = en retard ; commence = en cours ; sinon pas encore fait.
        /// </summary>
        public static TrackingState StateOf(double actualPercent, double plannedPercent, bool plannedStarted, bool projectEnded)
        {
            if (actualPercent >= 99.95) return plannedStarted ? TrackingState.Done : TrackingState.DoneAhead;
            if (projectEnded) return TrackingState.NotDone;
            if (actualPercent + 5 < plannedPercent) return TrackingState.Late;
            if (actualPercent > 0) return TrackingState.InProgress;
            return TrackingState.Upcoming;
        }
        public int MarkedElements { get; set; }
        /// <summary>Taches dont le % realise est renseigne.</summary>
        public int ReportedTasks { get; set; }
        /// <summary>Estimation a l'achevement (budget / CPI) ; null sans depenses reelles.</summary>
        public decimal? EstimateAtCompletion => Project.Cpi.HasValue && Project.Cpi.Value > 0 ? Project.Budget / (decimal)Project.Cpi.Value : (decimal?)null;
        // EAC = BAC / CPI, CPI mesure sur les lots dont la depense est saisie (hypothese : meme performance pour le reste).
        /// <summary>Fin previsionnelle : duree planifiee / SPI (null si SPI non calculable).</summary>
        public DateTime? ForecastFinish { get; set; }
        /// <summary>Messages a l'evaluateur (hypotheses du calcul).</summary>
        public List<string> Notes { get; } = new List<string>();

        public static string Color(TrackingState s)
        {
            switch (s)
            {
                case TrackingState.Done: return "#2EBD6B";
                case TrackingState.DoneAhead: return "#3C8DF0";
                case TrackingState.InProgress: return "#FFC21A";
                case TrackingState.Late: return "#F0306E";
                case TrackingState.NotDone: return "#8B1E3F";
                default: return "#9AA8BF";
            }
        }

        public static string Label(TrackingState s)
        {
            switch (s)
            {
                case TrackingState.Done: return "Réalisé";
                case TrackingState.DoneAhead: return "Réalisé en avance";
                case TrackingState.InProgress: return "En cours";
                case TrackingState.Late: return "En retard";
                case TrackingState.NotDone: return "Non réalisé (fin du projet)";
                default: return "Pas encore fait (prévu plus tard)";
            }
        }
    }

    /// <summary>
    /// SUIVI D'EXECUTION : compare ce qui est realise sur le chantier (releve par element) a ce qui
    /// etait planifie et budgetise, a la date d'etat. Methode de la valeur acquise :
    /// budget de chaque element = sa part du montant des lignes du BOQ (quantite de l'element / quantite
    /// de la ligne × montant) ; valeur planifiee = budget × avancement prevu de la tache ; valeur acquise
    /// = budget des elements realises (en cours : avancement releve, 50 % par defaut).
    /// </summary>
    public static class SiteTracking
    {
        public static TrackingReport Build(WorkPlan plan, BoqResult boq, SiteProgressData data, DateTime statusDate)
        {
            var report = new TrackingReport { StatusDate = statusDate.Date };
            if (plan == null || plan.Tasks.Count == 0) return report;
            data = data ?? new SiteProgressData();
            int day = plan.DayOf(statusDate.Date.AddDays(1)); // jours ouvres ecoules a la fin de la date d'etat
            report.StatusDay = day;

            // Budget de chaque element, par lot (un element peut porter plusieurs lignes : beton, coffrage...).
            var value = new Dictionary<(ElementRef, string), decimal>();
            foreach (BoqLotResult lot in boq?.Lots ?? new List<BoqLotResult>())
            {
                foreach (BoqLine line in lot.Lines)
                {
                    if (!line.Amount.HasValue || line.Amount.Value == 0m || line.NetQuantity == 0m) continue;
                    foreach (LineContribution c in line.Contributions)
                    {
                        var k = (ElementRef.Of(c.Element), lot.Code);
                        decimal share = (decimal)c.Element.Value / line.NetQuantity * line.Amount.Value;
                        value[k] = (value.TryGetValue(k, out decimal v) ? v : 0m) + share;
                    }
                }
            }

            // Tache proprietaire de chaque element (la premiere qui le construit), pour l'etat compare.
            var owner = new Dictionary<ElementRef, PlanTask>();
            foreach (PlanTask t in plan.Tasks.OrderBy(t => t.StartDay))
                foreach (ElementRef r in t.Elements)
                    if (!owner.ContainsKey(r)) owner[r] = t;

            bool priced = value.Count > 0;
            bool projectEnded = statusDate.Date >= plan.FinishDate.Date;
            foreach (PlanTask t in plan.Tasks)
            {
                var row = new TrackingRow { Key = t.Id, Label = t.Name, Level = PlanLevels.LevelOf(plan, t), Lot = t.Lot };
                double planned = WorkPlan.ProgressAt(t, day - 1);
                var els = t.Elements.Distinct().ToList();
                decimal elementBudget = 0m, earned = 0m;
                double countDone = 0;
                bool anyMark = false;
                foreach (ElementRef r in els)
                {
                    decimal b = priced && value.TryGetValue((r, t.Lot), out decimal v) ? v : 0m;
                    elementBudget += b;
                    ElementProgressMark m = data.MarkOf(r);
                    double f = m != null && m.Date <= statusDate.Date ? m.Factor : 0;
                    if (m != null) anyMark = true;
                    earned += b * (decimal)f;
                    countDone += f;
                    if (f >= 1) row.ElementsDone++;
                    else if (f > 0) row.ElementsInProgress++;
                }
                row.Elements = els.Count;
                row.Budget = t.Amount;
                row.Planned = t.Amount * (decimal)planned;
                if (elementBudget > 0m)
                {
                    // Valeur acquise ramenee au montant de la tache (les ecarts d'arrondi ne faussent pas l'indice).
                    row.Earned = t.Amount * earned / elementBudget;
                }
                else if (els.Count > 0)
                {
                    row.Earned = t.Amount * (decimal)(countDone / els.Count);
                }
                else if (t.ActualPercent.HasValue)
                {
                    row.Earned = t.Amount * (decimal)(t.ActualPercent.Value / 100.0); // tache sans element : % saisi dans le Gantt
                }
                double actualPct;
                if (t.ActualPercent.HasValue)
                {
                    // Suivi par TACHE (le plus simple) : le % realise saisi pour la tache fait foi.
                    actualPct = Math.Max(0, Math.Min(100, t.ActualPercent.Value));
                    row.Earned = t.Amount * (decimal)(actualPct / 100.0);
                    report.TaskActualPercent[t.Id] = actualPct;
                }
                else
                {
                    actualPct = row.Budget > 0 ? (double)(row.Earned / row.Budget) * 100 : els.Count > 0 ? countDone / els.Count * 100 : 0;
                    if (anyMark) report.TaskActualPercent[t.Id] = Math.Round(actualPct, 1);
                }
                double plannedPct = planned * 100;
                report.TaskPlannedPercent[t.Id] = Math.Round(plannedPct, 1);
                TrackingState taskState = TrackingReport.StateOf(actualPct, plannedPct, WorkPlan.StateAt(t, day - 1) != TaskState.NotStarted, projectEnded);
                report.TaskStates[t.Id] = taskState;
                if (t.ActualPercent.HasValue)
                {
                    row.ElementsDone = taskState == TrackingState.Done || taskState == TrackingState.DoneAhead ? els.Count : 0;
                    row.ElementsInProgress = taskState == TrackingState.InProgress ? els.Count : 0;
                }
                report.Tasks.Add(row);
            }

            // Etat compare par element.
            foreach (var kv in owner)
            {
                ElementRef r = kv.Key;
                PlanTask t = kv.Value;
                if (t.ActualPercent.HasValue)
                {
                    report.States[r] = report.TaskStates[t.Id]; // l'element suit l'etat de sa tache
                    continue;
                }
                ElementProgressMark m = data.MarkOf(r);
                ElementProgressState s = m != null && m.Date <= statusDate.Date ? m.Kind : ElementProgressState.NotStarted;
                TaskState planned = WorkPlan.StateAt(t, day - 1);
                TrackingState st;
                if (s == ElementProgressState.Done) st = planned == TaskState.NotStarted ? TrackingState.DoneAhead : TrackingState.Done;
                else if (projectEnded) st = TrackingState.NotDone;
                else if (s == ElementProgressState.InProgress) st = TrackingState.InProgress;
                else st = planned == TaskState.NotStarted ? TrackingState.Upcoming : TrackingState.Late;
                report.States[r] = st;
            }
            report.MarkedElements = data.Elements?.Count ?? 0;
            report.ReportedTasks = plan.Tasks.Count(t => t.ActualPercent.HasValue);
            foreach (PlanTask t in plan.Tasks)
            {
                TrackingRow row = report.Tasks.First(x => x.Key == t.Id);
                row.ElementsLate = t.Elements.Distinct().Count(r => owner.TryGetValue(r, out PlanTask o) && o == t &&
                                                                    (report.States[r] == TrackingState.Late || report.States[r] == TrackingState.NotDone));
            }

            // Cumuls par niveau, par lot, projet.
            TrackingRow Sum(string key, string label, IEnumerable<TrackingRow> rows)
            {
                var list = rows.ToList();
                return new TrackingRow
                {
                    Key = key, Label = label,
                    Budget = list.Sum(x => x.Budget), Planned = list.Sum(x => x.Planned), Earned = list.Sum(x => x.Earned),
                    Elements = list.Sum(x => x.Elements), ElementsDone = list.Sum(x => x.ElementsDone),
                    ElementsInProgress = list.Sum(x => x.ElementsInProgress), ElementsLate = list.Sum(x => x.ElementsLate)
                };
            }
            foreach (PlanLevel l in PlanLevels.Build(plan))
                report.Levels.Add(Sum("niv:" + l.Name, "Niveau " + l.Number + " — " + l.Label, report.Tasks.Where(x => x.Level == l.Name)));
            if (report.Tasks.Any(x => x.Level == null))
                report.Levels.Add(Sum("niv:-", "Sans niveau (installation, lots généraux)", report.Tasks.Where(x => x.Level == null)));
            foreach (var g in report.Tasks.GroupBy(x => x.Lot).OrderBy(g => Trades.Order(Trades.Of(g.Key))).ThenBy(g => g.Key, StringComparer.Ordinal))
            {
                PlanTask any = plan.Tasks.First(t => t.Lot == g.Key);
                TrackingRow r = Sum("lot:" + g.Key, "Lot " + g.Key + " — " + any.LotDesignation, g);
                r.Lot = g.Key;
                if (data.ActualCosts != null && data.ActualCosts.TryGetValue(g.Key, out decimal ac)) r.Actual = ac;
                report.Lots.Add(r);
            }
            report.Project = Sum("projet", "Projet", report.Tasks);
            if (report.Lots.Any(l => l.Actual.HasValue))
            {
                // Indice de cout du projet : seuls les lots dont la depense est saisie (sinon le CPI serait gonfle).
                report.Project.Actual = report.Lots.Where(l => l.Actual.HasValue).Sum(l => l.Actual.Value);
                report.Project.CostEarned = report.Lots.Where(l => l.Actual.HasValue).Sum(l => l.Earned);
            }

            double? spi = report.Project.Spi;
            if (spi.HasValue && spi.Value > 0.05 && day > 0)
            {
                int forecastDays = (int)Math.Ceiling(plan.TotalDays / Math.Min(spi.Value, 2.0));
                report.ForecastFinish = plan.StartDate.AddDays((plan.FinishDate - plan.StartDate).TotalDays * forecastDays / Math.Max(1, plan.TotalDays));
            }
            report.Notes.Add("Valeur planifiée = montant de chaque tâche × avancement prévu à la date d'état (planning du projet).");
            report.Notes.Add("Valeur acquise = montant de chaque tâche × % réalisé saisi pour la tâche (0 % si rien n'est saisi).");
            report.Notes.Add("État d'une tâche : 100 % = réalisé ; réalisé inférieur au prévu de plus de 5 points = en retard ; commencé = en cours ; " +
                             "à la fin du projet, tout ce qui n'est pas à 100 % est non réalisé. Chaque élément de la maquette prend l'état de sa tâche.");
            if (report.Project.Actual == null) report.Notes.Add("Dépenses réelles non saisies : écart et indice de coût non calculés.");
            return report;
        }

        /// <summary>Reporte l'avancement reel calcule sur les taches (Gantt, retards) quand aucun % n'est saisi a la main.</summary>
        public static void ApplyToPlan(WorkPlan plan, TrackingReport report, PlanOverrides overrides)
        {
            if (plan == null || report == null) return;
            foreach (PlanTask t in plan.Tasks)
            {
                bool manual = overrides?.Progress != null && overrides.Progress.ContainsKey(t.Id);
                if (!manual && report.TaskActualPercent.TryGetValue(t.Id, out double p)) t.ActualPercent = p;
            }
        }
    }
}

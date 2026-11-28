using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Xml;
using DanCI.BOQ.Core.Model;
using DanCI.BOQ.Core.Planning;

namespace DanCI.BOQ.Export.Planning
{
    /// <summary>
    /// Planning au format XML de Microsoft Project (MSPDI), que Primavera P6 importe aussi
    /// (Fichier > Importer > Microsoft Project XML). Contenu : calendrier (jours ouvres, feries),
    /// un recapitulatif par lot, les taches lot x niveau avec leurs durees, enchainements (fin-debut
    /// avec decalage), debuts imposes, avancement reel, planning de reference, jalons.
    /// Les sous-taches (ouvrages) sont decrites dans les notes de chaque tache : elles restent ainsi des
    /// activites simples dans P6 (qui ne garde pas les liens entre taches recapitulatives).
    /// </summary>
    public static class MsProjectXmlWriter
    {
        private const string Ns = "http://schemas.microsoft.com/project";
        private static readonly CultureInfo Inv = CultureInfo.InvariantCulture;
        private static readonly CultureInfo Fr = CultureInfo.GetCultureInfo("fr-FR");
        private const int HoursPerDay = 8;

        public static void WriteFile(string path, WorkPlan plan, PlanningSettings settings, string title, string currency)
        {
            using (var stream = File.Create(path)) Write(stream, plan, settings, title, currency);
        }

        public static byte[] Generate(WorkPlan plan, PlanningSettings settings, string title, string currency)
        {
            using (var ms = new MemoryStream())
            {
                Write(ms, plan, settings, title, currency);
                return ms.ToArray();
            }
        }

        private static string Date(DateTime d, bool end) => d.Date.ToString("yyyy-MM-dd", Inv) + (end ? "T17:00:00" : "T08:00:00");
        private static string Hours(int days) => "PT" + (Math.Max(0, days) * HoursPerDay).ToString(Inv) + "H0M0S";

        public static void Write(Stream stream, WorkPlan plan, PlanningSettings settings, string title, string currency)
        {
            if (plan == null) throw new ArgumentNullException(nameof(plan));
            var xs = new XmlWriterSettings { Indent = true, Encoding = new UTF8Encoding(false) };
            using (XmlWriter w = XmlWriter.Create(stream, xs))
            {
                w.WriteStartDocument(true);
                w.WriteStartElement("Project", Ns);
                void E(string name, string value) => w.WriteElementString(name, Ns, value);
                E("SaveVersion", "14");
                E("Name", (title ?? "Projet") + ".xml");
                E("Title", title ?? "Projet");
                E("Author", "DanCI — Métré & BOQ");
                E("CreationDate", DateTime.Now.ToString("yyyy-MM-ddTHH:mm:ss", Inv));
                E("ScheduleFromStart", "1");
                E("StartDate", Date(plan.StartDate, false));
                E("FinishDate", Date(plan.FinishDate, true));
                E("CalendarUID", "1");
                E("DefaultStartTime", "08:00:00");
                E("DefaultFinishTime", "17:00:00");
                E("MinutesPerDay", (HoursPerDay * 60).ToString(Inv));
                E("MinutesPerWeek", (HoursPerDay * 60 * plan.WorkingDaysPerWeek).ToString(Inv));
                E("DaysPerMonth", (plan.WorkingDaysPerWeek == 6 ? 26 : 20).ToString(Inv));
                E("DurationFormat", "7");
                E("CurrencyCode", currency ?? "USD");
                E("CurrencySymbol", currency ?? "USD");
                E("NewTasksEstimated", "0");

                // ------------------------------------------------ calendrier
                w.WriteStartElement("Calendars", Ns);
                w.WriteStartElement("Calendar", Ns);
                E("UID", "1");
                E("Name", "Chantier DanCI (" + plan.WorkingDaysPerWeek + " j/semaine)");
                E("IsBaseCalendar", "1");
                E("BaseCalendarUID", "-1");
                w.WriteStartElement("WeekDays", Ns);
                for (int day = 1; day <= 7; day++) // 1 = dimanche
                {
                    bool working = day != 1 && !(day == 7 && plan.WorkingDaysPerWeek == 5);
                    w.WriteStartElement("WeekDay", Ns);
                    E("DayType", day.ToString(Inv));
                    E("DayWorking", working ? "1" : "0");
                    if (working)
                    {
                        w.WriteStartElement("WorkingTimes", Ns);
                        foreach (var (from, to) in new[] { ("08:00:00", "12:00:00"), ("13:00:00", "17:00:00") })
                        {
                            w.WriteStartElement("WorkingTime", Ns);
                            E("FromTime", from);
                            E("ToTime", to);
                            w.WriteEndElement();
                        }
                        w.WriteEndElement();
                    }
                    w.WriteEndElement();
                }
                // Jours feries : exceptions non travaillees (forme acceptee par MS Project et P6).
                foreach (DateTime h in plan.Holidays.Select(d => d.Date).Distinct().OrderBy(d => d))
                {
                    w.WriteStartElement("WeekDay", Ns);
                    E("DayType", "0");
                    E("DayWorking", "0");
                    w.WriteStartElement("TimePeriod", Ns);
                    E("FromDate", h.ToString("yyyy-MM-dd", Inv) + "T00:00:00");
                    E("ToDate", h.ToString("yyyy-MM-dd", Inv) + "T23:59:00");
                    w.WriteEndElement();
                    w.WriteEndElement();
                }
                w.WriteEndElement(); // WeekDays
                w.WriteEndElement(); // Calendar
                w.WriteEndElement(); // Calendars

                // ------------------------------------------------ taches
                var tasks = plan.Tasks.ToDictionary(t => t.Id, StringComparer.Ordinal);
                // Numeros (UID) attribues AVANT l'ecriture : un predecesseur peut appartenir a un lot ecrit plus loin.
                var groups = plan.Tasks.GroupBy(t => (t.Lot, t.LotDesignation)).ToList();
                var uid = new Dictionary<string, int>(StringComparer.Ordinal);
                int n0 = 1;
                foreach (var g in groups)
                {
                    n0++; // recapitulatif du lot
                    foreach (PlanTask t in g) uid[t.Id] = n0++;
                }
                int next = 1, id = 1;
                w.WriteStartElement("Tasks", Ns);
                // Tache 0 : recapitulatif du projet.
                w.WriteStartElement("Task", Ns);
                E("UID", "0"); E("ID", "0"); E("Name", title ?? "Projet"); E("Type", "1"); E("IsNull", "0");
                E("OutlineNumber", "0"); E("OutlineLevel", "0"); E("Summary", "1");
                E("Start", Date(plan.StartDate, false)); E("Finish", Date(plan.FinishDate, true));
                w.WriteEndElement();

                int lotIndex = 0;
                foreach (var lot in groups)
                {
                    lotIndex++;
                    var list = lot.ToList();
                    w.WriteStartElement("Task", Ns);
                    E("UID", (next++).ToString(Inv)); E("ID", (id++).ToString(Inv));
                    E("Name", "Lot " + lot.Key.Lot + " — " + lot.Key.LotDesignation);
                    E("Type", "1"); E("IsNull", "0");
                    E("WBS", lotIndex.ToString(Inv)); E("OutlineNumber", lotIndex.ToString(Inv)); E("OutlineLevel", "1");
                    E("Summary", "1");
                    E("Start", Date(list.Min(t => t.Start), false));
                    E("Finish", Date(list.Max(t => t.Finish), true));
                    w.WriteEndElement();
                    int k = 0;
                    foreach (PlanTask t in list)
                    {
                        k++;
                        WriteTask(w, E, t, next++, id++, lotIndex + "." + k, tasks, uid, settings, currency);
                    }
                }
                // Jalons : relies aux taches qui les determinent.
                if (plan.Milestones.Count > 0)
                {
                    lotIndex++;
                    w.WriteStartElement("Task", Ns);
                    E("UID", (next++).ToString(Inv)); E("ID", (id++).ToString(Inv)); E("Name", "Jalons");
                    E("Type", "1"); E("IsNull", "0");
                    E("WBS", lotIndex.ToString(Inv)); E("OutlineNumber", lotIndex.ToString(Inv)); E("OutlineLevel", "1"); E("Summary", "1");
                    E("Start", Date(plan.Milestones.Min(m => m.Date), true)); E("Finish", Date(plan.Milestones.Max(m => m.Date), true));
                    w.WriteEndElement();
                    int k = 0;
                    foreach (PlanMilestone m in plan.Milestones)
                    {
                        k++;
                        w.WriteStartElement("Task", Ns);
                        E("UID", (next++).ToString(Inv)); E("ID", (id++).ToString(Inv)); E("Name", m.Name);
                        E("Type", "1"); E("IsNull", "0");
                        E("WBS", lotIndex + "." + k); E("OutlineNumber", lotIndex + "." + k); E("OutlineLevel", "2");
                        E("Start", Date(m.Date, true)); E("Finish", Date(m.Date, true));
                        E("Duration", "PT0H0M0S"); E("DurationFormat", "7"); E("Milestone", "1"); E("Summary", "0");
                        E("ConstraintType", "0");
                        foreach (PlanTask p in plan.Tasks.Where(t => t.EndDay == m.Day && (m.Level == null || t.Level == m.Level)))
                            if (uid.TryGetValue(p.Id, out int pu)) Link(w, E, pu, 0);
                        w.WriteEndElement();
                    }
                }
                w.WriteEndElement(); // Tasks
                w.WriteEndElement(); // Project
                w.WriteEndDocument();
            }
        }

        private static void Link(XmlWriter w, Action<string, string> E, int predecessorUid, int lagDays)
        {
            w.WriteStartElement("PredecessorLink", Ns);
            E("PredecessorUID", predecessorUid.ToString(Inv));
            E("Type", "1"); // fin -> debut
            E("CrossProject", "0");
            E("LinkLag", (Math.Max(0, lagDays) * HoursPerDay * 60 * 10).ToString(Inv)); // dixiemes de minute
            E("LagFormat", "7");
            w.WriteEndElement();
        }

        private static void WriteTask(XmlWriter w, Action<string, string> E, PlanTask t, int uid, int id, string wbs,
            Dictionary<string, PlanTask> tasks, Dictionary<string, int> uids, PlanningSettings settings, string currency)
        {
            w.WriteStartElement("Task", Ns);
            E("UID", uid.ToString(Inv));
            E("ID", id.ToString(Inv));
            E("Name", t.Name);
            E("Type", "1"); // duree fixe
            E("IsNull", "0");
            E("WBS", wbs);
            E("OutlineNumber", wbs);
            E("OutlineLevel", "2");
            E("Start", Date(t.Start, false));
            E("Finish", Date(t.Finish, true));
            E("Duration", Hours(t.DurationDays));
            E("DurationFormat", "7");
            E("Milestone", t.DurationDays == 0 ? "1" : "0");
            E("Summary", "0");
            E("Critical", t.IsCritical ? "1" : "0");
            E("TotalSlack", (t.FloatDays * HoursPerDay * 60 * 10).ToString(Inv));
            if (t.ImposedStart.HasValue)
            {
                E("ConstraintType", "2"); // doit commencer le
                E("ConstraintDate", Date(t.ImposedStart.Value, false));
            }
            else
            {
                // Debut plus tardif que ne l'imposent les liens (tache sans predecesseur decalee, etc.) :
                // « debut au plus tot le », pour que MS Project / P6 retrouvent la meme date.
                int earliest = t.Predecessors.Where(tasks.ContainsKey).Select(pid => tasks[pid])
                    .Select(p => p.EndDay + WorkPlanner.LinkLagDays(settings, t, p) + t.DelayDays).DefaultIfEmpty(t.Predecessors.Count == 0 ? 0 : int.MaxValue).Max();
                if (t.StartDay > earliest)
                {
                    E("ConstraintType", "4");
                    E("ConstraintDate", Date(t.Start, false));
                }
                else E("ConstraintType", "0"); // des que possible
            }
            if (t.ActualPercent.HasValue) E("PercentComplete", ((int)Math.Round(Math.Max(0, Math.Min(100, t.ActualPercent.Value)))).ToString(Inv));
            var notes = new StringBuilder();
            notes.Append("Montant HT : ").Append(t.Amount.ToString("N0", Fr)).Append(' ').Append(currency ?? string.Empty).Append(". ");
            if (t.Crews > 1) notes.Append("Équipes : ").Append(t.Crews).Append(". ");
            if (!string.IsNullOrWhiteSpace(t.Basis)) notes.Append("Durée : ").Append(t.Basis).Append(' ');
            if (t.SubTasks.Count > 0)
            {
                notes.Append("\nOuvrages (sous-tâches) :");
                foreach (PlanSubTask st in t.SubTasks)
                    notes.Append("\n- ").Append(st.Name).Append(" : ").Append(st.Quantity.ToString("N2", Fr)).Append(' ').Append(st.Unit.Symbol())
                         .Append(", du ").Append(st.Start.ToString("dd/MM/yyyy", Fr)).Append(" au ").Append(st.Finish.ToString("dd/MM/yyyy", Fr));
            }
            if (!string.IsNullOrWhiteSpace(t.Conflict)) notes.Append("\nAttention : ").Append(t.Conflict);
            E("Notes", notes.ToString().Trim());
            foreach (string pid in t.Predecessors)
            {
                if (!tasks.TryGetValue(pid, out PlanTask p)) continue;
                if (uids.TryGetValue(p.Id, out int puid)) Link(w, E, puid, WorkPlanner.LinkLagDays(settings, t, p) + t.DelayDays);
            }
            if (t.BaselineStart.HasValue && t.BaselineFinish.HasValue)
            {
                w.WriteStartElement("Baseline", Ns);
                E("Number", "0");
                E("Start", Date(t.BaselineStart.Value, false));
                E("Finish", Date(t.BaselineFinish.Value, true));
                w.WriteEndElement();
            }
            w.WriteEndElement();
        }
    }
}

using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using DanCI.BOQ.Core.Configuration;
using DanCI.BOQ.Core.Model;

namespace DanCI.BOQ.Core.Planning
{
    /// <summary>Effectif present un jour donne (entreprise ou equipe, metier, nombre de personnes).</summary>
    public sealed class DiaryCrew
    {
        [JsonPropertyName("entreprise")] public string Company { get; set; }
        [JsonPropertyName("metier")] public string Trade { get; set; }
        [JsonPropertyName("nombre")] public int Count { get; set; }
    }

    /// <summary>Une page du journal de chantier (0.136.0). Tout est saisi par l'utilisateur.</summary>
    public sealed class DiaryEntry
    {
        [JsonPropertyName("date")] public DateTime Date { get; set; }
        [JsonPropertyName("meteo")] public string Weather { get; set; }
        [JsonPropertyName("temperature")] public string Temperature { get; set; }
        /// <summary>Heures de travail perdues (intemperies, arret). Null : non renseigne.</summary>
        [JsonPropertyName("heuresPerdues")] public decimal? LostHours { get; set; }
        [JsonPropertyName("causeArret")] public string StopCause { get; set; }
        [JsonPropertyName("effectifs")] public List<DiaryCrew> Crews { get; set; } = new List<DiaryCrew>();
        [JsonPropertyName("materiel")] public string Equipment { get; set; }
        [JsonPropertyName("travauxRealises")] public string WorkDone { get; set; }
        [JsonPropertyName("livraisons")] public string Deliveries { get; set; }
        [JsonPropertyName("evenements")] public string Events { get; set; }
        [JsonPropertyName("visites")] public string Visitors { get; set; }
        [JsonPropertyName("instructions")] public string Instructions { get; set; }
        [JsonPropertyName("redacteur")] public string Author { get; set; }
        /// <summary>Visa : la page validee n'est plus modifiable.</summary>
        [JsonPropertyName("viseePar")] public string ValidatedBy { get; set; }
        [JsonPropertyName("viseeLe")] public DateTime? ValidatedOn { get; set; }

        [JsonIgnore] public bool IsValidated => !string.IsNullOrWhiteSpace(ValidatedBy) && ValidatedOn.HasValue;
        [JsonIgnore] public int Workforce => Crews?.Where(c => c != null).Sum(c => Math.Max(0, c.Count)) ?? 0;
    }

    public sealed class SiteDiary
    {
        [JsonPropertyName("schemaVersion")] public int SchemaVersion { get; set; } = 1;
        /// <summary>Heures de travail d'une journee, pour compter les journees perdues (8 par defaut, comme le planning).</summary>
        [JsonPropertyName("heuresParJour")] public decimal HoursPerDay { get; set; } = 8m;
        [JsonPropertyName("pages")] public List<DiaryEntry> Entries { get; set; } = new List<DiaryEntry>();

        public DiaryEntry On(DateTime date) => Entries?.FirstOrDefault(e => e.Date.Date == date.Date);
    }

    public static class SiteDiaryStore
    {
        public const string Suffix = "_DanCI_journal.json";

        public static string PathFor(string projectFilePath)
        {
            string stem = Path.GetFileName(projectFilePath ?? "projet");
            if (stem.EndsWith(ProjectFile.Extension, StringComparison.OrdinalIgnoreCase)) stem = stem.Substring(0, stem.Length - ProjectFile.Extension.Length);
            return Path.Combine(Path.GetDirectoryName(projectFilePath ?? string.Empty) ?? string.Empty, stem + Suffix);
        }

        /// <summary>Absent : journal vide. Illisible : null et un message.</summary>
        public static SiteDiary Load(string path, List<BoqIssue> issues)
        {
            if (string.IsNullOrEmpty(path) || !File.Exists(path)) return new SiteDiary();
            SiteDiary d = ConfigurationLoader.ReadText<SiteDiary>(File.ReadAllText(path), Path.GetFileName(path), issues);
            if (d != null)
            {
                d.Entries = d.Entries ?? new List<DiaryEntry>();
                foreach (DiaryEntry e in d.Entries) e.Crews = e.Crews ?? new List<DiaryCrew>();
                if (d.HoursPerDay <= 0m) d.HoursPerDay = 8m;
            }
            return d;
        }

        public static void Save(string path, SiteDiary diary)
        {
            if (diary == null) throw new ArgumentNullException(nameof(diary));
            diary.Entries = diary.Entries.OrderBy(e => e.Date).ToList();
            Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(path)));
            string temp = path + ".tmp";
            File.WriteAllText(temp, JsonSerializer.Serialize(diary, BoqJson.Options), new UTF8Encoding(false));
            if (File.Exists(path)) File.Replace(temp, path, null);
            else File.Move(temp, path);
        }
    }

    /// <summary>Resume du journal : jours renseignes, intemperies, effectifs.</summary>
    public sealed class DiarySummary
    {
        public int Pages { get; set; }
        public int ValidatedPages { get; set; }
        public decimal LostHours { get; set; }
        /// <summary>Journees perdues = heures perdues ÷ heures par jour.</summary>
        public decimal LostDays { get; set; }
        /// <summary>Jours avec un arret (heures perdues &gt; 0).</summary>
        public int StoppedDays { get; set; }
        public double AverageWorkforce { get; set; }
        public int PeakWorkforce { get; set; }
        public DateTime? PeakDate { get; set; }
        public DateTime? First { get; set; }
        public DateTime? Last { get; set; }
        /// <summary>Jours ouvres du planning (depuis le debut, jusqu'a la derniere page) sans page dans le journal.</summary>
        public List<DateTime> MissingDays { get; } = new List<DateTime>();
    }

    /// <summary>Operations du journal de chantier (0.136.0). Aucune valeur n'est supposee : tout vient des pages saisies.</summary>
    public static class SiteDiaryBook
    {
        public static readonly string[] WeatherChoices =
            { "Ensoleillé", "Nuageux", "Pluie faible", "Forte pluie", "Orage", "Vent fort", "Harmattan / poussière", "Chaleur forte" };

        /// <summary>Ouvre la page du jour (la cree vide si besoin) ; copie l'effectif de la page precedente si demande.</summary>
        public static DiaryEntry Open(SiteDiary diary, DateTime date, bool copyCrewsFromPrevious)
        {
            if (diary == null) throw new ArgumentNullException(nameof(diary));
            DiaryEntry e = diary.On(date);
            if (e != null) return e;
            e = new DiaryEntry { Date = date.Date };
            if (copyCrewsFromPrevious)
            {
                DiaryEntry prev = diary.Entries.Where(x => x.Date < date.Date).OrderByDescending(x => x.Date).FirstOrDefault();
                if (prev != null)
                    e.Crews = prev.Crews.Where(c => c != null).Select(c => new DiaryCrew { Company = c.Company, Trade = c.Trade, Count = c.Count }).ToList();
            }
            diary.Entries.Add(e);
            diary.Entries = diary.Entries.OrderBy(x => x.Date).ToList();
            return e;
        }

        /// <summary>Visa de la page (null si fait, sinon le motif du refus).</summary>
        public static string Validate(DiaryEntry e, string by, DateTime when)
        {
            if (e == null) return "Aucune page choisie.";
            if (e.IsValidated) return "Cette page est déjà visée.";
            if (string.IsNullOrWhiteSpace(by)) return "Indiquez le nom de la personne qui vise la page.";
            e.ValidatedBy = by.Trim();
            e.ValidatedOn = when;
            return null;
        }

        /// <summary>Supprime une page non visee (null si fait).</summary>
        public static string Delete(SiteDiary diary, DiaryEntry e)
        {
            if (diary == null || e == null) return "Aucune page choisie.";
            if (e.IsValidated) return "Une page visée ne peut pas être supprimée.";
            diary.Entries.Remove(e);
            return null;
        }

        public static DiarySummary Summarize(SiteDiary diary, WorkPlan plan = null)
        {
            var s = new DiarySummary();
            List<DiaryEntry> pages = (diary?.Entries ?? new List<DiaryEntry>()).OrderBy(e => e.Date).ToList();
            s.Pages = pages.Count;
            if (pages.Count == 0) return s;
            decimal hpd = diary.HoursPerDay > 0m ? diary.HoursPerDay : 8m;
            s.ValidatedPages = pages.Count(p => p.IsValidated);
            s.LostHours = pages.Sum(p => Math.Max(0m, p.LostHours ?? 0m));
            s.LostDays = Math.Round(s.LostHours / hpd, 2);
            s.StoppedDays = pages.Count(p => (p.LostHours ?? 0m) > 0m);
            List<DiaryEntry> withCrew = pages.Where(p => p.Workforce > 0).ToList();
            s.AverageWorkforce = withCrew.Count == 0 ? 0d : Math.Round(withCrew.Average(p => (double)p.Workforce), 1);
            DiaryEntry peak = withCrew.OrderByDescending(p => p.Workforce).ThenBy(p => p.Date).FirstOrDefault();
            s.PeakWorkforce = peak?.Workforce ?? 0;
            s.PeakDate = peak?.Date;
            s.First = pages.First().Date;
            s.Last = pages.Last().Date;
            if (plan != null && plan.StartDate != default(DateTime))
            {
                var have = new HashSet<DateTime>(pages.Select(p => p.Date.Date));
                var holidays = new HashSet<DateTime>((plan.Holidays ?? new List<DateTime>()).Select(h => h.Date));
                for (DateTime d = plan.StartDate.Date; d <= s.Last.Value; d = d.AddDays(1))
                {
                    bool working = d.DayOfWeek != DayOfWeek.Sunday && (plan.WorkingDaysPerWeek != 5 || d.DayOfWeek != DayOfWeek.Saturday) && !holidays.Contains(d);
                    if (working && !have.Contains(d)) s.MissingDays.Add(d);
                }
            }
            return s;
        }

        /// <summary>Taches du planning en cours ce jour (pour rappel ; rien n'est ecrit dans le journal).</summary>
        public static List<PlanTask> PlannedOn(WorkPlan plan, DateTime date) =>
            plan?.Tasks.Where(t => t.Start.Date <= date.Date && t.Finish.Date >= date.Date).OrderBy(t => t.Start).ToList() ?? new List<PlanTask>();
    }

    /// <summary>Demande d'export (PDF + Excel) du journal.</summary>
    public sealed class DiaryExportRequest
    {
        public string ProjectFilePath { get; set; }
        public string ProjectTitle { get; set; }
        public SiteDiary Diary { get; set; }
        public DiarySummary Summary { get; set; }
        /// <summary>Periode exportee (incluse) ; null = tout.</summary>
        public DateTime? From { get; set; }
        public DateTime? To { get; set; }

        public string FileStem
        {
            get
            {
                string stem = Path.GetFileName(ProjectFilePath ?? "projet");
                if (stem.EndsWith(ProjectFile.Extension, StringComparison.OrdinalIgnoreCase)) stem = stem.Substring(0, stem.Length - ProjectFile.Extension.Length);
                return stem + "_Journal_de_chantier";
            }
        }

        public IEnumerable<DiaryEntry> Pages => (Diary?.Entries ?? new List<DiaryEntry>())
            .Where(e => (!From.HasValue || e.Date.Date >= From.Value.Date) && (!To.HasValue || e.Date.Date <= To.Value.Date)).OrderBy(e => e.Date);
    }
}

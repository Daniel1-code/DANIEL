using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using DanCI.Studio.Common;

namespace DanCI.BimDoctor.Core
{
    /// <summary>Un diagnostic passe : note et valeur de chaque controle.</summary>
    public sealed class HistoryEntry
    {
        public DateTime Date { get; set; }
        public int? Score { get; set; }
        public int ElementCount { get; set; }
        public Dictionary<string, double?> Values { get; set; } = new Dictionary<string, double?>();
        public Dictionary<string, HealthStatus> Statuses { get; set; } = new Dictionary<string, HealthStatus>();

        public static HistoryEntry Of(HealthReport r)
        {
            var e = new HistoryEntry { Date = r.Date, Score = r.Score, ElementCount = r.ElementCount };
            foreach (HealthCheck c in r.Checks)
            {
                e.Values[c.Id] = c.Value;
                e.Statuses[c.Id] = c.Status;
            }
            return e;
        }
    }

    /// <summary>
    /// Historique des diagnostics d'une maquette, enregistre a cote d'elle :
    /// « &lt;maquette&gt;_DanCI_bimdoctor/historique.json ». Sert a voir si la maquette s'ameliore.
    /// </summary>
    public sealed class HealthHistory
    {
        public const int MaxEntries = 200;

        public List<HistoryEntry> Entries { get; set; } = new List<HistoryEntry>();

        /// <summary>Dossier d'historique d'une maquette (null pour une maquette non enregistree).</summary>
        public static string FolderFor(string modelPath)
        {
            if (string.IsNullOrWhiteSpace(modelPath) || !Path.IsPathRooted(modelPath)) return null;
            return Path.Combine(Path.GetDirectoryName(modelPath), Path.GetFileNameWithoutExtension(modelPath) + "_DanCI_bimdoctor");
        }

        public static string PathFor(string modelPath)
        {
            string folder = FolderFor(modelPath);
            return folder == null ? null : Path.Combine(folder, "historique.json");
        }

        public static HealthHistory Load(string path, List<string> problems = null)
        {
            if (path == null || !File.Exists(path)) return new HealthHistory();
            HealthHistory h = StudioJson.Read<HealthHistory>(path, problems) ?? new HealthHistory();
            h.Entries = (h.Entries ?? new List<HistoryEntry>()).Where(e => e != null).OrderBy(e => e.Date).ToList();
            return h;
        }

        public void Add(HealthReport r)
        {
            Entries.Add(HistoryEntry.Of(r));
            Entries = Entries.OrderBy(e => e.Date).ToList();
            if (Entries.Count > MaxEntries) Entries.RemoveRange(0, Entries.Count - MaxEntries);
        }

        public void Save(string path)
        {
            if (path == null) throw new InvalidOperationException("Maquette non enregistrée : historique impossible.");
            StudioJson.Write(path, this);
        }

        /// <summary>Diagnostic precedent (avant la date donnee), ou null.</summary>
        public HistoryEntry Before(DateTime date) => Entries.Where(e => e.Date < date).OrderByDescending(e => e.Date).FirstOrDefault();
    }

    /// <summary>Mise en texte des resultats dans la langue choisie.</summary>
    public static class HealthText
    {
        public static string Render(LocalText t, Localizer tr)
        {
            if (t == null) return string.Empty;
            object[] args = (t.Args ?? new object[0]).Select(a => a is LocalText inner ? Render(inner, tr) : a).ToArray();
            return tr.T(t.Key, args);
        }

        public static string Title(string id, Localizer tr) => tr.T("bd.check." + id + ".title");
        public static string Why(string id, Localizer tr) => tr.T("bd.check." + id + ".why");
        public static string Fix(string id, Localizer tr) => tr.T("bd.check." + id + ".fix");
        public static string Theme(string theme, Localizer tr) => tr.T("bd.theme." + theme);
        public static string Status(HealthStatus s, Localizer tr) => tr.T("bd.status." + s.ToString().ToLowerInvariant());
        public static string Verdict(HealthReport r, Localizer tr) => r.Verdict == null ? tr.T("bd.verdict.none") : tr.T("bd.verdict." + r.Verdict);

        public static string Thresholds(CheckThreshold t, Localizer tr)
        {
            if (t == null || !t.Enabled) return string.Empty;
            string F(double? v) => v.HasValue ? v.Value.ToString("0.##", tr.Culture) : "—";
            return tr.T("bd.thresholds", F(t.Warn), F(t.Fail), t.Weight);
        }

        /// <summary>Evolution d'une valeur depuis le diagnostic precedent : « +3 », « −12 », « = ».</summary>
        public static string Trend(double? before, double? now, Localizer tr)
        {
            if (!before.HasValue || !now.HasValue) return string.Empty;
            double d = Math.Round(now.Value - before.Value, 2);
            return d == 0 ? "=" : (d > 0 ? "+" : "−") + Math.Abs(d).ToString("0.##", tr.Culture);
        }
    }
}

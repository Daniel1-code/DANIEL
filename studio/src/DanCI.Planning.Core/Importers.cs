using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Xml.Linq;
using DanCI.Studio.Common;

namespace DanCI.Planning.Core
{
    /// <summary>
    /// Lecture d'un planning. Aucun reseau, aucun logiciel de planning necessaire : le fichier est lu tel quel.
    /// Une tache sans date reste sans date (signalee), une ligne illisible est ignoree (signalee) : rien n'est devine.
    /// </summary>
    public static class PlanImporter
    {
        private static readonly CultureInfo Inv = CultureInfo.InvariantCulture;

        public static ImportResult ReadFile(string path)
        {
            if (!File.Exists(path)) throw new FileNotFoundException("Planning introuvable.", path);
            string ext = Path.GetExtension(path).ToLowerInvariant();
            byte[] bytes = File.ReadAllBytes(path);
            ImportResult r;
            switch (ext)
            {
                case ".xer":
                    r = ReadXer(Decode(bytes));
                    break;
                case ".xml":
                    using (var s = new MemoryStream(bytes)) r = ReadMsProjectXml(s);
                    break;
                case ".csv":
                case ".txt":
                    r = ReadCsv(Decode(bytes));
                    break;
                default:
                    throw new NotSupportedException("format");
            }
            r.Schedule.SourceFile = Path.GetFileName(path);
            return r;
        }

        /// <summary>UTF-8 si le fichier est valide en UTF-8, sinon Windows-1252 (exports P6 et Excel courants).</summary>
        public static string Decode(byte[] bytes)
        {
            try
            {
                return new UTF8Encoding(false, true).GetString(bytes).TrimStart('﻿');
            }
            catch (DecoderFallbackException)
            {
                Encoding.RegisterProvider(CodePagesEncodingProvider.Instance);
                return Encoding.GetEncoding(1252).GetString(bytes);
            }
        }

        // ------------------------------------------------------------------ Primavera P6 (.xer)

        /// <summary>
        /// Fichier XER de Primavera P6 (texte, tabulations) : tables %T, champs %F, lignes %R.
        /// Lus : PROJECT (date d'avancement last_recalc_date), PROJWBS (organigramme), TASK (activites).
        /// Les colonnes sont reperees par leur nom : l'ordre peut varier selon la version de P6.
        /// </summary>
        public static ImportResult ReadXer(string text)
        {
            var r = new ImportResult { Schedule = new PlanSchedule { Format = PlanFormat.PrimaveraXer } };
            var tables = new Dictionary<string, List<Dictionary<string, string>>>(StringComparer.OrdinalIgnoreCase);
            string table = null;
            string[] fields = null;
            foreach (string raw in (text ?? string.Empty).Split('\n'))
            {
                string line = raw.TrimEnd('\r');
                if (line.StartsWith("%T\t", StringComparison.Ordinal))
                {
                    table = line.Substring(3).Trim();
                    fields = null;
                    if (!tables.ContainsKey(table)) tables[table] = new List<Dictionary<string, string>>();
                }
                else if (line.StartsWith("%F\t", StringComparison.Ordinal))
                {
                    fields = line.Substring(3).Split('\t').Select(f => f.Trim()).ToArray();
                }
                else if (line.StartsWith("%R\t", StringComparison.Ordinal) && table != null && fields != null)
                {
                    string[] values = line.Substring(3).Split('\t');
                    var row = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
                    for (int i = 0; i < fields.Length; i++) row[fields[i]] = i < values.Length ? values[i] : null;
                    tables[table].Add(row);
                }
            }
            if (!tables.TryGetValue("TASK", out List<Dictionary<string, string>> tasks) || tasks.Count == 0)
            {
                r.Problems.Add(new LocalText("plan.import.xer_no_task"));
                return r;
            }
            if (tables.TryGetValue("PROJECT", out var projects) && projects.Count > 0)
            {
                r.Schedule.ProjectName = Get(projects[0], "proj_short_name");
                r.Schedule.StatusDate = XerDate(Get(projects[0], "last_recalc_date"));
            }
            var wbs = new Dictionary<string, (string Name, string Parent)>(StringComparer.Ordinal);
            if (tables.TryGetValue("PROJWBS", out var wbsRows))
                foreach (var w in wbsRows)
                {
                    string id = Get(w, "wbs_id");
                    if (id != null) wbs[id] = (Get(w, "wbs_name"), Get(w, "parent_wbs_id"));
                }
            string WbsPath(string id)
            {
                var parts = new List<string>();
                var seen = new HashSet<string>();
                // Le noeud racine de l'organigramme porte le nom du projet : il n'est pas repete.
                while (id != null && wbs.TryGetValue(id, out var node) && seen.Add(id) && wbs.ContainsKey(node.Parent ?? string.Empty))
                {
                    parts.Insert(0, node.Name);
                    id = node.Parent;
                }
                return parts.Count == 0 ? null : string.Join(" / ", parts);
            }
            int rowNo = 0;
            foreach (var t in tasks)
            {
                rowNo++;
                string code = Get(t, "task_code");
                if (string.IsNullOrWhiteSpace(code))
                {
                    r.Problems.Add(new LocalText("plan.import.row_no_code", rowNo));
                    continue;
                }
                string type = Get(t, "task_type") ?? string.Empty;
                // Les taches « niveau d'effort » et « recapitulatif WBS » ne portent pas de travaux a montrer en 4D.
                if (type == "TT_LOE" || type == "TT_WBS") continue;
                var a = new PlanActivity
                {
                    Code = code.Trim(),
                    Name = Get(t, "task_name"),
                    Wbs = WbsPath(Get(t, "wbs_id")),
                    Start = XerDate(Get(t, "target_start_date")) ?? XerDate(Get(t, "early_start_date")),
                    Finish = XerDate(Get(t, "target_end_date")) ?? XerDate(Get(t, "early_end_date")),
                    ActualStart = XerDate(Get(t, "act_start_date")),
                    ActualFinish = XerDate(Get(t, "act_end_date")),
                    PercentComplete = Number(Get(t, "phys_complete_pct")),
                    IsMilestone = type == "TT_Mile" || type == "TT_FinMile"
                };
                if (Get(t, "status_code") == "TK_Complete" && !a.PercentComplete.HasValue) a.PercentComplete = 100;
                Add(r, a);
            }
            return r;
        }

        private static string Get(Dictionary<string, string> row, string field) =>
            row.TryGetValue(field, out string v) && !string.IsNullOrWhiteSpace(v) ? v.Trim() : null;

        private static DateTime? XerDate(string s)
        {
            if (string.IsNullOrWhiteSpace(s)) return null;
            string[] formats = { "yyyy-MM-dd HH:mm", "yyyy-MM-dd HH:mm:ss", "yyyy-MM-dd" };
            return DateTime.TryParseExact(s.Trim(), formats, Inv, DateTimeStyles.None, out DateTime d) ? d : (DateTime?)null;
        }

        private static double? Number(string s) =>
            double.TryParse((s ?? string.Empty).Trim().Replace(',', '.'), NumberStyles.Float, Inv, out double v) ? Math.Max(0, Math.Min(100, v)) : (double?)null;

        // ------------------------------------------------------------------ MS Project XML (MSPDI)

        /// <summary>
        /// Fichier XML de Microsoft Project (MSPDI) : celui que MS Project enregistre en « XML » et que
        /// Primavera P6 exporte (« Microsoft Project XML »). Les taches recapitulatives sont ignorees (seules
        /// les taches de travaux portent des elements) ; leur nom sert de chemin d'organigramme.
        /// </summary>
        public static ImportResult ReadMsProjectXml(Stream stream)
        {
            var r = new ImportResult { Schedule = new PlanSchedule { Format = PlanFormat.MsProjectXml } };
            XDocument doc = XDocument.Load(stream);
            XElement root = doc.Root;
            if (root == null || root.Name.LocalName != "Project")
            {
                r.Problems.Add(new LocalText("plan.import.xml_not_project"));
                return r;
            }
            XNamespace ns = root.Name.Namespace;
            string V(XElement e, string name) => e.Element(ns + name)?.Value?.Trim();
            r.Schedule.ProjectName = V(root, "Title") ?? V(root, "Name");
            r.Schedule.StatusDate = XmlDate(V(root, "StatusDate"));
            var outline = new List<string>();
            int line = 0;
            foreach (XElement t in root.Element(ns + "Tasks")?.Elements(ns + "Task") ?? Enumerable.Empty<XElement>())
            {
                line++;
                if (V(t, "IsNull") == "1") continue;
                int level = int.TryParse(V(t, "OutlineLevel"), out int l) ? l : 1;
                string name = V(t, "Name");
                if (level <= 0) continue; // tache 0 : recapitulatif du projet
                while (outline.Count >= level) outline.RemoveAt(outline.Count - 1);
                if (V(t, "Summary") == "1")
                {
                    while (outline.Count < level - 1) outline.Add(string.Empty);
                    outline.Add(name);
                    continue;
                }
                string code = V(t, "WBS");
                string uid = V(t, "UID");
                // Code : le code de l'organigramme s'il est unique dans le fichier, sinon l'UID (toujours unique).
                if (string.IsNullOrWhiteSpace(uid) && string.IsNullOrWhiteSpace(code))
                {
                    r.Problems.Add(new LocalText("plan.import.row_no_code", line));
                    continue;
                }
                var a = new PlanActivity
                {
                    Code = !string.IsNullOrWhiteSpace(code) ? code : uid,
                    Name = name,
                    Wbs = string.Join(" / ", outline.Where(x => !string.IsNullOrWhiteSpace(x))),
                    Start = XmlDate(V(t, "Start")),
                    Finish = XmlDate(V(t, "Finish")),
                    ActualStart = XmlDate(V(t, "ActualStart")),
                    ActualFinish = XmlDate(V(t, "ActualFinish")),
                    PercentComplete = Number(V(t, "PercentComplete")),
                    IsMilestone = V(t, "Milestone") == "1"
                };
                if (string.IsNullOrWhiteSpace(a.Wbs)) a.Wbs = null;
                if (r.Schedule.Find(a.Code) != null && !string.IsNullOrWhiteSpace(uid)) a.Code = uid;
                Add(r, a);
            }
            if (r.Schedule.Activities.Count == 0) r.Problems.Add(new LocalText("plan.import.empty"));
            return r;
        }

        private static DateTime? XmlDate(string s) =>
            !string.IsNullOrWhiteSpace(s) && DateTime.TryParse(s, Inv, DateTimeStyles.None, out DateTime d) ? d : (DateTime?)null;

        // ------------------------------------------------------------------ CSV

        /// <summary>Colonnes reconnues (premiere ligne), en francais ou en anglais. Separateur ; , ou tabulation.</summary>
        public static readonly IReadOnlyDictionary<string, string[]> CsvColumns = new Dictionary<string, string[]>
        {
            ["code"] = new[] { "code", "id", "activity id", "task id", "tache", "tâche" },
            ["name"] = new[] { "nom", "name", "libelle", "libellé", "designation", "désignation", "activity name", "task name" },
            ["wbs"] = new[] { "wbs", "lot", "organigramme" },
            ["start"] = new[] { "debut", "début", "start", "date debut", "date début", "start date" },
            ["finish"] = new[] { "fin", "finish", "end", "date fin", "finish date", "end date" },
            ["actual_start"] = new[] { "debut reel", "début réel", "actual start" },
            ["actual_finish"] = new[] { "fin reelle", "fin réelle", "actual finish" },
            ["percent"] = new[] { "avancement", "%", "percent complete", "% complete", "progress" }
        };

        public static ImportResult ReadCsv(string text)
        {
            var r = new ImportResult { Schedule = new PlanSchedule { Format = PlanFormat.Csv } };
            string[] lines = (text ?? string.Empty).Replace("\r\n", "\n").Split('\n').Where(l => l.Trim().Length > 0).ToArray();
            if (lines.Length == 0)
            {
                r.Problems.Add(new LocalText("plan.import.empty"));
                return r;
            }
            char sep = new[] { ';', '\t', ',' }.OrderByDescending(c => lines[0].Count(x => x == c)).First();
            string[] head = SplitCsv(lines[0], sep).Select(h => h.Trim().ToLowerInvariant()).ToArray();
            var col = new Dictionary<string, int>();
            foreach (var kv in CsvColumns)
            {
                int i = Array.FindIndex(head, h => kv.Value.Contains(h));
                if (i >= 0) col[kv.Key] = i;
            }
            if (!col.ContainsKey("code") || !col.ContainsKey("start") || !col.ContainsKey("finish"))
            {
                r.Problems.Add(new LocalText("plan.import.csv_columns"));
                return r;
            }
            for (int n = 1; n < lines.Length; n++)
            {
                string[] v = SplitCsv(lines[n], sep);
                string C(string key) => col.TryGetValue(key, out int i) && i < v.Length && !string.IsNullOrWhiteSpace(v[i]) ? v[i].Trim() : null;
                string code = C("code");
                if (code == null)
                {
                    r.Problems.Add(new LocalText("plan.import.row_no_code", n + 1));
                    continue;
                }
                var a = new PlanActivity
                {
                    Code = code,
                    Name = C("name"),
                    Wbs = C("wbs"),
                    Start = CsvDate(C("start")),
                    Finish = CsvDate(C("finish")),
                    ActualStart = CsvDate(C("actual_start")),
                    ActualFinish = CsvDate(C("actual_finish")),
                    PercentComplete = Number((C("percent") ?? string.Empty).Replace("%", string.Empty))
                };
                if (C("start") != null && !a.Start.HasValue || C("finish") != null && !a.Finish.HasValue)
                    r.Problems.Add(new LocalText("plan.import.bad_date", n + 1, code));
                a.IsMilestone = a.Start.HasValue && a.Start == a.Finish;
                Add(r, a);
            }
            return r;
        }

        /// <summary>Dates du CSV : jj/mm/aaaa (usage francais), aaaa-mm-jj, avec ou sans heure. Le format mm/jj n'est pas devine.</summary>
        public static DateTime? CsvDate(string s)
        {
            if (string.IsNullOrWhiteSpace(s)) return null;
            string[] formats = { "dd/MM/yyyy", "d/M/yyyy", "dd/MM/yyyy HH:mm", "dd.MM.yyyy", "dd-MM-yyyy", "yyyy-MM-dd", "yyyy-MM-dd HH:mm", "yyyy-MM-ddTHH:mm:ss" };
            return DateTime.TryParseExact(s.Trim(), formats, Inv, DateTimeStyles.None, out DateTime d) ? d : (DateTime?)null;
        }

        private static string[] SplitCsv(string line, char sep)
        {
            var cells = new List<string>();
            var cur = new StringBuilder();
            bool quoted = false;
            for (int i = 0; i < line.Length; i++)
            {
                char c = line[i];
                if (quoted)
                {
                    if (c == '"' && i + 1 < line.Length && line[i + 1] == '"') { cur.Append('"'); i++; }
                    else if (c == '"') quoted = false;
                    else cur.Append(c);
                }
                else if (c == '"') quoted = true;
                else if (c == sep) { cells.Add(cur.ToString()); cur.Clear(); }
                else cur.Append(c);
            }
            cells.Add(cur.ToString());
            return cells.ToArray();
        }

        // ------------------------------------------------------------------ commun

        private static void Add(ImportResult r, PlanActivity a)
        {
            if (r.Schedule.Find(a.Code) != null)
            {
                r.Problems.Add(new LocalText("plan.import.duplicate", a.Code));
                return;
            }
            if (!a.HasDates) r.Problems.Add(new LocalText("plan.import.no_dates", a.Code));
            else if (a.Finish < a.Start) r.Problems.Add(new LocalText("plan.import.finish_before_start", a.Code));
            r.Schedule.Activities.Add(a);
        }
    }
}

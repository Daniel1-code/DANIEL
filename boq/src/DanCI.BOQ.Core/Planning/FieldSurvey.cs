using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using DanCI.BOQ.Core.Model;

namespace DanCI.BOQ.Core.Planning
{
    // =====================================================================================================
    // 0.234.0 : SUIVI TERRAIN MOBILE.
    //  1. DanCI prepare une page autonome (un fichier .html) : taches du planning, niveau par niveau, et leurs
    //     elements. Elle s'ouvre sur un telephone, sans internet, sans application a installer.
    //  2. Sur le chantier, le conducteur de travaux coche ce qui est realise / en cours, ajoute une note et des
    //     photos ; la page garde tout dans le telephone, puis cree un fichier de retour (.json) a envoyer.
    //  3. Dans DanCI, « Importer un releve terrain » applique ce retour au suivi (memes donnees que les marques
    //     faites depuis la selection Revit). Le modele Revit n'est jamais modifie.
    // =====================================================================================================

    /// <summary>Element a relever (cle du suivi et libelle lisible sur le telephone).</summary>
    public sealed class FieldElement
    {
        [JsonPropertyName("k")] public string Key { get; set; }
        [JsonPropertyName("t")] public string Label { get; set; }
    }

    /// <summary>Ouvrage d'une tache (sous-tache) et ses elements (index dans la liste des elements).</summary>
    public sealed class FieldGroup
    {
        [JsonPropertyName("nom")] public string Name { get; set; }
        [JsonPropertyName("el")] public List<int> Elements { get; set; } = new List<int>();
    }

    /// <summary>Tache du planning telle qu'affichee sur le telephone.</summary>
    public sealed class FieldTask
    {
        [JsonPropertyName("id")] public string Id { get; set; }
        [JsonPropertyName("nom")] public string Name { get; set; }
        /// <summary>Index du niveau (-1 : installation et lots generaux).</summary>
        [JsonPropertyName("niv")] public int Level { get; set; }
        [JsonPropertyName("lot")] public string Lot { get; set; }
        [JsonPropertyName("lotNom")] public string LotName { get; set; }
        [JsonPropertyName("debut")] public string Start { get; set; }
        [JsonPropertyName("fin")] public string Finish { get; set; }
        /// <summary>Avancement prevu a la date d'etat (%).</summary>
        [JsonPropertyName("prevu")] public double Planned { get; set; }
        /// <summary>Avancement saisi pour la tache entiere (taches sans element) ; null = non renseigne.</summary>
        [JsonPropertyName("pct")] public double? Percent { get; set; }
        [JsonPropertyName("critique")] public bool Critical { get; set; }
        [JsonPropertyName("groupes")] public List<FieldGroup> Groups { get; set; } = new List<FieldGroup>();
    }

    public sealed class FieldLevel
    {
        [JsonPropertyName("n")] public string Name { get; set; }
        [JsonPropertyName("l")] public string Label { get; set; }
    }

    /// <summary>Releve deja connu d'un element (pour que la page parte de l'etat actuel du suivi).</summary>
    public sealed class FieldMark
    {
        [JsonPropertyName("e")] public string State { get; set; }
        [JsonPropertyName("p")] public double? Percent { get; set; }
        [JsonPropertyName("d")] public string Date { get; set; }
    }

    /// <summary>Contenu de la page du telephone.</summary>
    public sealed class FieldPackage
    {
        public const string FormatName = "danci-releve-terrain-page";

        [JsonPropertyName("format")] public string Format { get; set; } = FormatName;
        [JsonPropertyName("version")] public int Version { get; set; } = 1;
        [JsonPropertyName("projet")] public string Project { get; set; }
        [JsonPropertyName("cle")] public string ProjectKey { get; set; }
        [JsonPropertyName("prepareLe")] public string PreparedOn { get; set; }
        [JsonPropertyName("dateEtat")] public string StatusDate { get; set; }
        [JsonPropertyName("logiciel")] public string Software { get; set; }
        [JsonPropertyName("niveaux")] public List<FieldLevel> Levels { get; set; } = new List<FieldLevel>();
        [JsonPropertyName("taches")] public List<FieldTask> Tasks { get; set; } = new List<FieldTask>();
        [JsonPropertyName("elements")] public List<FieldElement> Elements { get; set; } = new List<FieldElement>();
        [JsonPropertyName("etat")] public Dictionary<string, FieldMark> Marks { get; set; } = new Dictionary<string, FieldMark>(StringComparer.Ordinal);
    }

    /// <summary>Releve d'un element dans le fichier de retour.</summary>
    public sealed class FieldReturnMark
    {
        /// <summary>« R » realise, « C » en cours, « N » non commence (efface le releve).</summary>
        [JsonPropertyName("e")] public string State { get; set; }
        [JsonPropertyName("p")] public double? Percent { get; set; }
    }

    /// <summary>Note et avancement d'une tache dans le fichier de retour.</summary>
    public sealed class FieldReturnTask
    {
        [JsonPropertyName("note")] public string Note { get; set; }
        /// <summary>Avancement de la tache entiere (taches sans element), 0..100 ; null = inchange.</summary>
        [JsonPropertyName("pct")] public double? Percent { get; set; }
    }

    /// <summary>Photo prise sur le chantier (JPEG en base 64).</summary>
    public sealed class FieldPhoto
    {
        [JsonPropertyName("tache")] public string Task { get; set; }
        [JsonPropertyName("nom")] public string Name { get; set; }
        [JsonPropertyName("data")] public string Data { get; set; }
    }

    /// <summary>Fichier de retour cree par le telephone.</summary>
    public sealed class FieldReturn
    {
        public const string FormatName = "danci-releve-terrain";

        [JsonPropertyName("format")] public string Format { get; set; }
        [JsonPropertyName("version")] public int Version { get; set; }
        [JsonPropertyName("projet")] public string Project { get; set; }
        [JsonPropertyName("cle")] public string ProjectKey { get; set; }
        [JsonPropertyName("releveur")] public string Surveyor { get; set; }
        /// <summary>Date du constat sur le chantier (aaaa-mm-jj).</summary>
        [JsonPropertyName("date")] public string Date { get; set; }
        [JsonPropertyName("envoyeLe")] public string SentAt { get; set; }
        [JsonPropertyName("elements")] public Dictionary<string, FieldReturnMark> Elements { get; set; } = new Dictionary<string, FieldReturnMark>(StringComparer.Ordinal);
        [JsonPropertyName("taches")] public Dictionary<string, FieldReturnTask> Tasks { get; set; } = new Dictionary<string, FieldReturnTask>(StringComparer.Ordinal);
        [JsonPropertyName("photos")] public List<FieldPhoto> Photos { get; set; } = new List<FieldPhoto>();

        [JsonIgnore] public DateTime SurveyDate { get; set; }
    }

    /// <summary>Bilan de l'import d'un releve.</summary>
    public sealed class FieldImportResult
    {
        public int Done { get; set; }
        public int InProgress { get; set; }
        public int Cleared { get; set; }
        /// <summary>Elements absents du planning actuel (modele modifie depuis la preparation) : ignores.</summary>
        public int Unknown { get; set; }
        /// <summary>Elements deja releves a une date plus recente dans DanCI : releve du telephone ignore.</summary>
        public int Older { get; set; }
        /// <summary>Avancements de taches entieres appliques.</summary>
        public int TaskPercents { get; set; }
        public int UnknownTasks { get; set; }
        public List<(string TaskId, string Note)> Notes { get; } = new List<(string, string)>();
        public List<string> Warnings { get; } = new List<string>();
        public int Applied => Done + InProgress + Cleared;
    }

    public static class FieldSurvey
    {
        private static readonly JsonSerializerOptions Options = new JsonSerializerOptions
        {
            DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
            Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping
        };

        private const string Iso = "yyyy-MM-dd";

        /// <summary>Cle courte du projet (pour reconnaitre un retour d'un autre projet). Meme nom = meme cle.</summary>
        public static string ProjectKey(string projectName)
        {
            string n = (projectName ?? string.Empty).Trim().ToUpperInvariant();
            using (SHA256 sha = SHA256.Create())
            {
                byte[] h = sha.ComputeHash(Encoding.UTF8.GetBytes(n));
                return string.Concat(h.Take(6).Select(b => b.ToString("x2")));
            }
        }

        /// <summary>
        /// Contenu de la page : les taches du planning, niveau par niveau (installation d'abord), dans l'ordre du
        /// chantier, avec leurs ouvrages et leurs elements. Les releves deja faits sont repris.
        /// </summary>
        public static FieldPackage Build(WorkPlan plan, BoqResult boq, SiteProgressData data, DateTime statusDate, string projectName,
                                         IReadOnlyDictionary<string, double> elevationsM = null, IReadOnlyDictionary<string, double> taskProgress = null,
                                         string software = null)
        {
            if (plan == null || plan.Tasks.Count == 0) throw new InvalidOperationException("Aucun planning : lancez l'analyse pour obtenir les tâches à relever.");
            var fr = CultureInfo.GetCultureInfo("fr-FR");
            var pkg = new FieldPackage
            {
                Project = string.IsNullOrWhiteSpace(projectName) ? "Projet" : projectName.Trim(),
                PreparedOn = DateTime.Today.ToString(Iso, CultureInfo.InvariantCulture),
                StatusDate = statusDate.ToString(Iso, CultureInfo.InvariantCulture),
                Software = software
            };
            pkg.ProjectKey = ProjectKey(pkg.Project);

            // Libelles des elements : categorie et type Revit (premiere ligne du BOQ qui les compte).
            var info = new Dictionary<ElementRef, ElementQuantity>();
            if (boq != null)
            {
                foreach (BoqLine line in boq.AllLines)
                    foreach (LineContribution c in line.Contributions)
                    {
                        ElementRef r = ElementRef.Of(c.Element);
                        if (!info.ContainsKey(r)) info[r] = c.Element;
                    }
            }

            List<PlanLevel> levels = PlanLevels.Build(plan, elevationsM);
            foreach (PlanLevel l in levels) pkg.Levels.Add(new FieldLevel { Name = l.Name, Label = "Niveau " + l.Number + " — " + l.Label });

            var elementIndex = new Dictionary<ElementRef, int>();
            int IndexOf(ElementRef r)
            {
                if (elementIndex.TryGetValue(r, out int i)) return i;
                i = pkg.Elements.Count;
                elementIndex[r] = i;
                pkg.Elements.Add(new FieldElement { Key = SiteProgressData.Key(r), Label = Label(r, info) });
                return i;
            }

            // Avancement prevu a la date d'etat : le meme calcul que l'onglet Suivi.
            TrackingReport tracking = boq != null ? SiteTracking.Build(plan, boq, data ?? new SiteProgressData(), statusDate) : null;
            int LevelRank(PlanTask t)
            {
                string lv = PlanLevels.LevelOf(plan, t);
                int i = levels.FindIndex(x => x.Name == lv);
                return i < 0 ? (t.Lot == "00" ? -1 : 999) : i;
            }

            foreach (PlanTask t in plan.Tasks.OrderBy(LevelRank).ThenBy(t => t.StartDay).ThenBy(t => t.Lot, StringComparer.Ordinal))
            {
                int rank = LevelRank(t);
                var ft = new FieldTask
                {
                    Id = t.Id,
                    Name = t.Name,
                    Level = rank >= 0 && rank < levels.Count ? rank : -1,
                    Lot = t.Lot,
                    LotName = t.LotDesignation,
                    Start = t.Start.ToString(Iso, CultureInfo.InvariantCulture),
                    Finish = t.Finish.ToString(Iso, CultureInfo.InvariantCulture),
                    Planned = tracking != null && tracking.TaskPlannedPercent.TryGetValue(t.Id, out double pp) ? Math.Round(pp, 0) : 0,
                    Critical = t.IsCritical,
                    Percent = taskProgress != null && taskProgress.TryGetValue(t.Id, out double p) ? p : (double?)null
                };
                var seen = new HashSet<ElementRef>();
                foreach (PlanSubTask s in t.SubTasks.OrderBy(s => s.Phase).ThenBy(s => s.StartDay))
                {
                    var g = new FieldGroup { Name = s.Name };
                    foreach (ElementRef r in s.Elements.Where(seen.Add)) g.Elements.Add(IndexOf(r));
                    if (g.Elements.Count > 0) ft.Groups.Add(g);
                }
                var rest = new FieldGroup { Name = ft.Groups.Count == 0 ? "Éléments" : "Autres éléments" };
                foreach (ElementRef r in t.Elements.Where(seen.Add)) rest.Elements.Add(IndexOf(r));
                if (rest.Elements.Count > 0) ft.Groups.Add(rest);
                pkg.Tasks.Add(ft);
            }

            if (data?.Elements != null)
            {
                var keys = new HashSet<string>(pkg.Elements.Select(e => e.Key), StringComparer.Ordinal);
                foreach (var kv in data.Elements.Where(kv => keys.Contains(kv.Key) && kv.Value != null && kv.Value.Kind != ElementProgressState.NotStarted))
                    pkg.Marks[kv.Key] = new FieldMark { State = kv.Value.State, Percent = kv.Value.Percent, Date = kv.Value.Date.ToString(Iso, CultureInfo.InvariantCulture) };
            }
            return pkg;
        }

        /// <summary>« Poteaux — Poteau béton 30x30 — n° 123456 ».</summary>
        private static string Label(ElementRef r, Dictionary<ElementRef, ElementQuantity> info)
        {
            string id = "n° " + r.ElementId.ToString(CultureInfo.InvariantCulture) + (r.IsLinked ? " (lien)" : string.Empty);
            if (!info.TryGetValue(r, out ElementQuantity q)) return "Élément " + id;
            string cat = string.IsNullOrWhiteSpace(q.CategoryLabel) ? q.Category : q.CategoryLabel;
            string type = string.IsNullOrWhiteSpace(q.TypeName) ? q.Family : q.TypeName;
            var parts = new[] { cat, type }.Where(s => !string.IsNullOrWhiteSpace(s)).Distinct().ToList();
            parts.Add(id);
            return string.Join(" — ", parts);
        }

        public static string ToJson(FieldPackage package) => JsonSerializer.Serialize(package, Options);

        /// <summary>Lit un fichier de retour. Null (et un probleme en francais) s'il n'est pas lisible.</summary>
        public static FieldReturn Read(string json, List<string> problems)
        {
            FieldReturn r;
            try
            {
                r = JsonSerializer.Deserialize<FieldReturn>(json ?? string.Empty, Options);
            }
            catch (JsonException ex)
            {
                problems.Add("Ce fichier n'est pas un relevé terrain DanCI lisible (" + ex.Message + ").");
                return null;
            }
            if (r == null || r.Format != FieldReturn.FormatName)
            {
                problems.Add("Ce fichier n'est pas un relevé terrain DanCI (il doit être créé par la page « Relevé terrain » du téléphone).");
                return null;
            }
            if (r.Version > 1) problems.Add("Relevé créé par une version plus récente de la page : seuls les champs connus sont lus.");
            if (!DateTime.TryParseExact(r.Date ?? string.Empty, Iso, CultureInfo.InvariantCulture, DateTimeStyles.None, out DateTime d))
            {
                problems.Add("Date du relevé illisible (« " + r.Date + " ») : la date d'aujourd'hui est prise.");
                d = DateTime.Today;
            }
            if (d > DateTime.Today.AddDays(1)) problems.Add("Date du relevé dans le futur (" + d.ToString("dd/MM/yyyy", CultureInfo.GetCultureInfo("fr-FR")) + ") : vérifiez la date du téléphone.");
            r.SurveyDate = d.Date;
            if (r.Elements == null) r.Elements = new Dictionary<string, FieldReturnMark>(StringComparer.Ordinal);
            if (r.Tasks == null) r.Tasks = new Dictionary<string, FieldReturnTask>(StringComparer.Ordinal);
            if (r.Photos == null) r.Photos = new List<FieldPhoto>();
            return r;
        }

        /// <summary>
        /// Applique un releve au suivi. Regles : seuls les elements et taches du planning actuel comptent ; un element
        /// deja releve dans DanCI a une date plus recente que le releve du telephone garde son releve.
        /// </summary>
        public static FieldImportResult Apply(FieldReturn r, WorkPlan plan, SiteProgressData data, IDictionary<string, double> taskProgress, string currentProjectName)
        {
            var result = new FieldImportResult();
            if (r == null) return result;
            if (data.Elements == null) data.Elements = new Dictionary<string, ElementProgressMark>(StringComparer.Ordinal);
            var fr = CultureInfo.GetCultureInfo("fr-FR");
            if (!string.IsNullOrEmpty(r.ProjectKey) && r.ProjectKey != ProjectKey(currentProjectName))
                result.Warnings.Add("Ce relevé a été préparé pour le projet « " + r.Project + " », pas pour « " + currentProjectName + " » : seuls les éléments qui existent dans ce projet sont pris.");

            var known = new Dictionary<string, ElementRef>(StringComparer.Ordinal);
            foreach (PlanTask t in plan?.Tasks ?? new List<PlanTask>())
                foreach (ElementRef e in t.Elements)
                    known[SiteProgressData.Key(e)] = e;

            foreach (var kv in r.Elements.OrderBy(k => k.Key, StringComparer.Ordinal))
            {
                if (kv.Value == null) continue;
                if (!known.ContainsKey(kv.Key)) { result.Unknown++; continue; }
                data.Elements.TryGetValue(kv.Key, out ElementProgressMark existing);
                if (existing != null && existing.Date.Date > r.SurveyDate) { result.Older++; continue; }
                string e = (kv.Value.State ?? string.Empty).Trim().ToUpperInvariant();
                if (e == "R")
                {
                    data.Elements[kv.Key] = new ElementProgressMark { State = "R", Date = r.SurveyDate };
                    result.Done++;
                }
                else if (e == "C")
                {
                    double? p = kv.Value.Percent.HasValue ? Math.Max(1, Math.Min(99, kv.Value.Percent.Value)) : (double?)null;
                    data.Elements[kv.Key] = new ElementProgressMark { State = "C", Date = r.SurveyDate, Percent = p };
                    result.InProgress++;
                }
                else if (e == "N")
                {
                    if (data.Elements.Remove(kv.Key)) result.Cleared++;
                }
            }

            var tasks = new HashSet<string>((plan?.Tasks ?? new List<PlanTask>()).Select(t => t.Id), StringComparer.Ordinal);
            foreach (var kv in r.Tasks.OrderBy(k => k.Key, StringComparer.Ordinal))
            {
                if (kv.Value == null) continue;
                if (!tasks.Contains(kv.Key)) { result.UnknownTasks++; continue; }
                if (kv.Value.Percent.HasValue && taskProgress != null)
                {
                    taskProgress[kv.Key] = Math.Max(0, Math.Min(100, kv.Value.Percent.Value));
                    result.TaskPercents++;
                }
                if (!string.IsNullOrWhiteSpace(kv.Value.Note)) result.Notes.Add((kv.Key, kv.Value.Note.Trim()));
            }
            if (result.Applied > 0 || result.TaskPercents > 0) data.StatusDate = r.SurveyDate > (data.StatusDate ?? DateTime.MinValue) ? r.SurveyDate : data.StatusDate;
            if (result.Unknown > 0) result.Warnings.Add(result.Unknown + " élément(s) du relevé n'existent plus dans le planning (maquette modifiée depuis la préparation) : ignorés.");
            if (result.Older > 0) result.Warnings.Add(result.Older + " élément(s) déjà relevés dans DanCI après le " + r.SurveyDate.ToString("dd/MM/yyyy", fr) + " : le relevé le plus récent est gardé.");
            if (result.UnknownTasks > 0) result.Warnings.Add(result.UnknownTasks + " tâche(s) du relevé n'existent plus dans le planning : leurs notes et avancements sont ignorés.");
            return result;
        }

        /// <summary>Nom de fichier sans caracteres interdits (Windows).</summary>
        public static string SafeName(string s, int max = 60)
        {
            var sb = new StringBuilder();
            foreach (char c in (s ?? string.Empty).Trim())
                sb.Append(System.IO.Path.GetInvalidFileNameChars().Contains(c) || c == '/' || c == '\\' || c == ':' || c == '*' || c == '?' || c == '"' || c == '<' || c == '>' || c == '|' ? '_' : c);
            string r = sb.ToString().Trim().TrimEnd('.');
            if (r.Length > max) r = r.Substring(0, max).Trim();
            return r.Length == 0 ? "releve" : r;
        }

        /// <summary>Photo decodee (JPEG/PNG) ; null si la donnee n'est pas une image lisible.</summary>
        public static byte[] PhotoBytes(FieldPhoto p)
        {
            if (string.IsNullOrEmpty(p?.Data)) return null;
            string d = p.Data;
            int comma = d.IndexOf(',');
            if (d.StartsWith("data:", StringComparison.Ordinal) && comma > 0) d = d.Substring(comma + 1);
            try
            {
                byte[] b = Convert.FromBase64String(d);
                bool jpeg = b.Length > 3 && b[0] == 0xFF && b[1] == 0xD8;
                bool png = b.Length > 8 && b[0] == 0x89 && b[1] == 0x50 && b[2] == 0x4E && b[3] == 0x47;
                return jpeg || png ? b : null;
            }
            catch (FormatException)
            {
                return null;
            }
        }
    }

    /// <summary>
    /// Page « Releve terrain » pour le telephone : UN fichier HTML autonome (aucun internet, aucune application).
    /// Les taches et les elements du planning y sont integres ; la page cree le fichier de retour.
    /// </summary>
    public static class FieldSurveyPage
    {
        public const string TemplateResource = "DanCI.BOQ.Core.releve_terrain.html";
        private const string DataMarker = "/*__DANCI_DATA__*/null";

        public static string Build(FieldPackage package)
        {
            if (package == null) throw new ArgumentNullException(nameof(package));
            string template;
            using (System.IO.Stream st = typeof(FieldSurveyPage).Assembly.GetManifestResourceStream(TemplateResource))
            {
                if (st == null) throw new InvalidOperationException("Modèle de la page « Relevé terrain » absent de l'extension.");
                using (var rd = new System.IO.StreamReader(st, Encoding.UTF8)) template = rd.ReadToEnd();
            }
            // Dans un <script>, « </ » fermerait la balise : on l'echappe (le JSON reste valide).
            string json = FieldSurvey.ToJson(package).Replace("</", "<\\/");
            int at = template.IndexOf(DataMarker, StringComparison.Ordinal);
            if (at < 0) throw new InvalidOperationException("Modèle de la page « Relevé terrain » invalide.");
            return template.Substring(0, at) + json + template.Substring(at + DataMarker.Length);
        }

        public static void Write(FieldPackage package, string path) =>
            System.IO.File.WriteAllText(path, Build(package), new UTF8Encoding(false));
    }
}

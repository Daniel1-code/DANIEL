using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;

namespace DanCI.BimDoctor.Core
{
    /// <summary>Identifiants des controles (stables : utilises dans le fichier de reglages et l'historique).</summary>
    public static class HealthChecks
    {
        public const string Warnings = "avertissements";
        public const string FileSize = "taille_fichier";
        public const string CadImports = "imports_dao";
        public const string InPlace = "familles_in_situ";
        public const string UnusedFamilies = "familles_inutilisees";
        public const string Purgeable = "elements_purgeables";
        public const string ViewsNotOnSheets = "vues_hors_feuilles";
        public const string ViewsWithoutTemplate = "vues_sans_gabarit";
        public const string Rooms = "pieces";
        public const string Links = "liens";
        public const string Pinned = "epinglage";
        public const string Levels = "niveaux";
        public const string Groups = "groupes";
        public const string GenericModels = "modeles_generiques";
        public const string ProjectInfo = "infos_projet";
        public const string Worksets = "sous_projets";
        public const string Naming = "nommage";

        /// <summary>Ordre d'affichage, avec le theme de chaque controle.</summary>
        public static IReadOnlyList<(string Id, string Theme)> All { get; } = new[]
        {
            (Warnings, "quality"), (Rooms, "quality"), (Levels, "quality"),
            (FileSize, "performance"), (CadImports, "performance"), (Purgeable, "performance"),
            (InPlace, "families"), (UnusedFamilies, "families"), (GenericModels, "families"),
            (ViewsNotOnSheets, "views"), (ViewsWithoutTemplate, "views"),
            (Links, "organisation"), (Pinned, "organisation"), (Groups, "organisation"),
            (Worksets, "organisation"), (ProjectInfo, "organisation"), (Naming, "organisation")
        };
    }

    public enum HealthStatus
    {
        Ok,
        Warning,
        Failed,
        /// <summary>Information absente de la maquette ou illisible : hors note.</summary>
        NotAvailable,
        /// <summary>Desactive ou non configure (ex. conventions de nommage vides) : hors note.</summary>
        NotConfigured
    }

    /// <summary>Texte a traduire : cle du fichier de langue et arguments.</summary>
    public sealed class LocalText
    {
        public LocalText() { }

        public LocalText(string key, params object[] args)
        {
            Key = key;
            Args = args ?? new object[0];
        }

        public string Key { get; set; }
        public object[] Args { get; set; } = new object[0];
    }

    /// <summary>Resultat d'un controle.</summary>
    public sealed class HealthCheck
    {
        public string Id { get; set; }
        public string Theme { get; set; }
        public HealthStatus Status { get; set; }
        /// <summary>Valeur comparee aux seuils (nombre, %, Mo) ; null si non disponible.</summary>
        public double? Value { get; set; }
        public CheckThreshold Threshold { get; set; }
        public LocalText Measure { get; set; }
        /// <summary>Elements concernes (pour la selection dans Revit).</summary>
        public List<ElementFact> Elements { get; } = new List<ElementFact>();
        /// <summary>Lignes de detail (types d'avertissements, noms non conformes...).</summary>
        public List<LocalText> Details { get; } = new List<LocalText>();

        public bool Scored => Status == HealthStatus.Ok || Status == HealthStatus.Warning || Status == HealthStatus.Failed;
    }

    public sealed class HealthReport
    {
        public string ModelName { get; set; }
        public DateTime Date { get; set; }
        public int ElementCount { get; set; }
        public List<HealthCheck> Checks { get; } = new List<HealthCheck>();
        /// <summary>Note sur 100 (controles notes seulement) ; null si aucun controle note.</summary>
        public int? Score { get; set; }
        /// <summary>« good », « fair » ou « poor » (cle de langue verdict.*).</summary>
        public string Verdict { get; set; }
        public List<string> Notes { get; } = new List<string>();

        public int Count(HealthStatus s) => Checks.Count(c => c.Status == s);

        public HealthCheck this[string id] => Checks.FirstOrDefault(c => c.Id == id);
    }

    /// <summary>Controle de sante de la maquette a partir des faits lus et des seuils de l'entreprise.</summary>
    public static class HealthChecker
    {
        public const int MaxElementsPerCheck = 2000;

        public static HealthReport Check(ModelFacts f, HealthConfig config)
        {
            if (f == null) throw new ArgumentNullException(nameof(f));
            config = config ?? HealthConfig.Default();
            var r = new HealthReport { ModelName = f.ModelName, Date = f.CollectedAt, ElementCount = f.ElementCount };
            r.Notes.AddRange(f.Notes);

            foreach (var (id, theme) in HealthChecks.All)
            {
                CheckThreshold t = config.For(id);
                var c = new HealthCheck { Id = id, Theme = theme, Threshold = t };
                if (!t.Enabled)
                {
                    c.Status = HealthStatus.NotConfigured;
                    c.Measure = new LocalText("bd.measure.disabled");
                }
                else
                {
                    Evaluate(c, f, config);
                    if (c.Status != HealthStatus.NotAvailable && c.Status != HealthStatus.NotConfigured) c.Status = Grade(c.Value, t);
                }
                if (c.Elements.Count > MaxElementsPerCheck) c.Elements.RemoveRange(MaxElementsPerCheck, c.Elements.Count - MaxElementsPerCheck);
                r.Checks.Add(c);
            }

            var scored = r.Checks.Where(c => c.Scored && c.Threshold.Weight > 0).ToList();
            int sum = scored.Sum(c => c.Threshold.Weight);
            if (sum > 0)
            {
                double got = scored.Sum(c => c.Threshold.Weight * (c.Status == HealthStatus.Ok ? 1.0 : c.Status == HealthStatus.Warning ? 0.5 : 0.0));
                r.Score = (int)Math.Round(got / sum * 100, MidpointRounding.AwayFromZero);
                r.Verdict = r.Score >= config.GoodScore ? "good" : r.Score >= config.FairScore ? "fair" : "poor";
            }
            return r;
        }

        /// <summary>Statut d'une valeur selon les seuils (une valeur nulle ou sans seuil est conforme).</summary>
        public static HealthStatus Grade(double? value, CheckThreshold t)
        {
            if (!value.HasValue) return HealthStatus.NotAvailable;
            if (t.Fail.HasValue && value.Value >= t.Fail.Value) return HealthStatus.Failed;
            if (t.Warn.HasValue && value.Value >= t.Warn.Value) return HealthStatus.Warning;
            return HealthStatus.Ok;
        }

        private static double Percent(int part, int total) => total <= 0 ? 0 : Math.Round(100.0 * part / total, 1);

        private static void NotAvailable(HealthCheck c, string key, params object[] args)
        {
            c.Status = HealthStatus.NotAvailable;
            c.Measure = new LocalText(key, args);
        }

        private static void Evaluate(HealthCheck c, ModelFacts f, HealthConfig config)
        {
            switch (c.Id)
            {
                case HealthChecks.Warnings:
                {
                    int n = f.Warnings.Count;
                    if (f.ElementCount <= 0)
                    {
                        NotAvailable(c, "bd.measure.no_elements");
                        return;
                    }
                    c.Value = Math.Round(100.0 * n / f.ElementCount, 2);
                    c.Measure = new LocalText("bd.measure.warnings", n, f.Warnings.Count(w => w.IsError), c.Value);
                    c.Elements.AddRange(f.Warnings.SelectMany(w => w.Elements).GroupBy(e => e.Id).Select(g => g.First()));
                    foreach (var g in f.Warnings.GroupBy(w => w.Description ?? "?").OrderByDescending(g => g.Count()).Take(15))
                        c.Details.Add(new LocalText("bd.detail.count", g.Count(), g.Key));
                    return;
                }
                case HealthChecks.FileSize:
                    if (!f.FileSizeBytes.HasValue)
                    {
                        NotAvailable(c, "bd.measure.file_unknown");
                        return;
                    }
                    c.Value = Math.Round(f.FileSizeBytes.Value / 1048576.0, 1);
                    c.Measure = new LocalText("bd.measure.file_size", c.Value);
                    return;
                case HealthChecks.CadImports:
                {
                    var imported = f.CadFiles.Where(x => !x.IsLinked).ToList();
                    c.Value = imported.Count;
                    c.Measure = new LocalText("bd.measure.cad", imported.Count, f.CadFiles.Count(x => x.IsLinked), imported.Count(x => x.OwnerView == null));
                    c.Elements.AddRange(imported.Select(x => x.Element).Where(e => e != null));
                    foreach (CadFact x in imported.Take(30))
                        c.Details.Add(new LocalText(x.OwnerView == null ? "bd.detail.cad_model" : "bd.detail.cad_view", x.Name, x.OwnerView));
                    return;
                }
                case HealthChecks.InPlace:
                {
                    var inPlace = f.Families.Where(x => x.InPlace).ToList();
                    int n = inPlace.Sum(x => Math.Max(1, x.Instances));
                    c.Value = n;
                    c.Measure = new LocalText("bd.measure.in_place", n);
                    c.Elements.AddRange(inPlace.SelectMany(x => x.Elements));
                    foreach (var g in inPlace.GroupBy(x => x.Category ?? "?").OrderByDescending(g => g.Count()))
                        c.Details.Add(new LocalText("bd.detail.count", g.Count(), g.Key));
                    return;
                }
                case HealthChecks.UnusedFamilies:
                {
                    var unused = f.Families.Where(x => !x.InPlace && x.Instances == 0).ToList();
                    c.Value = unused.Count;
                    c.Measure = new LocalText("bd.measure.unused_families", unused.Count, f.Families.Count(x => !x.InPlace));
                    foreach (FamilyFact x in unused.OrderBy(x => x.Category).ThenBy(x => x.Name).Take(50))
                        c.Details.Add(new LocalText("bd.detail.family", x.Name, x.Category));
                    return;
                }
                case HealthChecks.Purgeable:
                    if (!f.PurgeableCount.HasValue)
                    {
                        NotAvailable(c, "bd.measure.purge_unknown");
                        return;
                    }
                    c.Value = f.PurgeableCount.Value;
                    c.Measure = new LocalText("bd.measure.purgeable", f.PurgeableCount.Value);
                    return;
                case HealthChecks.ViewsNotOnSheets:
                {
                    var views = f.Views.Where(v => !v.IsTemplate && v.Kind != ViewKind.Schedule && v.Kind != ViewKind.Legend && v.Kind != ViewKind.Other).ToList();
                    if (views.Count == 0)
                    {
                        NotAvailable(c, "bd.measure.no_views");
                        return;
                    }
                    var off = views.Where(v => !v.OnSheet).ToList();
                    c.Value = Percent(off.Count, views.Count);
                    c.Measure = new LocalText("bd.measure.views_off", off.Count, views.Count, c.Value);
                    c.Elements.AddRange(off.Select(v => v.Element).Where(e => e != null));
                    return;
                }
                case HealthChecks.ViewsWithoutTemplate:
                {
                    var views = f.Views.Where(v => !v.IsTemplate && (v.Kind == ViewKind.Plan || v.Kind == ViewKind.Ceiling || v.Kind == ViewKind.Section || v.Kind == ViewKind.Elevation)).ToList();
                    if (views.Count == 0)
                    {
                        NotAvailable(c, "bd.measure.no_views");
                        return;
                    }
                    var none = views.Where(v => !v.HasTemplate).ToList();
                    c.Value = Percent(none.Count, views.Count);
                    c.Measure = new LocalText("bd.measure.views_template", none.Count, views.Count, c.Value);
                    c.Elements.AddRange(none.Select(v => v.Element).Where(e => e != null));
                    return;
                }
                case HealthChecks.Rooms:
                {
                    if (f.Rooms.Count == 0)
                    {
                        NotAvailable(c, "bd.measure.no_rooms");
                        return;
                    }
                    var unplaced = f.Rooms.Where(x => !x.Placed).ToList();
                    var open = f.Rooms.Where(x => x.Placed && x.AreaM2 <= 0).ToList();
                    var dup = f.Rooms.Where(x => x.Placed && !string.IsNullOrWhiteSpace(x.Number))
                                     .GroupBy(x => (x.Level ?? string.Empty) + "|" + x.Number.Trim()).Where(g => g.Count() > 1).SelectMany(g => g).ToList();
                    c.Value = unplaced.Count + open.Count + dup.Count;
                    c.Measure = new LocalText("bd.measure.rooms", unplaced.Count, open.Count, dup.Count, f.Rooms.Count);
                    c.Elements.AddRange(open.Concat(dup).Concat(unplaced).Select(x => x.Element).Where(e => e != null).GroupBy(e => e.Id).Select(g => g.First()));
                    foreach (RoomFact x in dup.Take(30)) c.Details.Add(new LocalText("bd.detail.room_duplicate", x.Number, x.Name, x.Level));
                    return;
                }
                case HealthChecks.Links:
                {
                    var unloaded = f.RevitLinks.Where(l => !l.Loaded).ToList();
                    c.Value = unloaded.Count;
                    c.Measure = f.RevitLinks.Count == 0 ? new LocalText("bd.measure.no_links") : new LocalText("bd.measure.links", unloaded.Count, f.RevitLinks.Count);
                    c.Elements.AddRange(unloaded.SelectMany(l => l.Instances));
                    foreach (LinkFact l in unloaded) c.Details.Add(new LocalText("bd.detail.link_unloaded", l.Name));
                    return;
                }
                case HealthChecks.Pinned:
                {
                    var levels = f.Levels.Where(x => !x.Pinned).ToList();
                    var grids = f.Grids.Where(x => !x.Pinned).ToList();
                    int links = f.RevitLinks.Sum(l => l.UnpinnedInstances);
                    c.Value = levels.Count + grids.Count + links;
                    c.Measure = new LocalText("bd.measure.pinned", levels.Count, grids.Count, links);
                    c.Elements.AddRange(levels.Concat(grids).Select(x => x.Element).Where(e => e != null));
                    return;
                }
                case HealthChecks.Levels:
                {
                    if (f.Levels.Count == 0)
                    {
                        NotAvailable(c, "bd.measure.no_levels");
                        return;
                    }
                    // Niveaux a la meme altitude (au centimetre) : doublons probables.
                    var same = f.Levels.Where(x => x.ElevationM.HasValue).GroupBy(x => Math.Round(x.ElevationM.Value, 2)).Where(g => g.Count() > 1).ToList();
                    var names = f.Levels.GroupBy(x => (x.Name ?? string.Empty).Trim(), StringComparer.OrdinalIgnoreCase).Where(g => g.Count() > 1).ToList();
                    c.Value = same.Sum(g => g.Count() - 1) + names.Sum(g => g.Count() - 1);
                    c.Measure = new LocalText("bd.measure.levels", f.Levels.Count, same.Sum(g => g.Count() - 1), names.Sum(g => g.Count() - 1));
                    foreach (var g in same)
                    {
                        c.Details.Add(new LocalText("bd.detail.level_same", string.Join(", ", g.Select(x => x.Name)), g.Key));
                        c.Elements.AddRange(g.Select(x => x.Element).Where(e => e != null));
                    }
                    return;
                }
                case HealthChecks.Groups:
                {
                    var unused = f.GroupTypes.Where(g => g.Instances == 0).ToList();
                    c.Value = unused.Count;
                    c.Measure = new LocalText("bd.measure.groups", unused.Count, f.GroupTypes.Count, f.GroupTypes.Sum(g => g.Instances));
                    foreach (GroupFact g in unused.Take(30)) c.Details.Add(new LocalText("bd.detail.group_unused", g.Name));
                    return;
                }
                case HealthChecks.GenericModels:
                {
                    if (f.ElementCount <= 0)
                    {
                        NotAvailable(c, "bd.measure.no_elements");
                        return;
                    }
                    int n = f.CountByCategory.TryGetValue("OST_GenericModel", out int g) ? g : 0;
                    c.Value = Percent(n, f.ElementCount);
                    c.Measure = new LocalText("bd.measure.generic", n, f.ElementCount, c.Value);
                    c.Elements.AddRange(f.GenericModels);
                    return;
                }
                case HealthChecks.ProjectInfo:
                {
                    var placeholders = new HashSet<string>(config.ProjectInfoPlaceholders ?? new List<string>(), StringComparer.OrdinalIgnoreCase);
                    var missing = config.ProjectInfoRequired.Where(k => !f.ProjectInfo.TryGetValue(k, out string v) || string.IsNullOrWhiteSpace(v) || placeholders.Contains(v.Trim())).ToList();
                    if (config.ProjectInfoRequired.Count == 0)
                    {
                        c.Status = HealthStatus.NotConfigured;
                        c.Measure = new LocalText("bd.measure.info_not_configured");
                        return;
                    }
                    c.Value = missing.Count;
                    c.Measure = new LocalText("bd.measure.info", missing.Count, config.ProjectInfoRequired.Count);
                    foreach (string k in missing) c.Details.Add(new LocalText("bd.detail.info_missing", new LocalText("bd.info." + k)));
                    return;
                }
                case HealthChecks.Worksets:
                {
                    if (!f.IsWorkshared)
                    {
                        NotAvailable(c, "bd.measure.not_workshared");
                        return;
                    }
                    int used = f.Worksets.Count(w => w.Elements > 0);
                    int total = f.Worksets.Sum(w => w.Elements);
                    WorksetFact top = f.Worksets.OrderByDescending(w => w.Elements).FirstOrDefault();
                    // Un seul sous-projet utilise : le partage du travail n'organise rien.
                    c.Value = used <= 1 ? 1 : 0;
                    c.Measure = new LocalText("bd.measure.worksets", f.Worksets.Count, used, top?.Name, Percent(top?.Elements ?? 0, total));
                    return;
                }
                case HealthChecks.Naming:
                {
                    NamingRules n = config.Naming ?? new NamingRules();
                    if (!n.Any)
                    {
                        c.Status = HealthStatus.NotConfigured;
                        c.Measure = new LocalText("bd.measure.naming_not_configured");
                        return;
                    }
                    int bad = 0;
                    try
                    {
                        bad += Names(c, n.Views, f.Views.Where(v => !v.IsTemplate).Select(v => (v.Name, v.Element)), "bd.detail.naming_view");
                        bad += Names(c, n.Sheets, f.Sheets.Select(s => (s.Number + " - " + s.Name, s.Element)), "bd.detail.naming_sheet");
                        bad += Names(c, n.Levels, f.Levels.Select(l => (l.Name, l.Element)), "bd.detail.naming_level");
                    }
                    catch (ArgumentException ex)
                    {
                        c.Status = HealthStatus.NotConfigured;
                        c.Measure = new LocalText("bd.measure.naming_invalid", ex.Message);
                        return;
                    }
                    c.Value = bad;
                    c.Measure = new LocalText("bd.measure.naming", bad);
                    return;
                }
            }
        }

        private static int Names(HealthCheck c, string pattern, IEnumerable<(string Name, ElementFact Element)> items, string detailKey)
        {
            if (string.IsNullOrWhiteSpace(pattern)) return 0;
            var rx = new Regex(pattern, RegexOptions.CultureInvariant, TimeSpan.FromSeconds(1));
            int bad = 0;
            foreach (var (name, element) in items)
            {
                if (rx.IsMatch(name ?? string.Empty)) continue;
                bad++;
                if (element != null) c.Elements.Add(element);
                if (c.Details.Count < 60) c.Details.Add(new LocalText(detailKey, name));
            }
            return bad;
        }
    }
}

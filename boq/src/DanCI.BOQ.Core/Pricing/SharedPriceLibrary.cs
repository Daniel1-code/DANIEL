using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using DanCI.BOQ.Core.Configuration;
using DanCI.BOQ.Core.Model;

namespace DanCI.BOQ.Core.Pricing
{
    /// <summary>Reglage du poste : ou se trouve la bibliotheque de prix de l'entreprise.</summary>
    public sealed class SharedLibrarySettings
    {
        /// <summary>Chemin du fichier partage (dossier reseau, dossier synchronise Autodesk Docs / OneDrive...).</summary>
        [JsonPropertyName("chemin")] public string Path { get; set; }
    }

    /// <summary>Etat de la bibliotheque de l'entreprise au chargement.</summary>
    public sealed class SharedLibraryState
    {
        public string Path { get; set; }
        public PriceLibrary Library { get; set; }
        /// <summary>Vrai : lue depuis la copie locale (bibliotheque partagee inaccessible).</summary>
        public bool FromCache { get; set; }
        public DateTime? CacheDate { get; set; }
        public string Error { get; set; }
        public bool IsAvailable => Library != null;
    }

    /// <summary>Un prix du projet qui s'ecarte de la bibliotheque de l'entreprise.</summary>
    public sealed class PriceGap
    {
        public string Code { get; set; }
        public string Designation { get; set; }
        public decimal ProjectPrice { get; set; }
        public decimal CompanyPrice { get; set; }
        public decimal Gap => CompanyPrice == 0m ? 0m : (ProjectPrice - CompanyPrice) / CompanyPrice;
    }

    /// <summary>
    /// Bibliotheque de prix PARTAGEE de l'entreprise : un fichier JSON sur un dossier commun, lu par tous
    /// les postes, publie seulement par ses gestionnaires (comptes Windows nommes dans le fichier), avec
    /// numero de version, date, auteur, journal et coefficients par region. Chaque poste garde une copie
    /// locale : si le dossier partage est inaccessible (hors reseau), la derniere copie est utilisee et signalee.
    /// Ordre des prix : bibliotheque du projet (si choisie) > bibliotheque de l'entreprise > installation.
    /// </summary>
    public static class SharedPriceLibrary
    {
        private static readonly CultureInfo Fr = CultureInfo.GetCultureInfo("fr-FR");
        public const string SettingsFileName = "bibliotheque_entreprise.json";
        public const string CacheFileName = "bibliotheque_entreprise_copie.json";

        public static string Folder => System.IO.Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "DanCI", "BOQ");
        public static string SettingsPath => System.IO.Path.Combine(Folder, SettingsFileName);
        public static string CachePath => System.IO.Path.Combine(Folder, CacheFileName);

        /// <summary>Reglage commun a tous les utilisateurs du poste (pose par l'installateur, option -BibliothequeEntreprise).</summary>
        public static string MachineSettingsPath => System.IO.Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData), "DanCI", "BOQ", SettingsFileName);

        /// <summary>Reglage de l'utilisateur ; a defaut, celui du poste (tous utilisateurs).</summary>
        public static SharedLibrarySettings LoadSettings(string path = null)
        {
            if (path == null && !File.Exists(SettingsPath) && File.Exists(MachineSettingsPath)) path = MachineSettingsPath;
            path = path ?? SettingsPath;
            try
            {
                if (!File.Exists(path)) return new SharedLibrarySettings();
                return JsonSerializer.Deserialize<SharedLibrarySettings>(File.ReadAllText(path), BoqJson.Options) ?? new SharedLibrarySettings();
            }
            catch (Exception) { return new SharedLibrarySettings(); }
        }

        public static void SaveSettings(SharedLibrarySettings settings, string path = null)
        {
            path = path ?? SettingsPath;
            Directory.CreateDirectory(System.IO.Path.GetDirectoryName(path));
            File.WriteAllText(path, JsonSerializer.Serialize(settings ?? new SharedLibrarySettings(), BoqJson.Options), new UTF8Encoding(false));
        }

        /// <summary>Lit la bibliotheque partagee ; en cas d'echec, la copie locale (signalee). Met la copie a jour apres une lecture reussie.</summary>
        public static SharedLibraryState Load(string sharedPath, string cachePath = null)
        {
            cachePath = cachePath ?? CachePath;
            var state = new SharedLibraryState { Path = sharedPath };
            if (string.IsNullOrWhiteSpace(sharedPath)) return state;
            try
            {
                if (!File.Exists(sharedPath)) throw new FileNotFoundException("fichier introuvable : " + sharedPath);
                var issues = new List<BoqIssue>();
                PriceLibrary lib = PriceLibraryStore.Load(sharedPath, issues);
                if (lib == null) throw new InvalidDataException(issues.FirstOrDefault()?.Message ?? "fichier illisible");
                state.Library = lib;
                try
                {
                    Directory.CreateDirectory(System.IO.Path.GetDirectoryName(cachePath));
                    File.Copy(sharedPath, cachePath, overwrite: true);
                }
                catch (Exception) { /* copie locale facultative */ }
                return state;
            }
            catch (Exception ex)
            {
                state.Error = ex.Message;
            }
            if (File.Exists(cachePath))
            {
                var issues = new List<BoqIssue>();
                PriceLibrary cached = PriceLibraryStore.Load(cachePath, issues);
                if (cached != null)
                {
                    state.Library = cached;
                    state.FromCache = true;
                    state.CacheDate = File.GetLastWriteTime(cachePath);
                }
            }
            return state;
        }

        /// <summary>Applique le coefficient de la region (copie ; la bibliotheque d'origine n'est pas modifiee).</summary>
        public static PriceLibrary ForRegion(PriceLibrary lib, string region, out decimal coefficient)
        {
            coefficient = 1m;
            if (lib == null) return null;
            string key = string.IsNullOrWhiteSpace(region) || lib.Regions == null ? null
                : lib.Regions.Keys.FirstOrDefault(r => string.Equals(r, region.Trim(), StringComparison.OrdinalIgnoreCase));
            decimal k = key == null ? 1m : lib.Regions[key];
            if (key == null || k <= 0m || k == 1m)
                return lib;
            coefficient = k;
            PriceLibrary copy = JsonSerializer.Deserialize<PriceLibrary>(JsonSerializer.Serialize(lib, BoqJson.Options), BoqJson.Options);
            foreach (PriceEntry p in copy.Prices)
            {
                p.UnitPrice = Math.Round(p.UnitPrice * k, 2);
                if (p.Breakdown != null)
                {
                    p.Breakdown.Materials = Math.Round(p.Breakdown.Materials * k, 2);
                    p.Breakdown.Labour = Math.Round(p.Breakdown.Labour * k, 2);
                    p.Breakdown.Equipment = p.UnitPrice - p.Breakdown.Materials - p.Breakdown.Labour;
                }
                p.Source = (string.IsNullOrWhiteSpace(p.Source) ? "Bibliothèque de l'entreprise" : p.Source) + " × " + k.ToString("0.###", Fr) + " (" + region + ")";
            }
            return copy;
        }

        /// <summary>Le compte peut-il publier ? (nom de compte, sans le domaine, insensible a la casse)</summary>
        public static bool CanPublish(PriceLibrary lib, string user)
        {
            if (lib?.Managers == null || string.IsNullOrWhiteSpace(user)) return false;
            string u = Short(user);
            return lib.Managers.Any(m => string.Equals(Short(m), u, StringComparison.OrdinalIgnoreCase));
        }

        private static string Short(string account)
        {
            string a = (account ?? string.Empty).Trim();
            int i = a.LastIndexOf('\\');
            return i >= 0 ? a.Substring(i + 1) : a;
        }

        /// <summary>
        /// Publie des prix dans la bibliotheque partagee : seulement par un gestionnaire, et seulement si le
        /// fichier n'a pas ete publie par quelqu'un d'autre depuis sa lecture (version attendue). Copie de
        /// sauvegarde horodatee, version + 1, date, auteur et journal mis a jour. Renvoie null si c'est fait,
        /// sinon la raison du refus.
        /// </summary>
        public static string Publish(string sharedPath, IEnumerable<PriceEntry> prices, string user, int expectedVersion, string note, DateTime now)
        {
            if (string.IsNullOrWhiteSpace(sharedPath) || !File.Exists(sharedPath)) return "bibliothèque de l'entreprise introuvable : " + sharedPath;
            var issues = new List<BoqIssue>();
            PriceLibrary current = PriceLibraryStore.Load(sharedPath, issues);
            if (current == null) return "bibliothèque de l'entreprise illisible : " + (issues.FirstOrDefault()?.Message ?? sharedPath);
            if (!CanPublish(current, user)) return "le compte « " + user + " » n'est pas gestionnaire de la bibliothèque de l'entreprise (liste « gestionnaires » du fichier).";
            if (current.Version != expectedVersion)
                return "la bibliothèque a été publiée entre-temps (version " + current.Version + ", par " + (current.UpdatedBy ?? "?") + ") : rechargez-la avant de publier.";
            int changed = 0;
            foreach (PriceEntry p in prices ?? Enumerable.Empty<PriceEntry>())
            {
                PriceEntry existing = current.Prices.FirstOrDefault(x => x.Key == p.Key);
                if (existing != null)
                {
                    if (existing.UnitPrice == p.UnitPrice && existing.Currency == p.Currency) continue;
                    current.Prices.Remove(existing);
                }
                current.Prices.Add(p);
                changed++;
            }
            if (changed == 0) return "aucun prix nouveau ou modifié à publier.";
            string backup = sharedPath + "." + now.ToString("yyyyMMdd-HHmmss", CultureInfo.InvariantCulture) + ".bak";
            File.Copy(sharedPath, backup, overwrite: true);
            current.Version++;
            current.UpdatedAt = now;
            current.UpdatedBy = Short(user);
            current.Log = current.Log ?? new List<string>();
            current.Log.Insert(0, now.ToString("dd/MM/yyyy HH:mm", Fr) + " · v" + current.Version + " · " + current.UpdatedBy + " · " + changed + " prix" +
                                  (string.IsNullOrWhiteSpace(note) ? string.Empty : " · " + note));
            if (current.Log.Count > 200) current.Log.RemoveRange(200, current.Log.Count - 200);
            string temp = sharedPath + ".tmp";
            File.WriteAllText(temp, JsonSerializer.Serialize(current, BoqJson.Options), new UTF8Encoding(false));
            File.Copy(temp, sharedPath, overwrite: true);
            File.Delete(temp);
            return null;
        }

        /// <summary>
        /// Administration (nom, gestionnaires, regions) par un gestionnaire, sur la version lue. Refus : liste de
        /// gestionnaires vide, auteur qui se retire lui-meme, region sans nom ou en double, coefficient hors 0,5 - 3.
        /// Sauvegarde datee, version + 1, journal. Renvoie null si c'est fait, sinon la raison du refus.
        /// </summary>
        public static string SaveAdministration(string sharedPath, string name, IEnumerable<string> managers, IEnumerable<KeyValuePair<string, decimal>> regions,
            string user, int expectedVersion, DateTime now)
        {
            if (string.IsNullOrWhiteSpace(sharedPath) || !File.Exists(sharedPath)) return "bibliothèque de l'entreprise introuvable : " + sharedPath;
            var issues = new List<BoqIssue>();
            PriceLibrary current = PriceLibraryStore.Load(sharedPath, issues);
            if (current == null) return "bibliothèque de l'entreprise illisible : " + (issues.FirstOrDefault()?.Message ?? sharedPath);
            if (!CanPublish(current, user)) return "le compte « " + user + " » n'est pas gestionnaire de la bibliothèque de l'entreprise.";
            if (current.Version != expectedVersion)
                return "la bibliothèque a été modifiée entre-temps (version " + current.Version + ", par " + (current.UpdatedBy ?? "?") + ") : rechargez-la.";
            var m = (managers ?? Enumerable.Empty<string>()).Select(x => (x ?? string.Empty).Trim()).Where(x => x.Length > 0)
                    .Distinct(StringComparer.OrdinalIgnoreCase).ToList();
            if (m.Count == 0) return "il faut au moins un gestionnaire.";
            if (!m.Any(x => string.Equals(Short(x), Short(user), StringComparison.OrdinalIgnoreCase)))
                return "vous ne pouvez pas vous retirer vous-même de la liste : demandez à un autre gestionnaire de le faire.";
            var r = new Dictionary<string, decimal>(StringComparer.OrdinalIgnoreCase);
            foreach (var kv in regions ?? Enumerable.Empty<KeyValuePair<string, decimal>>())
            {
                string key = (kv.Key ?? string.Empty).Trim();
                if (key.Length == 0) return "une région n'a pas de nom.";
                if (r.ContainsKey(key)) return "la région « " + key + " » est en double.";
                if (kv.Value < 0.5m || kv.Value > 3m) return "coefficient de « " + key + " » hors limites (0,5 à 3) : " + kv.Value.ToString("0.###", Fr) + ".";
                r[key] = kv.Value;
            }
            var changes = new List<string>();
            if (!string.IsNullOrWhiteSpace(name) && name.Trim() != current.Name) { changes.Add("nom"); current.Name = name.Trim(); }
            var before = (current.Managers ?? new List<string>()).Select(Short).OrderBy(x => x, StringComparer.OrdinalIgnoreCase);
            if (!before.SequenceEqual(m.Select(Short).OrderBy(x => x, StringComparer.OrdinalIgnoreCase), StringComparer.OrdinalIgnoreCase)) changes.Add("gestionnaires : " + string.Join(", ", m));
            var oldRegions = current.Regions ?? new Dictionary<string, decimal>();
            if (oldRegions.Count != r.Count || r.Any(kv => !oldRegions.Any(o => string.Equals(o.Key, kv.Key, StringComparison.OrdinalIgnoreCase) && o.Value == kv.Value)))
                changes.Add("régions : " + (r.Count == 0 ? "aucune" : string.Join(", ", r.Select(kv => kv.Key + " × " + kv.Value.ToString("0.###", Fr)))));
            if (changes.Count == 0) return "aucune modification à enregistrer.";
            current.Managers = m;
            current.Regions = r;
            File.Copy(sharedPath, sharedPath + "." + now.ToString("yyyyMMdd-HHmmss", CultureInfo.InvariantCulture) + ".bak", overwrite: true);
            current.Version++;
            current.UpdatedAt = now;
            current.UpdatedBy = Short(user);
            current.Log = current.Log ?? new List<string>();
            current.Log.Insert(0, now.ToString("dd/MM/yyyy HH:mm", Fr) + " · v" + current.Version + " · " + current.UpdatedBy + " · administration — " + string.Join(" ; ", changes));
            if (current.Log.Count > 200) current.Log.RemoveRange(200, current.Log.Count - 200);
            string temp = sharedPath + ".tmp";
            File.WriteAllText(temp, JsonSerializer.Serialize(current, BoqJson.Options), new UTF8Encoding(false));
            File.Copy(temp, sharedPath, overwrite: true);
            File.Delete(temp);
            return null;
        }

        /// <summary>Prix du projet qui different de ceux de l'entreprise (meme cle, meme devise), du plus grand ecart au plus petit.</summary>
        public static List<PriceGap> Compare(PriceLibrary project, PriceLibrary company, decimal tolerance = 0.005m)
        {
            var gaps = new List<PriceGap>();
            if (project == null || company == null) return gaps;
            foreach (PriceEntry p in project.Prices)
            {
                PriceEntry c = company.Prices.FirstOrDefault(x => x.Key == p.Key && x.Currency == p.Currency);
                if (c == null || c.UnitPrice == 0m) continue;
                var g = new PriceGap { Code = p.Code, Designation = p.Designation ?? c.Designation, ProjectPrice = p.UnitPrice, CompanyPrice = c.UnitPrice };
                if (Math.Abs(g.Gap) > tolerance) gaps.Add(g);
            }
            return gaps.OrderByDescending(g => Math.Abs(g.Gap)).ToList();
        }

        /// <summary>Nombre de prix plus anciens que maxAgeMonths a la date donnee.</summary>
        public static int OldPrices(PriceLibrary lib, DateTime today, int maxAgeMonths = 12) =>
            lib?.Prices.Count(p => p.Date.HasValue && p.Date.Value < today.AddMonths(-maxAgeMonths)) ?? 0;

        /// <summary>Description courte : nom, version, mise a jour, nombre de prix.</summary>
        public static string Describe(SharedLibraryState s)
        {
            if (s == null || string.IsNullOrWhiteSpace(s.Path)) return "Aucune bibliothèque de l'entreprise configurée sur ce poste.";
            if (!s.IsAvailable) return "Bibliothèque de l'entreprise inaccessible (" + s.Error + ") et aucune copie locale.";
            PriceLibrary l = s.Library;
            return (string.IsNullOrWhiteSpace(l.Name) ? "Bibliothèque de l'entreprise" : l.Name) + " · version " + l.Version +
                   (l.UpdatedAt.HasValue ? " du " + l.UpdatedAt.Value.ToString("dd/MM/yyyy", Fr) : string.Empty) +
                   (string.IsNullOrWhiteSpace(l.UpdatedBy) ? string.Empty : " par " + l.UpdatedBy) + " · " + l.Prices.Count + " prix" +
                   (s.FromCache ? " · COPIE LOCALE du " + (s.CacheDate?.ToString("dd/MM/yyyy HH:mm", Fr) ?? "?") + " (dossier partagé inaccessible : " + s.Error + ")" : string.Empty);
        }
    }
}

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
    [JsonConverter(typeof(JsonStringEnumConverter))]
    public enum ReserveStatus
    {
        /// <summary>A lever par l'entreprise.</summary>
        Open,
        /// <summary>L'entreprise declare l'avoir levee : a controler.</summary>
        Lifted,
        /// <summary>Levee controlee et acceptee : close.</summary>
        Accepted
    }

    [JsonConverter(typeof(JsonStringEnumConverter))]
    public enum ReserveSeverity
    {
        Minor,
        Major,
        /// <summary>Empeche la reception ou l'usage.</summary>
        Blocking
    }

    /// <summary>Element Revit lie a une reserve (id de l'element ; id de l'instance de lien pour un element d'un lien).</summary>
    public sealed class ReserveElement
    {
        [JsonPropertyName("id")] public long ElementId { get; set; }
        [JsonPropertyName("lien")] public long? LinkInstanceId { get; set; }
        public ElementRef ToRef() => new ElementRef(ElementId, LinkInstanceId);
        public static ReserveElement Of(ElementRef r) => new ReserveElement { ElementId = r.ElementId, LinkInstanceId = r.LinkInstanceId };
    }

    /// <summary>Une reserve (0.137.0). Tout est saisi par l'utilisateur.</summary>
    public sealed class ReserveRecord
    {
        [JsonPropertyName("numero")] public int Number { get; set; }
        [JsonPropertyName("date")] public DateTime Date { get; set; }
        /// <summary>Visite de chantier, OPR, reception, garantie de parfait achevement...</summary>
        [JsonPropertyName("origine")] public string Origin { get; set; }
        [JsonPropertyName("niveau")] public string Level { get; set; }
        [JsonPropertyName("localisation")] public string Location { get; set; }
        [JsonPropertyName("lot")] public string Lot { get; set; }
        [JsonPropertyName("entreprise")] public string Company { get; set; }
        [JsonPropertyName("description")] public string Description { get; set; }
        [JsonPropertyName("gravite")] public ReserveSeverity Severity { get; set; } = ReserveSeverity.Minor;
        [JsonPropertyName("aLeverAvant")] public DateTime? DueDate { get; set; }
        [JsonPropertyName("statut")] public ReserveStatus Status { get; set; } = ReserveStatus.Open;
        [JsonPropertyName("leveeLe")] public DateTime? LiftedOn { get; set; }
        [JsonPropertyName("noteLevee")] public string LiftNote { get; set; }
        [JsonPropertyName("accepteePar")] public string AcceptedBy { get; set; }
        [JsonPropertyName("accepteeLe")] public DateTime? AcceptedOn { get; set; }
        /// <summary>Refus de levees precedentes (date et motif), pour memoire.</summary>
        [JsonPropertyName("refus")] public List<string> Rejections { get; set; } = new List<string>();
        /// <summary>Noms des photos, dans le dossier des photos du projet.</summary>
        [JsonPropertyName("photos")] public List<string> Photos { get; set; } = new List<string>();
        [JsonPropertyName("elements")] public List<ReserveElement> Elements { get; set; } = new List<ReserveElement>();

        [JsonIgnore] public bool IsClosed => Status == ReserveStatus.Accepted;
        public bool IsOverdue(DateTime today) => Status == ReserveStatus.Open && DueDate.HasValue && DueDate.Value.Date < today.Date;

        [JsonIgnore]
        public string StatusText => Status == ReserveStatus.Open ? "À lever" : Status == ReserveStatus.Lifted ? "Levée, à contrôler" : "Levée acceptée";

        [JsonIgnore]
        public string SeverityText => SeverityName(Severity);

        public static string SeverityName(ReserveSeverity s) => s == ReserveSeverity.Blocking ? "Bloquante" : s == ReserveSeverity.Major ? "Majeure" : "Mineure";
    }

    public sealed class ReserveRegister
    {
        [JsonPropertyName("schemaVersion")] public int SchemaVersion { get; set; } = 1;
        [JsonPropertyName("reserves")] public List<ReserveRecord> Reserves { get; set; } = new List<ReserveRecord>();
        [JsonIgnore] public int NextNumber => (Reserves.Count == 0 ? 0 : Reserves.Max(r => r.Number)) + 1;
    }

    public static class ReserveRegisterStore
    {
        public const string Suffix = "_DanCI_reserves.json";
        public const string PhotoFolderSuffix = "_DanCI_reserves_photos";

        private static string Stem(string projectFilePath)
        {
            string stem = Path.GetFileName(projectFilePath ?? "projet");
            if (stem.EndsWith(ProjectFile.Extension, StringComparison.OrdinalIgnoreCase)) stem = stem.Substring(0, stem.Length - ProjectFile.Extension.Length);
            return stem;
        }

        private static string Folder(string projectFilePath) => Path.GetDirectoryName(projectFilePath ?? string.Empty) ?? string.Empty;

        public static string PathFor(string projectFilePath) => Path.Combine(Folder(projectFilePath), Stem(projectFilePath) + Suffix);

        public static string PhotoFolderFor(string projectFilePath) => Path.Combine(Folder(projectFilePath), Stem(projectFilePath) + PhotoFolderSuffix);

        /// <summary>Absent : registre vide. Illisible : null et un message.</summary>
        public static ReserveRegister Load(string path, List<BoqIssue> issues)
        {
            if (string.IsNullOrEmpty(path) || !File.Exists(path)) return new ReserveRegister();
            ReserveRegister r = ConfigurationLoader.ReadText<ReserveRegister>(File.ReadAllText(path), Path.GetFileName(path), issues);
            if (r != null)
            {
                r.Reserves = r.Reserves ?? new List<ReserveRecord>();
                foreach (ReserveRecord x in r.Reserves)
                {
                    x.Photos = x.Photos ?? new List<string>();
                    x.Elements = x.Elements ?? new List<ReserveElement>();
                    x.Rejections = x.Rejections ?? new List<string>();
                }
            }
            return r;
        }

        public static void Save(string path, ReserveRegister register)
        {
            if (register == null) throw new ArgumentNullException(nameof(register));
            Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(path)));
            string temp = path + ".tmp";
            File.WriteAllText(temp, JsonSerializer.Serialize(register, BoqJson.Options), new UTF8Encoding(false));
            if (File.Exists(path)) File.Replace(temp, path, null);
            else File.Move(temp, path);
        }

        /// <summary>Copie une photo dans le dossier des photos du projet (nom unique) et renvoie son nom.</summary>
        public static string ImportPhoto(string projectFilePath, int reserveNumber, string sourcePath)
        {
            if (string.IsNullOrEmpty(sourcePath) || !File.Exists(sourcePath)) throw new FileNotFoundException("Photo introuvable.", sourcePath);
            string folder = PhotoFolderFor(projectFilePath);
            Directory.CreateDirectory(folder);
            string ext = Path.GetExtension(sourcePath).ToLowerInvariant();
            string name;
            int i = 1;
            do { name = "R" + reserveNumber.ToString("000") + "_" + i++ + ext; } while (File.Exists(Path.Combine(folder, name)));
            File.Copy(sourcePath, Path.Combine(folder, name));
            return name;
        }
    }

    /// <summary>Resume des reserves.</summary>
    public sealed class ReserveSummary
    {
        public int Total { get; set; }
        public int Open { get; set; }
        public int Lifted { get; set; }
        public int Accepted { get; set; }
        public int Overdue { get; set; }
        public int BlockingNotClosed { get; set; }
        /// <summary>Par entreprise : reserves non closes.</summary>
        public List<KeyValuePair<string, int>> ByCompany { get; } = new List<KeyValuePair<string, int>>();
        public double ClosedShare => Total == 0 ? 0d : (double)Accepted / Total;
    }

    /// <summary>Operations sur les reserves (0.137.0).</summary>
    public static class ReserveBook
    {
        public static readonly string[] Origins = { "Visite de chantier", "Opérations préalables à la réception (OPR)", "Réception", "Garantie de parfait achèvement" };
        public const string NoCompany = "(entreprise non indiquée)";

        public static ReserveRecord Create(ReserveRegister register, DateTime date)
        {
            if (register == null) throw new ArgumentNullException(nameof(register));
            var r = new ReserveRecord { Number = register.NextNumber, Date = date.Date, Origin = Origins[0] };
            register.Reserves.Add(r);
            return r;
        }

        /// <summary>L'entreprise declare la reserve levee (null si fait, sinon le motif).</summary>
        public static string MarkLifted(ReserveRecord r, DateTime when, string note)
        {
            if (r == null) return "Aucune réserve choisie.";
            if (r.Status != ReserveStatus.Open) return "Seule une réserve « À lever » peut être déclarée levée.";
            if (string.IsNullOrWhiteSpace(r.Description)) return "Décrivez d'abord la réserve.";
            r.Status = ReserveStatus.Lifted;
            r.LiftedOn = when.Date;
            r.LiftNote = string.IsNullOrWhiteSpace(note) ? null : note.Trim();
            return null;
        }

        /// <summary>Controle accepte : la reserve est close (null si fait).</summary>
        public static string Accept(ReserveRecord r, string by, DateTime when)
        {
            if (r == null) return "Aucune réserve choisie.";
            if (r.Status == ReserveStatus.Accepted) return "Cette réserve est déjà levée et acceptée.";
            if (string.IsNullOrWhiteSpace(by)) return "Indiquez le nom de la personne qui accepte la levée.";
            if (r.Status == ReserveStatus.Open) r.LiftedOn = when.Date;   // constatee levee directement lors du controle
            r.Status = ReserveStatus.Accepted;
            r.AcceptedBy = by.Trim();
            r.AcceptedOn = when.Date;
            return null;
        }

        /// <summary>Controle refuse : la reserve redevient « a lever » (null si fait).</summary>
        public static string Reject(ReserveRecord r, string reason, DateTime when)
        {
            if (r == null) return "Aucune réserve choisie.";
            if (r.Status != ReserveStatus.Lifted) return "Seule une réserve « Levée, à contrôler » peut être refusée.";
            if (string.IsNullOrWhiteSpace(reason)) return "Indiquez le motif du refus.";
            r.Rejections.Add(when.ToString("dd/MM/yyyy", System.Globalization.CultureInfo.GetCultureInfo("fr-FR")) + " : " + reason.Trim());
            r.Status = ReserveStatus.Open;
            r.LiftedOn = null;
            r.LiftNote = null;
            return null;
        }

        /// <summary>Supprime une reserve non acceptee (null si fait). Les photos restent dans le dossier.</summary>
        public static string Delete(ReserveRegister register, ReserveRecord r)
        {
            if (register == null || r == null) return "Aucune réserve choisie.";
            if (r.Status == ReserveStatus.Accepted) return "Une réserve levée et acceptée ne peut pas être supprimée.";
            register.Reserves.Remove(r);
            return null;
        }

        public static ReserveSummary Summarize(IEnumerable<ReserveRecord> reserves, DateTime today)
        {
            var list = (reserves ?? Enumerable.Empty<ReserveRecord>()).ToList();
            var s = new ReserveSummary
            {
                Total = list.Count,
                Open = list.Count(r => r.Status == ReserveStatus.Open),
                Lifted = list.Count(r => r.Status == ReserveStatus.Lifted),
                Accepted = list.Count(r => r.Status == ReserveStatus.Accepted),
                Overdue = list.Count(r => r.IsOverdue(today)),
                BlockingNotClosed = list.Count(r => r.Severity == ReserveSeverity.Blocking && !r.IsClosed)
            };
            s.ByCompany.AddRange(list.Where(r => !r.IsClosed)
                .GroupBy(r => string.IsNullOrWhiteSpace(r.Company) ? NoCompany : r.Company.Trim(), StringComparer.OrdinalIgnoreCase)
                .Select(g => new KeyValuePair<string, int>(g.Key, g.Count()))
                .OrderByDescending(k => k.Value).ThenBy(k => k.Key, StringComparer.OrdinalIgnoreCase));
            return s;
        }
    }

    /// <summary>Demande d'export (PDF + Excel) des reserves, eventuellement pour une seule entreprise.</summary>
    public sealed class ReserveExportRequest
    {
        public string ProjectFilePath { get; set; }
        public string ProjectTitle { get; set; }
        public DateTime Today { get; set; }
        public ReserveRegister Register { get; set; }
        /// <summary>Null : toutes les entreprises.</summary>
        public string Company { get; set; }
        /// <summary>Faux : seulement les reserves non closes.</summary>
        public bool IncludeClosed { get; set; } = true;

        public string PhotoFolder => ReserveRegisterStore.PhotoFolderFor(ProjectFilePath);

        public IEnumerable<ReserveRecord> Selected => (Register?.Reserves ?? new List<ReserveRecord>())
            .Where(r => IncludeClosed || !r.IsClosed)
            .Where(r => Company == null || string.Equals((r.Company ?? string.Empty).Trim(), Company.Trim(), StringComparison.OrdinalIgnoreCase))
            .OrderBy(r => r.Number);

        public string FileStem
        {
            get
            {
                string stem = Path.GetFileName(ProjectFilePath ?? "projet");
                if (stem.EndsWith(ProjectFile.Extension, StringComparison.OrdinalIgnoreCase)) stem = stem.Substring(0, stem.Length - ProjectFile.Extension.Length);
                string who = Company == null ? string.Empty : "_" + new string(Company.Trim().Select(c => char.IsLetterOrDigit(c) ? c : '_').ToArray());
                return stem + "_Reserves" + who;
            }
        }
    }
}

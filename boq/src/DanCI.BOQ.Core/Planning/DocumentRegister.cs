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

namespace DanCI.BOQ.Core.Planning
{
    /// <summary>Visa d'un indice de document (0.143.0).</summary>
    [JsonConverter(typeof(JsonStringEnumConverter))]
    public enum DocVisa
    {
        /// <summary>Envoye pour visa, pas encore de reponse.</summary>
        Pending,
        /// <summary>VSO : visa sans observation.</summary>
        Approved,
        /// <summary>VAO : visa avec observations (executable, observations a reprendre a l'indice suivant).</summary>
        ApprovedWithComments,
        /// <summary>REF : refuse, a reprendre.</summary>
        Rejected,
        /// <summary>Diffuse pour information : pas de visa attendu.</summary>
        ForInfo
    }

    /// <summary>Un indice (A, B, C...) d'un document : date d'envoi, objet de la modification, visa.</summary>
    public sealed class DocRevision
    {
        [JsonPropertyName("indice")] public string Index { get; set; }
        [JsonPropertyName("envoyeLe")] public DateTime IssuedOn { get; set; }
        [JsonPropertyName("objet")] public string Note { get; set; }
        [JsonPropertyName("visa")] public DocVisa Visa { get; set; } = DocVisa.Pending;
        [JsonPropertyName("visePar")] public string VisaBy { get; set; }
        [JsonPropertyName("viseLe")] public DateTime? VisaOn { get; set; }
        [JsonPropertyName("observations")] public string Comments { get; set; }

        [JsonIgnore] public string VisaText => DocumentBook.VisaName(Visa);
    }

    /// <summary>Plan, note de calcul, fiche technique... suivi indice par indice.</summary>
    public sealed class ProjectDocument
    {
        [JsonPropertyName("numero")] public int Number { get; set; }
        [JsonPropertyName("code")] public string Code { get; set; }
        [JsonPropertyName("titre")] public string Title { get; set; }
        [JsonPropertyName("type")] public string Kind { get; set; }
        [JsonPropertyName("lot")] public string Lot { get; set; }
        [JsonPropertyName("niveau")] public string Level { get; set; }
        /// <summary>Emetteur (architecte, bureau d'etudes, entreprise).</summary>
        [JsonPropertyName("emetteur")] public string Author { get; set; }
        /// <summary>Visa demande a (maitre d'oeuvre, bureau de controle...).</summary>
        [JsonPropertyName("viseur")] public string Reviewer { get; set; }
        [JsonPropertyName("indices")] public List<DocRevision> Revisions { get; set; } = new List<DocRevision>();

        [JsonIgnore] public DocRevision Current => Revisions.Count == 0 ? null : Revisions[Revisions.Count - 1];
        /// <summary>Bon pour execution : dernier indice vise sans observation ou avec observations.</summary>
        [JsonIgnore] public bool IsForConstruction => Current != null && (Current.Visa == DocVisa.Approved || Current.Visa == DocVisa.ApprovedWithComments);
        [JsonIgnore] public string Label => (string.IsNullOrWhiteSpace(Code) ? "D" + Number.ToString("000") : Code.Trim()) + (string.IsNullOrWhiteSpace(Title) ? string.Empty : " — " + Title.Trim());

        /// <summary>Date limite du visa du dernier indice (envoi + delai) ; null sans delai saisi ou si rien n'est attendu.</summary>
        public DateTime? VisaDue(int? delayDays) =>
            Current != null && Current.Visa == DocVisa.Pending && delayDays.HasValue && delayDays.Value > 0 ? Current.IssuedOn.Date.AddDays(delayDays.Value) : (DateTime?)null;

        public bool IsVisaLate(DateTime today, int? delayDays) => VisaDue(delayDays) is DateTime due && due < today.Date;
    }

    /// <summary>Registre des plans et documents du projet (fichier « projet_DanCI_documents.json »).</summary>
    public sealed class DocumentRegisterFile
    {
        [JsonPropertyName("schemaVersion")] public int SchemaVersion { get; set; } = 1;
        /// <summary>Delai de visa contractuel en jours calendaires (saisi ; null = aucun retard calcule).</summary>
        [JsonPropertyName("delaiVisaJours")] public int? VisaDelayDays { get; set; }
        [JsonPropertyName("documents")] public List<ProjectDocument> Documents { get; set; } = new List<ProjectDocument>();
    }

    public static class DocumentStore
    {
        public const string Suffix = "_DanCI_documents.json";

        public static string PathFor(string projectFilePath)
        {
            string stem = Path.GetFileName(projectFilePath ?? "projet");
            if (stem.EndsWith(ProjectFile.Extension, StringComparison.OrdinalIgnoreCase)) stem = stem.Substring(0, stem.Length - ProjectFile.Extension.Length);
            return Path.Combine(Path.GetDirectoryName(projectFilePath ?? string.Empty) ?? string.Empty, stem + Suffix);
        }

        /// <summary>Absent : registre vide. Illisible : null et un message.</summary>
        public static DocumentRegisterFile Load(string path, List<BoqIssue> issues)
        {
            if (string.IsNullOrEmpty(path) || !File.Exists(path)) return new DocumentRegisterFile();
            DocumentRegisterFile r = ConfigurationLoader.ReadText<DocumentRegisterFile>(File.ReadAllText(path), Path.GetFileName(path), issues);
            if (r != null)
            {
                r.Documents = (r.Documents ?? new List<ProjectDocument>()).Where(d => d != null).ToList();
                foreach (ProjectDocument d in r.Documents) d.Revisions = (d.Revisions ?? new List<DocRevision>()).Where(v => v != null).ToList();
            }
            return r;
        }

        public static void Save(string path, DocumentRegisterFile register)
        {
            if (register == null) throw new ArgumentNullException(nameof(register));
            Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(path)));
            string temp = path + ".tmp";
            File.WriteAllText(temp, JsonSerializer.Serialize(register, BoqJson.Options), new UTF8Encoding(false));
            if (File.Exists(path)) File.Replace(temp, path, null);
            else File.Move(temp, path);
        }
    }

    public sealed class DocumentSummary
    {
        public int Total { get; set; }
        public int Pending { get; set; }
        public int Late { get; set; }
        public int Rejected { get; set; }
        public int ForConstruction { get; set; }
        public int WithComments { get; set; }
        public int ForInfo { get; set; }
        /// <summary>Documents sans aucun indice envoye.</summary>
        public int NotIssued { get; set; }
    }

    /// <summary>Operations du registre des documents (0.143.0). Tout est saisi par l'utilisateur ; aucun visa n'est suppose.</summary>
    public static class DocumentBook
    {
        private static readonly CultureInfo Fr = CultureInfo.GetCultureInfo("fr-FR");
        public static readonly string[] Kinds = { "Plan", "Note de calcul", "Fiche technique", "Échantillon", "Méthode d'exécution", "Procès-verbal", "Autre" };

        public static string VisaName(DocVisa v)
        {
            switch (v)
            {
                case DocVisa.Approved: return "VSO — sans observation";
                case DocVisa.ApprovedWithComments: return "VAO — avec observations";
                case DocVisa.Rejected: return "REF — refusé";
                case DocVisa.ForInfo: return "Pour information";
                default: return "En attente de visa";
            }
        }

        /// <summary>Indice suivant : A, B, ... Z, puis AA, AB...</summary>
        public static string NextIndex(string current)
        {
            if (string.IsNullOrWhiteSpace(current)) return "A";
            string c = current.Trim().ToUpperInvariant();
            if (c.Length == 0 || c.Any(ch => ch < 'A' || ch > 'Z')) return c + "+";
            char[] a = c.ToCharArray();
            for (int i = a.Length - 1; i >= 0; i--)
            {
                if (a[i] < 'Z') { a[i]++; return new string(a); }
                a[i] = 'A';
            }
            return "A" + new string(a);
        }

        /// <summary>Nouveau document, son indice A envoye pour visa a la date donnee.</summary>
        public static ProjectDocument Create(DocumentRegisterFile reg, DateTime issuedOn)
        {
            if (reg == null) throw new ArgumentNullException(nameof(reg));
            var d = new ProjectDocument { Number = reg.Documents.Count == 0 ? 1 : reg.Documents.Max(x => x.Number) + 1, Kind = "Plan" };
            d.Revisions.Add(new DocRevision { Index = "A", IssuedOn = issuedOn.Date });
            reg.Documents.Add(d);
            return d;
        }

        /// <summary>Nouvel indice. Refuse tant que le visa du dernier indice est attendu, ou avant la date du dernier envoi.</summary>
        public static string AddRevision(ProjectDocument d, DateTime issuedOn, string note, out DocRevision added)
        {
            added = null;
            if (d == null) return "Choisissez un document.";
            DocRevision cur = d.Current;
            if (cur != null && cur.Visa == DocVisa.Pending)
                return "Le visa de l'indice " + cur.Index + " est encore attendu : saisissez-le avant d'envoyer un nouvel indice.";
            if (cur != null && issuedOn.Date < cur.IssuedOn.Date)
                return "Date antérieure à l'envoi de l'indice " + cur.Index + " (" + cur.IssuedOn.ToString("dd/MM/yyyy", Fr) + ").";
            added = new DocRevision { Index = NextIndex(cur?.Index), IssuedOn = issuedOn.Date, Note = string.IsNullOrWhiteSpace(note) ? null : note.Trim() };
            d.Revisions.Add(added);
            return null;
        }

        /// <summary>Visa du dernier indice. Un visa (sauf « pour information ») demande le nom du viseur et une date non anterieure a l'envoi.</summary>
        public static string SetVisa(ProjectDocument d, DocVisa visa, string by, DateTime on, string comments)
        {
            DocRevision cur = d?.Current;
            if (cur == null) return "Aucun indice envoyé pour ce document.";
            if (visa == DocVisa.Pending)
            {
                cur.Visa = DocVisa.Pending;
                cur.VisaBy = null;
                cur.VisaOn = null;
                return null;
            }
            if (visa != DocVisa.ForInfo && string.IsNullOrWhiteSpace(by)) return "Indiquez qui a visé (nom ou organisme).";
            if (on.Date < cur.IssuedOn.Date) return "Date du visa antérieure à l'envoi de l'indice " + cur.Index + ".";
            if ((visa == DocVisa.Rejected || visa == DocVisa.ApprovedWithComments) && string.IsNullOrWhiteSpace(comments) && string.IsNullOrWhiteSpace(cur.Comments))
                return "Écrivez les observations (obligatoires pour un visa avec observations ou un refus).";
            cur.Visa = visa;
            cur.VisaBy = string.IsNullOrWhiteSpace(by) ? null : by.Trim();
            cur.VisaOn = on.Date;
            if (!string.IsNullOrWhiteSpace(comments)) cur.Comments = comments.Trim();
            return null;
        }

        /// <summary>Supprime le dernier indice (erreur de saisie) s'il n'est pas encore vise ; jamais l'indice unique.</summary>
        public static string DeleteLastRevision(ProjectDocument d)
        {
            if (d == null || d.Revisions.Count == 0) return "Choisissez un document.";
            if (d.Revisions.Count == 1) return "C'est le seul indice : supprimez plutôt le document.";
            if (d.Current.Visa != DocVisa.Pending) return "L'indice " + d.Current.Index + " est déjà visé : il reste dans l'historique.";
            d.Revisions.RemoveAt(d.Revisions.Count - 1);
            return null;
        }

        /// <summary>Supprime un document jamais vise (erreur de saisie). Un document vise garde sa trace.</summary>
        public static string Delete(DocumentRegisterFile reg, ProjectDocument d)
        {
            if (reg == null || d == null) return "Choisissez un document.";
            if (d.Revisions.Any(v => v.Visa != DocVisa.Pending)) return "Ce document a déjà été visé : il reste dans le registre (historique des visas).";
            reg.Documents.Remove(d);
            return null;
        }

        public static DocumentSummary Summarize(DocumentRegisterFile reg, DateTime today)
        {
            var s = new DocumentSummary();
            foreach (ProjectDocument d in reg?.Documents ?? new List<ProjectDocument>())
            {
                s.Total++;
                DocRevision cur = d.Current;
                if (cur == null) { s.NotIssued++; continue; }
                switch (cur.Visa)
                {
                    case DocVisa.Pending: s.Pending++; break;
                    case DocVisa.Rejected: s.Rejected++; break;
                    case DocVisa.ForInfo: s.ForInfo++; break;
                    case DocVisa.ApprovedWithComments: s.WithComments++; s.ForConstruction++; break;
                    case DocVisa.Approved: s.ForConstruction++; break;
                }
                if (d.IsVisaLate(today, reg.VisaDelayDays)) s.Late++;
            }
            return s;
        }
    }

    /// <summary>Demande d'export du registre (PDF + Excel).</summary>
    public sealed class DocumentExportRequest
    {
        public string ProjectFilePath { get; set; }
        public string ProjectTitle { get; set; }
        public DateTime Today { get; set; }
        public DocumentRegisterFile Register { get; set; }

        public string FileStem
        {
            get
            {
                string stem = Path.GetFileName(ProjectFilePath ?? "projet");
                if (stem.EndsWith(ProjectFile.Extension, StringComparison.OrdinalIgnoreCase)) stem = stem.Substring(0, stem.Length - ProjectFile.Extension.Length);
                return stem + "_Registre_documents";
            }
        }
    }
}

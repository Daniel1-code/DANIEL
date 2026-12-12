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
    public enum RiskStatus
    {
        Open,
        /// <summary>Sous surveillance : mesure en place, on attend de voir.</summary>
        Watched,
        Closed
    }

    /// <summary>Risque du chantier (0.139.0). Probabilite et gravite de 1 a 4, notees par l'utilisateur.</summary>
    public sealed class RiskItem
    {
        [JsonPropertyName("numero")] public int Number { get; set; }
        [JsonPropertyName("creeLe")] public DateTime CreatedOn { get; set; }
        [JsonPropertyName("titre")] public string Title { get; set; }
        [JsonPropertyName("description")] public string Description { get; set; }
        [JsonPropertyName("categorie")] public string Category { get; set; }
        [JsonPropertyName("lot")] public string Lot { get; set; }
        [JsonPropertyName("responsable")] public string Owner { get; set; }
        /// <summary>1 peu probable ... 4 tres probable.</summary>
        [JsonPropertyName("probabilite")] public int Probability { get; set; } = 1;
        /// <summary>1 faible ... 4 tres grave.</summary>
        [JsonPropertyName("gravite")] public int Impact { get; set; } = 1;
        [JsonPropertyName("mesures")] public string Mitigation { get; set; }
        [JsonPropertyName("echeance")] public DateTime? DueDate { get; set; }
        /// <summary>Cout possible si le risque survient (saisi ; null = non estime).</summary>
        [JsonPropertyName("coutPossible")] public decimal? CostImpact { get; set; }
        /// <summary>Retard possible en jours si le risque survient (saisi ; null = non estime).</summary>
        [JsonPropertyName("retardPossibleJours")] public int? DelayDays { get; set; }
        [JsonPropertyName("statut")] public RiskStatus Status { get; set; } = RiskStatus.Open;
        [JsonPropertyName("clotureLe")] public DateTime? ClosedOn { get; set; }

        [JsonIgnore] public int Score => Clamp(Probability) * Clamp(Impact);
        [JsonIgnore] public string LevelText => LevelName(Score);
        [JsonIgnore] public string StatusText => Status == RiskStatus.Open ? "Ouvert" : Status == RiskStatus.Watched ? "Sous surveillance" : "Clos";
        public bool IsOverdue(DateTime today) => Status != RiskStatus.Closed && DueDate.HasValue && DueDate.Value.Date < today.Date;

        public static int Clamp(int v) => Math.Max(1, Math.Min(4, v));

        /// <summary>Note = probabilite × gravite (1 a 16) : 1-3 faible, 4-6 moyen, 8-9 eleve, 12-16 critique.</summary>
        public static string LevelName(int score) => score >= 12 ? "Critique" : score >= 8 ? "Élevé" : score >= 4 ? "Moyen" : "Faible";
    }

    /// <summary>Participant a une reunion.</summary>
    public sealed class MeetingAttendee
    {
        [JsonPropertyName("nom")] public string Name { get; set; }
        [JsonPropertyName("entreprise")] public string Company { get; set; }
        [JsonPropertyName("role")] public string Role { get; set; }
        [JsonPropertyName("present")] public bool Present { get; set; } = true;
    }

    /// <summary>Reunion de chantier et son compte rendu (0.139.0).</summary>
    public sealed class Meeting
    {
        [JsonPropertyName("numero")] public int Number { get; set; }
        [JsonPropertyName("date")] public DateTime Date { get; set; }
        [JsonPropertyName("type")] public string Kind { get; set; }
        [JsonPropertyName("lieu")] public string Place { get; set; }
        [JsonPropertyName("participants")] public List<MeetingAttendee> Attendees { get; set; } = new List<MeetingAttendee>();
        /// <summary>Points abordes (texte libre du compte rendu).</summary>
        [JsonPropertyName("compteRendu")] public string Notes { get; set; }
        [JsonPropertyName("prochaineReunion")] public DateTime? NextMeeting { get; set; }
        [JsonPropertyName("diffusePar")] public string ValidatedBy { get; set; }
        [JsonPropertyName("diffuseLe")] public DateTime? ValidatedOn { get; set; }

        [JsonIgnore] public bool IsValidated => ValidatedOn.HasValue;
    }

    [JsonConverter(typeof(JsonStringEnumConverter))]
    public enum ActionStatus
    {
        Open,
        Done,
        Cancelled
    }

    /// <summary>Action a mener : decidee en reunion et/ou pour reduire un risque (0.139.0).</summary>
    public sealed class ActionItem
    {
        [JsonPropertyName("numero")] public int Number { get; set; }
        [JsonPropertyName("creeeLe")] public DateTime CreatedOn { get; set; }
        [JsonPropertyName("reunion")] public int? MeetingNumber { get; set; }
        [JsonPropertyName("risque")] public int? RiskNumber { get; set; }
        [JsonPropertyName("texte")] public string Text { get; set; }
        [JsonPropertyName("responsable")] public string Owner { get; set; }
        [JsonPropertyName("entreprise")] public string Company { get; set; }
        [JsonPropertyName("echeance")] public DateTime? DueDate { get; set; }
        [JsonPropertyName("statut")] public ActionStatus Status { get; set; } = ActionStatus.Open;
        [JsonPropertyName("faiteLe")] public DateTime? DoneOn { get; set; }
        [JsonPropertyName("note")] public string Note { get; set; }

        [JsonIgnore] public bool IsOpen => Status == ActionStatus.Open;
        public bool IsOverdue(DateTime today) => IsOpen && DueDate.HasValue && DueDate.Value.Date < today.Date;
        [JsonIgnore] public string StatusText => Status == ActionStatus.Open ? "À faire" : Status == ActionStatus.Done ? "Faite" : "Annulée";
    }

    public sealed class MeetingRiskRegister
    {
        [JsonPropertyName("schemaVersion")] public int SchemaVersion { get; set; } = 1;
        [JsonPropertyName("risques")] public List<RiskItem> Risks { get; set; } = new List<RiskItem>();
        [JsonPropertyName("reunions")] public List<Meeting> Meetings { get; set; } = new List<Meeting>();
        [JsonPropertyName("actions")] public List<ActionItem> Actions { get; set; } = new List<ActionItem>();

        [JsonIgnore] public int NextRisk => (Risks.Count == 0 ? 0 : Risks.Max(r => r.Number)) + 1;
        [JsonIgnore] public int NextMeeting => (Meetings.Count == 0 ? 0 : Meetings.Max(r => r.Number)) + 1;
        [JsonIgnore] public int NextAction => (Actions.Count == 0 ? 0 : Actions.Max(r => r.Number)) + 1;

        public Meeting MeetingOf(int? n) => n.HasValue ? Meetings.FirstOrDefault(m => m.Number == n.Value) : null;
        public RiskItem RiskOf(int? n) => n.HasValue ? Risks.FirstOrDefault(m => m.Number == n.Value) : null;
    }

    public static class MeetingRiskStore
    {
        public const string Suffix = "_DanCI_risques_reunions.json";

        public static string PathFor(string projectFilePath)
        {
            string stem = Path.GetFileName(projectFilePath ?? "projet");
            if (stem.EndsWith(ProjectFile.Extension, StringComparison.OrdinalIgnoreCase)) stem = stem.Substring(0, stem.Length - ProjectFile.Extension.Length);
            return Path.Combine(Path.GetDirectoryName(projectFilePath ?? string.Empty) ?? string.Empty, stem + Suffix);
        }

        /// <summary>Absent : registre vide. Illisible : null et un message.</summary>
        public static MeetingRiskRegister Load(string path, List<BoqIssue> issues)
        {
            if (string.IsNullOrEmpty(path) || !File.Exists(path)) return new MeetingRiskRegister();
            MeetingRiskRegister r = ConfigurationLoader.ReadText<MeetingRiskRegister>(File.ReadAllText(path), Path.GetFileName(path), issues);
            if (r != null)
            {
                r.Risks = (r.Risks ?? new List<RiskItem>()).Where(x => x != null).ToList();
                r.Meetings = (r.Meetings ?? new List<Meeting>()).Where(x => x != null).ToList();
                r.Actions = (r.Actions ?? new List<ActionItem>()).Where(x => x != null).ToList();
                foreach (Meeting m in r.Meetings) m.Attendees = (m.Attendees ?? new List<MeetingAttendee>()).Where(a => a != null).ToList();
            }
            return r;
        }

        public static void Save(string path, MeetingRiskRegister register)
        {
            if (register == null) throw new ArgumentNullException(nameof(register));
            Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(path)));
            string temp = path + ".tmp";
            File.WriteAllText(temp, JsonSerializer.Serialize(register, BoqJson.Options), new UTF8Encoding(false));
            if (File.Exists(path)) File.Replace(temp, path, null);
            else File.Move(temp, path);
        }
    }

    public sealed class MeetingRiskSummary
    {
        public int Meetings { get; set; }
        public int RisksOpen { get; set; }
        public int RisksCritical { get; set; }
        public int RisksHigh { get; set; }
        public int RisksOverdue { get; set; }
        public decimal OpenRiskCost { get; set; }
        public int OpenRisksWithoutCost { get; set; }
        public int ActionsOpen { get; set; }
        public int ActionsOverdue { get; set; }
        public int ActionsDone { get; set; }
    }

    /// <summary>Operations sur les risques, reunions et actions (0.139.0). Rien n'est suppose.</summary>
    public static class MeetingRiskBook
    {
        public static readonly string[] MeetingKinds =
            { "Réunion de chantier", "Réunion avec le maître d'ouvrage", "Réunion de lancement", "Réunion technique", "Réunion de sécurité", "Pré-réception / OPR" };

        public static readonly string[] RiskCategories =
            { "Délais", "Coûts", "Sécurité", "Qualité", "Technique", "Approvisionnement", "Main-d'œuvre", "Météo", "Administratif", "Environnement" };

        public static RiskItem CreateRisk(MeetingRiskRegister reg, DateTime today)
        {
            if (reg == null) throw new ArgumentNullException(nameof(reg));
            var r = new RiskItem { Number = reg.NextRisk, CreatedOn = today.Date, Title = "Nouveau risque" };
            reg.Risks.Add(r);
            return r;
        }

        public static string SetRiskStatus(RiskItem r, RiskStatus status, DateTime today)
        {
            if (r == null) return "Aucun risque choisi.";
            if (status == RiskStatus.Closed && r.Status != RiskStatus.Closed) r.ClosedOn = today.Date;
            if (status != RiskStatus.Closed) r.ClosedOn = null;
            r.Status = status;
            return null;
        }

        /// <summary>Supprime un risque sans action liee (null si fait).</summary>
        public static string DeleteRisk(MeetingRiskRegister reg, RiskItem r)
        {
            if (reg == null || r == null) return "Aucun risque choisi.";
            if (reg.Actions.Any(a => a.RiskNumber == r.Number)) return "Des actions sont liées à ce risque : passez-le « Clos » plutôt que de le supprimer.";
            reg.Risks.Remove(r);
            return null;
        }

        /// <summary>Cree une reunion ; reprend les participants de la reunion precedente si demande (marques presents).</summary>
        public static Meeting CreateMeeting(MeetingRiskRegister reg, DateTime date, bool copyAttendees)
        {
            if (reg == null) throw new ArgumentNullException(nameof(reg));
            var m = new Meeting { Number = reg.NextMeeting, Date = date.Date, Kind = MeetingKinds[0] };
            if (copyAttendees)
            {
                Meeting prev = reg.Meetings.Where(x => x.Date <= date.Date).OrderByDescending(x => x.Date).ThenByDescending(x => x.Number).FirstOrDefault()
                               ?? reg.Meetings.OrderByDescending(x => x.Number).FirstOrDefault();
                if (prev != null)
                {
                    m.Attendees = prev.Attendees.Select(a => new MeetingAttendee { Name = a.Name, Company = a.Company, Role = a.Role, Present = true }).ToList();
                    m.Kind = prev.Kind;
                    m.Place = prev.Place;
                }
            }
            reg.Meetings.Add(m);
            return m;
        }

        /// <summary>Diffusion du compte rendu : il n'est plus modifiable (null si fait).</summary>
        public static string ValidateMeeting(Meeting m, string by, DateTime when)
        {
            if (m == null) return "Aucune réunion choisie.";
            if (m.IsValidated) return "Ce compte rendu est déjà diffusé.";
            if (string.IsNullOrWhiteSpace(by)) return "Indiquez le nom de la personne qui diffuse le compte rendu.";
            m.ValidatedBy = by.Trim();
            m.ValidatedOn = when;
            return null;
        }

        public static string DeleteMeeting(MeetingRiskRegister reg, Meeting m)
        {
            if (reg == null || m == null) return "Aucune réunion choisie.";
            if (m.IsValidated) return "Un compte rendu diffusé ne peut pas être supprimé.";
            if (reg.Actions.Any(a => a.MeetingNumber == m.Number)) return "Des actions ont été décidées dans cette réunion : supprimez-les ou annulez-les d'abord.";
            reg.Meetings.Remove(m);
            return null;
        }

        /// <summary>Nouvelle action (liee a une reunion non diffusee et/ou a un risque).</summary>
        public static string AddAction(MeetingRiskRegister reg, string text, Meeting meeting, RiskItem risk, DateTime today, out ActionItem created)
        {
            created = null;
            if (reg == null) return "Registre absent.";
            if (string.IsNullOrWhiteSpace(text)) return "Décrivez l'action à mener.";
            if (meeting != null && meeting.IsValidated) return "Le compte rendu de cette réunion est diffusé : créez l'action dans une nouvelle réunion.";
            created = new ActionItem
            {
                Number = reg.NextAction, CreatedOn = (meeting?.Date ?? today).Date, MeetingNumber = meeting?.Number, RiskNumber = risk?.Number, Text = text.Trim()
            };
            reg.Actions.Add(created);
            return null;
        }

        public static string SetActionStatus(ActionItem a, ActionStatus status, DateTime when)
        {
            if (a == null) return "Aucune action choisie.";
            a.Status = status;
            a.DoneOn = status == ActionStatus.Done ? when.Date : (DateTime?)null;
            return null;
        }

        public static string DeleteAction(MeetingRiskRegister reg, ActionItem a)
        {
            if (reg == null || a == null) return "Aucune action choisie.";
            if (reg.MeetingOf(a.MeetingNumber)?.IsValidated == true) return "Action d'un compte rendu diffusé : annulez-la plutôt que de la supprimer.";
            reg.Actions.Remove(a);
            return null;
        }

        /// <summary>Actions a reprendre dans le compte rendu : decidees dans cette reunion, plus celles d'avant encore ouvertes a sa date.</summary>
        public static List<ActionItem> ActionsFor(MeetingRiskRegister reg, Meeting m)
        {
            if (reg == null || m == null) return new List<ActionItem>();
            return reg.Actions.Where(a => a.MeetingNumber == m.Number
                                          || (a.CreatedOn.Date <= m.Date.Date && a.MeetingNumber != m.Number &&
                                              (a.IsOpen || (a.DoneOn.HasValue && a.DoneOn.Value.Date > m.Date.Date) )
                                              && a.Status != ActionStatus.Cancelled))
                .OrderBy(a => a.MeetingNumber == m.Number ? 1 : 0).ThenBy(a => a.Number).ToList();
        }

        public static MeetingRiskSummary Summarize(MeetingRiskRegister reg, DateTime today)
        {
            var s = new MeetingRiskSummary();
            if (reg == null) return s;
            s.Meetings = reg.Meetings.Count;
            foreach (RiskItem r in reg.Risks.Where(r => r.Status != RiskStatus.Closed))
            {
                s.RisksOpen++;
                if (r.Score >= 12) s.RisksCritical++;
                else if (r.Score >= 8) s.RisksHigh++;
                if (r.IsOverdue(today)) s.RisksOverdue++;
                if (r.CostImpact.HasValue) s.OpenRiskCost += r.CostImpact.Value; else s.OpenRisksWithoutCost++;
            }
            s.ActionsOpen = reg.Actions.Count(a => a.IsOpen);
            s.ActionsOverdue = reg.Actions.Count(a => a.IsOverdue(today));
            s.ActionsDone = reg.Actions.Count(a => a.Status == ActionStatus.Done);
            return s;
        }
    }

    /// <summary>
    /// Export : sans <see cref="MeetingNumber"/>, registre complet (risques, actions, reunions) en PDF + Excel ;
    /// avec, compte rendu PDF de cette reunion.
    /// </summary>
    public sealed class MeetingRiskExportRequest
    {
        public string ProjectFilePath { get; set; }
        public string ProjectTitle { get; set; }
        public string Currency { get; set; }
        public DateTime Today { get; set; }
        public MeetingRiskRegister Register { get; set; }
        public int? MeetingNumber { get; set; }

        public string FileStem
        {
            get
            {
                string stem = Path.GetFileName(ProjectFilePath ?? "projet");
                if (stem.EndsWith(ProjectFile.Extension, StringComparison.OrdinalIgnoreCase)) stem = stem.Substring(0, stem.Length - ProjectFile.Extension.Length);
                return stem + (MeetingNumber.HasValue ? "_Compte_rendu_" + MeetingNumber.Value.ToString("00") : "_Risques_et_actions");
            }
        }
    }
}

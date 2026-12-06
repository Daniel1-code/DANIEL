using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json.Serialization;
using DanCI.BOQ.Core.Model;

namespace DanCI.BOQ.Core.Validation
{
    /// <summary>Les trois etapes du circuit, dans l'ordre.</summary>
    public enum ApprovalStep
    {
        /// <summary>Le metreur atteste le metre (quantites).</summary>
        Takeoff = 1,
        /// <summary>L'economiste atteste les prix.</summary>
        Prices = 2,
        /// <summary>Le responsable valide le devis (bon pour envoi).</summary>
        Approval = 3
    }

    /// <summary>Equipe du projet : comptes Windows par role. Equipe vide = circuit libre (toute personne peut viser, tout est trace).</summary>
    public sealed class ProjectTeam
    {
        [JsonPropertyName("metreurs")] public List<string> Preparers { get; set; } = new List<string>();
        [JsonPropertyName("economistes")] public List<string> Economists { get; set; } = new List<string>();
        [JsonPropertyName("responsables")] public List<string> Approvers { get; set; } = new List<string>();
        /// <summary>Quatre yeux : le responsable ne valide pas un devis dont il a lui-meme vise le metre ou les prix.</summary>
        [JsonPropertyName("quatreYeux")] public bool FourEyes { get; set; } = true;

        [JsonIgnore] public bool IsDefined => Preparers.Count + Economists.Count + Approvers.Count > 0;

        public List<string> For(ApprovalStep s) => s == ApprovalStep.Takeoff ? Preparers : s == ApprovalStep.Prices ? Economists : Approvers;
    }

    /// <summary>Un evenement du journal (jamais modifie ni supprime).</summary>
    public sealed class ApprovalEvent
    {
        [JsonPropertyName("date")] public DateTime Date { get; set; }
        [JsonPropertyName("compte")] public string User { get; set; }
        [JsonPropertyName("etape")] public ApprovalStep Step { get; set; }
        /// <summary>« vise » ou « correction » (demande de correction, renvoie le devis a l'etape).</summary>
        [JsonPropertyName("action")] public string Action { get; set; }
        [JsonPropertyName("empreinteMetre")] public string Fingerprint { get; set; }
        [JsonPropertyName("empreintePrix")] public string PriceHash { get; set; }
        [JsonPropertyName("totalHT")] public decimal TotalExcludingVat { get; set; }
        [JsonPropertyName("totalTTC")] public decimal TotalIncludingVat { get; set; }
        [JsonPropertyName("indice")] public string Revision { get; set; }
        [JsonPropertyName("commentaire")] public string Comment { get; set; }
    }

    /// <summary>Circuit de validation du projet (fichier projet).</summary>
    public sealed class ApprovalData
    {
        [JsonPropertyName("equipe")] public ProjectTeam Team { get; set; } = new ProjectTeam();
        [JsonPropertyName("journal")] public List<ApprovalEvent> Events { get; set; } = new List<ApprovalEvent>();
        [JsonIgnore] public bool IsEmpty => !Team.IsDefined && Events.Count == 0 && Team.FourEyes;
    }

    public enum StepStatus { ToDo, Done, Stale, Rejected }

    /// <summary>Etat d'une etape pour le devis actuel.</summary>
    public sealed class StepState
    {
        public ApprovalStep Step { get; set; }
        public StepStatus Status { get; set; }
        public ApprovalEvent Event { get; set; }
        public string Text { get; set; }
        public string Color => Status == StepStatus.Done ? "#2EBD6B" : Status == StepStatus.Stale ? "#FFC21A" : Status == StepStatus.Rejected ? "#F0306E" : "#8FA6C8";
    }

    /// <summary>Etat du circuit pour le devis actuel.</summary>
    public sealed class ApprovalState
    {
        public List<StepState> Steps { get; } = new List<StepState>();
        public bool IsApproved => Steps.All(s => s.Status == StepStatus.Done);
        public bool IsUsed { get; set; }
        public string Summary { get; set; }
        /// <summary>Mention des exports : null si le circuit n'est pas utilise.</summary>
        public string ExportNotice { get; set; }
        public StepState Of(ApprovalStep s) => Steps.First(x => x.Step == s);
    }

    /// <summary>
    /// Roles et validation : metreur (metre), economiste (prix), responsable (validation). Chaque visa est
    /// lie a l'empreinte du metre et a celle des prix : si les quantites ou les prix changent ensuite, le visa
    /// devient « perime » et l'etape est a refaire. Le journal garde tout (qui, quand, quoi, sur quel devis).
    /// </summary>
    public static class ApprovalWorkflow
    {
        private static readonly CultureInfo Fr = CultureInfo.GetCultureInfo("fr-FR");

        public static string StepName(ApprovalStep s) => s == ApprovalStep.Takeoff ? "Métré" : s == ApprovalStep.Prices ? "Prix" : "Validation du devis";
        public static string RoleName(ApprovalStep s) => s == ApprovalStep.Takeoff ? "métreur" : s == ApprovalStep.Prices ? "économiste" : "responsable";

        /// <summary>Empreinte des prix : prix unitaires des lignes, majorations et TVA (pas les quantites).</summary>
        public static string PriceHash(BoqResult boq)
        {
            if (boq == null) return string.Empty;
            var sb = new StringBuilder();
            foreach (BoqLine l in boq.AllLines.OrderBy(l => l.Code, StringComparer.Ordinal))
                sb.Append(l.Code).Append('|').Append(l.UnitPrice?.ToString("0.####", CultureInfo.InvariantCulture) ?? "-").Append('\n');
            foreach (MarkupLine m in boq.Markups) sb.Append("M|").Append(m.Code).Append('|').Append(m.Percent.ToString("0.####", CultureInfo.InvariantCulture)).Append('\n');
            sb.Append("TVA|").Append(boq.VatPercent.ToString("0.####", CultureInfo.InvariantCulture)).Append('|').Append(boq.Currency);
            using (var sha = SHA256.Create())
                return BitConverter.ToString(sha.ComputeHash(Encoding.UTF8.GetBytes(sb.ToString()))).Replace("-", string.Empty).Substring(0, 16);
        }

        private static string Short(string account)
        {
            string a = (account ?? string.Empty).Trim();
            int i = a.LastIndexOf('\\');
            return i >= 0 ? a.Substring(i + 1) : a;
        }

        private static bool Same(string a, string b) => string.Equals(Short(a), Short(b), StringComparison.OrdinalIgnoreCase);

        /// <summary>Etat de chaque etape pour le devis actuel (empreintes courantes).</summary>
        public static ApprovalState Evaluate(ApprovalData data, string fingerprint, string priceHash)
        {
            data = data ?? new ApprovalData();
            var state = new ApprovalState { IsUsed = data.Events.Count > 0 || data.Team.IsDefined };
            bool previousOk = true;
            foreach (ApprovalStep step in new[] { ApprovalStep.Takeoff, ApprovalStep.Prices, ApprovalStep.Approval })
            {
                ApprovalEvent last = data.Events.Where(e => e.Step == step).OrderBy(e => e.Date).LastOrDefault();
                var s = new StepState { Step = step, Event = last };
                bool sameQty = last != null && last.Fingerprint == fingerprint;
                bool samePrice = last != null && (step == ApprovalStep.Takeoff || last.PriceHash == priceHash);
                if (last == null) { s.Status = StepStatus.ToDo; s.Text = "à faire (" + RoleName(step) + ")"; }
                else if (last.Action == "correction") { s.Status = StepStatus.Rejected; s.Text = "correction demandée par " + Short(last.User) + " le " + last.Date.ToString("dd/MM/yyyy", Fr) + (string.IsNullOrWhiteSpace(last.Comment) ? string.Empty : " : " + last.Comment); }
                else if (!sameQty || !samePrice || !previousOk)
                {
                    s.Status = StepStatus.Stale;
                    s.Text = "visé par " + Short(last.User) + " le " + last.Date.ToString("dd/MM/yyyy", Fr) + " — PÉRIMÉ : " +
                             (!sameQty ? "le métré a changé depuis" : !samePrice ? "les prix ont changé depuis" : "une étape précédente est à refaire");
                }
                else { s.Status = StepStatus.Done; s.Text = "visé par " + Short(last.User) + " le " + last.Date.ToString("dd/MM/yyyy à HH:mm", Fr); }
                previousOk = s.Status == StepStatus.Done;
                state.Steps.Add(s);
            }
            if (state.IsApproved)
            {
                ApprovalEvent a = state.Of(ApprovalStep.Approval).Event;
                state.Summary = "Devis VALIDÉ par " + Short(a.User) + " le " + a.Date.ToString("dd/MM/yyyy", Fr);
                state.ExportNotice = state.Summary + " (métré : " + Short(state.Of(ApprovalStep.Takeoff).Event.User) + ", prix : " + Short(state.Of(ApprovalStep.Prices).Event.User) + ")";
            }
            else
            {
                StepState next = state.Steps.First(x => x.Status != StepStatus.Done);
                state.Summary = "Devis NON validé — prochaine étape : " + StepName(next.Step) + " (" + RoleName(next.Step) + ")";
                state.ExportNotice = state.IsUsed ? "PROJET DE DEVIS — non validé (" + StepName(next.Step).ToLowerInvariant() + " à viser)" : null;
            }
            return state;
        }

        /// <summary>Le compte peut-il agir sur cette etape ? null = oui, sinon la raison.</summary>
        public static string CanAct(ApprovalData data, ApprovalState state, ApprovalStep step, string user, bool reject = false)
        {
            data = data ?? new ApprovalData();
            if (data.Team.IsDefined)
            {
                // Role sans personne designee : etape ouverte a tous (tout reste trace au journal).
                List<string> allowed = data.Team.For(step);
                if (allowed.Count > 0 && !allowed.Any(a => Same(a, user)))
                    return "le compte « " + Short(user) + " » n'a pas le rôle de " + RoleName(step) + " sur ce projet (" + string.Join(", ", allowed) + ").";
            }
            if (reject) return null;
            foreach (StepState before in state.Steps.Where(s => s.Step < step))
                if (before.Status != StepStatus.Done) return "l'étape « " + StepName(before.Step) + " » doit d'abord être visée (" + before.Text + ").";
            if (step == ApprovalStep.Approval && data.Team.FourEyes && data.Team.IsDefined)
            {
                var others = state.Steps.Where(s => s.Step != ApprovalStep.Approval && s.Event != null && Same(s.Event.User, user)).ToList();
                if (others.Count > 0)
                    return "règle des quatre yeux : vous avez visé « " + StepName(others[0].Step) + " » ; la validation du devis revient à un autre responsable.";
            }
            return null;
        }

        /// <summary>Ajoute un visa (ou une demande de correction) au journal. Renvoie null si c'est fait, sinon la raison du refus.</summary>
        public static string Record(ApprovalData data, ApprovalStep step, string user, bool reject, string comment, string fingerprint, string priceHash,
            decimal totalHt, decimal totalTtc, string revision, DateTime now)
        {
            ApprovalState state = Evaluate(data, fingerprint, priceHash);
            string refused = CanAct(data, state, step, user, reject);
            if (refused != null) return refused;
            if (reject && string.IsNullOrWhiteSpace(comment)) return "indiquez ce qui est à corriger (commentaire obligatoire).";
            data.Events.Add(new ApprovalEvent
            {
                Date = now, User = Short(user), Step = step, Action = reject ? "correction" : "vise", Fingerprint = fingerprint, PriceHash = priceHash,
                TotalExcludingVat = totalHt, TotalIncludingVat = totalTtc, Revision = revision, Comment = string.IsNullOrWhiteSpace(comment) ? null : comment.Trim()
            });
            return null;
        }

        /// <summary>Ligne du journal, lisible.</summary>
        public static string Describe(ApprovalEvent e, string currency = null) =>
            e.Date.ToString("dd/MM/yyyy HH:mm", Fr) + " · " + e.User + " · " + StepName(e.Step) + " · " + (e.Action == "correction" ? "CORRECTION DEMANDÉE" : "visé") +
            " · indice " + (string.IsNullOrWhiteSpace(e.Revision) ? "—" : e.Revision) + " · TTC " + e.TotalIncludingVat.ToString("N2", Fr) + (currency == null ? string.Empty : " " + currency) +
            (string.IsNullOrWhiteSpace(e.Comment) ? string.Empty : " · « " + e.Comment + " »");
    }
}

using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using DanCI.BOQ.Core.Configuration;
using DanCI.BOQ.Core.Model;

namespace DanCI.BOQ.Core.Contract
{
    /// <summary>Decompte d'un sous-traitant : avancement cumule saisi, montants calcules, paiement pointe (0.138.0).</summary>
    public sealed class SubcontractStatement
    {
        [JsonPropertyName("numero")] public int Number { get; set; }
        [JsonPropertyName("date")] public DateTime Date { get; set; }
        /// <summary>Montant HT des travaux executes, cumule depuis le debut (saisi).</summary>
        [JsonPropertyName("cumulHT")] public decimal CumulativeWorks { get; set; }
        /// <summary>Retenue de garantie cumulee (calculee a la creation).</summary>
        [JsonPropertyName("retenueCumulee")] public decimal CumulativeRetention { get; set; }
        /// <summary>Remboursement d'avance cumule (calcule a la creation).</summary>
        [JsonPropertyName("avanceRembourseeCumulee")] public decimal CumulativeAdvanceRepaid { get; set; }
        /// <summary>Net HT a payer pour ce decompte = net cumule − net cumule precedent.</summary>
        [JsonPropertyName("netHT")] public decimal NetDue { get; set; }
        [JsonPropertyName("payeLe")] public DateTime? PaidOn { get; set; }
        [JsonPropertyName("montantPaye")] public decimal? PaidAmount { get; set; }
        [JsonPropertyName("note")] public string Note { get; set; }

        [JsonIgnore] public decimal NetCumulative => CumulativeWorks - CumulativeRetention - CumulativeAdvanceRepaid;
        [JsonIgnore] public bool IsPaid => PaidOn.HasValue;
    }

    [JsonConverter(typeof(JsonStringEnumConverter))]
    public enum SubcontractStatus
    {
        Draft,
        Active,
        Finished,
        Terminated
    }

    /// <summary>Contrat de sous-traitance. Tous les montants et dates sont saisis par l'utilisateur.</summary>
    public sealed class Subcontract
    {
        [JsonPropertyName("numero")] public int Number { get; set; }
        [JsonPropertyName("entreprise")] public string Company { get; set; }
        [JsonPropertyName("metier")] public string Trade { get; set; }
        [JsonPropertyName("contact")] public string Contact { get; set; }
        [JsonPropertyName("telephone")] public string Phone { get; set; }
        [JsonPropertyName("email")] public string Email { get; set; }
        /// <summary>Lots du devis confies (codes), pour rappeler le planning et l'avancement du suivi.</summary>
        [JsonPropertyName("lots")] public List<string> Lots { get; set; } = new List<string>();
        [JsonPropertyName("objet")] public string Scope { get; set; }
        /// <summary>Montant HT du contrat (null : a saisir ; rien n'est deduit du devis).</summary>
        [JsonPropertyName("montantHT")] public decimal? ContractAmount { get; set; }
        [JsonPropertyName("avenantsHT")] public decimal AmendmentsAmount { get; set; }
        [JsonPropertyName("retenuePct")] public decimal RetentionPercent { get; set; }
        [JsonPropertyName("avanceHT")] public decimal AdvanceAmount { get; set; }
        [JsonPropertyName("delaiPaiementJours")] public int? PaymentDelayDays { get; set; }
        [JsonPropertyName("signeLe")] public DateTime? SignedOn { get; set; }
        [JsonPropertyName("debut")] public DateTime? Start { get; set; }
        [JsonPropertyName("fin")] public DateTime? End { get; set; }
        [JsonPropertyName("assuranceValableJusquau")] public DateTime? InsuranceUntil { get; set; }
        [JsonPropertyName("agreeLe")] public DateTime? ApprovedOn { get; set; }
        [JsonPropertyName("statut")] public SubcontractStatus Status { get; set; } = SubcontractStatus.Draft;
        [JsonPropertyName("note")] public string Note { get; set; }
        [JsonPropertyName("decomptes")] public List<SubcontractStatement> Statements { get; set; } = new List<SubcontractStatement>();

        [JsonIgnore] public decimal? UpdatedAmount => ContractAmount.HasValue ? ContractAmount.Value + AmendmentsAmount : (decimal?)null;
        [JsonIgnore] public SubcontractStatement Last => Statements?.OrderBy(s => s.Number).LastOrDefault();
        [JsonIgnore] public decimal Executed => Last?.CumulativeWorks ?? 0m;
        [JsonIgnore] public decimal? ExecutedShare => UpdatedAmount > 0m ? Executed / UpdatedAmount.Value : (decimal?)null;
        /// <summary>Total net des decomptes (avance comprise si versee).</summary>
        [JsonIgnore] public decimal TotalDue => (Statements?.Sum(s => s.NetDue) ?? 0m) + AdvanceAmount;
        [JsonIgnore] public decimal TotalPaid => Statements?.Where(s => s.IsPaid).Sum(s => s.PaidAmount ?? s.NetDue) ?? 0m;
        [JsonIgnore] public decimal Unpaid => Statements?.Where(s => !s.IsPaid).Sum(s => s.NetDue) ?? 0m;
        [JsonIgnore] public decimal RetentionHeld => Last?.CumulativeRetention ?? 0m;

        public string StatusText => Status == SubcontractStatus.Draft ? "En préparation" : Status == SubcontractStatus.Active ? "En cours"
            : Status == SubcontractStatus.Finished ? "Terminé" : "Résilié";

        public DateTime? DueDate(SubcontractStatement s) => PaymentDelayDays.HasValue ? s.Date.AddDays(PaymentDelayDays.Value) : (DateTime?)null;

        public bool IsLate(SubcontractStatement s, DateTime today) => !s.IsPaid && DueDate(s).HasValue && DueDate(s).Value.Date < today.Date;
    }

    public sealed class SubcontractRegister
    {
        [JsonPropertyName("schemaVersion")] public int SchemaVersion { get; set; } = 1;
        [JsonPropertyName("contrats")] public List<Subcontract> Contracts { get; set; } = new List<Subcontract>();
        [JsonIgnore] public int NextNumber => (Contracts.Count == 0 ? 0 : Contracts.Max(c => c.Number)) + 1;
    }

    public static class SubcontractStore
    {
        public const string Suffix = "_DanCI_soustraitants.json";

        public static string PathFor(string projectFilePath)
        {
            string stem = Path.GetFileName(projectFilePath ?? "projet");
            if (stem.EndsWith(ProjectFile.Extension, StringComparison.OrdinalIgnoreCase)) stem = stem.Substring(0, stem.Length - ProjectFile.Extension.Length);
            return Path.Combine(Path.GetDirectoryName(projectFilePath ?? string.Empty) ?? string.Empty, stem + Suffix);
        }

        /// <summary>Absent : registre vide. Illisible : null et un message.</summary>
        public static SubcontractRegister Load(string path, List<BoqIssue> issues)
        {
            if (string.IsNullOrEmpty(path) || !File.Exists(path)) return new SubcontractRegister();
            SubcontractRegister r = ConfigurationLoader.ReadText<SubcontractRegister>(File.ReadAllText(path), Path.GetFileName(path), issues);
            if (r != null)
            {
                r.Contracts = r.Contracts ?? new List<Subcontract>();
                foreach (Subcontract c in r.Contracts)
                {
                    c.Lots = c.Lots ?? new List<string>();
                    c.Statements = c.Statements ?? new List<SubcontractStatement>();
                }
            }
            return r;
        }

        public static void Save(string path, SubcontractRegister register)
        {
            if (register == null) throw new ArgumentNullException(nameof(register));
            Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(path)));
            string temp = path + ".tmp";
            File.WriteAllText(temp, JsonSerializer.Serialize(register, BoqJson.Options), new UTF8Encoding(false));
            if (File.Exists(path)) File.Replace(temp, path, null);
            else File.Move(temp, path);
        }
    }

    /// <summary>Alerte sur un contrat (assurance, agrement, paiement en retard...).</summary>
    public sealed class SubcontractAlert
    {
        public Subcontract Contract { get; set; }
        public string Text { get; set; }
        public bool IsSerious { get; set; }
    }

    public sealed class SubcontractSummary
    {
        public int Count { get; set; }
        public decimal Contracted { get; set; }
        public int WithoutAmount { get; set; }
        public decimal Executed { get; set; }
        public decimal Due { get; set; }
        public decimal Paid { get; set; }
        public decimal Unpaid { get; set; }
        public decimal RetentionHeld { get; set; }
        public List<SubcontractAlert> Alerts { get; } = new List<SubcontractAlert>();
    }

    /// <summary>Operations sur les sous-traitants (0.138.0). Aucun montant n'est suppose.</summary>
    public static class SubcontractBook
    {
        public const int InsuranceWarningDays = 30;

        public static Subcontract Create(SubcontractRegister register, string company)
        {
            if (register == null) throw new ArgumentNullException(nameof(register));
            var c = new Subcontract { Number = register.NextNumber, Company = string.IsNullOrWhiteSpace(company) ? "Nouveau sous-traitant" : company.Trim() };
            register.Contracts.Add(c);
            return c;
        }

        /// <summary>
        /// Ajoute un decompte a partir du montant cumule execute (HT) : retenue = cumul × retenue % ; avance remboursee au
        /// prorata de l'execution (cumul ÷ montant actualise × avance) ; net = net cumule − net cumule precedent.
        /// Renvoie null si fait, sinon le motif.
        /// </summary>
        public static string AddStatement(Subcontract c, DateTime date, decimal cumulativeWorks, out SubcontractStatement created)
        {
            created = null;
            if (c == null) return "Aucun contrat choisi.";
            if (!c.UpdatedAmount.HasValue || c.UpdatedAmount.Value <= 0m) return "Saisissez d'abord le montant HT du contrat.";
            if (cumulativeWorks < 0m) return "Le montant cumulé ne peut pas être négatif.";
            SubcontractStatement last = c.Last;
            if (last != null && date.Date < last.Date.Date) return "La date doit être postérieure au décompte précédent (" + last.Date.ToString("dd/MM/yyyy") + ").";
            if (last != null && cumulativeWorks < last.CumulativeWorks) return "Le cumul ne peut pas baisser (dernier décompte : " + last.CumulativeWorks.ToString("N2") + ").";
            if (cumulativeWorks > c.UpdatedAmount.Value) return "Le cumul dépasse le montant du contrat (" + c.UpdatedAmount.Value.ToString("N2") + ") : passez d'abord un avenant.";
            decimal retention = Math.Round(cumulativeWorks * c.RetentionPercent / 100m, 2);
            decimal repaid = c.AdvanceAmount <= 0m ? 0m : Math.Round(c.AdvanceAmount * Math.Min(1m, cumulativeWorks / c.UpdatedAmount.Value), 2);
            var s = new SubcontractStatement
            {
                Number = (last?.Number ?? 0) + 1, Date = date.Date, CumulativeWorks = cumulativeWorks,
                CumulativeRetention = retention, CumulativeAdvanceRepaid = repaid
            };
            s.NetDue = s.NetCumulative - (last?.NetCumulative ?? 0m);
            c.Statements.Add(s);
            created = s;
            return null;
        }

        public static string MarkPaid(SubcontractStatement s, DateTime when, decimal? amount)
        {
            if (s == null) return "Aucun décompte choisi.";
            if (amount.HasValue && amount.Value < 0m) return "Montant payé invalide.";
            s.PaidOn = when.Date;
            s.PaidAmount = amount ?? s.NetDue;
            return null;
        }

        public static string DeleteLastStatement(Subcontract c)
        {
            SubcontractStatement last = c?.Last;
            if (last == null) return "Aucun décompte.";
            if (last.IsPaid) return "Le dernier décompte est déjà payé : annulez d'abord son paiement.";
            c.Statements.Remove(last);
            return null;
        }

        public static string Delete(SubcontractRegister register, Subcontract c)
        {
            if (register == null || c == null) return "Aucun contrat choisi.";
            if (c.Statements.Count > 0) return "Ce contrat a des décomptes : il ne peut pas être supprimé (passez-le « Résilié » si besoin).";
            register.Contracts.Remove(c);
            return null;
        }

        public static List<SubcontractAlert> Alerts(Subcontract c, DateTime today)
        {
            var list = new List<SubcontractAlert>();
            if (c == null || c.Status == SubcontractStatus.Terminated) return list;
            void A(string t, bool serious) => list.Add(new SubcontractAlert { Contract = c, Text = c.Company + " : " + t, IsSerious = serious });
            if (!c.ContractAmount.HasValue) A("montant du contrat à saisir", false);
            if (c.Status != SubcontractStatus.Finished)
            {
                if (!c.InsuranceUntil.HasValue) A("attestation d'assurance non renseignée", false);
                else if (c.InsuranceUntil.Value.Date < today.Date) A("assurance EXPIRÉE depuis le " + c.InsuranceUntil.Value.ToString("dd/MM/yyyy"), true);
                else if ((c.InsuranceUntil.Value.Date - today.Date).TotalDays <= InsuranceWarningDays) A("assurance expire le " + c.InsuranceUntil.Value.ToString("dd/MM/yyyy"), false);
                if (!c.ApprovedOn.HasValue && c.Status == SubcontractStatus.Active) A("agrément du maître d'ouvrage non renseigné", true);
            }
            foreach (SubcontractStatement s in c.Statements.Where(s => c.IsLate(s, today)))
                A("décompte n° " + s.Number + " non payé, échu le " + c.DueDate(s).Value.ToString("dd/MM/yyyy"), true);
            return list;
        }

        public static SubcontractSummary Summarize(IEnumerable<Subcontract> contracts, DateTime today)
        {
            var s = new SubcontractSummary();
            foreach (Subcontract c in contracts ?? Enumerable.Empty<Subcontract>())
            {
                s.Count++;
                if (c.UpdatedAmount.HasValue) s.Contracted += c.UpdatedAmount.Value; else s.WithoutAmount++;
                s.Executed += c.Executed;
                s.Due += c.Statements.Sum(x => x.NetDue);
                s.Paid += c.TotalPaid;
                s.Unpaid += c.Unpaid;
                s.RetentionHeld += c.RetentionHeld;
                s.Alerts.AddRange(Alerts(c, today));
            }
            return s;
        }
    }

    /// <summary>Demande d'export (PDF + Excel) des sous-traitants.</summary>
    public sealed class SubcontractExportRequest
    {
        public string ProjectFilePath { get; set; }
        public string ProjectTitle { get; set; }
        public string Currency { get; set; }
        public DateTime Today { get; set; }
        public SubcontractRegister Register { get; set; }

        public string FileStem
        {
            get
            {
                string stem = Path.GetFileName(ProjectFilePath ?? "projet");
                if (stem.EndsWith(ProjectFile.Extension, StringComparison.OrdinalIgnoreCase)) stem = stem.Substring(0, stem.Length - ProjectFile.Extension.Length);
                return stem + "_Sous-traitants";
            }
        }
    }
}

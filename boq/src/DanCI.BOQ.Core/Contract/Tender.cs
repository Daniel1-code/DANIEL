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

namespace DanCI.BOQ.Core.Contract
{
    /// <summary>
    /// Pièce administrative ou technique demandée dans un appel d'offres (0.168.0) : fournie ou non,
    /// date de fin de validité (attestations fiscales, sociales...). Tout est saisi par l'utilisateur.
    /// </summary>
    public sealed class TenderPiece
    {
        [JsonPropertyName("piece")] public string Name { get; set; }
        [JsonPropertyName("fournie")] public bool Provided { get; set; }
        [JsonPropertyName("valableJusquAu")] public DateTime? ValidUntil { get; set; }
        [JsonPropertyName("note")] public string Note { get; set; }
    }

    /// <summary>
    /// Dossier d'appel d'offres d'un projet public ou réglementé (0.168.0), modèle des marchés publics d'Afrique
    /// francophone. Deux usages : PRÉPARER le dossier (maître d'ouvrage, bureau d'études : DAO avec BPU et DQE
    /// à prix vides) et RÉPONDRE (entreprise : offre avec BPU et DQE chiffrés). Les quantités et les prix viennent
    /// du BOQ ; le reste est saisi. Aucune référence légale n'est inventée : ce qui n'est pas saisi reste « à compléter ».
    /// Fichier « projet_DanCI_appel_offres.json » à côté du projet ; maquette jamais modifiée.
    /// </summary>
    public sealed class TenderFile
    {
        [JsonPropertyName("schemaVersion")] public int SchemaVersion { get; set; } = 1;

        // ---- Le marché (avis et données particulières)
        /// <summary>Autorité contractante (maître d'ouvrage).</summary>
        [JsonPropertyName("autoriteContractante")] public string Authority { get; set; }
        [JsonPropertyName("numeroDao")] public string Reference { get; set; }
        [JsonPropertyName("objet")] public string Subject { get; set; }
        [JsonPropertyName("sourceFinancement")] public string Financing { get; set; }
        /// <summary>Mode de passation : appel d'offres ouvert national, international, restreint...</summary>
        [JsonPropertyName("modePassation")] public string Procedure { get; set; }
        /// <summary>Texte de référence (loi ou code des marchés publics applicable), saisi par l'utilisateur.</summary>
        [JsonPropertyName("cadreJuridique")] public string LegalFramework { get; set; }
        [JsonPropertyName("allotissement")] public string Lots { get; set; }

        // ---- Calendrier
        [JsonPropertyName("dateLimiteDepot")] public DateTime? Deadline { get; set; }
        [JsonPropertyName("lieuDepot")] public string SubmissionPlace { get; set; }
        [JsonPropertyName("dateOuverturePlis")] public DateTime? OpeningDate { get; set; }
        [JsonPropertyName("visiteDeSite")] public string SiteVisit { get; set; }

        // ---- Conditions du marché
        [JsonPropertyName("delaiExecutionJours")] public int? ExecutionDays { get; set; }
        [JsonPropertyName("validiteOffresJours")] public int? BidValidityDays { get; set; }
        /// <summary>Garantie de soumission : montant ou pourcentage, en texte libre.</summary>
        [JsonPropertyName("garantieSoumission")] public string BidSecurity { get; set; }
        [JsonPropertyName("garantieBonneExecutionPct")] public decimal? PerformanceSecurityPct { get; set; }
        [JsonPropertyName("retenueGarantiePct")] public decimal? RetentionPct { get; set; }
        [JsonPropertyName("avanceDemarragePct")] public decimal? AdvancePct { get; set; }
        [JsonPropertyName("penalitesRetard")] public string LatePenalty { get; set; }
        [JsonPropertyName("criteresAttribution")] public string AwardCriteria { get; set; }
        [JsonPropertyName("qualificationsExigees")] public string Qualifications { get; set; }

        // ---- Offre de l'entreprise
        [JsonPropertyName("signataire")] public string Signatory { get; set; }
        [JsonPropertyName("qualiteSignataire")] public string SignatoryRole { get; set; }
        [JsonPropertyName("delaiProposeJours")] public int? ProposedDays { get; set; }

        [JsonPropertyName("pieces")] public List<TenderPiece> Pieces { get; set; } = new List<TenderPiece>();
    }

    /// <summary>Point de contrôle avant diffusion ou dépôt : bloquant (rouge) ou à vérifier (ambre).</summary>
    public sealed class TenderCheck
    {
        public string Text { get; set; }
        public bool IsBlocking { get; set; }
    }

    public static class TenderStore
    {
        public const string Suffix = "_DanCI_appel_offres.json";

        public static string PathFor(string projectFilePath)
        {
            string stem = Path.GetFileName(projectFilePath ?? "projet");
            if (stem.EndsWith(ProjectFile.Extension, StringComparison.OrdinalIgnoreCase)) stem = stem.Substring(0, stem.Length - ProjectFile.Extension.Length);
            return Path.Combine(Path.GetDirectoryName(projectFilePath ?? string.Empty) ?? string.Empty, stem + Suffix);
        }

        /// <summary>Absent : dossier vide avec la liste type des pièces. Illisible : null et un message.</summary>
        public static TenderFile Load(string path, List<BoqIssue> issues)
        {
            if (string.IsNullOrEmpty(path) || !File.Exists(path)) return TenderBook.NewFile();
            TenderFile f = ConfigurationLoader.ReadText<TenderFile>(File.ReadAllText(path), Path.GetFileName(path), issues);
            if (f != null) f.Pieces = (f.Pieces ?? new List<TenderPiece>()).Where(p => p != null && !string.IsNullOrWhiteSpace(p.Name)).ToList();
            return f;
        }

        public static void Save(string path, TenderFile file)
        {
            if (file == null) throw new ArgumentNullException(nameof(file));
            Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(path)));
            string temp = path + ".tmp";
            File.WriteAllText(temp, JsonSerializer.Serialize(file, BoqJson.Options), new UTF8Encoding(false));
            if (File.Exists(path)) File.Replace(temp, path, null);
            else File.Move(temp, path);
        }
    }

    /// <summary>Règles du dossier d'appel d'offres (0.168.0) : liste type des pièces, contrôles, compte à rebours.</summary>
    public static class TenderBook
    {
        private static readonly CultureInfo Fr = CultureInfo.GetCultureInfo("fr-FR");

        public static readonly string[] Procedures =
        {
            "Appel d'offres ouvert national", "Appel d'offres ouvert international", "Appel d'offres restreint",
            "Demande de cotation / consultation restreinte", "Marché de gré à gré (entente directe)"
        };

        /// <summary>Pièces habituellement exigées des soumissionnaires (à adapter au DAO reçu).</summary>
        public static readonly string[] StandardPieces =
        {
            "Lettre de soumission signée",
            "Garantie de soumission (caution bancaire)",
            "Pouvoir du signataire",
            "Registre de commerce (RCCM)",
            "Identification nationale et numéro d'impôt (NIF)",
            "Attestation de régularité fiscale",
            "Attestation de la sécurité sociale (CNSS)",
            "Attestation de non-faillite",
            "États financiers des trois derniers exercices",
            "Références de marchés similaires (attestations de bonne fin)",
            "Liste et CV du personnel clé",
            "Liste du matériel affecté au chantier",
            "Planning d'exécution",
            "Mémoire technique (méthodologie)",
            "BPU et DQE chiffrés, signés",
            "Attestation de visite de site"
        };

        public static TenderFile NewFile() => new TenderFile
        {
            Procedure = Procedures[0],
            Pieces = StandardPieces.Select(n => new TenderPiece { Name = n }).ToList()
        };

        /// <summary>« dans 12 jours », « aujourd'hui », « dépassée de 3 jours » ; vide sans date limite.</summary>
        public static string Countdown(TenderFile f, DateTime now)
        {
            if (f?.Deadline == null) return string.Empty;
            DateTime d = f.Deadline.Value;
            if (d < now)
            {
                int late = (int)Math.Ceiling((now - d).TotalDays);
                return "Date limite dépassée" + (late >= 1 ? " de " + late + " jour" + (late > 1 ? "s" : string.Empty) : string.Empty);
            }
            int days = (d.Date - now.Date).Days;
            if (days == 0) return "Dépôt aujourd'hui avant " + d.ToString("HH:mm", Fr);
            return "Dépôt dans " + days + " jour" + (days > 1 ? "s" : string.Empty) + " (" + d.ToString("dddd dd/MM/yyyy HH:mm", Fr) + ")";
        }

        /// <summary>Pièce périmée à la date limite de dépôt (à défaut, aujourd'hui).</summary>
        public static bool IsExpired(TenderPiece p, TenderFile f, DateTime today) =>
            p?.ValidUntil != null && p.ValidUntil.Value.Date < (f?.Deadline?.Date ?? today.Date);

        /// <summary>Contrôles avant de DIFFUSER le dossier (préparer).</summary>
        public static List<TenderCheck> CheckDossier(TenderFile f, BoqResult boq)
        {
            var list = new List<TenderCheck>();
            void Need(string value, string what) { if (string.IsNullOrWhiteSpace(value)) list.Add(new TenderCheck { Text = what + " : à saisir.", IsBlocking = true }); }
            Need(f?.Authority, "Autorité contractante");
            Need(f?.Subject, "Objet du marché");
            Need(f?.Reference, "Numéro du DAO");
            if (f?.Deadline == null) list.Add(new TenderCheck { Text = "Date et heure limite de dépôt des offres : à saisir.", IsBlocking = true });
            Need(f?.SubmissionPlace, "Lieu de dépôt des offres");
            if (f?.ExecutionDays == null) list.Add(new TenderCheck { Text = "Délai d'exécution : à saisir.", IsBlocking = true });
            if (f?.BidValidityDays == null) list.Add(new TenderCheck { Text = "Délai de validité des offres : à saisir." });
            if (string.IsNullOrWhiteSpace(f?.LegalFramework)) list.Add(new TenderCheck { Text = "Cadre juridique (loi ou code des marchés publics applicable) : à compléter, il n'est jamais deviné." });
            if (string.IsNullOrWhiteSpace(f?.AwardCriteria)) list.Add(new TenderCheck { Text = "Critères d'attribution : à préciser." });
            if (f?.Deadline != null && f.OpeningDate != null && f.OpeningDate < f.Deadline)
                list.Add(new TenderCheck { Text = "L'ouverture des plis est fixée AVANT la date limite de dépôt.", IsBlocking = true });
            int lines = boq?.AllLines.Count(l => l.Quantity > 0) ?? 0;
            if (lines == 0) list.Add(new TenderCheck { Text = "Aucun article quantifié : lancez l'analyse pour remplir le BPU et le DQE.", IsBlocking = true });
            return list;
        }

        /// <summary>Contrôles avant de DÉPOSER l'offre (répondre).</summary>
        public static List<TenderCheck> CheckOffer(TenderFile f, BoqResult boq, PartyInfo company, DateTime now)
        {
            var list = new List<TenderCheck>();
            if (boq == null || !boq.AllLines.Any())
                list.Add(new TenderCheck { Text = "Aucun article : lancez l'analyse pour chiffrer le BPU et le DQE.", IsBlocking = true });
            else
            {
                int missing = boq.AllLines.Count(l => l.Quantity > 0 && !l.UnitPrice.HasValue);
                if (missing > 0) list.Add(new TenderCheck { Text = missing + " article" + (missing > 1 ? "s" : string.Empty) + " sans prix : complétez le BPU (onglet Bordereau des prix).", IsBlocking = true });
            }
            if (company == null || company.IsEmpty) list.Add(new TenderCheck { Text = "Notre entreprise : à renseigner (Paramètres du projet > Notre entreprise).", IsBlocking = true });
            if (string.IsNullOrWhiteSpace(f?.Signatory)) list.Add(new TenderCheck { Text = "Signataire de l'offre : à saisir.", IsBlocking = true });
            if (string.IsNullOrWhiteSpace(f?.Subject) || string.IsNullOrWhiteSpace(f?.Authority))
                list.Add(new TenderCheck { Text = "Objet du marché et autorité contractante : à recopier du DAO reçu.", IsBlocking = true });
            if (f?.Deadline == null) list.Add(new TenderCheck { Text = "Date limite de dépôt : à recopier du DAO reçu." });
            else if (f.Deadline.Value < now) list.Add(new TenderCheck { Text = "La date limite de dépôt est dépassée.", IsBlocking = true });
            if (f?.ProposedDays != null && f.ExecutionDays != null && f.ProposedDays > f.ExecutionDays)
                list.Add(new TenderCheck { Text = "Le délai proposé (" + f.ProposedDays + " j) dépasse le délai demandé (" + f.ExecutionDays + " j).", IsBlocking = true });
            foreach (TenderPiece p in f?.Pieces ?? new List<TenderPiece>())
            {
                if (!p.Provided) list.Add(new TenderCheck { Text = "Pièce non fournie : " + p.Name + ".", IsBlocking = true });
                else if (IsExpired(p, f, now)) list.Add(new TenderCheck { Text = "Pièce périmée à la date limite : " + p.Name + " (valable jusqu'au " + p.ValidUntil.Value.ToString("dd/MM/yyyy", Fr) + ").", IsBlocking = true });
            }
            return list;
        }

        /// <summary>Résumé des pièces : « 9 / 16 fournies, 1 périmée ».</summary>
        public static string PiecesSummary(TenderFile f, DateTime today)
        {
            var pieces = f?.Pieces ?? new List<TenderPiece>();
            int ok = pieces.Count(p => p.Provided), expired = pieces.Count(p => p.Provided && IsExpired(p, f, today));
            return ok + " / " + pieces.Count + " fournie" + (ok > 1 ? "s" : string.Empty) + (expired > 0 ? ", " + expired + " périmée" + (expired > 1 ? "s" : string.Empty) : string.Empty);
        }
    }

    /// <summary>Demande d'export des pièces de l'appel d'offres (Word + Excel) à côté du projet.</summary>
    public sealed class TenderExportRequest
    {
        /// <summary>Vrai : dossier d'appel d'offres (prix vides) ; faux : offre de l'entreprise (prix du BOQ).</summary>
        public bool IsDossier { get; set; }
        public string ProjectFilePath { get; set; }
        public string ProjectTitle { get; set; }
        public DateTime Today { get; set; }
        public TenderFile Tender { get; set; }
        /// <summary>BOQ de la dernière analyse : quantités (et prix pour l'offre).</summary>
        public BoqResult Boq { get; set; }
        /// <summary>Identité du projet : notre entreprise (soumissionnaire), client (autorité contractante par défaut).</summary>
        public ProjectInfo Project { get; set; }

        public string FileStem
        {
            get
            {
                string stem = Path.GetFileName(ProjectFilePath ?? "projet");
                if (stem.EndsWith(ProjectFile.Extension, StringComparison.OrdinalIgnoreCase)) stem = stem.Substring(0, stem.Length - ProjectFile.Extension.Length);
                return stem + (IsDossier ? "_DAO" : "_Offre");
            }
        }
    }
}

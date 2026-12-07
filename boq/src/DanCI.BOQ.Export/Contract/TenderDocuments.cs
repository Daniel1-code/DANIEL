using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using ClosedXML.Excel;
using DanCI.BOQ.Core;
using DanCI.BOQ.Core.Contract;
using DanCI.BOQ.Core.Model;
using DanCI.BOQ.Core.Pricing;
using DocumentFormat.OpenXml;
using DocumentFormat.OpenXml.Packaging;
using DocumentFormat.OpenXml.Wordprocessing;

namespace DanCI.BOQ.Export.Contract
{
    /// <summary>
    /// Pièces d'un appel d'offres (0.168.0), modèle des marchés publics d'Afrique francophone.
    /// DOSSIER (maître d'ouvrage) : avis, instructions aux soumissionnaires, données particulières, CCAP, CCTP tiré du BOQ,
    /// BPU et DQE à prix VIDES, formulaires types, liste des pièces à fournir.
    /// OFFRE (entreprise) : bordereau des pièces, lettre de soumission, BPU et DQE CHIFFRÉS avec les prix du BOQ, montant
    /// en lettres, trame du mémoire technique.
    /// Word modifiable (Open XML) + Excel (formules Quantité × PU). Quantités et prix : ceux du BOQ, jamais recalculés.
    /// Rien n'est inventé : un champ non saisi reste « à compléter », un prix manquant reste « À CHIFFRER ».
    /// </summary>
    public static class TenderDocuments
    {
        private static readonly CultureInfo Fr = CultureInfo.GetCultureInfo("fr-FR");
        private const string Blue = "13294B";
        private const string Light = "E8EFF8";
        private const string Muted = "6B7A90";
        private const string Red = "C00000";
        private const string Todo = "à compléter";

        public static (string Word, string Excel) Write(string folder, TenderExportRequest r)
        {
            if (r?.Tender == null) throw new ArgumentNullException(nameof(r));
            if (r.Boq == null) throw new InvalidOperationException("Aucun BOQ : lancez d'abord l'analyse.");
            Directory.CreateDirectory(folder);
            string docx = Path.Combine(folder, r.FileStem + ".docx");
            string xlsx = Path.Combine(folder, r.FileStem + "_BPU_DQE.xlsx");
            File.WriteAllBytes(docx, Word(r));
            WriteWorkbook(xlsx, r);
            return (docx, xlsx);
        }

        // ====================================================================== utilitaires
        private static string T(string s) => string.IsNullOrWhiteSpace(s) ? Todo : s.Trim();
        private static string D(DateTime? d, bool time = false) => d.HasValue ? d.Value.ToString(time ? "dddd dd MMMM yyyy 'à' HH'h'mm" : "dd MMMM yyyy", Fr) : Todo;
        private static string Days(int? d) => d.HasValue ? d.Value + " jours calendaires" : Todo;
        private static string Pct(decimal? p) => p.HasValue ? p.Value.ToString("0.##", Fr) + " %" : Todo;
        private static string Q(decimal v) => v.ToString("#,##0.###", Fr);
        private static string M(decimal v) => v.ToString("N2", Fr);

        /// <summary>Lignes du bordereau : lignes quantifiées, lot par lot.</summary>
        private static List<(BoqLotResult Lot, List<BoqLine> Lines)> Lots(BoqResult boq) =>
            boq.Lots.Select(l => (l, l.Lines.Where(x => x.Quantity > 0).ToList())).Where(x => x.Item2.Count > 0).ToList();

        private static string CompanyName(TenderExportRequest r) =>
            r.Project?.Company == null || r.Project.Company.IsEmpty ? Todo : (r.Project.Company.Name ?? r.Project.Company.ShortName).Trim();

        private static string Authority(TenderExportRequest r) =>
            !string.IsNullOrWhiteSpace(r.Tender.Authority) ? r.Tender.Authority.Trim()
            : r.Project?.ClientParty != null && !r.Project.ClientParty.IsEmpty ? (r.Project.ClientParty.Name ?? r.Project.ClientParty.ShortName).Trim()
            : !string.IsNullOrWhiteSpace(r.Project?.Client) ? r.Project.Client.Trim() : Todo;

        private static string Subject(TenderExportRequest r) =>
            !string.IsNullOrWhiteSpace(r.Tender.Subject) ? r.Tender.Subject.Trim() : !string.IsNullOrWhiteSpace(r.ProjectTitle) ? "Travaux : " + r.ProjectTitle.Trim() : Todo;

        // ====================================================================== WORD
        public static byte[] Word(TenderExportRequest r)
        {
            using (var ms = new MemoryStream())
            {
                using (WordprocessingDocument doc = WordprocessingDocument.Create(ms, WordprocessingDocumentType.Document))
                {
                    MainDocumentPart main = doc.AddMainDocumentPart();
                    main.Document = new Document(new Body());
                    Styles(main);
                    var w = new W(main.Document.Body);
                    if (r.IsDossier) Dossier(w, r); else Offer(w, r);
                    w.Body.Append(new SectionProperties(
                        new PageSize { Width = 11906, Height = 16838 },
                        new PageMargin { Top = 1134, Bottom = 1134, Left = 1134, Right = 1134, Header = 567, Footer = 567 }));
                    main.Document.Save();
                }
                return ms.ToArray();
            }
        }

        // ---------------------------------------------------------------------- DOSSIER (DAO)
        private static void Dossier(W w, TenderExportRequest r)
        {
            TenderFile f = r.Tender;
            BoqResult boq = r.Boq;
            string cur = boq.Currency.ToString();

            // Page de garde
            w.Space(1800);
            w.P(Authority(r).ToUpper(Fr), bold: true, size: 13, color: Blue, center: true);
            w.Space(600);
            w.P("DOSSIER D'APPEL D'OFFRES", bold: true, size: 26, color: Blue, center: true);
            w.P("N° " + T(f.Reference), size: 14, color: Blue, center: true);
            w.Space(300);
            w.P(Subject(r), bold: true, size: 15, center: true);
            w.Space(300);
            w.P(T(f.Procedure), size: 11, center: true, color: Muted);
            w.P("Financement : " + T(f.Financing), size: 11, center: true, color: Muted);
            w.Space(900);
            w.P("Date limite de dépôt des offres : " + D(f.Deadline, true), size: 11, center: true, bold: true);
            w.P("Document préparé avec DanCI — " + r.Today.ToString("dd/MM/yyyy", Fr), size: 8, center: true, color: Muted);
            w.Break();

            w.H("Sommaire");
            foreach (string s in new[]
            {
                "Pièce 1 — Avis d'appel d'offres", "Pièce 2 — Instructions aux soumissionnaires (IS)", "Pièce 3 — Données particulières de l'appel d'offres (DPAO)",
                "Pièce 4 — Cahier des clauses administratives particulières (CCAP)", "Pièce 5 — Cahier des clauses techniques particulières (CCTP)",
                "Pièce 6 — Bordereau des prix unitaires (BPU)", "Pièce 7 — Détail quantitatif et estimatif (DQE)", "Pièce 8 — Formulaires types",
                "Pièce 9 — Pièces à fournir par le soumissionnaire"
            }) w.Bullet(s);
            w.Note("Les textes types ci-dessous sont des modèles à adapter : vérifiez-les avec le cadre juridique applicable (" + T(f.LegalFramework) +
                   ") et les modèles officiels de l'autorité de régulation des marchés publics de votre pays.");
            w.Break();

            // Pièce 1 — Avis
            w.H("Pièce 1 — Avis d'appel d'offres");
            w.P(Authority(r) + " lance un " + T(f.Procedure).ToLower(Fr) + " pour : " + Subject(r) + ".");
            w.P("Financement : " + T(f.Financing) + ".  Allotissement : " + (string.IsNullOrWhiteSpace(f.Lots) ? "lot unique" : f.Lots.Trim()) + ".");
            w.P("La participation est ouverte, à égalité de conditions, à toutes les entreprises remplissant les conditions de qualification : " + T(f.Qualifications) + ".");
            w.P("Le dossier peut être consulté et retiré auprès de : " + T(f.SubmissionPlace) + ".  Visite de site : " + T(f.SiteVisit) + ".");
            w.P("Les offres, accompagnées d'une garantie de soumission de " + T(f.BidSecurity) + ", seront déposées à " + T(f.SubmissionPlace) +
                " au plus tard le " + D(f.Deadline, true) + ". Les offres reçues en retard seront rejetées.");
            w.P("L'ouverture des plis aura lieu le " + D(f.OpeningDate, true) + " en présence des soumissionnaires qui le souhaitent.");
            w.P("Délai d'exécution : " + Days(f.ExecutionDays) + ".  Validité des offres : " + Days(f.BidValidityDays) + ".");
            w.Break();

            // Pièce 2 — IS
            w.H("Pièce 2 — Instructions aux soumissionnaires (IS)");
            string[][] clauses =
            {
                new[] { "1. Objet", "Le présent appel d'offres porte sur les travaux décrits au CCTP et quantifiés au DQE. Les données propres au marché figurent aux DPAO (pièce 3), qui priment sur les présentes instructions." },
                new[] { "2. Cadre juridique", "Le marché est passé conformément au texte indiqué aux DPAO. En cas de contradiction, ce texte prévaut sur le présent dossier." },
                new[] { "3. Qualification", "Peuvent soumissionner les entreprises qui remplissent les conditions des DPAO et fournissent les pièces de la pièce 9." },
                new[] { "4. Éclaircissements", "Toute demande d'éclaircissement est adressée par écrit à l'autorité contractante avant la date fixée aux DPAO. La réponse est communiquée à tous les candidats ayant retiré le dossier." },
                new[] { "5. Contenu de l'offre", "L'offre comprend : la lettre de soumission, la garantie de soumission, le BPU et le DQE complétés et signés, les pièces administratives, le mémoire technique et le planning." },
                new[] { "6. Prix", "Les prix sont des prix unitaires appliqués aux quantités du DQE. Le soumissionnaire remplit TOUS les prix du BPU, en chiffres et en lettres ; en cas de différence, le prix en lettres fait foi. Les quantités du DQE ne doivent pas être modifiées." },
                new[] { "7. Monnaie", "Les prix sont exprimés en " + cur + " (sauf indication contraire des DPAO)." },
                new[] { "8. Validité des offres", "Les offres restent valables pendant la durée fixée aux DPAO, à compter de la date limite de dépôt." },
                new[] { "9. Garantie de soumission", "Chaque offre est accompagnée de la garantie de soumission fixée aux DPAO, selon le modèle de la pièce 8. Une offre sans garantie est écartée." },
                new[] { "10. Dépôt", "Les offres sont remises sous pli fermé, au lieu et avant la date et l'heure fixées aux DPAO. Toute offre reçue en retard est rejetée." },
                new[] { "11. Ouverture des plis", "Les plis sont ouverts en séance, aux date et lieu fixés aux DPAO ; un procès-verbal est établi." },
                new[] { "12. Évaluation", "Les offres conformes sont évaluées selon les critères des DPAO. Les erreurs de calcul sont corrigées : le prix unitaire fait foi, et le montant en lettres prévaut sur le montant en chiffres." },
                new[] { "13. Attribution", "Le marché est attribué au soumissionnaire dont l'offre est conforme et évaluée la plus avantageuse selon les critères des DPAO." },
                new[] { "14. Garantie de bonne exécution", "L'attributaire fournit, avant la signature, la garantie de bonne exécution fixée aux DPAO." }
            };
            foreach (string[] c in clauses) { w.P(c[0], bold: true, color: Blue, after: 20); w.P(c[1]); }
            w.Break();

            // Pièce 3 — DPAO
            w.H("Pièce 3 — Données particulières de l'appel d'offres (DPAO)");
            w.Table(new[] { 4.5, 12.5 }, new[] { "Rubrique", "Donnée particulière" }, new List<string[]>
            {
                new[] { "Autorité contractante", Authority(r) },
                new[] { "N° du DAO", T(f.Reference) },
                new[] { "Objet du marché", Subject(r) },
                new[] { "Cadre juridique (IS 2)", T(f.LegalFramework) },
                new[] { "Mode de passation", T(f.Procedure) },
                new[] { "Source de financement", T(f.Financing) },
                new[] { "Allotissement", string.IsNullOrWhiteSpace(f.Lots) ? "Lot unique" : f.Lots.Trim() },
                new[] { "Qualifications exigées (IS 3)", T(f.Qualifications) },
                new[] { "Monnaie de l'offre (IS 7)", cur },
                new[] { "Validité des offres (IS 8)", Days(f.BidValidityDays) },
                new[] { "Garantie de soumission (IS 9)", T(f.BidSecurity) },
                new[] { "Lieu de dépôt (IS 10)", T(f.SubmissionPlace) },
                new[] { "Date et heure limite de dépôt (IS 10)", D(f.Deadline, true) },
                new[] { "Ouverture des plis (IS 11)", D(f.OpeningDate, true) },
                new[] { "Visite de site", T(f.SiteVisit) },
                new[] { "Critères d'attribution (IS 13)", T(f.AwardCriteria) },
                new[] { "Délai d'exécution", Days(f.ExecutionDays) },
                new[] { "Garantie de bonne exécution (IS 14)", Pct(f.PerformanceSecurityPct) + " du montant du marché" }
            });
            w.Break();

            // Pièce 4 — CCAP
            w.H("Pièce 4 — Cahier des clauses administratives particulières (CCAP)");
            string[][] ccap =
            {
                new[] { "Article 1 — Objet du marché", Subject(r) + "." },
                new[] { "Article 2 — Pièces contractuelles", "Par ordre de priorité : l'acte d'engagement (lettre de soumission), le présent CCAP, le CCTP, le BPU, le DQE, le planning d'exécution, l'offre technique, puis le cahier des clauses administratives générales (CCAG) applicable." },
                new[] { "Article 3 — Délai d'exécution", Days(f.ExecutionDays) + " à compter de l'ordre de service de commencer les travaux." },
                new[] { "Article 4 — Nature des prix", "Marché à prix unitaires : les prix du BPU sont appliqués aux quantités réellement exécutées et constatées. Les prix sont fermes et non révisables, sauf disposition contraire." },
                new[] { "Article 5 — Avance de démarrage", Pct(f.AdvancePct) + " du montant du marché, contre une garantie de remboursement de même montant ; remboursée par retenue sur les décomptes." },
                new[] { "Article 6 — Retenue de garantie", Pct(f.RetentionPct) + " de chaque décompte, restituée à la réception définitive (ou remplacée par une caution)." },
                new[] { "Article 7 — Garantie de bonne exécution", Pct(f.PerformanceSecurityPct) + " du montant du marché, fournie avant la signature." },
                new[] { "Article 8 — Pénalités de retard", T(f.LatePenalty) + "." },
                new[] { "Article 9 — Paiements", "Par décomptes mensuels établis à partir des quantités exécutées, visés par le maître d'œuvre." },
                new[] { "Article 10 — Réception", "Réception provisoire à l'achèvement des travaux, puis réception définitive à la fin du délai de garantie." },
                new[] { "Article 11 — Litiges", "Règlement à l'amiable, à défaut selon les voies prévues par le cadre juridique : " + T(f.LegalFramework) + "." }
            };
            foreach (string[] c in ccap) { w.P(c[0], bold: true, color: Blue, after: 20); w.P(c[1]); }
            w.Break();

            // Pièce 5 — CCTP
            w.H("Pièce 5 — Cahier des clauses techniques particulières (CCTP)");
            w.P("Prescriptions générales", bold: true, color: Blue, after: 20);
            w.P("Les travaux sont exécutés selon les plans du dossier, les normes et règles de l'art en vigueur, et les prescriptions ci-dessous. " +
                "Les quantités sont celles du DQE, tirées de la maquette numérique du projet. Prescriptions générales complémentaires : " + Todo + ".");
            foreach (var (lot, lines) in Lots(boq))
            {
                w.P("Lot " + lot.Code + " — " + lot.Designation + (string.IsNullOrWhiteSpace(lot.Trade) ? string.Empty : " (" + lot.Trade + ")"), bold: true, size: 12, color: Blue, before: 160);
                foreach (BoqLine l in lines)
                {
                    w.P(l.Code + " — " + l.Designation + " (" + l.Unit.Symbol() + ")", bold: true, after: 10);
                    w.P(string.IsNullOrWhiteSpace(l.Description) ? "Description : " + Todo + "." : l.Description.Trim(), color: string.IsNullOrWhiteSpace(l.Description) ? Muted : null);
                }
            }
            w.Break();

            // Pièce 6 — BPU (prix vides)
            w.H("Pièce 6 — Bordereau des prix unitaires (BPU)");
            w.Note("Le soumissionnaire inscrit chaque prix unitaire hors taxes en chiffres et en lettres. En cas de différence, le prix en lettres fait foi.");
            var bpu = new List<string[]>();
            foreach (var (lot, lines) in Lots(boq))
            {
                bpu.Add(new[] { "§" + lot.Code + " — " + lot.Designation });
                foreach (BoqLine l in lines) bpu.Add(new[] { l.Code, l.Designation, l.Unit.Symbol(), string.Empty, string.Empty });
            }
            w.Table(new[] { 1.8, 6.4, 1.3, 2.5, 5.0 }, new[] { "N°", "Désignation", "Unité", "PU HT (chiffres)", "PU HT (lettres)" }, bpu, minHeight: 420);
            w.Break();

            // Pièce 7 — DQE (prix vides)
            w.H("Pièce 7 — Détail quantitatif et estimatif (DQE)");
            w.Note("Quantités tirées de la maquette (à ne pas modifier). Le soumissionnaire reporte les prix du BPU ; montant = quantité × prix unitaire.");
            var dqe = new List<string[]>();
            foreach (var (lot, lines) in Lots(boq))
            {
                dqe.Add(new[] { "§" + lot.Code + " — " + lot.Designation });
                foreach (BoqLine l in lines) dqe.Add(new[] { l.Code, l.Designation, l.Unit.Symbol(), Q(l.Quantity), string.Empty, string.Empty });
                dqe.Add(new[] { "=Sous-total lot " + lot.Code, string.Empty });
            }
            dqe.Add(new[] { "=TOTAL HORS TAXES", string.Empty });
            dqe.Add(new[] { "=TVA (" + boq.VatPercent.ToString("0.##", Fr) + " %)", string.Empty });
            dqe.Add(new[] { "=TOTAL TOUTES TAXES COMPRISES", string.Empty });
            w.Table(new[] { 1.8, 7.0, 1.2, 2.2, 2.3, 2.5 }, new[] { "N°", "Désignation", "Unité", "Quantité", "PU HT", "Montant HT" }, dqe);
            w.P("Arrêté le présent détail estimatif à la somme de : ........................................................................ toutes taxes comprises.", before: 120);
            w.Break();

            // Pièce 8 — Formulaires
            w.H("Pièce 8 — Formulaires types");
            SubmissionLetter(w, r, priced: false);
            w.Break();
            w.P("Modèle de garantie de soumission", bold: true, size: 13, color: Blue);
            w.P("Nous soussignés, [banque], déclarons nous porter caution solidaire de [soumissionnaire] envers " + Authority(r) +
                " pour la somme de " + T(f.BidSecurity) + ", au titre de l'appel d'offres N° " + T(f.Reference) + " relatif à : " + Subject(r) + ".");
            w.P("Cette garantie est payable à première demande si le soumissionnaire retire son offre pendant sa période de validité, ou, étant attributaire, ne signe pas le marché ou ne fournit pas la garantie de bonne exécution.");
            w.P("Elle reste valable jusqu'à 30 jours après la fin de validité des offres.  Fait à ............, le ............   Signature et cachet de la banque.");
            w.P("Attestation de visite de site", bold: true, size: 13, color: Blue, before: 240);
            w.P("Je soussigné, représentant de " + Authority(r) + ", atteste que M./Mme ......................., représentant l'entreprise ......................., a visité le site des travaux le ............ .");
            w.P("Signature du représentant de l'autorité contractante :                    Signature du soumissionnaire :");
            w.P("Déclaration sur l'honneur", bold: true, size: 13, color: Blue, before: 240);
            w.P("Je soussigné ......................., agissant au nom de ......................., déclare sur l'honneur que l'entreprise n'est pas en liquidation ni en faillite, est en règle de ses obligations fiscales et sociales, et n'est frappée d'aucune interdiction de soumissionner.");
            w.Break();

            // Pièce 9 — Pièces à fournir
            w.H("Pièce 9 — Pièces à fournir par le soumissionnaire");
            foreach (TenderPiece p in f.Pieces) w.Bullet(p.Name + (string.IsNullOrWhiteSpace(p.Note) ? string.Empty : " — " + p.Note.Trim()));
            if (f.Pieces.Count == 0) w.P(Todo, color: Muted);
        }

        // ---------------------------------------------------------------------- OFFRE (entreprise)
        private static void Offer(W w, TenderExportRequest r)
        {
            TenderFile f = r.Tender;
            BoqResult boq = r.Boq;
            string cur = boq.Currency.ToString();
            PartyInfo co = r.Project?.Company;

            w.Space(1600);
            w.P(CompanyName(r).ToUpper(Fr), bold: true, size: 16, color: Blue, center: true);
            if (co != null && !co.IsEmpty)
            {
                if (!string.IsNullOrWhiteSpace(co.AddressLine)) w.P(co.AddressLine, size: 9, center: true, color: Muted);
                if (!string.IsNullOrWhiteSpace(co.LegalLine)) w.P(co.LegalLine, size: 9, center: true, color: Muted);
            }
            w.Space(700);
            w.P("OFFRE", bold: true, size: 28, color: Blue, center: true);
            w.P("Appel d'offres N° " + T(f.Reference), size: 13, color: Blue, center: true);
            w.Space(240);
            w.P(Subject(r), bold: true, size: 14, center: true);
            w.P("Autorité contractante : " + Authority(r), size: 11, center: true, color: Muted);
            w.Space(700);
            w.P("Montant de l'offre : " + M(boq.TotalIncludingVat) + " " + cur + " TTC" + (boq.IsComplete ? string.Empty : " (INCOMPLET : des prix manquent)"),
                bold: true, size: 13, center: true, color: boq.IsComplete ? Blue : Red);
            w.P("Délai proposé : " + Days(f.ProposedDays ?? f.ExecutionDays) + "   ·   Validité : " + Days(f.BidValidityDays), size: 10, center: true);
            w.P("Date limite de dépôt : " + D(f.Deadline, true), size: 10, center: true, color: Muted);
            w.Break();

            // Bordereau des pièces
            w.H("Bordereau des pièces de l'offre");
            var rows = f.Pieces.Select((p, i) => new[]
            {
                (i + 1).ToString(Fr), p.Name, p.Provided ? "Jointe" : "MANQUANTE",
                p.ValidUntil.HasValue ? p.ValidUntil.Value.ToString("dd/MM/yyyy", Fr) + (TenderBook.IsExpired(p, f, r.Today) ? " — PÉRIMÉE" : string.Empty) : "—"
            }).ToList();
            w.Table(new[] { 1.0, 10.0, 2.6, 3.4 }, new[] { "N°", "Pièce", "État", "Valable jusqu'au" }, rows);
            w.Break();

            SubmissionLetter(w, r, priced: true);
            w.Break();

            // BPU chiffré
            w.H("Bordereau des prix unitaires (BPU)");
            var bpu = new List<string[]>();
            foreach (var (lot, lines) in Lots(boq))
            {
                bpu.Add(new[] { "§" + lot.Code + " — " + lot.Designation });
                foreach (BoqLine l in lines)
                    bpu.Add(new[] { l.Code, l.Designation, l.Unit.Symbol(), l.UnitPrice.HasValue ? M(l.UnitPrice.Value) : "À CHIFFRER",
                                    l.UnitPrice.HasValue ? AmountInWords.Format(l.UnitPrice.Value, boq.Currency) : "—" });
            }
            w.Table(new[] { 1.8, 6.0, 1.2, 2.4, 5.6 }, new[] { "N°", "Désignation", "Unité", "PU HT (" + cur + ")", "PU HT en lettres" }, bpu);
            w.Break();

            // DQE chiffré
            w.H("Détail quantitatif et estimatif (DQE)");
            var dqe = new List<string[]>();
            foreach (var (lot, lines) in Lots(boq))
            {
                dqe.Add(new[] { "§" + lot.Code + " — " + lot.Designation });
                foreach (BoqLine l in lines)
                    dqe.Add(new[] { l.Code, l.Designation, l.Unit.Symbol(), Q(l.Quantity), l.UnitPrice.HasValue ? M(l.UnitPrice.Value) : "À CHIFFRER", l.Amount.HasValue ? M(l.Amount.Value) : "—" });
                dqe.Add(new[] { "=Sous-total lot " + lot.Code + (lot.IsComplete ? string.Empty : " (incomplet)"), M(lot.Total) });
            }
            dqe.Add(new[] { "=Total des travaux HT", M(boq.WorksTotal) });
            foreach (MarkupLine m in boq.Markups) dqe.Add(new[] { "=" + m.Designation + " (" + m.Percent.ToString("0.##", Fr) + " %)", M(m.Amount) });
            dqe.Add(new[] { "=TOTAL HORS TAXES", M(boq.TotalExcludingVat) });
            dqe.Add(new[] { "=TVA (" + boq.VatPercent.ToString("0.##", Fr) + " %)", M(boq.Vat) });
            dqe.Add(new[] { "=TOTAL TOUTES TAXES COMPRISES", M(boq.TotalIncludingVat) });
            w.Table(new[] { 1.8, 6.8, 1.1, 2.2, 2.4, 2.7 }, new[] { "N°", "Désignation", "Unité", "Quantité", "PU HT", "Montant HT" }, dqe);
            w.P("Arrêté la présente offre à la somme de : " + Cap(AmountInWords.Format(boq.TotalIncludingVat, boq.Currency)) + " toutes taxes comprises.", bold: true, before: 120);
            if (!boq.IsComplete) w.P("ATTENTION : des articles sont « À CHIFFRER » ; les totaux sont incomplets. Ne déposez pas l'offre en l'état.", bold: true, color: Red);
            w.Break();

            // Trame du mémoire technique
            w.H("Mémoire technique (trame à compléter)");
            w.Note("Trame à rédiger par l'entreprise : chaque rubrique est à compléter avec vos propres moyens et méthodes. Rien n'est rédigé à votre place.");
            w.P("1. Compréhension du projet et du site", bold: true, color: Blue); w.P(Todo, color: Muted);
            w.P("2. Organisation du chantier et installations", bold: true, color: Blue); w.P(Todo, color: Muted);
            w.P("3. Méthodologie d'exécution par lot", bold: true, color: Blue);
            foreach (var (lot, _) in Lots(boq)) w.Bullet("Lot " + lot.Code + " — " + lot.Designation + " : " + Todo);
            w.P("4. Planning d'exécution", bold: true, color: Blue);
            w.P("Délai proposé : " + Days(f.ProposedDays ?? f.ExecutionDays) + ". Joindre le planning (onglet Planning : export Gantt / MS Project).");
            w.P("5. Personnel clé (nom, fonction, expérience)", bold: true, color: Blue); w.P(Todo, color: Muted);
            w.P("6. Matériel affecté au chantier", bold: true, color: Blue); w.P(Todo, color: Muted);
            w.P("7. Hygiène, sécurité et environnement", bold: true, color: Blue); w.P(Todo, color: Muted);
            w.P("8. Contrôle qualité et essais", bold: true, color: Blue); w.P(Todo, color: Muted);
        }

        private static void SubmissionLetter(W w, TenderExportRequest r, bool priced)
        {
            TenderFile f = r.Tender;
            BoqResult boq = r.Boq;
            w.H(priced ? "Lettre de soumission" : "Modèle de lettre de soumission");
            w.P("À : " + Authority(r));
            w.P("Objet : appel d'offres N° " + T(f.Reference) + " — " + Subject(r), bold: true);
            string who = priced ? (string.IsNullOrWhiteSpace(f.Signatory) ? "......................." : f.Signatory.Trim()) +
                                  (string.IsNullOrWhiteSpace(f.SignatoryRole) ? string.Empty : ", " + f.SignatoryRole.Trim()) : ".......................";
            string company = priced ? CompanyName(r) : ".......................";
            w.P("Je soussigné " + who + ", agissant au nom et pour le compte de " + company +
                ", après avoir pris connaissance de toutes les pièces du dossier d'appel d'offres, m'engage, sans réserve, à exécuter les travaux conformément à ce dossier :");
            if (priced)
            {
                string cur = boq.Currency.ToString();
                w.Bullet("pour un montant hors taxes de " + M(boq.TotalExcludingVat) + " " + cur + ", TVA " + M(boq.Vat) + " " + cur + ", soit " + M(boq.TotalIncludingVat) + " " + cur + " toutes taxes comprises ;");
                w.Bullet("soit en lettres : " + Cap(AmountInWords.Format(boq.TotalIncludingVat, boq.Currency)) + " toutes taxes comprises ;");
            }
            else
            {
                w.Bullet("pour un montant hors taxes de ............................ , TVA ............ , soit ............................ toutes taxes comprises ;");
                w.Bullet("soit en lettres : ................................................................................ ;");
            }
            w.Bullet("dans un délai de " + (priced ? Days(f.ProposedDays ?? f.ExecutionDays) : "............ jours calendaires") + " à compter de l'ordre de service ;");
            w.Bullet("mon offre restant valable " + (priced ? Days(f.BidValidityDays) : "............ jours") + " à compter de la date limite de dépôt.");
            w.P("Je joins la garantie de soumission demandée et m'engage, si mon offre est retenue, à fournir la garantie de bonne exécution.");
            w.P("Fait à ......................, le ......................", before: 200);
            w.P("Signature et cachet", bold: true, before: 200);
        }

        private static string Cap(string s) => string.IsNullOrEmpty(s) ? s : char.ToUpper(s[0], Fr) + s.Substring(1);

        // ---------------------------------------------------------------------- petit constructeur Word
        private sealed class W
        {
            public readonly Body Body;
            public W(Body b) { Body = b; }

            public void P(string text, bool bold = false, double size = 10, string color = null, bool center = false, int before = 0, int after = 100)
            {
                var pp = new ParagraphProperties(new SpacingBetweenLines { Before = before.ToString(CultureInfo.InvariantCulture), After = after.ToString(CultureInfo.InvariantCulture) });
                pp.Append(new Justification { Val = center ? JustificationValues.Center : JustificationValues.Both });
                Body.Append(new Paragraph(pp, Run(text, bold, size, color)));
            }

            public void H(string text)
            {
                Body.Append(new Paragraph(new ParagraphProperties(new ParagraphStyleId { Val = "Heading1" }), Run(text, false, 15, Blue)));
            }

            public void Note(string text) => P(text, size: 9, color: Muted);
            public void Bullet(string text) => P("•  " + text, after: 40);
            public void Space(int twips) => Body.Append(new Paragraph(new ParagraphProperties(new SpacingBetweenLines { Before = twips.ToString(CultureInfo.InvariantCulture), After = "0" })));
            public void Break() => Body.Append(new Paragraph(new Run(new Break { Type = BreakValues.Page })));

            /// <summary>Tableau : ligne commençant par « § » = intertitre sur toute la largeur ; par « = » = total (libellé, montant).</summary>
            public void Table(double[] cm, string[] head, List<string[]> rows, int minHeight = 0)
            {
                int n = cm.Length;
                var props = new TableProperties(
                    new TableWidth { Type = TableWidthUnitValues.Dxa, Width = ((int)(cm.Sum() * 567)).ToString(CultureInfo.InvariantCulture) },
                    new TableBorders(
                        new TopBorder { Val = BorderValues.Single, Size = 4, Color = "C9D3E0" }, new LeftBorder { Val = BorderValues.Single, Size = 4, Color = "C9D3E0" },
                        new BottomBorder { Val = BorderValues.Single, Size = 4, Color = "C9D3E0" }, new RightBorder { Val = BorderValues.Single, Size = 4, Color = "C9D3E0" },
                        new InsideHorizontalBorder { Val = BorderValues.Single, Size = 2, Color = "DDE4EE" }, new InsideVerticalBorder { Val = BorderValues.Single, Size = 2, Color = "DDE4EE" }),
                    new TableLayout { Type = TableLayoutValues.Fixed },
                    new TableCellMarginDefault(new TopMargin { Width = "30", Type = TableWidthUnitValues.Dxa }, new TableCellLeftMargin { Width = 70, Type = TableWidthValues.Dxa },
                        new BottomMargin { Width = "30", Type = TableWidthUnitValues.Dxa }, new TableCellRightMargin { Width = 70, Type = TableWidthValues.Dxa }));
                var t = new DocumentFormat.OpenXml.Wordprocessing.Table(props, new TableGrid(cm.Select(c => new GridColumn { Width = ((int)(c * 567)).ToString(CultureInfo.InvariantCulture) })));
                var hr = new TableRow(new TableRowProperties(new TableHeader(), new CantSplit()));
                foreach (string h in head) hr.Append(Cell(h, Blue, "FFFFFF", true, false));
                t.Append(hr);
                foreach (string[] row in rows)
                {
                    var tr = new TableRow(new TableRowProperties(new CantSplit()));
                    if (row.Length > 0 && row[0].StartsWith("§", StringComparison.Ordinal))
                    {
                        TableCell c = Cell(row[0].Substring(1), Light, Blue, true, false);
                        c.TableCellProperties.PrependChild(new GridSpan { Val = n });
                        tr.Append(c);
                    }
                    else if (row.Length > 0 && row[0].StartsWith("=", StringComparison.Ordinal))
                    {
                        TableCell c = Cell(row[0].Substring(1), Light, Blue, true, true);
                        c.TableCellProperties.PrependChild(new GridSpan { Val = n - 1 });
                        tr.Append(c);
                        tr.Append(Cell(row.Length > 1 ? row[1] : string.Empty, Light, Blue, true, true));
                    }
                    else
                    {
                        if (minHeight > 0) tr.TableRowProperties.Append(new TableRowHeight { Val = (uint)minHeight, HeightType = HeightRuleValues.AtLeast });
                        for (int i = 0; i < n; i++)
                        {
                            string v = i < row.Length ? row[i] : string.Empty;
                            bool right = i >= 3 && head.Length >= 6 || (head.Length == 5 && i == 3);
                            tr.Append(Cell(v, null, v == "À CHIFFRER" || v == "MANQUANTE" || v.EndsWith("PÉRIMÉE", StringComparison.Ordinal) ? Red : null, false, right));
                        }
                    }
                    t.Append(tr);
                }
                Body.Append(t);
                Body.Append(new Paragraph(new ParagraphProperties(new SpacingBetweenLines { Before = "0", After = "60" })));
            }

            private static TableCell Cell(string text, string fill, string color, bool bold, bool right)
            {
                var tcp = new TableCellProperties();
                if (fill != null) tcp.Append(new Shading { Val = ShadingPatternValues.Clear, Fill = fill, Color = "auto" });
                var pp = new ParagraphProperties(new SpacingBetweenLines { Before = "0", After = "0" });
                if (right) pp.Append(new Justification { Val = JustificationValues.Right });
                return new TableCell(tcp, new Paragraph(pp, Run(text ?? string.Empty, bold, 8.5, color)));
            }

            private static Run Run(string text, bool bold, double size, string color)
            {
                var rp = new RunProperties();
                if (bold) rp.Append(new Bold());
                if (color != null) rp.Append(new Color { Val = color });
                rp.Append(new FontSize { Val = ((int)Math.Round(size * 2)).ToString(CultureInfo.InvariantCulture) });
                string clean = new string((text ?? string.Empty).Where(ch => ch == '\t' || ch >= ' ').ToArray());
                return new Run(rp, new Text(clean) { Space = SpaceProcessingModeValues.Preserve });
            }
        }

        private static void Styles(MainDocumentPart main)
        {
            StyleDefinitionsPart sp = main.AddNewPart<StyleDefinitionsPart>();
            sp.Styles = new DocumentFormat.OpenXml.Wordprocessing.Styles(
                new DocDefaults(
                    new RunPropertiesDefault(new RunPropertiesBaseStyle(
                        new RunFonts { Ascii = "Calibri", HighAnsi = "Calibri", ComplexScript = "Calibri", EastAsia = "Calibri" },
                        new FontSize { Val = "20" }, new Languages { Val = "fr-FR" })),
                    new ParagraphPropertiesDefault(new ParagraphPropertiesBaseStyle(new SpacingBetweenLines { After = "100", Line = "260", LineRule = LineSpacingRuleValues.Auto }))),
                new Style(new StyleName { Val = "Normal" }, new PrimaryStyle()) { Type = StyleValues.Paragraph, StyleId = "Normal", Default = true },
                new Style(
                    new StyleName { Val = "heading 1" }, new BasedOn { Val = "Normal" }, new NextParagraphStyle { Val = "Normal" }, new PrimaryStyle(),
                    new StyleParagraphProperties(new KeepNext(),
                        new ParagraphBorders(new BottomBorder { Val = BorderValues.Single, Size = 8, Color = "2A8FB0", Space = 3 }),
                        new SpacingBetweenLines { Before = "120", After = "160" }, new OutlineLevel { Val = 0 }),
                    new StyleRunProperties(new Color { Val = Blue }, new FontSize { Val = "30" }))
                { Type = StyleValues.Paragraph, StyleId = "Heading1" });
            sp.Styles.Save();
        }

        // ====================================================================== EXCEL
        public static void WriteWorkbook(string path, TenderExportRequest r)
        {
            BoqResult boq = r.Boq;
            string cur = boq.Currency.ToString();
            bool priced = !r.IsDossier;
            using (var wb = new XLWorkbook())
            {
                // ---- DQE (formules : montant = quantité × PU ; sous-totaux ; totaux)
                IXLWorksheet ws = wb.Worksheets.Add("DQE");
                ws.Cell(1, 1).Value = (r.IsDossier ? "Détail quantitatif et estimatif — DAO N° " : "Détail quantitatif et estimatif — offre, AO N° ") + T(r.Tender.Reference);
                ws.Cell(1, 1).Style.Font.SetBold().Font.SetFontSize(13).Font.SetFontColor(XLColor.FromHtml("#" + Blue));
                ws.Cell(2, 1).Value = Subject(r) + "  —  " + Authority(r);
                ws.Cell(2, 1).Style.Font.SetFontColor(XLColor.FromHtml("#" + Muted));
                string[] head = { "N°", "Désignation", "Unité", "Quantité", "PU HT (" + cur + ")", "Montant HT (" + cur + ")" };
                for (int i = 0; i < head.Length; i++) ws.Cell(4, i + 1).Value = head[i];
                ws.Range(4, 1, 4, 6).Style.Font.SetBold().Font.SetFontColor(XLColor.White).Fill.SetBackgroundColor(XLColor.FromHtml("#" + Blue));
                int row = 5;
                var subtotalCells = new List<string>();
                foreach (var (lot, lines) in Lots(boq))
                {
                    ws.Cell(row, 1).Value = lot.Code + " — " + lot.Designation;
                    ws.Range(row, 1, row, 6).Merge().Style.Font.SetBold().Fill.SetBackgroundColor(XLColor.FromHtml("#" + Light));
                    row++;
                    int first = row;
                    foreach (BoqLine l in lines)
                    {
                        ws.Cell(row, 1).Value = l.Code;
                        ws.Cell(row, 2).Value = l.Designation;
                        ws.Cell(row, 3).Value = l.Unit.Symbol();
                        ws.Cell(row, 4).Value = l.Quantity;
                        if (priced && l.UnitPrice.HasValue) ws.Cell(row, 5).Value = l.UnitPrice.Value;
                        else if (priced) { ws.Cell(row, 5).Value = "À CHIFFRER"; ws.Cell(row, 5).Style.Font.SetFontColor(XLColor.FromHtml("#" + Red)); }
                        else ws.Cell(row, 5).Style.Fill.SetBackgroundColor(XLColor.FromHtml("#FFF8E1"));   // case a remplir par le soumissionnaire
                        ws.Cell(row, 6).FormulaA1 = "IF(ISNUMBER(E" + row + "),ROUND(D" + row + "*E" + row + ",2),\"\")";
                        row++;
                    }
                    ws.Cell(row, 5).Value = "Sous-total lot " + lot.Code;
                    ws.Cell(row, 6).FormulaA1 = "SUM(F" + first + ":F" + (row - 1) + ")";
                    ws.Range(row, 5, row, 6).Style.Font.SetBold();
                    subtotalCells.Add("F" + row);
                    row += 2;
                }
                int worksRow = row;
                ws.Cell(row, 5).Value = "Total des travaux HT";
                ws.Cell(row, 6).FormulaA1 = subtotalCells.Count == 0 ? "0" : string.Join("+", subtotalCells);
                row++;
                var htParts = new List<string> { "F" + worksRow };
                if (priced)
                {
                    foreach (MarkupLine m in boq.Markups)
                    {
                        ws.Cell(row, 5).Value = m.Designation + " (" + m.Percent.ToString("0.##", Fr) + " %)";
                        ws.Cell(row, 6).Value = m.Amount;   // majorations du devis : montant calcule par DanCI, non recalcule ici
                        htParts.Add("F" + row);
                        row++;
                    }
                }
                int htRow = row;
                ws.Cell(row, 5).Value = "TOTAL HT";
                ws.Cell(row, 6).FormulaA1 = string.Join("+", htParts);
                row++;
                ws.Cell(row, 5).Value = "TVA (" + boq.VatPercent.ToString("0.##", Fr) + " %)";
                ws.Cell(row, 6).FormulaA1 = "ROUND(F" + htRow + "*" + (boq.VatPercent / 100m).ToString(CultureInfo.InvariantCulture) + ",2)";
                row++;
                ws.Cell(row, 5).Value = "TOTAL TTC";
                ws.Cell(row, 6).FormulaA1 = "F" + htRow + "+F" + (row - 1);
                ws.Range(worksRow, 5, row, 6).Style.Font.SetBold().Font.SetFontColor(XLColor.FromHtml("#" + Blue));
                ws.Column(4).Style.NumberFormat.Format = "#,##0.###";
                ws.Column(5).Style.NumberFormat.Format = "#,##0.00";
                ws.Column(6).Style.NumberFormat.Format = "#,##0.00";
                ws.Column(1).Width = 10; ws.Column(2).Width = 60; ws.Column(3).Width = 8; ws.Column(4).Width = 12; ws.Column(5).Width = 24; ws.Column(6).Width = 18;
                ws.Column(2).Style.Alignment.SetWrapText();
                ws.SheetView.FreezeRows(4);

                // ---- BPU
                IXLWorksheet bp = wb.Worksheets.Add("BPU");
                bp.Cell(1, 1).Value = "Bordereau des prix unitaires — AO N° " + T(r.Tender.Reference);
                bp.Cell(1, 1).Style.Font.SetBold().Font.SetFontSize(13).Font.SetFontColor(XLColor.FromHtml("#" + Blue));
                string[] bh = { "N°", "Désignation", "Unité", "PU HT (" + cur + ")", "PU HT en lettres" };
                for (int i = 0; i < bh.Length; i++) bp.Cell(3, i + 1).Value = bh[i];
                bp.Range(3, 1, 3, 5).Style.Font.SetBold().Font.SetFontColor(XLColor.White).Fill.SetBackgroundColor(XLColor.FromHtml("#" + Blue));
                int br = 4;
                foreach (var (lot, lines) in Lots(boq))
                {
                    bp.Cell(br, 1).Value = lot.Code + " — " + lot.Designation;
                    bp.Range(br, 1, br, 5).Merge().Style.Font.SetBold().Fill.SetBackgroundColor(XLColor.FromHtml("#" + Light));
                    br++;
                    foreach (BoqLine l in lines)
                    {
                        bp.Cell(br, 1).Value = l.Code;
                        bp.Cell(br, 2).Value = l.Designation;
                        bp.Cell(br, 3).Value = l.Unit.Symbol();
                        if (priced && l.UnitPrice.HasValue)
                        {
                            bp.Cell(br, 4).Value = l.UnitPrice.Value;
                            bp.Cell(br, 5).Value = Cap(AmountInWords.Format(l.UnitPrice.Value, boq.Currency));
                        }
                        else if (priced) { bp.Cell(br, 4).Value = "À CHIFFRER"; bp.Cell(br, 4).Style.Font.SetFontColor(XLColor.FromHtml("#" + Red)); }
                        else bp.Range(br, 4, br, 5).Style.Fill.SetBackgroundColor(XLColor.FromHtml("#FFF8E1"));
                        br++;
                    }
                }
                bp.Column(4).Style.NumberFormat.Format = "#,##0.00";
                bp.Column(1).Width = 10; bp.Column(2).Width = 60; bp.Column(3).Width = 8; bp.Column(4).Width = 16; bp.Column(5).Width = 60;
                bp.Column(2).Style.Alignment.SetWrapText(); bp.Column(5).Style.Alignment.SetWrapText();
                bp.SheetView.FreezeRows(3);

                // ---- Pieces
                IXLWorksheet pc = wb.Worksheets.Add("Pièces");
                string[] ph = { "N°", "Pièce", priced ? "Fournie" : "Exigée", "Valable jusqu'au", "Note" };
                for (int i = 0; i < ph.Length; i++) pc.Cell(1, i + 1).Value = ph[i];
                pc.Range(1, 1, 1, 5).Style.Font.SetBold().Font.SetFontColor(XLColor.White).Fill.SetBackgroundColor(XLColor.FromHtml("#" + Blue));
                int pr = 2;
                foreach (TenderPiece p in r.Tender.Pieces)
                {
                    pc.Cell(pr, 1).Value = pr - 1;
                    pc.Cell(pr, 2).Value = p.Name;
                    pc.Cell(pr, 3).Value = priced ? (p.Provided ? "Oui" : "NON") : "Oui";
                    if (priced && !p.Provided) pc.Cell(pr, 3).Style.Font.SetFontColor(XLColor.FromHtml("#" + Red));
                    if (p.ValidUntil.HasValue) pc.Cell(pr, 4).Value = p.ValidUntil.Value;
                    pc.Cell(pr, 5).Value = p.Note ?? string.Empty;
                    pr++;
                }
                pc.Column(4).Style.DateFormat.Format = "dd/mm/yyyy";
                pc.Column(1).Width = 5; pc.Column(2).Width = 55; pc.Column(3).Width = 10; pc.Column(4).Width = 16; pc.Column(5).Width = 40;
                wb.SaveAs(path);
            }
        }
    }
}

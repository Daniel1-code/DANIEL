using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using DanCI.BOQ.Core.Model;

namespace DanCI.BOQ.Core.Audit
{
    /// <summary>Resultat d'un critere de la charte.</summary>
    public enum CharterStatus
    {
        Ok,
        Warning,
        Failed
    }

    /// <summary>Une exigence de la charte de modelisation : ce qu'il faut, pourquoi, comment le corriger dans Revit.</summary>
    public sealed class CharterRule
    {
        public string Id { get; set; }
        public int Number { get; set; }
        public string Theme { get; set; }
        public string Title { get; set; }
        public string Requirement { get; set; }
        public string Why { get; set; }
        public string HowToFix { get; set; }
        /// <summary>Poids du critere dans la note sur 100.</summary>
        public int Weight { get; set; }
    }

    /// <summary>Resultat d'un critere sur la maquette analysee.</summary>
    public sealed class CharterCheck
    {
        public CharterRule Rule { get; set; }
        public CharterStatus Status { get; set; }
        /// <summary>Mesure lisible : « 12 éléments sur 840 (1,4 %) ».</summary>
        public string Measure { get; set; }
        public int Affected { get; set; }
        public List<ElementRef> Elements { get; } = new List<ElementRef>();

        public string StatusLabel => Status == CharterStatus.Ok ? "Conforme" : Status == CharterStatus.Warning ? "À vérifier" : "À corriger";
        public string StatusColor => Status == CharterStatus.Ok ? "#2EBD6B" : Status == CharterStatus.Warning ? "#FFC21A" : "#F0306E";
    }

    /// <summary>Controle de la maquette selon la charte : note sur 100, verdict, un resultat par critere.</summary>
    public sealed class ModelCheckReport
    {
        public List<CharterCheck> Checks { get; } = new List<CharterCheck>();
        public int ElementCount { get; set; }
        public int Score { get; set; }
        public string Verdict => Score >= 85 ? "Maquette prête pour le métré" : Score >= 60 ? "Métré possible, points à vérifier" : "Maquette à reprendre avant le métré";
        public string VerdictColor => Score >= 85 ? "#2EBD6B" : Score >= 60 ? "#FFC21A" : "#F0306E";
        public int Failed => Checks.Count(c => c.Status == CharterStatus.Failed);
        public int Warnings => Checks.Count(c => c.Status == CharterStatus.Warning);
    }

    /// <summary>
    /// Charte de modelisation DanCI : ce que la maquette Revit doit contenir pour un metre juste,
    /// et controle automatique de la maquette analysee (a partir du metre et de l'audit).
    /// </summary>
    public static class ModelCharter
    {
        private static readonly CultureInfo Fr = CultureInfo.GetCultureInfo("fr-FR");

        public static IReadOnlyList<CharterRule> Rules { get; } = BuildRules();

        private static List<CharterRule> BuildRules()
        {
            var r = new List<CharterRule>
            {
                new CharterRule { Id = "NIVEAUX", Theme = "Organisation", Title = "Chaque élément est rattaché à un niveau", Weight = 10,
                    Requirement = "Tout élément métré a un niveau de référence (niveau de base, niveau associé ou niveau de l'hôte).",
                    Why = "Le BOQ par niveau, le planning niveau par niveau, la 4D et le suivi reposent sur le niveau de chaque élément.",
                    HowToFix = "Propriétés de l'élément > Contraintes > Niveau de base / Niveau. Pour les éléments sans niveau (modèles in situ, éléments isolés), les recréer avec un niveau." },
                new CharterRule { Id = "COTES", Theme = "Organisation", Title = "Les niveaux ont une cote", Weight = 4,
                    Requirement = "Les niveaux utilisés sont de vrais niveaux Revit (avec altitude), nommés clairement (RDC, Étage 1, Toiture…).",
                    Why = "La cote ordonne les niveaux du bas vers le haut : BOQ par niveau, enchaînement du planning, terrassement sous le premier niveau.",
                    HowToFix = "Vue en élévation : vérifier chaque niveau (altitude, nom). Éviter les niveaux de travail inutiles ou dupliqués." },
                new CharterRule { Id = "MATERIAUX", Theme = "Matériaux", Title = "Matériaux renseignés", Weight = 10,
                    Requirement = "Chaque élément a un matériau réel (béton, maçonnerie, acier, menuiserie…), jamais « Par catégorie » ni « Par défaut ».",
                    Why = "Le matériau choisit l'article du BOQ, le prix et le sous-détail ; sans lui la quantité part en « Non classés » ou dans un mauvais article.",
                    HowToFix = "Modifier le type > Structure (murs, sols, toits) ou paramètre Matériau structurel (poteaux, poutres, fondations) ; affecter un matériau du gabarit de l'entreprise." },
                new CharterRule { Id = "GENERIQUES", Theme = "Matériaux", Title = "Pas d'éléments génériques", Weight = 6,
                    Requirement = "Les types « Générique », « Modèle générique » et les matériaux génériques sont remplacés par des types réels.",
                    Why = "Un mur « Générique - 200 mm » ne dit pas s'il est en parpaing, en brique ou en béton : le prix est faux.",
                    HowToFix = "Remplacer le type par un type du gabarit (ex. « Mur parpaing 20 enduit 2 faces ») ; onglet Matériaux > Génériques de DanCI pour la liste." },
                new CharterRule { Id = "BETON", Theme = "Structure", Title = "Classe de béton identifiable", Weight = 8,
                    Requirement = "Le nom du matériau béton contient sa classe (C25/30, B25, dosage 350 kg…).",
                    Why = "Chaque classe de béton a son prix ; sans classe, DanCI applique une hypothèse à valider.",
                    HowToFix = "Gérer > Matériaux : renommer « Béton » en « Béton C25/30 » (ou dupliquer un matériau par classe)." },
                new CharterRule { Id = "ARMATURES", Theme = "Structure", Title = "Armatures modélisées ou ratio assumé", Weight = 8,
                    Requirement = "Les éléments porteurs en béton armé ont leurs armatures modélisées, ou un ratio (kg/m³) validé par le BET.",
                    Why = "L'acier est un poste lourd : un élément sans armature ni ratio sous-estime le devis.",
                    HowToFix = "Modéliser les armatures (Structure > Armature) ou renseigner le ratio dans Paramètres du projet > Réglages du métré ; faire valider le ratio par le BET." },
                new CharterRule { Id = "PROFILS", Theme = "Structure", Title = "Profilés métalliques connus", Weight = 4,
                    Requirement = "Les profilés métalliques utilisent des familles avec la masse linéique (IPE, HEA, UPN… du catalogue).",
                    Why = "La charpente métallique se chiffre au kilogramme.",
                    HowToFix = "Charger les profilés depuis la bibliothèque Revit (Charger une famille > Ossature structurelle > Acier) plutôt que des familles dessinées." },
                new CharterRule { Id = "STRUCTURE", Theme = "Structure", Title = "Ossature avec les catégories structurelles", Weight = 6,
                    Requirement = "Poteaux, poutres et fondations sont modélisés avec les catégories structurelles (Poteaux porteurs, Ossature, Fondations).",
                    Why = "Coffrages et armatures ne sont calculés que sur les éléments structurels.",
                    HowToFix = "Utiliser les outils Structure > Poteau, Poutre, Fondation ; cocher « Structurel » sur les murs et dalles porteurs." },
                new CharterRule { Id = "PIECES", Theme = "Finitions", Title = "Pièces placées et fermées", Weight = 8,
                    Requirement = "Chaque local est une pièce Revit placée, fermée par des murs ou des séparateurs de pièce.",
                    Why = "Sols, plinthes, plafonds, enduits et peintures intérieurs sont mesurés à partir des pièces.",
                    HowToFix = "Architecture > Pièce ; ajouter des séparateurs de pièce aux ouvertures ; supprimer les pièces non placées (nomenclature des pièces)." },
                new CharterRule { Id = "MURS", Theme = "Finitions", Title = "Murs avec hauteur liée", Weight = 6,
                    Requirement = "Les murs ont une contrainte supérieure liée à un niveau (ou une hauteur cohérente), sans hauteur « non liée » arbitraire.",
                    Why = "La hauteur fait la surface des murs, des enduits et de la peinture.",
                    HowToFix = "Propriétés du mur > Contrainte supérieure : « Jusqu'au niveau : … » avec le décalage voulu." },
                new CharterRule { Id = "DOUBLONS", Theme = "Qualité", Title = "Pas de doublons ni de chevauchements", Weight = 10,
                    Requirement = "Aucun élément superposé ou en double ; les éléments qui se croisent sont joints.",
                    Why = "Un doublon compte deux fois le béton ou la maçonnerie.",
                    HowToFix = "Gérer > Avertissements (éléments identiques au même endroit) ; Modifier > Joindre la géométrie ; supprimer les copies." },
                new CharterRule { Id = "CLASSEMENT", Theme = "Qualité", Title = "Quantités reconnues par le catalogue", Weight = 10,
                    Requirement = "Toutes les quantités sont rattachées à un article (pas de « Non classés »).",
                    Why = "Une quantité non classée n'est pas chiffrée.",
                    HowToFix = "Onglet BOQ > lot NC : corriger le matériau ou le type de l'élément, ou compléter le catalogue des articles." },
                new CharterRule { Id = "LIENS", Theme = "Qualité", Title = "Liens Revit chargés", Weight = 6,
                    Requirement = "Les maquettes liées à métrer (structure, MEP…) sont chargées et cochées dans « Liens RVT ».",
                    Why = "Un lien déchargé n'est pas métré : des lots entiers disparaissent du devis.",
                    HowToFix = "Gérer > Gérer les liens > Recharger ; puis cocher le lien dans DanCI avant d'analyser." },
                new CharterRule { Id = "FIABILITE", Theme = "Qualité", Title = "Quantités mesurées plutôt qu'estimées", Weight = 10,
                    Requirement = "Au moins 85 % du montant (ou des quantités) vient de mesures sur la géométrie, le reste d'estimations explicites.",
                    Why = "Une estimation (ratio, valeur par défaut) doit rester l'exception : elle figure dans « Hypothèses à valider ».",
                    HowToFix = "Onglet Audit et feuille « Hypothèses à valider » : traiter d'abord les postes estimés les plus lourds." }
            };
            for (int i = 0; i < r.Count; i++) r[i].Number = i + 1;
            return r;
        }

        private static readonly string[] StructuralCategories = { "OST_StructuralColumns", "OST_StructuralFraming", "OST_StructuralFoundation" };

        /// <summary>Controle la maquette analysee.</summary>
        public static ModelCheckReport Check(IReadOnlyList<ElementQuantity> quantities, AuditReport audit, IReadOnlyDictionary<string, double> levelElevations)
        {
            quantities = quantities ?? new ElementQuantity[0];
            var findings = audit?.Findings ?? new List<AuditFinding>();
            var active = quantities.Where(q => !q.ExcludedByUser).ToList();
            var all = new HashSet<ElementRef>(active.Select(ElementRef.Of));
            int total = all.Count;
            var report = new ModelCheckReport { ElementCount = total };

            string Share(int n) => n + " élément(s) sur " + total + (total > 0 ? " (" + ((double)n / total * 100).ToString("0.#", Fr) + " %)" : string.Empty);
            CharterCheck New(string id) => new CharterCheck { Rule = Rules.First(x => x.Id == id) };
            CharterStatus ByShare(int n, double fail = 0.05) =>
                n == 0 ? CharterStatus.Ok : total > 0 && (double)n / total > fail ? CharterStatus.Failed : CharterStatus.Warning;
            CharterCheck FromAudit(string id, Func<string, bool> codes, double fail = 0.05, bool warnOnly = false)
            {
                CharterCheck c = New(id);
                var refs = findings.Where(f => codes(f.Code)).SelectMany(f => f.ElementRefs).Distinct().ToList();
                int nFindings = findings.Count(f => codes(f.Code));
                c.Elements.AddRange(refs);
                c.Affected = refs.Count;
                c.Status = refs.Count == 0 && nFindings > 0 ? CharterStatus.Warning : ByShare(refs.Count, fail);
                if (warnOnly && c.Status == CharterStatus.Failed) c.Status = CharterStatus.Warning;
                c.Measure = refs.Count > 0 ? Share(refs.Count) : nFindings > 0 ? nFindings + " constat(s) d'audit" : "aucun constat";
                return c;
            }

            // 1. Niveaux.
            CharterCheck lv = New("NIVEAUX");
            var noLevel = active.Where(q => string.IsNullOrWhiteSpace(q.Level)).Select(ElementRef.Of).Distinct().ToList();
            lv.Elements.AddRange(noLevel);
            lv.Affected = noLevel.Count;
            lv.Status = ByShare(noLevel.Count, 0.02);
            lv.Measure = noLevel.Count == 0 ? "tous les éléments ont un niveau" : Share(noLevel.Count) + " sans niveau";
            report.Checks.Add(lv);

            // 2. Cotes des niveaux.
            CharterCheck co = New("COTES");
            var levels = active.Select(q => q.Level).Where(l => !string.IsNullOrWhiteSpace(l)).Distinct().ToList();
            var noElev = levels.Where(l => levelElevations == null || !levelElevations.ContainsKey(l)).ToList();
            co.Affected = noElev.Count;
            co.Status = levels.Count == 0 ? CharterStatus.Failed : noElev.Count == 0 ? CharterStatus.Ok : CharterStatus.Warning;
            co.Measure = levels.Count == 0 ? "aucun niveau trouvé"
                : noElev.Count == 0 ? levels.Count + " niveau(x), tous cotés"
                : noElev.Count + " niveau(x) sans cote sur " + levels.Count + " : " + string.Join(", ", noElev.Take(4)) + (noElev.Count > 4 ? "…" : string.Empty);
            report.Checks.Add(co);

            // 3 a 7. Constats de l'audit.
            report.Checks.Add(FromAudit("MATERIAUX", c => c == "SANS_MATERIAU" || c == "MATERIAU_PAR_DEFAUT"));
            report.Checks.Add(FromAudit("GENERIQUES", c => c != null && c.StartsWith("ELEMENT_GENERIQUE", StringComparison.Ordinal), 0.10));
            report.Checks.Add(FromAudit("BETON", c => c == "BETON_SANS_CLASSE", 0.20, warnOnly: true));
            CharterCheck ar = FromAudit("ARMATURES", c => c == "ARMATURES_MANQUANTES" || c == "ARMATURES_PAR_RATIO" || c == "FERRAILLAGE_INCOMPLET");
            bool missingRebar = findings.Any(f => f.Code == "ARMATURES_MANQUANTES");
            if (!missingRebar && ar.Status == CharterStatus.Failed) ar.Status = CharterStatus.Warning; // ratio assume : estimation, pas une erreur
            if (!missingRebar && ar.Affected > 0) ar.Measure += " par ratio (à faire valider)";
            report.Checks.Add(ar);
            report.Checks.Add(FromAudit("PROFILS", c => c == "PROFIL_SANS_MASSE", 0.20));

            // 8. Ossature structurelle.
            CharterCheck st = New("STRUCTURE");
            bool hasConcrete = active.Any(q => q.Kind == QuantityKinds.ConcreteVolume);
            var structural = active.Where(q => StructuralCategories.Contains(q.Category)).Select(ElementRef.Of).Distinct().Count();
            st.Status = !hasConcrete || structural > 0 ? CharterStatus.Ok : CharterStatus.Warning;
            st.Measure = structural > 0 ? structural + " élément(s) porteur(s) en catégories structurelles"
                : hasConcrete ? "béton modélisé sans poteau, poutre ni fondation structurels : coffrages et armatures réduits" : "pas d'ossature en béton";
            report.Checks.Add(st);

            // 9 a 12.
            CharterCheck pi = FromAudit("PIECES", c => c == "PIECE_NON_PLACEE" || c == "PIECE_NON_FERMEE", 0.10);
            bool hasRooms = active.Any(q => q.Category == "OST_Rooms");
            if (!hasRooms && pi.Status == CharterStatus.Ok)
            {
                pi.Status = CharterStatus.Warning;
                pi.Measure = "aucune pièce : sols, plafonds et finitions intérieures non métrés par pièce";
            }
            report.Checks.Add(pi);
            report.Checks.Add(FromAudit("MURS", c => c == "MUR_SANS_HAUTEUR_LIEE", 0.20, warnOnly: true));
            report.Checks.Add(FromAudit("DOUBLONS", c => c == "DOUBLON_REVIT" || c == "QUANTITE_EN_DOUBLE" || c == "CHEVAUCHEMENT_NON_JOINT" ||
                                                          c == "DOUBLON_PROBABLE" || c == "DOUBLON_POSITION", 0.01));
            report.Checks.Add(FromAudit("CLASSEMENT", c => c == "NON_CLASSE"));
            CharterCheck li = FromAudit("LIENS", c => c == "LIEN_DECHARGE");
            if (findings.Any(f => f.Code == "LIEN_DECHARGE")) li.Status = CharterStatus.Failed;
            report.Checks.Add(li);

            // 13. Fiabilite.
            CharterCheck fi = New("FIABILITE");
            decimal? measured = audit?.ReliabilityIndex;
            if (!measured.HasValue && audit != null && audit.MeasuredShareByKind.Count > 0) measured = audit.MeasuredShareByKind.Values.Average();
            if (!measured.HasValue && active.Count > 0) measured = (decimal)active.Count(q => q.Reliability == Reliability.Measured) / active.Count;
            fi.Status = !measured.HasValue ? CharterStatus.Warning : measured.Value >= 0.85m ? CharterStatus.Ok : measured.Value >= 0.6m ? CharterStatus.Warning : CharterStatus.Failed;
            fi.Measure = measured.HasValue ? (measured.Value * 100m).ToString("0.#", Fr) + " % mesuré" : "aucune quantité";
            report.Checks.Add(fi);

            int sum = report.Checks.Sum(c => c.Rule.Weight);
            double got = report.Checks.Sum(c => c.Rule.Weight * (c.Status == CharterStatus.Ok ? 1.0 : c.Status == CharterStatus.Warning ? 0.5 : 0.0));
            report.Score = sum == 0 ? 0 : (int)Math.Round(got / sum * 100);
            if (total == 0) report.Score = 0;
            return report;
        }
    }
}

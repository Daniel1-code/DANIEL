using System;
using System.Collections.Generic;
using System.Linq;
using DanCI.BOQ.Core;
using QuestPDF.Fluent;
using QuestPDF.Helpers;
using QuestPDF.Infrastructure;

namespace DanCI.BOQ.Export.Pdf
{
    /// <summary>
    /// GUIDE UTILISATEUR en francais (PDF) : installation, premiers pas, reglages du metre, prix,
    /// sous-detail, planning et Gantt, Studio 4D, exports, hypotheses a valider, depannage.
    /// Les illustrations sont produites par l'extension sur un projet exemple (tableau de bord,
    /// Gantt) et par des schemas : ce ne sont pas des captures d'ecran de Revit.
    /// </summary>
    public static class UserGuidePdf
    {
        private const string Blue = "#1F4E79";
        private const string Accent = "#C05600";
        private const string Soft = "#EEF4FA";

        /// <param name="dashboardSvg">Tableau de bord exporte d'un projet exemple (facultatif).</param>
        /// <param name="ganttSvgs">Pages de Gantt d'un projet exemple (facultatif).</param>
        public static byte[] Generate(string dashboardSvg = null, IReadOnlyList<string> ganttSvgs = null)
        {
            BoqPdfWriter.EnsureConfigured();
            return Document.Create(doc =>
            {
                doc.Page(page =>
                {
                    page.Size(PageSizes.A4);
                    page.Margin(36);
                    page.DefaultTextStyle(t => t.FontSize(9.5f).LineHeight(1.25f));
                    page.Header().Row(r =>
                    {
                        r.RelativeItem().Text("DanCI — Métré & BOQ · Guide utilisateur").FontSize(8).FontColor(Colors.Grey.Darken1);
                        r.ConstantItem(120).AlignRight().Text("version " + ProductInfo.ApplicationVersion).FontSize(8).FontColor(Colors.Grey.Darken1);
                    });
                    page.Footer().AlignRight().Text(t =>
                    {
                        t.DefaultTextStyle(s => s.FontSize(8).FontColor(Colors.Grey.Darken1));
                        t.Span("Page ");
                        t.CurrentPageNumber();
                        t.Span(" / ");
                        t.TotalPages();
                    });
                    page.Content().Column(col =>
                    {
                        col.Spacing(5);
                        Cover(col);
                        Contents(col);
                        foreach (var section in Sections(dashboardSvg, ganttSvgs)) section(col);
                    });
                });
            }).GeneratePdf();
        }

        // ------------------------------------------------------------ mise en forme
        private static void H1(ColumnDescriptor col, string number, string title)
        {
            col.Item().PageBreak();
            col.Item().PaddingBottom(4).BorderBottom(2).BorderColor(Blue).Text(number + ". " + title).FontSize(17).Bold().FontColor(Blue);
        }

        private static void H2(ColumnDescriptor col, string title) =>
            col.Item().PaddingTop(8).Text(title).FontSize(12).Bold().FontColor(Blue);

        /// <summary>Symboles absents de la police du PDF : retires (le texte reste lisible sans eux).</summary>
        private static string T(string s)
        {
            if (string.IsNullOrEmpty(s)) return s;
            foreach (string sym in new[] { "✅", "⚠️", "⚠", "✍", "💾", "🎬", "📌", "📄", "⏺", "⏸", "▶", "▤", "⊙", "↺", "▮▮", "✕" })
                s = s.Replace(sym + " ", string.Empty).Replace(sym, string.Empty);
            return s.Replace("Voir (dans la fenêtre)", "Voir");
        }

        private static void P(ColumnDescriptor col, string text) => col.Item().Text(T(text));

        private static void Steps(ColumnDescriptor col, params string[] steps)
        {
            int i = 0;
            foreach (string s in steps)
            {
                i++;
                col.Item().PaddingLeft(6).Row(r =>
                {
                    r.ConstantItem(20).Height(16).Background(Blue).AlignCenter().AlignMiddle().Text(i.ToString()).FontColor(Colors.White).Bold().FontSize(8.5f);
                    r.ConstantItem(8);
                    r.RelativeItem().Text(T(s));
                });
            }
        }

        private static void Bullets(ColumnDescriptor col, params string[] items)
        {
            foreach (string s in items)
                col.Item().PaddingLeft(10).Row(r =>
                {
                    r.ConstantItem(12).Text("•").FontColor(Blue).Bold();
                    r.RelativeItem().Text(T(s));
                });
        }

        private static void Note(ColumnDescriptor col, string title, string text, string color = Accent) =>
            col.Item().PaddingVertical(4).BorderLeft(3).BorderColor(color).Background(Soft).Padding(8).Column(c =>
            {
                c.Item().Text(title).Bold().FontColor(color);
                c.Item().Text(T(text));
            });

        private static void Table(ColumnDescriptor col, string[] head, params string[][] rows) =>
            col.Item().PaddingVertical(4).Table(t =>
            {
                t.ColumnsDefinition(c =>
                {
                    c.RelativeColumn(1.1f);
                    for (int i = 1; i < head.Length; i++) c.RelativeColumn(2.4f);
                });
                t.Header(h =>
                {
                    foreach (string x in head) h.Cell().Background(Blue).Padding(4).Text(x).FontColor(Colors.White).Bold().FontSize(8.5f);
                });
                int k = 0;
                foreach (string[] row in rows)
                {
                    bool z = k++ % 2 == 1;
                    for (int i = 0; i < row.Length; i++)
                    {
                        var text = t.Cell().Background(z ? "#F5F8FB" : Colors.White).BorderBottom(0.5f).BorderColor(Colors.Grey.Lighten2).Padding(4)
                            .Text(T(row[i])).FontSize(8.5f);
                        if (i == 0) text.SemiBold();
                    }
                }
            });

        private static void Figure(ColumnDescriptor col, string svg, string caption, float height)
        {
            if (string.IsNullOrEmpty(svg)) return;
            col.Item().PaddingTop(6).Border(0.5f).BorderColor(Colors.Grey.Lighten1).Height(height).Svg(svg).FitArea();
            col.Item().AlignCenter().Text(caption).FontSize(8).Italic().FontColor(Colors.Grey.Darken2);
        }

        // ------------------------------------------------------------ couverture et sommaire
        private static void Cover(ColumnDescriptor col)
        {
            col.Item().Height(130);
            col.Item().Text("DanCI").FontSize(40).Bold().FontColor(Blue);
            col.Item().Text("Métré & BOQ pour Revit").FontSize(22).FontColor(Blue);
            col.Item().PaddingTop(10).Width(120).Height(4).Background(Accent);
            col.Item().PaddingTop(16).Text("GUIDE UTILISATEUR").FontSize(16).Bold();
            col.Item().Text("Version " + ProductInfo.ApplicationVersion + " — Revit 2025, 2026, 2027").FontSize(11).FontColor(Colors.Grey.Darken2);
            col.Item().PaddingTop(30).Text("Du modèle Revit au devis : métré, bordereau des prix, sous-détail, planning, simulation 4D et dossier d'exports.")
                .FontSize(11).Italic();
            col.Item().Height(140);
            Note(col, "À propos des illustrations",
                "Les figures de ce guide sont produites par l'extension sur un projet exemple (tableau de bord, Gantt) ou sont des schémas. " +
                "Ce ne sont pas des captures d'écran de Revit : l'aspect exact des fenêtres peut différer légèrement selon votre écran.", Blue);
        }

        private static void Contents(ColumnDescriptor col)
        {
            col.Item().PageBreak();
            col.Item().Text("Sommaire").FontSize(17).Bold().FontColor(Blue);
            string[] items =
            {
                "1. Installation et mise à jour", "2. Premiers pas : analyser un modèle", "3. Lire le résultat : BOQ, fiabilité, tableau de bord",
                "4. Réglages du métré : terrain naturel, terrassements, finitions", "5. Saisir les prix : bordereau des prix (BPU)",
                "6. Sous-détail des prix : déboursé sec", "7. BOQ descriptif et temps unitaires", "8. Planning et Gantt",
                "9. Studio 4D : simulation de la construction", "10. Exports : Excel, PDF, MS Project, CSV, nomenclatures",
                "11. Hypothèses à valider", "12. Paramètres du projet", "13. Dépannage et assistance"
            };
            foreach (string s in items) col.Item().PaddingLeft(10).PaddingVertical(2).Text(s).FontSize(11);
            col.Item().PaddingTop(14);
            Note(col, "Le principe de l'extension",
                "DanCI n'invente jamais une quantité ni un prix. Tout ce qui est mesuré sur la maquette est marqué « Mesuré » ; tout ce qui est estimé " +
                "(ratio, valeur par défaut, finition non modélisée) est marqué « Estimé » avec son hypothèse ; tout ce qui est saisi à la main est marqué « Manuel ». " +
                "Un prix absent reste « à chiffrer » ou « à renseigner ».", Blue);
            Figure(col, WorkflowSvg(), "Figure 1 — Le parcours type, du modèle au dossier d'exports (schéma).", 120);
        }

        private static IEnumerable<Action<ColumnDescriptor>> Sections(string dashboardSvg, IReadOnlyList<string> gantt)
        {
            yield return col =>
            {
                H1(col, "1", "Installation et mise à jour");
                P(col, "L'extension s'installe pour l'utilisateur courant, sans droits d'administrateur. Revit doit être fermé.");
                H2(col, "Fichiers à télécharger");
                Table(col, new[] { "Fichier", "Rôle" },
                    new[] { "ETAPE1_…_Revit2026.zip", "L'extension pour votre version de Revit (un fichier par version : 2025, 2026, 2027)." },
                    new[] { "ETAPE2_Composants-PDF_partie1.zip", "Composants de l'export PDF, partie 1 (une seule fois)." },
                    new[] { "ETAPE3_Composants-PDF_partie2.zip", "Composants de l'export PDF, partie 2 (une seule fois)." });
                H2(col, "Installer en un double-clic");
                Steps(col,
                    "Téléchargez tous les fichiers dans le même dossier (par exemple Téléchargements), sans les ouvrir.",
                    "Fermez Revit.",
                    "Décompressez UN seul fichier ETAPE1 (clic droit > Extraire tout…).",
                    "Double-cliquez sur Installer.cmd dans le dossier obtenu.",
                    "Lisez le résumé : « version … en place » et « Composants PDF COMPLETS » en vert.",
                    "Ouvrez Revit : onglet DanCI, panneau Métré & BOQ. Si Revit le demande, choisissez « Toujours charger ».");
                P(col, "L'installateur vérifie que la version de Revit du fichier est bien installée, affiche la version déjà en place et la nouvelle, " +
                       "demande confirmation avant un retour à une version plus ancienne, installe les composants PDF trouvés dans le dossier " +
                       "et le paquet de l'autre version de Revit s'il a été téléchargé.");
                Note(col, "Mise à jour", "Seul le nouveau fichier ETAPE1 est nécessaire. Vos prix (config\\prix_unitaires.json), votre logo et les réglages enregistrés dans vos projets sont conservés ; l'ancienne configuration est sauvegardée.");
                H2(col, "Les boutons du ruban (onglet DanCI)");
                Table(col, new[] { "Bouton", "Ce qu'il fait" },
                    new[] { "Métré & BOQ", "Ouvre la fenêtre principale : analyse, BOQ, prix, planning, exports." },
                    new[] { "Paramètres projet", "Identité du projet, client, entreprise, devis (TVA, devise), page de garde, réglages du métré." },
                    new[] { "Tableau de bord", "Synthèse visuelle de la dernière analyse." },
                    new[] { "Diagramme 3D", "Diagramme du métré ancré dans Revit, à côté de la vue 3D." },
                    new[] { "Diagnostic métré", "Analyse complète et fichiers CSV de contrôle." },
                    new[] { "Autotest", "Vérifie toute l'installation en une minute et crée un fichier de support." },
                    new[] { "À propos", "Version installée et emplacement des fichiers." });
            };
            yield return col =>
            {
                H1(col, "2", "Premiers pas : analyser un modèle");
                Steps(col,
                    "Ouvrez le projet Revit, de préférence avec une vue 3D.",
                    "Cliquez sur Métré & BOQ dans l'onglet DanCI.",
                    "Choisissez la Portée : modèle entier, vue active, sélection ou niveaux.",
                    "Choisissez la Phase métrée. Cochez « Démolitions de la phase (lot séparé) » pour chiffrer les démolitions.",
                    "Cochez les Liens RVT à métrer (chaque instance de lien est un bâtiment).",
                    "Cliquez sur Analyser. L'analyse lit le modèle sans jamais le modifier.");
                Note(col, "Phases", "Sans phase choisie, les éléments de toutes les phases sont comptés, existants et démolis compris : un avertissement le rappelle. " +
                                    "Pour un projet de rénovation, choisissez la phase des travaux neufs. Les pièces d'une autre phase sont écartées, " +
                                    "de même que les éléments existants, temporaires ou futurs.");
                Note(col, "Maquettes liées", "Un lien dont la phase n'existe pas sous le même nom est compté toutes phases, avec une erreur dans l'audit. " +
                                            "Un lien contenu dans un autre lien n'est pas métré (avertissement LIEN_IMBRIQUE) : liez-le directement dans le projet hôte.", Blue);
                H2(col, "Les onglets de la fenêtre");
                Table(col, new[] { "Onglet", "Contenu" },
                    new[] { "Tableau de bord", "Note de santé, répartition par lot, prix à saisir, voyants, Pareto des articles." },
                    new[] { "BOQ", "Le bordereau des quantités par niveau ou par lot, avec le détail de chaque ligne." },
                    new[] { "Niveaux / Matériaux", "Quantités et matériaux par niveau." },
                    new[] { "Planning", "Le Gantt du chantier (voir chapitre 8)." },
                    new[] { "Bordereau des prix (BPU)", "Les articles présents dans le modèle et leurs prix (chapitre 5)." },
                    new[] { "BOQ descriptif", "Prescriptions, composition réelle et mode de métré de chaque article." },
                    new[] { "Temps unitaires", "Heures-homme par unité et par lot." },
                    new[] { "Sous-détail des prix", "Déboursé sec de chaque article (chapitre 6)." },
                    new[] { "Audit / Exclus", "Contrôles du modèle et éléments non métrés, avec la raison." });
            };
            yield return col =>
            {
                H1(col, "3", "Lire le résultat : BOQ, fiabilité, tableau de bord");
                P(col, "Chaque ligne du BOQ indique sa quantité nette, sa quantité valorisée (nette × coefficients de pertes si le devis est en quantités brutes), son prix unitaire, son montant et son statut.");
                Table(col, new[] { "Marque", "Signification" },
                    new[] { "Mesuré (vert)", "Quantité lue sur la géométrie réelle ou sur un paramètre calculé fiable." },
                    new[] { "Estimé (orange)", "Ratio, valeur par défaut ou finition non modélisée : l'hypothèse est toujours affichée." },
                    new[] { "Manuel", "Forfait ou ligne saisie à la main." },
                    new[] { "À chiffrer", "Aucun prix unitaire : la ligne n'entre pas dans le total." });
                P(col, "Le bouton Voir (⊙ dans la fenêtre) sélectionne dans Revit les éléments d'une ligne. La vue 3D colorée peut montrer les éléments Par lot, Par statut ou Par prix.");
                Figure(col, dashboardSvg, "Figure 2 — Tableau de bord exporté par l'extension (projet exemple).", 330);
            };
            yield return col =>
            {
                H1(col, "4", "Réglages du métré : terrain naturel, terrassements, finitions");
                P(col, "Paramètres projet > Réglages du métré. Ces réglages sont propres au projet et enregistrés avec lui. Après modification, relancez l'analyse.");
                Table(col, new[] { "Réglage", "Effet" },
                    new[] { "Niveau du terrain naturel + décalage (m)", "Altitude à partir de laquelle se calculent les fouilles. Sans réglage : niveau le plus bas du modèle." },
                    new[] { "Coefficient de foisonnement", "Volume de terre à évacuer = volume en place × coefficient." },
                    new[] { "Décapage de terre végétale, épaisseur (m)", "Décapage sur l'emprise du bâtiment." },
                    new[] { "Fouille en pleine masse sous les sous-sols", "Volume des sous-sols sous le terrain naturel." },
                    new[] { "Épaisseur du hérisson (m)", "Hérissonnage sous les dallages sur terre-plein." },
                    new[] { "Garde-corps, gouttières, faux-plafonds, murs-rideaux, plinthes", "Ouvrages de second œuvre à métrer." },
                    new[] { "Estimer les finitions que la maquette ne modélise pas", "Carrelage, faïence, enduits, peinture et plafonds estimés à partir des pièces (marqués « Estimé »). Retirés là où la maquette les modélise déjà." },
                    new[] { "Hauteur de faïence des pièces humides (m)", "Hauteur de faïence comptée dans les pièces humides." });
                Note(col, "Armatures", "Les armatures modélisées dans Revit (barres, armatures de surface et de chemin, treillis soudés) sont comptées directement : longueur × masse linéique du diamètre. " +
                                       "Un ratio (kg/m³) n'est appliqué qu'aux éléments en béton sans armature modélisée, et il est marqué « Estimé ».");
                P(col, "Les règles plus générales (catégories, matériaux reconnus, coefficients de pertes, ratios d'armatures) se trouvent dans le dossier config de l'installation : extraction.json, coefficients.json, regles_mapping.json.");
            };
            yield return col =>
            {
                H1(col, "5", "Saisir les prix : bordereau des prix (BPU)");
                P(col, "Le bordereau ne liste que les articles réellement présents dans le modèle, avec leurs variantes (famille, type, matériau). Une variante peut avoir son propre prix.");
                Steps(col,
                    "Ouvrez l'onglet Bordereau des prix (BPU).",
                    "Saisissez le prix unitaire de chaque ligne (la virgule ou le point sont acceptés).",
                    "Cliquez sur 💾 Enregistrer les prix et recalculer : les prix vont dans la bibliothèque du projet et le BOQ est recalculé.");
                Bullets(col,
                    "Prix : Choisir… pour utiliser une autre bibliothèque de prix ; Installation pour revenir à celle de l'installation.",
                    "Modèle Excel des prix… : un classeur à remplir hors de Revit, puis à recharger.",
                    "Paramètres projet > Prix unitaires : décomposition matériaux / main-d'œuvre / matériel (leur somme doit égaler le PU).",
                    "Paramètres projet > Devis : TVA, devise, majorations, taux de change, quantités nettes ou brutes.");
            };
            yield return col =>
            {
                H1(col, "6", "Sous-détail des prix : déboursé sec");
                Table(col, new[] { "Poste", "Calcul" },
                    new[] { "Main-d'œuvre / u", "temps unitaire (h.h/u) × taux horaire chargé" },
                    new[] { "Matériaux / u", "quantités par unité (dosages, compositions, pertes comprises) × prix d'achat" },
                    new[] { "Matériel / u", "% de la main-d'œuvre" },
                    new[] { "Déboursé sec / u", "main-d'œuvre + matériaux + matériel" },
                    new[] { "Prix de vente HT / u", "déboursé sec × K ; K = (1 + frais de chantier)(1 + frais généraux)(1 + aléas)(1 + bénéfice)" });
                Steps(col,
                    "Ouvrez l'onglet Sous-détail des prix.",
                    "Saisissez le taux horaire chargé, le % de matériel et les pourcentages de K ; le coefficient K s'affiche aussitôt.",
                    "Saisissez les prix d'achat rendus chantier. Les matériaux réellement utilisés par le modèle sont en tête (chaque type de porte et chaque carreau a sa propre ligne).",
                    "Cliquez sur Enregistrer et recalculer : les hypothèses sont gardées dans le projet, le PDF et l'Excel les reprennent.",
                    "Facultatif : Donner le prix calculé aux articles sans prix. Les prix existants ne sont jamais remplacés.");
                Note(col, "Aucun prix fourni", "L'extension ne contient ni prix d'achat ni taux horaire. Tant qu'une valeur manque, l'article reste « à renseigner » et la dernière colonne dit quoi compléter. " +
                                               "Un écart de plus de 15 % entre le PU actuel et le prix calculé est signalé en rouge.");
                P(col, "Compositions : béton (selon la classe), béton de propreté, acier, maçonnerie, enduits, coffrage, peinture, portes (bloc-porte du type Revit, quincaillerie, scellement), " +
                       "carrelage, faïence et plinthes (carreau du matériau Revit, mortier-colle, joint). D'autres compositions se déclarent dans config\\sous_detail.json.");
            };
            yield return col =>
            {
                H1(col, "7", "BOQ descriptif et temps unitaires");
                P(col, "Le BOQ descriptif décrit chaque article : prescription (texte du catalogue, à défaut texte TYPE en italique, à préciser dans le CCTP), composition réelle tirée du modèle " +
                       "(types et nombres, matériaux, niveaux), mode de métré et fiabilité.");
                P(col, "Les temps unitaires donnent les heures-homme par unité : heures par jour × effectif de l'équipe ÷ rendement journalier. Ils viennent de config\\planning.json " +
                       "(« rendements », « effectif », « effectifs », « heuresParJour ») et servent au planning et au sous-détail.");
            };
            yield return col =>
            {
                H1(col, "8", "Planning et Gantt");
                P(col, "Le planning se calcule à partir des quantités du BOQ par niveau : une tâche par lot et par niveau, durée = quantité ÷ rendement de l'équipe, enchaînements de chantier " +
                       "(terrassements, fondations, structure niveau par niveau avec délai de séchage, maçonnerie, toiture, menuiseries, finitions), chemin critique et jalons.");
                Bullets(col,
                    "Cochez Sous-tâches pour voir les ouvrages de chaque tâche, comme dans un vrai Gantt.",
                    "Filtrez par niveau, par lot ou par chemin critique.",
                    "Modifiez une durée, un décalage, le nombre d'équipes, un début ou une fin imposés : le planning se recalcule et s'enregistre dans le projet.",
                    "📌 Figer la référence : les glissements sont ensuite mesurés par rapport à ce planning de référence.",
                    "Saisissez l'avancement réel (%) : les retards apparaissent.",
                    "Proposer un enchaînement, ↺ Réinitialiser le planning : reviennent aux calculs automatiques.");
                if (gantt != null && gantt.Count > 0) Figure(col, gantt[0], "Figure 3 — Gantt produit par l'extension (projet exemple).", 300);
                Note(col, "MS Project et Primavera", "Onglet Planning, bouton « Exporter vers MS Project / Primavera… » : choisissez où enregistrer le fichier XML " +
                                                    "(le bouton Exporter Excel / PDF le crée aussi, sous le nom <projet>_Planning_MSProject.xml). Ouvrez-le dans MS Project (Fichier > Ouvrir, type XML) " +
                                                    "ou importez-le dans Primavera P6 (Fichier > Importer > Microsoft Project XML). Calendrier, lots, tâches, liens avec délais, débuts imposés, " +
                                                    "avancement, référence et jalons sont repris ; les ouvrages de chaque tâche sont dans ses notes.", Blue);
            };
            yield return col =>
            {
                H1(col, "9", "Studio 4D : simulation de la construction");
                P(col, "Bouton 🎬 Studio 4D dans la fenêtre. La vue 3D de Revit montre le bâtiment se construire, jour après jour, au rythme du planning.");
                Table(col, new[] { "Commande", "Effet" },
                    new[] { "▶ Lecture / ⏸ Pause", "Lance ou arrête la simulation ; faites glisser la date pour aller à un jour donné." },
                    new[] { "Pas d'avancement", "Petit pas : construction fluide ; grand pas : chantier parcouru plus vite." },
                    new[] { "Rotation du bâtiment", "La caméra tourne autour du bâtiment ; vitesse réglable à part." },
                    new[] { "Lecture rapide (sans arêtes)", "Cochée par défaut : lecture plus fluide. Les arêtes reviennent à l'arrêt." },
                    new[] { "Environnement de chantier", "Terrain, fouilles réelles sous le bâtiment, grue, échafaudages, engins." },
                    new[] { "Couleurs", "Matériaux réels, couleurs par état (à faire, en cours, terminé) ou par lot." },
                    new[] { "Rangs en volumes réels", "Les murs montent rang par rang avec leur vraie forme." },
                    new[] { "⏺ Enregistrer la vidéo", "Enregistre la simulation complète en MP4 (ou en AVI)." },
                    new[] { "📄 Rapport", "Rapport PDF de la simulation : captures datées, courbe en S, temps par étape." });
                Note(col, "Vidéo MP4", "La vidéo est enregistrée puis convertie en MP4 par l'encodeur intégré à Windows, en arrière-plan : Revit n'attend pas. " +
                                       "Si la conversion échoue, la vidéo reste en AVI (lisible avec VLC) et un message l'indique.", Blue);
                Note(col, "Si la simulation est lente", "Gardez « Lecture rapide » cochée, réduisez la taille de la fenêtre 3D, et envoyez le rapport de simulation : " +
                                                       "il indique le temps passé à chaque étape d'une image.");
            };
            yield return col =>
            {
                H1(col, "10", "Exports : Excel, PDF, MS Project, CSV, nomenclatures");
                P(col, "Bouton Exporter Excel / PDF (Aperçu… pour voir le PDF avant). Les fichiers sont créés dans le dossier du projet.");
                Table(col, new[] { "Fichier", "Contenu" },
                    new[] { "<projet>_BOQ.xlsx", "Page de garde, synthèse visuelle, tableau de bord, conception (images), BOQ, récapitulatif, hypothèses à valider, BPU, BOQ descriptif, " +
                                                 "temps unitaires, sous-détail des prix, matériaux, BOQ par niveau, planning, détail du métré, audit, hypothèses, exclus." },
                    new[] { "<projet>_BOQ.pdf", "Devis complet signé : page de garde, BOQ, BPU, descriptif, temps unitaires, sous-détail, hypothèses à valider, récapitulatifs, signatures, code de vérification, Gantt." },
                    new[] { "<projet>_Planning_MSProject.xml", "Planning pour MS Project et Primavera P6." },
                    new[] { "CSV bruts", "Lignes du BOQ et métré élément par élément, pour d'autres outils." });
                Bullets(col,
                    "▤ Nomenclatures BOQ : le BOQ dans les nomenclatures du projet Revit.",
                    "Écrire les codes dans le modèle : le code d'article de chaque élément dans un paramètre Revit.",
                    "Révisions : Enregistrer une révision maintenant, puis Comparer la dernière analyse à cette révision.");
                Note(col, "Code de vérification", "Le PDF porte un code QR avec l'empreinte du métré. Une nouvelle analyse du même modèle doit donner la même empreinte : tout écart signale un devis modifié ou un modèle changé.", Blue);
            };
            yield return col =>
            {
                H1(col, "11", "Hypothèses à valider");
                P(col, "Feuille « Hypothèses à valider » de l'Excel et page du PDF : tout ce que le devis estime, en un seul endroit, pour le maître d'ouvrage ou le contrôleur.");
                Bullets(col,
                    "Quantités estimées, avec le montant exposé ; ratios d'armatures ; coefficients de pertes.",
                    "Rendements et effectifs, calendrier, durées et délais forfaitaires.",
                    "Dosages des bétons et mortiers, taux horaire, coefficient K, prix d'achat manquants, compositions.",
                    "Prix unitaires manquants et textes types du BOQ descriptif.");
                P(col, "Chaque ligne donne la valeur retenue, où elle intervient, où la modifier et son statut : À VALIDER, À RENSEIGNER ou Validé. Les colonnes Visa et Commentaire de l'Excel, " +
                       "et les cases de signature du PDF, sont à remplir par les personnes qui valident.");
            };
            yield return col =>
            {
                H1(col, "12", "Paramètres du projet");
                Table(col, new[] { "Onglet", "Contenu" },
                    new[] { "Identité du projet", "Nom, numéro, lieu, indice, auteur, vérificateur." },
                    new[] { "Client / Notre entreprise", "Coordonnées, logo, RCCM, Id. Nat., NIF, banque." },
                    new[] { "Devis : TVA, devise", "Devise, TVA, majorations, taux de change, présentation du BOQ (par niveau ou par lot)." },
                    new[] { "Prix unitaires", "Bibliothèque du projet et décomposition des prix." },
                    new[] { "Page de garde", "Image, titre, mentions." },
                    new[] { "Échéancier", "Planning financier des paiements." },
                    new[] { "Réglages du métré", "Voir le chapitre 4." },
                    new[] { "Modèles de devis", "Enregistrer et réutiliser un jeu de paramètres." });
                P(col, "Cliquez sur Enregistrer les paramètres du projet : ils sont gardés dans un fichier à côté du projet Revit et repris à chaque ouverture.");
            };
            yield return col =>
            {
                H1(col, "13", "Dépannage et assistance");
                Steps(col,
                    "Cliquez sur Autotest (onglet DanCI). En une minute, l'extension vérifie l'installation.",
                    "Elle crée Documents\\DanCI\\BOQ\\DanCI-BOQ-support_<date>.zip. Envoyez ce fichier tel quel : il ne modifie pas votre projet.",
                    "En cas de message d'erreur, faites une capture de la fenêtre et joignez-la.");
                Table(col, new[] { "Symptôme", "Que faire" },
                    new[] { "Le PDF ne se crée pas", "Composants PDF absents : téléchargez ETAPE2 et ETAPE3 dans le même dossier que ETAPE1 et relancez Installer.cmd." },
                    new[] { "Revit ne charge pas l'extension", "Relancez Installer.cmd Revit fermé ; choisissez « Toujours charger » au démarrage." },
                    new[] { "« Ce paquet est pour Revit 20xx »", "Téléchargez le fichier ETAPE1 de votre version de Revit." },
                    new[] { "Quantités doublées", "Vérifiez la phase métrée et les liens cochés (un lien coché deux fois = deux bâtiments)." },
                    new[] { "Pièces sans finitions", "Placez des pièces fermées (Architecture > Pièce) puis relancez l'analyse." },
                    new[] { "Vidéo restée en AVI", "La conversion MP4 a échoué : la vidéo AVI est lisible avec VLC ; envoyez le journal via Autotest." });
                P(col, "Désinstaller : Desinstaller.cmd dans le dossier de l'ETAPE1.");
            };
        }

        /// <summary>Schema du parcours type.</summary>
        private static string WorkflowSvg()
        {
            string[] steps = { "Analyser le modèle", "Saisir les prix", "Sous-détail", "Planning / Gantt", "Studio 4D", "Exporter" };
            var sb = new System.Text.StringBuilder("<svg xmlns='http://www.w3.org/2000/svg' width='760' height='120' viewBox='0 0 760 120'>");
            for (int i = 0; i < steps.Length; i++)
            {
                double x = 8 + i * 125;
                sb.Append("<rect x='" + x + "' y='30' width='108' height='56' rx='10' fill='" + (i == 0 ? Blue : "#2E75B6") + "'/>");
                sb.Append("<text x='" + (x + 54) + "' y='52' text-anchor='middle' font-family='Lato' font-size='12' fill='white' font-weight='bold'>" + (i + 1) + "</text>");
                sb.Append("<text x='" + (x + 54) + "' y='72' text-anchor='middle' font-family='Lato' font-size='11' fill='white'>" + System.Security.SecurityElement.Escape(steps[i]) + "</text>");
                if (i < steps.Length - 1) sb.Append("<path d='M" + (x + 110) + " 58 L" + (x + 123) + " 58' stroke='" + Accent + "' stroke-width='3' marker-end='url(#a)'/>");
            }
            sb.Append("<defs><marker id='a' markerWidth='6' markerHeight='6' refX='3' refY='3' orient='auto'><path d='M0,0 L6,3 L0,6 z' fill='" + Accent + "'/></marker></defs>");
            sb.Append("<text x='380' y='112' text-anchor='middle' font-family='Lato' font-size='10' fill='#666'>Les hypothèses à valider accompagnent chaque étape</text></svg>");
            return sb.ToString();
        }
    }
}

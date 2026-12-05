using System;
using DanCI.BOQ.Core;
using QuestPDF.Fluent;
using QuestPDF.Helpers;
using QuestPDF.Infrastructure;

namespace DanCI.BOQ.Export.Pdf
{
    /// <summary>
    /// « Guide de l'éditeur — Licences DanCI » : fonctionnement des licences, pas à pas, et fiches à remplir
    /// à la main (conservation de la clé, demande de licence, activation, registre des licences émises).
    /// Document de l'éditeur : il ne contient aucune clé.
    /// </summary>
    public static class LicenseHandbookPdf
    {
        private const string Blue = "#13294B";
        private const string Night = "#0B1730";
        private const string Cyan = "#0097B2";
        private const string Soft = "#F3F7FC";
        private const string Ink = "#1E2A3B";
        private const string Muted = "#6B7A90";
        private const string Line = "#C9D6E6";
        private const string Warn = "#B4233F";

        public static byte[] Generate()
        {
            BoqPdfWriter.EnsureConfigured();
            return Document.Create(doc =>
            {
                doc.Page(page =>
                {
                    page.Size(PageSizes.A4);
                    page.Margin(0);
                    page.PageColor(Night);
                    page.Background().Svg(UserGuidePdf.CoverBackground(forQuote: true));
                    page.Content().PaddingHorizontal(56).PaddingTop(150).Column(col =>
                    {
                        col.Item().Text("GUIDE DE L'ÉDITEUR — DOCUMENT PERSONNEL").FontSize(10).SemiBold().LetterSpacing(0.25f).FontColor("#6FD3E6");
                        col.Item().PaddingTop(10).Text("Les licences").FontSize(40).Light().FontColor("#F2F6FF");
                        col.Item().Text("de DanCI — Métré & BOQ").FontSize(26).Light().FontColor("#BFEFFF");
                        col.Item().Height(26);
                        col.Item().Width(340).Text("Activation nominative liée au PC, sans Internet : toutes les procédures pas à pas — vendre, activer, renouveler, transférer, corriger — et les fiches à remplir.")
                            .FontSize(11.5f).Light().Italic().FontColor("#C9D6EA");
                        col.Item().PaddingTop(40).Width(340).Background("#16294A").CornerRadius(10).Padding(14).Column(c =>
                        {
                            c.Item().Text("À NE PAS DIFFUSER").FontSize(8).SemiBold().LetterSpacing(0.15f).FontColor("#FFB4C2");
                            c.Item().PaddingTop(4).Text("Ce guide décrit votre procédure d'éditeur. Il ne contient aucune clé, mais il n'est pas destiné aux clients.")
                                .FontSize(9.5f).FontColor("#E6EDF8");
                        });
                    });
                    page.Footer().PaddingHorizontal(56).PaddingBottom(30).Text("DanCI — Métré & BOQ · version " + ProductInfo.ApplicationVersion + " · Daniel AMISI RIDVAN")
                        .FontSize(8).FontColor("#8FA6C8");
                });

                doc.Page(page =>
                {
                    Setup(page);
                    page.Content().Column(col =>
                    {
                        col.Spacing(7);
                        // ------------------------------------------------------------ 1
                        H1(col, "1. Le système en une page");
                        P(col, "Depuis la version 0.112.0, DanCI fonctionne avec une licence NOMINATIVE et LIÉE AU PC, activée sans Internet. " +
                               "Le client vous envoie une demande ; vous lui renvoyez une clé ; il la colle dans DanCI avec le même nom et le même e-mail. C'est tout.");
                        Flow(col);
                        Table(col, new[] { "Règle", "Ce qui se passe" },
                            new[] { "Essai gratuit", "15 jours, toutes les fonctions. Les exports (PDF, Excel, Word) portent la mention « version d'évaluation »." },
                            new[] { "Après l'essai", "DanCI ne s'ouvre plus : seule la fenêtre « Activer DanCI » s'affiche. Les fichiers projet du client restent intacts." },
                            new[] { "Nom + e-mail", "Écrits dans la clé. À l'activation, le client doit les ressaisir à l'identique (majuscules et espaces en trop ignorés). Sinon : refus." },
                            new[] { "PC", "La clé contient le ou les codes PC autorisés. Sur un autre PC : refus." },
                            new[] { "Durée", "Annuelle (date de fin) ou à vie. Rappel dans DanCI 30 jours avant la fin, puis 7 jours de grâce où tout fonctionne encore. Ensuite : blocage." },
                            new[] { "Horloge", "Si quelqu'un recule la date du PC de plus de 2 jours pour tricher, DanCI refuse de s'ouvrir tant que la date n'est pas remise." },
                            new[] { "Sans Internet", "Rien n'est envoyé nulle part. La clé est signée par votre clé privée : personne d'autre ne peut en fabriquer une valable." });
                        Note(col, "Pourquoi une licence ANNUELLE par défaut",
                            "Sans Internet, une clé déjà donnée ne peut pas être désactivée à distance. La date de fin est donc votre seule protection : " +
                            "un client qui ne paie plus, ou un PC volé, s'arrête au plus tard à la fin de l'année de licence. Réservez « à vie » à des cas choisis.", Cyan);

                        col.Item().PageBreak();
                        // ------------------------------------------------------------ 2
                        H1(col, "2. Votre dossier d'éditeur (à garder chez vous)");
                        Table(col, new[] { "Élément", "Rôle", "Où le garder" },
                            new[] { "DanCI_cle_privee_licences.pem", "Votre CLÉ PRIVÉE : elle signe les clés. Sans elle, impossible de créer une licence.", "Dossier privé + 2 copies (clé USB au coffre, gestionnaire de mots de passe)" },
                            new[] { "DanCI-Licences.exe", "Votre outil : il lit la demande du client, crée la clé, tient le registre.", "Même dossier que la clé privée" },
                            new[] { "Registre_licences_DanCI.csv", "Créé et complété AUTOMATIQUEMENT par l'outil à chaque clé (date, n°, nom, e-mail, PC, fin).", "Même dossier ; à ouvrir avec Excel" },
                            new[] { "Cles_emises\\", "Une copie texte de chaque clé envoyée (pour la renvoyer si le client l'a perdue).", "Même dossier" },
                            new[] { "Registre_licences_DanCI.xlsx", "Votre registre de suivi (statut Valide / À renouveler / Expirée calculé tout seul).", "Même dossier" });
                        Note(col, "Règle d'or",
                            "La clé privée ne quitte JAMAIS votre dossier : jamais par e-mail, WhatsApp, clé USB prêtée, nuage public, GitHub. " +
                            "Volée, elle permettrait à n'importe qui de fabriquer des licences DanCI. Perdue, vous ne pourriez plus en créer.", Warn);
                        H2(col, "Fiche 1 — Conservation de la clé privée");
                        Form(col, "Emplacement de la copie n° 1 :", "Emplacement de la copie n° 2 :", "Date de mise à l'abri :", "Vérification annuelle (date / visa) :");

                        col.Item().PageBreak();
                        // ------------------------------------------------------------ 3
                        H1(col, "3. Procédure A — Nouvelle vente (1 PC)");
                        H2(col, "Chez le client (vous pouvez le guider par téléphone)");
                        Steps(col,
                            "Il installe DanCI (ETAPE1 de sa version de Revit), puis ouvre Revit et clique sur Métré & BOQ.",
                            "La fenêtre « Activer DanCI » s'ouvre. Il saisit son NOM (ou celui de son entreprise) et son E-MAIL. Le code de son PC s'affiche tout seul.",
                            "Il choisit UN moyen d'envoi : « Envoyer avec Gmail » (Gmail s'ouvre dans le navigateur, demande déjà écrite, vers " + DanCI.BOQ.Core.Licensing.LicenseManager.PublisherEmail + "), " +
                            "« Envoyer par WhatsApp » (WhatsApp s'ouvre sur votre numéro " + DanCI.BOQ.Core.Licensing.LicenseManager.PublisherWhatsAppDisplay + ", message déjà écrit), " +
                            "« Autre messagerie » (Outlook…) ou « Copier la demande ». Il n'a plus qu'à appuyer sur Envoyer.",
                            "Pendant l'essai, il peut cliquer « Continuer l'essai » et travailler en attendant votre clé.");
                        P(col, "Vous recevez la demande dans Gmail (objet « Demande d'activation DanCI — nom du client ») ou dans WhatsApp. Astuce Gmail : créez un filtre sur cet objet (libellé « Licences DanCI », marquer comme important) et activez les notifications sur votre téléphone. Le texte reçu ressemble à ceci :");
                        Code(col, "DEMANDE D'ACTIVATION — DanCI Métré & BOQ\nNom : Bureau Kongo Construction\nE-mail : contact@kongo-construction.cd\nCode du PC : 7F3A-91C2-0B5E-44D8\nVersion : " + ProductInfo.ApplicationVersion + "\nDate : 02/12/2026");
                        H2(col, "Chez vous : encaisser, puis créer la clé (1 minute)");
                        Steps(col,
                            "Vérifiez le paiement (facture, reçu) AVANT de créer la clé.",
                            "Double-cliquez DanCI-Licences.exe (dans votre dossier d'éditeur, à côté de la clé privée).",
                            "Choisissez « 1 — Nouvelle licence ».",
                            "Collez la demande COMPLÈTE du client, puis appuyez deux fois sur Entrée : l'outil lit tout seul le nom, l'e-mail et le code du PC. Vérifiez-les à l'écran.",
                            "Durée : tapez 1 (annuelle : fin dans un an), 2 (à vie) ou 3 (date précise, ex. 2027-06-30).",
                            "L'outil affiche la CLÉ, la copie dans le presse-papiers, l'enregistre dans Cles_emises\\ et ajoute une ligne au registre.",
                            "Envoyez la clé au client par e-mail ou WhatsApp (collez-la telle quelle, sans rien changer).");
                        P(col, "Exemple de clé (forme seulement — chaque clé est différente) :");
                        Code(col, "DANCI-CLE:\neyJwcm9kdWl0IjoiRGFuQ0kg4oCUIE3DqXRyw6kgJiBCT1EiLCJudW1lcm8iOiJE\nQU5DSS0yMDI2MTIwMi1BMUIyQzMiLCJ0aXR1bGFpcmUiOiJCdXJlYXUgS29uZ28g\n… (plusieurs lignes) …");
                        H2(col, "Chez le client : activer");
                        Steps(col,
                            "Il rouvre « Activer DanCI » (au lancement, ou Paramètres du projet > Licence > « Activer / renouveler la licence… »).",
                            "Il ressaisit EXACTEMENT le même nom et le même e-mail que dans sa demande.",
                            "Il colle la clé entière dans la case 3 et clique « Activer DanCI ».",
                            "Message « DanCI activé » : la licence est installée, DanCI s'ouvre, la mention « version d'évaluation » disparaît des exports et son nom apparaît en pied de page.");
                        H2(col, "Fiche 2 — Vente et activation (une fiche par client)");
                        Form(col, "Client (nom exact, tel que dans la clé) :", "E-mail exact :", "Code(s) PC :", "Durée : annuelle / à vie / jusqu'au …", "Montant et n° de facture :",
                            "Clé envoyée le (par e-mail / WhatsApp) :", "Activation confirmée par le client le :");

                        col.Item().PageBreak();
                        // ------------------------------------------------------------ 4
                        H1(col, "4. Procédure B — Licence entreprise (plusieurs PC)");
                        Steps(col,
                            "Chaque PC de l'entreprise affiche son propre code dans « Activer DanCI » : demandez au client la liste des codes (une demande par PC, ou une liste).",
                            "Utilisez le même NOM et le même E-MAIL pour tous les PC (ex. « Bureau Kongo Construction » / contact@…) : tous les utilisateurs les saisiront.",
                            "Dans DanCI-Licences, choisissez « 1 — Nouvelle licence », collez une demande, puis ajoutez les autres codes quand l'outil demande « Autres codes PC ».",
                            "UNE SEULE clé est créée : elle marche sur tous les PC listés, et sur aucun autre. Envoyez-la au client, qui l'active sur chaque PC.");
                        Note(col, "Ajouter un PC plus tard", "Créez une nouvelle clé avec TOUS les codes (anciens + nouveau), même nom, même e-mail, même date de fin. Le client la colle sur le nouveau PC (les autres gardent l'ancienne clé, toujours valable).", Cyan);

                        // ------------------------------------------------------------ 5
                        H1(col, "5. Procédure C — Renouvellement annuel");
                        Steps(col,
                            "30 jours avant la fin, DanCI affiche chez le client « Votre licence se termine dans N jour(s) ». Votre registre Excel passe la ligne en « À renouveler » : relancez le client.",
                            "Après paiement : DanCI-Licences > « 2 — Renouvellement ». Collez l'ancienne clé du client (ou sa nouvelle demande) : nom, e-mail et codes PC sont repris.",
                            "Choisissez la nouvelle durée (1 = un an de plus à partir de la fin actuelle si elle n'est pas dépassée). Envoyez la nouvelle clé.",
                            "Le client la colle via Paramètres du projet > Licence > « Activer / renouveler la licence… » (même nom, même e-mail).");
                        P(col, "Si le client tarde : après la date de fin, il a 7 jours de grâce (tout fonctionne, avec un message d'alerte). Ensuite DanCI ne s'ouvre plus jusqu'à l'activation de la nouvelle clé ; ses fichiers ne sont jamais perdus.");

                        col.Item().PageBreak();
                        // ------------------------------------------------------------ 6
                        H1(col, "6. Procédure D — Changement de PC (transfert)");
                        Steps(col,
                            "Le client installe DanCI sur le nouveau PC et vous envoie la nouvelle demande (nouveau code PC).",
                            "DanCI-Licences > « 3 — Transfert vers un autre PC » : collez la nouvelle demande ; indiquez l'ancien code PC et le n° de l'ancienne licence (pour le registre).",
                            "Gardez la MÊME date de fin que l'ancienne licence (l'outil la propose) : un transfert ne prolonge pas.",
                            "Envoyez la clé. Le registre note « transfert de … » : vous savez qu'une ancienne clé existe encore sur l'ancien PC jusqu'à sa date de fin.");
                        Note(col, "Limite à connaître", "Sans Internet, l'ancienne clé ne peut pas être désactivée sur l'ancien PC : elle continue jusqu'à sa date de fin. C'est pour cela qu'une licence annuelle protège mieux qu'une licence à vie. Fixez votre politique (ex. 1 transfert gratuit par an, ancien PC déclaré hors service).", Warn);

                        // ------------------------------------------------------------ 7
                        H1(col, "7. Procédure E — Le client s'est trompé (nom ou e-mail)");
                        Bullets(col,
                            "Message « Nom ou e-mail incorrect » : il n'a pas ressaisi exactement le nom ou l'e-mail de sa demande. Demandez-lui de recopier ceux de son e-mail de demande (les majuscules et les espaces en trop ne comptent pas, mais les fautes, les accents et les lettres oui).",
                            "S'il a fait une faute DANS sa demande (ex. e-mail mal écrit) et veut la corriger : refaites la clé avec le bon nom ou e-mail (procédure « 1 — Nouvelle licence », même date de fin), notez « correction » dans le registre.",
                            "Conseil à donner au client : copier-coller son nom et son e-mail depuis sa demande, plutôt que les retaper.");

                        // ------------------------------------------------------------ 8
                        H1(col, "8. Procédure F — Essai prolongé ou démonstration");
                        P(col, "Pour un prospect qui a besoin de plus de 15 jours : créez une vraie clé (procédure A) avec la durée 3 et une date proche (ex. 30 jours). Elle s'arrête seule à cette date, puis 7 jours de grâce. Notez « démonstration » dans le registre.");

                        col.Item().PageBreak();
                        // ------------------------------------------------------------ 9
                        H1(col, "9. Messages affichés chez le client et que faire");
                        Table(col, new[] { "Message dans DanCI", "Cause", "Que faire" },
                            new[] { "Période d'essai — N jour(s) restant(s)", "Essai en cours", "Rien ; « Continuer l'essai » ouvre DanCI. Vendre avant la fin." },
                            new[] { "Période d'essai terminée", "15 jours écoulés, pas de licence", "Procédure A." },
                            new[] { "Nom ou e-mail incorrect", "Saisie différente de la clé", "Procédure E." },
                            new[] { "Licence d'un autre PC", "Clé faite pour un autre code PC", "Vérifier le code du PC ; procédure D (transfert) ou B (ajout d'un PC)." },
                            new[] { "Licence invalide / Clé illisible", "Clé incomplète ou modifiée en la copiant", "Renvoyer la clé (copie dans Cles_emises\\) ; la coller entière, de « DANCI-CLE: » à la dernière ligne." },
                            new[] { "Votre licence se termine dans N jour(s)", "Moins de 30 jours avant la fin", "Procédure C." },
                            new[] { "Licence terminée — délai de grâce", "Fin dépassée de 1 à 7 jours", "Procédure C, rapidement." },
                            new[] { "Licence expirée", "Fin dépassée de plus de 7 jours", "Procédure C ; DanCI rouvre dès l'activation." },
                            new[] { "Date du poste incorrecte", "Horloge du PC reculée", "Remettre la date et l'heure de Windows à l'heure exacte (réglage automatique), relancer Revit." });

                        // ------------------------------------------------------------ 10
                        H1(col, "10. Le registre et le suivi");
                        Bullets(col,
                            "Chaque clé créée ajoute une ligne à Registre_licences_DanCI.csv : date, n° de licence, nom, e-mail, type, nombre de PC, codes PC, fin, opération (nouvelle, renouvellement, transfert, correction), remarque.",
                            "Une fois par mois : ouvrez le CSV avec Excel, copiez les nouvelles lignes dans Registre_licences_DanCI.xlsx (feuille « Licences émises ») : le statut Valide / À renouveler / Expirée se calcule seul.",
                            "Relancez chaque ligne « À renouveler » (30 jours avant la fin).",
                            "Sauvegardez le dossier d'éditeur après chaque vente (copie sur la clé USB de secours).");

                        // ------------------------------------------------------------ 11
                        H1(col, "11. Ce que la protection fait, et ne fait pas");
                        Bullets(col,
                            "Elle EMPÊCHE : de fabriquer une clé sans votre clé privée ; de modifier une clé (nom, PC, date) ; d'utiliser une clé sur un autre PC ; de continuer après l'essai ou la fin ; de reculer l'horloge pour tricher.",
                            "Essai et désinstallation : la date de début d'essai est cachée, signée, à plusieurs endroits du PC (fichiers de l'utilisateur et du poste, registre) que la désinstallation ne touche pas. " +
                            "Désinstaller puis réinstaller, supprimer un de ces fichiers ou changer de compte Windows ne redonne PAS d'essai : la date la plus ancienne l'emporte. Une date modifiée à la main est détectée et termine l'essai. " +
                            "Seuls un formatage complet du PC ou un informaticien qui retrouverait et effacerait toutes les marques pourraient repartir de zéro.",
                            "Elle NE PEUT PAS, sans Internet : désactiver à distance une clé déjà donnée (d'où la licence annuelle) ; savoir combien de fois une clé a été utilisée.",
                            "Comme tout logiciel installé chez le client, un informaticien très motivé pourrait modifier le programme lui-même. Pour des bureaux d'études et entreprises de BTP, cette protection est largement suffisante ; une activation en ligne pourra être ajoutée plus tard.");
                        Note(col, "Déploiement par le service informatique d'un client",
                            "Pour éviter l'activation PC par PC : faites une licence entreprise (procédure B), puis le service informatique copie sur chaque PC, dans C:\\ProgramData\\DanCI\\BOQ, " +
                            "le fichier licence.danci-licence (créé par l'outil) et un fichier activation.json contenant { \"nom\": \"…\", \"email\": \"…\" } identiques à la licence.", Cyan);
                    });
                    Footer(page);
                });

                // Registre : deux pages de lignes vides, en paysage.
                for (int sheet = 1; sheet <= 2; sheet++)
                {
                    int s = sheet;
                    doc.Page(page =>
                    {
                        page.Size(PageSizes.A4.Landscape());
                        page.Margin(12, Unit.Millimetre);
                        page.DefaultTextStyle(t => t.FontSize(8).FontColor(Ink));
                        page.Header().Column(h =>
                        {
                            h.Item().Row(r =>
                            {
                                r.RelativeItem().Text("Fiche 4 — Registre des licences émises").FontSize(16).Light().FontColor(Blue);
                                r.AutoItem().AlignBottom().Text("page " + s + " / 2  ·  à tenir aussi dans le classeur « Registre_licences_DanCI.xlsx »").FontSize(8).FontColor(Muted);
                            });
                            h.Item().PaddingTop(3).Height(3).Svg(BoqPdfWriter.Rule(780)).FitArea();
                        });
                        page.Content().PaddingTop(8).Table(t =>
                        {
                            t.ColumnsDefinition(c =>
                            {
                                c.ConstantColumn(78); c.ConstantColumn(50); c.RelativeColumn(2.2f); c.ConstantColumn(56); c.RelativeColumn(1.6f);
                                c.ConstantColumn(56); c.ConstantColumn(70); c.ConstantColumn(54); c.ConstantColumn(54); c.ConstantColumn(54);
                            });
                            t.Header(h =>
                            {
                                foreach (string x in new[] { "N° de licence", "Émise le", "Titulaire (entreprise)", "Type", "Postes / codes des postes", "Fin", "Prix / facture", "Envoyée le", "Activée le", "Visa" })
                                    h.Cell().Background(Blue).PaddingVertical(4).PaddingHorizontal(3).Text(x).FontColor(Colors.White).SemiBold().FontSize(7.5f);
                            });
                            for (int i = 0; i < 16; i++)
                                for (int c = 0; c < 10; c++)
                                    t.Cell().Height(27).Border(0.5f).BorderColor(Line).Background(i % 2 == 1 ? "#F8FAFD" : "#FFFFFF");
                        });
                        page.Footer().AlignRight().Text("DanCI — registre de l'éditeur · Daniel AMISI RIDVAN").FontSize(7).FontColor(Muted);
                    });
                }
            }).GeneratePdf();
        }

        private static void Setup(PageDescriptor page)
        {
            page.Size(PageSizes.A4);
            page.MarginHorizontal(46);
            page.MarginVertical(32);
            page.DefaultTextStyle(t => t.FontSize(9.5f).LineHeight(1.38f).FontColor(Ink));
            page.Header().PaddingBottom(8).Column(h =>
            {
                h.Item().Row(r =>
                {
                    r.RelativeItem().Text(t =>
                    {
                        t.Span("DanCI").SemiBold().FontColor(Blue).FontSize(8.5f);
                        t.Span("   Guide de l'éditeur · Licences").FontColor(Muted).FontSize(8);
                    });
                    r.AutoItem().Text("Document personnel — ne pas diffuser").FontSize(8).FontColor(Warn);
                });
                h.Item().PaddingTop(3).Height(3).Svg(BoqPdfWriter.Rule(520)).FitArea();
            });
        }

        private static void Footer(PageDescriptor page) =>
            page.Footer().AlignRight().Text(t =>
            {
                t.DefaultTextStyle(x => x.FontSize(8).FontColor(Muted));
                t.CurrentPageNumber();
                t.Span(" / ");
                t.TotalPages();
            });

        // Titre jamais seul en bas de page : il passe a la page suivante s'il ne reste pas la place de sa suite.
        private static void H1(ColumnDescriptor col, string text) =>
            col.Item().EnsureSpace(170).PaddingTop(6).Column(c =>
            {
                c.Item().Text(text).FontSize(16).Light().FontColor(Blue);
                c.Item().PaddingTop(2).Height(3).Svg(BoqPdfWriter.Rule(260)).FitArea();
            });

        private static void H2(ColumnDescriptor col, string text) => col.Item().EnsureSpace(250).PaddingTop(6).Text(text).FontSize(11.5f).SemiBold().FontColor(Cyan);

        private static void P(ColumnDescriptor col, string text) => col.Item().Text(text);

        private static void Code(ColumnDescriptor col, string text) =>
            col.Item().Background(Soft).CornerRadius(4).PaddingVertical(4).PaddingHorizontal(8).Text(text).SemiBold().FontSize(8.5f).FontColor(Blue);

        private static void Steps(ColumnDescriptor col, params string[] steps)
        {
            for (int i = 0; i < steps.Length; i++)
            {
                int n = i + 1;
                col.Item().Row(r =>
                {
                    r.ConstantItem(20).Height(20).Background(Blue).CornerRadius(10).AlignCenter().AlignMiddle().Text(n.ToString()).FontColor(Colors.White).SemiBold().FontSize(9);
                    r.ConstantItem(8);
                    r.RelativeItem().AlignMiddle().Text(steps[i]);
                });
            }
        }

        private static void Bullets(ColumnDescriptor col, params string[] items)
        {
            foreach (string i in items)
                col.Item().Row(r =>
                {
                    r.ConstantItem(12).Text("•").FontColor(Cyan).SemiBold();
                    r.RelativeItem().Text(i);
                });
        }

        private static void Note(ColumnDescriptor col, string title, string text, string color) =>
            col.Item().ShowEntire().Background(Soft).BorderLeft(3).BorderColor(color).Padding(9).Column(c =>
            {
                c.Item().Text(title).SemiBold().FontColor(color);
                c.Item().Text(text).FontSize(9);
            });

        private static void Table(ColumnDescriptor col, string[] head, params string[][] rows)
        {
            col.Item().ShowEntire().Table(t =>
            {
                t.ColumnsDefinition(c => { for (int i = 0; i < head.Length; i++) c.RelativeColumn(i == head.Length - 1 ? 2.2f : 1f); });
                t.Header(h =>
                {
                    foreach (string x in head) h.Cell().Background(Blue).PaddingVertical(4).PaddingHorizontal(5).Text(x).FontColor(Colors.White).SemiBold().FontSize(8.5f);
                });
                int k = 0;
                foreach (string[] row in rows)
                {
                    string bg = k++ % 2 == 1 ? "#F6F9FD" : "#FFFFFF";
                    foreach (string cell in row)
                        t.Cell().Background(bg).BorderBottom(0.4f).BorderColor("#E3EAF3").PaddingVertical(4).PaddingHorizontal(5).Text(cell).FontSize(8.8f);
                }
            });
        }

        /// <summary>Circuit de l'activation : client, demande, editeur, cle, client.</summary>
        private static void Flow(ColumnDescriptor col)
        {
            string[][] boxes =
            {
                new[] { "1  CLIENT", "nom + e-mail ; le code du PC s'affiche" },
                new[] { "2  DEMANDE", "e-mail ou WhatsApp vers vous" },
                new[] { "3  VOUS", "DanCI-Licences crée la clé (1 min)" },
                new[] { "4  CLÉ", "renvoyée au client" },
                new[] { "5  ACTIVÉ", "même nom + e-mail, DanCI s'ouvre" }
            };
            col.Item().PaddingVertical(4).Row(r =>
            {
                for (int i = 0; i < boxes.Length; i++)
                {
                    string[] b = boxes[i];
                    r.RelativeItem().Background(i == 2 ? Blue : Soft).CornerRadius(6).Padding(6).Column(c =>
                    {
                        c.Item().Text(b[0]).SemiBold().FontSize(8.5f).FontColor(i == 2 ? Colors.White : Blue);
                        c.Item().Text(b[1]).FontSize(7.8f).FontColor(i == 2 ? "#D6E4F7" : Muted);
                    });
                    if (i < boxes.Length - 1) r.ConstantItem(14).AlignMiddle().AlignCenter().Text("›").FontSize(14).FontColor(Cyan);
                }
            });
        }

        /// <summary>Formulaire a remplir a la main : une ligne d'ecriture par champ (champ vide = ligne supplementaire).</summary>
        private static void Form(ColumnDescriptor col, params string[] fields)
        {
            col.Item().ShowEntire().Border(0.8f).BorderColor(Line).CornerRadius(6).Padding(10).Column(c =>
            {
                foreach (string f in fields)
                {
                    c.Item().Height(26).BorderBottom(0.6f).BorderColor(Line).AlignBottom().PaddingBottom(3).Text(f).FontSize(9).FontColor(Muted);
                }
            });
        }
    }
}

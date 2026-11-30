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
                        col.Item().Width(340).Text("Comment elles fonctionnent, comment les créer, les envoyer, les renouveler — et les fiches pour enregistrer chaque licence émise et chaque activation.")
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
                        H1(col, "1. Le principe : une paire de clés");
                        P(col, "Une licence DanCI est un petit fichier texte « .danci-licence ». Il contient le nom du titulaire, le type de licence, la date de fin, " +
                               "éventuellement les codes des postes autorisés, et une SIGNATURE. Cette signature est calculée avec votre clé privée.");
                        Table(col, new[] { "Clé", "Où elle se trouve", "À quoi elle sert" },
                            new[] { "Clé PRIVÉE", "Uniquement chez vous (fichier DanCI_cle_privee_licences.pem)", "SIGNER les licences. Seul celui qui la possède peut en créer." },
                            new[] { "Clé publique", "Dans l'extension DanCI installée chez chaque client", "VÉRIFIER qu'une licence a bien été signée par vous. Elle ne permet pas d'en créer." });
                        P(col, "Si quelqu'un modifie un seul caractère d'une licence (date de fin, nom, nombre de postes), la signature ne correspond plus : DanCI refuse le fichier. " +
                               "Personne ne peut fabriquer ni prolonger une licence sans votre clé privée.");
                        Note(col, "Votre clé privée est le point critique",
                            "Copiée, elle permet à n'importe qui de fabriquer des licences DanCI. Perdue, elle ne permet plus d'en créer : il faudrait une nouvelle clé et une nouvelle version de DanCI. " +
                            "Gardez-en deux copies sûres (clé USB au coffre, gestionnaire de mots de passe). Jamais sur un dossier partagé, dans un courriel, sur GitHub ou dans un nuage public.", Warn);

                        H2(col, "Fiche 1 — Conservation de la clé privée");
                        Form(col,
                            "Emplacement de la copie n° 1 :", "Emplacement de la copie n° 2 :", "Date de mise à l'abri :",
                            "Personne(s) informée(s) en cas d'indisponibilité :", "Vérification annuelle (date / visa) :");

                        H1(col, "2. Votre dossier d'éditeur");
                        Table(col, new[] { "Fichier", "Rôle" },
                            new[] { "DanCI-Licences.exe", "L'outil qui crée et vérifie les licences (Windows, aucune installation)." },
                            new[] { "DanCI_cle_privee_licences.pem", "Votre clé privée : elle doit être dans le MÊME dossier que l'outil au moment de créer une licence." },
                            new[] { "Licence_DanCI_editeur.danci-licence", "Votre propre licence (entreprise, sans limite) : à installer sur vos ordinateurs." },
                            new[] { "LISEZ-MOI_EDITEUR.txt", "Le rappel court de la procédure." });

                        col.Item().PageBreak();
                        H1(col, "3. Les trois types de licence");
                        Table(col, new[] { "Type", "Pour qui", "Ce que DanCI contrôle" },
                            new[] { "entreprise", "Tous les postes d'une société", "Le titulaire et la date de fin. Le nombre de postes est inscrit pour mémoire (contrat) mais n'est PAS compté." },
                            new[] { "poste", "Des ordinateurs précis", "La licence liste les codes des postes autorisés : sur un autre ordinateur, elle est refusée." },
                            new[] { "evaluation", "Un essai prolongé nominatif", "Une date de fin, obligatoire." });
                        P(col, "Le code d'un poste s'affiche chez le client dans DanCI > Paramètres du projet > Licence (par exemple 7F3A-91C2-0B5E-44D8), avec un bouton « Copier ». " +
                               "Il est calculé à partir de l'identifiant interne de Windows et du nom de l'ordinateur : il change si Windows est réinstallé ou si l'ordinateur est renommé.");
                        H1(col, "4. Créer et envoyer une licence, pas à pas");
                        Steps(col,
                            "Le client vous demande une licence : remplissez la fiche 2 (page suivante : nom exact de l'entreprise, type, nombre de postes ou codes des postes, date de fin).",
                            "Placez DanCI-Licences.exe et votre clé privée dans le même dossier, puis double-cliquez sur DanCI-Licences.exe.",
                            "Répondez aux questions : titulaire, contact (facultatif), type (entreprise, poste ou evaluation), nombre de postes ou codes des postes, date de fin AAAA-MM-JJ (vide = sans limite).",
                            "L'outil crée le fichier, par exemple « Licence_DanCI_Entreprise_X.danci-licence », et affiche son numéro (DANCI-AAAAMMJJ-XXXXXX).",
                            "Notez la licence dans le registre (fiche 4, ou le classeur Excel du registre) : numéro, titulaire, type, fin, facture.",
                            "Envoyez le fichier au client par courriel, avec la consigne du point 5. Retirez la clé privée de l'ordinateur si ce n'est pas son lieu de conservation.");
                        P(col, "En ligne de commande (pour un service informatique ou un script) :");
                        Code(col, "DanCI-Licences.exe creer --titulaire \"Entreprise X\" --type entreprise --postes 5 --fin 2027-12-31");
                        Code(col, "DanCI-Licences.exe creer --titulaire \"Entreprise Y\" --type poste --code-poste 7F3A-91C2-0B5E-44D8 --fin 2027-12-31");
                        Code(col, "DanCI-Licences.exe verifier \"Licence_DanCI_Entreprise_X.danci-licence\"");

                        col.Item().PageBreak();
                        H2(col, "Fiche 2 — Demande de licence (une fiche par client)");
                        Form(col,
                            "Entreprise (nom exact, tel qu'il apparaîtra) :", "Contact (nom, courriel, téléphone) :", "Type (entourer) :   entreprise   /   poste   /   evaluation",
                            "Nombre de postes prévus au contrat :", "Codes des postes (licence « poste ») :", "", "Date de fin (AAAA-MM-JJ, ou « sans limite ») :",
                            "Prix / n° de devis / n° de facture :", "Numéro de licence émis (DANCI-…) :", "Créée le :                         Envoyée le :                         par :");
                        H1(col, "5. Ce que vit le client");
                        Steps(col,
                            "Il installe DanCI : au premier lancement commence un ESSAI DE 30 JOURS, toutes fonctions comprises.",
                            "Pendant l'essai, un badge « Période d'essai — N jour(s) restant(s) » s'affiche en haut de la fenêtre, et les PDF et Excel portent la mention « Version d'évaluation de DanCI » " +
                            "(page de garde, pied de page du devis, pied d'impression des feuilles Excel).",
                            "Il reçoit votre fichier et va dans Paramètres du projet > Licence > « Installer une licence… », puis choisit le fichier.",
                            "DanCI vérifie la signature, la date de fin et, pour une licence « poste », le code du poste. Si tout est bon : « Licence valide — Entreprise X, jusqu'au … ». " +
                            "Le badge disparaît et les nouveaux exports ne portent plus la mention.",
                            "À la date de fin : « Licence expirée ». La mention revient sur les exports jusqu'à l'installation d'une nouvelle licence.");
                        Note(col, "Rien n'est jamais bloqué",
                            "Sans licence valide, DanCI fonctionne entièrement : seuls les exports portent la mention d'évaluation. Un client n'est jamais coincé la veille d'une remise d'offre ; " +
                            "mais un devis « version d'évaluation » n'est pas présentable à un maître d'ouvrage — c'est ce qui incite à acheter.", Cyan);

                        col.Item().PageBreak();
                        H2(col, "Fiche 3 — Activation chez le client (à remplir avec lui, ou d'après sa confirmation)");
                        Form(col, "Client / n° de licence :", "Installée le :                         par (nom chez le client) :",
                            "Message affiché dans DanCI (recopier) :", "Postes concernés (nom de l'ordinateur — code du poste) :", "", "",
                            "Problème rencontré et solution :", "Activation vérifiée par (vous) :                         Date :");

                        H1(col, "6. Renouveler, remplacer, corriger");
                        Bullets(col,
                            "Renouvellement : créez une NOUVELLE licence avec la nouvelle date ; le client l'installe (elle remplace l'ancienne). Notez-la dans le registre.",
                            "Ordinateur remplacé (licence « poste ») : demandez le code du nouveau poste et émettez une nouvelle licence avec ce code.",
                            "Faute dans le nom ou la date : on ne corrige pas un fichier signé — on en crée un nouveau.",
                            "Client qui ne paie plus : ne renouvelez pas. À la date de fin, ses exports reprennent la mention d'évaluation.");
                        H1(col, "7. Déploiement par le service informatique d'un client");
                        Bullets(col,
                            "Une licence installée depuis la fenêtre est rangée dans le profil Windows de l'utilisateur (%AppData%\\DanCI\\BOQ\\).",
                            "Pour tous les utilisateurs d'un poste, l'installateur la dépose dans C:\\ProgramData\\DanCI\\BOQ\\ (option -Licence). DanCI regarde d'abord celle de l'utilisateur, puis celle du poste.",
                            "Avec une licence « entreprise », le même fichier est déployé sur tous les postes en une seule commande (fichier DEPLOIEMENT_ENTREPRISE.txt du paquet).");

                        col.Item().PageBreak();
                        H1(col, "8. Ce qui n'est pas protégé (à connaître)");
                        Bullets(col,
                            "L'essai de 30 jours est mémorisé dans un petit fichier du profil Windows : un utilisateur averti qui le supprime relance l'essai — mais ses exports gardent la mention d'évaluation.",
                            "La licence « entreprise » ne compte pas les postes : une entreprise pourrait l'installer sur plus de postes que prévu. Seule une activation en ligne (serveur qui compte les installations) l'empêcherait ; elle n'existe pas aujourd'hui, et DanCI ne communique pas avec Internet.",
                            "La mention d'évaluation n'empêche pas l'usage interne de l'outil : c'est un choix volontaire pour ne jamais bloquer un client.",
                            "Tout repose sur la confidentialité de votre clé privée (point 1).");

                        H1(col, "9. Questions fréquentes des clients");
                        Table(col, new[] { "Le client dit…", "Réponse" },
                            new[] { "« Licence invalide »", "Le fichier a été modifié (ouvert et réenregistré dans un traitement de texte ?) : renvoyez le fichier d'origine en pièce jointe." },
                            new[] { "« Licence d'un autre poste »", "Licence « poste » : il faut le code de CET ordinateur (Paramètres du projet > Licence > Copier), puis une nouvelle licence." },
                            new[] { "« Licence expirée »", "La date de fin est passée : émettez une licence de renouvellement." },
                            new[] { "« La mention est encore sur mon PDF »", "Le PDF a été créé avant l'installation de la licence : exportez de nouveau." },
                            new[] { "« Je change d'ordinateur »", "Licence entreprise : installer le même fichier. Licence poste : nouveau code, nouvelle licence." });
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

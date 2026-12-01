using DanCI.BOQ.Core;
using QuestPDF.Fluent;
using QuestPDF.Helpers;
using QuestPDF.Infrastructure;

namespace DanCI.BOQ.Export.Pdf
{
    /// <summary>
    /// Fiche de presentation commerciale de DanCI (recto-verso A4) : ce que fait l'outil, pour qui, ce qu'on
    /// livre, fiabilite, deploiement, contact. Uniquement des fonctions reelles : aucun chiffre ni client invente.
    /// </summary>
    public static class BrochurePdf
    {
        private const string Night = "#0B1730";
        private const string Blue = "#13294B";
        private const string Cyan = "#0097B2";
        private const string Violet = "#6E56CF";
        private const string Soft = "#F3F7FC";
        private const string Ink = "#1E2A3B";
        private const string Muted = "#6B7A90";

        /// <param name="dashboardSvg">Planche du tableau de bord d'un projet exemple (facultatif) : illustration du recto.</param>
        public static byte[] Generate(string dashboardSvg = null)
        {
            BoqPdfWriter.EnsureConfigured();
            return Document.Create(doc =>
            {
                // ------------------------------------------------------------ RECTO
                doc.Page(page =>
                {
                    page.Size(PageSizes.A4);
                    page.Margin(0);
                    page.PageColor(Colors.White);
                    page.DefaultTextStyle(t => t.FontSize(9.2f).LineHeight(1.32f).FontColor(Ink));
                    page.Content().Column(col =>
                    {
                        // Bandeau nuit
                        col.Item().Height(238).Layers(l =>
                        {
                            l.Layer().Svg(Band()).FitArea();
                            l.PrimaryLayer().PaddingHorizontal(42).PaddingTop(28).Column(c =>
                            {
                                c.Item().Text("EXTENSION POUR AUTODESK REVIT 2025 · 2026 · 2027").FontSize(8.5f).SemiBold().LetterSpacing(0.25f).FontColor("#6FD3E6");
                                c.Item().PaddingTop(6).Text("DanCI").FontSize(42).Light().FontColor("#F2F6FF");
                                c.Item().Text("Métré & BOQ").FontSize(22).Light().FontColor("#BFEFFF");
                                c.Item().PaddingTop(8).Width(360).Text("Du modèle Revit au devis signé, au planning et au suivi de chantier — " +
                                                                        "sans ressaisie, avec la trace de chaque quantité.")
                                    .FontSize(12.5f).Light().FontColor("#E6EDF8");
                                c.Item().PaddingTop(10).Row(r =>
                                {
                                    Pill(r, "Métré automatique");
                                    Pill(r, "Devis & BPU");
                                    Pill(r, "Planning 4D");
                                    Pill(r, "Suivi & situations");
                                    Pill(r, "IFC");
                                });
                            });
                        });

                        col.Item().PaddingHorizontal(42).PaddingTop(12).Column(c =>
                        {
                            c.Spacing(6);
                            c.Item().Row(r =>
                            {
                                r.RelativeItem().Column(x =>
                                {
                                    x.Item().Text("Le problème").FontSize(14).Light().FontColor(Blue);
                                    x.Item().PaddingTop(3).Text("Le métré se refait souvent à la main à partir de la maquette : des jours de ressaisie, des oublis, " +
                                                                "des doublons, et un devis qu'il faut tout recommencer à chaque modification du projet.").FontSize(9.2f);
                                });
                                r.ConstantItem(16);
                                r.RelativeItem().Column(x =>
                                {
                                    x.Item().Text("La réponse DanCI").FontSize(14).Light().FontColor(Blue);
                                    x.Item().PaddingTop(3).Text("DanCI lit la maquette Revit (ou un fichier IFC), mesure chaque élément, classe les quantités dans votre " +
                                                                "bordereau et produit le dossier complet : quantités, prix, devis, planning, contrôles. " +
                                                                "Une modification de la maquette ? Une nouvelle analyse, et tout est à jour.").FontSize(9.2f);
                                });
                            });

                            if (!string.IsNullOrEmpty(dashboardSvg))
                            {
                                c.Item().PaddingTop(4).Background(Night).CornerRadius(8).Padding(4).Height(172).AlignCenter().AlignMiddle()
                                    .Svg(DashboardBoard.WithoutBackground(dashboardSvg)).FitArea();
                                c.Item().AlignCenter().Text("Tableau de bord du devis, généré par DanCI sur un projet exemple").FontSize(7.5f).Italic().FontColor(Muted);
                            }

                            c.Item().PaddingTop(4).Text("Ce que DanCI fait pour vous").FontSize(14).Light().FontColor(Blue);
                            c.Item().Row(r =>
                            {
                                Tile(r, Cyan, "Métré et BOQ", "Béton, coffrage, armatures, maçonnerie, finitions, menuiseries, réseaux, terrassements : mesurés sur la géométrie, niveau par niveau et lot par lot.");
                                r.ConstantItem(8);
                                Tile(r, Violet, "Prix et devis", "BPU, sous-détail des prix (déboursé sec, coefficient K), majorations, TVA, deux devises, devis PDF prêt à signer et Excel à formules vivantes.");
                                r.ConstantItem(8);
                                Tile(r, "#FF7A59", "Planning et 4D", "Planning des travaux du bas vers le haut, chemin critique, Gantt, export MS Project / Primavera, simulation 4D animée dans Revit avec vidéo.");
                            });
                            c.Item().Row(r =>
                            {
                                Tile(r, "#2EBD6B", "Suivi et situations", "Avancement du chantier tâche par tâche, valeur acquise, retards en couleur sur la maquette, situations de travaux mensuelles (retenue, avance, révision).");
                                r.ConstantItem(8);
                                Tile(r, "#FFC21A", "Qualité et contrôle", "Audit de la maquette, note sur 100 selon une charte de modélisation, hypothèses à valider, circuit de validation métreur / économiste / responsable.");
                                r.ConstantItem(8);
                                Tile(r, Blue, "Travail en équipe", "Bibliothèque de prix partagée de l'entreprise, coefficients par région, révisions du devis comparées, IFC d'ArchiCAD, Tekla ou Allplan.");
                            });
                        });
                    });
                    page.Footer().PaddingHorizontal(42).PaddingBottom(16).Row(r =>
                    {
                        r.RelativeItem().Text("DanCI — Métré & BOQ · version " + ProductInfo.ApplicationVersion).FontSize(7.5f).FontColor(Muted);
                        r.AutoItem().Text("Voir au verso : pour qui, ce que vous livrez, déploiement, contact →").FontSize(7.5f).FontColor(Cyan);
                    });
                });

                // ------------------------------------------------------------ VERSO
                doc.Page(page =>
                {
                    page.Size(PageSizes.A4);
                    page.MarginHorizontal(42);
                    page.MarginVertical(30);
                    page.DefaultTextStyle(t => t.FontSize(9.2f).LineHeight(1.32f).FontColor(Ink));
                    page.Content().Column(c =>
                    {
                        c.Spacing(8);
                        c.Item().Text("Pour qui ?").FontSize(16).Light().FontColor(Blue);
                        c.Item().Height(3).Svg(BoqPdfWriter.Rule(220)).FitArea();
                        c.Item().Row(r =>
                        {
                            Who(r, "Bureaux d'études", "Métrés et estimations au fil de la conception, APD, DAO.");
                            r.ConstantItem(6);
                            Who(r, "Entreprises du BTP", "Réponses aux appels d'offres, planning, suivi, situations mensuelles.");
                            r.ConstantItem(6);
                            Who(r, "Économistes", "BPU, sous-détails, comparaison des révisions du devis.");
                            r.ConstantItem(6);
                            Who(r, "Maîtres d'ouvrage", "Contrôle des quantités et de l'avancement réel du chantier.");
                        });

                        c.Item().PaddingTop(4).Text("Comment ça marche, en 4 étapes").FontSize(16).Light().FontColor(Blue);
                        c.Item().Height(3).Svg(BoqPdfWriter.Rule(220)).FitArea();
                        c.Item().Row(r =>
                        {
                            Step(r, "1", "Analyser", "Un clic dans Revit : DanCI mesure la maquette (ou lit un fichier IFC) sans la modifier.");
                            Step(r, "2", "Vérifier", "Audit, note de la maquette, éléments à corriger sélectionnés dans Revit.");
                            Step(r, "3", "Chiffrer", "Prix de l'entreprise ou du projet, majorations, devis, planning.");
                            Step(r, "4", "Livrer", "Excel, PDF signé, planning, puis suivi et situations pendant le chantier.", last: true);
                        });

                        c.Item().PaddingTop(4).Row(r =>
                        {
                            r.RelativeItem().Column(x =>
                            {
                                x.Item().Text("Ce que vous livrez").FontSize(13).Light().FontColor(Blue);
                                Bullet(x, "Devis PDF prêt à signer : page de garde, BOQ, BPU, descriptif, récapitulatifs, signatures.");
                                Bullet(x, "Classeur Excel à formules vivantes : BOQ, BPU, sous-détail, tableau de bord interactif.");
                                Bullet(x, "BOQ par niveau et par corps d'état ; BOQ descriptif tiré du modèle.");
                                Bullet(x, "Planning Gantt et fichier pour MS Project / Primavera P6 ; vidéo 4D.");
                                Bullet(x, "Situations de travaux mensuelles avec décompte (PDF et Excel).");
                                Bullet(x, "Hypothèses à valider, contrôles de vraisemblance, rapport de contrôle de la maquette.");
                            });
                            r.ConstantItem(14);
                            r.RelativeItem().Column(x =>
                            {
                                x.Item().Text("Des chiffres que l'on peut défendre").FontSize(13).Light().FontColor(Blue);
                                Bullet(x, "Chaque ligne du devis renvoie aux éléments Revit mesurés : un double-clic les montre dans la maquette.");
                                Bullet(x, "Mesuré ou estimé : chaque quantité dit comment elle a été obtenue ; les estimations sont listées à part.");
                                Bullet(x, "Aucun prix ni quantité inventés : ce qui manque est signalé, jamais comblé en silence.");
                                Bullet(x, "Code de vérification et empreinte du métré sur chaque devis.");
                                Bullet(x, "Visas datés du métreur, de l'économiste et du responsable ; un devis modifié perd sa validation.");
                            });
                        });

                        c.Item().PaddingTop(4).Background(Soft).CornerRadius(8).Padding(12).Row(r =>
                        {
                            r.RelativeItem().Column(x =>
                            {
                                x.Item().Text("Déploiement").FontSize(12).SemiBold().FontColor(Blue);
                                Bullet(x, "Revit 2025, 2026 et 2027 ; installation en un double-clic.");
                                Bullet(x, "Installation pour tous les postes par le service informatique.");
                                Bullet(x, "Vos données restent chez vous : DanCI n'envoie rien sur Internet.");
                                Bullet(x, "Guide utilisateur et charte de modélisation fournis.");
                            });
                            r.ConstantItem(12);
                            r.RelativeItem().Column(x =>
                            {
                                x.Item().Text("Licence").FontSize(12).SemiBold().FontColor(Blue);
                                Bullet(x, "Essai gratuit de 15 jours, toutes fonctions comprises.");
                                Bullet(x, "Licence par PC ou entreprise (plusieurs PC), annuelle ou à vie.");
                                Bullet(x, "Activation sans Internet ; rappel avant la fin et 7 jours de grâce.");
                                Bullet(x, "Tarifs : sur devis, selon le nombre de postes et la durée.");
                            });
                        });

                        // Contact
                        c.Item().PaddingTop(6).Background(Night).CornerRadius(10).Padding(16).Row(r =>
                        {
                            r.RelativeItem().Column(x =>
                            {
                                x.Item().Text("DÉMONSTRATION · ESSAI GRATUIT").FontSize(8.5f).SemiBold().LetterSpacing(0.2f).FontColor("#6FD3E6");
                                x.Item().PaddingTop(4).Text("Daniel AMISI RIDVAN").FontSize(17).Light().FontColor("#F2F6FF");
                                x.Item().Text("Ingénieur civil et structures · concepteur de DanCI").FontSize(9.5f).FontColor("#BFEFFF");
                            });
                            r.RelativeItem().AlignMiddle().Column(x =>
                            {
                                x.Item().Text("ridvadany@gmail.com").FontSize(10).FontColor("#E6EDF8");
                                x.Item().Text("ridvadany@outlook.com").FontSize(10).FontColor("#E6EDF8");
                                x.Item().Hyperlink(UserGuidePdf.LinkedInUrl).Text("linkedin.com/in/daniel-amisi-ridvan-6a7267214").FontSize(9).Underline().FontColor("#6FD3E6");
                            });
                        });
                    });
                    page.Footer().AlignRight().Text("Revit et Autodesk sont des marques d'Autodesk, Inc. DanCI est une extension indépendante.").FontSize(7).FontColor(Muted);
                });
            }).GeneratePdf();
        }

        /// <summary>Fond du bandeau du recto (595 x 238 pt) : degrade nuit, halo cyan, trame de plan, filet lumineux.</summary>
        private static string Band()
        {
            var sb = new System.Text.StringBuilder();
            sb.Append("<svg xmlns='http://www.w3.org/2000/svg' width='595' height='238' viewBox='0 0 595 238'><defs>");
            sb.Append("<linearGradient id='b' x1='0' y1='0' x2='1' y2='1'><stop offset='0' stop-color='#0B1730'/><stop offset='0.6' stop-color='#102446'/><stop offset='1' stop-color='#0B1730'/></linearGradient>");
            sb.Append("<radialGradient id='h' cx='0.18' cy='0.1' r='0.7'><stop offset='0' stop-color='#00E5FF' stop-opacity='0.22'/><stop offset='1' stop-color='#00E5FF' stop-opacity='0'/></radialGradient>");
            sb.Append("<linearGradient id='r' x1='0' x2='1'><stop offset='0' stop-color='#00E5FF' stop-opacity='0'/><stop offset='0.5' stop-color='#00E5FF'/><stop offset='1' stop-color='#9A7BFF' stop-opacity='0'/></linearGradient></defs>");
            sb.Append("<rect width='595' height='238' fill='url(#b)'/><rect width='595' height='238' fill='url(#h)'/>");
            for (int x = 0; x <= 595; x += 28) sb.Append("<line x1='" + x + "' y1='0' x2='" + x + "' y2='238' stroke='#6FD3E6' stroke-opacity='0.06'/>");
            for (int y = 0; y <= 238; y += 28) sb.Append("<line x1='0' y1='" + y + "' x2='595' y2='" + y + "' stroke='#6FD3E6' stroke-opacity='0.06'/>");
            // Silhouette d'immeuble en filets, a droite.
            sb.Append("<g fill='none' stroke='#6FD3E6' stroke-opacity='0.35' stroke-width='0.8'>");
            sb.Append("<rect x='452' y='70' width='90' height='150'/><rect x='410' y='130' width='42' height='90'/>");
            for (int y = 100; y < 220; y += 30) sb.Append("<line x1='452' y1='" + y + "' x2='542' y2='" + y + "'/>");
            sb.Append("<line x1='482' y1='70' x2='482' y2='220'/><line x1='512' y1='70' x2='512' y2='220'/><line x1='410' y1='175' x2='452' y2='175'/></g>");
            sb.Append("<rect x='0' y='236' width='595' height='2' fill='url(#r)'/></svg>");
            return sb.ToString();
        }

        private static void Pill(RowDescriptor r, string text)
        {
            r.AutoItem().PaddingRight(6).Border(0.8f).BorderColor("#6FD3E6").CornerRadius(9).PaddingHorizontal(8).PaddingVertical(2)
             .Text(text).FontSize(8).FontColor("#E6EDF8");
        }

        private static void Tile(RowDescriptor r, string color, string title, string text)
        {
            r.RelativeItem().Background(Soft).CornerRadius(8).BorderTop(3).BorderColor(color).Padding(9).Column(c =>
            {
                c.Item().Text(title).FontSize(10.5f).SemiBold().FontColor(Blue);
                c.Item().PaddingTop(3).Text(text).FontSize(8.4f).FontColor(Ink);
            });
        }

        private static void Who(RowDescriptor r, string title, string text)
        {
            r.RelativeItem().Border(0.6f).BorderColor("#DCE6F2").CornerRadius(8).Padding(8).Column(c =>
            {
                c.Item().Text(title).FontSize(10).SemiBold().FontColor(Cyan);
                c.Item().PaddingTop(2).Text(text).FontSize(8.4f);
            });
        }

        private static void Step(RowDescriptor r, string n, string title, string text, bool last = false)
        {
            r.RelativeItem().Column(c =>
            {
                c.Item().Row(x =>
                {
                    x.ConstantItem(24).Height(24).Background(Blue).CornerRadius(12).AlignCenter().AlignMiddle().Text(n).FontColor(Colors.White).SemiBold();
                    x.ConstantItem(6);
                    x.RelativeItem().AlignMiddle().Text(title).FontSize(11).SemiBold().FontColor(Blue);
                });
                c.Item().PaddingTop(4).PaddingRight(8).Text(text).FontSize(8.4f);
            });
            if (!last) r.ConstantItem(4);
        }

        private static void Bullet(ColumnDescriptor c, string text) =>
            c.Item().PaddingTop(2).Row(r =>
            {
                r.ConstantItem(10).Text("•").FontColor(Cyan).SemiBold();
                r.RelativeItem().Text(text).FontSize(8.6f);
            });
    }
}

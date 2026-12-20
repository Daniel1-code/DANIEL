using System;
using System.Linq;
using System.Reflection;
using Autodesk.Revit.UI;
using DanCI.BOQ.Addin.Resources;
using DanCI.BOQ.Core;
using DanCI.BOQ.Core.Diagnostics;
using DanCI.BOQ.Core.Model;
using DanCI.BOQ.RevitAdapter;

namespace DanCI.BOQ.Addin
{
    /// <summary>
    /// Point d'entree : ajoute le panneau "Métré & BOQ" a l'onglet "DanCI".
    ///
    /// L'onglet DanCI est PARTAGE avec les autres extensions DanCI (Structures metalliques...).
    /// Regles pour ne rien casser :
    ///  - l'onglet n'est cree que s'il n'existe pas ; s'il existe deja, on s'y ajoute ;
    ///  - on ne touche a aucun panneau qui n'est pas le notre ;
    ///  - un echec de creation du ruban est journalise et n'empeche pas Revit de demarrer.
    /// </summary>
    public sealed class BoqApplication : IExternalApplication
    {
        public const string TabName = "DanCI";
        public const string PanelName = "Métré & BOQ";

        public Result OnStartup(UIControlledApplication application)
        {
            HostInfo host = null;
            try
            {
                host = RevitHostReader.Read(application.ControlledApplication);
            }
            catch (Exception ex)
            {
                BoqLog.Error("Lecture de la version de Revit impossible.", ex);
            }

            BoqLog.Info("==== Démarrage de " + ProductInfo.Name + " ====");
            // Boite noire (0.122.1) : si Revit doit se fermer sur une erreur .NET, la cause est d'abord
            // ecrite dans le journal DanCI (rien n'est intercepte ni modifie : on ne fait que noter).
            try
            {
                AppDomain.CurrentDomain.UnhandledException += (s, e) =>
                {
                    try { BoqLog.Error("ERREUR FATALE signalée par .NET (Revit va se fermer) — fin de journal.", e.ExceptionObject as Exception); }
                    catch (Exception) { /* le journal lui-meme ne doit rien relancer */ }
                };
            }
            catch (Exception ex) { BoqLog.Warn("Boîte noire non installée : " + ex.Message); }
            // 0.250.5 : Revit s'est-il ferme brusquement pendant une etape DanCI la derniere fois ?
            CrashGuard.CheckPrevious();
            foreach (string line in RuntimeReport.Build(host))
            {
                BoqLog.Info(line);
            }
            BoqLog.Info("Assembly          : " + Assembly.GetExecutingAssembly().Location);

            string mismatch = RuntimeReport.MismatchWarning(host);
            if (mismatch != null)
            {
                BoqLog.Warn(mismatch);
            }

            // Panneau ancrable : doit etre enregistre au demarrage (un echec ne bloque rien d'autre).
            Analysis.ChartPane.Register(application);
            try
            {
                // Le panneau peut etre rouvert par Revit au demarrage : il doit deja pouvoir agir.
                Analysis.BoqHost.Ensure();
            }
            catch (Exception ex)
            {
                BoqLog.Warn("Panneau Diagramme : liaison différée à la première ouverture de Métré & BOQ (" + ex.Message + ").");
            }

            // 0.235.0 : theme du ruban de Revit (seulement si l'utilisateur l'a active dans Reglages > Interface).
            try
            {
                UI.Themes.ThemeColors.RevitThemeChanged += (s, e) => Analysis.RevitRibbonTheme.Apply(UI.Themes.ThemeColors.Settings);
                application.ControlledApplication.ApplicationInitialized += (s, e) =>
                {
                    if (UI.Themes.ThemeColors.Settings.RevitThemeOn) Analysis.RevitRibbonTheme.Apply(UI.Themes.ThemeColors.Settings);
                };
            }
            catch (Exception ex)
            {
                BoqLog.Warn("Thème de Revit non branché : " + ex.Message);
            }

            try
            {
                CreateRibbon(application);
                LocalizeRibbon(application);
                BoqLog.Info("Panneau '" + PanelName + "' ajouté à l'onglet '" + TabName + "'.");
                return Result.Succeeded;
            }
            catch (Exception ex)
            {
                BoqLog.Error("Création du ruban impossible.", ex);
                DanCI.BOQ.Addin.DanciDialogs.Show(ProductInfo.Name,
                    "Le panneau « " + PanelName + " » n'a pas pu être créé :" + Environment.NewLine +
                    ex.Message + Environment.NewLine + Environment.NewLine +
                    "Détails dans le journal : " + BoqLog.CurrentFile);
                return Result.Failed;
            }
        }

        public Result OnShutdown(UIControlledApplication application)
        {
            Analysis.ChartServer.Unregister();
            Analysis.BoqHost.Shutdown();   // 0.255.0 : la fenetre cachee est vraiment fermee
            CrashGuard.Clear();   // 0.250.5 : fermeture normale de Revit
            BoqLog.Info("Arrêt de " + ProductInfo.Name + ".");
            return Result.Succeeded;
        }

        /// <summary>0.233.0 : boutons DanCI du ruban avec leur icone et leur couleur d'origine (pour les redessiner).</summary>
        private static readonly System.Collections.Generic.List<(RibbonItem Item, string Icon, string Color)> RibbonIcons =
            new System.Collections.Generic.List<(RibbonItem, string, string)>();

        private static void SetIcon(PushButton button, string icon, string color)
        {
            button.LargeImage = IconFactory.CreateTabIcon(icon, color, 32);
            button.Image = IconFactory.CreateTabIcon(icon, color, 16);
            Track(button, icon, color);
        }

        private static void Track(RibbonItem item, string icon, string color)
        {
            if (item != null) RibbonIcons.Add((item, icon, color));
        }

        /// <summary>Couleurs choisies dans Reglages &gt; Interface (pastilles et pictogrammes du ruban DanCI).</summary>
        private static void LoadIconColors()
        {
            try
            {
                InterfaceSettings s = UI.Themes.ThemeColors.Settings;
                IconFactory.TileOverride = s.IconColor ?? string.Empty;
                IconFactory.GlyphOverride = s.GlyphColor ?? string.Empty;
            }
            catch (Exception ex)
            {
                BoqLog.Warn("Couleurs des icônes non lues (couleurs d'origine) : " + ex.Message);
            }
        }

        /// <summary>
        /// 0.233.0 : redessine les boutons DanCI du ruban avec les couleurs choisies. Affichage seulement ;
        /// un echec est journalise (les nouvelles couleurs viendront au prochain demarrage de Revit).
        /// </summary>
        private static void RefreshRibbonIcons()
        {
            LoadIconColors();
            int done = 0;
            foreach (var r in RibbonIcons)
            {
                try
                {
                    if (r.Item is PushButton b)
                    {
                        b.LargeImage = IconFactory.CreateTabIcon(r.Icon, r.Color, 32);
                        b.Image = IconFactory.CreateTabIcon(r.Icon, r.Color, 16);
                        done++;
                    }
                }
                catch (Exception ex)
                {
                    BoqLog.Warn("Icône du ruban non redessinée (" + r.Item?.Name + ") : " + ex.Message);
                }
            }
            BoqLog.Info("Ruban DanCI : " + done + " icône(s) redessinée(s) aux couleurs choisies.");
        }

        /// <summary>
        /// 0.239.0 : ruban DanCI en anglais si l'anglais est choisi (Parametres > Interface). Seuls les textes
        /// affiches changent (les noms internes des panneaux et des boutons restent les memes). Pris en compte
        /// au demarrage de Revit. Un echec est journalise et laisse le ruban en francais.
        /// </summary>
        private static void LocalizeRibbon(UIControlledApplication application)
        {
            if (!UI.Localization.UiLanguage.IsEnglish) return;
            try
            {
                foreach (RibbonPanel panel in application.GetRibbonPanels(TabName))
                {
                    bool ours = false;
                    foreach (RibbonItem item in panel.GetItems())
                    {
                        if (item == null || item.Name == null || !item.Name.StartsWith("DanCI_BOQ", StringComparison.Ordinal)) continue;
                        ours = true;
                        LocalizeItem(item);
                        if (item is PulldownButton pull) foreach (PushButton child in pull.GetItems()) LocalizeItem(child);
                    }
                    if (ours && !string.IsNullOrEmpty(panel.Title)) panel.Title = DanciDialogs.T(panel.Title);
                }
            }
            catch (Exception ex)
            {
                BoqLog.Warn("Ruban en anglais indisponible : " + ex.Message);
            }
        }

        private static void LocalizeItem(RibbonItem item)
        {
            try
            {
                if (!string.IsNullOrEmpty(item.ItemText)) item.ItemText = DanciDialogs.T(item.ItemText);
                if (!string.IsNullOrEmpty(item.ToolTip)) item.ToolTip = DanciDialogs.T(item.ToolTip);
                if (!string.IsNullOrEmpty(item.LongDescription)) item.LongDescription = DanciDialogs.T(item.LongDescription);
            }
            catch (Exception ex)
            {
                BoqLog.Warn("Bouton du ruban non traduit (" + item.Name + ") : " + ex.Message);
            }
        }

        private static void CreateRibbon(UIControlledApplication application)
        {
            LoadIconColors();
            try
            {
                UI.Themes.ThemeColors.IconsChanged += (s, e) => RefreshRibbonIcons();
            }
            catch (Exception ex)
            {
                BoqLog.Warn("Mise à jour des icônes du ruban en direct indisponible : " + ex.Message);
            }
            try
            {
                application.CreateRibbonTab(TabName);
            }
            catch (Autodesk.Revit.Exceptions.ArgumentException)
            {
                // L'onglet existe deja : cree par une autre extension DanCI. On s'y ajoute.
                BoqLog.Info("Onglet '" + TabName + "' déjà présent : ajout du panneau BOQ à l'onglet existant.");
            }

            RibbonPanel panel = application.GetRibbonPanels(TabName)
                .FirstOrDefault(p => p.Name == PanelName)
                ?? application.CreateRibbonPanel(TabName, PanelName);

            string assemblyPath = Assembly.GetExecutingAssembly().Location;

            var aboutData = new PushButtonData(
                "DanCI_BOQ_About",
                "À propos",
                assemblyPath,
                typeof(Commands.AboutCommand).FullName)
            {
                ToolTip = "Version de l'extension, version de Revit et runtime .NET chargé.",
                LongDescription =
                    "Affiche la version de DanCI — Métré & BOQ, l'année Revit pour laquelle elle a " +
                    "été compilée, la version et le build de Revit en cours, et le runtime .NET " +
                    "réellement chargé. À consulter en premier si l'extension se comporte mal " +
                    "après une mise à jour de Revit.",
                AvailabilityClassName = typeof(Commands.AlwaysAvailable).FullName
            };

            var boqData = new PushButtonData(
                "DanCI_BOQ_Window",
                "Métré" + Environment.NewLine + "& BOQ",
                assemblyPath,
                typeof(Commands.ShowBoqCommand).FullName)
            {
                ToolTip = "Analyse le modèle, audite, et affiche le BOQ : lots, articles, détail du métré, statut de chaque ligne.",
                LongDescription =
                    "Fenêtre non modale. Choisissez la portée (modèle entier, vue active, sélection, niveaux), " +
                    "lancez l'analyse (annulable), puis vérifiez : l'onglet Audit liste ce qui fausse le métré, " +
                    "le double-clic sur une ligne sélectionne et zoome les éléments dans Revit. Lecture seule.",
                AvailabilityClassName = typeof(Commands.ProjectAvailability).FullName
            };

            var diagnosticData = new PushButtonData(
                "DanCI_BOQ_Diagnostic",
                "Diagnostic" + Environment.NewLine + "métré",
                assemblyPath,
                typeof(Commands.DiagnosticCommand).FullName)
            {
                ToolTip = "Extrait béton, coffrage, armatures, charpente, maçonnerie et menuiseries, et écrit le métré brut en CSV.",
                LongDescription =
                    "Lecture seule. Parcourt le modèle hôte entier (toutes phases) et écrit à côté du " +
                    "projet : le métré brut (une ligne par quantité d'élément, avec ElementId, méthode et " +
                    "fiabilité), les lignes du BOQ calculées avec la configuration installée, et les " +
                    "anomalies. À comparer à un métré manuel avant tout usage.",
                AvailabilityClassName = typeof(Commands.ProjectAvailability).FullName
            };

            var autotestData = new PushButtonData(
                "DanCI_BOQ_Autotest",
                "Autotest",
                assemblyPath,
                typeof(Commands.AutotestCommand).FullName)
            {
                ToolTip = "Vérifie l'installation en un clic et produit le fichier à envoyer au support.",
                LongDescription =
                    "Contrôle Revit et le runtime .NET, l'onglet DanCI, la configuration, le moteur, l'Excel, le PDF, les CSV et " +
                    "les dépendances chargées, puis fait l'inventaire du projet ouvert (lecture seule). Résultat : un fichier " +
                    "DanCI-BOQ-support_….zip dans Documents\\DanCI\\BOQ, à envoyer tel quel.",
                AvailabilityClassName = typeof(Commands.AlwaysAvailable).FullName
            };

            var settingsData = new PushButtonData(
                "DanCI_BOQ_Settings",
                "Paramètres" + Environment.NewLine + "projet",
                assemblyPath,
                typeof(Commands.ShowSettingsCommand).FullName)
            {
                ToolTip = "Prix unitaires, TVA, devise, majorations, identité du projet et page de garde.",
                LongDescription =
                    "Ouvre la fenêtre Métré & BOQ sur l'onglet « Paramètres du projet ». Les réglages sont enregistrés dans le " +
                    "fichier projet (.danciboq.json, à côté du .rvt) et les prix dans la bibliothèque de prix du projet. " +
                    "Le modèle Revit n'est pas modifié.",
                AvailabilityClassName = typeof(Commands.ProjectAvailability).FullName
            };

            var dashboardData = new PushButtonData(
                "DanCI_BOQ_Dashboard",
                "Tableau" + Environment.NewLine + "de bord",
                assemblyPath,
                typeof(Commands.ShowDashboardCommand).FullName)
            {
                ToolTip = "Tableau de bord de pilotage : totaux, coût au m², prix renseignés, fiabilité, audit, répartition par lot, Pareto, voyants.",
                LongDescription =
                    "Ouvre la fenêtre Métré & BOQ sur l'onglet « Tableau de bord ». Il se remplit après l'analyse, uniquement à partir " +
                    "du BOQ, de l'audit et du métré. Le même tableau de bord figure dans le PDF et le classeur exportés. Lecture seule.",
                AvailabilityClassName = typeof(Commands.ProjectAvailability).FullName
            };

            var chartData = new PushButtonData(
                "DanCI_BOQ_Chart",
                "Diagramme" + Environment.NewLine + "3D",
                assemblyPath,
                typeof(Commands.ShowChartCommand).FullName)
            {
                ToolTip = "Diagramme des quantités par lot, par statut ou par prix, dans Revit à côté de la vue 3D ; barres 3D dans la vue.",
                LongDescription =
                    "Panneau ancrable (à droite, déplaçable). Après l'analyse : une barre par lot (ou par statut, ou par prix) avec " +
                    "montant, éléments et quantités. Clic sur une barre : isolement temporaire de ses éléments dans la vue active ; " +
                    "⊙ : sélection et zoom. Option « Barres 3D dans la vue » : le diagramme est dessiné à côté du modèle " +
                    "(affichage seulement, rien n'est écrit dans le modèle).",
                AvailabilityClassName = typeof(Commands.ProjectAvailability).FullName
            };

            var existing = panel.GetItems().OfType<PushButton>().Select(b => b.Name).ToList();
            // 0.173.0 : le tableau de bord en premier, en grand, avec la meme icone et la meme couleur que dans le menu de la fenetre.
            if (!existing.Contains(dashboardData.Name) && panel.AddItem(dashboardData) is PushButton dashboardButton)
            {
                SetIcon(dashboardButton, UiIcons.Dashboard, "#FF00B8D4");
            }
            if (!existing.Contains(boqData.Name) && panel.AddItem(boqData) is PushButton boq)
            {
                // 0.174.0 : icone du BOQ du menu de la fenetre, sur pastille verte (couleur de l'onglet BOQ)
                SetIcon(boq, UiIcons.Boq, "#FF12B886");
            }
            if (!existing.Contains(chartData.Name) && panel.AddItem(chartData) is PushButton chartButton)
            {
                // 0.175.0 : nouvelle icone (barres en relief, pastille violette), meme style que les autres boutons
                SetIcon(chartButton, UiIcons.Chart3D, "#FF8B6CFF");
            }
            if (!existing.Contains(settingsData.Name) && panel.AddItem(settingsData) is PushButton settingsButton)
            {
                // 0.176.0 : nouveau style
                SetIcon(settingsButton, UiIcons.Settings, "#FFFF8A00");
            }
            if (!existing.Contains(diagnosticData.Name) && panel.AddItem(diagnosticData) is PushButton diagnostic)
            {
                // 0.176.0 : nouveau style
                SetIcon(diagnostic, UiIcons.Diagnostic, "#FF4DA3FF");
            }
            if (!existing.Contains(autotestData.Name) && panel.AddItem(autotestData) is PushButton autotest)
            {
                // 0.176.0 : nouveau style
                SetIcon(autotest, UiIcons.Autotest, "#FF5C7CFA");
            }
            if (!existing.Contains(aboutData.Name) && panel.AddItem(aboutData) is PushButton about)
            {
                // 0.176.0 : nouveau style
                SetIcon(about, UiIcons.Info, "#FF7A8AA6");
            }

            // 0.180.0 : guide illustre, a cote de « À propos ».
            AddTabPanel(application, PanelName, assemblyPath, new[]
            {
                new TabGroup(false, new TabButton(-1, "UserGuide", "Guide\nillustré", UiIcons.UserGuide, "#FF3AA0A8", "Guide utilisateur en PDF, en français, illustré par les captures des onglets de la fenêtre.", typeof(Commands.RunUserGuideCommand), "Ouvre la fenêtre Métré & BOQ, fait défiler ses onglets pour les photographier, puis crée le guide PDF et l'ouvre. Le modèle Revit n'est pas modifié : seul un PDF est écrit.")),
            });

            // 0.171.0 : les principaux onglets de la fenetre, ranges par etape du travail, avec leurs icones.
            AddTabPanel(application, "Maquette & métré", assemblyPath, new[]
            {
                new TabGroup(false, new TabButton(2, "Audit", "Audit de la\nmaquette", UiIcons.Audit, "#FFFFC233", "Erreurs, doublons, éléments génériques et note de la charte de modélisation : à lire avant de chiffrer.", typeof(Commands.OpenAuditCommand))),
                new TabGroup(true, new TabButton(5, "Excluded", "Éléments exclus", UiIcons.Excluded, "#FFFF5CA8", "Ce qui n'est pas métré, et pourquoi.", typeof(Commands.OpenExcludedCommand)), new TabButton(6, "Materials", "Matériaux", UiIcons.Materials, "#FF2DD4BF", "Inventaire des matériaux et couches des éléments composites.", typeof(Commands.OpenMaterialsCommand)), new TabButton(7, "Levels", "Métré par niveau", UiIcons.Levels, "#FFA3E635", "Chaque niveau avec sa cote, ses lots et ses éléments.", typeof(Commands.OpenLevelsCommand))),
                // 0.236.0 : auto-controle du metre sur des batiments d'essai construits dans Revit.
                new TabGroup(false, new TabButton(-1, "SelfCheck", "Auto-\ncontrôle", UiIcons.SelfCheck, "#FF2EBD6B", "Vérifie que le métré de DanCI est juste dans votre Revit : bâtiments d'essai aux dimensions connues, comparés au calcul fait à la main.", typeof(Commands.ModelSelfCheckCommand), "DanCI construit une maison, un petit immeuble et un parking métallique dans des projets vierges (jamais enregistrés), les mètre avec sa vraie chaîne de calcul, puis compare au calcul fait à la main. En option, votre projet est analysé deux fois en lecture seule pour vérifier que le métré est stable. Résultat : un rapport dans Documents\\DanCI\\BOQ. Votre projet n'est pas modifié.")),
                new TabGroup(false, new TabButton(13, "Descriptive", "BOQ" + "\n" + "descriptif", UiIcons.Descriptive, "#FF9AD0FF", "Descriptions tirées des types Revit et composition réelle de chaque article.", typeof(Commands.OpenDescriptiveCommand))),
            });
            AddTabPanel(application, "Prix & devis", assemblyPath, new[]
            {
                new TabGroup(false, new TabButton(12, "Prices", "Bordereau\ndes prix", UiIcons.Prices, "#FFFFD54F", "Bordereau des prix unitaires (BPU), en chiffres et en lettres ; « À CHIFFRER » s'il manque.", typeof(Commands.OpenPricesCommand))),
                new TabGroup(false, new TabButton(4, "Validation", "Validation\net visas", UiIcons.Validation, "#FF4DA3FF", "Circuit de visas (métré, prix, validation) avant d'envoyer le devis.", typeof(Commands.OpenValidationCommand))),
                new TabGroup(false, new TabButton(25, "Tender", "Appel\nd'offres", UiIcons.Tender, "#FFE0B04D", "Marché public ou réglementé : dossier DAO à prix vides ou offre chiffrée aux prix du BOQ.", typeof(Commands.OpenTenderCommand))),
                new TabGroup(true, new TabButton(15, "SubDetail", "Sous-détail des prix", UiIcons.SubDetail, "#FF8BE28B", "Déboursé sec, coefficient K et comparaison avec le prix unitaire.", typeof(Commands.OpenSubDetailCommand)), new TabButton(14, "Times", "Temps unitaires", UiIcons.Times, "#FFFFB86B", "Heures-homme par unité : la base des durées du planning.", typeof(Commands.OpenTimesCommand)), new TabButton(3, "Lumpsum", "Forfaits", UiIcons.Lumpsum, "#FFB388FF", "Ouvrages non modélisés ajoutés au devis, avec leur justification.", typeof(Commands.OpenLumpsumCommand))),
            });
            // 0.177.0 : exports du devis directement depuis le ruban.
            const string runText = "Ouvre la fenêtre Métré & BOQ et lance l'action. Si le BOQ n'est pas encore calculé, l'analyse du modèle est faite d'abord. Le modèle Revit n'est pas modifié : seuls des fichiers sont écrits.";
            AddTabPanel(application, "Exports", assemblyPath, new[]
            {
                new TabGroup(false, new TabButton(1, "ExportAll", "Exporter\nExcel / PDF", UiIcons.Download, "#FF1E9E52", "Classeur Excel, PDF prêt à signer, devis Word, planning MS Project et CSV : comme le bouton vert de la fenêtre.", typeof(Commands.RunExportAllCommand), runText)),
                new TabGroup(true, new TabButton(1, "ExportWord", "Devis Word", UiIcons.WordDoc, "#FF2B79D8", "Seulement le devis Word (.docx), modifiable, ouvert aussitôt dans Word.", typeof(Commands.RunExportWordCommand), runText), new TabButton(1, "ExportIllustrated", "Devis illustré", UiIcons.Illustrated, "#FF9B6CFF", "PDF court pour le client : page de garde, bâtiment étage par étage, résumé et détail.", typeof(Commands.RunExportIllustratedCommand), runText), new TabButton(1, "Preview", "Aperçu", UiIcons.Eye, "#FF00A3C4", "Voir le PDF et le classeur Excel avant d'écrire les fichiers. Rien n'est écrit sur le disque.", typeof(Commands.RunPreviewCommand), "Ouvre la fenêtre Métré & BOQ et affiche l'aperçu. Si le BOQ n'est pas encore calculé, l'analyse du modèle est faite d'abord. Rien n'est écrit : ni dans le modèle, ni sur le disque.")),
                // 0.178.0 : nomenclatures Revit du BOQ.
                new TabGroup(false, new TabButton(1, "Schedules", "Nomenclatures\nBOQ", UiIcons.Schedule, "#FFB04DD8", "Crée ou met à jour dans le projet les nomenclatures « DanCI — BOQ » et « DanCI — BOQ par niveau », à poser sur une feuille.", typeof(Commands.RunSchedulesCommand), "Ouvre la fenêtre Métré & BOQ puis crée ou met à jour les deux nomenclatures (Navigateur de projet > Nomenclatures/Quantités). ATTENTION : cela MODIFIE le modèle (deux vues de nomenclature, aucun élément touché). Revit demande d'abord confirmation ; une seule annulation (Ctrl+Z) défait l'ensemble. Si le BOQ n'est pas encore calculé, l'analyse est faite d'abord.")),
                // 0.179.0 : ecriture des codes BOQ dans le modele.
                new TabGroup(false, new TabButton(1, "WriteCodes", "Écrire les\ncodes", UiIcons.WriteCodes, "#FFE8590C", "Écrit le code, le lot, le PU, le montant et le statut du prix sur les éléments métrés du modèle hôte, pour les filtres, nomenclatures et vues de Revit.", typeof(Commands.RunWriteCodesCommand), "Ouvre la fenêtre Métré & BOQ puis écrit les codes BOQ sur les éléments métrés. ATTENTION : cela MODIFIE le modèle (paramètres DanCI_BOQ_… sur les éléments, filtre « DanCI — Sans prix », nomenclature « DanCI — Coût par élément »). Revit demande d'abord confirmation (« Non » par défaut) ; une seule annulation (Ctrl+Z) défait l'ensemble. Si le BOQ n'est pas encore calculé, l'analyse est faite d'abord.")),
            });
            AddTabPanel(application, "Planning 4D", assemblyPath, new[]
            {
                new TabGroup(false, new TabButton(8, "Planning", "Planning\net 4D", UiIcons.Planning, "#FFFF7A59", "Gantt, chemin critique, Studio 4D et export MS Project / Primavera P6.", typeof(Commands.OpenPlanningCommand))),
                new TabGroup(false, new TabButton(8, "Studio4D", "Studio\n4D", UiIcons.Studio4D, "#FFFF4F7B", "Lecture du planning en 3D dans une vue Revit dédiée « DanCI — Planning 4D », courbe en S et vidéo.", typeof(Commands.RunStudio4DCommand), "Ouvre la fenêtre Métré & BOQ puis le Studio 4D. Si le BOQ n'est pas encore calculé, l'analyse du modèle est faite d'abord. Le Studio crée seulement sa vue 3D dédiée, comme depuis la fenêtre.")),
                new TabGroup(false, new TabButton(8, "MsProject", "MS Project\n/ P6", UiIcons.MsProject, "#FF2E8B8B", "Exporter le planning au format XML de MS Project / Primavera P6 (vous choisissez où l'enregistrer).", typeof(Commands.RunExportMsProjectCommand), runText)),
            });
            AddTabPanel(application, "Chantier", assemblyPath, new[]
            {
                new TabGroup(false, new TabButton(9, "Tracking", "Suivi de\nchantier", UiIcons.Tracking, "#FF3DDC84", "Avancement réel élément par élément, retards et valeur acquise.", typeof(Commands.OpenTrackingCommand))),
                new TabGroup(false, new TabButton(10, "Situations", "Situations\nde travaux", UiIcons.Situations, "#FF5CC8FF", "Montant à facturer, retenues et avances, historique des situations.", typeof(Commands.OpenSituationsCommand))),
                new TabGroup(true, new TabButton(16, "Amendments", "Avenants", UiIcons.Amendments, "#FFFF6B9A", "Écarts entre la maquette et le marché signé, chiffrés aux prix du marché.", typeof(Commands.OpenAmendmentsCommand)), new TabButton(17, "Cashflow", "Trésorerie", UiIcons.Cashflow, "#FF2DD4BF", "Encaissements et dépenses du chantier mois par mois.", typeof(Commands.OpenCashflowCommand)), new TabButton(18, "Supply", "Approvisionnements", UiIcons.Supply, "#FFB388FF", "Quoi commander, combien et quand.", typeof(Commands.OpenSupplyCommand))),
                new TabGroup(true, new TabButton(19, "Diary", "Journal de chantier", UiIcons.Diary, "#FFFFD54F", "Une page par jour : météo, effectifs, travaux, livraisons, visites.", typeof(Commands.OpenDiaryCommand)), new TabButton(20, "Reserves", "Réserves", UiIcons.Reserves, "#FFFF5CA8", "Défauts à corriger avant la réception, levée et acceptation.", typeof(Commands.OpenReservesCommand)), new TabButton(21, "Subcontracts", "Sous-traitants", UiIcons.Subcontracts, "#FF7C9CFF", "Contrats, décomptes, paiements et retenues des sous-traitants.", typeof(Commands.OpenSubcontractsCommand))),
                new TabGroup(true, new TabButton(22, "Meetings", "Risques et réunions", UiIcons.Meetings, "#FFFF9F43", "Comptes rendus, actions à suivre et registre des risques.", typeof(Commands.OpenMeetingsCommand)), new TabButton(23, "SiteReport", "Rapport de chantier", UiIcons.SiteReport, "#FF5CC8FF", "Le point d'une période en un PDF.", typeof(Commands.OpenSiteReportCommand)), new TabButton(24, "Documents", "Plans et documents", UiIcons.Documents, "#FF7CE0C3", "Registre des plans, indices et visas (VSO, VAO, refus).", typeof(Commands.OpenDocumentsCommand))),
            });
        }

        /// <summary>Bouton du ruban qui ouvre un onglet de la fenetre (meme icone et meme couleur que le menu de la fenetre).</summary>
        private sealed class TabButton
        {
            public TabButton(int tab, string key, string text, string icon, string color, string tip, Type command, string description = null)
            { Tab = tab; Key = key; Text = text; Icon = icon; Color = color; Tip = tip; Command = command; Description = description; }
            /// <summary>Texte long de l'infobulle ; vide = « ouvre la fenetre sur cet onglet ».</summary>
            public string Description { get; }
            public int Tab { get; }
            public string Key { get; }
            public string Text { get; }
            public string Icon { get; }
            public string Color { get; }
            public string Tip { get; }
            public Type Command { get; }
        }

        /// <summary>Un grand bouton, ou une pile de 2 a 3 petits boutons.</summary>
        private sealed class TabGroup
        {
            public TabGroup(bool stacked, params TabButton[] buttons) { Stacked = stacked; Buttons = buttons; }
            public bool Stacked { get; }
            public TabButton[] Buttons { get; }
        }

        /// <summary>
        /// Ajoute un panneau de boutons d'onglets a l'onglet DanCI. Un echec est journalise et n'empeche ni
        /// les autres panneaux ni Revit de demarrer. Un bouton deja present (rechargement) n'est pas recree.
        /// </summary>
        private static void AddTabPanel(UIControlledApplication application, string panelName, string assemblyPath, TabGroup[] groups)
        {
            try
            {
                RibbonPanel panel = application.GetRibbonPanels(TabName).FirstOrDefault(p => p.Name == panelName)
                    ?? application.CreateRibbonPanel(TabName, panelName);
                var existing = panel.GetItems().Select(i => i.Name).ToList();
                foreach (TabGroup g in groups)
                {
                    PushButtonData[] data = g.Buttons
                        .Where(b => !existing.Contains("DanCI_BOQ_Tab_" + b.Key))
                        .Select(b => new PushButtonData("DanCI_BOQ_Tab_" + b.Key, b.Text, assemblyPath, b.Command.FullName)
                        {
                            ToolTip = b.Tip,
                            LongDescription = b.Description ?? "Ouvre la fenêtre Métré & BOQ sur cet onglet. Lecture seule : le modèle Revit n'est pas modifié.",
                            AvailabilityClassName = typeof(Commands.ProjectAvailability).FullName,
                            LargeImage = IconFactory.CreateTabIcon(b.Icon, b.Color, 32),
                            Image = IconFactory.CreateTabIcon(b.Icon, b.Color, 16)
                        })
                        .ToArray();
                    if (data.Length == 0) continue;
                    var made = new System.Collections.Generic.List<RibbonItem>();
                    if (!g.Stacked || data.Length == 1) { foreach (PushButtonData d in data) made.Add(panel.AddItem(d)); }
                    else if (data.Length == 2) made.AddRange(panel.AddStackedItems(data[0], data[1]));
                    else made.AddRange(panel.AddStackedItems(data[0], data[1], data[2]));
                    // 0.233.0 : retenus pour etre redessines si l'utilisateur change la couleur des icones.
                    foreach (RibbonItem item in made)
                    {
                        TabButton b = item == null ? null : g.Buttons.FirstOrDefault(x => "DanCI_BOQ_Tab_" + x.Key == item.Name);
                        if (b != null) Track(item, b.Icon, b.Color);
                    }
                }
            }
            catch (Exception ex)
            {
                BoqLog.Warn("Panneau « " + panelName + " » du ruban non créé : " + ex.Message);
            }
        }
    }
}

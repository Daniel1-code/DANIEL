using System;
using System.Collections.Generic;
using DanCI.BOQ.Core.Audit;
using DanCI.BOQ.Core.Extraction;
using DanCI.BOQ.Core.Model;

namespace DanCI.BOQ.UI.ViewModels
{
    /// <summary>
    /// Ce que la fenetre demande a Revit. L'implementation (projet Addin) passe par un
    /// ExternalEvent : la fenetre n'appelle JAMAIS l'API Revit directement.
    /// </summary>
    public interface IBoqHost
    {
        /// <summary>Extraction + BOQ + audit, avec les forfaits saisis.</summary>
        void RequestAnalysis(AnalysisScope scope, IReadOnlyList<ManualLine> manualLines);

        /// <summary>Recalcule BOQ et audit avec de nouveaux forfaits, SANS reextraire le modele.</summary>
        void RequestRecompute(IReadOnlyList<ManualLine> manualLines);

        /// <summary>Selection et zoom dans Revit (elements des liens compris).</summary>
        void RequestSelection(IReadOnlyCollection<ElementRef> elements);

        void RequestExport();

        /// <summary>Devis Word (.docx) seul, ouvert aussitot dans Word.</summary>
        void RequestExportWord();
        /// <summary>Devis illustré (PDF client court : garde, coup d'œil par niveau, détail) ; l'ouvre aussitôt.</summary>
        void RequestExportIllustrated();

        /// <summary>Apercu avant export : pages du PDF et feuilles du classeur, sans rien ecrire.</summary>
        void RequestPreview();

        /// <summary>Affiche le panneau « Diagramme du métré » dans Revit, a cote de la vue 3D.</summary>
        void RequestShowChart();

        /// <summary>Cree / met a jour les nomenclatures « DanCI — BOQ » et « DanCI — BOQ par niveau » du projet (apres confirmation).</summary>
        void RequestSchedules();

        /// <summary>Dessine (liste non vide) ou retire (liste vide) les fouilles en 3D dans les vues 3D, sans rien ecrire dans le modele.</summary>
        void RequestExcavation3D(IReadOnlyList<ElementQuantity> excavations);

        /// <summary>Isole temporairement ces elements (modele hote) dans la vue active.</summary>
        void RequestIsolate(IReadOnlyCollection<long> hostElementIds, string label);

        /// <summary>Annule l'isolement temporaire de la vue active.</summary>
        void RequestResetIsolation();

        /// <summary>
        /// Studio 4D : affiche une image de la simulation dans la vue 3D dediee « DanCI — Planning 4D »
        /// (creee si besoin, activee) : elements termines visibles, en cours colores, a venir masques ;
        /// rotation du batiment. Vue seulement (isolement temporaire et remplacements graphiques de CETTE vue).
        /// </summary>
        void RequestSimulation4D(Sim4DFrame frame);

        /// <summary>Fin du Studio 4D : couleurs et isolement de la vue 4D retires.</summary>
        void RequestEndSimulation4D();

        /// <summary>Rapport de simulation 4D (PDF) : synthese, captures de la vue 3D, Gantt, taches.</summary>
        void RequestSimulationReport(Sim4DReportRequest request);

        /// <summary>Enregistre le fichier projet .danciboq.json (forfaits, phase, liens).</summary>
        void RequestSaveProject(ProjectFile project);

        /// <summary>Guide utilisateur PDF illustre avec les vraies captures des onglets (PNG par ecran).</summary>
        void RequestUserGuide(System.Collections.Generic.IReadOnlyDictionary<string, byte[]> captures);

        /// <summary>Metre d'un fichier IFC (quantites de base), avec les prix et parametres du projet ouvert.</summary>
        void RequestAnalyzeIfc(string path);

        /// <summary>Installe un fichier de licence (.danci-licence) pour l'utilisateur.</summary>
        void RequestInstallLicense(string path);

        /// <summary>Fenetre « Activer DanCI » (nom, e-mail, code du PC, cle).</summary>
        void RequestActivation();

        /// <summary>Charte de modelisation DanCI (PDF), avec le controle de la derniere analyse ; l'ouvre.</summary>
        void RequestCharter();

        /// <summary>Ecrit DanCI_BOQ_Code / Lot / PU / Unite / Montant / Prix / Detail dans le modele (apres confirmation).</summary>
        void RequestWriteParameters();

        /// <summary>Choisit la bibliotheque de prix du projet (.json, ou .xlsx a importer) ; null = celle de l'installation.</summary>
        void RequestPriceLibrary(string path);

        /// <summary>
        /// Enregistre les parametres du projet (identite, devis, page de garde) dans le fichier
        /// projet et, si <paramref name="prices"/> n'est pas null, les prix saisis dans la
        /// bibliotheque de prix du projet ; puis recalcule le BOQ s'il existe.
        /// </summary>
        /// <param name="company">Fiche de notre entreprise (commune a tous les projets) ; null = inchangee.</param>
        void RequestSaveSettings(ProjectFile project, IReadOnlyList<DanCI.BOQ.Core.Pricing.PriceEdit> prices, PartyInfo company);

        /// <summary>Exporte le modele Excel des prix (tous les articles, prix existants).</summary>
        void RequestPriceTemplate();

        /// <summary>Bibliotheque de prix de l'entreprise sur ce poste : chemin d'un fichier partage (cree s'il n'existe pas) ; null = aucune.</summary>
        void RequestSharedLibrary(string path, bool create);

        /// <summary>Region du projet (coefficient de la bibliotheque de l'entreprise).</summary>
        void RequestPriceRegion(string region);

        /// <summary>Publie les prix du projet dans la bibliotheque de l'entreprise (gestionnaires seulement).</summary>
        void RequestPublishPrices(string note);

        /// <summary>Administration de la bibliotheque de l'entreprise (nom, gestionnaires, regions) : gestionnaires seulement.</summary>
        void RequestSaveSharedAdministration(string name, System.Collections.Generic.IReadOnlyList<string> managers,
            System.Collections.Generic.IReadOnlyList<System.Collections.Generic.KeyValuePair<string, decimal>> regions);

        /// <summary>Compare la derniere analyse a une revision enregistree (instantane JSON) ; classeur des ecarts.</summary>
        void RequestRevisionComparison(string snapshotPath);

        /// <summary>Avenant (0.133.0) : ecrit son PDF et son Excel a cote du fichier projet, puis ouvre le dossier.</summary>
        void RequestAmendmentExport(DanCI.BOQ.Core.Contract.AmendmentExportRequest request);

        /// <summary>Ecrit le classeur Excel de la tresorerie previsionnelle a cote du projet (0.134.0).</summary>
        void RequestCashflowExport(DanCI.BOQ.Core.Contract.CashflowExportRequest request);

        /// <summary>Ecrit le classeur Excel des approvisionnements a cote du projet (0.135.0).</summary>
        void RequestSupplyExport(DanCI.BOQ.Core.Planning.SupplyExportRequest request);

        /// <summary>Ecrit le PDF et l'Excel du journal de chantier a cote du projet (0.136.0).</summary>
        void RequestDiaryExport(DanCI.BOQ.Core.Planning.DiaryExportRequest request);

        /// <summary>Ecrit le PDF (avec photos) et l'Excel des reserves a cote du projet (0.137.0).</summary>
        void RequestReserveExport(DanCI.BOQ.Core.Planning.ReserveExportRequest request);

        /// <summary>Ecrit le PDF et l'Excel du suivi des sous-traitants a cote du projet (0.138.0).</summary>
        void RequestSubcontractExport(DanCI.BOQ.Core.Contract.SubcontractExportRequest request);

        /// <summary>Ecrit le compte rendu d'une reunion (PDF) ou le registre des risques et actions (PDF + Excel) a cote du projet (0.139.0).</summary>
        void RequestMeetingRiskExport(DanCI.BOQ.Core.Planning.MeetingRiskExportRequest request);

        /// <summary>Ecrit le rapport de chantier d'une periode (PDF) a cote du projet, en relisant les onglets (0.141.0).</summary>
        void RequestSiteReportExport(DanCI.BOQ.Core.Planning.SiteReportRequest request);

        /// <summary>Ecrit le registre des plans et documents (PDF + Excel) a cote du projet (0.143.0).</summary>
        void RequestDocumentExport(DanCI.BOQ.Core.Planning.DocumentExportRequest request);

        /// <summary>Appel d'offres (0.168.0) : dossier DAO ou offre chiffrée, Word + Excel à côté du projet. Aucune écriture dans le modèle.</summary>
        void RequestTenderExport(DanCI.BOQ.Core.Contract.TenderExportRequest request);

        /// <summary>Classeur « Carnet des pièces » (0.223.0) seul, dans le dossier des exports ; fichiers seulement.</summary>
        /// <param name="roombookStyle">true : classeur façon Roombook (Roombook, Areabook, Buildingbook, 0.224.0).</param>
        void RequestRoomBookExport(bool roombookStyle = false);

        /// <summary>Ferraillage reel (0.228.0) : classeur de la nomenclature d'aciers faconnes, puis ouvert.</summary>
        void RequestBarScheduleExport();

        /// <summary>Bilan carbone (0.231.0) : rapport Excel.</summary>
        void RequestCarbonExport();

        /// <summary>Ouvre le modele Excel des facteurs carbone (le cree avec les facteurs de depart s'il n'existe pas).</summary>
        void RequestCarbonFactors();

        /// <summary>Relit le modele des facteurs et recalcule le bilan.</summary>
        void RequestCarbonReload();

        /// <summary>Vue 3D « DanCI — Bilan carbone » : vert (peu emetteur) a rouge (tres emetteur).</summary>
        void RequestColorizeCarbon();

        /// <summary>0.244.0 : ouvre (ou cree) le modele des coefficients U et du climat du projet.</summary>
        void RequestUValues();

        /// <summary>0.244.0 : relit la maquette, les coefficients U et le climat, recalcule les deperditions.</summary>
        void RequestHeatLossReload();

        /// <summary>0.244.0 : rapport Excel separe « projet_Deperditions.xlsx ».</summary>
        void RequestHeatLossExport();

        /// <summary>0.244.0 : vue 3D « DanCI — Déperditions » + legende dans la vue.</summary>
        void RequestColorizeHeatLoss();

        /// <summary>0.247.0 : cree les feuilles DanCI (copies des vues, a l'echelle, cartouche DanCI). Modifie le modele.</summary>
        void RequestCreateSheets(DanCI.BOQ.Core.Sheets.SheetOptions options, DanCI.BOQ.Core.Model.ProjectInfo info);

        /// <summary>0.247.0 : redessine le cartouche et les logos des feuilles DanCI. Modifie le modele.</summary>
        void RequestUpdateTitleBlocks(DanCI.BOQ.Core.Model.ProjectInfo info, DanCI.BOQ.Core.Sheets.SheetOptions look);

        /// <summary>0.243.0 : energie grise des materiaux, rapport Excel separe.</summary>
        void RequestEnergyExport();

        /// <summary>0.243.0 : vue 3D « DanCI — Énergie grise » avec sa legende.</summary>
        void RequestColorizeEnergy();

        /// <summary>Vue 3D coloree dans Revit (par lot, statut ou prix) : MODIFIE le modele (vue), apres confirmation.</summary>
        void RequestColorize(DanCI.BOQ.Core.Dashboard.ColoringMode mode);

        /// <summary>Enregistre l'etat actuel du devis comme revision, sans exporter.</summary>
        void RequestFreezeRevision();

        /// <summary>Etape 8 : gabarit Excel de metre manuel (sans les quantites du modele).</summary>
        void RequestValidationTemplate();

        /// <summary>Etape 8 : compare la derniere analyse a un gabarit rempli.</summary>
        void RequestManualComparison(string filledTemplatePath);

        /// <summary>Etape 8 : compare deux metres bruts CSV du meme modele (ex. Revit 2026 / 2027).</summary>
        void RequestRunComparison(string rawCsvA, string rawCsvB);

        /// <summary>
        /// Suivi de chantier : lit la selection courante de Revit (elements du modele et des liens) et la passe
        /// a <paramref name="onSelection"/> (aucune modification du modele).
        /// </summary>
        void RequestSelectionForTracking(Action<IReadOnlyCollection<ElementRef>, string> onSelection);

        /// <summary>Vue 3D « DanCI — Suivi de chantier » coloree par etat compare (MODIFIE le modele : une vue), apres confirmation.</summary>
        void RequestTrackingView(IReadOnlyDictionary<ElementRef, string> colors, string legend);

        /// <summary>
        /// 0.237.0 : lit le dessin DWG/DXF importe ou lie dans la vue active (le selectionne en priorite) :
        /// polylignes et blocs par calque, en metres. Rappel avec le dessin, ou null et la raison.
        /// </summary>
        void RequestCadDrawing(Action<DanCI.BOQ.Core.Takeoff.PlanDrawing, string> onDrawing);

        /// <summary>0.238.0 : BOQ en anglais (classeur + PDF separes, memes montants) ; ouvre le PDF.</summary>
        void RequestExportEnglish();

        /// <summary>0.238.0 : ouvre le glossaire anglais de l'utilisateur, complete des textes restes en francais.</summary>
        void RequestEnglishGlossary();

        /// <summary>0.238.0 : lit une mercuriale (Excel ou CSV) ; rien n'est applique ici.</summary>
        void RequestMercuriale(string path, Action<DanCI.BOQ.Core.Pricing.MercurialeTable, string> onRead);
    }

    /// <summary>Resultat d'une analyse, transmis a la fenetre.</summary>
    public sealed class AnalysisOutcome
    {
        public string DocumentTitle { get; set; }
        /// <summary>Emplacement du projet lu dans Revit (Gerer > Emplacement), pour la meteo du site (0.142.0) ; null si inconnu.</summary>
        public DanCI.BOQ.Core.Planning.SiteLocationInfo Site { get; set; }
        public string ScopeDescription { get; set; }
        public BoqResult Boq { get; set; }
        public AuditReport Audit { get; set; }
        /// <summary>Comptages et longueurs calcules par Revit (recoupement).</summary>
        public IReadOnlyDictionary<string, double> RevitTotals { get; set; } = new Dictionary<string, double>();
        public IReadOnlyList<ElementQuantity> Quantities { get; set; } = new ElementQuantity[0];
        /// <summary>Decomposition couche par couche (informatif, hors BOQ).</summary>
        public IReadOnlyList<ElementQuantity> Layers { get; set; } = new ElementQuantity[0];
        /// <summary>Inventaire de tous les materiaux modelises (element x materiau), informatif.</summary>
        public IReadOnlyList<ElementQuantity> Inventory { get; set; } = new ElementQuantity[0];
        /// <summary>Pieces lues dans Revit pour le carnet des pieces (0.223.0) ; vide pour un IFC.</summary>
        public IReadOnlyList<DanCI.BOQ.Core.Rooms.RoomRecord> Rooms { get; set; } = new DanCI.BOQ.Core.Rooms.RoomRecord[0];
        /// <summary>Cote de chaque niveau Revit, en metres (affichee : « Étage 1 (+3,20 m) »).</summary>
        public IReadOnlyDictionary<string, double> LevelElevations { get; set; } = new Dictionary<string, double>();
        public IReadOnlyList<BoqIssue> ConfigurationIssues { get; set; } = new BoqIssue[0];

        /// <summary>Configuration ayant produit ce resultat (reprise dans les hypotheses de l'export).</summary>
        public DanCI.BOQ.Core.Configuration.BoqConfiguration Configuration { get; set; }

        /// <summary>Constats du modele (extraction, configuration) : reutilises par un recalcul.</summary>
        public IReadOnlyList<BoqIssue> ModelFacts { get; set; } = new BoqIssue[0];

        public IReadOnlyList<ManualLine> ManualLines { get; set; } = new ManualLine[0];
        public TimeSpan Duration { get; set; }

        /// <summary>Message si l'analyse n'a pas abouti (annulation, configuration invalide...).</summary>
        public string Failure { get; set; }
    }

    /// <summary>Une image de la simulation 4D envoyee a Revit.</summary>
    public sealed class Sim4DFrame
    {
        /// <summary>Elements des taches terminees (aspect normal).</summary>
        public IReadOnlyCollection<long> Built { get; set; } = new long[0];
        /// <summary>Elements des taches en cours -> couleur de leur lot (#RRGGBB).</summary>
        public IReadOnlyDictionary<long, string> Running { get; set; } = new Dictionary<long, string>();
        /// <summary>Tous les elements du planning (cadrage fixe de la camera).</summary>
        public IReadOnlyCollection<long> All { get; set; } = new long[0];
        /// <summary>Orientation de la camera autour du batiment (degres) ; null = ne pas tourner.</summary>
        public double? AngleDeg { get; set; }
        /// <summary>Hauteur de la camera au-dessus de l'horizon (degres) ; null = 25°. 0 = vue de face.</summary>
        public double? ElevationDeg { get; set; }
        public string Label { get; set; }
        /// <summary>
        /// Appele par Revit quand l'image est dessinee (ou abandonnee) : le Studio n'avance qu'a ce
        /// signal, pour une cadence reguliere sans image sautee.
        /// </summary>
        public Action Applied { get; set; }

        /// <summary>Video en cours d'enregistrement (chemin du fichier .avi) ; null = pas d'enregistrement (ferme la video en cours).</summary>
        public string Record { get; set; }
        /// <summary>Images par seconde de la video.</summary>
        public int RecordFps { get; set; } = 8;
        /// <summary>Avancement du chantier (0..1) : barre en haut de la video.</summary>
        public double Progress { get; set; }
        /// <summary>Titre incruste au-dessus de la date (projet).</summary>
        public string Title { get; set; }

        /// <summary>Avancement du terrassement (0..1) : les fouilles calculees se creusent a l'ecran ; negatif = pas de fouilles a montrer (remblayees).</summary>
        public double Earthwork { get; set; } = -1;

        /// <summary>Vue en perspective (fin de simulation, vue de face) ; faux = isometrique.</summary>
        public bool Perspective { get; set; }
        /// <summary>
        /// Rendu realiste (defaut) : vraie geometrie decoupee au rang atteint, couleur des materiaux, aucun
        /// element recolore. Faux : couleurs d'etat ou de lot (Running, couleurs des taches).
        /// </summary>
        public bool Realistic { get; set; } = true;
        /// <summary>
        /// Lecture en cours : vue « ombrée » sans arêtes (les arêtes de tout le bâtiment sont redessinées à
        /// chaque image et ralentissent de plus en plus) ; faux = « ombrée avec arêtes » (arrêt, vue finale).
        /// </summary>
        public bool Fast { get; set; }
        /// <summary>Environnement de chantier dessine autour du batiment (ciel, terrain, palissade, grue, echafaudages).</summary>
        public bool Environment { get; set; }
        /// <summary>Etat du chantier a la date (grue, echafaudages, hauteur du gros oeuvre).</summary>
        public DanCI.BOQ.Core.Planning.SiteState Site { get; set; }
        /// <summary>Rangs en construction en VOLUMES REELS temporaires (fiable) ; faux = dessin superpose (plus rapide).</summary>
        public bool RealShapes { get; set; }

        /// <summary>Instances de liens RVT qui portent des elements du planning : masquees (leurs elements ne s'isolent pas un par un).</summary>
        public IReadOnlyCollection<long> PlannedLinks { get; set; } = new long[0];

        /// <summary>Lecture (Advance : rangs de 20 cm), meme date (Hold) ou date deplacee a la main (Snap : recalage).</summary>
        public DanCI.BOQ.Core.Planning.Build4D.Follow Follow { get; set; } = DanCI.BOQ.Core.Planning.Build4D.Follow.Snap;
        /// <summary>Rangs de 20 cm poses par image et par element en lecture (reglage « Montee »).</summary>
        public int CoursesPerFrame { get; set; } = 1;
        /// <summary>Rempli par Revit : elements encore en train de monter derriere la date (le Studio attend avant d'avancer la date) ; -1 = image non dessinee.</summary>
        public int Lagging { get; set; } = -1;

        /// <summary>Capture de la vue 3D pour le rapport de simulation (legende) ; null = pas de capture.</summary>
        public string Snapshot { get; set; }
        /// <summary>Nouvelle lecture depuis le debut : les captures precedentes sont oubliees.</summary>
        public bool ClearSnapshots { get; set; }

        /// <summary>Taches en cours : leurs elements se construisent progressivement (ordre de chantier, assises).</summary>
        public IReadOnlyList<Sim4DTask> Tasks { get; set; } = new Sim4DTask[0];
    }

    /// <summary>Une tache en cours dans une image 4D : ses elements, sa couleur, son avancement (0..1).</summary>
    public sealed class Sim4DTask
    {
        public string Color { get; set; }
        public double Progress { get; set; }
        public IReadOnlyCollection<long> Elements { get; set; } = new long[0];
    }

    /// <summary>Demande de rapport de simulation 4D (reglages et deroulement vus par le Studio).</summary>
    public sealed class Sim4DReportRequest
    {
        public DanCI.BOQ.Core.Planning.WorkPlan Plan { get; set; }
        public List<KeyValuePair<string, string>> Settings { get; set; } = new List<KeyValuePair<string, string>>();
        public int Frames { get; set; }
        public double AverageFrameMs { get; set; }
        public TimeSpan PlayTime { get; set; }
        /// <summary>Lecture allee jusqu'au bout (batiment complet, vue de face).</summary>
        public bool Completed { get; set; }
        /// <summary>Appele avec le chemin du PDF (ou null) et un message pour la ligne d'etat du Studio.</summary>
        public Action<string, string> Done { get; set; }
    }
}

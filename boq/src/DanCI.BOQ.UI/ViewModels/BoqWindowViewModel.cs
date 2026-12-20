using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Globalization;
using System.Linq;
using System.Windows.Data;
using System.Windows.Input;
using DanCI.BOQ.Core.Extraction;
using DanCI.BOQ.Core.Model;
using DanCI.BOQ.UI.Mvvm;

namespace DanCI.BOQ.UI.ViewModels
{
    /// <summary>
    /// Fenetre de revue du BOQ : portee, analyse, arborescence Lot &gt; Article, detail du metre,
    /// audit, exclus, pied de devis. Toute action sur le modele passe par IBoqHost.
    /// </summary>
    public sealed partial class BoqWindowViewModel : ObservableObject
    {
        private static readonly CultureInfo Fr = CultureInfo.GetCultureInfo("fr-FR");
        private readonly IBoqHost host;

        private ScopeOption selectedScope;
        private bool isBusy;
        private string status = "Choisissez la portée puis cliquez sur « Analyser ».";
        private LineRow selectedLine;
        private AnalysisOutcome outcome;

        public BoqWindowViewModel(IBoqHost host)
        {
            this.host = host ?? throw new ArgumentNullException(nameof(host));
            ScopeOptions = new List<ScopeOption>
            {
                new ScopeOption { Mode = ScopeMode.Modele, Label = "Modèle entier" },
                new ScopeOption { Mode = ScopeMode.VueActive, Label = "Vue active" },
                new ScopeOption { Mode = ScopeMode.Selection, Label = "Sélection courante" }
            };
            selectedScope = ScopeOptions[0];

            LinesView = CollectionViewSource.GetDefaultView(Lines);
            // Corps d'etat > lot > categorie Revit (ou nature du travail) > lignes par type.
            LinesView.GroupDescriptions.Add(new PropertyGroupDescription(nameof(LineRow.TradeHeader)));
            LinesView.GroupDescriptions.Add(new PropertyGroupDescription(nameof(LineRow.LotHeader)));
            LinesView.GroupDescriptions.Add(new PropertyGroupDescription(nameof(LineRow.GroupHeader)));
            LinesView.Filter = o => string.IsNullOrEmpty(lotFilter) || (o as LineRow)?.Line.LotCode == lotFilter;
            FindingsView = CollectionViewSource.GetDefaultView(Findings);
            FindingsView.GroupDescriptions.Add(new PropertyGroupDescription(nameof(FindingRow.SectionTitle)));

            AnalyzeCommand = new RelayCommand(_ => Analyze(), _ => !IsBusy);
            ExportCommand = new RelayCommand(_ => host.RequestExport(), _ => !IsBusy && outcome?.Boq != null);
            ExportWordCommand = new RelayCommand(_ => host.RequestExportWord(), _ => !IsBusy && outcome?.Boq != null);
            ExportIllustratedCommand = new RelayCommand(_ => host.RequestExportIllustrated(), _ => !IsBusy && outcome?.Boq != null);
            PreviewCommand = new RelayCommand(_ =>
            {
                Status = "Préparation de l'aperçu (PDF et Excel)…";
                host.RequestPreview();
            }, _ => !IsBusy && outcome?.Boq != null);
            WriteParametersCommand = new RelayCommand(_ => host.RequestWriteParameters(), _ => !IsBusy && outcome?.Boq != null);
            SelectLineCommand = new RelayCommand(p => Select((p as LineRow)?.ElementRefs), p => p is LineRow);
            SelectContributionCommand = new RelayCommand(p => Select(p is ContributionRow c ? new[] { c.Ref } : null), p => p is ContributionRow);
            SelectFindingCommand = new RelayCommand(p => Select((p as FindingRow)?.ElementRefs), p => p is FindingRow f && f.CanSelect);
            SelectExcludedCommand = new RelayCommand(p => Select(p is ExcludedRow x ? new[] { x.Ref } : null), p => p is ExcludedRow);
            SelectLayerGroupCommand = new RelayCommand(p => Select((p as LayerGroupRow)?.Refs), p => p is LayerGroupRow);
            SelectLayerCommand = new RelayCommand(p => Select(p is LayerItemRow x ? new[] { x.Ref } : null), p => p is LayerItemRow);
            SelectInventoryGroupCommand = new RelayCommand(p => Select((p as InventoryGroupRow)?.Refs), p => p is InventoryGroupRow);
            SelectInventoryItemCommand = new RelayCommand(p => Select(p is InventoryItemRow x ? new[] { x.Ref } : null), p => p is InventoryItemRow);
            SelectGenericCommand = new RelayCommand(p => Select(p is GenericRow x ? new[] { x.Ref } : null), p => p is GenericRow);
            SelectAllGenericCommand = new RelayCommand(_ => Select(GenericFindings.Select(g => g.Ref).Distinct().ToList()), _ => GenericFindings.Count > 0);
            PreviousElementCommand = new RelayCommand(_ => StepElement(-1), _ => LevelElementRows.Count > 0);
            NextElementCommand = new RelayCommand(_ => StepElement(1), _ => LevelElementRows.Count > 0);
            AllLevelElementsCommand = new RelayCommand(_ => SelectedLevelArticle = null, _ => SelectedLevelArticle != null);
            ShowElementCommand = new RelayCommand(_ => ShowCurrentElement(), _ => SelectedLevelElement != null);
            SelectLevelArticleCommand = new RelayCommand(p => Select((p as LevelArticleRow)?.Refs), p => p is LevelArticleRow);
            SelectLevelCommand = new RelayCommand(_ => Select(SelectedLevelBlock?.Refs), _ => SelectedLevelBlock != null && SelectedLevelBlock.Elements > 0);
            AddManualCommand = new RelayCommand(_ => ManualLines.Add(new ManualLineRow()));
            RemoveManualCommand = new RelayCommand(p => ManualLines.Remove(p as ManualLineRow), p => p is ManualLineRow);
            SaveManualCommand = new RelayCommand(_ => SaveProject(recompute: true), _ => !IsBusy);
            InitValidationCommands();
            InitPriceCommands();
            SaveSettingsCommand = new RelayCommand(_ => SaveSettings(), _ => !IsBusy);
            DashboardNavigateCommand = new RelayCommand(DashboardNavigate);
            DashboardLevelCommand = new RelayCommand(OpenDashboardLevel);
            DashboardPlayCommand = new RelayCommand(_ => Dashboard?.Scene?.TogglePlay());
            DashboardTourCommand = new RelayCommand(_ => Dashboard?.Scene?.ToggleTour());
            OpenBoqCommand = new RelayCommand(_ => { LotFilter = null; SelectedTab = BoqTab; });
            ChangedLineCommand = new RelayCommand(OpenChangedLine);
            ShowChartCommand = new RelayCommand(_ => host.RequestShowChart());
            SchedulesCommand = new RelayCommand(_ => host.RequestSchedules(), _ => !IsBusy && outcome?.Boq != null);
            DashboardSelectCommand = new RelayCommand(DashboardSelect, p => p != null && outcome?.Boq != null);
            ClearLotFilterCommand = new RelayCommand(_ => LotFilter = null, _ => !string.IsNullOrEmpty(LotFilter));
            ToggleBoardCommand = new RelayCommand(_ => ShowBoard = !ShowBoard);
            BoardZoneCommand = new RelayCommand(p => BoardZoneClick(p as DanCI.BOQ.Core.Dashboard.BoardHitZone));
            BoardZoneSelectCommand = new RelayCommand(p => BoardZoneSelect(p as DanCI.BOQ.Core.Dashboard.BoardHitZone));
            ShowSettingsCommand = new RelayCommand(_ => SelectedTab = SettingsTab);
            ColorizeCommand = new RelayCommand(p =>
            {
                var mode = p as string == "statut" ? DanCI.BOQ.Core.Dashboard.ColoringMode.Reliability
                         : p as string == "prix" ? DanCI.BOQ.Core.Dashboard.ColoringMode.Price
                         : p as string == "cout" ? DanCI.BOQ.Core.Dashboard.ColoringMode.Cost : DanCI.BOQ.Core.Dashboard.ColoringMode.Lot;
                host.RequestColorize(mode);
            }, _ => !IsBusy && outcome?.Boq != null);
            SelectNoPriceCommand = new RelayCommand(_ =>
            {
                // 0.230.0 : selectionne dans Revit tous les elements dont une ligne au moins n'a pas de prix (lecture seule).
                var refs = DanCI.BOQ.Core.Dashboard.ElementCosts.Build(outcome.Boq)
                    .Where(c => c.MissingPrice).Select(c => c.Ref).ToList();
                if (refs.Count == 0)
                {
                    Status = "Tous les éléments métrés ont un prix : rien à sélectionner.";
                    return;
                }
                host.RequestSelection(refs);
                Status = refs.Count + " élément(s) sans prix sélectionné(s) dans Revit.";
            }, _ => !IsBusy && outcome?.Boq != null);
        }

        // ------------------------------------------------------------ parametres du projet et tableau de bord

        /// <summary>Onglets : 0 Tableau de bord, 1 BOQ, ... , dernier Parametres du projet.</summary>
        public const int DashboardTab = 0;
        public const int BoqTab = 1;
        public const int LayersTab = 6;
        public const int LevelsTab = 7;
        public const int PlanningTab = 8;
        public const int TrackingTab = 9;
        public const int SituationsTab = 10;
        public const int SettingsTab = 11;
        public const int AmendmentsTab = 16;
        public const int SupplyTab = 18;
        public const int DiaryTab = 19;
        public const int ReservesTab = 20;
        public const int SubcontractsTab = 21;
        public const int MeetingsTab = 22;
        public const int SiteReportTab = 23;
        public const int DocumentsTab = 24;
        public const int TenderTab = 25;
        public const int RoomBookTab = 26;
        public const int BarScheduleTab = 27;
        public const int CarbonTab = 28;
        public const int HeatLossTab = 29;
        public const int SheetsTab = 30;

        private int selectedTab = BoqTab;

        public int SelectedTab
        {
            get => selectedTab;
            set
            {
                if (Set(ref selectedTab, value))
                {
                    Raise(nameof(PageGroup));
                    Raise(nameof(PageTitle));
                    Raise(nameof(PageHint));
                    Raise(nameof(PageAccent));
                    Raise(nameof(PageIcon));
                    Raise(nameof(PageStep));
                    Raise(nameof(HasPageStep));
                    Raise(nameof(PageStepText));
                    if (value == CashflowTab) RefreshCashflow();   // 0.134.0 : toujours a jour des clauses et du planning
                    if (value == SupplyTab) RefreshSupply();       // 0.135.0 : dates a jour du planning
                    if (value == DiaryTab) RefreshDiary();         // 0.136.0 : rappel du planning et des livraisons
                    if (value == ReservesTab) RefreshReserves();   // 0.137.0
                    if (value == SubcontractsTab) RefreshSubcontracts();   // 0.138.0
                    if (value == MeetingsTab) RefreshMeetings();           // 0.139.0
                    if (value == SiteReportTab) RefreshSiteReport();       // 0.141.0
                    if (value == DocumentsTab) RefreshDocuments();         // 0.143.0
                    if (value == TenderTab) RefreshTender();               // 0.168.0
                }
            }
        }

        /// <summary>
        /// Pages de la fenetre, dans l'ordre des onglets (index inchanges), rangees par etape du travail :
        /// maquette, metre, prix et devis, planning, chantier. Affichees dans le fil d'Ariane au-dessus de la page.
        /// </summary>
        private static readonly (string Group, string Title, string Hint, string Accent)[] Pages =
        {
            ("PILOTAGE", "Tableau de bord", "Le projet en un coup d'œil : montants, lots, prix à saisir et voyants d'alerte. Cliquez une tuile pour ouvrir le détail.", "#FF00E5FF"),
            ("ÉTAPE 2 · MÉTRÉ", "Bordereau des quantités (BOQ)", "Articles par niveau ou par lot ; double-clic sur une ligne pour voir ses éléments dans Revit.", "#FF21E6A1"),
            ("ÉTAPE 1 · MAQUETTE", "Audit et contrôle de la maquette", "À lire avant de chiffrer : erreurs, doublons, éléments génériques et note de la charte de modélisation.", "#FFFFC233"),
            ("ÉTAPE 2 · MÉTRÉ", "Forfaits", "Ouvrages non modélisés ajoutés au devis (installation de chantier, études…), avec leur justification.", "#FFB388FF"),
            ("ÉTAPE 3 · PRIX & DEVIS", "Validation du devis", "Circuit de visas (métré, prix, validation) et points à vérifier avant d'envoyer le devis.", "#FF4DA3FF"),
            ("ÉTAPE 1 · MAQUETTE", "Éléments exclus", "Ce qui n'est pas métré, et pourquoi : rien ne disparaît sans explication.", "#FFFF5CA8"),
            ("ÉTAPE 1 · MAQUETTE", "Matériaux du modèle", "Inventaire des matériaux, couches des éléments composites et éléments génériques à reclasser.", "#FF2DD4BF"),
            ("ÉTAPE 2 · MÉTRÉ", "Métré par niveau", "Chaque niveau avec sa cote, ses lots et ses éléments.", "#FFA3E635"),
            ("ÉTAPE 4 · PLANNING", "Planning des travaux et 4D", "Gantt du bas vers le haut, chemin critique, Studio 4D et export MS Project / Primavera P6.", "#FFFF7A59"),
            ("ÉTAPE 5 · CHANTIER", "Suivi de chantier", "Avancement réel élément par élément, retards et valeur acquise, vue 3D colorée.", "#FF3DDC84"),
            ("ÉTAPE 5 · CHANTIER", "Situations de travaux", "Montant à facturer à la date d'état, retenues et avances, historique des situations.", "#FF5CC8FF"),
            ("PROJET", "Paramètres du projet", "Identité, client, entreprise, TVA et devise, prix unitaires, réglages du métré, page de garde, licence.", "#FFFF8A00"),
            ("ÉTAPE 3 · PRIX & DEVIS", "Bordereau des prix unitaires (BPU)", "Prix des ouvrages présents dans le modèle, en chiffres et en lettres ; « À CHIFFRER » s'il manque.", "#FFFFD54F"),
            ("ÉTAPE 2 · MÉTRÉ", "BOQ descriptif", "Descriptions tirées des types Revit et composition réelle de chaque article.", "#FF9AD0FF"),
            ("ÉTAPE 3 · PRIX & DEVIS", "Temps unitaires de main-d'œuvre", "Heures-homme par unité et par article : la base des durées du planning.", "#FFFFB86B"),
            ("ÉTAPE 3 · PRIX & DEVIS", "Sous-détail des prix", "Déboursé sec (main-d'œuvre, matériaux, matériel), coefficient K et comparaison avec le PU.", "#FF8BE28B"),
            ("ÉTAPE 5 · CHANTIER", "Avenants", "Écarts entre la maquette actuelle et le marché signé, chiffrés aux prix du marché ; « prix à saisir » pour tout article nouveau.", "#FFFF6B9A"),
            ("ÉTAPE 5 · CHANTIER", "Trésorerie prévisionnelle", "Encaissements et dépenses du chantier mois par mois, à partir du planning, des clauses du marché et des avenants validés.", "#FF2DD4BF"),
            ("ÉTAPE 5 · CHANTIER", "Approvisionnements", "Quoi commander, combien et quand : articles du devis par tâche du planning, date de commande au plus tard selon VOS délais de livraison.", "#FFB388FF"),
            ("ÉTAPE 5 · CHANTIER", "Journal de chantier", "Une page par jour : météo, heures perdues, effectifs, travaux réalisés, livraisons, événements, visites ; visa de la page.", "#FFFFD54F"),
            ("ÉTAPE 5 · CHANTIER", "Réserves", "Défauts à corriger avant la réception : entreprise responsable, date limite, photos, éléments Revit ; levée puis acceptation ou refus.", "#FFFF5CA8"),
            ("ÉTAPE 5 · CHANTIER", "Sous-traitants", "Contrats, assurance et agrément, décomptes mensuels, paiements et retenues de garantie ; montants saisis par vous.", "#FF7C9CFF"),
            ("ÉTAPE 5 · CHANTIER", "Risques et réunions", "Comptes rendus de réunion, actions à suivre (responsable, échéance, retard) et registre des risques noté probabilité × gravité.", "#FFFF9F43"),
            ("ÉTAPE 5 · CHANTIER", "Rapport de chantier", "Le point d'une période en un PDF : planning, journal, approvisionnements, réserves, sous-traitants, réunions et risques — relus dans les onglets, rien d'inventé.", "#FF5CC8FF"),
            ("ÉTAPE 5 · CHANTIER", "Plans et documents", "Registre des plans, notes de calcul et fiches techniques : indices successifs, visas (VSO, VAO, refus) et visas en retard selon VOTRE délai.", "#FF7CE0C3"),
            ("ÉTAPE 3 · PRIX & DEVIS", "Appel d'offres", "Marché public ou réglementé : préparer le dossier (DAO, BPU et DQE à prix vides) ou répondre avec une offre chiffrée aux prix du BOQ.", "#FFE0B04D"),
            ("ÉTAPE 2 · MÉTRÉ", "Carnet des pièces", "Chaque pièce Revit : surfaces, hauteur, finitions saisies et ouvrages métrés ; totaux par niveau et par finition. Double-clic : la pièce dans Revit.", "#FF7CE0C3"),
            ("ÉTAPE 2 · MÉTRÉ", "Ferraillage", "Nomenclature d'aciers façonnés des armatures modélisées : repère, forme, Ø, nombre, longueurs, masse ; récap par diamètre, commande en barres de 12 m, ratios réels.", "#FFFF9F43"),
            ("ÉTAPE 3 · PRIX & DEVIS", "Bilan carbone", "Carbone des matériaux (A1-A3) : quantités du BOQ × facteurs ICE ou vos FDES ; total, par m², par lot, par niveau, postes les plus émetteurs.", "#FF21E6A1"),
            ("ÉTAPE 3 · PRIX & DEVIS", "Déperditions", "Pertes de chaleur de l'enveloppe lue dans la maquette : U × surface des murs, toitures, planchers bas, fenêtres et portes ; W/K, kWh/an avec les degrés-jours de votre site.", "#FFFF7A59"),
            ("ÉTAPE 1 · MAQUETTE", "Mise en feuille", "Plans, coupes, élévations et vue 3D placés sur des feuilles Revit, à l'échelle et centrés, avec le cartouche DanCI : projet, maître d'ouvrage, bureau d'études et leurs logos.", "#FF5CC8FF"),
        };

        private (string Group, string Title, string Hint, string Accent) Page =>
            selectedTab >= 0 && selectedTab < Pages.Length ? Pages[selectedTab] : (string.Empty, string.Empty, string.Empty, "#FF00E5FF");

        public string PageGroup => Page.Group;
        public string PageTitle => Page.Title;
        public string PageHint => Page.Hint;
        public string PageAccent => Page.Accent;

        private static readonly System.Windows.Media.Geometry[] PageIcons =
        {
            NavIcons.Dashboard, NavIcons.Boq, NavIcons.Audit, NavIcons.Lumpsum, NavIcons.Validation, NavIcons.Excluded, NavIcons.Materials, NavIcons.Levels,
            NavIcons.Planning, NavIcons.Tracking, NavIcons.Situations, NavIcons.Settings, NavIcons.Prices, NavIcons.Descriptive, NavIcons.Times, NavIcons.SubDetail, NavIcons.Amendments, NavIcons.Cashflow, NavIcons.Supply, NavIcons.Diary, NavIcons.Reserves, NavIcons.Subcontracts, NavIcons.Meetings, NavIcons.SiteReport, NavIcons.Documents, NavIcons.Tender, NavIcons.Rooms, NavIcons.Rebar, NavIcons.Carbon, NavIcons.HeatLoss, NavIcons.Sheets
        };

        private static readonly int[] PageSteps = { 0, 2, 1, 2, 3, 1, 1, 2, 4, 5, 5, 0, 3, 2, 3, 3, 5, 5, 5, 5, 5, 5, 5, 5, 5, 3, 2, 2, 3, 3, 1 };

        /// <summary>Etape du travail de la page affichee : 1 maquette ... 5 chantier ; 0 pour le pilotage et le projet.</summary>
        public int PageStep => selectedTab >= 0 && selectedTab < PageSteps.Length ? PageSteps[selectedTab] : 0;

        public bool HasPageStep => PageStep > 0;

        public string PageStepText => PageStep > 0 ? "ÉTAPE " + PageStep + " SUR 5" : string.Empty;

        /// <summary>Icone de la page affichee (fil d'Ariane), la meme que dans la navigation.</summary>
        public System.Windows.Media.Geometry PageIcon => selectedTab >= 0 && selectedTab < PageIcons.Length ? PageIcons[selectedTab] : NavIcons.Dashboard;

        public SettingsViewModel Settings { get; } = new SettingsViewModel();

        private AmendmentsViewModel amendments;

        /// <summary>Onglet « Avenants » (0.132.0) : écarts avec le marché signé.</summary>
        public AmendmentsViewModel Amendments => amendments ?? (amendments = new AmendmentsViewModel(Select, host.RequestAmendmentExport));

        private SupplyViewModel supply;

        /// <summary>Onglet « Approvisionnements » (0.135.0).</summary>
        public SupplyViewModel Supply => supply ?? (supply = new SupplyViewModel(Select, host.RequestSupplyExport));

        private ReservesViewModel reserves;

        /// <summary>Onglet « Reserves » (0.137.0).</summary>
        public ReservesViewModel Reserves => reserves ?? (reserves = new ReservesViewModel(Select, host.RequestSelectionForTracking, host.RequestReserveExport));

        private void RefreshReserves()
        {
            try
            {
                IEnumerable<string> lots = outcome?.Boq?.Lots.Where(l => l.Code != "NC").Select(l => l.Code + " · " + l.Designation);
                Reserves.Refresh(ProjectFilePath, ProjectIdentity?.Name ?? outcome?.DocumentTitle, WorkPlan?.Levels, lots);
            }
            catch (Exception ex) { DanCI.BOQ.Core.Diagnostics.BoqLog.Error("Réserves non chargées.", ex); }
        }

        private MeetingsRisksViewModel meetings;

        /// <summary>Onglet « Risques et réunions » (0.139.0).</summary>
        public MeetingsRisksViewModel Meetings => meetings ?? (meetings = new MeetingsRisksViewModel(host.RequestMeetingRiskExport));

        private void RefreshMeetings()
        {
            try
            {
                IEnumerable<string> lots = outcome?.Boq?.Lots.Where(l => l.Code != "NC").Select(l => l.Code + " · " + l.Designation);
                Meetings.Refresh(ProjectFilePath, ProjectIdentity?.Name ?? outcome?.DocumentTitle, outcome?.Boq?.Currency.ToString(), lots);
            }
            catch (Exception ex) { DanCI.BOQ.Core.Diagnostics.BoqLog.Error("Risques et réunions non chargés.", ex); }
        }

        /// <summary>Journal de chantier relu (lecture seule) pour la meteo du tableau de bord ; null si absent ou illisible.</summary>
        private DanCI.BOQ.Core.Planning.SiteDiary LoadDiaryForWeather()
        {
            try
            {
                if (string.IsNullOrEmpty(ProjectFilePath)) return null;
                string p = DanCI.BOQ.Core.Planning.SiteDiaryStore.PathFor(ProjectFilePath);
                return System.IO.File.Exists(p) ? DanCI.BOQ.Core.Planning.SiteDiaryStore.Load(p, new List<BoqIssue>()) : null;
            }
            catch (Exception ex)
            {
                DanCI.BOQ.Core.Diagnostics.BoqLog.Warn("Météo du tableau de bord : journal non relu : " + ex.Message);
                return null;
            }
        }

        private DocumentsViewModel documents;

        /// <summary>Onglet « Plans et documents » (0.143.0).</summary>
        public DocumentsViewModel Documents => documents ?? (documents = new DocumentsViewModel(host.RequestDocumentExport));

        private void RefreshDocuments()
        {
            try
            {
                IEnumerable<string> lots = outcome?.Boq?.Lots.Where(l => l.Code != "NC").Select(l => l.Code + " · " + l.Designation);
                Documents.Refresh(ProjectFilePath, ProjectIdentity?.Name ?? outcome?.DocumentTitle, lots, WorkPlan?.Levels);
            }
            catch (Exception ex) { DanCI.BOQ.Core.Diagnostics.BoqLog.Error("Registre des documents non chargé.", ex); }
        }

        private RoomBookViewModel roomBook;

        /// <summary>Onglet « Carnet des pièces » (0.223.0), inspiré de Roombook.</summary>
        public RoomBookViewModel RoomBook => roomBook ?? (roomBook = new RoomBookViewModel(style =>
        {
            Status = style ? "Écriture du Roombook…" : "Écriture du carnet des pièces…";
            host.RequestRoomBookExport(style);
        }, Select));

        private BarScheduleViewModel barSchedule;

        /// <summary>Onglet « Ferraillage » (0.228.0) : nomenclature d'aciers faconnes des armatures modelisees.</summary>
        public BarScheduleViewModel BarSchedule => barSchedule ?? (barSchedule = new BarScheduleViewModel(() =>
        {
            Status = "Écriture du ferraillage…";
            host.RequestBarScheduleExport();
        }, Select));

        private CarbonViewModel carbon;

        /// <summary>Onglet « Bilan carbone » (0.231.0), rempli par l'hote apres l'analyse.</summary>
        public CarbonViewModel Carbon => carbon ?? (carbon = new CarbonViewModel(() =>
        {
            Status = "Écriture du bilan carbone…";
            host.RequestCarbonExport();
        }, host.RequestCarbonFactors, () =>
        {
            Status = "Relecture des facteurs carbone…";
            host.RequestCarbonReload();
        }, host.RequestColorizeCarbon, Select, () =>
        {
            Status = "Écriture de l'énergie grise…";
            host.RequestEnergyExport();
        }, host.RequestColorizeEnergy));

        private HeatLossViewModel heatLoss;

        /// <summary>Onglet « Déperditions » (0.244.0), rempli par l'hote apres l'analyse.</summary>
        public HeatLossViewModel HeatLoss => heatLoss ?? (heatLoss = new HeatLossViewModel(() =>
        {
            Status = "Écriture des déperditions…";
            host.RequestHeatLossExport();
        }, host.RequestUValues, () =>
        {
            Status = "Relecture des coefficients U et du climat…";
            host.RequestHeatLossReload();
        }, host.RequestColorizeHeatLoss, Select));

        private SheetsViewModel sheets;

        /// <summary>Onglet « Mise en feuille » (0.247.0).</summary>
        public SheetsViewModel Sheets => sheets ?? (sheets = new SheetsViewModel(SheetInfo, (o, i) =>
        {
            Status = "Mise en feuille en cours…";
            host.RequestCreateSheets(o, i);
        }, (i, o) =>
        {
            Status = "Mise à jour des cartouches…";
            host.RequestUpdateTitleBlocks(i, o);
        }));

        /// <summary>Identite du projet + fiche entreprise + fiche client, telles que saisies dans Parametres.</summary>
        private ProjectInfo SheetInfo()
        {
            ProjectInfo i = Settings.MergedInfo();
            i.Company = Settings.Company.Build();
            i.ClientParty = Settings.ClientParty.Build();
            return i;
        }

        private TenderViewModel tender;

        /// <summary>Onglet « Appel d'offres » (0.168.0).</summary>
        public TenderViewModel Tender => tender ?? (tender = new TenderViewModel(host.RequestTenderExport));

        private void RefreshTender()
        {
            try { Tender.Refresh(ProjectFilePath, ProjectIdentity?.Name ?? outcome?.DocumentTitle, outcome?.Boq, ProjectIdentity); }
            catch (Exception ex) { DanCI.BOQ.Core.Diagnostics.BoqLog.Error("Appel d'offres non chargé.", ex); }
        }

        private SiteReportViewModel siteReport;

        /// <summary>Onglet « Rapport de chantier » (0.141.0) : lecture seule des autres onglets.</summary>
        public SiteReportViewModel SiteReport => siteReport ?? (siteReport = new SiteReportViewModel(host.RequestSiteReportExport));

        private void RefreshSiteReport()
        {
            try { SiteReport.Refresh(ProjectFilePath, ProjectIdentity?.Name ?? outcome?.DocumentTitle, outcome?.Boq?.Currency.ToString(), WorkPlan); }
            catch (Exception ex) { DanCI.BOQ.Core.Diagnostics.BoqLog.Error("Rapport de chantier non chargé.", ex); }
        }

        private SubcontractsViewModel subcontracts;

        /// <summary>Onglet « Sous-traitants » (0.138.0).</summary>
        public SubcontractsViewModel Subcontracts => subcontracts ?? (subcontracts = new SubcontractsViewModel(host.RequestSubcontractExport, SubcontractContext));

        private void RefreshSubcontracts()
        {
            try
            {
                IEnumerable<string> lots = outcome?.Boq?.Lots.Where(l => l.Code != "NC").Select(l => l.Code + " · " + l.Designation);
                Subcontracts.Refresh(ProjectFilePath, ProjectIdentity?.Name ?? outcome?.DocumentTitle, outcome?.Boq?.Currency.ToString(), lots);
            }
            catch (Exception ex) { DanCI.BOQ.Core.Diagnostics.BoqLog.Error("Sous-traitants non chargés.", ex); }
        }

        /// <summary>Rappel en lecture seule : planning et avancement saisi des lots confies, reserves non closes de l'entreprise.</summary>
        private string SubcontractContext(DanCI.BOQ.Core.Contract.Subcontract c)
        {
            var lines = new List<string>();
            var tasks = WorkPlan?.Tasks.Where(t => c.Lots.Any(l => string.Equals(l, t.Lot, StringComparison.OrdinalIgnoreCase))).ToList();
            if (c.Lots.Count == 0) lines.Add("Aucun lot du devis confié : ajoutez-en pour voir le planning et l'avancement.");
            else if (tasks == null || tasks.Count == 0) lines.Add("Planning : aucune tâche pour les lots " + string.Join(", ", c.Lots) + ".");
            else
            {
                lines.Add("Planning des lots " + string.Join(", ", c.Lots) + " : du " + tasks.Min(t => t.Start).ToString("dd/MM/yyyy", Fr) + " au " +
                          tasks.Max(t => t.Finish).ToString("dd/MM/yyyy", Fr) + " (" + tasks.Count + " tâche(s)).");
                var withProgress = tasks.Where(t => t.ActualPercent.HasValue).ToList();
                decimal weight = withProgress.Sum(t => t.Amount);
                if (withProgress.Count == 0) lines.Add("Avancement réel : non saisi dans le planning.");
                else
                {
                    double pct = weight > 0m ? (double)withProgress.Sum(t => t.Amount * (decimal)t.ActualPercent.Value) / (double)weight : withProgress.Average(t => t.ActualPercent.Value);
                    lines.Add("Avancement réel saisi : " + pct.ToString("0", Fr) + " % (" + withProgress.Count + "/" + tasks.Count + " tâche(s) renseignée(s)) — à comparer au % des décomptes.");
                }
            }
            int open = reserves?.OpenFor(c.Company) ?? -1;
            if (open >= 0) lines.Add("Réserves non closes de l'entreprise : " + open + ".");
            return string.Join(Environment.NewLine, lines);
        }

        private SiteDiaryViewModel diary;

        /// <summary>Onglet « Journal de chantier » (0.136.0).</summary>
        public SiteDiaryViewModel Diary => diary ?? (diary = new SiteDiaryViewModel(host.RequestDiaryExport, d => Supply.DeliveredOn(d)));

        private void RefreshDiary()
        {
            try { Diary.Refresh(WorkPlan, ProjectFilePath, ProjectIdentity?.Name ?? outcome?.DocumentTitle); }
            catch (Exception ex) { DanCI.BOQ.Core.Diagnostics.BoqLog.Error("Journal de chantier non chargé.", ex); }
        }

        private void RefreshSupply()
        {
            try { Supply.Refresh(WorkPlan, ProjectFilePath, ProjectIdentity?.Name ?? outcome?.DocumentTitle); }
            catch (Exception ex) { DanCI.BOQ.Core.Diagnostics.BoqLog.Error("Approvisionnements non calculés.", ex); }
        }

        private DashboardViewModel dashboard = DashboardViewModel.Empty;

        private System.Windows.Media.ImageSource dashboardImage;

        /// <summary>Planche dessinee du tableau de bord (null : tableau de bord simple en repli).</summary>
        public System.Windows.Media.ImageSource DashboardImage
        {
            get => dashboardImage;
            private set
            {
                if (Set(ref dashboardImage, value)) Raise(nameof(HasDashboardImage));
            }
        }

        private DanCI.BOQ.Core.Dashboard.BuildingModel3D dashboardModel;

        /// <summary>Vrai batiment (formes 3D de la maquette) ; null = dessin des niveaux en repli.</summary>
        public DanCI.BOQ.Core.Dashboard.BuildingModel3D DashboardModel => dashboardModel;
        public bool HasDashboardModel => dashboardModel != null;
        public bool NoDashboardModel => dashboardModel == null;
        public string DashboardModelText => dashboardModel == null ? string.Empty
            : dashboardModel.ElementCount.ToString("N0", System.Globalization.CultureInfo.GetCultureInfo("fr-FR")) + " éléments de la maquette"
              + (string.IsNullOrEmpty(dashboardModel.Note) ? string.Empty : "  ⓘ");

        /// <summary>Ce que montre le batiment et ce qu'il ne montre pas (infobulle) (0.140.0).</summary>
        public string DashboardModelNote => dashboardModel?.Note;

        public void SetDashboardModel(DanCI.BOQ.Core.Dashboard.BuildingModel3D model)
        {
            dashboardModel = model;
            Raise(nameof(DashboardModel));
            Raise(nameof(HasDashboardModel));
            Raise(nameof(NoDashboardModel));
            Raise(nameof(DashboardModelText));
            Raise(nameof(DashboardModelNote));
        }

        public bool HasDashboardImage => dashboardImage != null;
        public bool HasNoDashboardImage => dashboardImage == null;

        // ------------------------------------------------------------ tableau de bord interactif
        private bool showBoard;

        /// <summary>Faux (defaut) : tableau de bord interactif ; vrai : planche dessinee (apercu du PDF).</summary>
        public bool ShowBoard
        {
            get => showBoard;
            set
            {
                if (Set(ref showBoard, value))
                {
                    Raise(nameof(ShowBoardView));
                    Raise(nameof(ShowInteractiveView));
                    Raise(nameof(BoardToggleLabel));
                }
            }
        }

        public bool ShowBoardView => showBoard && dashboardImage != null;
        public bool ShowInteractiveView => !ShowBoardView;
        public string BoardToggleLabel => showBoard ? "◧ Tableau de bord interactif" : "▣ Planche (aperçu du PDF)";

        public ICommand DashboardNavigateCommand { get; }
        public ICommand DashboardLevelCommand { get; }
        public ICommand DashboardPlayCommand { get; }
        public ICommand DashboardTourCommand { get; }
        public ICommand OpenBoqCommand { get; }
        public ICommand ChangedLineCommand { get; }
        public ICommand DashboardSelectCommand { get; }
        public ICommand ClearLotFilterCommand { get; }
        public ICommand ToggleBoardCommand { get; }

        private string lotFilter;

        /// <summary>Lot affiche seul dans l'onglet BOQ (clic sur un lot du tableau de bord) ; null = tous.</summary>
        public string LotFilter
        {
            get => lotFilter;
            set
            {
                if (Set(ref lotFilter, value))
                {
                    LinesView.Refresh();
                    Raise(nameof(LotFilterText));
                    Raise(nameof(HasLotFilter));
                    UpdateExcavations3D();
                }
            }
        }

        public bool HasLotFilter => !string.IsNullOrEmpty(lotFilter);

        // ------------------------------------------------------------ fouilles dessinees en 3D
        private bool showExcavations3D = true;
        private string excavationSignature = string.Empty;

        /// <summary>Dessine en 3D les fouilles du lot filtre (01) ou de la ligne choisie (affichage seulement).</summary>
        public bool ShowExcavations3D
        {
            get => showExcavations3D;
            set
            {
                if (Set(ref showExcavations3D, value)) UpdateExcavations3D(force: true);
            }
        }

        /// <summary>Fouilles a dessiner : celles de la ligne choisie si c'est une ligne de fouilles, sinon celles du lot 01 filtre.</summary>
        public List<ElementQuantity> ExcavationsToShow()
        {
            if (!showExcavations3D || outcome?.Boq == null) return new List<ElementQuantity>();
            bool IsPit(ElementQuantity q) => q.Kind == QuantityKinds.Excavation && q.Parameters != null && q.Parameters.ContainsKey(Excavation3D.Parameter);
            List<ElementQuantity> fromLine = SelectedLine?.Line.Contributions.Select(c => c.Element).Where(IsPit).ToList() ?? new List<ElementQuantity>();
            if (fromLine.Count > 0) return fromLine;
            if (lotFilter == "01")
            {
                return outcome.Boq.AllLines.Where(l => l.LotCode == "01").SelectMany(l => l.Contributions).Select(c => c.Element).Where(IsPit).ToList();
            }
            return new List<ElementQuantity>();
        }

        private void UpdateExcavations3D(bool force = false)
        {
            List<ElementQuantity> list = ExcavationsToShow();
            string signature = string.Join(",", list.Select(q => q.SourceDocument + ":" + q.ElementId + ":" + q.MethodCode));
            if (!force && signature == excavationSignature) return;
            excavationSignature = signature;
            host.RequestExcavation3D(list);
        }
        public string LotFilterText => HasLotFilter ? "Filtre : lot " + lotFilter + " seulement" : string.Empty;

        public const int SettingsIdentitySubTab = 0;
        public const int SettingsEstimateSubTab = 4;
        public const int SettingsPricesSubTab = 5;

        private int settingsSubTab;

        public int SettingsSubTab
        {
            get => settingsSubTab;
            set => Set(ref settingsSubTab, value);
        }

        /// <summary>Clic sur un element du tableau de bord : ouvre l'endroit ou lire ou corriger.</summary>
        private void DashboardNavigate(object p)
        {
            switch (p)
            {
                case LotBar lot:
                    LotFilter = lot.Code;
                    SelectedTab = BoqTab;
                    Status = "BOQ filtré sur le lot " + lot.Code + ". Effacez le filtre pour revoir tous les lots.";
                    return;
                case ParetoRow article:
                    LotFilter = null;
                    SelectedTab = BoqTab;
                    SelectedLine = Lines.FirstOrDefault(l => l.Code == article.Code);
                    Status = "Article " + article.Code + " : détail du métré ci-dessous ; double-clic pour le voir dans Revit.";
                    return;
                case OriginSegment origin:
                    Navigate(origin.Target);
                    return;
                case MissingPriceRow missing:
                    SelectedTab = SettingsTab;
                    SettingsSubTab = SettingsPricesSubTab;
                    Settings.OnlyMissing = false;
                    Settings.PriceFilter = missing.Code;
                    Status = "Prix unitaires : saisissez le prix de l'article " + missing.Code + ", puis enregistrez.";
                    return;
                case SignalRow signal:
                    Navigate(signal.Target);
                    return;
                case KpiTile tile:
                    Navigate(tile.Target);
                    return;
            }
        }

        private ChangesViewModel changes = ChangesViewModel.Empty;

        /// <summary>« Ce qui a changé » depuis la précédente analyse différente (0.122.0).</summary>
        public ChangesViewModel Changes
        {
            get => changes;
            private set => Set(ref changes, value ?? ChangesViewModel.Empty);
        }

        public void SetChanges(ChangesViewModel value) => Changes = value;

        /// <summary>Clic sur une ligne de « Ce qui a changé » : le BOQ s'ouvre sur cet article.</summary>
        private void OpenChangedLine(object p)
        {
            if (!(p is ChangeRow row)) return;
            if (!row.InBoq)
            {
                Status = "Article " + row.Code + " : il n'existe plus dans le devis (ligne supprimée depuis l'analyse précédente).";
                return;
            }
            LotFilter = null;
            SelectedTab = BoqTab;
            SelectedLine = Lines.FirstOrDefault(l => l.Code == row.Code);
            Status = "Article " + row.Code + " : " + (row.Cause ?? "changement").ToLowerInvariant() + " (avant " + row.Before + ", maintenant " + row.After + ").";
        }

        /// <summary>Clic sur un etage du batiment eclate : ouvre l'onglet Niveaux sur ce niveau.</summary>
        private void OpenDashboardLevel(object p)
        {
            string level = p as string;
            if (string.IsNullOrEmpty(level)) return;
            SelectedTab = LevelsTab;
            LevelBlockRow row = LevelBlocks.FirstOrDefault(b => b.Name == level);
            if (row != null) SelectedLevelBlock = row;
        }

                private void Navigate(string target)
        {
            switch (target)
            {
                case "prix":
                    SelectedTab = SettingsTab;
                    SettingsSubTab = SettingsPricesSubTab;
                    Settings.PriceFilter = null;
                    Settings.OnlyMissing = true;
                    Status = "Prix unitaires : seuls les articles sans prix sont affichés.";
                    break;
                case "audit":
                    SelectedTab = 2;
                    break;
                case "forfaits":
                    SelectedTab = 3;
                    break;
                case "nc":
                    LotFilter = "NC";
                    SelectedTab = BoqTab;
                    break;
                case "devis":
                    SelectedTab = SettingsTab;
                    SettingsSubTab = SettingsEstimateSubTab;
                    break;
                case "identite":
                    SelectedTab = SettingsTab;
                    SettingsSubTab = SettingsIdentitySubTab;
                    break;
                default:
                    LotFilter = null;
                    SelectedTab = BoqTab;
                    break;
            }
        }

        /// <summary>Bouton ⊙ du tableau de bord : selectionne et zoome les elements dans Revit.</summary>
        private void DashboardSelect(object p)
        {
            IEnumerable<BoqLine> lines = Lines.Select(l => l.Line);
            List<ElementRef> refs;
            switch (p)
            {
                case LotBar lot:
                    refs = lines.Where(l => l.LotCode == lot.Code).SelectMany(l => l.ElementRefs).Distinct().ToList();
                    break;
                case ParetoRow article:
                    refs = lines.Where(l => l.Code == article.Code).SelectMany(l => l.ElementRefs).Distinct().ToList();
                    break;
                case KeyQuantityRow quantity:
                    refs = lines.SelectMany(l => l.Contributions).Where(c => c.Element.Kind == quantity.Kind)
                                .Select(c => ElementRef.Of(c.Element)).Distinct().ToList();
                    break;
                default:
                    return;
            }
            Select(refs);
        }

        // ------------------------------------------------------------ planche manipulable
        /// <summary>Zones cliquables posees sur la planche (coordonnees 1600 × 1000).</summary>
        public System.Collections.ObjectModel.ObservableCollection<DanCI.BOQ.Core.Dashboard.BoardHitZone> BoardZones { get; } =
            new System.Collections.ObjectModel.ObservableCollection<DanCI.BOQ.Core.Dashboard.BoardHitZone>();

        public ICommand BoardZoneCommand { get; }
        public ICommand BoardZoneSelectCommand { get; }

        /// <summary>Clic sur la planche : ouvre l'endroit ou lire ou corriger ce qui a ete clique.</summary>
        private void BoardZoneClick(DanCI.BOQ.Core.Dashboard.BoardHitZone zone)
        {
            string a = zone?.Action;
            if (string.IsNullOrEmpty(a)) return;
            if (a.StartsWith("lot:", StringComparison.Ordinal))
            {
                LotFilter = a.Substring(4);
                SelectedTab = BoqTab;
                Status = "BOQ filtré sur le lot " + LotFilter + " (clic sur la planche). Effacez le filtre pour revoir tous les lots.";
            }
            else if (a.StartsWith("article:", StringComparison.Ordinal))
            {
                string code = a.Substring(8);
                LotFilter = null;
                SelectedTab = BoqTab;
                SelectedLine = Lines.FirstOrDefault(l => l.Code == code);
                Status = "Article " + code + " : détail du métré ci-dessous ; double-clic pour le voir dans Revit.";
            }
            else if (a.StartsWith("qty:", StringComparison.Ordinal))
            {
                BoardZoneSelect(zone);
            }
            else
            {
                Navigate(a);
            }
        }

        /// <summary>Clic droit sur la planche : selectionne et zoome les elements correspondants dans Revit.</summary>
        private void BoardZoneSelect(DanCI.BOQ.Core.Dashboard.BoardHitZone zone)
        {
            string a = zone?.Action;
            if (string.IsNullOrEmpty(a) || !zone.CanSelect) return;
            IEnumerable<BoqLine> lines = Lines.Select(l => l.Line);
            List<ElementRef> refs;
            if (a.StartsWith("lot:", StringComparison.Ordinal))
            {
                string code = a.Substring(4);
                refs = lines.Where(l => l.LotCode == code).SelectMany(l => l.ElementRefs).Distinct().ToList();
            }
            else if (a.StartsWith("article:", StringComparison.Ordinal))
            {
                string code = a.Substring(8);
                refs = lines.Where(l => l.Code == code).SelectMany(l => l.ElementRefs).Distinct().ToList();
            }
            else if (a.StartsWith("qty:", StringComparison.Ordinal))
            {
                string kind = a.Substring(4);
                refs = lines.SelectMany(l => l.Contributions).Where(c => c.Element.Kind == kind)
                            .Select(c => ElementRef.Of(c.Element)).Distinct().ToList();
            }
            else
            {
                return;
            }
            Select(refs);
        }

        /// <summary>Affiche la planche (PNG) rendue par l'hote ; null = repli sur le tableau de bord simple.</summary>
        public void SetDashboardImage(byte[] png, IEnumerable<DanCI.BOQ.Core.Dashboard.BoardHitZone> zones = null)
        {
            BoardZones.Clear();
            if (png != null && png.Length > 0 && zones != null)
            {
                foreach (var z in zones) BoardZones.Add(z);
            }
            if (png == null || png.Length == 0)
            {
                DashboardImage = null;
                Raise(nameof(HasNoDashboardImage));
                Raise(nameof(ShowBoardView));
                Raise(nameof(ShowInteractiveView));
                return;
            }
            var bmp = new System.Windows.Media.Imaging.BitmapImage();
            using (var ms = new System.IO.MemoryStream(png))
            {
                bmp.BeginInit();
                bmp.CacheOption = System.Windows.Media.Imaging.BitmapCacheOption.OnLoad;
                bmp.StreamSource = ms;
                bmp.EndInit();
            }
            bmp.Freeze();
            DashboardImage = bmp;
            Raise(nameof(HasNoDashboardImage));
            Raise(nameof(ShowBoardView));
            Raise(nameof(ShowInteractiveView));
        }

        /// <summary>
        /// Bande defilante du tableau de bord : les informations essentielles du projet, tirees de la derniere
        /// analyse (aucune valeur inventee). La liste est doublee pour un defilement sans couture.
        /// </summary>
        public List<TickerItem> TickerLoop { get; private set; } = new List<TickerItem>();

        public bool HasTicker => TickerLoop.Count > 0;

        private void BuildTicker(AnalysisOutcome result)
        {
            var items = new List<TickerItem>();
            var d = Dashboard;
            if (d != null && d.HasData)
            {
                var fr = System.Globalization.CultureInfo.GetCultureInfo("fr-FR");
                if (!string.IsNullOrWhiteSpace(d.Title)) items.Add(new TickerItem { Label = "PROJET", Value = d.Title, Color = "#FFE6F1FF" });
                items.Add(new TickerItem { Label = "NOTE DE SANTÉ", Value = d.ScoreText, Color = d.ScoreColor });
                foreach (KpiTile t in d.Tiles.Where(t => !string.IsNullOrWhiteSpace(t.Value) && t.Value != "—"))
                    items.Add(new TickerItem { Label = (t.Label ?? string.Empty).ToUpper(fr), Value = t.Value, Color = t.Color ?? Neon.Cyan });
                if (d.HasDonut) items.Add(new TickerItem { Label = "LOTS CHIFFRÉS", Value = d.DonutCenterValue, Color = Neon.Cyan });
                foreach (LotBar l in d.Lots.Take(3))
                    items.Add(new TickerItem { Label = "LOT " + l.Code, Value = l.Designation + " · " + l.Share, Color = l.Color ?? Neon.Cyan });
                foreach (KeyQuantityRow k in d.KeyQuantities.Where(k => !string.IsNullOrWhiteSpace(k.Value)).Take(6))
                    items.Add(new TickerItem { Label = (k.Label ?? string.Empty).ToUpper(fr), Value = k.Value, Color = "#FF9AD0FF" });
                if (WorkPlan != null && WorkPlan.Tasks.Count > 0)
                    items.Add(new TickerItem
                    {
                        Label = "PLANNING",
                        Value = WorkPlan.TotalDays + " j ouvrés · du " + WorkPlan.StartDate.ToString("dd/MM/yyyy", fr) + " au " + WorkPlan.FinishDate.ToString("dd/MM/yyyy", fr),
                        Color = "#FFFF7A59"
                    });
                // 0.133.0 : marche actualise par les avenants valides (rien si aucun marche de reference).
                if (amendments != null && amendments.HasBaseline && amendments.UpdatedText != "—")
                    items.Add(new TickerItem { Label = "MARCHÉ ACTUALISÉ", Value = amendments.UpdatedText + " HT · avenants " + amendments.ValidatedText, Color = "#FFFF6B9A" });
                foreach (SignalRow sgl in d.Signals.Take(3))
                    items.Add(new TickerItem { Label = "⚠ VOYANT", Value = sgl.Title, Color = sgl.Color ?? Neon.Yellow });
                items.Add(new TickerItem { Label = "ANALYSE", Value = DateTime.Now.ToString("dd/MM/yyyy à HH:mm", fr) + " · " + (result?.Quantities?.Count ?? 0).ToString("N0", fr) + " quantités", Color = Neon.Muted });
            }
            TickerLoop = items.Count == 0 ? new List<TickerItem>() : items.Concat(items).ToList();
            Raise(nameof(TickerLoop));
            Raise(nameof(HasTicker));
        }

        public DashboardViewModel Dashboard
        {
            get => dashboard;
            private set => Set(ref dashboard, value);
        }

        // Derniers parametres ENREGISTRES : ce sont eux qui servent au calcul et a l'export
        // (une saisie en cours, non enregistree, ne change jamais un devis en silence).
        private ProjectDetails savedDetails;
        private ProjectEstimate savedEstimate;
        private CoverSettings savedCover;
        private PartyInfo savedClient;
        private PartyInfo savedCompany;
        private DanCI.BOQ.Core.Planning.ProjectSchedule savedSchedule;
        private DanCI.BOQ.Core.Extraction.ProjectExtraction savedExtraction;

        /// <summary>Reglages du metre enregistres ; null = ceux de l'installation.</summary>
        public DanCI.BOQ.Core.Extraction.ProjectExtraction ProjectExtraction => savedExtraction;

        /// <summary>Reglages du metre modifies depuis la derniere analyse : une nouvelle analyse est necessaire.</summary>
        public bool ExtractionChangedSinceAnalysis { get; private set; }

        /// <summary>Echeancier enregistre ; null = pas d'echeancier dans les exports.</summary>
        public DanCI.BOQ.Core.Planning.ProjectSchedule ProjectSchedule => savedSchedule;

        /// <summary>Devise, TVA, majorations du projet ; null = reglages de l'installation.</summary>
        public ProjectEstimate ProjectEstimate => savedEstimate;

        /// <summary>Identite du projet : saisie enregistree, a defaut Informations sur le projet de Revit.</summary>
        public ProjectInfo ProjectIdentity => DanCI.BOQ.Core.Model.ProjectIdentity.Build(Settings.Revit, savedDetails,
            savedClient?.Resolve(ProjectFilePath), savedCompany);

        /// <summary>Page de garde enregistree, chemins absolus.</summary>
        public CoverSettings ProjectCover => savedCover?.Resolve(ProjectFilePath) ?? new CoverSettings();

        public ICommand SaveSettingsCommand { get; }
        public ICommand ShowSettingsCommand { get; }
        public ICommand ColorizeCommand { get; }

        /// <summary>Selectionne dans Revit les elements sans prix (0.230.0).</summary>
        public ICommand SelectNoPriceCommand { get; }

        /// <summary>Panneau « Diagramme du métré » ancre dans Revit, a cote de la vue 3D.</summary>
        public ICommand ShowChartCommand { get; }

        /// <summary>BOQ dans les nomenclatures du projet Revit.</summary>
        public ICommand SchedulesCommand { get; }

        /// <summary>Contexte des parametres (a l'ouverture de la fenetre).</summary>
        public void SetSettingsContext(ProjectFile project, ProjectInfo revitInfo, DanCI.BOQ.Core.Pricing.EstimateSettings installation,
            IEnumerable<DanCI.BOQ.Core.Pricing.PriceEdit> prices, string priceLibraryInfo, PartyInfo company = null)
        {
            savedDetails = project?.Details;
            savedEstimate = project?.Estimate;
            savedCover = project?.Cover;
            savedClient = project?.ClientParty;
            savedSchedule = project?.Schedule;
            savedExtraction = project?.Extraction;
            savedPlanning = project?.Planning ?? new DanCI.BOQ.Core.Planning.PlanOverrides();
            savedProgress = project?.Progress ?? new DanCI.BOQ.Core.Planning.SiteProgressData();
            savedSituations = project?.Situations ?? new DanCI.BOQ.Core.Planning.SituationData();
            savedApproval = project?.Approval ?? new DanCI.BOQ.Core.Validation.ApprovalData();
            RefreshApproval();
            trackingDate = savedProgress.StatusDate ?? DateTime.Today;
            Raise(nameof(TrackingDate));
            savedSubDetail = project?.SubDetail;
            savedCompany = company ?? CompanyProfileStore.Default();
            Settings.ClientParty.Load(project?.ClientParty?.Resolve(ProjectFilePath));
            Settings.Company.Load(savedCompany);
            Settings.Load(project, ProjectFilePath, revitInfo, installation);
            Settings.SetPrices(prices, priceLibraryInfo);
        }

        private void SaveSettings()
        {
            var errors = new List<string>();
            ProjectDetails details = Settings.BuildDetails(errors);
            ProjectEstimate estimate = Settings.BuildEstimate(errors);
            CoverSettings cover = Settings.BuildCover();
            List<DanCI.BOQ.Core.Pricing.PriceEdit> prices = Settings.PricesChanged ? Settings.BuildPrices(errors) : null;
            DanCI.BOQ.Core.Planning.ProjectSchedule schedule = Settings.BuildSchedule(errors);
            DanCI.BOQ.Core.Extraction.ProjectExtraction extraction = Settings.BuildExtraction(errors);
            if (errors.Count > 0)
            {
                Status = "Paramètres NON enregistrés : " + string.Join(" | ", errors.Take(4)) + (errors.Count > 4 ? " | …" : string.Empty);
                return;
            }
            savedDetails = details;
            savedEstimate = estimate;
            savedCover = RelativeCover(cover);
            PartyInfo client = Settings.ClientParty.Build();
            client.Logo = RelativeToProject(client.Logo);
            savedClient = client.IsEmpty && string.IsNullOrEmpty(client.Logo) ? null : client;
            savedCompany = Settings.Company.Build();
            savedSchedule = schedule;
            string before = savedExtraction == null ? null : System.Text.Json.JsonSerializer.Serialize(savedExtraction);
            if (before != System.Text.Json.JsonSerializer.Serialize(extraction)) ExtractionChangedSinceAnalysis = outcome != null;
            savedExtraction = extraction;
            IsBusy = outcome != null;
            Status = "Enregistrement des paramètres du projet…";
            host.RequestSaveSettings(BuildProjectFile(), prices, savedCompany);
        }

        private CoverSettings RelativeCover(CoverSettings c) => new CoverSettings
        {
            Theme = c.Theme,
            Subtitle = c.Subtitle,
            ProjectImage = RelativeToProject(c.ProjectImage),
            ImportedPage = RelativeToProject(c.ImportedPage),
            Logo = RelativeToProject(c.Logo)
        };

        public const string AllPhases = "(Toutes les phases)";

        public ObservableCollection<string> Phases { get; } = new ObservableCollection<string>();

        private string selectedPhase = AllPhases;

        public string SelectedPhase
        {
            get => selectedPhase;
            set => Set(ref selectedPhase, value);
        }

        private bool includeDemolition;

        public bool IncludeDemolition
        {
            get => includeDemolition;
            set => Set(ref includeDemolition, value);
        }

        /// <summary>Liens RVT charges ; coches = inclus au metre.</summary>
        public ObservableCollection<LevelItem> Links { get; } = new ObservableCollection<LevelItem>();

        public ObservableCollection<ManualLineRow> ManualLines { get; } = new ObservableCollection<ManualLineRow>();

        public IReadOnlyList<string> UnitChoices => ManualLineRow.UnitChoices;
        public IReadOnlyList<string> CurrencyChoices => ManualLineRow.CurrencyChoices;

        private string priceLibraryPath;

        /// <summary>Bibliotheque de prix du projet (chemin absolu) ; null = celle de l'installation.</summary>
        public string PriceLibraryPath
        {
            get => priceLibraryPath;
            set
            {
                if (Set(ref priceLibraryPath, value))
                {
                    Raise(nameof(PriceLibraryLabel));
                }
            }
        }

        public string PriceLibraryLabel => string.IsNullOrEmpty(PriceLibraryPath)
            ? (HasSharedLibrary ? "bibliothèque de l'entreprise (" + System.IO.Path.GetFileName(SharedLibraryPath) + ")" : "bibliothèque de l'installation (config\\prix_unitaires.json)")
            : System.IO.Path.GetFileName(PriceLibraryPath);

        public ICommand ChoosePriceLibraryCommand { get; private set; }
        public ICommand ResetPriceLibraryCommand { get; private set; }
        public ICommand PriceTemplateCommand { get; private set; }

        private void InitPriceCommands()
        {
            ChoosePriceLibraryCommand = new RelayCommand(_ =>
            {
                var dialog = new Microsoft.Win32.OpenFileDialog
                {
                    Title = "Bibliothèque de prix du projet",
                    Filter = "Bibliothèque DanCI (*.json)|*.json|Classeur de prix à importer (*.xlsx)|*.xlsx"
                };
                if (dialog.ShowDialog() == true)
                {
                    host.RequestPriceLibrary(dialog.FileName);
                }
            }, _ => !IsBusy);
            ResetPriceLibraryCommand = new RelayCommand(_ => host.RequestPriceLibrary(null), _ => !IsBusy && !string.IsNullOrEmpty(PriceLibraryPath));
            PriceTemplateCommand = new RelayCommand(_ => host.RequestPriceTemplate(), _ => !IsBusy);
        }

        private string projectFilePath;

        public string ProjectFilePath
        {
            get => projectFilePath;
            set => Set(ref projectFilePath, value);
        }

        /// <summary>Phases, liens et contenu du fichier projet (a l'ouverture de la fenetre).</summary>
        public void SetContext(IEnumerable<string> phases, IEnumerable<string> links, ProjectFile project, string projectPath)
        {
            Phases.Clear();
            Phases.Add(AllPhases);
            foreach (string p in phases)
            {
                Phases.Add(p);
            }
            // Par defaut : la derniere phase (en general « Nouvelle construction »).
            SelectedPhase = project?.Phase != null && Phases.Contains(project.Phase)
                ? project.Phase
                : (Phases.Count > 1 ? Phases[Phases.Count - 1] : AllPhases);
            IncludeDemolition = project?.IncludeDemolition ?? false;

            var wanted = new HashSet<string>(project?.Links ?? new List<string>(), StringComparer.OrdinalIgnoreCase);
            Links.Clear();
            foreach (string l in links)
            {
                Links.Add(new LevelItem { Name = l, IsChecked = wanted.Contains(l) });
            }
            ManualLines.Clear();
            foreach (ManualLine m in project?.ManualLines ?? new List<ManualLine>())
            {
                ManualLines.Add(ManualLineRow.From(m));
            }
            ProjectFilePath = projectPath;
            PriceLibraryPath = project?.ResolvePriceLibrary(projectPath);
            LoadPriceRegion(project?.PriceRegion);
            Amendments.Refresh(outcome, projectPath, null);   // 0.132.0 : marche de reference du projet
            RefreshCashflow();                                // 0.134.0 (erreurs absorbees)
            RefreshSupply();                                  // 0.135.0 (erreurs absorbees)
            RefreshDiary();                                   // 0.136.0 (erreurs absorbees)
            RefreshReserves();                                // 0.137.0 (erreurs absorbees)
            RefreshSubcontracts();                            // 0.138.0 (erreurs absorbees)
            RefreshMeetings();                                // 0.139.0 (erreurs absorbees)
            RefreshSiteReport();                              // 0.141.0 (erreurs absorbees)
            RefreshDocuments();                               // 0.143.0 (erreurs absorbees)
            RefreshTender();                                  // 0.168.0
        }

        public ProjectFile BuildProjectFile() => new ProjectFile
        {
            Phase = SelectedPhase == AllPhases ? null : SelectedPhase,
            IncludeDemolition = IncludeDemolition,
            Links = Links.Where(l => l.IsChecked).Select(l => l.Name).ToList(),
            ManualLines = CurrentManualLines().ToList(),
            PriceLibrary = RelativeToProject(PriceLibraryPath),
            PriceRegion = priceRegion,
            Details = savedDetails,
            Estimate = savedEstimate,
            Cover = savedCover,
            ClientParty = savedClient,
            Schedule = savedSchedule,
            Extraction = savedExtraction,
            Planning = savedPlanning == null || savedPlanning.IsEmpty ? null : savedPlanning,
            SubDetail = savedSubDetail,
            Situations = savedSituations == null || savedSituations.IsEmpty ? null : savedSituations,
            Approval = savedApproval == null || savedApproval.IsEmpty ? null : savedApproval,
            Progress = savedProgress == null || (savedProgress.Elements.Count == 0 && savedProgress.ActualCosts.Count == 0 && savedProgress.StatusDate == null) ? null : savedProgress
        };

        /// <summary>Chemin relatif au dossier du fichier projet si la bibliotheque y est (le projet reste deplacable).</summary>
        private string RelativeToProject(string path)
        {
            if (string.IsNullOrEmpty(path) || string.IsNullOrEmpty(ProjectFilePath))
            {
                return path;
            }
            string folder = System.IO.Path.GetDirectoryName(ProjectFilePath);
            string relative = System.IO.Path.GetRelativePath(folder, path);
            return relative.StartsWith("..", StringComparison.Ordinal) ? path : relative;
        }

        public IReadOnlyList<ManualLine> CurrentManualLines() => ManualLines.Select(r => r.ToManualLine()).ToList();

        public ObservableCollection<DanCI.BOQ.Core.Revisions.BoqSnapshot> Revisions { get; } = new ObservableCollection<DanCI.BOQ.Core.Revisions.BoqSnapshot>();

        private DanCI.BOQ.Core.Revisions.BoqSnapshot selectedRevision;

        public DanCI.BOQ.Core.Revisions.BoqSnapshot SelectedRevision
        {
            get => selectedRevision;
            set => Set(ref selectedRevision, value);
        }

        public ICommand CompareRevisionCommand { get; private set; }
        public ICommand FreezeRevisionCommand { get; private set; }

        public void SetRevisions(IEnumerable<DanCI.BOQ.Core.Revisions.BoqSnapshot> revisions)
        {
            Revisions.Clear();
            foreach (var r in revisions ?? Enumerable.Empty<DanCI.BOQ.Core.Revisions.BoqSnapshot>())
            {
                Revisions.Add(r);
            }
            SelectedRevision = Revisions.FirstOrDefault();
        }

        public ICommand ValidationTemplateCommand { get; private set; }
        public ICommand CompareManualCommand { get; private set; }
        public ICommand CompareRunsCommand { get; private set; }

        /// <summary>Empreinte du metre de la derniere analyse (forme courte).</summary>
        public string Fingerprint => outcome == null ? "—" : DanCI.BOQ.Core.Validation.QuantityFingerprint.Short(
            DanCI.BOQ.Core.Validation.QuantityFingerprint.Compute(outcome.Quantities));

        private void InitValidationCommands()
        {
            CompareRevisionCommand = new RelayCommand(_ => host.RequestRevisionComparison(SelectedRevision.FilePath),
                _ => !IsBusy && outcome?.Boq != null && SelectedRevision != null);
            FreezeRevisionCommand = new RelayCommand(_ => host.RequestFreezeRevision(), _ => !IsBusy && outcome?.Boq != null);
            ValidationTemplateCommand = new RelayCommand(_ => host.RequestValidationTemplate(), _ => !IsBusy && outcome?.Boq != null);
            CompareManualCommand = new RelayCommand(_ =>
            {
                var dialog = new Microsoft.Win32.OpenFileDialog
                {
                    Title = "Gabarit de métré manuel rempli",
                    Filter = "Classeur Excel (*.xlsx)|*.xlsx"
                };
                if (dialog.ShowDialog() == true)
                {
                    host.RequestManualComparison(dialog.FileName);
                }
            }, _ => !IsBusy && outcome?.Boq != null);
            CompareRunsCommand = new RelayCommand(_ =>
            {
                var a = new Microsoft.Win32.OpenFileDialog { Title = "Métré brut A (ex. analyse Revit 2026)", Filter = "Métré brut DanCI (*metre_brut*.csv)|*metre_brut*.csv|CSV (*.csv)|*.csv" };
                if (a.ShowDialog() != true) return;
                var b = new Microsoft.Win32.OpenFileDialog { Title = "Métré brut B (ex. analyse Revit 2027)", Filter = a.Filter };
                if (b.ShowDialog() != true) return;
                host.RequestRunComparison(a.FileName, b.FileName);
            });
        }

        public ICommand WriteParametersCommand { get; }
        public ICommand AddManualCommand { get; }
        public ICommand RemoveManualCommand { get; }
        public ICommand SaveManualCommand { get; }

        private void SaveProject(bool recompute)
        {
            host.RequestSaveProject(BuildProjectFile());
            if (recompute && outcome != null)
            {
                IsBusy = true;
                Status = "Recalcul du BOQ avec les forfaits…";
                host.RequestRecompute(CurrentManualLines());
            }
        }

        public IReadOnlyList<ScopeOption> ScopeOptions { get; }

        public ScopeOption SelectedScope
        {
            get => selectedScope;
            set => Set(ref selectedScope, value);
        }

        public ObservableCollection<LevelItem> Levels { get; } = new ObservableCollection<LevelItem>();

        public ObservableCollection<LineRow> Lines { get; } = new ObservableCollection<LineRow>();
        public ICollectionView LinesView { get; }

        public ObservableCollection<FindingRow> Findings { get; } = new ObservableCollection<FindingRow>();
        public ICollectionView FindingsView { get; }

        public ObservableCollection<ExcludedRow> Excluded { get; } = new ObservableCollection<ExcludedRow>();

        public LineRow SelectedLine
        {
            get => selectedLine;
            set
            {
                if (Set(ref selectedLine, value))
                {
                    Raise(nameof(Contributions));
                    Raise(nameof(SelectedLineInfo));
                    UpdateExcavations3D();
                }
            }
        }

        public IReadOnlyList<ContributionRow> Contributions => boqByLevel
            ? selectedLevelBoqRow?.Contributions ?? new ContributionRow[0]
            : SelectedLine?.Contributions ?? new ContributionRow[0];

        // ------------------------------------------------------------ BOQ par niveau (presentation principale)
        public ObservableCollection<LevelBoqRow> LevelBoqRows { get; } = new ObservableCollection<LevelBoqRow>();
        public ICollectionView LevelBoqView { get; private set; }
        private bool boqByLevel = true;

        /// <summary>Presentation du BOQ : vrai = niveaux puis sous-lots ; faux = lots.</summary>
        public bool BoqByLevel
        {
            get => boqByLevel;
            set
            {
                if (!Set(ref boqByLevel, value)) return;
                Raise(nameof(BoqByLot));
                Raise(nameof(Contributions));
                Raise(nameof(SelectedLineInfo));
            }
        }

        public bool BoqByLot
        {
            get => !boqByLevel;
            set => BoqByLevel = !value;
        }

        private LevelBoqRow selectedLevelBoqRow;

        public LevelBoqRow SelectedLevelBoqRow
        {
            get => selectedLevelBoqRow;
            set
            {
                if (!Set(ref selectedLevelBoqRow, value)) return;
                Raise(nameof(Contributions));
                Raise(nameof(SelectedLineInfo));
            }
        }

        private ICommand selectLevelBoqRowCommand;
        public ICommand SelectLevelBoqRowCommand => selectLevelBoqRowCommand ?? (selectLevelBoqRowCommand =
            new RelayCommand(p => Select((p as LevelBoqRow)?.ElementRefs), p => p is LevelBoqRow));

        // ---- Bordereau des prix unitaires (dynamique : articles et variantes du modele)
        public ObservableCollection<BpuRowView> BpuRows { get; } = new ObservableCollection<BpuRowView>();
        public ICollectionView BpuView { get; private set; }
        public string BpuSummary { get; private set; } = "Lancez l'analyse : le bordereau se construit à partir des types et matériaux du modèle.";
        private bool bpuOnlyMissing;
        private ICommand saveBpuCommand;

        public bool BpuOnlyMissing
        {
            get => bpuOnlyMissing;
            set { if (Set(ref bpuOnlyMissing, value)) BpuView?.Refresh(); }
        }

        /// <summary>Enregistre les prix saisis dans le bordereau (bibliotheque du projet), puis recalcule le BOQ.</summary>
        public ICommand SaveBpuCommand => saveBpuCommand ?? (saveBpuCommand = new RelayCommand(_ =>
        {
            var errors = new List<string>();
            var cur = outcome?.Boq?.Currency ?? DanCI.BOQ.Core.Pricing.Currency.USD;
            // Par niveau, un meme prix figure sur plusieurs niveaux : une seule saisie par prix.
            var edits = BpuRows.Where(r => r.IsChanged).GroupBy(r => r.Row.PriceKey).Select(g => g.Last().ToEdit(cur, errors)).Where(e => e != null).ToList();
            if (errors.Count > 0)
            {
                Status = "Prix NON enregistrés : " + string.Join(" | ", errors.Take(3));
                return;
            }
            if (edits.Count == 0)
            {
                Status = "Aucun prix modifié dans le bordereau.";
                return;
            }
            IsBusy = outcome != null;
            Status = "Enregistrement de " + edits.Count + " prix du bordereau (bibliothèque du projet) puis recalcul du BOQ…";
            host.RequestSaveSettings(BuildProjectFile(), edits, savedCompany);
        }, _ => !IsBusy && BpuRows.Any(r => r.IsChanged)));

        // ------------------------------------------------------------ BOQ descriptif et temps unitaires
        public List<DanCI.BOQ.Core.Pricing.DescriptiveRow> DescriptiveRows { get; private set; } = new List<DanCI.BOQ.Core.Pricing.DescriptiveRow>();
        public string DescriptiveSummary { get; private set; } = "Lancez l'analyse : le BOQ descriptif se construit à partir des articles et des éléments du modèle.";
        /// <summary>Tuiles du BOQ descriptif (0.147.0) : articles decrits, articles sans description dans le modele.</summary>
        public string DescriptiveCountText { get; private set; } = "—";
        public string DescriptiveUntypedText { get; private set; } = "—";
        public System.ComponentModel.ICollectionView UnitTimesView { get; private set; }
        public string UnitTimesSummary { get; private set; } = "Lancez l'analyse : les temps unitaires se calculent à partir des quantités et des rendements du planning.";

        private AnalysisOutcome descriptiveOutcome;
        private bool descriptiveByLevel = true;

        /// <summary>BOQ descriptif niveau par niveau (niveau > corps d'etat > lot > categorie Revit).</summary>
        public ICollectionView DescriptiveLevelView { get; private set; }
        /// <summary>BOQ descriptif par lot (corps d'etat > lot > categorie Revit).</summary>
        public ICollectionView DescriptiveLotView { get; private set; }
        public bool DescriptiveByLot
        {
            get => !descriptiveByLevel;
            set => DescriptiveByLevel = !value;
        }
        public bool DescriptiveByLevel
        {
            get => descriptiveByLevel;
            set
            {
                if (descriptiveByLevel == value) return;
                descriptiveByLevel = value;
                Raise(nameof(DescriptiveByLevel));
                Raise(nameof(DescriptiveByLot));
            }
        }

        private void RebuildDescriptiveViews()
        {
            var r = descriptiveOutcome;
            if (r?.Boq == null) return;
            var byLevel = DanCI.BOQ.Core.Pricing.DescriptiveBoq.BuildByLevel(r.Boq, r.Configuration?.Mapping, levelOrder,
                DanCI.BOQ.Core.Engine.LevelBreakdown.GroundLevel(levelOrder, r.Configuration?.Extraction), r.LevelElevations);
            DescriptiveLevelView = new ListCollectionView(byLevel);
            foreach (string g in new[] { "LevelHeader", "TradeHeader", "LotHeader", "GroupHeader" })
                DescriptiveLevelView.GroupDescriptions.Add(new PropertyGroupDescription(g));
            DescriptiveLotView = new ListCollectionView(DescriptiveRows);
            foreach (string g in new[] { "TradeHeader", "LotHeader", "GroupHeader" })
                DescriptiveLotView.GroupDescriptions.Add(new PropertyGroupDescription(g));
            foreach (string n in new[] { nameof(DescriptiveLevelView), nameof(DescriptiveLotView), nameof(DescriptiveByLevel), nameof(DescriptiveByLot) }) Raise(n);
        }

        private void LoadDescriptiveAndTimes(AnalysisOutcome result)
        {
            var fr = CultureInfo.GetCultureInfo("fr-FR");
            if (result?.Boq == null) return;
            DescriptiveRows = DanCI.BOQ.Core.Pricing.DescriptiveBoq.Build(result.Boq, result.Configuration?.Mapping);
            descriptiveOutcome = result;
            descriptiveByLevel = result.Configuration?.Settings?.IsByLevel ?? true;
            RebuildDescriptiveViews();
            int typed = DescriptiveRows.Count(r => !r.PrescriptionFromCatalog);
            DescriptiveSummary = DescriptiveRows.Count + " article(s) décrit(s) : prescription, composition réelle du modèle (types, matériaux, niveaux), mode de métré" +
                                 (typed > 0 ? " — " + typed + " ligne(s) SANS description dans le modèle (en italique) : renseignez « Description » du type dans Revit" : string.Empty) + ".";
            var planning = result.Configuration?.Planning ?? new DanCI.BOQ.Core.Planning.PlanningSettings();
            var times = DanCI.BOQ.Core.Planning.UnitTimes.Build(result.Boq, planning, result.Configuration?.Prices);
            UnitTimesView = CollectionViewSource.GetDefaultView(times);
            UnitTimesView.GroupDescriptions.Add(new PropertyGroupDescription(nameof(DanCI.BOQ.Core.Planning.UnitTimeRow.LotDesignation)));
            double total = times.Sum(t => t.TotalHours);
            UnitTimesSummary = "Total : " + total.ToString("N0", fr) + " heures-homme, soit " + (total / (planning.HoursPerDay > 0 ? planning.HoursPerDay : 8)).ToString("N0", fr) +
                               " jours-homme — " + string.Join("  ·  ", DanCI.BOQ.Core.Planning.UnitTimes.ByLot(times).Select(l => "Lot " + l.Lot + " " + l.Hours.ToString("N0", fr) + " h")) +
                               (times.Any(t => t.IsDefaultRate) ? "  —  ⚠ " + times.Count(t => t.IsDefaultRate) + " article(s) au rendement par défaut (à compléter dans config\\planning.json)" : string.Empty);
            DescriptiveCountText = DescriptiveRows.Count.ToString("N0", fr);
            DescriptiveUntypedText = typed.ToString("N0", fr);
            foreach (string n in new[] { nameof(DescriptiveRows), nameof(DescriptiveSummary), nameof(UnitTimesView), nameof(UnitTimesSummary),
                                         nameof(DescriptiveCountText), nameof(DescriptiveUntypedText) }) Raise(n);
        }

        private AnalysisOutcome bpuOutcome;
        private bool bpuByLevel = true;

        /// <summary>BPU niveau par niveau (sinon : par lot). Les saisies en cours sont conservées au changement.</summary>
        public bool BpuByLevel
        {
            get => bpuByLevel;
            set
            {
                if (bpuByLevel == value) return;
                bpuByLevel = value;
                Raise(nameof(BpuByLevel));
                LoadBpu(bpuOutcome, keepMode: true);
            }
        }

        private void LoadBpu(AnalysisOutcome result, bool keepMode = false)
        {
            if (BpuView == null)
            {
                BpuView = CollectionViewSource.GetDefaultView(BpuRows);
                BpuView.Filter = o => !bpuOnlyMissing || (o is BpuRowView r && !r.Row.HasPrice);
                Raise(nameof(BpuView));
            }
            // Saisies non enregistrees : reportees sur les lignes reconstruites (meme prix).
            var pending = keepMode ? BpuRows.Where(r => r.IsChanged).GroupBy(r => r.Row.PriceKey).ToDictionary(g => g.Key, g => g.Last().PriceInput) : null;
            bpuOutcome = result;
            if (!keepMode)
            {
                bpuByLevel = result?.Configuration?.Settings?.IsByLevel ?? true;
                Raise(nameof(BpuByLevel));
            }
            BpuView.GroupDescriptions.Clear();
            // Niveau (ou corps d'etat, par lot) > lot.
            BpuView.GroupDescriptions.Add(new PropertyGroupDescription(bpuByLevel ? nameof(BpuRowView.LevelHeader) : nameof(BpuRowView.TradeHeader)));
            BpuView.GroupDescriptions.Add(new PropertyGroupDescription(nameof(BpuRowView.LotHeader)));
            BpuRows.Clear();
            if (result?.Boq == null) return;
            string cur = result.Boq.Currency.ToString();
            var rows = DanCI.BOQ.Core.Pricing.UnitPriceSchedule.Build(result.Boq, result.Configuration?.Prices, bpuByLevel, levelOrder,
                DanCI.BOQ.Core.Engine.LevelBreakdown.GroundLevel(levelOrder, result.Configuration?.Extraction), result.LevelElevations);
            var views = rows.Select(r => new BpuRowView(r, cur)).ToList();
            // Un prix present sur plusieurs niveaux : une saisie sur l'un se reporte sur les autres.
            foreach (var g in views.GroupBy(v => v.Row.PriceKey).Where(g => g.Count() > 1))
            {
                var peers = g.ToList();
                foreach (var v in peers) v.Peers = peers;
            }
            foreach (var v in views)
            {
                if (pending != null && pending.TryGetValue(v.Row.PriceKey, out string input)) v.PriceInput = input;
                BpuRows.Add(v);
            }
            int articles = rows.Count(r => !r.IsVariant), variants = rows.Count(r => r.IsVariant);
            int missing = rows.Count(r => !r.HasPrice), own = rows.Count(r => r.IsVariant && r.HasOwnPrice);
            BpuSummary = articles + " article(s) présents dans le modèle, " + variants + " variante(s) (famille / type / matériau), dont " + own +
                         " avec leur propre prix — " + (missing == 0 ? "tout est chiffré ✓" : missing + " ligne(s) À CHIFFRER");
            Raise(nameof(BpuSummary));
        }

        private void LoadLevelBoq(AnalysisOutcome result)
        {
            if (LevelBoqView == null)
            {
                LevelBoqView = CollectionViewSource.GetDefaultView(LevelBoqRows);
                LevelBoqView.GroupDescriptions.Add(new PropertyGroupDescription(nameof(LevelBoqRow.LevelHeader)));
                LevelBoqView.GroupDescriptions.Add(new PropertyGroupDescription(nameof(LevelBoqRow.LotHeader)));
                LevelBoqView.GroupDescriptions.Add(new PropertyGroupDescription(nameof(LevelBoqRow.GroupHeader)));
                Raise(nameof(LevelBoqView));
            }
            LevelBoqRows.Clear();
            SelectedLevelBoqRow = null;
            if (result?.Boq == null) return;
            boqByLevel = result.Configuration?.Settings?.IsByLevel ?? true;
            Raise(nameof(BoqByLevel));
            Raise(nameof(BoqByLot));
            string cur = result.Boq.Currency.ToString();
            var fr = CultureInfo.GetCultureInfo("fr-FR");
            int chapter = 0;
            foreach (var b in DanCI.BOQ.Core.Engine.LevelBreakdown.Build(result.Boq, levelOrder, null, null, null,
                         DanCI.BOQ.Core.Engine.LevelBreakdown.GroundLevel(levelOrder, result.Configuration?.Extraction)))
            {
                chapter++;
                string header = "NIVEAU " + chapter + " — " + DanCI.BOQ.Core.Engine.LevelBreakdown.Label(b.IsWithoutLevel ? null : b.Level, result.LevelElevations) +
                                "   |   " + b.Total.ToString("N2", fr) + " " + cur + "   |   " + string.Join("  ·  ", b.Lots.GroupBy(l => l.Trade ?? Trades.Of(l.Code)).Select(g => g.Key + " " + g.Sum(l => l.Total).ToString("N0", fr))) +
                                "   |   " + b.Lots.Count + " lot(s), " + b.ElementCount + " élément(s)";
                foreach (var lot in b.Lots)
                {
                    foreach (var a in lot.Articles) LevelBoqRows.Add(new LevelBoqRow(header, lot, a, cur));
                }
            }
        }

        public string SelectedLineInfo => boqByLevel
            ? (selectedLevelBoqRow == null
                ? "Sélectionnez une ligne pour voir les éléments de cet article sur ce niveau. Double-clic : les sélectionner dans Revit."
                : selectedLevelBoqRow.Code + " — " + selectedLevelBoqRow.ElementCount + " élément(s) sur ce niveau")
            : SelectedLine == null
            ? "Sélectionnez une ligne pour voir le détail du métré. Double-clic : sélectionner et zoomer les éléments dans Revit."
            : SelectedLine.Code + " — " + SelectedLine.ElementCount + " élément(s)" +
              (string.IsNullOrEmpty(SelectedLine.Assumptions) ? string.Empty : " — Hypothèses : " + SelectedLine.Assumptions);

        public bool IsBusy
        {
            get => isBusy;
            set
            {
                if (Set(ref isBusy, value))
                {
                    CommandManager.InvalidateRequerySuggested();
                }
            }
        }

        public string Status
        {
            get => status;
            set => Set(ref status, value);
        }

        public string Currency => outcome?.Boq?.Currency.ToString() ?? "USD";
        public string WorksTotal => Money(outcome?.Boq?.WorksTotal);
        public string Markups => outcome?.Boq == null ? string.Empty :
            string.Join("   ", outcome.Boq.Markups.Select(m => m.Designation + " " + m.Percent.ToString("0.##", Fr) + " % : " + m.Amount.ToString("N2", Fr)));
        public string TotalExcludingVat => Money(outcome?.Boq?.TotalExcludingVat);
        public string Vat => outcome?.Boq == null ? string.Empty : "TVA " + outcome.Boq.VatPercent.ToString("0.##", Fr) + " % : " + Money(outcome.Boq.Vat);
        public string TotalIncludingVat => Money(outcome?.Boq?.TotalIncludingVat);

        // ---- 0.147.0 : tuiles de l'onglet BOQ (comptes lus dans le BOQ calcule, rien d'estime)
        public string BoqArticleCount => outcome?.Boq == null ? "—" : outcome.Boq.AllLines.Count().ToString("N0", Fr);
        public string BoqLotCount => outcome?.Boq == null ? "—" : outcome.Boq.Lots.Count(l => l.Code != "NC").ToString("N0", Fr);
        public string BoqUnpricedCount => outcome?.Boq == null ? "—" : outcome.Boq.AllLines.Count(l => !l.Amount.HasValue).ToString("N0", Fr);
        public string SecondaryTotal => outcome?.Boq?.TotalIncludingVatSecondary == null ? string.Empty :
            "soit " + outcome.Boq.TotalIncludingVatSecondary.Value.ToString("N2", Fr) + " " + outcome.Boq.SecondaryCurrency;

        /// <summary>Total TTC en toutes lettres.</summary>
        public string AmountWords => outcome?.Boq == null ? string.Empty
            : DanCI.BOQ.Core.Pricing.AmountInWords.Sentence(outcome.Boq.TotalIncludingVat, outcome.Boq.Currency);

        public bool IsIncomplete => outcome?.Boq != null && !outcome.Boq.IsComplete;

        public string IncompleteText => IsIncomplete
            ? "⚠️ Totaux INCOMPLETS : " + outcome.Boq.AllLines.Count(l => !l.Amount.HasValue) + " ligne(s) sans prix. Les montants sont des minorants."
            : string.Empty;

        public string ReliabilityText
        {
            get
            {
                if (outcome?.Audit == null)
                {
                    return string.Empty;
                }
                if (outcome.Audit.ReliabilityIndex.HasValue)
                {
                    return "Indice de fiabilité : " + (outcome.Audit.ReliabilityIndex.Value * 100m).ToString("0.0", Fr) +
                           " % du montant issu de quantités mesurées";
                }
                return "Indice de fiabilité : pas de montant (aucun prix). Part mesurée par nature : " +
                       string.Join(", ", outcome.Audit.MeasuredShareByKind.OrderBy(k => k.Key, StringComparer.Ordinal)
                           .Select(k => k.Key + " " + (k.Value * 100m).ToString("0", Fr) + " %"));
            }
        }

        public string AuditHeader => outcome?.Audit == null
            ? "Audit"
            : "Audit (" + outcome.Audit.ErrorCount + " erreur(s), " + outcome.Audit.WarningCount + " avert.)";

        public string ExcludedHeader => "Exclus (" + Excluded.Count + ")";

        // ------------------------------------------------------------ couches (murs, sols, toits composites)
        public ObservableCollection<LayerGroupRow> LayerGroups { get; } = new ObservableCollection<LayerGroupRow>();
        public ObservableCollection<LayerItemRow> LayerItems { get; } = new ObservableCollection<LayerItemRow>();
        public ICommand SelectLayerGroupCommand { get; }
        public ICommand SelectLayerCommand { get; }
        public string LayersHeader => "Couches (" + LayerGroups.Count + ")";
        public string LayersTotalText { get; private set; } = string.Empty;

        private LayerGroupRow selectedLayerGroup;

        public LayerGroupRow SelectedLayerGroup
        {
            get => selectedLayerGroup;
            set
            {
                if (Set(ref selectedLayerGroup, value))
                {
                    LayerItems.Clear();
                    if (value != null)
                    {
                        foreach (ElementQuantity q in value.Row.Items.OrderBy(q => q.TypeName, StringComparer.Ordinal).ThenBy(q => q.ElementId))
                        {
                            LayerItems.Add(new LayerItemRow(q));
                        }
                    }
                }
            }
        }

        // ------------------------------------------------------------ BOQ par niveau
        public ObservableCollection<LevelBlockRow> LevelBlocks { get; } = new ObservableCollection<LevelBlockRow>();
        public ObservableCollection<LevelArticleRow> LevelArticles { get; } = new ObservableCollection<LevelArticleRow>();
        public ObservableCollection<InventoryGroupRow> LevelLayers { get; } = new ObservableCollection<InventoryGroupRow>();
        public ICollectionView LevelArticlesView { get; private set; }
        public ICommand SelectLevelArticleCommand { get; }
        public ICommand SelectLevelCommand { get; }
        public string LevelsHeader => "Par niveau (" + LevelBlocks.Count + ")";
        public string LevelSummaryText { get; private set; } = string.Empty;

        private LevelBlockRow selectedLevelBlock;

        public LevelBlockRow SelectedLevelBlock
        {
            get => selectedLevelBlock;
            set
            {
                if (!Set(ref selectedLevelBlock, value)) return;
                LevelArticles.Clear();
                LevelLayers.Clear();
                if (value != null)
                {
                    foreach (var lot in value.Block.Lots)
                    {
                        foreach (var a in lot.Articles) LevelArticles.Add(new LevelArticleRow(lot, a, outcome?.Boq?.Currency.ToString() ?? "USD"));
                    }
                    foreach (var m in value.Block.Materials) LevelLayers.Add(new InventoryGroupRow(m));
                }
                LevelSummaryText = value == null ? string.Empty : value.Summary;
                selectedLevelArticle = null;
                Raise(nameof(SelectedLevelArticle));
                LoadLevelElements();
                Raise(nameof(LevelSummaryText));
                Raise(nameof(HasLevelLayers));
            }
        }

        public bool HasLevelLayers => LevelLayers.Count > 0;

        // ------------------------------------------------------------ elements du niveau, un par un
        public ObservableCollection<LevelElementRow> LevelElementRows { get; } = new ObservableCollection<LevelElementRow>();
        public ICommand PreviousElementCommand { get; }
        public ICommand NextElementCommand { get; }
        public ICommand AllLevelElementsCommand { get; }
        public ICommand ShowElementCommand { get; }

        private LevelArticleRow selectedLevelArticle;

        /// <summary>Article choisi dans le niveau : la liste des elements se limite a ses elements (null = tout le niveau).</summary>
        public LevelArticleRow SelectedLevelArticle
        {
            get => selectedLevelArticle;
            set
            {
                if (Set(ref selectedLevelArticle, value)) LoadLevelElements();
            }
        }

        private LevelElementRow selectedLevelElement;

        public LevelElementRow SelectedLevelElement
        {
            get => selectedLevelElement;
            set
            {
                if (!Set(ref selectedLevelElement, value)) return;
                Raise(nameof(ElementCounter));
                if (value != null && followInRevit) ShowCurrentElement();
            }
        }

        private bool followInRevit = true;

        /// <summary>Chaque element choisi est selectionne et zoome dans Revit.</summary>
        public bool FollowInRevit
        {
            get => followInRevit;
            set => Set(ref followInRevit, value);
        }

        private bool isolateElement;

        /// <summary>L'element choisi est isole (seul visible) dans la vue active, temporairement.</summary>
        public bool IsolateElement
        {
            get => isolateElement;
            set
            {
                if (!Set(ref isolateElement, value)) return;
                if (!value) host.RequestResetIsolation();          // decoche : la vue redevient normale
                else if (selectedLevelElement != null) ShowCurrentElement();
            }
        }

        public string LevelElementsHeader => "Éléments (" + LevelElementRows.Count + ")";

        public string ElementCounter => LevelElementRows.Count == 0 ? "aucun élément"
            : (selectedLevelElement == null ? "—" : selectedLevelElement.Position.ToString(CultureInfo.InvariantCulture)) + " / " + LevelElementRows.Count +
              (selectedLevelArticle == null ? "  (tout le niveau)" : "  (article " + selectedLevelArticle.Code + ")");

        private void LoadLevelElements()
        {
            LevelElementRows.Clear();
            selectedLevelElement = null;
            int i = 1;
            foreach (var e in DanCI.BOQ.Core.Engine.LevelElements.Build(selectedLevelBlock?.Block, selectedLevelArticle?.Code))
            {
                LevelElementRows.Add(new LevelElementRow(e, i++));
            }
            Raise(nameof(SelectedLevelElement));
            Raise(nameof(LevelElementsHeader));
            Raise(nameof(ElementCounter));
        }

        private void StepElement(int delta)
        {
            if (LevelElementRows.Count == 0) return;
            int index = selectedLevelElement == null ? (delta > 0 ? 0 : LevelElementRows.Count - 1)
                : (selectedLevelElement.Position - 1 + delta + LevelElementRows.Count) % LevelElementRows.Count;
            SelectedLevelElement = LevelElementRows[index];
        }

        private void ShowCurrentElement()
        {
            LevelElementRow row = selectedLevelElement;
            if (row == null) return;
            if (isolateElement && !row.Ref.IsLinked)
            {
                host.RequestIsolate(new[] { row.Ref.ElementId }, row.Label);
            }
            Select(new[] { row.Ref });
        }

        private void LoadLevels(AnalysisOutcome result)
        {
            if (LevelArticlesView == null)
            {
                LevelArticlesView = CollectionViewSource.GetDefaultView(LevelArticles);
                LevelArticlesView.GroupDescriptions.Add(new PropertyGroupDescription(nameof(LevelArticleRow.LotHeader)));
                Raise(nameof(LevelArticlesView));
            }
            string previous = selectedLevelBlock?.Name;
            LevelBlocks.Clear();
            if (result?.Boq != null)
            {
                string cur = result.Boq.Currency.ToString();
                foreach (var b in DanCI.BOQ.Core.Engine.LevelBreakdown.Build(result.Boq, levelOrder, result.Layers, result.Inventory, result.Configuration?.Extraction?.Inventory,
                             DanCI.BOQ.Core.Engine.LevelBreakdown.GroundLevel(levelOrder, result.Configuration?.Extraction)))
                {
                    LevelBlocks.Add(new LevelBlockRow(b, cur));
                }
            }
            SelectedLevelBlock = LevelBlocks.FirstOrDefault(b => b.Name == previous) ?? LevelBlocks.FirstOrDefault();
            Raise(nameof(LevelsHeader));
        }

        // ------------------------------------------------------------ inventaire de tous les materiaux
        public ObservableCollection<InventoryGroupRow> InventoryGroups { get; } = new ObservableCollection<InventoryGroupRow>();
        public ObservableCollection<InventoryItemRow> InventoryItems { get; } = new ObservableCollection<InventoryItemRow>();
        public ObservableCollection<GenericRow> GenericFindings { get; } = new ObservableCollection<GenericRow>();
        public ICommand SelectInventoryGroupCommand { get; }
        public ICommand SelectInventoryItemCommand { get; }
        public ICommand SelectGenericCommand { get; }
        public ICommand SelectAllGenericCommand { get; }
        public string MaterialsHeader => "Matériaux (" + InventoryGroups.Count + ")" + (GenericFindings.Count > 0 ? " ⚠" : string.Empty);
        public string InventoryHeader => "Tous les matériaux modélisés (" + InventoryGroups.Count + ")";
        public string LayersSubHeader => "Multicouches : par couche (" + LayerGroups.Count + ")";
        public string GenericHeader => "Éléments génériques (" + GenericFindings.Select(g => g.Ref).Distinct().Count() + ")";
        public string InventoryTotalText { get; private set; } = string.Empty;
        public string GenericSummaryText { get; private set; } = string.Empty;

        private InventoryGroupRow selectedInventoryGroup;

        public InventoryGroupRow SelectedInventoryGroup
        {
            get => selectedInventoryGroup;
            set
            {
                if (Set(ref selectedInventoryGroup, value))
                {
                    InventoryItems.Clear();
                    if (value != null)
                    {
                        foreach (ElementQuantity q in value.Row.Items.OrderBy(q => q.Category, StringComparer.Ordinal).ThenBy(q => q.TypeName, StringComparer.Ordinal).ThenBy(q => q.ElementId))
                        {
                            InventoryItems.Add(new InventoryItemRow(q));
                        }
                    }
                }
            }
        }

        private void LoadInventory(AnalysisOutcome result)
        {
            InventoryGroups.Clear();
            GenericFindings.Clear();
            SelectedInventoryGroup = null;
            var settings = result?.Configuration?.Extraction?.Inventory;
            var rows = DanCI.BOQ.Core.Extraction.MaterialInventory.Build(result?.Inventory, settings);
            foreach (var r in rows) InventoryGroups.Add(new InventoryGroupRow(r));
            foreach (var f in DanCI.BOQ.Core.Extraction.MaterialInventory.FindGeneric(result?.Inventory, settings)) GenericFindings.Add(new GenericRow(f));
            var fr = CultureInfo.GetCultureInfo("fr-FR");
            InventoryTotalText = rows.Count == 0
                ? "Inventaire vide : lancez l'analyse (ou inventaire désactivé dans extraction.json, « inventaire »)."
                : rows.Count + " matériau(x) dans " + rows.Sum(r => r.ElementCount) + " élément(s)×matériau — " +
                  rows.Sum(r => r.VolumeM3).ToString("N3", fr) + " m³, " + rows.Sum(r => r.AreaM2).ToString("N2", fr) + " m² (tous matériaux confondus)." +
                  (rows.Any(r => r.IsGeneric) ? " " + rows.Count(r => r.IsGeneric) + " matériau(x) générique(s) ou manquant(s) : voir l'onglet « Éléments génériques »." : string.Empty);
            int elements = GenericFindings.Select(g => g.Ref).Distinct().Count();
            GenericSummaryText = elements == 0
                ? "✓ Aucun élément générique : tous les éléments analysés ont un type, une famille et des matériaux propres au projet."
                : "⚠ " + elements + " élément(s) à vérifier : " + string.Join(", ", GenericFindings.GroupBy(g => g.Problem).Select(g => g.Key + " (" + g.Select(x => x.Ref).Distinct().Count() + ")")) +
                  ". Leurs quantités sont celles du gabarit Revit : précisez le type, la famille ou le matériau, puis relancez l'analyse.";
            foreach (string p in new[] { nameof(MaterialsHeader), nameof(InventoryHeader), nameof(LayersSubHeader), nameof(GenericHeader), nameof(InventoryTotalText), nameof(GenericSummaryText) })
            {
                Raise(p);
            }
        }

        // ------------------------------------------------------------ planning des travaux (Gantt)
        private DanCI.BOQ.Core.Planning.PlanOverrides savedPlanning = new DanCI.BOQ.Core.Planning.PlanOverrides();
        private bool panelLinked;
        private System.ComponentModel.PropertyChangedEventHandler panelDayHandler;
        private bool detached;

        /// <summary>
        /// 0.219.0 : appele a la fermeture de la fenetre. Le panneau « Diagramme » de Revit vit tant que Revit
        /// est ouvert : la fenetre fermee ne doit plus l'ecouter (sinon chaque reouverture ajoutait un ecouteur
        /// fantome qui continuait a travailler). Les minuteries du tableau de bord (lecture 4D, visite) s'arretent.
        /// </summary>
        /// <summary>0.255.0 : fenetre cachee (pas fermee) : la simulation et la visite du tableau de bord s'arretent.</summary>
        public void PauseWhileHidden()
        {
            try { dashboard?.Scene?.Stop(); dashboard?.Scene?.StopTour(); }
            catch (Exception ex) { DanCI.BOQ.Core.Diagnostics.BoqLog.Warn("Fenêtre cachée : tableau de bord non arrêté : " + ex.Message); }
        }

        public void Detach()
        {
            detached = true;
            try
            {
                if (panelDayHandler != null) DanCI.BOQ.UI.Chart.ViewChartViewModel.Current.PropertyChanged -= panelDayHandler;
                panelDayHandler = null;
            }
            catch (Exception ex) { DanCI.BOQ.Core.Diagnostics.BoqLog.Warn("Fermeture : panneau Diagramme non détaché : " + ex.Message); }
            try { dashboard?.Scene?.Stop(); dashboard?.Scene?.StopTour(); }
            catch (Exception ex) { DanCI.BOQ.Core.Diagnostics.BoqLog.Warn("Fermeture : tableau de bord non arrêté : " + ex.Message); }
        }

        /// <summary>Modifications du Gantt (enregistrees dans le projet).</summary>
        public DanCI.BOQ.Core.Planning.PlanOverrides PlanOverrides => savedPlanning;

        private double ganttPxPerDay = 5.0;

        /// <summary>Zoom de l'echelle de temps (pixels par jour calendaire).</summary>
        public double GanttPxPerDay
        {
            get => ganttPxPerDay;
            set
            {
                if (Set(ref ganttPxPerDay, Math.Max(1.5, Math.Min(20, value)))) LoadPlanning(outcome, keepStatus: true);
            }
        }

        public ObservableCollection<CrewRow> CrewRows { get; } = new ObservableCollection<CrewRow>();

        // ---- liens et filtres du Gantt
        public ObservableCollection<GanttLinkView> GanttLinks { get; } = new ObservableCollection<GanttLinkView>();
        public const string AllLevelsFilter = "Tous les niveaux";
        public const string AllLotsFilter = "Tous les lots";
        public ObservableCollection<string> GanttLevelChoices { get; } = new ObservableCollection<string>();
        public ObservableCollection<string> GanttLotChoices { get; } = new ObservableCollection<string>();
        private string ganttLevelFilter = AllLevelsFilter, ganttLotFilter = AllLotsFilter;
        private bool ganttCriticalOnly, showGanttLinks = true;

        public string GanttLevelFilter
        {
            get => ganttLevelFilter;
            set { if (Set(ref ganttLevelFilter, value ?? AllLevelsFilter)) LoadPlanning(outcome, keepStatus: true); }
        }

        public string GanttLotFilter
        {
            get => ganttLotFilter;
            set { if (Set(ref ganttLotFilter, value ?? AllLotsFilter)) LoadPlanning(outcome, keepStatus: true); }
        }

        /// <summary>Seulement les taches du chemin critique.</summary>
        public bool GanttCriticalOnly
        {
            get => ganttCriticalOnly;
            set { if (Set(ref ganttCriticalOnly, value)) LoadPlanning(outcome, keepStatus: true); }
        }

        public bool ShowGanttLinks
        {
            get => showGanttLinks;
            set => Set(ref showGanttLinks, value);
        }

        private bool showSubTasks = false; // Gantt compact par defaut ; les ouvrages s'affichent a la demande

        /// <summary>Cotes des niveaux (m) de la derniere analyse (en-tetes « RDC (± 0,00 m) »).</summary>
        public IReadOnlyDictionary<string, double> LevelElevations => outcome?.LevelElevations;
        private bool? planningByLevel;

        /// <summary>Gantt niveau par niveau (chaque niveau avec ses dates, sa duree, son montant) ; sinon par phase de chantier.</summary>
        public bool PlanningByLevel
        {
            get => planningByLevel ?? outcome?.Configuration?.Settings?.IsByLevel ?? true;
            set
            {
                if (PlanningByLevel == value) return;
                planningByLevel = value;
                Raise(nameof(PlanningByLevel));
                Raise(nameof(PlanningByPhase));
                LoadPlanning(outcome, keepStatus: true);
            }
        }

        /// <summary>Inverse de <see cref="PlanningByLevel"/> : pour le selecteur « Par niveau / Par phase » (0.148.0).</summary>
        public bool PlanningByPhase { get => !PlanningByLevel; set => PlanningByLevel = !value; }

        /// <summary>Gantt detaille : chaque tache suivie de ses sous-taches (ouvrages : coffrage, ferraillage, beton...).</summary>
        public bool ShowSubTasks
        {
            get => showSubTasks;
            set { if (Set(ref showSubTasks, value)) LoadPlanning(outcome, keepStatus: true); }
        }

        private bool PassesGanttFilter(DanCI.BOQ.Core.Planning.PlanTask t) =>
            (ganttLevelFilter == AllLevelsFilter || (t.Level ?? "(général)") == ganttLevelFilter) &&
            (ganttLotFilter == AllLotsFilter || ("Lot " + t.Lot) == ganttLotFilter.Split(' ').Take(2).Aggregate((a, b) => a + " " + b)) &&
            (!ganttCriticalOnly || t.IsCritical);
        public ObservableCollection<GanttMilestoneView> GanttMilestones { get; } = new ObservableCollection<GanttMilestoneView>();
        public string LateSummary { get; private set; } = string.Empty;
        /// <summary>Guide illustre : captures prises par la fenetre, guide genere par l'extension.</summary>
        public void RequestUserGuide(IReadOnlyDictionary<string, byte[]> captures)
        {
            Status = "Guide illustré : " + (captures?.Count ?? 0) + " capture(s) prise(s), création du PDF…";
            host.RequestUserGuide(captures);
        }

        private ICommand freezeBaselineCommand, clearBaselineCommand, exportMsProjectCommand;

        /// <summary>Planning affiche (avec vos durees, decalages, reference, avancement) au format XML de MS Project / Primavera P6.</summary>
        public ICommand ExportMsProjectCommand => exportMsProjectCommand ?? (exportMsProjectCommand = new RelayCommand(_ =>
        {
            if (WorkPlan == null || WorkPlan.Tasks.Count == 0) return;
            string title = ProjectIdentity?.Name;
            if (string.IsNullOrWhiteSpace(title)) title = outcome?.DocumentTitle ?? "Projet";
            string safe = string.Join("_", title.Split(System.IO.Path.GetInvalidFileNameChars(), StringSplitOptions.RemoveEmptyEntries)).Trim();
            var dlg = new Microsoft.Win32.SaveFileDialog
            {
                Title = "Exporter le planning vers MS Project / Primavera P6",
                Filter = "Planning MS Project XML (*.xml)|*.xml",
                FileName = (string.IsNullOrEmpty(safe) ? "Projet" : safe) + "_Planning_MSProject.xml",
                InitialDirectory = !string.IsNullOrEmpty(ProjectFilePath) ? System.IO.Path.GetDirectoryName(ProjectFilePath) : Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments)
            };
            if (dlg.ShowDialog() != true) return;
            try
            {
                DanCI.BOQ.Core.Planning.MsProjectXmlWriter.WriteFile(dlg.FileName, WorkPlan, outcome?.Configuration?.Planning, title,
                    (outcome?.Boq?.Currency ?? DanCI.BOQ.Core.Pricing.Currency.USD).ToString());
                Status = "Planning exporté (" + WorkPlan.Tasks.Count + " tâches, " + WorkPlan.Milestones.Count + " jalons) : " + dlg.FileName +
                         " — MS Project : Fichier > Ouvrir (type XML). Primavera P6 : Fichier > Importer > Microsoft Project XML.";
                System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo("explorer.exe", "/select,\"" + dlg.FileName + "\"") { UseShellExecute = true });
            }
            catch (Exception ex) when (ex is System.IO.IOException || ex is UnauthorizedAccessException)
            {
                Status = "Planning NON exporté : " + ex.Message;
            }
        }, _ => WorkPlan != null && WorkPlan.Tasks.Count > 0));

        public ICommand FreezeBaselineCommand => freezeBaselineCommand ?? (freezeBaselineCommand = new RelayCommand(_ =>
        {
            WorkPlan.SaveBaselineTo(savedPlanning, DateTime.Now);
            PlanningChanged("Planning de référence figé (" + WorkPlan.Tasks.Count + " tâches) : les glissements seront mesurés par rapport à lui.");
        }, _ => WorkPlan != null));

        public ICommand ClearBaselineCommand => clearBaselineCommand ?? (clearBaselineCommand = new RelayCommand(_ =>
        {
            savedPlanning.Baseline.Clear();
            savedPlanning.BaselineDate = null;
            PlanningChanged("Planning de référence effacé.");
        }, _ => savedPlanning.Baseline.Count > 0));

        private void OnProgressChanged(GanttRowView row, string text)
        {
            if (row?.Task == null) return;
            string t = (text ?? string.Empty).Replace("%", string.Empty).Replace(',', '.').Trim();
            if (t.Length == 0)
            {
                if (!savedPlanning.Progress.Remove(row.Task.Id)) return;
                PlanningChanged(row.Title + " : avancement réel effacé.");
                return;
            }
            if (!double.TryParse(t, NumberStyles.Float, CultureInfo.InvariantCulture, out double p) || p < 0 || p > 100)
            {
                Status = "Avancement « " + text + " » : saisissez un pourcentage entre 0 et 100.";
                return;
            }
            savedPlanning.Progress[row.Task.Id] = p;
            PlanningChanged(row.Title + " : avancement réel " + p.ToString("0", CultureInfo.GetCultureInfo("fr-FR")) + " %.");
        }

        /// <summary>Retards a la date du curseur (date d'etat) : reel saisi inferieur au prevu.</summary>
        private void UpdateLateness()
        {
            if (WorkPlan == null) return;
            var states = new Dictionary<string, DanCI.BOQ.Core.Planning.TaskState>();
            foreach (var r in GanttRows.Where(x => x.Task != null))
            {
                r.IsLate = r.Task.IsLateAt(planCursorDay);
                var st = DanCI.BOQ.Core.Planning.WorkPlan.StateAt(r.Task, planCursorDay);
                states[r.Task.Id] = st;
                r.IsRunning = st == DanCI.BOQ.Core.Planning.TaskState.InProgress;
                r.IsDone = st == DanCI.BOQ.Core.Planning.TaskState.Done;
            }
            foreach (var l in GanttLinks)
            {
                states.TryGetValue(l.FromId ?? string.Empty, out var a);
                states.TryGetValue(l.ToId ?? string.Empty, out var b);
                l.IsActive = a == DanCI.BOQ.Core.Planning.TaskState.InProgress || b == DanCI.BOQ.Core.Planning.TaskState.InProgress;
                l.IsDone = a == DanCI.BOQ.Core.Planning.TaskState.Done && b == DanCI.BOQ.Core.Planning.TaskState.Done;
            }
            var late = WorkPlan.Tasks.Where(t => t.IsLateAt(planCursorDay)).ToList();
            LateSummary = late.Count == 0
                ? (WorkPlan.Tasks.Any(t => t.ActualPercent.HasValue) ? "✓ Aucune tâche en retard au " + CursorDateText + "." : string.Empty)
                : "⚠ " + late.Count + " tâche(s) en retard au " + CursorDateText + " : " + string.Join(", ", late.Take(5).Select(t => "Lot " + t.Lot + (t.Level != null ? " · " + t.Level : string.Empty) +
                  " (" + t.ActualPercent.Value.ToString("0", CultureInfo.GetCultureInfo("fr-FR")) + " % au lieu de " + t.PlannedPercentAt(planCursorDay).ToString("0", CultureInfo.GetCultureInfo("fr-FR")) + " %)"));
            Raise(nameof(LateSummary));
            Raise(nameof(HasLateSummary));
            Raise(nameof(HasLateTasks));
        }
        private ICommand resetPlanningCommand, selectTaskCommand, showPlanDateCommand, openStudio4DCommand;
        private DanCI.BOQ.UI.Studio.Studio4DWindow studio;

        /// <summary>Studio 4D : fenetre de lecture + vue 3D dediee dans Revit (une seule a la fois).</summary>
        public ICommand OpenStudio4DCommand => openStudio4DCommand ?? (openStudio4DCommand = new RelayCommand(_ =>
        {
            if (studio != null)
            {
                studio.Activate();
                return;
            }
            studio = new DanCI.BOQ.UI.Studio.Studio4DWindow(new DanCI.BOQ.UI.Studio.Studio4DViewModel(this, host));
            studio.Closed += (s, e) => studio = null;
            studio.Show();
            Status = "Studio 4D ouvert : Revit affiche la vue 3D « DanCI — Planning 4D ». Cliquez ▶ Lecture.";
        }, _ => WorkPlan != null && WorkPlan.Tasks.Count > 0));

        public ICommand ResetPlanningCommand => resetPlanningCommand ?? (resetPlanningCommand = new RelayCommand(_ =>
        {
            savedPlanning = new DanCI.BOQ.Core.Planning.PlanOverrides();
            PlanningChanged("Planning réinitialisé : durées calculées, aucun décalage, équipes de planning.json.");
        }, _ => !savedPlanning.IsEmpty));

        public ICommand SelectTaskCommand => selectTaskCommand ?? (selectTaskCommand = new RelayCommand(p =>
        {
            if (p is GanttRowView r)
            {
                var els = r.Task?.Elements ?? r.SubElements;
                if (els != null && els.Count > 0) Select(els);
            }
        }));

        public ICommand ShowPlanDateCommand => showPlanDateCommand ?? (showPlanDateCommand = new RelayCommand(_ =>
        {
            if (WorkPlan == null) return;
            var ids = WorkPlan.BuiltAt(planCursorDay).Where(r => !r.IsLinked).Select(r => r.ElementId).ToList();
            if (ids.Count == 0) { Status = "À cette date, rien n'est encore construit."; return; }
            host.RequestIsolate(ids, "Planning au " + CursorDateText);
        }, _ => WorkPlan != null));

        private int planCursorDay;

        /// <summary>Curseur de date du Gantt (jour ouvre).</summary>
        public int PlanCursorDay
        {
            get => planCursorDay;
            set
            {
                if (!Set(ref planCursorDay, Math.Max(0, Math.Min(WorkPlan?.TotalDays ?? 0, value)))) return;
                Raise(nameof(CursorLeft));
                Raise(nameof(CursorDateText));
                UpdateLateness();
                // Meme date dans la simulation 4D du panneau Diagramme.
                var panel = DanCI.BOQ.UI.Chart.ViewChartViewModel.Current;
                if (panel.Day != planCursorDay) panel.Day = planCursorDay;
            }
        }

        public double CursorLeft => WorkPlan == null ? 0 : (CursorDate - WorkPlan.StartDate).TotalDays * ganttPxPerDay;
        public DateTime CursorDate => WorkPlan == null ? DateTime.Today : planCursorDay >= WorkPlan.TotalDays ? WorkPlan.FinishDate
            : new DanCI.BOQ.Core.Planning.WorkCalendar(WorkPlan.StartDate, WorkPlan.WorkingDaysPerWeek, WorkPlan.Holidays).DateOf(planCursorDay);
        public string CursorDateText => WorkPlan == null ? string.Empty : CursorDate.ToString("dd/MM/yyyy", CultureInfo.GetCultureInfo("fr-FR"));

        /// <summary>Glisser une barre : decalage du debut, en jours ouvres (jamais avant les predecesseurs).</summary>
        public void ShiftTask(GanttRowView row, double pixels)
        {
            if (row?.Task == null || WorkPlan == null) return;
            double perWorkingDay = ganttPxPerDay * 7.0 / WorkPlan.WorkingDaysPerWeek;
            int delta = (int)Math.Round(pixels / perWorkingDay);
            if (delta == 0) return;
            if (row.Task.IsStartImposed || row.Task.IsFinishImposed)
            {
                // Dates imposees : la barre deplace les dates elles-memes (duree conservee).
                var cal = new DanCI.BOQ.Core.Planning.WorkCalendar(WorkPlan.StartDate, WorkPlan.WorkingDaysPerWeek, WorkPlan.Holidays);
                int s0 = Math.Max(0, row.Task.StartDay + delta);
                savedPlanning.Starts[row.Task.Id] = cal.DateOf(s0);
                if (row.Task.IsFinishImposed) savedPlanning.Finishes[row.Task.Id] = cal.DateOf(s0 + row.Task.DurationDays - 1);
                PlanningChanged(row.Title + " : déplacée au " + cal.DateOf(s0).ToString("dd/MM/yyyy", CultureInfo.GetCultureInfo("fr-FR")) + ".");
                return;
            }
            int delay = Math.Max(0, row.Task.DelayDays + delta);
            if (delay == 0) savedPlanning.Delays.Remove(row.Task.Id);
            else savedPlanning.Delays[row.Task.Id] = delay;
            PlanningChanged(row.Title + " : décalage " + delay + " j ouvré(s) après ses prédécesseurs.");
        }

        private void OnDurationChanged(GanttRowView row, string text)
        {
            if (row?.Task == null) return;
            string t = (text ?? string.Empty).Replace("j", string.Empty).Trim();
            if (t.Length == 0 || t == row.Task.ComputedDays.ToString(CultureInfo.InvariantCulture))
            {
                if (!savedPlanning.Durations.Remove(row.Task.Id)) return;
                PlanningChanged(row.Title + " : durée calculée rétablie (" + row.Task.ComputedDays + " j).");
                return;
            }
            if (!int.TryParse(t, NumberStyles.Integer, CultureInfo.InvariantCulture, out int d) || d < 1 || d > 2000)
            {
                Status = "Durée « " + text + " » : saisissez un nombre entier de jours ouvrés (1 à 2000), ou laissez vide pour la durée calculée.";
                return;
            }
            savedPlanning.Durations[row.Task.Id] = d;
            PlanningChanged(row.Title + " : durée imposée " + d + " j (calculée : " + row.Task.ComputedDays + " j).");
        }

        private static readonly string[] DateFormats = { "dd/MM/yy", "d/M/yy", "dd/MM/yyyy", "d/M/yyyy", "dd-MM-yyyy", "dd.MM.yyyy", "yyyy-MM-dd" };

        private static bool TryDate(string text, out DateTime date) =>
            DateTime.TryParseExact((text ?? string.Empty).Trim(), DateFormats, CultureInfo.GetCultureInfo("fr-FR"), DateTimeStyles.None, out date);

        /// <summary>Date de debut saisie : imposee (prime sur les enchainements) ; vide = debut calcule.</summary>
        private void OnStartChanged(GanttRowView row, string text) => OnDateChanged(row, text, savedPlanning.Starts, "début", row?.Task?.Start);

        /// <summary>Date de fin saisie : imposee (la duree en decoule) ; vide = fin = debut + duree.</summary>
        private void OnFinishChanged(GanttRowView row, string text) => OnDateChanged(row, text, savedPlanning.Finishes, "fin", row?.Task?.Finish);

        private void OnDateChanged(GanttRowView row, string text, Dictionary<string, DateTime> store, string what, DateTime? current)
        {
            if (row?.Task == null || store == null) return;
            var fr = CultureInfo.GetCultureInfo("fr-FR");
            if (string.IsNullOrWhiteSpace(text))
            {
                if (!store.Remove(row.Task.Id)) return;
                PlanningChanged(row.Title + " : date de " + what + " calculée rétablie.");
                return;
            }
            if (!TryDate(text, out DateTime d))
            {
                Status = "Date de " + what + " « " + text + " » : saisissez une date jj/mm/aa (ex. 15/03/27), ou videz la case pour la date calculée.";
                return;
            }
            bool wasImposed = store.ContainsKey(row.Task.Id);
            if (!wasImposed && current.HasValue && current.Value.Date == d.Date) return; // inchange
            store[row.Task.Id] = d.Date;
            PlanningChanged(row.Title + " : " + what + " imposé(e) le " + d.ToString("dddd dd/MM/yyyy", fr) + ".");
        }

        private void OnCrewsChanged(CrewRow row, int crews)
        {
            savedPlanning.Crews[row.Lot] = crews;
            PlanningChanged("Lot " + row.Lot + " : " + crews + " équipe(s).");
        }

        /// <summary>Recalcule tout le planning, l'enregistre dans le projet et met a jour la simulation 4D.</summary>
        private void PlanningChanged(string message)
        {
            LoadPlanning(outcome, keepStatus: true);
            if (!string.IsNullOrEmpty(ProjectFilePath)) host.RequestSaveProject(BuildProjectFile());
            Status = message + " Planning recalculé" + (WorkPlan != null ? " : fin le " + WorkPlan.FinishDate.ToString("dd/MM/yyyy", CultureInfo.GetCultureInfo("fr-FR")) : string.Empty) +
                     " — enregistré dans le projet (PDF et Excel suivront).";
        }
        public ObservableCollection<GanttRowView> GanttRows { get; } = new ObservableCollection<GanttRowView>();
        public ObservableCollection<GanttTick> GanttMonths { get; } = new ObservableCollection<GanttTick>();
        public ObservableCollection<GanttTick> GanttWeeks { get; } = new ObservableCollection<GanttTick>();
        public double GanttWidth { get; private set; } = 600;
        public string PlanningSummary { get; private set; } = "Lancez l'analyse : le planning se calcule à partir des quantités du BOQ par niveau.";

        // Indicateurs du bandeau du planning (cartes : debut, fin, duree, taches, critiques, montant).
        private static readonly CultureInfo PlanFr = CultureInfo.GetCultureInfo("fr-FR");
        private bool HasPlan => WorkPlan != null && WorkPlan.Tasks.Count > 0;
        public string PlanStartText => HasPlan ? WorkPlan.StartDate.ToString("ddd dd/MM/yyyy", PlanFr) : "—";
        public string PlanFinishText => HasPlan ? WorkPlan.FinishDate.ToString("ddd dd/MM/yyyy", PlanFr) : "—";
        public string PlanDaysText => HasPlan ? WorkPlan.TotalDays + " j ouvrés" : "—";
        public string PlanCalendarText => HasPlan ? WorkPlan.CalendarDays + " j calendaires · " + WorkPlan.WorkingDaysPerWeek + " j/sem." : string.Empty;
        public string PlanTasksText => HasPlan ? WorkPlan.Tasks.Count.ToString(PlanFr) : "—";
        public string PlanSubTasksText => HasPlan ? WorkPlan.Tasks.Sum(t => t.SubTasks.Count) + " ouvrages" : string.Empty;
        public string PlanCriticalText => HasPlan ? WorkPlan.Tasks.Count(t => t.IsCritical).ToString(PlanFr) : "—";
        public string PlanLevelsText => HasPlan ? DanCI.BOQ.Core.Planning.PlanLevels.Build(WorkPlan).Count.ToString(PlanFr) : "—";
        public string PlanNotes => HasPlan && WorkPlan.Notes.Count > 0 ? string.Join(" ", WorkPlan.Notes) : string.Empty;
        public bool HasPlanNotes => PlanNotes.Length > 0;
        public bool HasLateSummary => !string.IsNullOrEmpty(LateSummary);
        /// <summary>Au moins une tache en retard a la date choisie (couleur du bandeau, 0.152.0).</summary>
        public bool HasLateTasks => LateSummary.StartsWith("⚠", StringComparison.Ordinal);
        public double GanttFinishLeft { get; private set; }
        public string GanttFinishLabel { get; private set; } = string.Empty;
        public DanCI.BOQ.Core.Planning.WorkPlan WorkPlan { get; private set; }

        // Tresorerie des travaux (montant par mois, courbe en S cumulee)
        public const double CashChartHeight = 120, CashColumnWidth = 64;
        public ObservableCollection<CashMonthRow> CashMonths { get; } = new ObservableCollection<CashMonthRow>();
        public string CashCurvePoints { get; private set; } = string.Empty;
        public double CashChartWidth { get; private set; }
        public bool HasCashFlow => CashMonths.Count > 0;
        public string PlanningHeader => "Planning" + (WorkPlan == null ? string.Empty : " (" + WorkPlan.TotalDays + " j)");

        private void LoadPlanning(AnalysisOutcome result, bool keepStatus = false)
        {
            GanttRows.Clear();
            GanttMonths.Clear();
            GanttWeeks.Clear();
            WorkPlan = null;
            if (result?.Boq != null && result.Boq.AllLines.Any())
            {
                DateTime start = ProjectSchedule?.StartDate?.Date ?? NextMonday();
                WorkPlan = DanCI.BOQ.Core.Planning.WorkPlanner.Build(result.Boq, levelOrder,
                    DanCI.BOQ.Core.Engine.LevelBreakdown.GroundLevel(levelOrder, result.Configuration?.Extraction),
                    result.Configuration?.Planning, start, savedPlanning, result.Inventory);
                // Suivi de chantier : l'avancement releve sur les elements alimente le Gantt (reel %, retards).
                if (WorkPlan != null && savedProgress != null && savedProgress.Elements.Count > 0)
                    DanCI.BOQ.Core.Planning.SiteTracking.ApplyToPlan(WorkPlan,
                        DanCI.BOQ.Core.Planning.SiteTracking.Build(WorkPlan, result.Boq, savedProgress, trackingDate), savedPlanning);
            }
            if (WorkPlan != null && WorkPlan.Tasks.Count > 0)
            {
                var fr = CultureInfo.GetCultureInfo("fr-FR");
                DateTime d0 = WorkPlan.StartDate, d1 = WorkPlan.FinishDate.AddDays(1);
                double X(DateTime d) => (d - d0).TotalDays * GanttPxPerDay;
                GanttWidth = Math.Max(300, X(d1) + 20);
                for (var m = new DateTime(d0.Year, d0.Month, 1); m < d1; m = m.AddMonths(1))
                {
                    DateTime a = m < d0 ? d0 : m, b = m.AddMonths(1) > d1 ? d1 : m.AddMonths(1);
                    GanttMonths.Add(new GanttTick { Left = X(a), Width = X(b) - X(a), Label = fr.TextInfo.ToTitleCase(m.ToString("MMM yyyy", fr)) });
                }
                for (DateTime w = d0.AddDays(((int)DayOfWeek.Monday - (int)d0.DayOfWeek + 7) % 7); w < d1; w = w.AddDays(7))
                {
                    GanttWeeks.Add(new GanttTick { Left = X(w), Width = 7 * GanttPxPerDay, Label = w.ToString("dd/MM", fr) });
                }
                // Choix des filtres (niveaux, lots) d'apres le planning complet.
                string keepLevel = ganttLevelFilter, keepLot = ganttLotFilter;
                GanttLevelChoices.Clear();
                GanttLevelChoices.Add(AllLevelsFilter);
                foreach (string lv in WorkPlan.Tasks.Select(x => x.Level ?? "(général)").Distinct()) GanttLevelChoices.Add(lv);
                GanttLotChoices.Clear();
                GanttLotChoices.Add(AllLotsFilter);
                foreach (var lg in WorkPlan.Tasks.GroupBy(x => x.Lot).OrderBy(g => g.Key, StringComparer.Ordinal)) GanttLotChoices.Add("Lot " + lg.Key + " — " + lg.First().LotDesignation);
                ganttLevelFilter = GanttLevelChoices.Contains(keepLevel) ? keepLevel : AllLevelsFilter;
                ganttLotFilter = GanttLotChoices.Contains(keepLot) ? keepLot : AllLotsFilter;
                Raise(nameof(GanttLevelFilter));
                Raise(nameof(GanttLotFilter));
                var filtered = DanCI.BOQ.Core.Planning.GanttRows.Build(WorkPlan, showSubTasks, PlanningByLevel, result.LevelElevations).Where(r => r.IsHeader || PassesGanttFilter(r.Task)).ToList();
                filtered = filtered.Where((r, i) => !r.IsHeader || (i + 1 < filtered.Count && !filtered[i + 1].IsHeader)).ToList();
                foreach (var r in filtered)
                {
                    if (r.IsHeader)
                    {
                        GanttRows.Add(new GanttRowView { IsHeader = true, Title = r.Title });
                        continue;
                    }
                    if (r.IsSubTask)
                    {
                        // Sous-tache : en retrait, barre fine dans la fenetre de sa tache (Task = null : ni lien, ni edition).
                        var st = r.SubTask;
                        GanttRows.Add(new GanttRowView
                        {
                            IsSubTask = true,
                            Title = "└ " + st.Name,
                            Duration = st.DurationDays + " j",
                            Start = st.Start.ToString("dd/MM/yy", fr),
                            Finish = st.Finish.ToString("dd/MM/yy", fr),
                            BarLeft = X(st.Start),
                            BarWidth = Math.Max(3, X(st.Finish.AddDays(1)) - X(st.Start)),
                            Color = "#FF" + r.Task.Color.TrimStart('#'),
                            SubElements = st.Elements,
                            Tooltip = st.Name + " (" + st.Code + ")\n" + st.Quantity.ToString("N2", fr) + " " + st.Unit.Symbol() + " · " + st.Amount.ToString("N2", fr) +
                                      "\n" + st.Start.ToString("dddd dd/MM/yyyy", fr) + " → " + st.Finish.ToString("dddd dd/MM/yyyy", fr) + " · " + st.DurationDays + " j" +
                                      "\nSous-tâche de « " + r.Task.Name + " » : placée dans sa fenêtre selon l'ordre du chantier et sa part de travail (ESTIMÉ)." +
                                      "\nClic : voir ses éléments dans Revit."
                        });
                        continue;
                    }
                    var t = r.Task;
                    var view = new GanttRowView
                    {
                        Task = t,
                        IsImposed = t.IsDurationImposed,
                        DelayText = t.DelayDays > 0 ? "+" + t.DelayDays + " j" : string.Empty,
                        Title = "Lot " + t.Lot + (t.Level != null ? " · " + t.Level : string.Empty) + " — " + t.LotDesignation +
                                (t.IsDurationImposed || t.IsStartImposed || t.IsFinishImposed ? "  ✎" : string.Empty) + (t.Conflict != null ? "  ⚠" : string.Empty),
                        Duration = t.DurationDays + " j",
                        Start = t.Start.ToString("dd/MM/yy", fr),
                        Finish = t.Finish.ToString("dd/MM/yy", fr),
                        Float = t.IsCritical ? "critique" : t.FloatDays + " j",
                        BarLeft = X(t.Start),
                        BarWidth = Math.Max(3, X(t.Finish.AddDays(1)) - X(t.Start)),
                        Color = "#FF" + t.Color.TrimStart('#'),
                        IsCritical = t.IsCritical,
                        Tooltip = t.Name + "\n" + t.Start.ToString("dddd dd/MM/yyyy", fr) + " → " + t.Finish.ToString("dddd dd/MM/yyyy", fr) +
                                  (t.Predecessors.Count > 0 ? "\nAprès : " + string.Join(", ", t.Predecessors.Select(p => p.Replace("@", " · "))) : string.Empty) +
                                  (t.DelayDays > 0 ? "\nDécalage imposé : " + t.DelayDays + " j" : string.Empty) +
                                  (t.IsStartImposed ? "\n📌 Début imposé : " + t.ImposedStart.Value.ToString("dd/MM/yyyy", fr) : string.Empty) +
                                  (t.IsFinishImposed ? "\n📌 Fin imposée : " + t.ImposedFinish.Value.ToString("dd/MM/yyyy", fr) : string.Empty) +
                                  (t.Conflict != null ? "\n⚠ " + t.Conflict : string.Empty) +
                                  "\n" + t.Basis + "\nGlisser la barre : décaler la tâche. Clic : voir ses éléments dans Revit."
                    };
                    view.DurationInput = t.DurationDays.ToString(CultureInfo.InvariantCulture);
                    view.DurationChanged = OnDurationChanged;
                    view.StartInput = t.Start.ToString("dd/MM/yy", fr);
                    view.FinishInput = t.Finish.ToString("dd/MM/yy", fr);
                    view.IsStartImposed = t.IsStartImposed;
                    view.IsFinishImposed = t.IsFinishImposed;
                    view.HasConflict = t.Conflict != null;
                    view.StartChanged = OnStartChanged;
                    view.FinishChanged = OnFinishChanged;
                    view.ProgressInput = t.ActualPercent.HasValue ? t.ActualPercent.Value.ToString("0", CultureInfo.InvariantCulture) : string.Empty;
                    view.ProgressChanged = OnProgressChanged;
                    view.ProgressWidth = t.ActualPercent.HasValue ? view.BarWidth * t.ActualPercent.Value / 100.0 : 0;
                    if (t.BaselineStart.HasValue && t.BaselineFinish.HasValue)
                    {
                        view.HasBaseline = true;
                        view.BaselineLeft = X(t.BaselineStart.Value);
                        view.BaselineWidth = Math.Max(3, X(t.BaselineFinish.Value.AddDays(1)) - X(t.BaselineStart.Value));
                        int slip = t.SlipDays ?? 0;
                        view.SlipText = slip == 0 ? "= réf." : (slip > 0 ? "+" : "") + slip + " j / réf.";
                    }
                    GanttRows.Add(view);
                }
                // Liens de precedence entre les taches visibles (fin -> debut), coudes, fleche ; rouges sur le chemin critique.
                GanttLinks.Clear();
                var index = new Dictionary<string, int>();
                for (int i = 0; i < GanttRows.Count; i++) if (GanttRows[i].Task != null) index[GanttRows[i].Task.Id] = i;
                var inv = CultureInfo.InvariantCulture;
                foreach (var row in GanttRows.Where(x => x.Task != null))
                {
                    foreach (string pid in row.Task.Predecessors)
                    {
                        if (!index.TryGetValue(pid, out int pi)) continue;
                        var pred = GanttRows[pi];
                        double x1 = pred.BarLeft + pred.BarWidth, y1 = pi * 26 + 12, x2 = row.BarLeft, y2 = index[row.Task.Id] * 26 + 12;
                        double xm = Math.Max(x1 + 4, Math.Min(x2 - 5, x1 + 8));
                        bool critical = pred.Task.IsCritical && row.Task.IsCritical;
                        GanttLinks.Add(new GanttLinkView
                        {
                            FromId = pred.Task.Id,
                            ToId = row.Task.Id,
                            Data = string.Format(inv, "M {0:0.#},{1:0.#} H {2:0.#} V {3:0.#} H {4:0.#}", x1, y1, xm, y2, x2 - 1),
                            Arrow = string.Format(inv, "M {0:0.#},{1:0.#} L {2:0.#},{3:0.#} L {0:0.#},{4:0.#} Z", x2 - 6, y2 - 3.5, x2, y2, y2 + 3.5),
                            Color = critical ? "#FFFF4D6D" : "#FF8A99AD",
                            Thickness = critical ? 1.6 : 1
                        });
                    }
                }
                GanttFinishLeft = X(d1) - 6;
                GanttFinishLabel = "Fin " + WorkPlan.FinishDate.ToString("dd/MM/yyyy", fr);
                PlanningSummary = "Du " + d0.ToString("dddd dd/MM/yyyy", fr) + " au " + WorkPlan.FinishDate.ToString("dddd dd/MM/yyyy", fr) + " — " +
                                  WorkPlan.TotalDays + " jours ouvrés (" + WorkPlan.WorkingDaysPerWeek + " j/semaine), " + WorkPlan.CalendarDays + " jours calendaires, " +
                                  WorkPlan.Tasks.Count + " tâches dont " + WorkPlan.Tasks.Count(x => x.IsCritical) + " critiques, " +
                                  WorkPlan.Tasks.Sum(x => x.SubTasks.Count) + " sous-tâches (ouvrages)." +
                                  (WorkPlan.Notes.Count > 0 ? " " + string.Join(" ", WorkPlan.Notes) : string.Empty);
            }
            GanttMilestones.Clear();
            if (WorkPlan != null && WorkPlan.Tasks.Count > 0)
            {
                int k = 0;
                foreach (var m in WorkPlan.Milestones.OrderBy(x => x.Date))
                {
                    GanttMilestones.Add(new GanttMilestoneView
                    {
                        Left = (m.Date.AddDays(1) - WorkPlan.StartDate).TotalDays * ganttPxPerDay - 7,
                        Top = (k++ % 3) * 18,
                        Label = m.Name + " · " + m.Date.ToString("dd/MM/yy", CultureInfo.GetCultureInfo("fr-FR")),
                        Tooltip = m.Name + " — " + m.Date.ToString("dddd dd MMMM yyyy", CultureInfo.GetCultureInfo("fr-FR"))
                    });
                }
            }
            CrewRows.Clear();
            if (WorkPlan != null)
            {
                foreach (var g in WorkPlan.Tasks.Where(t => t.Lot != "00").GroupBy(t => t.Lot).OrderBy(g => g.Key, StringComparer.Ordinal))
                {
                    var c = new CrewRow { Lot = g.Key, Label = "Lot " + g.Key + " — " + g.First().LotDesignation, Color = "#FF" + g.First().Color.TrimStart('#') };
                    c.Init(g.First().Crews);
                    c.Changed = OnCrewsChanged;
                    CrewRows.Add(c);
                }
                planCursorDay = Math.Min(planCursorDay, WorkPlan.TotalDays);
                DanCI.BOQ.UI.Chart.ViewChartViewModel.Current.SetPlan(WorkPlan);
                if (!panelLinked)
                {
                    panelLinked = true;
                    // La simulation 4D du panneau fait avancer le curseur du Gantt (et inversement).
                    panelDayHandler = (o, e) =>
                    {
                        if (detached || e.PropertyName != nameof(DanCI.BOQ.UI.Chart.ViewChartViewModel.Day)) return;
                        int d = DanCI.BOQ.UI.Chart.ViewChartViewModel.Current.Day;
                        if (d != planCursorDay) PlanCursorDay = d;
                    };
                    DanCI.BOQ.UI.Chart.ViewChartViewModel.Current.PropertyChanged += panelDayHandler;
                }
                UpdateLateness();
            }
            Raise(nameof(CursorLeft));
            Raise(nameof(CursorDateText));
            Raise(nameof(PlanCursorDay));
            CashMonths.Clear();
            CashCurvePoints = string.Empty;
            if (WorkPlan != null && WorkPlan.TotalAmount > 0m)
            {
                var fr = CultureInfo.GetCultureInfo("fr-FR");
                var months = WorkPlan.CashFlow();
                decimal max = months.Max(m => m.Amount);
                var pts = new List<string> { "0," + CashChartHeight.ToString(CultureInfo.InvariantCulture) };
                for (int i = 0; i < months.Count; i++)
                {
                    var m = months[i];
                    CashMonths.Add(new CashMonthRow
                    {
                        Month = fr.TextInfo.ToTitleCase(m.Month.ToString("MMM yy", fr)),
                        Amount = m.Amount.ToString("N0", fr),
                        Cumulative = m.Cumulative.ToString("N0", fr),
                        Share = (m.CumulativeShare * 100m).ToString("0", fr) + " %",
                        BarHeight = max > 0 ? (double)(m.Amount / max) * (CashChartHeight - 10) : 0
                    });
                    double x = (i + 1) * CashColumnWidth, y = CashChartHeight - (double)m.CumulativeShare * (CashChartHeight - 6);
                    pts.Add(x.ToString("0.#", CultureInfo.InvariantCulture) + "," + y.ToString("0.#", CultureInfo.InvariantCulture));
                }
                CashCurvePoints = string.Join(" ", pts);
                CashChartWidth = months.Count * CashColumnWidth;
            }
            foreach (string p in new[] { nameof(CashCurvePoints), nameof(CashChartWidth), nameof(HasCashFlow) }) Raise(p);
            foreach (string p in new[] { nameof(GanttWidth), nameof(PlanningSummary), nameof(GanttFinishLeft), nameof(GanttFinishLabel), nameof(WorkPlan), nameof(PlanningHeader),
                                         nameof(PlanStartText), nameof(PlanFinishText), nameof(PlanDaysText), nameof(PlanCalendarText), nameof(PlanTasksText),
                                         nameof(PlanSubTasksText), nameof(PlanCriticalText), nameof(PlanLevelsText), nameof(PlanNotes), nameof(HasPlanNotes) })
            {
                Raise(p);
            }
            RefreshTracking();
        }

        private static DateTime NextMonday()
        {
            DateTime d = DateTime.Today.AddDays(1);
            while (d.DayOfWeek != DayOfWeek.Monday) d = d.AddDays(1);
            return d;
        }

        private void LoadLayers(IReadOnlyList<ElementQuantity> layers)
        {
            LayerGroups.Clear();
            SelectedLayerGroup = null;
            var rows = DanCI.BOQ.Core.Extraction.LayerSummary.Build(layers ?? new ElementQuantity[0]);
            foreach (var r in rows)
            {
                LayerGroups.Add(new LayerGroupRow(r));
            }
            LayersTotalText = rows.Count == 0
                ? "Aucun mur, sol, toit ou plafond composite dans la portée analysée (ou décomposition désactivée dans extraction.json, « couches »)."
                : rows.Count + " matériau(x) dans " + rows.Sum(r => r.LayerCount) + " couche(s) d'éléments — total " +
                  rows.Sum(r => r.AreaM2).ToString("N2", CultureInfo.GetCultureInfo("fr-FR")) + " m², " +
                  rows.Sum(r => r.VolumeM3).ToString("N3", CultureInfo.GetCultureInfo("fr-FR")) + " m³ (tous matériaux confondus).";
            Raise(nameof(LayersHeader));
            Raise(nameof(LayersTotalText));
        }

        public string FooterText => outcome == null ? string.Empty :
            outcome.DocumentTitle + " — portée : " + outcome.ScopeDescription + " — " + outcome.Quantities.Count +
            " quantités — " + outcome.Duration.TotalSeconds.ToString("0.0", Fr) + " s — lecture seule, modèle non modifié";

        public ICommand AnalyzeCommand { get; }
        public ICommand ExportCommand { get; }

        /// <summary>Devis Word seul (.docx), ouvert dans Word.</summary>
        public ICommand ExportWordCommand { get; }
        public ICommand ExportIllustratedCommand { get; }
        public ICommand PreviewCommand { get; }
        public ICommand SelectLineCommand { get; }
        public ICommand SelectContributionCommand { get; }
        public ICommand SelectFindingCommand { get; }
        public ICommand SelectExcludedCommand { get; }

        /// <summary>Niveaux dans l'ordre des altitudes (onglet « Par niveau »).</summary>
        private List<string> levelOrder = new List<string>();

        public void SetLevels(IEnumerable<string> names)
        {
            levelOrder = (names ?? Enumerable.Empty<string>()).Distinct().ToList();
            var previous = new HashSet<string>(Levels.Where(l => l.IsChecked).Select(l => l.Name));
            Levels.Clear();
            foreach (string n in names.Distinct().OrderBy(n => n, StringComparer.CurrentCulture))
            {
                Levels.Add(new LevelItem { Name = n, IsChecked = previous.Contains(n) });
            }
        }

        public AnalysisScope CurrentScope() => new AnalysisScope
        {
            Mode = SelectedScope?.Mode ?? ScopeMode.Modele,
            Levels = Levels.Where(l => l.IsChecked).Select(l => l.Name).ToList(),
            Phase = SelectedPhase == AllPhases ? null : SelectedPhase,
            IncludeDemolition = IncludeDemolition,
            Links = Links.Where(l => l.IsChecked).Select(l => l.Name).ToList()
        };

        /// <summary>Affiche le resultat d'une analyse (appele par l'hote, sur le fil de la fenetre).</summary>
        public void Apply(AnalysisOutcome result)
        {
            IsBusy = false;
            if (result == null)
            {
                return;
            }
            if (result.Failure != null)
            {
                Status = result.Failure;
                if (result.Boq == null)
                {
                    pendingRibbonAction = null;   // 0.177.0 : pas de BOQ, l'action du ruban est abandonnee (le message d'echec reste affiche)
                    return;
                }
            }
            outcome = result;
            Lines.Clear();
            Findings.Clear();
            Excluded.Clear();
            string currency = result.Boq?.Currency.ToString() ?? "USD";
            if (result.Boq != null)
            {
                // Lots ranges par corps d'etat (Gros oeuvre, puis Second oeuvre...), ordre du catalogue ensuite.
                foreach (BoqLotResult lot in result.Boq.Lots.Select((l, i) => (l, i))
                             .OrderBy(x => Trades.Order(x.l.Trade ?? Trades.Of(x.l.Code))).ThenBy(x => x.i).Select(x => x.l))
                {
                    foreach (BoqLine line in lot.Lines)
                    {
                        Lines.Add(new LineRow(lot, line, currency));
                    }
                }
                foreach (ExcludedQuantity x in result.Boq.Excluded)
                {
                    Excluded.Add(new ExcludedRow(x));
                }
            }
            foreach (var f in result.Audit?.Findings ?? new List<DanCI.BOQ.Core.Audit.AuditFinding>())
            {
                Findings.Add(new FindingRow(f));
            }
            SelectedLine = null;
            LoadModelCheck(result);
            RefreshApproval();
            LoadLayers(result.Layers);
            try { RoomBook.Load(result.Rooms ?? new DanCI.BOQ.Core.Rooms.RoomRecord[0], result.Quantities, levelOrder); }
            catch (Exception ex) { DanCI.BOQ.Core.Diagnostics.BoqLog.Error("Carnet des pièces non chargé.", ex); }
            try { BarSchedule.Load(result.Quantities, levelOrder); }
            catch (Exception ex) { DanCI.BOQ.Core.Diagnostics.BoqLog.Error("Ferraillage non chargé.", ex); }
            Settings.SetVrdTypes(result.Boq);
            LoadInventory(result);
            LoadLevels(result);
            LoadLevelBoq(result);
            LoadBpu(result);
            LoadDescriptiveAndTimes(result);
            LoadSubDetail(result, fillInputs: true);
            LoadPlanning(result);
            Amendments.Refresh(result, ProjectFilePath, ProjectIdentity);   // 0.132.0 (erreurs absorbees)
            RefreshCashflow();                                               // 0.134.0 (erreurs absorbees)
            RefreshSupply();                                                 // 0.135.0 (erreurs absorbees)
            RefreshDiary();                                                  // 0.136.0 (erreurs absorbees)
            RefreshReserves();                                               // 0.137.0 (erreurs absorbees)
            RefreshSubcontracts();                                           // 0.138.0 (erreurs absorbees)
            RefreshMeetings();                                               // 0.139.0 (erreurs absorbees)
            RefreshSiteReport();                                             // 0.141.0 (erreurs absorbees)
            RefreshDocuments();                                              // 0.143.0 (erreurs absorbees)
            RefreshTender();                                                 // 0.168.0
            DashboardViewModel dash = DashboardViewModel.Empty;
            if (result.Boq != null)
            {
                var board = DanCI.BOQ.Core.Dashboard.BoqDashboard.Build(result.Boq, result.Audit, result.Quantities, ProjectIdentity,
                    new DanCI.BOQ.Core.Dashboard.DashboardOptions { ExchangeRateDate = result.Configuration?.Settings?.ExchangeRate?.Date });
                dash = DashboardViewModel.From(board, ProjectIdentity?.Name ?? result.DocumentTitle);
                // Visuels du tableau de bord (0.121.0) : memes chiffres que le BOQ par niveau, le planning et la charte.
                // Garde-fou (0.122.1) : un visuel qui ne se calcule pas ne doit jamais faire tomber l'analyse ni Revit.
                try
                {
                    var visualBlocks = DanCI.BOQ.Core.Engine.LevelBreakdown.Build(result.Boq, levelOrder, null, null, null,
                        DanCI.BOQ.Core.Engine.LevelBreakdown.GroundLevel(levelOrder, result.Configuration?.Extraction));
                    dash.Visuals = DanCI.BOQ.Core.Dashboard.DashboardVisuals.Build(visualBlocks, result.LevelElevations, board, WorkPlan,
                        ModelCheck?.Score, result.Boq.Currency.ToString());
                }
                catch (Exception ex)
                {
                    DanCI.BOQ.Core.Diagnostics.BoqLog.Error("Visuels du tableau de bord non calculés.", ex);
                    dash.Visuals = null;
                }
                try
                {
                    dash.Scene = dash.Visuals == null ? DashboardScene.Empty : new DashboardScene(dash.Visuals);
                    if (dash.Visuals != null) dash.Scene.SetWeatherSources(LoadDiaryForWeather(), result.Site);   // 0.142.0
                }
                catch (Exception ex)
                {
                    DanCI.BOQ.Core.Diagnostics.BoqLog.Error("Cartes du tableau de bord non calculées.", ex);
                    dash.Scene = DashboardScene.Empty;
                }
            }
            if (Dashboard != null && !ReferenceEquals(Dashboard.Scene, dash.Scene)) { Dashboard.Scene?.Stop(); Dashboard.Scene?.StopTour(); }
            Dashboard = dash;
            BuildTicker(result);
            if (result.Failure == null)
            {
                Status = "Analyse terminée : " + Lines.Count + " ligne(s), " + Findings.Count + " constat(s) d'audit.";
            }
            foreach (string p in new[] { nameof(Currency), nameof(WorksTotal), nameof(Markups), nameof(TotalExcludingVat), nameof(Vat),
                                         nameof(TotalIncludingVat), nameof(SecondaryTotal), nameof(AmountWords), nameof(IsIncomplete), nameof(IncompleteText),
                                         nameof(ReliabilityText), nameof(AuditHeader), nameof(ExcludedHeader), nameof(FooterText), nameof(Fingerprint),
                                         nameof(BoqArticleCount), nameof(BoqLotCount), nameof(BoqUnpricedCount) })
            {
                Raise(p);
            }
            CommandManager.InvalidateRequerySuggested();
            RunPendingRibbonAction();
        }

        /// <summary>Action demandee depuis le ruban, en attente de la fin de l'analyse (0.177.0).</summary>
        private (ICommand Command, string Label)? pendingRibbonAction;

        /// <summary>
        /// 0.177.0 : lance une commande de la fenetre (export, Studio 4D) demandee depuis le ruban. Si le BOQ
        /// n'est pas encore calcule, l'analyse est lancee d'abord, puis la commande suit automatiquement.
        /// </summary>
        public void RunWhenReady(ICommand command, string label)
        {
            if (command == null) return;
            if (!IsBusy && command.CanExecute(null))
            {
                pendingRibbonAction = null;
                command.Execute(null);
                return;
            }
            pendingRibbonAction = (command, label);
            if (IsBusy)
            {
                Status = "« " + label + " » suivra la fin de l'analyse en cours…";
                return;
            }
            Analyze();
            Status = "Analyse du modèle avant « " + label + " »…";
        }

        /// <summary>Apres une analyse : execute l'action du ruban en attente, ou dit pourquoi elle ne peut pas l'etre.</summary>
        private void RunPendingRibbonAction()
        {
            if (pendingRibbonAction == null) return;
            var (command, label) = pendingRibbonAction.Value;
            pendingRibbonAction = null;
            System.Windows.Threading.Dispatcher.CurrentDispatcher.BeginInvoke(System.Windows.Threading.DispatcherPriority.ApplicationIdle, new Action(() =>
            {
                if (command.CanExecute(null)) command.Execute(null);
                else Status = "« " + label + " » impossible pour l'instant : " +
                              (outcome?.Boq == null ? "le BOQ n'a pas été calculé (voir l'onglet Audit)." : "le planning est vide (aucune tâche).");
            }));
        }

        private void Analyze()
        {
            ExtractionChangedSinceAnalysis = false;
            IsBusy = true;
            Status = "Analyse en cours…";
            host.RequestAnalysis(CurrentScope(), CurrentManualLines());
        }

        private void Select(IReadOnlyCollection<ElementRef> ids)
        {
            if (ids == null || ids.Count == 0)
            {
                return;
            }
            Status = "Sélection de " + ids.Count + " élément(s) dans Revit…";
            host.RequestSelection(ids);
        }

        private string Money(decimal? value) => value.HasValue ? value.Value.ToString("N2", Fr) + " " + Currency : string.Empty;
    }
}

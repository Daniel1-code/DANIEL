using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Reflection;
using Autodesk.Revit.DB;
using Autodesk.Revit.UI;
using DanCI.BOQ.Core.Audit;
using DanCI.BOQ.Core.Configuration;
using DanCI.BOQ.Core.Diagnostics;
using DanCI.BOQ.Core.Engine;
using DanCI.BOQ.Core.Extraction;
using DanCI.BOQ.Core.Model;
using DanCI.BOQ.Export.Csv;
using DanCI.BOQ.RevitAdapter.Extraction;
using DanCI.BOQ.UI.ViewModels;

namespace DanCI.BOQ.Addin.Analysis
{
    /// <summary>
    /// Analyse complete : configuration -&gt; extraction (lecture seule) -&gt; moteur -&gt; audit.
    /// Partagee par la fenetre et par la commande de diagnostic.
    /// </summary>
    internal static class AnalysisService
    {
        public static string ConfigDirectory =>
            Path.Combine(Path.GetDirectoryName(Assembly.GetExecutingAssembly().Location), "config");

        /// <summary>Doit etre appele dans le contexte API Revit. Peut lever OperationCanceledException.</summary>
        public static AnalysisOutcome Run(UIDocument uidoc, AnalysisScope scope, IReadOnlyList<ManualLine> manualLines, IProgressSink progress,
            string priceLibraryPath = null, ProjectEstimate estimate = null, ProjectExtraction projectExtraction = null)
        {
            Document doc = uidoc.Document;
            LoadResult load = LoadConfiguration(priceLibraryPath, estimate);
            ExtractionSettings extraction = load.Configuration?.Extraction ?? new ExtractionSettings();
            // Reglages du metre propres au projet (terrain naturel, foisonnement, ouvrages...).
            projectExtraction?.ApplyTo(extraction);

            var request = new ExtractionRequest
            {
                Scope = scope ?? new AnalysisScope(),
                ActiveView = uidoc.ActiveView,
                Selection = uidoc.Selection.GetElementIds()
            };
            if (request.Scope.Mode == ScopeMode.VueActive && !IsModelView(request.ActiveView))
            {
                return new AnalysisOutcome
                {
                    DocumentTitle = doc.Title,
                    ScopeDescription = request.Scope.Describe(),
                    Failure = "Portée « vue active » : la vue « " + request.ActiveView?.Name +
                              " » n'est pas une vue du modèle (nomenclature, feuille, légende…). Activez un plan, une coupe ou une vue 3D."
                };
            }
            if (request.Scope.Mode == ScopeMode.Selection && request.Selection.Count == 0)
            {
                return new AnalysisOutcome
                {
                    DocumentTitle = doc.Title,
                    ScopeDescription = request.Scope.Describe(),
                    Failure = "Portée « sélection » : aucun élément n'est sélectionné dans Revit."
                };
            }

            BoqLog.Info("Analyse : " + doc.Title + " — portée " + request.Scope.Describe());
            ExtractionReport report = ModelExtractor.Extract(doc, extraction, load.Configuration?.SteelProfiles, request, progress);
            if (projectExtraction?.LegacyEstimatesIgnored == true)
            {
                report.Notes.Add(new BoqIssue(IssueSeverity.Info, "REGLAGES_PROJET_ANCIENS",
                    "Réglages du métré de ce projet enregistrés avant la version 0.117.0 : leurs cases « estimer » (finitions, plinthes, fouilles, " +
                    "volumes enterrés, décapage, pleine masse) sont ignorées — rien n'est estimé hors coffrage et armatures. " +
                    "Pour en réactiver une : Paramètres du projet > Réglages du métré, cochez-la puis enregistrez."));
            }
            progress.Report("Calcul du BOQ et audit", 0, 0);

            BoqResult boq = null;
            string failure = null;
            if (load.HasErrors)
            {
                failure = "Configuration invalide : BOQ non calculé. Voir l'onglet Audit (" + load.Issues.Count(i => i.Severity == IssueSeverity.Error) + " erreur(s)).";
            }
            else
            {
                try
                {
                    boq = new BoqEngine().Build(report.Quantities, load.Configuration, manualLines);
                }
                catch (BoqConfigurationException ex)
                {
                    failure = "Configuration invalide : BOQ non calculé.";
                    load.Issues.AddRange(ex.Issues);
                }
            }

            // Constats : modele (extraction) + configuration si le moteur ne l'a pas deja rapportee.
            List<BoqIssue> facts = report.Notes.Concat(boq == null ? load.Issues : load.Issues.Where(i => i.Code == "FICHIER_ABSENT" || i.Code == "JSON_INVALIDE")).ToList();
            AuditReport audit = BoqAuditor.Run(report.Quantities, facts, boq, extraction);

            BoqLog.Info("Analyse terminée : " + report.Quantities.Count + " quantités, " + (boq?.AllLines.Count() ?? 0) +
                        " lignes, " + audit.ErrorCount + " erreur(s) d'audit, " + report.Duration.TotalSeconds.ToString("0.0", CultureInfo.InvariantCulture) + " s.");

            return new AnalysisOutcome
            {
                DocumentTitle = doc.Title,
                Site = SiteOf(doc),
                ScopeDescription = request.Scope.Describe(),
                Boq = boq,
                Audit = audit,
                Quantities = report.Quantities,
                RevitTotals = report.RevitTotals,
                Layers = report.Layers,
                Inventory = report.Materials,
                Rooms = report.Rooms,
                LevelElevations = LevelElevations(doc),
                ConfigurationIssues = load.Issues,
                Configuration = load.Configuration,
                ModelFacts = facts,
                ManualLines = manualLines ?? new ManualLine[0],
                Duration = report.Duration,
                Failure = failure
            };
        }

        /// <summary>
        /// Metre d'un fichier IFC (ArchiCAD, Tekla, Allplan...) : quantites de base de l'IFC -> moteur -> audit,
        /// avec les prix et parametres du projet ouvert dans la fenetre. Ne touche pas au modele Revit.
        /// </summary>
        public static AnalysisOutcome RunIfc(string path, IReadOnlyList<ManualLine> manualLines, string priceLibraryPath = null, ProjectEstimate estimate = null)
        {
            DateTime start = DateTime.Now;
            LoadResult load = LoadConfiguration(priceLibraryPath, estimate);
            ExtractionSettings extraction = load.Configuration?.Extraction ?? new ExtractionSettings();
            BoqLog.Info("Analyse IFC : " + path);
            DanCI.BOQ.Core.Ifc.IfcExtraction x = DanCI.BOQ.Core.Ifc.IfcQuantityExtractor.Extract(DanCI.BOQ.Core.Ifc.IfcStepReader.Load(path), extraction);
            BoqResult boq = null;
            string failure = null;
            if (load.HasErrors)
            {
                failure = "Configuration invalide : BOQ non calculé. Voir l'onglet Audit.";
            }
            else
            {
                try { boq = new BoqEngine().Build(x.Quantities, load.Configuration, manualLines); }
                catch (BoqConfigurationException ex) { failure = "Configuration invalide : BOQ non calculé."; load.Issues.AddRange(ex.Issues); }
            }
            List<BoqIssue> facts = x.Notes.Concat(boq == null ? load.Issues : load.Issues.Where(i => i.Code == "FICHIER_ABSENT" || i.Code == "JSON_INVALIDE")).ToList();
            AuditReport audit = BoqAuditor.Run(x.Quantities, facts, boq, extraction);
            BoqLog.Info("Analyse IFC terminée : " + x.ElementCount + " éléments, " + x.Quantities.Count + " quantités, " + x.WithoutQuantities + " sans quantités.");
            return new AnalysisOutcome
            {
                DocumentTitle = string.IsNullOrWhiteSpace(x.ProjectName) ? Path.GetFileNameWithoutExtension(path) : x.ProjectName,
                ScopeDescription = "Fichier IFC « " + Path.GetFileName(path) + " » (" + x.Schema + (string.IsNullOrWhiteSpace(x.Application) ? string.Empty : ", " + x.Application) +
                                   ") — " + x.ElementCount + " élément(s), quantités de base de l'IFC",
                Boq = boq,
                Audit = audit,
                Quantities = x.Quantities,
                LevelElevations = x.LevelElevations,
                ConfigurationIssues = load.Issues,
                Configuration = load.Configuration,
                ModelFacts = facts,
                ManualLines = manualLines ?? new ManualLine[0],
                Duration = DateTime.Now - start,
                Failure = failure
            };
        }

        /// <summary>Contexte d'export d'une analyse IFC (pas de document Revit : ni images de conception ni donnees du fichier projet Revit).</summary>
        public static DanCI.BOQ.Export.ExportContext BuildIfcExportContext(AnalysisOutcome outcome, DanCI.BOQ.Core.Model.ProjectInfo identity,
            CoverSettings cover, DanCI.BOQ.Core.Planning.ProjectSchedule schedule) => new DanCI.BOQ.Export.ExportContext
            {
                LicenseNotice = AddinLicense.Current.ExportNotice,
                LicensedTo = AddinLicense.Current.ExportLicensee,
                Schedule = schedule,
                Project = identity ?? new DanCI.BOQ.Core.Model.ProjectInfo { Name = outcome.DocumentTitle },
                Cover = cover ?? new CoverSettings(),
                Boq = outcome.Boq,
                Audit = outcome.Audit,
                Configuration = outcome.Configuration,
                Quantities = outcome.Quantities,
                RevitTotals = outcome.RevitTotals,
                LevelElevations = outcome.LevelElevations,
                LevelOrder = outcome.LevelElevations.OrderBy(kv => kv.Value).Select(kv => kv.Key).ToList(),
                DocumentTitle = outcome.DocumentTitle,
                ScopeDescription = outcome.ScopeDescription,
                GeneratedAt = DateTime.Now,
                LogoPath = new[] { "logo.png", "logo.jpg" }.Select(n => Path.Combine(ConfigDirectory, n)).FirstOrDefault(File.Exists)
            };

        /// <summary>Exports d'une analyse IFC : a cote du fichier IFC s'il est inscriptible, sinon Documents\DanCI\BOQ.</summary>
        public static DanCI.BOQ.Export.ExportResult ExportIfc(string ifcPath, AnalysisOutcome outcome, DanCI.BOQ.Core.Model.ProjectInfo identity, CoverSettings cover,
            DanCI.BOQ.Core.Planning.ProjectSchedule schedule)
        {
            DanCI.BOQ.Export.ExportContext ctx = BuildIfcExportContext(outcome, identity, cover, schedule);
            string folder = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments), "DanCI", "BOQ");
            try
            {
                string dir = Path.GetDirectoryName(ifcPath);
                string probe = Path.Combine(dir, ".danci-ecriture-" + Guid.NewGuid().ToString("N"));
                File.WriteAllText(probe, string.Empty);
                File.Delete(probe);
                folder = dir;
            }
            catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException) { BoqLog.Warn("Dossier de l'IFC non inscriptible : " + ex.Message); }
            Directory.CreateDirectory(folder);
            string stem = SafeName(Path.GetFileNameWithoutExtension(ifcPath)) + "_DanCI_IFC_" + DateTime.Now.ToString("yyyyMMdd-HHmmss", CultureInfo.InvariantCulture);
            DanCI.BOQ.Export.ExportResult result = DanCI.BOQ.Export.BoqExporter.ExportAll(ctx, folder, stem);
            if (outcome.Audit != null)
            {
                string audit = Path.Combine(folder, stem + "_audit.csv");
                AuditCsvWriter.WriteFile(audit, outcome.Audit, CsvFormat.ExcelFrancais);
                result.Files.Add(audit);
            }
            BoqLog.Info("Export IFC : " + string.Join(" ; ", result.Files));
            return result;
        }

        /// <summary>Configuration de l'installation + bibliotheque de prix et parametres de devis du projet.</summary>
        public static LoadResult LoadConfiguration(string priceLibraryPath, ProjectEstimate estimate)
        {
            LoadResult load = ConfigurationLoader.LoadDirectory(ConfigDirectory);
            UsePriceLibrary(load, priceLibraryPath);
            ProjectOverrides.ApplyEstimate(load, estimate);
            return load;
        }

        /// <summary>
        /// Remplace la bibliotheque de l'installation par celle du projet. Bibliotheque choisie mais
        /// introuvable ou illisible : ERREUR (jamais de repli silencieux sur d'autres prix).
        /// </summary>
        /// <summary>Region du projet ouvert (coefficient de la bibliotheque de l'entreprise) ; tenue a jour par la fenetre.</summary>
        public static string PriceRegion { get; set; }

        /// <summary>Derniere lecture de la bibliotheque de l'entreprise (pour l'affichage).</summary>
        public static DanCI.BOQ.Core.Pricing.SharedLibraryState SharedState { get; private set; }

        /// <summary>
        /// Prix : bibliotheque du projet si elle est choisie ; sinon celle de l'ENTREPRISE si le poste en a une
        /// (dossier partage, ou sa copie locale) ; sinon celle de l'installation.
        /// </summary>
        public static void UsePriceLibrary(LoadResult load, string path)
        {
            if (load?.Configuration == null)
            {
                return;
            }
            if (string.IsNullOrWhiteSpace(path))
            {
                UseSharedLibrary(load);
                return;
            }
            if (!File.Exists(path))
            {
                load.Issues.Add(new BoqIssue(IssueSeverity.Error, "BIBLIOTHEQUE_INTROUVABLE",
                    "Bibliothèque de prix du projet introuvable : " + path + ". Choisissez-en une autre ou revenez à celle de l'installation."));
                return;
            }
            var issues = new List<BoqIssue>();
            DanCI.BOQ.Core.Pricing.PriceLibrary lib = DanCI.BOQ.Core.Pricing.PriceLibraryStore.Load(path, issues);
            load.Issues.AddRange(issues);
            if (lib == null)
            {
                return;
            }
            load.Configuration.Prices = lib;
            // Revalidation des prix contre le catalogue, avec la bibliotheque du projet.
            load.Issues.RemoveAll(i => i.File == BoqConfiguration.PricesFileName);
            load.Issues.AddRange(ConfigurationValidator.Validate(load.Configuration).Where(i => i.File == BoqConfiguration.PricesFileName));
            BoqLog.Info("Bibliothèque de prix du projet : " + path + " (" + lib.Prices.Count + " prix).");
        }

        private static void UseSharedLibrary(LoadResult load)
        {
            string shared = DanCI.BOQ.Core.Pricing.SharedPriceLibrary.LoadSettings().Path;
            if (string.IsNullOrWhiteSpace(shared))
            {
                SharedState = null;
                return;
            }
            DanCI.BOQ.Core.Pricing.SharedLibraryState state = DanCI.BOQ.Core.Pricing.SharedPriceLibrary.Load(shared);
            SharedState = state;
            if (!state.IsAvailable)
            {
                load.Issues.Add(new BoqIssue(IssueSeverity.Error, "BIBLIOTHEQUE_ENTREPRISE_INACCESSIBLE",
                    "Bibliothèque de prix de l'entreprise inaccessible (" + state.Error + ") et aucune copie locale : prix de l'installation utilisés. Vérifiez le dossier partagé."));
                return;
            }
            if (state.FromCache)
            {
                load.Issues.Add(new BoqIssue(IssueSeverity.Warning, "BIBLIOTHEQUE_ENTREPRISE_COPIE",
                    "Dossier partagé inaccessible (" + state.Error + ") : prix lus dans la copie locale de la bibliothèque de l'entreprise du " +
                    state.CacheDate?.ToString("dd/MM/yyyy HH:mm", System.Globalization.CultureInfo.GetCultureInfo("fr-FR")) + "."));
            }
            load.Configuration.Prices = DanCI.BOQ.Core.Pricing.SharedPriceLibrary.ForRegion(state.Library, PriceRegion, out decimal k);
            load.Issues.RemoveAll(i => i.File == BoqConfiguration.PricesFileName);
            load.Issues.AddRange(ConfigurationValidator.Validate(load.Configuration).Where(i => i.File == BoqConfiguration.PricesFileName));
            BoqLog.Info("Bibliothèque de l'entreprise : " + shared + " (v" + state.Library.Version + ", " + state.Library.Prices.Count + " prix" +
                        (k != 1m ? ", région " + PriceRegion + " × " + k : string.Empty) + (state.FromCache ? ", copie locale" : string.Empty) + ").");
        }

        /// <summary>
        /// Recalcule BOQ et audit avec d'autres forfaits, sur les quantites deja extraites :
        /// pas d'acces au modele, resultat identique a une reanalyse si le modele n'a pas change.
        /// </summary>
        public static AnalysisOutcome Recompute(AnalysisOutcome previous, IReadOnlyList<ManualLine> manualLines, string priceLibraryPath = null,
            ProjectEstimate estimate = null)
        {
            if (previous?.Configuration == null || previous.Boq == null)
            {
                return new AnalysisOutcome { Failure = "Lancez d'abord une analyse." };
            }
            // Configuration relue (bibliotheque de prix eventuellement changee), quantites conservees.
            LoadResult load = LoadConfiguration(priceLibraryPath, estimate);
            if (load.HasErrors)
            {
                return new AnalysisOutcome
                {
                    Failure = "Configuration invalide : " + string.Join(" | ", load.Issues.Where(i => i.Severity == IssueSeverity.Error).Take(3).Select(i => i.Message))
                };
            }
            BoqResult boq;
            try
            {
                boq = new BoqEngine().Build(previous.Quantities, load.Configuration, manualLines);
            }
            catch (BoqConfigurationException ex)
            {
                return new AnalysisOutcome { Failure = "Configuration invalide : " + ex.Message };
            }
            AuditReport audit = BoqAuditor.Run(previous.Quantities, previous.ModelFacts, boq, load.Configuration.Extraction);
            return new AnalysisOutcome
            {
                DocumentTitle = previous.DocumentTitle,
                Site = previous.Site,
                ScopeDescription = previous.ScopeDescription,
                Boq = boq,
                Audit = audit,
                Quantities = previous.Quantities,
                RevitTotals = previous.RevitTotals,
                Layers = previous.Layers,
                Inventory = previous.Inventory,
                Rooms = previous.Rooms,
                LevelElevations = previous.LevelElevations,
                ConfigurationIssues = load.Issues,
                Configuration = load.Configuration,
                ModelFacts = previous.ModelFacts,
                ManualLines = manualLines ?? new ManualLine[0],
                Duration = previous.Duration
            };
        }

        public static string ProjectFilePath(Document doc) =>
            ProjectFileStore.PathFor(doc.PathName,
                Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments), "DanCI", "BOQ"), doc.Title);

        /// <summary>Ecrit metre brut, lignes du BOQ et audit. Renvoie les chemins ecrits.</summary>
        public static List<string> WriteCsv(Document doc, AnalysisOutcome outcome)
        {
            string folder = OutputFolder(doc);
            string stem = Path.Combine(folder, SafeName(doc.Title) + "_DanCI_" + DateTime.Now.ToString("yyyyMMdd-HHmmss", CultureInfo.InvariantCulture));
            CsvFormat format = CsvFormat.ExcelFrancais;
            var paths = new List<string>();

            string raw = stem + "_metre_brut.csv";
            QuantityCsvWriter.WriteFile(raw, outcome.Quantities, format);
            paths.Add(raw);
            if (outcome.Boq != null)
            {
                string lines = stem + "_BOQ_lignes.csv";
                BoqLinesCsvWriter.WriteFile(lines, outcome.Boq, format);
                paths.Add(lines);
            }
            if (outcome.Audit != null)
            {
                string audit = stem + "_audit.csv";
                AuditCsvWriter.WriteFile(audit, outcome.Audit, format);
                paths.Add(audit);
            }
            BoqLog.Info("CSV écrits : " + string.Join(" ; ", paths));
            return paths;
        }

        /// <summary>
        /// Export complet : Excel, PDF, CSV bruts et CSV d'audit. Un format en echec n'empeche pas
        /// les autres ; les echecs sont journalises avec les versions des dependances chargees
        /// (conflit de DLL avec un autre add-in, par exemple).
        /// </summary>
        /// <summary>Contexte d'export (identique pour l'apercu et pour les fichiers).</summary>
        /// <summary>Modifications du Gantt lues dans le fichier du projet (null si aucune).</summary>
        private static DanCI.BOQ.Core.Planning.PlanOverrides LoadPlanOverrides(Document doc) => LoadProjectFile(doc)?.Planning;

        /// <summary>Sous-detail de prix enregistre dans le projet ; null = celui de l'installation.</summary>
        private static DanCI.BOQ.Core.Pricing.SubDetailSettings LoadSubDetail(Document doc) => LoadProjectFile(doc)?.SubDetail;

        private static ProjectFile LoadProjectFile(Document doc)
        {
            try
            {
                string path = ProjectFilePath(doc);
                return string.IsNullOrEmpty(path) || !File.Exists(path) ? null : ProjectFileStore.Load(path, new List<DanCI.BOQ.Core.Model.BoqIssue>());
            }
            catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException)
            {
                return null;
            }
        }

        public static DanCI.BOQ.Export.ExportContext BuildExportContext(Document doc, AnalysisOutcome outcome,
            DanCI.BOQ.Core.Model.ProjectInfo identity = null, CoverSettings cover = null,
            DanCI.BOQ.Core.Planning.ProjectSchedule schedule = null) => new DanCI.BOQ.Export.ExportContext
            {
                LicenseNotice = AddinLicense.Current.ExportNotice,
                LicensedTo = AddinLicense.Current.ExportLicensee,
                Schedule = schedule,
                PlanOverrides = LoadPlanOverrides(doc),
                SiteProgress = LoadProjectFile(doc)?.Progress,
                Situations = LoadProjectFile(doc)?.Situations,
                Approval = LoadProjectFile(doc)?.Approval,
                SubDetail = DanCI.BOQ.Core.Pricing.SubDetailSettings.Merge(LoadSubDetail(doc), outcome.Configuration?.SubDetail),
                Project = identity ?? ReadProjectInfo(doc),
                Cover = cover ?? new CoverSettings(),
                Boq = outcome.Boq,
                Audit = outcome.Audit,
                Configuration = outcome.Configuration,
                Quantities = outcome.Quantities,
                RevitTotals = outcome.RevitTotals,
                Layers = outcome.Layers,
                Inventory = outcome.Inventory,
                Rooms = outcome.Rooms,
                LevelElevations = outcome.LevelElevations,
                LevelOrder = LevelNames(doc).ToList(),
                DocumentTitle = outcome.DocumentTitle,
                ScopeDescription = outcome.ScopeDescription,
                GeneratedAt = DateTime.Now,
                LogoPath = new[] { "logo.png", "logo.jpg" }.Select(n => Path.Combine(ConfigDirectory, n)).FirstOrDefault(File.Exists)
            };

        /// <summary>Devis Word seul (.docx) dans le dossier d'export du projet ; renvoie son chemin.</summary>
        public static string ExportWord(Document doc, AnalysisOutcome outcome, DanCI.BOQ.Core.Model.ProjectInfo identity = null, CoverSettings cover = null,
            DanCI.BOQ.Core.Planning.ProjectSchedule schedule = null)
        {
            DanCI.BOQ.Export.ExportContext ctx = BuildExportContext(doc, outcome, identity, cover, schedule);
            string folder = OutputFolder(doc);
            Directory.CreateDirectory(folder);
            string stem = SafeName(doc.Title) + "_DanCI_" + DateTime.Now.ToString("yyyyMMdd-HHmmss", CultureInfo.InvariantCulture);
            try
            {
                // Vue 3D du modele pour la page de garde (plans non utilises par le Word).
                ctx.DesignImages = DesignCapture.Capture(doc, Path.Combine(folder, stem + "_conception"), new List<string>()).Where(i => i.Is3D).ToList();
            }
            catch (Exception ex)
            {
                BoqLog.Warn("Image du modèle non produite pour le devis Word : " + ex.Message);
            }
            string path = Path.Combine(folder, stem + "_Devis.docx");
            DanCI.BOQ.Export.Word.BoqWordWriter.Write(ctx, path);
            BoqLog.Info("Devis Word : " + path);
            return path;
        }

        /// <summary>Devis illustre (PDF client court) dans le dossier des exports ; vue 3D du modele en page de garde.</summary>
        public static string ExportIllustrated(Document doc, AnalysisOutcome outcome, DanCI.BOQ.Core.Model.ProjectInfo identity = null, CoverSettings cover = null,
            DanCI.BOQ.Core.Planning.ProjectSchedule schedule = null)
        {
            DanCI.BOQ.Export.ExportContext ctx = BuildExportContext(doc, outcome, identity, cover, schedule);
            string folder = OutputFolder(doc);
            Directory.CreateDirectory(folder);
            string stem = SafeName(doc.Title) + "_DanCI_" + DateTime.Now.ToString("yyyyMMdd-HHmmss", CultureInfo.InvariantCulture);
            try
            {
                ctx.DesignImages = DesignCapture.Capture(doc, Path.Combine(folder, stem + "_conception"), new List<string>()).Where(i => i.Is3D).ToList();
            }
            catch (Exception ex)
            {
                BoqLog.Warn("Image du modèle non produite pour le devis illustré : " + ex.Message);
            }
            string path = Path.Combine(folder, stem + "_Devis_illustre.pdf");
            DanCI.BOQ.Export.Pdf.IllustratedQuotePdf.Write(ctx, path);
            BoqLog.Info("Devis illustré : " + path);
            return path;
        }

        /// <summary>Carnet des pieces seul (0.223.0) : classeur Excel dans le dossier des exports ; renvoie son chemin.</summary>
        public static string ExportRoomBook(Document doc, AnalysisOutcome outcome, DanCI.BOQ.Core.Model.ProjectInfo identity = null, bool roombookStyle = false)
        {
            DanCI.BOQ.Export.ExportContext ctx = BuildExportContext(doc, outcome, identity, null, null);
            string folder = OutputFolder(doc);
            Directory.CreateDirectory(folder);
            string stem = SafeName(doc.Title) + "_DanCI_" + DateTime.Now.ToString("yyyyMMdd-HHmmss", CultureInfo.InvariantCulture);
            string path = Path.Combine(folder, stem + (roombookStyle ? "_Roombook.xlsx" : "_Carnet_pieces.xlsx"));
            if (roombookStyle) DanCI.BOQ.Export.Excel.RoombookStyleWorkbook.Write(ctx, path);
            else DanCI.BOQ.Export.Excel.RoomBookWorkbook.Write(ctx, path);
            BoqLog.Info((roombookStyle ? "Roombook : " : "Carnet des pièces : ") + path);
            return path;
        }

        /// <summary>Ferraillage reel (0.228.0) : nomenclature d'aciers faconnes seule ; renvoie son chemin.</summary>
        public static string ExportBarSchedule(Document doc, AnalysisOutcome outcome, DanCI.BOQ.Core.Model.ProjectInfo identity = null)
        {
            DanCI.BOQ.Export.ExportContext ctx = BuildExportContext(doc, outcome, identity, null, null);
            string folder = OutputFolder(doc);
            Directory.CreateDirectory(folder);
            string path = Path.Combine(folder, SafeName(doc.Title) + "_DanCI_" + DateTime.Now.ToString("yyyyMMdd-HHmmss", CultureInfo.InvariantCulture) + "_Ferraillage.xlsx");
            DanCI.BOQ.Export.Excel.BarScheduleWorkbook.Write(ctx, path);
            BoqLog.Info("Ferraillage : " + path);
            return path;
        }

        /// <summary>Glossaire anglais de l'utilisateur : Documents\DanCI\BOQ\glossaire_anglais.json.</summary>
        public static string EnglishGlossaryPath =>
            Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments), "DanCI", "BOQ", DanCI.BOQ.Core.Localization.EnglishGlossary.UserFileName);

        /// <summary>Textes restes en francais lors du dernier BOQ anglais (pour le glossaire de l'utilisateur).</summary>
        public static IReadOnlyList<string> LastUntranslated { get; private set; } = new string[0];

        /// <summary>
        /// BOQ en anglais (0.238.0) : classeur + PDF separes, dans le dossier des exports. Memes montants que le devis
        /// francais ; seuls les textes changent. Renvoie les deux chemins ; problem = glossaire illisible.
        /// </summary>
        public static (string Xlsx, string Pdf, int Untranslated) ExportEnglish(DanCI.BOQ.Export.ExportContext ctx, string folder, string stem, out string problem)
        {
            var g = DanCI.BOQ.Core.Localization.EnglishGlossary.Load(EnglishGlossaryPath, out problem);
            var en = DanCI.BOQ.Core.Localization.EnglishBoq.Build(ctx.Boq, ctx.Configuration?.Settings, g, ctx.LevelOrder, ctx.LevelElevations, ctx.Configuration?.Extraction);
            Directory.CreateDirectory(folder);
            string xlsx = Path.Combine(folder, stem + "_BOQ_English.xlsx");
            string pdf = Path.Combine(folder, stem + "_BOQ_English.pdf");
            DanCI.BOQ.Export.Excel.BoqWorkbookEnglish.Write(ctx, en, xlsx);
            DanCI.BOQ.Export.Pdf.BoqPdfEnglish.Write(ctx, en, pdf);
            LastUntranslated = en.Untranslated;
            BoqLog.Info("BOQ en anglais : " + xlsx + " ; " + pdf + " (" + en.Untranslated.Count + " texte(s) gardé(s) en français).");
            return (xlsx, pdf, en.Untranslated.Count);
        }

        public static (string Xlsx, string Pdf, int Untranslated) ExportEnglish(Document doc, AnalysisOutcome outcome, DanCI.BOQ.Core.Model.ProjectInfo identity, CoverSettings cover, out string problem)
        {
            DanCI.BOQ.Export.ExportContext ctx = BuildExportContext(doc, outcome, identity, cover, null);
            return ExportEnglish(ctx, OutputFolder(doc), SafeName(doc.Title) + "_DanCI_" + DateTime.Now.ToString("yyyyMMdd-HHmmss", CultureInfo.InvariantCulture), out problem);
        }

        public static (string Xlsx, string Pdf, int Untranslated) ExportIfcEnglish(string ifcPath, AnalysisOutcome outcome, DanCI.BOQ.Core.Model.ProjectInfo identity, CoverSettings cover, out string problem)
        {
            DanCI.BOQ.Export.ExportContext ctx = BuildIfcExportContext(outcome, identity, cover, null);
            string folder = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments), "DanCI", "BOQ");
            return ExportEnglish(ctx, folder, SafeName(Path.GetFileNameWithoutExtension(ifcPath)) + "_DanCI_IFC_" + DateTime.Now.ToString("yyyyMMdd-HHmmss", CultureInfo.InvariantCulture), out problem);
        }

        /// <summary>Devis illustre d'une analyse IFC : a cote du fichier IFC s'il est inscriptible, sinon Documents\DanCI\BOQ.</summary>
        public static string ExportIfcIllustrated(string ifcPath, AnalysisOutcome outcome, DanCI.BOQ.Core.Model.ProjectInfo identity, CoverSettings cover,
            DanCI.BOQ.Core.Planning.ProjectSchedule schedule)
        {
            DanCI.BOQ.Export.ExportContext ctx = BuildIfcExportContext(outcome, identity, cover, schedule);
            string folder = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments), "DanCI", "BOQ");
            try
            {
                string dir = Path.GetDirectoryName(ifcPath);
                string probe = Path.Combine(dir, ".danci-ecriture-" + Guid.NewGuid().ToString("N"));
                File.WriteAllText(probe, string.Empty);
                File.Delete(probe);
                folder = dir;
            }
            catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException) { BoqLog.Warn("Dossier de l'IFC non inscriptible : " + ex.Message); }
            Directory.CreateDirectory(folder);
            string path = Path.Combine(folder, SafeName(Path.GetFileNameWithoutExtension(ifcPath)) + "_DanCI_IFC_" +
                DateTime.Now.ToString("yyyyMMdd-HHmmss", CultureInfo.InvariantCulture) + "_Devis_illustre.pdf");
            DanCI.BOQ.Export.Pdf.IllustratedQuotePdf.Write(ctx, path);
            BoqLog.Info("Devis illustré (IFC) : " + path);
            return path;
        }

        /// <summary>Devis Word d'une analyse IFC : a cote du fichier IFC s'il est inscriptible, sinon Documents\DanCI\BOQ.</summary>
        public static string ExportIfcWord(string ifcPath, AnalysisOutcome outcome, DanCI.BOQ.Core.Model.ProjectInfo identity, CoverSettings cover,
            DanCI.BOQ.Core.Planning.ProjectSchedule schedule)
        {
            DanCI.BOQ.Export.ExportContext ctx = BuildIfcExportContext(outcome, identity, cover, schedule);
            string folder = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments), "DanCI", "BOQ");
            try
            {
                string dir = Path.GetDirectoryName(ifcPath);
                string probe = Path.Combine(dir, ".danci-ecriture-" + Guid.NewGuid().ToString("N"));
                File.WriteAllText(probe, string.Empty);
                File.Delete(probe);
                folder = dir;
            }
            catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException) { BoqLog.Warn("Dossier de l'IFC non inscriptible : " + ex.Message); }
            Directory.CreateDirectory(folder);
            string path = Path.Combine(folder, SafeName(Path.GetFileNameWithoutExtension(ifcPath)) + "_DanCI_IFC_" +
                DateTime.Now.ToString("yyyyMMdd-HHmmss", CultureInfo.InvariantCulture) + "_Devis.docx");
            DanCI.BOQ.Export.Word.BoqWordWriter.Write(ctx, path);
            BoqLog.Info("Devis Word (IFC) : " + path);
            return path;
        }

        public static DanCI.BOQ.Export.ExportResult Export(Document doc, AnalysisOutcome outcome, DanCI.BOQ.Core.Model.ProjectInfo identity = null, CoverSettings cover = null,
            DanCI.BOQ.Core.Planning.ProjectSchedule schedule = null)
        {
            DanCI.BOQ.Export.ExportContext ctx = BuildExportContext(doc, outcome, identity, cover, schedule);
            var revisionIssues = new List<BoqIssue>();
            ctx.RevisionHistory = DanCI.BOQ.Core.Revisions.RevisionStore.List(DanCI.BOQ.Core.Revisions.RevisionStore.FolderFor(ProjectFilePath(doc)), revisionIssues);
            string folder = OutputFolder(doc);
            string stem = SafeName(doc.Title) + "_DanCI_" + DateTime.Now.ToString("yyyyMMdd-HHmmss", CultureInfo.InvariantCulture);
            // Images de la conception (vue 3D, plans par niveau) : dans le PDF et le classeur, et livrees a cote.
            var imageWarnings = new List<string>();
            try
            {
                ctx.DesignImages = DesignCapture.Capture(doc, Path.Combine(folder, stem + "_conception"), imageWarnings);
            }
            catch (Exception ex)
            {
                imageWarnings.Add("Images de la conception non produites : " + ex.Message);
            }
            // Maquette 3D interactive (fichier HTML a cote du classeur) : formes lues en lecture seule.
            try
            {
                ctx.Geometry = ModelGeometryReader.Read(doc, outcome.Boq?.AllLines.SelectMany(l => l.Contributions).Select(c => c.Element) ?? Enumerable.Empty<ElementQuantity>());
                imageWarnings.AddRange(ctx.Geometry.Warnings.Select(w => "Maquette 3D : " + w));
            }
            catch (Exception ex)
            {
                imageWarnings.Add("Maquette 3D non produite : " + ex.Message);
            }
            DanCI.BOQ.Export.ExportResult result = DanCI.BOQ.Export.BoqExporter.ExportAll(ctx, folder, stem);
            result.Warnings.AddRange(imageWarnings);
            result.Files.AddRange(ctx.DesignImages.Select(i => i.Path));
            if (outcome.Audit != null)
            {
                string audit = Path.Combine(folder, stem + "_audit.csv");
                AuditCsvWriter.WriteFile(audit, outcome.Audit, CsvFormat.ExcelFrancais);
                result.Files.Add(audit);
            }
            BoqLog.Info("Export : " + string.Join(" ; ", result.Files));
            foreach (string w in result.Warnings)
            {
                BoqLog.Warn(w);
            }
            if (result.Errors.Count > 0)
            {
                BoqLog.Error("Export partiel : " + string.Join(" | ", result.Errors) + Environment.NewLine +
                             string.Join(Environment.NewLine, RuntimeReport.Dependencies()));
            }
            return result;
        }

        /// <summary>Informations sur le projet de Revit ; indice de revision : parametre DanCI_BOQ_Revision.</summary>
        public static DanCI.BOQ.Core.Model.ProjectInfo ReadProjectInfo(Document doc)
        {
            Autodesk.Revit.DB.ProjectInfo p = doc.ProjectInformation;
            if (p == null)
            {
                return new DanCI.BOQ.Core.Model.ProjectInfo { Name = doc.Title };
            }
            return new DanCI.BOQ.Core.Model.ProjectInfo
            {
                Name = p.Name,
                Number = p.Number,
                Client = p.ClientName,
                Location = p.Address,
                Author = p.Author,
                IssueDate = p.IssueDate,
                Status = p.Status,
                Revision = p.LookupParameter("DanCI_BOQ_Revision")?.AsString()
            };
        }

        /// <summary>A cote du .rvt s'il est local et inscriptible ; sinon Documents\DanCI\BOQ.</summary>
        public static string OutputFolder(Document doc)
        {
            try
            {
                if (!string.IsNullOrEmpty(doc.PathName) && File.Exists(doc.PathName))
                {
                    string dir = Path.GetDirectoryName(doc.PathName);
                    string probe = Path.Combine(dir, ".danci-ecriture-" + Guid.NewGuid().ToString("N"));
                    File.WriteAllText(probe, string.Empty);
                    File.Delete(probe);
                    return dir;
                }
            }
            catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException)
            {
                BoqLog.Warn("Dossier du projet non inscriptible : " + ex.Message);
            }
            string fallback = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments), "DanCI", "BOQ");
            Directory.CreateDirectory(fallback);
            return fallback;
        }

        private static bool IsModelView(View view)
        {
            if (view == null || view.IsTemplate)
            {
                return false;
            }
            switch (view.ViewType)
            {
                case ViewType.FloorPlan:
                case ViewType.CeilingPlan:
                case ViewType.EngineeringPlan:
                case ViewType.AreaPlan:
                case ViewType.Elevation:
                case ViewType.Section:
                case ViewType.Detail:
                case ViewType.ThreeD:
                    return true;
                default:
                    return false;
            }
        }

        /// <summary>Cote de chaque niveau en metres (repere des niveaux de Revit).</summary>
        /// <summary>Emplacement du projet (Gerer > Emplacement) en degres ; null si illisible. Lecture seule.</summary>
        public static DanCI.BOQ.Core.Planning.SiteLocationInfo SiteOf(Document doc)
        {
            try
            {
                SiteLocation s = doc?.SiteLocation;
                if (s == null) return null;
                var info = new DanCI.BOQ.Core.Planning.SiteLocationInfo
                {
                    Latitude = s.Latitude * 180.0 / Math.PI,
                    Longitude = s.Longitude * 180.0 / Math.PI,
                    PlaceName = s.PlaceName
                };
                return info.IsValid ? info : null;
            }
            catch (Exception ex)
            {
                BoqLog.Warn("Emplacement du projet illisible : " + ex.Message);
                return null;
            }
        }

        public static Dictionary<string, double> LevelElevations(Document doc)
        {
            var map = new Dictionary<string, double>(StringComparer.Ordinal);
            foreach (Level l in new FilteredElementCollector(doc).OfClass(typeof(Level)).Cast<Level>())
            {
                if (!map.ContainsKey(l.Name)) map[l.Name] = Math.Round(UnitUtils.ConvertFromInternalUnits(l.Elevation, UnitTypeId.Meters), 3);
            }
            return map;
        }

        public static IEnumerable<string> LevelNames(Document doc) =>
            new FilteredElementCollector(doc).OfClass(typeof(Level)).Cast<Level>().OrderBy(l => l.Elevation).Select(l => l.Name);

        private static string SafeName(string title)
        {
            string name = string.IsNullOrWhiteSpace(title) ? "projet" : title;
            foreach (char c in Path.GetInvalidFileNameChars())
            {
                name = name.Replace(c, '_');
            }
            return name.EndsWith(".rvt", StringComparison.OrdinalIgnoreCase) ? name.Substring(0, name.Length - 4) : name;
        }
    }
}

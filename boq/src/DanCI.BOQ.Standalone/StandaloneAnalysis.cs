using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using DanCI.BOQ.Addin;
using DanCI.BOQ.Core.Audit;
using DanCI.BOQ.Core.Configuration;
using DanCI.BOQ.Core.Diagnostics;
using DanCI.BOQ.Core.Engine;
using DanCI.BOQ.Core.Model;
using DanCI.BOQ.Export.Csv;
using DanCI.BOQ.UI.ViewModels;

namespace DanCI.BOQ.Standalone
{
    /// <summary>
    /// Analyse d'un fichier IFC sans Revit. MEMES regles que l'analyse IFC de l'extension (configuration de
    /// l'installation, bibliotheque de prix du projet ou de l'entreprise, moteur, audit) : un IFC donne le meme
    /// BOQ dans Revit et dans DanCI autonome. Aucune quantite n'est inventee : seules celles de l'IFC sont lues.
    /// </summary>
    internal static class StandaloneAnalysis
    {
        /// <summary>Dossier config\ a cote de DanCI.exe (copie des fichiers de l'extension).</summary>
        public static string ConfigDirectory => Path.Combine(AppContext.BaseDirectory, "config");

        /// <summary>Dossier des fichiers de DanCI quand celui de l'IFC n'est pas inscriptible.</summary>
        public static string DefaultFolder => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments), "DanCI", "BOQ");

        /// <summary>Region du projet ouvert (coefficient de la bibliotheque de l'entreprise).</summary>
        public static string PriceRegion { get; set; }

        public static Core.Pricing.SharedLibraryState SharedState { get; private set; }

        /// <summary>Fichier projet DanCI d'un IFC : meme dossier, meme nom (plan.ifc -> plan.danciboq.json).</summary>
        public static string ProjectFilePath(string ifcPath) =>
            ProjectFileStore.PathFor(ifcPath, DefaultFolder, Path.GetFileNameWithoutExtension(ifcPath ?? "projet"));

        public static AnalysisOutcome RunIfc(string path, IReadOnlyList<ManualLine> manualLines, string priceLibraryPath, ProjectEstimate estimate)
        {
            DateTime start = DateTime.Now;
            LoadResult load = LoadConfiguration(priceLibraryPath, estimate);
            Core.Extraction.ExtractionSettings extraction = load.Configuration?.Extraction ?? new Core.Extraction.ExtractionSettings();
            BoqLog.Info("Analyse IFC (DanCI autonome) : " + path);
            Core.Ifc.IfcStepReader reader = Core.Ifc.IfcStepReader.Load(path);
            Core.Ifc.IfcExtraction x = Core.Ifc.IfcQuantityExtractor.Extract(reader, extraction);
            Geometry = ReadGeometry(reader, x);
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

        /// <summary>
        /// Formes 3D du dernier IFC analyse (0.252.0) : vue 3D integree, batiment du tableau de bord et maquette 3D
        /// HTML des exports. Null si illisibles. Affichage seulement : le metre n'en depend jamais.
        /// </summary>
        public static ModelGeometry Geometry { get; private set; }

        private static ModelGeometry ReadGeometry(Core.Ifc.IfcStepReader reader, Core.Ifc.IfcExtraction x)
        {
            try
            {
                var measured = new HashSet<long>(x.Quantities.Select(q => q.ElementId));
                ModelGeometry g = Core.Ifc.IfcGeometryReader.Read(reader, measured, TimeSpan.FromSeconds(60));
                BoqLog.Info("Formes 3D IFC : " + g.Elements.Count + " élément(s), " + g.TriangleCount + " triangle(s)."
                    + (g.Warnings.Count > 0 ? " " + string.Join(" ", g.Warnings) : string.Empty));
                return g;
            }
            catch (Exception ex) when (!(ex is OutOfMemoryException))
            {
                BoqLog.Error("Formes 3D IFC non lues : le métré n'est pas touché.", ex);
                return null;
            }
        }

        /// <summary>Recalcul (forfaits, prix) sur les quantites deja lues : l'IFC n'est pas relu.</summary>
        public static AnalysisOutcome Recompute(AnalysisOutcome previous, IReadOnlyList<ManualLine> manualLines, string priceLibraryPath, ProjectEstimate estimate)
        {
            if (previous?.Configuration == null || previous.Boq == null)
            {
                return new AnalysisOutcome { Failure = "Ouvrez d'abord un fichier IFC." };
            }
            LoadResult load = LoadConfiguration(priceLibraryPath, estimate);
            if (load.HasErrors)
            {
                return new AnalysisOutcome
                {
                    Failure = "Configuration invalide : " + string.Join(" | ", load.Issues.Where(i => i.Severity == IssueSeverity.Error).Take(3).Select(i => i.Message))
                };
            }
            BoqResult boq;
            try { boq = new BoqEngine().Build(previous.Quantities, load.Configuration, manualLines); }
            catch (BoqConfigurationException ex) { return new AnalysisOutcome { Failure = "Configuration invalide : " + ex.Message }; }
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

        public static LoadResult LoadConfiguration(string priceLibraryPath, ProjectEstimate estimate)
        {
            LoadResult load = ConfigurationLoader.LoadDirectory(ConfigDirectory);
            UsePriceLibrary(load, priceLibraryPath);
            ProjectOverrides.ApplyEstimate(load, estimate);
            return load;
        }

        /// <summary>Prix : bibliotheque du projet si choisie ; sinon celle de l'entreprise ; sinon celle de l'installation.</summary>
        public static void UsePriceLibrary(LoadResult load, string path)
        {
            if (load?.Configuration == null) return;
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
            Core.Pricing.PriceLibrary lib = Core.Pricing.PriceLibraryStore.Load(path, issues);
            load.Issues.AddRange(issues);
            if (lib == null) return;
            load.Configuration.Prices = lib;
            load.Issues.RemoveAll(i => i.File == BoqConfiguration.PricesFileName);
            load.Issues.AddRange(ConfigurationValidator.Validate(load.Configuration).Where(i => i.File == BoqConfiguration.PricesFileName));
            BoqLog.Info("Bibliothèque de prix du projet : " + path + " (" + lib.Prices.Count + " prix).");
        }

        private static void UseSharedLibrary(LoadResult load)
        {
            string shared = Core.Pricing.SharedPriceLibrary.LoadSettings().Path;
            if (string.IsNullOrWhiteSpace(shared))
            {
                SharedState = null;
                return;
            }
            Core.Pricing.SharedLibraryState state = Core.Pricing.SharedPriceLibrary.Load(shared);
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
                    state.CacheDate?.ToString("dd/MM/yyyy HH:mm", CultureInfo.GetCultureInfo("fr-FR")) + "."));
            }
            load.Configuration.Prices = Core.Pricing.SharedPriceLibrary.ForRegion(state.Library, PriceRegion, out decimal k);
            load.Issues.RemoveAll(i => i.File == BoqConfiguration.PricesFileName);
            load.Issues.AddRange(ConfigurationValidator.Validate(load.Configuration).Where(i => i.File == BoqConfiguration.PricesFileName));
            BoqLog.Info("Bibliothèque de l'entreprise : " + shared + " (v" + state.Library.Version + ", " + state.Library.Prices.Count + " prix" +
                        (k != 1m ? ", région " + PriceRegion + " × " + k : string.Empty) + (state.FromCache ? ", copie locale" : string.Empty) + ").");
        }

        public static Export.ExportContext BuildExportContext(AnalysisOutcome outcome, ProjectInfo identity, CoverSettings cover,
            Core.Planning.ProjectSchedule schedule) => new Export.ExportContext
            {
                LicenseNotice = AddinLicense.Current.ExportNotice,
                LicensedTo = AddinLicense.Current.ExportLicensee,
                Schedule = schedule,
                Project = identity ?? new ProjectInfo { Name = outcome.DocumentTitle },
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
                LogoPath = new[] { "logo.png", "logo.jpg" }.Select(n => Path.Combine(ConfigDirectory, n)).FirstOrDefault(File.Exists),
                Geometry = Geometry   // 0.252.0 : maquette 3D HTML interactive avec les exports
            };

        /// <summary>Dossier des exports : a cote de l'IFC s'il est inscriptible, sinon Documents\DanCI\BOQ.</summary>
        public static string OutputFolder(string ifcPath)
        {
            string folder = DefaultFolder;
            try
            {
                string dir = Path.GetDirectoryName(ifcPath);
                string probe = Path.Combine(dir, ".danci-ecriture-" + Guid.NewGuid().ToString("N"));
                File.WriteAllText(probe, string.Empty);
                File.Delete(probe);
                folder = dir;
            }
            catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException || ex is ArgumentException)
            {
                BoqLog.Warn("Dossier de l'IFC non inscriptible : " + ex.Message);
            }
            Directory.CreateDirectory(folder);
            return folder;
        }

        public static string Stem(string ifcPath) =>
            SafeName(Path.GetFileNameWithoutExtension(ifcPath)) + "_DanCI_IFC_" + DateTime.Now.ToString("yyyyMMdd-HHmmss", CultureInfo.InvariantCulture);

        public static Export.ExportResult ExportAll(string ifcPath, AnalysisOutcome outcome, ProjectInfo identity, CoverSettings cover, Core.Planning.ProjectSchedule schedule)
        {
            Export.ExportContext ctx = BuildExportContext(outcome, identity, cover, schedule);
            string folder = OutputFolder(ifcPath);
            string stem = Stem(ifcPath);
            Export.ExportResult result = Export.BoqExporter.ExportAll(ctx, folder, stem);
            if (outcome.Audit != null)
            {
                string audit = Path.Combine(folder, stem + "_audit.csv");
                AuditCsvWriter.WriteFile(audit, outcome.Audit, CsvFormat.ExcelFrancais);
                result.Files.Add(audit);
            }
            BoqLog.Info("Export IFC (autonome) : " + string.Join(" ; ", result.Files));
            return result;
        }

        public static string ExportWord(string ifcPath, AnalysisOutcome outcome, ProjectInfo identity, CoverSettings cover, Core.Planning.ProjectSchedule schedule)
        {
            Export.ExportContext ctx = BuildExportContext(outcome, identity, cover, schedule);
            string path = Path.Combine(OutputFolder(ifcPath), Stem(ifcPath) + "_Devis.docx");
            Export.Word.BoqWordWriter.Write(ctx, path);
            BoqLog.Info("Devis Word (autonome) : " + path);
            return path;
        }

        public static string ExportIllustrated(string ifcPath, AnalysisOutcome outcome, ProjectInfo identity, CoverSettings cover, Core.Planning.ProjectSchedule schedule)
        {
            Export.ExportContext ctx = BuildExportContext(outcome, identity, cover, schedule);
            string path = Path.Combine(OutputFolder(ifcPath), Stem(ifcPath) + "_Devis_illustre.pdf");
            Export.Pdf.IllustratedQuotePdf.Write(ctx, path);
            BoqLog.Info("Devis illustré (autonome) : " + path);
            return path;
        }

        public static string EnglishGlossaryPath => Path.Combine(DefaultFolder, Core.Localization.EnglishGlossary.UserFileName);

        public static (string Xlsx, string Pdf, int Untranslated) ExportEnglish(string ifcPath, AnalysisOutcome outcome, ProjectInfo identity, CoverSettings cover, out string problem)
        {
            Export.ExportContext ctx = BuildExportContext(outcome, identity, cover, null);
            var g = Core.Localization.EnglishGlossary.Load(EnglishGlossaryPath, out problem);
            var en = Core.Localization.EnglishBoq.Build(ctx.Boq, ctx.Configuration?.Settings, g, ctx.LevelOrder, ctx.LevelElevations, ctx.Configuration?.Extraction);
            string folder = OutputFolder(ifcPath);
            string stem = Stem(ifcPath);
            string xlsx = Path.Combine(folder, stem + "_BOQ_English.xlsx");
            string pdf = Path.Combine(folder, stem + "_BOQ_English.pdf");
            Export.Excel.BoqWorkbookEnglish.Write(ctx, en, xlsx);
            Export.Pdf.BoqPdfEnglish.Write(ctx, en, pdf);
            BoqLog.Info("BOQ en anglais (autonome) : " + xlsx + " ; " + pdf);
            return (xlsx, pdf, en.Untranslated.Count);
        }

        private static string SafeName(string title)
        {
            string name = string.IsNullOrWhiteSpace(title) ? "projet" : title;
            foreach (char c in Path.GetInvalidFileNameChars()) name = name.Replace(c, '_');
            return name;
        }
    }
}

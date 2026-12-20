using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Threading;
using DanCI.BOQ.Addin;
using DanCI.BOQ.Core.Configuration;
using DanCI.BOQ.Core.Diagnostics;
using DanCI.BOQ.Core.Engine;
using DanCI.BOQ.Core.Extraction;
using DanCI.BOQ.Core.Model;
using DanCI.BOQ.UI.ViewModels;
using DanCI.BOQ.UI.Views;

namespace DanCI.BOQ.Standalone
{
    /// <summary>
    /// Remplace Revit aupres de la fenetre DanCI : la source du modele est un fichier IFC. Les actions qui
    /// n'existent que dans Revit (feuilles, parametres, nomenclatures) l'indiquent simplement dans la barre d'etat,
    /// sans rien casser. Etape 1 : analyse IFC, BOQ, prix, planning, parametres, licence, exports. Etape 2 (0.252.0) :
    /// vue 3D integree (selection, isolement, couleurs, suivi, simulation 4D) et batiment 3D du tableau de bord.
    /// </summary>
    internal sealed class StandaloneHost : IBoqHost
    {
        private BoqWindow window;
        private AnalysisOutcome last;
        private string ifcPath;
        private Viewer3DWindow viewer;
        private bool recordNoticeShown;

        public BoqWindow Window => window;

        /// <summary>Ouvre la fenetre DanCI ; ouvre aussi l'IFC donne au demarrage (double-clic sur un .ifc).</summary>
        public BoqWindow Open(string startIfc)
        {
            var vm = new BoqWindowViewModel(this)
            {
                // 0.253.0 : metre sur plan DXF (fichier sur le disque) a la place du DWG de la vue Revit.
                CadButtonText = "Plan DXF…",
                CadButtonTip = "Ouvre un plan DXF (enregistré depuis AutoCAD, BricsCAD, ArchiCAD…) dans la page de métré, déjà à l'échelle, " +
                               "avec ses calques et leurs totaux (longueurs, surfaces des contours fermés, nombre de blocs). Un DWG doit d'abord être enregistré en DXF.",
                CadReadingStatus = "Choisissez un plan DXF…"
            };
            window = new BoqWindow(vm);
            if (BoqWindow.ThemeError != null) BoqLog.Warn("Thème non chargé (contrôles standard) : " + BoqWindow.ThemeError);
            window.Title = "DanCI — Métré & BOQ (autonome, fichiers IFC)";
            LoadProjectContext(vm, null);
            vm.Status = "DanCI autonome : ouvrez un fichier IFC (bouton « Analyser » ou onglet IFC). Revit n'est pas nécessaire.";
            if (!string.IsNullOrEmpty(startIfc) && File.Exists(startIfc))
            {
                window.Loaded += (s, e) => RequestAnalyzeIfc(startIfc);
            }
            return window;
        }

        // ------------------------------------------------------------------ outils

        /// <summary>Execute apres le clic (la fenetre affiche d'abord « en cours ») ; toute erreur va au journal et a la barre d'etat.</summary>
        private void Run(string what, Action action)
        {
            Dispatcher d = window?.Dispatcher ?? Application.Current?.Dispatcher;
            Action safe = () =>
            {
                try { action(); }
                catch (Exception ex)
                {
                    BoqLog.Error(what + " en échec.", ex);
                    if (window != null) window.ViewModel.IsBusy = false;
                    SetStatus(what + " en échec : " + ex.Message + " (détails dans le journal).");
                }
            };
            if (d == null) safe(); else d.BeginInvoke(DispatcherPriority.Background, safe);
        }

        private void SetStatus(string text)
        {
            DanCI.BOQ.UI.Chart.ViewChartViewModel.Current.Status = text;
            if (window != null) window.ViewModel.Status = text;
        }

        private void RevitOnly(string what)
        {
            if (window != null) window.ViewModel.IsBusy = false;
            SetStatus(what + " : disponible dans DanCI pour Revit. DanCI autonome travaille sur les fichiers IFC (vue 3D intégrée : fenêtre « DanCI — Vue 3D »).");
        }

        private bool HasBoq()
        {
            if (last?.Boq != null && ifcPath != null) return true;
            if (window != null) window.ViewModel.IsBusy = false;
            SetStatus(last != null && last.Boq == null
                ? "Rien à exporter : le BOQ n'a pas été calculé (voir l'onglet Audit)."
                : "Ouvrez d'abord un fichier IFC.");
            return false;
        }

        private static void OpenFile(string path)
        {
            try { Process.Start(new ProcessStartInfo(path) { UseShellExecute = true }); }
            catch (Exception ex) when (ex is System.ComponentModel.Win32Exception || ex is InvalidOperationException)
            {
                OpenFolder(path);
            }
        }

        private static void OpenFolder(string file)
        {
            try { Process.Start(new ProcessStartInfo(Path.GetDirectoryName(file)) { UseShellExecute = true }); }
            catch (Exception ex) when (ex is System.ComponentModel.Win32Exception || ex is InvalidOperationException) { BoqLog.Warn("Dossier non ouvert : " + ex.Message); }
        }

        private ProjectInfo Identity()
        {
            ProjectInfo id = window?.ViewModel.ProjectIdentity ?? new ProjectInfo();
            if (string.IsNullOrWhiteSpace(id.Name)) id.Name = last?.DocumentTitle;
            return id;
        }

        private string ProjectPath => StandaloneAnalysis.ProjectFilePath(ifcPath);

        private IReadOnlyList<string> Levels =>
            last?.LevelElevations?.OrderBy(kv => kv.Value).Select(kv => kv.Key).ToList() ?? new List<string>();

        private static IEnumerable<(string, string)> CatalogLots(LoadResult load, BoqResult boq = null)
        {
            var lots = (load.Configuration?.Mapping?.Lots ?? new List<Lot>()).Select(l => (l.Code, l.Designation)).ToList();
            foreach (BoqLotResult extra in boq?.Lots ?? new List<BoqLotResult>())
            {
                if (!lots.Any(l => l.Code == extra.Code)) lots.Add((extra.Code, extra.Designation));
            }
            return lots;
        }

        private static DateTime NextMonday()
        {
            DateTime d = DateTime.Today.AddDays(1);
            while (d.DayOfWeek != DayOfWeek.Monday) d = d.AddDays(1);
            return d;
        }

        // ------------------------------------------------------------------ projet, licence, prix

        /// <summary>Fichier projet de l'IFC ouvert (a cote de l'IFC) : prix, parametres, planning, forfaits.</summary>
        private void LoadProjectContext(BoqWindowViewModel vm, string ifc)
        {
            string path = ifc == null ? null : StandaloneAnalysis.ProjectFilePath(ifc);
            var issues = new List<BoqIssue>();
            ProjectFile project = path == null ? null : ProjectFileStore.Load(path, issues);
            StandaloneAnalysis.PriceRegion = project?.PriceRegion;
            ShowLicense(vm);
            vm.SetContext(new string[0], new string[0], project, path);
            LoadResult load = ConfigurationLoader.LoadDirectory(StandaloneAnalysis.ConfigDirectory);
            var companyIssues = new List<BoqIssue>();
            PartyInfo company = CompanyProfileStore.Load(CompanyProfileStore.DefaultPath, companyIssues);
            if (companyIssues.Count > 0) BoqLog.Warn("Fiche entreprise illisible : " + companyIssues[0].Message + " — valeurs par défaut utilisées.");
            var info = new ProjectInfo { Name = ifc == null ? null : Path.GetFileNameWithoutExtension(ifc) };
            vm.SetSettingsContext(project, info, load.Configuration?.Settings, null, null, company);
            vm.Settings.LoadSchedule(project?.Schedule, CatalogLots(load));
            vm.Settings.LoadExtraction(project?.Extraction, load.Configuration?.Extraction, Levels);
            RefreshPriceRows(vm);
            if (path != null)
            {
                var revIssues = new List<BoqIssue>();
                vm.SetRevisions(Core.Revisions.RevisionStore.List(Core.Revisions.RevisionStore.FolderFor(path), revIssues));
            }
            if (issues.Count > 0)
            {
                vm.Status = "Fichier projet illisible (" + issues[0].Message + ") : il ne sera PAS écrasé sans votre accord, corrigez-le ou supprimez-le.";
                BoqLog.Warn("Fichier projet illisible : " + path + " — " + issues[0].Message);
            }
        }

        private static void ShowLicense(BoqWindowViewModel vm)
        {
            Core.Licensing.LicenseStatus l = AddinLicense.Current;
            vm.SetLicense(l.Title, l.Detail, l.Color, AddinLicense.MachineCode, l.IsEvaluation || l.Reminder != null);
            if (l.Reminder != null) vm.Status = l.Reminder;
        }

        /// <summary>Prix des articles du modele analyse (comme le BPU), lus dans la bibliotheque en vigueur.</summary>
        private void RefreshPriceRows(BoqWindowViewModel vm)
        {
            LoadResult load = ConfigurationLoader.LoadDirectory(StandaloneAnalysis.ConfigDirectory);
            StandaloneAnalysis.UsePriceLibrary(load, vm.PriceLibraryPath);
            Core.Pricing.Currency currency = vm.ProjectEstimate?.Currency ?? load.Configuration?.Settings?.Currency ?? Core.Pricing.Currency.USD;
            string info = !string.IsNullOrEmpty(vm.PriceLibraryPath)
                ? "Bibliothèque du projet : " + vm.PriceLibraryPath + ". Les prix saisis y sont enregistrés (copie de sauvegarde .bak)."
                : "Prix lus dans la bibliothèque de l'installation ou de l'entreprise. À l'enregistrement, vos prix sont écrits dans une bibliothèque PROPRE AU PROJET, à côté de l'IFC.";
            vm.Settings.SetPrices(Core.Pricing.PriceEditor.RowsFromModel(last?.Boq, load.Configuration?.Mapping, load.Configuration?.Prices, currency), info);
        }

        private bool SaveProject(ProjectFile project)
        {
            if (ifcPath == null)
            {
                SetStatus("Ouvrez d'abord un fichier IFC : les paramètres du projet sont enregistrés à côté de lui.");
                return false;
            }
            string path = ProjectPath;
            var issues = new List<BoqIssue>();
            ProjectFileStore.Load(path, issues);
            if (issues.Count > 0)
            {
                SetStatus("Fichier projet existant illisible : non écrasé. Corrigez ou supprimez " + path);
                return false;
            }
            Directory.CreateDirectory(Path.GetDirectoryName(path));
            ProjectFileStore.Save(path, project);
            BoqLog.Info("Fichier projet enregistré : " + path);
            if (window != null) window.ViewModel.ProjectFilePath = path;
            SetStatus("Fichier projet enregistré : " + path);
            return true;
        }

        private void ShowOutcome(AnalysisOutcome outcome)
        {
            if (window == null) return;
            BoqWindowViewModel vm = window.ViewModel;
            if (outcome?.Boq != null)
            {
                List<string> levels = Levels.ToList();
                DanCI.BOQ.UI.Chart.ViewChartViewModel.Current.SetBoq(outcome.Boq, outcome.Boq.Currency.ToString(), outcome.Inventory, levels,
                    LevelBreakdown.GroundLevel(levels, outcome.Configuration?.Extraction));
                vm.Apply(outcome);
                if (!vm.Settings.PricesChanged)
                {
                    try { RefreshPriceRows(vm); }
                    catch (Exception ex) { BoqLog.Warn("Prix du projet non rafraîchis : " + ex.Message); }
                }
                var plan = vm.WorkPlan ?? Core.Planning.WorkPlanner.Build(outcome.Boq, levels,
                    LevelBreakdown.GroundLevel(levels, outcome.Configuration?.Extraction), outcome.Configuration?.Planning, NextMonday(), null, outcome.Inventory);
                DanCI.BOQ.UI.Chart.ViewChartViewModel.Current.SetPlan(plan);
            }
            else
            {
                vm.Apply(outcome);
            }
            vm.SetDashboardImage(null);   // tableau de bord simple (pas de planche Revit)
        }

        private void Recompute(string doneMessage)
        {
            if (last == null) return;
            BoqWindowViewModel vm = window.ViewModel;
            AnalysisOutcome r = StandaloneAnalysis.Recompute(last, vm.CurrentManualLines(), vm.PriceLibraryPath, vm.ProjectEstimate);
            if (r.Boq != null) last = r;
            ShowOutcome(r);
            if (r.Failure == null && doneMessage != null) SetStatus(doneMessage);
        }

        // ------------------------------------------------------------------ analyse IFC

        public void RequestAnalysis(AnalysisScope scope, IReadOnlyList<ManualLine> manualLines)
        {
            if (ifcPath != null && File.Exists(ifcPath))
            {
                RequestAnalyzeIfc(ifcPath);   // « Analyser » relit l'IFC ouvert (fichier peut-etre mis a jour)
                return;
            }
            var dialog = new Microsoft.Win32.OpenFileDialog
            {
                Title = "DanCI — ouvrir un fichier IFC",
                Filter = "Fichiers IFC (*.ifc)|*.ifc|Tous les fichiers (*.*)|*.*",
                CheckFileExists = true
            };
            if (dialog.ShowDialog(window) == true) RequestAnalyzeIfc(dialog.FileName);
            else if (window != null) { window.ViewModel.IsBusy = false; SetStatus("Aucun fichier IFC choisi."); }
        }

        public void RequestAnalyzeIfc(string path) => Run("Analyse IFC", () =>
        {
            if (window == null || string.IsNullOrEmpty(path)) return;
            BoqWindowViewModel vm = window.ViewModel;
            bool newFile = !string.Equals(path, ifcPath, StringComparison.OrdinalIgnoreCase);
            if (newFile)
            {
                // Nouveau fichier : ses propres parametres (fichier projet a cote de l'IFC).
                ifcPath = path;
                last = null;
                LoadProjectContext(vm, path);
            }
            SetStatus("Lecture de l'IFC « " + Path.GetFileName(path) + " »…");
            AnalysisOutcome outcome;
            try
            {
                outcome = StandaloneAnalysis.RunIfc(path, vm.CurrentManualLines(), vm.PriceLibraryPath, vm.ProjectEstimate);
            }
            catch (Exception ex)
            {
                BoqLog.Error("Analyse IFC.", ex);
                vm.IsBusy = false;
                SetStatus("Fichier IFC illisible : " + ex.Message);
                return;
            }
            if (outcome.Boq != null || outcome.Audit != null) last = outcome;
            vm.SetLevels(outcome.LevelElevations.OrderBy(kv => kv.Value).Select(kv => kv.Key));
            vm.SetDashboardModel(null);
            ShowOutcome(outcome);
            ShowModel3D(outcome, path);
            vm.SetChanges(ChangesViewModel.From(null, "DanCI autonome : « Ce qui a changé » compare les analyses de maquettes Revit, pas les fichiers IFC."));
            window.Title = "DanCI — " + Path.GetFileName(path);
            SetStatus("IFC analysé : " + outcome.ScopeDescription + ". Exporter crée les fichiers à côté de l'IFC.");
        });

        public void RequestRecompute(IReadOnlyList<ManualLine> manualLines) => Run("Recalcul", () =>
        {
            if (last == null)
            {
                window?.ViewModel.Apply(new AnalysisOutcome { Failure = "Forfaits enregistrés. Ouvrez un fichier IFC pour les voir dans le BOQ." });
                return;
            }
            AnalysisOutcome r = StandaloneAnalysis.Recompute(last, manualLines, window?.ViewModel.PriceLibraryPath, window?.ViewModel.ProjectEstimate);
            if (r.Boq != null) last = r;
            ShowOutcome(r);
        });

        // ------------------------------------------------------------------ exports

        public void RequestExport() => Run("Export", () =>
        {
            if (!HasBoq()) return;
            Export.ExportResult r = StandaloneAnalysis.ExportAll(ifcPath, last, Identity(), window?.ViewModel.ProjectCover, window?.ViewModel.ProjectSchedule);
            if (r.Files.Count == 0) { SetStatus("Export en échec : " + string.Join(" | ", r.Errors)); return; }
            string folder = Path.GetDirectoryName(r.Files[0]);
            SetStatus(r.Files.Count + " fichier(s) écrit(s) dans " + folder + (r.Errors.Count > 0 ? " — PARTIEL : " + string.Join(" | ", r.Errors) : string.Empty));
            try { Process.Start(new ProcessStartInfo(folder) { UseShellExecute = true }); } catch (Exception ex) { BoqLog.Warn("Dossier non ouvert : " + ex.Message); }
        });

        public void RequestExportWord() => Run("Devis Word", () =>
        {
            if (!HasBoq()) return;
            string path = StandaloneAnalysis.ExportWord(ifcPath, last, Identity(), window?.ViewModel.ProjectCover, window?.ViewModel.ProjectSchedule);
            SetStatus("Devis Word écrit : " + path);
            OpenFile(path);
        });

        public void RequestExportIllustrated() => Run("Devis illustré", () =>
        {
            if (!HasBoq()) return;
            string path = StandaloneAnalysis.ExportIllustrated(ifcPath, last, Identity(), window?.ViewModel.ProjectCover, window?.ViewModel.ProjectSchedule);
            SetStatus("Devis illustré écrit : " + path);
            OpenFile(path);
        });

        public void RequestExportEnglish() => Run("BOQ en anglais", () =>
        {
            if (!HasBoq()) return;
            var r = StandaloneAnalysis.ExportEnglish(ifcPath, last, Identity(), window?.ViewModel.ProjectCover, out string problem);
            SetStatus((problem != null ? problem + " " : string.Empty) + "BOQ en anglais écrit : " + r.Xlsx + " et " + Path.GetFileName(r.Pdf) +
                      (r.Untranslated > 0 ? " — " + r.Untranslated + " texte(s) gardé(s) en français." : " — tout est traduit."));
            OpenFile(r.Pdf);
        });

        public void RequestPriceTemplate() => Run("Modèle des prix", () =>
        {
            LoadResult load = ConfigurationLoader.LoadDirectory(StandaloneAnalysis.ConfigDirectory);
            StandaloneAnalysis.UsePriceLibrary(load, window?.ViewModel.PriceLibraryPath);
            string folder = ifcPath != null ? StandaloneAnalysis.OutputFolder(ifcPath) : StandaloneAnalysis.DefaultFolder;
            Directory.CreateDirectory(folder);
            string name = ifcPath != null ? StandaloneAnalysis.Stem(ifcPath) : "DanCI";
            string path = Path.Combine(folder, name + "_prix.xlsx");
            Export.Excel.PriceLibraryWorkbook.WriteTemplate(path, load.Configuration?.Mapping, load.Configuration?.Prices);
            SetStatus("Modèle des prix écrit : " + path + " — remplissez les PU, puis « Choisir… » ce classeur pour l'importer.");
            OpenFolder(path);
        });

        public void RequestCharter() => Run("Charte de modélisation", () =>
        {
            string missing = Export.BoqExporter.MissingPdfComponents();
            if (missing != null) { SetStatus("Charte non créée : " + missing); return; }
            Core.Audit.ModelCheckReport check = last?.Quantities != null && last.Quantities.Count > 0
                ? Core.Audit.ModelCharter.Check(last.Quantities, last.Audit, last.LevelElevations) : null;
            byte[] pdf = Export.Pdf.CharterPdf.Generate(check, window?.ViewModel.ProjectIdentity?.Name ?? last?.DocumentTitle);
            Directory.CreateDirectory(StandaloneAnalysis.DefaultFolder);
            string path = Path.Combine(StandaloneAnalysis.DefaultFolder, "Charte_de_modelisation_DanCI.pdf");
            File.WriteAllBytes(path, pdf);
            SetStatus("Charte de modélisation créée : " + path);
            OpenFile(path);
        });

        // ------------------------------------------------------------------ parametres et prix du projet

        public void RequestSaveProject(ProjectFile project) => Run("Enregistrement du projet", () => SaveProject(project));

        public void RequestSaveSettings(ProjectFile project, IReadOnlyList<Core.Pricing.PriceEdit> prices, PartyInfo company) => Run("Paramètres", () =>
        {
            if (company != null)
            {
                CompanyProfileStore.Save(CompanyProfileStore.DefaultPath, company);
                BoqLog.Info("Fiche entreprise enregistrée : " + CompanyProfileStore.DefaultPath);
            }
            if (window == null) return;
            BoqWindowViewModel vm = window.ViewModel;
            if (ifcPath == null)
            {
                vm.IsBusy = false;
                SetStatus(company != null ? "Fiche entreprise enregistrée. Ouvrez un fichier IFC pour enregistrer les paramètres du projet." : "Ouvrez d'abord un fichier IFC.");
                return;
            }
            string projectPath = ProjectPath;
            if (prices != null)
            {
                LoadResult load = ConfigurationLoader.LoadDirectory(StandaloneAnalysis.ConfigDirectory);
                StandaloneAnalysis.UsePriceLibrary(load, vm.PriceLibraryPath);
                var issues = new List<BoqIssue>();
                Core.Pricing.PriceLibrary updated = Core.Pricing.PriceEditor.Apply(load.Configuration?.Prices, prices, issues);
                if (updated == null)
                {
                    vm.IsBusy = false;
                    SetStatus("Prix NON enregistrés : " + string.Join(" | ", issues.Take(4).Select(i => i.Message)));
                    return;
                }
                // Jamais d'ecriture dans la bibliotheque de l'installation ni dans celle de l'entreprise.
                string target = vm.PriceLibraryPath;
                string sharedFile = Core.Pricing.SharedPriceLibrary.LoadSettings().Path;
                if (!string.IsNullOrEmpty(target) && !string.IsNullOrEmpty(sharedFile) &&
                    string.Equals(Path.GetFullPath(target), Path.GetFullPath(sharedFile), StringComparison.OrdinalIgnoreCase))
                {
                    target = null;
                }
                if (string.IsNullOrEmpty(target))
                {
                    string stem = Path.GetFileName(projectPath);
                    stem = stem.Substring(0, stem.Length - ProjectFile.Extension.Length);
                    target = Path.Combine(Path.GetDirectoryName(projectPath), stem + "_prix.json");
                    updated.Name = "Prix du projet " + stem;
                }
                else if (File.Exists(target))
                {
                    File.Copy(target, target + ".bak", overwrite: true);
                }
                Directory.CreateDirectory(Path.GetDirectoryName(target));
                Core.Pricing.PriceLibraryStore.Save(target, updated);
                BoqLog.Info("Prix du projet enregistrés : " + target + " (" + updated.Prices.Count + " prix).");
                vm.PriceLibraryPath = target;
                project = vm.BuildProjectFile();
            }
            if (!SaveProject(project)) { vm.IsBusy = false; return; }
            RefreshPriceRows(vm);
            LoadResult reloaded = ConfigurationLoader.LoadDirectory(StandaloneAnalysis.ConfigDirectory);
            vm.Settings.Load(project, projectPath, new ProjectInfo { Name = Path.GetFileNameWithoutExtension(ifcPath) }, reloaded.Configuration?.Settings);
            vm.Settings.ClientParty.Load(project.ClientParty?.Resolve(projectPath));
            vm.Settings.LoadSchedule(project.Schedule, CatalogLots(reloaded, last?.Boq));
            vm.Settings.LoadExtraction(project.Extraction, reloaded.Configuration?.Extraction, Levels);
            if (company != null) vm.Settings.Company.Load(company);
            if (last != null) Recompute("Paramètres du projet enregistrés ; BOQ recalculé.");
            else { vm.IsBusy = false; SetStatus("Paramètres du projet enregistrés : " + projectPath + ". Ouvrez l'analyse."); }
        });

        public void RequestPriceLibrary(string path) => Run("Bibliothèque de prix", () =>
        {
            if (window == null) return;
            string chosen = path;
            if (path != null && path.EndsWith(".xlsx", StringComparison.OrdinalIgnoreCase))
            {
                var issues = new List<BoqIssue>();
                Core.Pricing.PriceLibrary lib = Export.Excel.PriceLibraryWorkbook.Read(path, issues);
                if (issues.Any(i => i.Severity == IssueSeverity.Error))
                {
                    SetStatus("Import refusé : " + string.Join(" | ", issues.Where(i => i.Severity == IssueSeverity.Error).Take(3).Select(i => i.Message)));
                    return;
                }
                chosen = Path.ChangeExtension(path, ".json");
                Core.Pricing.PriceLibraryStore.Save(chosen, lib);
                BoqLog.Info("Bibliothèque importée : " + path + " -> " + chosen + " (" + lib.Prices.Count + " prix).");
            }
            window.ViewModel.PriceLibraryPath = chosen;
            if (ifcPath != null) SaveProject(window.ViewModel.BuildProjectFile());
            RefreshPriceRows(window.ViewModel);
            SetStatus(chosen == null ? "Prix : bibliothèque de l'installation." : "Prix : " + Path.GetFileName(chosen) + ".");
            Recompute(null);
        });

        public void RequestPriceRegion(string region) => Run("Région des prix", () =>
        {
            StandaloneAnalysis.PriceRegion = string.IsNullOrWhiteSpace(region) ? null : region;
            Recompute("Région des prix : " + (StandaloneAnalysis.PriceRegion ?? "aucune") + ".");
        });

        // ------------------------------------------------------------------ licence

        public void RequestActivation() => Run("Activation", () =>
        {
            if (window == null) return;
            AddinLicense.ShowActivation();
            ShowLicense(window.ViewModel);
        });

        public void RequestInstallLicense(string path) => Run("Licence", () =>
        {
            if (window == null || string.IsNullOrEmpty(path)) return;
            Core.Licensing.LicenseStatus s = Core.Licensing.LicenseManager.Install(path, AddinLicense.MachineCode, DateTime.Today);
            if (s.State != Core.Licensing.LicenseState.Licensed)
            {
                SetStatus("Licence NON installée : " + s.Title + " — " + s.Detail);
                return;
            }
            AddinLicense.Refresh();
            ShowLicense(window.ViewModel);
            SetStatus("Licence installée : " + s.Title + ".");
        });

        // ------------------------------------------------------------------ validation (fichiers seulement)

        public void RequestValidationTemplate() => Run("Gabarit de validation", () =>
        {
            if (!HasBoq()) return;
            string path = Path.Combine(StandaloneAnalysis.OutputFolder(ifcPath), StandaloneAnalysis.Stem(ifcPath) + "_validation_gabarit.xlsx");
            Export.Validation.ValidationWorkbook.WriteTemplate(path, last.Quantities, last.Boq, last.DocumentTitle);
            SetStatus("Gabarit écrit : " + path + " — à faire remplir à la main, puis « Comparer au gabarit rempli ».");
            OpenFolder(path);
        });

        public void RequestManualComparison(string filledTemplatePath) => Run("Comparaison au gabarit", () =>
        {
            if (!HasBoq()) return;
            List<Core.Validation.ManualEntry> manual = Export.Validation.ValidationWorkbook.ReadManual(filledTemplatePath);
            if (manual.Count == 0) { SetStatus("Le gabarit ne contient aucune quantité manuelle (colonne « Quantité manuelle »)."); return; }
            var report = Core.Validation.TakeoffComparer.Compare(last.Quantities, last.Boq, manual);
            string path = Path.Combine(StandaloneAnalysis.OutputFolder(ifcPath), StandaloneAnalysis.Stem(ifcPath) + "_validation_rapport.xlsx");
            Export.Validation.ValidationWorkbook.WriteComparison(path, report, last.DocumentTitle, Core.Validation.QuantityFingerprint.Compute(last.Quantities));
            SetStatus(manual.Count + " mesure(s) manuelle(s) comparée(s). Rapport : " + path);
            OpenFolder(path);
        });

        public void RequestRunComparison(string rawCsvA, string rawCsvB) => Run("Comparaison de deux métrés", () =>
        {
            var a = Export.Csv.QuantityCsvReader.ReadFile(rawCsvA);
            var b = Export.Csv.QuantityCsvReader.ReadFile(rawCsvB);
            var report = Core.Validation.RunComparer.Compare(a, b);
            string path = Path.Combine(Path.GetDirectoryName(rawCsvA),
                "DanCI_reproductibilite_" + DateTime.Now.ToString("yyyyMMdd-HHmmss", System.Globalization.CultureInfo.InvariantCulture) + ".xlsx");
            Export.Validation.ValidationWorkbook.WriteRunComparison(path, report, rawCsvA, rawCsvB);
            SetStatus((report.Identical ? "Métrés IDENTIQUES." : report.Differences.Count + " différence(s).") + " Rapport : " + path);
            OpenFolder(path);
        });

        // ------------------------------------------------------------------ fonctions propres a Revit (etape 2 et suivantes)

        public void RequestPreview() => RevitOnly("Aperçu");

        // ------------------------------------------------------------------ vue 3D integree (0.252.0)

        /// <summary>Batiment du tableau de bord + vue 3D integree, a partir des formes lues dans l'IFC. Tout echec laisse le metre intact.</summary>
        private void ShowModel3D(AnalysisOutcome outcome, string path)
        {
            ModelGeometry geometry = StandaloneAnalysis.Geometry;
            BoqWindowViewModel vm = window.ViewModel;
            try
            {
                if (geometry != null && geometry.Elements.Count > 0)
                {
                    List<string> order = vm.Dashboard?.Visuals?.Levels.Select(l => l.Level).ToList() ?? Levels.ToList();
                    var model = Core.Dashboard.BuildingModel3D.Build(geometry, outcome.Quantities, order);
                    model.Note = "Bâtiment 3D lu dans l'IFC : " + model.ElementCount + " élément(s)."
                        + (model.FarElements > 0 ? " " + model.FarElements + " objet(s) très éloigné(s) écarté(s)." : string.Empty);
                    vm.SetDashboardModel(model.IsEmpty ? null : model);
                }
            }
            catch (Exception ex)
            {
                BoqLog.Error("Bâtiment 3D du tableau de bord (IFC) non construit.", ex);
                try { vm.SetDashboardModel(null); } catch { }
            }
            try
            {
                bool existed = viewer != null;
                Viewer3DWindow v = Viewer(activate: false);   // une nouvelle fenetre charge deja le dernier IFC
                if (existed || !ReferenceEquals(last, outcome)) v.SetModel(Path.GetFileName(path), geometry, outcome.Quantities, outcome.Boq);
            }
            catch (Exception ex)
            {
                BoqLog.Error("Vue 3D intégrée non ouverte.", ex);
            }
        }

        /// <summary>Fenetre « DanCI — Vue 3D » : creee au besoin (rouverte si elle a ete fermee), toujours devant la fenetre DanCI.</summary>
        private Viewer3DWindow Viewer(bool activate)
        {
            if (viewer == null)
            {
                viewer = new Viewer3DWindow { Owner = window, ShowActivated = activate };
                viewer.Closed += (s, e) => viewer = null;
                if (last != null && ifcPath != null)
                    viewer.SetModel(Path.GetFileName(ifcPath), StandaloneAnalysis.Geometry, last.Quantities, last.Boq);
                viewer.Show();
            }
            else
            {
                if (viewer.WindowState == WindowState.Minimized) viewer.WindowState = WindowState.Normal;
                if (!viewer.IsVisible) viewer.Show();
                if (activate) viewer.Activate();
            }
            return viewer;
        }

        /// <summary>Vue 3D prete ? Sinon explique pourquoi dans la barre d'etat.</summary>
        private Viewer3DWindow Ready3D(string what)
        {
            if (window != null) window.ViewModel.IsBusy = false;
            if (last == null || ifcPath == null)
            {
                SetStatus(what + " : ouvrez d'abord un fichier IFC.");
                return null;
            }
            Viewer3DWindow v = Viewer(activate: true);
            if (v.DrawnCount == 0)
            {
                SetStatus(what + " : aucune forme 3D lisible dans cet IFC (le métré reste juste).");
                return null;
            }
            return v;
        }

        public void RequestSelection(IReadOnlyCollection<ElementRef> elements) => Run("Sélection", () =>
        {
            Viewer3DWindow v = Ready3D("Sélection");
            if (v == null) return;
            var ids = (elements ?? new ElementRef[0]).Select(r => r.ElementId).Distinct().ToList();
            int shown = v.ShowSelection(ids, null);
            SetStatus(shown == ids.Count
                ? shown + " élément(s) en orange dans la vue 3D."
                : shown + " élément(s) sur " + ids.Count + " montré(s) dans la vue 3D (les autres n'ont pas de forme 3D dans l'IFC).");
        });

        public void RequestIsolate(IReadOnlyCollection<long> hostElementIds, string label) => Run("Isoler", () =>
        {
            Viewer3DWindow v = Ready3D("Isoler");
            if (v == null) return;
            int shown = v.ShowIsolated(hostElementIds ?? new long[0], label);
            SetStatus("Vue 3D : " + shown + " élément(s) isolé(s)" + (string.IsNullOrWhiteSpace(label) ? "." : " — " + label + "."));
        });

        public void RequestResetIsolation() => Run("Vue 3D", () =>
        {
            if (viewer == null) return;   // rien a remettre
            viewer.ShowNormal(null);
            SetStatus("Vue 3D : tous les éléments, couleurs de la maquette.");
        });

        public void RequestColorize(Core.Dashboard.ColoringMode mode) => Run("Vue 3D colorée", () =>
        {
            Viewer3DWindow v = Ready3D("Vue 3D colorée");
            if (v == null || last?.Boq == null) return;
            Core.Dashboard.ColoringResult r = Core.Dashboard.ModelColoring.Build(last.Boq, mode);
            string name = mode == Core.Dashboard.ColoringMode.Reliability ? "statut (mesuré, estimé, forfait)"
                        : mode == Core.Dashboard.ColoringMode.Price ? "prix renseigné ou manquant"
                        : mode == Core.Dashboard.ColoringMode.Cost ? "coût de l'élément" : "lot";
            int shown = v.ShowColors(r.Colors, r.Legend, "Couleurs par " + name);
            SetStatus("Vue 3D colorée par " + name + " : " + shown + " élément(s). Les éléments hors métré sont en verre.");
        });

        public void RequestTrackingView(IReadOnlyDictionary<ElementRef, string> colors, string legend) => Run("Vue 3D du suivi", () =>
        {
            Viewer3DWindow v = Ready3D("Vue 3D du suivi");
            if (v == null) return;
            var byId = new Dictionary<long, string>();
            foreach (var kv in colors ?? new Dictionary<ElementRef, string>()) byId[kv.Key.ElementId] = kv.Value;
            int shown = v.ShowColors(byId, null, string.IsNullOrWhiteSpace(legend) ? "Suivi d'exécution" : legend);
            SetStatus("Vue 3D du suivi : " + shown + " élément(s) colorés.");
        });

        /// <summary>Simulation 4D dans la vue 3D integree. TOUJOURS signaler l'image au Studio (sinon il attend).</summary>
        public void RequestSimulation4D(Sim4DFrame frame)
        {
            if (frame == null) return;
            Dispatcher d = window?.Dispatcher ?? Application.Current?.Dispatcher;
            Action draw = () =>
            {
                try
                {
                    if (viewer == null && (last == null || ifcPath == null)) return;
                    Viewer3DWindow v = Viewer(activate: false);
                    v.ShowFrame(frame.Built, frame.Running, frame.All, frame.Label, frame.AngleDeg, frame.ElevationDeg);
                    if (!string.IsNullOrEmpty(frame.Record) && !recordNoticeShown)
                    {
                        recordNoticeShown = true;
                        SetStatus("Simulation 4D dans la vue 3D. Enregistrement vidéo : disponible dans DanCI pour Revit.");
                    }
                }
                catch (Exception ex) { BoqLog.Error("Image de simulation 4D non dessinée.", ex); }
                finally
                {
                    try { frame.Applied?.Invoke(); } catch (Exception ex) { BoqLog.Warn("Studio 4D : signal d'image : " + ex.Message); }
                }
            };
            if (d == null) draw(); else d.BeginInvoke(DispatcherPriority.Render, draw);   // jamais en direct : le Studio enchaine l'image suivante sur ce signal
        }

        public void RequestEndSimulation4D() => Run("Fin de simulation", () =>
        {
            recordNoticeShown = false;
            viewer?.ShowNormal(null);
        });
        public void RequestShowChart() => RevitOnly("Panneau Diagramme");
        public void RequestSchedules() => RevitOnly("Nomenclatures Revit");
        public void RequestExcavation3D(IReadOnlyList<ElementQuantity> excavations) => RevitOnly("Fouilles en 3D");
        public void RequestSimulationReport(Sim4DReportRequest request) => RevitOnly("Rapport de simulation 4D");
        public void RequestUserGuide(IReadOnlyDictionary<string, byte[]> captures) => RevitOnly("Guide illustré");
        public void RequestWriteParameters() => RevitOnly("Écrire les codes et prix dans le modèle");
        public void RequestSharedLibrary(string path, bool create) => RevitOnly("Bibliothèque de l'entreprise (réglage)");
        public void RequestPublishPrices(string note) => RevitOnly("Publier les prix de l'entreprise");
        public void RequestSaveSharedAdministration(string name, IReadOnlyList<string> managers, IReadOnlyList<KeyValuePair<string, decimal>> regions) => RevitOnly("Administration de la bibliothèque");
        public void RequestRevisionComparison(string snapshotPath) => RevitOnly("Comparaison de révisions");
        public void RequestAmendmentExport(Core.Contract.AmendmentExportRequest request) => RevitOnly("Avenants");
        public void RequestCashflowExport(Core.Contract.CashflowExportRequest request) => RevitOnly("Plan de trésorerie");
        public void RequestSupplyExport(Core.Planning.SupplyExportRequest request) => RevitOnly("Approvisionnements");
        public void RequestDiaryExport(Core.Planning.DiaryExportRequest request) => RevitOnly("Journal de chantier");
        public void RequestReserveExport(Core.Planning.ReserveExportRequest request) => RevitOnly("Réserves");
        public void RequestSubcontractExport(Core.Contract.SubcontractExportRequest request) => RevitOnly("Sous-traitance");
        public void RequestMeetingRiskExport(Core.Planning.MeetingRiskExportRequest request) => RevitOnly("Réunions et risques");
        public void RequestSiteReportExport(Core.Planning.SiteReportRequest request) => RevitOnly("Rapport de chantier");
        public void RequestDocumentExport(Core.Planning.DocumentExportRequest request) => RevitOnly("Documents de chantier");
        public void RequestTenderExport(Core.Contract.TenderExportRequest request) => RevitOnly("Appel d'offres");
        public void RequestRoomBookExport(bool roombookStyle = false) => RevitOnly("Carnet des pièces (pièces Revit)");
        public void RequestBarScheduleExport() => RevitOnly("Ferraillage (armatures Revit)");
        public void RequestCarbonExport() => RevitOnly("Bilan carbone");
        public void RequestCarbonFactors() => RevitOnly("Facteurs carbone");
        public void RequestCarbonReload() => RevitOnly("Bilan carbone");
        public void RequestColorizeCarbon() => RevitOnly("Vue 3D carbone");
        public void RequestUValues() => RevitOnly("Valeurs U");
        public void RequestHeatLossReload() => RevitOnly("Déperditions");
        public void RequestHeatLossExport() => RevitOnly("Déperditions");
        public void RequestColorizeHeatLoss() => RevitOnly("Vue 3D des déperditions");
        public void RequestCreateSheets(Core.Sheets.SheetOptions options, ProjectInfo info) => RevitOnly("Mise en feuille");
        public void RequestUpdateTitleBlocks(ProjectInfo info, Core.Sheets.SheetOptions look) => RevitOnly("Cartouches");
        public void RequestEnergyExport() => RevitOnly("Énergie");
        public void RequestColorizeEnergy() => RevitOnly("Vue 3D énergie");
        public void RequestFreezeRevision() => RevitOnly("Figer une révision");
        public void RequestSelectionForTracking(Action<IReadOnlyCollection<ElementRef>, string> onSelection) => RevitOnly("Suivi par sélection");
        /// <summary>
        /// 0.253.0 (etape 3) : metre sur plan DXF sans Revit. Le plan choisi est lu (lignes, polylignes, arcs, blocs par
        /// calque), mis en metres (unite du fichier, sinon demandee) et ouvert dans la page de metre, comme le DWG de Revit.
        /// </summary>
        public void RequestCadDrawing(Action<Core.Takeoff.PlanDrawing, string> onDrawing)
        {
            if (window != null) window.ViewModel.IsBusy = false;
            var dialog = new Microsoft.Win32.OpenFileDialog
            {
                Title = "DanCI — ouvrir un plan DXF pour le métré",
                Filter = "Plans DXF (*.dxf)|*.dxf|Dessins DWG (*.dwg)|*.dwg|Tous les fichiers (*.*)|*.*",
                CheckFileExists = true
            };
            try { if (ifcPath != null) dialog.InitialDirectory = Path.GetDirectoryName(ifcPath); } catch (ArgumentException) { }
            if (dialog.ShowDialog(window) != true)
            {
                onDrawing?.Invoke(null, "Aucun plan DXF choisi.");
                return;
            }
            string path = dialog.FileName;
            SetStatus("Lecture du plan « " + Path.GetFileName(path) + " »…");
            Dispatcher ui = window?.Dispatcher ?? Application.Current?.Dispatcher;
            System.Threading.Tasks.Task.Run(() =>
            {
                Core.Takeoff.DxfDocument doc = null;
                string problem;
                try { doc = Core.Takeoff.DxfReader.Load(path, out problem); }
                catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException || ex is OutOfMemoryException)
                {
                    BoqLog.Warn("Plan DXF illisible : " + ex.Message);
                    problem = "Plan illisible : " + ex.Message + " (fichier ouvert dans un autre logiciel ?)";
                }
                Action next = () => OpenDxf(doc, problem, onDrawing);
                if (ui == null) next(); else ui.BeginInvoke(DispatcherPriority.Background, next);
            });
        }

        private void OpenDxf(Core.Takeoff.DxfDocument doc, string problem, Action<Core.Takeoff.PlanDrawing, string> onDrawing)
        {
            try
            {
                if (doc == null) { onDrawing?.Invoke(null, problem ?? "Plan DXF illisible."); return; }
                double? factor = doc.UnitToMeters;
                string unit = doc.UnitName;
                if (!factor.HasValue)
                {
                    (double w, double h) = Core.Takeoff.DxfReader.Extent(doc);
                    var ask = new DxfUnitDialog(doc.Name, w, h) { Owner = window };
                    if (ask.ShowDialog() != true || !ask.UnitToMeters.HasValue)
                    {
                        onDrawing?.Invoke(null, "Unité du plan non choisie : plan non ouvert.");
                        return;
                    }
                    factor = ask.UnitToMeters;
                    unit = ask.UnitName + " (choisi par vous)";
                }
                Core.Takeoff.PlanDrawing drawing = Core.Takeoff.DxfReader.ToDrawing(doc, factor.Value);
                if (drawing.Polylines.Count == 0 && drawing.Blocks.Count == 0)
                {
                    onDrawing?.Invoke(null, "Le plan « " + doc.Name + " » ne contient ni ligne ni bloc à métrer (calques gelés ou éteints ?).");
                    return;
                }
                var notes = new List<string> { "Unité du plan : " + unit + "." };
                if (doc.HiddenLayerEntities > 0) notes.Add(doc.HiddenLayerEntities + " objet(s) sur des calques gelés ou éteints ignoré(s).");
                if (doc.PaperSpaceEntities > 0) notes.Add(doc.PaperSpaceEntities + " objet(s) de l'espace papier (cartouche, mise en page) ignoré(s).");
                if (doc.Skipped.Count > 0) notes.Add("Non lus : " + string.Join(", ", doc.Skipped.OrderBy(x => x).Take(6)) + ".");
                if (drawing.Truncated) notes.Add("Plan très chargé : lecture arrêtée à " + Core.Takeoff.PlanTakeoff.MaxVertices.ToString("#,##0", System.Globalization.CultureInfo.GetCultureInfo("fr-FR")) + " sommets.");
                BoqLog.Info("Métré DXF : « " + drawing.Name + " », unité " + unit + ", " + drawing.Layers.Count + " calques, " + drawing.Polylines.Count + " lignes, " + drawing.Blocks.Count + " blocs. " + string.Join(" ", notes));
                onDrawing?.Invoke(drawing, string.Join(" ", notes));
            }
            catch (Exception ex)
            {
                BoqLog.Error("Plan DXF.", ex);
                onDrawing?.Invoke(null, "Plan DXF non ouvert : " + ex.Message + " (détails dans le journal).");
            }
        }

        public void RequestEnglishGlossary() => RevitOnly("Glossaire anglais");
        public void RequestMercuriale(string path, Action<Core.Pricing.MercurialeTable, string> onRead) => RevitOnly("Mercuriale");
    }
}

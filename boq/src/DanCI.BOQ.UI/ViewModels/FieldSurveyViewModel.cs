using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Windows.Input;
using DanCI.BOQ.Core;
using DanCI.BOQ.Core.Planning;
using DanCI.BOQ.UI.Mvvm;

namespace DanCI.BOQ.UI.ViewModels
{
    /// <summary>
    /// 0.234.0 : SUIVI TERRAIN MOBILE (onglet « Suivi de chantier »). « Relevé mobile… » ecrit une page HTML
    /// autonome a ouvrir sur le telephone ; « Importer un relevé terrain… » applique le fichier de retour
    /// (etats des elements, avancements, notes, photos). Le modele Revit n'est jamais modifie.
    /// </summary>
    public sealed partial class BoqWindowViewModel
    {
        private ICommand prepareFieldSurveyCommand, importFieldSurveyCommand;

        private string FieldProjectName => ProjectIdentity?.Name ?? outcome?.DocumentTitle ?? "Projet";

        /// <summary>Dossier des releves (photos, notes) a cote du fichier projet.</summary>
        private string FieldFolder()
        {
            if (string.IsNullOrEmpty(ProjectFilePath)) return null;
            string name = Path.GetFileNameWithoutExtension(ProjectFilePath);
            if (name.EndsWith(".danciboq", StringComparison.OrdinalIgnoreCase)) name = Path.GetFileNameWithoutExtension(name);
            return Path.Combine(Path.GetDirectoryName(ProjectFilePath) ?? string.Empty, name + "_releves_terrain");
        }

        public ICommand PrepareFieldSurveyCommand => prepareFieldSurveyCommand ?? (prepareFieldSurveyCommand = new RelayCommand(_ =>
        {
            var fr = CultureInfo.GetCultureInfo("fr-FR");
            FieldPackage pkg;
            try
            {
                pkg = FieldSurvey.Build(WorkPlan, outcome?.Boq, savedProgress, trackingDate, FieldProjectName, outcome?.LevelElevations,
                                        savedPlanning?.Progress, ProductInfo.Name + " " + ProductInfo.ApplicationVersion);
            }
            catch (InvalidOperationException ex)
            {
                Status = ex.Message;
                return;
            }
            string folder = FieldFolder();
            var dlg = new Microsoft.Win32.SaveFileDialog
            {
                Title = "Relevé terrain : page à ouvrir sur le téléphone",
                Filter = "Page web (*.html)|*.html",
                FileName = "Releve_terrain_" + FieldSurvey.SafeName(FieldProjectName, 40) + "_" + DateTime.Today.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture) + ".html",
                InitialDirectory = folder != null && Directory.Exists(Path.GetDirectoryName(folder)) ? Path.GetDirectoryName(folder) : Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments)
            };
            if (dlg.ShowDialog() != true) return;
            try
            {
                FieldSurveyPage.Write(pkg, dlg.FileName);
            }
            catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException)
            {
                Status = "Page du relevé non écrite : " + ex.Message;
                return;
            }
            int els = pkg.Elements.Count;
            Status = "Page du relevé prête (" + pkg.Tasks.Count + " tâches, " + els.ToString("N0", fr) + " éléments) : envoyez « " + Path.GetFileName(dlg.FileName) +
                     " » sur le téléphone (WhatsApp, e-mail, câble) et ouvrez-la dans le navigateur (Chrome, Safari). Elle marche sans internet. Au retour : « Importer un relevé terrain… ».";
            try { System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo("explorer.exe", "/select,\"" + dlg.FileName + "\"") { UseShellExecute = true }); }
            catch (Exception) { /* l'explorateur est un confort */ }
        }, _ => WorkPlan != null && WorkPlan.Tasks.Count > 0));

        public ICommand ImportFieldSurveyCommand => importFieldSurveyCommand ?? (importFieldSurveyCommand = new RelayCommand(_ =>
        {
            var fr = CultureInfo.GetCultureInfo("fr-FR");
            var dlg = new Microsoft.Win32.OpenFileDialog
            {
                Title = "Importer un relevé terrain (fichier envoyé par le téléphone)",
                Filter = "Relevé terrain DanCI (*.json)|*.json|Tous les fichiers (*.*)|*.*"
            };
            if (dlg.ShowDialog() != true) return;
            var problems = new List<string>();
            FieldReturn r;
            try
            {
                r = FieldSurvey.Read(File.ReadAllText(dlg.FileName, Encoding.UTF8), problems);
            }
            catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException)
            {
                Status = "Relevé illisible : " + ex.Message;
                return;
            }
            if (r == null) { Status = string.Join(" ", problems); return; }

            FieldImportResult res = FieldSurvey.Apply(r, WorkPlan, savedProgress, savedPlanning.Progress, FieldProjectName);
            string saved = SaveFieldAttachments(r, res, dlg.FileName);

            // La date d'etat suit le releve le plus recent.
            if (savedProgress.StatusDate.HasValue && savedProgress.StatusDate.Value > trackingDate)
            {
                trackingDate = savedProgress.StatusDate.Value;
                Raise(nameof(TrackingDate));
            }
            RefreshTracking();
            LoadPlanning(outcome, keepStatus: true);
            string who = string.IsNullOrWhiteSpace(r.Surveyor) ? string.Empty : " par " + r.Surveyor.Trim();
            var msg = new StringBuilder("Relevé du " + r.SurveyDate.ToString("dd/MM/yyyy", fr) + who + " importé : " +
                                        res.Done + " réalisé(s), " + res.InProgress + " en cours, " + res.Cleared + " effacé(s)" +
                                        (res.TaskPercents > 0 ? ", " + res.TaskPercents + " avancement(s) de tâche" : string.Empty) + ".");
            if (saved != null) msg.Append(" " + saved);
            foreach (string w in problems.Concat(res.Warnings)) msg.Append(" " + w);
            SaveTracking(msg.ToString());
        }, _ => WorkPlan != null && WorkPlan.Tasks.Count > 0));

        /// <summary>Photos et notes du releve, rangees dans un dossier a cote du projet. Renvoie une phrase de bilan.</summary>
        private string SaveFieldAttachments(FieldReturn r, FieldImportResult res, string sourceFile)
        {
            if (r.Photos.Count == 0 && res.Notes.Count == 0) return null;
            var fr = CultureInfo.GetCultureInfo("fr-FR");
            string root = FieldFolder() ?? Path.Combine(Path.GetDirectoryName(sourceFile) ?? string.Empty, "Releves_terrain");
            string dir = Path.Combine(root, r.SurveyDate.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture) +
                                            (string.IsNullOrWhiteSpace(r.Surveyor) ? string.Empty : "_" + FieldSurvey.SafeName(r.Surveyor, 30)));
            try
            {
                Directory.CreateDirectory(dir);
                var names = WorkPlan?.Tasks.ToDictionary(t => t.Id, t => t.Name, StringComparer.Ordinal) ?? new Dictionary<string, string>();
                int photos = 0;
                foreach (FieldPhoto p in r.Photos)
                {
                    byte[] b = FieldSurvey.PhotoBytes(p);
                    if (b == null) continue;
                    string baseName = FieldSurvey.SafeName(Path.GetFileNameWithoutExtension(p.Name ?? "photo"), 50);
                    string path = Path.Combine(dir, baseName + ".jpg");
                    for (int i = 2; File.Exists(path); i++) path = Path.Combine(dir, baseName + "_" + i + ".jpg");
                    File.WriteAllBytes(path, b);
                    photos++;
                }
                if (res.Notes.Count > 0)
                {
                    var sb = new StringBuilder();
                    sb.AppendLine("Relevé terrain du " + r.SurveyDate.ToString("dddd dd MMMM yyyy", fr) + (string.IsNullOrWhiteSpace(r.Surveyor) ? string.Empty : " — " + r.Surveyor.Trim()));
                    sb.AppendLine("Projet : " + r.Project);
                    sb.AppendLine();
                    foreach (var n in res.Notes)
                    {
                        sb.AppendLine("■ " + (names.TryGetValue(n.TaskId, out string nm) ? nm : n.TaskId));
                        sb.AppendLine("  " + n.Note.Replace("\n", "\n  "));
                        sb.AppendLine();
                    }
                    File.AppendAllText(Path.Combine(dir, "Notes_de_chantier.txt"), sb.ToString(), new UTF8Encoding(true));
                }
                return photos + " photo(s) et " + res.Notes.Count + " note(s) rangées dans « " + dir + " ».";
            }
            catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException)
            {
                return "Photos et notes NON enregistrées (" + ex.Message + ").";
            }
        }
    }
}

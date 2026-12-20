using System;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Windows.Input;
using DanCI.BOQ.Core;
using DanCI.BOQ.Core.Planning;
using DanCI.BOQ.Core.Pricing;
using DanCI.BOQ.Core.Takeoff;
using DanCI.BOQ.UI.Mvvm;

namespace DanCI.BOQ.UI.ViewModels
{
    /// <summary>
    /// 0.237.0 : METRE SUR PLANS PDF OU DWG (onglet « Forfaits »). DanCI ecrit une page de metre autonome
    /// (catalogue des articles et prix inclus) et l'ouvre dans le navigateur ; pour un DWG, le dessin lu par
    /// Revit y est deja a l'echelle. Au retour, « Importer un métré sur plan… » ajoute les ouvrages comme
    /// lignes saisies du BOQ. Le modele Revit n'est jamais modifie.
    /// </summary>
    public sealed partial class BoqWindowViewModel
    {
        private ICommand planPdfCommand, planDwgCommand, importPlanCommand;

        /// <summary>
        /// Bouton du dessin CAO (0.253.0) : dans Revit « Dessin DWG de la vue… » (inchange) ; DanCI autonome le remplace
        /// par « Plan DXF… » (fichier choisi sur le disque). A regler avant l'ouverture de la fenetre.
        /// </summary>
        public string CadButtonText { get; set; } = "Dessin DWG de la vue…";

        public string CadButtonTip { get; set; } =
            "Lit le DWG (ou DXF, DGN) importé ou lié dans la vue active de Revit — sélectionnez-le s'il y en a plusieurs — et l'ouvre dans la page de métré, déjà à l'échelle, avec ses calques et leurs totaux.";

        public string CadReadingStatus { get; set; } = "Lecture du dessin DWG dans la vue active de Revit…";

        private string PlanProjectName => ProjectIdentity?.Name ?? outcome?.DocumentTitle ?? "Projet";

        private DanCI.BOQ.Core.Pricing.Currency PlanCurrency => outcome?.Boq?.Currency ?? outcome?.Configuration?.Settings?.Currency ?? DanCI.BOQ.Core.Pricing.Currency.USD;

        /// <summary>Dossier des pages de metre : a cote du fichier projet, sinon Documents\DanCI\BOQ.</summary>
        private string PlanFolder()
        {
            string dir;
            if (!string.IsNullOrEmpty(ProjectFilePath))
            {
                string name = Path.GetFileNameWithoutExtension(ProjectFilePath);
                if (name.EndsWith(".danciboq", StringComparison.OrdinalIgnoreCase)) name = Path.GetFileNameWithoutExtension(name);
                dir = Path.Combine(Path.GetDirectoryName(ProjectFilePath) ?? string.Empty, name + "_metres_sur_plans");
            }
            else dir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments), "DanCI", "BOQ", "Metres_sur_plans");
            Directory.CreateDirectory(dir);
            return dir;
        }

        private void OpenPlanPage(PlanDrawing drawing)
        {
            try
            {
                PlanTakeoffPackage pkg = PlanTakeoff.Package(outcome?.Configuration, PlanProjectName, PlanCurrency.ToString(),
                    ProductInfo.Name + " " + ProductInfo.ApplicationVersion, drawing);
                string stem = drawing == null ? "Metre_sur_plan_PDF" : "Metre_DWG_" + FieldSurvey.SafeName(Path.GetFileNameWithoutExtension(drawing.Name ?? "dessin"), 40);
                string path = Path.Combine(PlanFolder(), stem + "_" + FieldSurvey.SafeName(PlanProjectName, 30) + ".html");
                PlanTakeoffPage.Write(pkg, path);
                System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(path) { UseShellExecute = true });
                Status = (drawing == null
                    ? "Page de métré ouverte dans le navigateur : ouvrez le plan PDF, calez l'échelle, mesurez."
                    : "Dessin « " + drawing.Name + " » ouvert dans la page de métré (" + drawing.Layers.Count + " calques), déjà à l'échelle.") +
                    (pkg.Articles.Count == 0 ? " Aucun catalogue : analysez le projet d'abord pour choisir les articles et leurs prix." : " " + pkg.Articles.Count + " articles proposés.") +
                    " Au retour : « Importer un métré sur plan… ». Fichier : " + path;
            }
            catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException || ex is InvalidOperationException || ex is System.ComponentModel.Win32Exception)
            {
                Status = "Page de métré non ouverte : " + ex.Message;
            }
        }

        public ICommand PlanPdfCommand => planPdfCommand ?? (planPdfCommand = new RelayCommand(_ => OpenPlanPage(null), _ => !IsBusy));

        public ICommand PlanDwgCommand => planDwgCommand ?? (planDwgCommand = new RelayCommand(_ =>
        {
            Status = CadReadingStatus;
            host.RequestCadDrawing((drawing, problem) =>
            {
                if (drawing == null) { Status = problem ?? "Aucun dessin DWG lu."; return; }
                OpenPlanPage(drawing);
                if (problem != null) Status = problem + " " + Status;
            });
        }, _ => !IsBusy));

        public ICommand ImportPlanCommand => importPlanCommand ?? (importPlanCommand = new RelayCommand(_ =>
        {
            var dlg = new Microsoft.Win32.OpenFileDialog
            {
                Title = "Importer un métré sur plan (fichier « Envoyer à DanCI » de la page de métré)",
                Filter = "Métré sur plan DanCI (*.json)|*.json|Tous les fichiers (*.*)|*.*",
                InitialDirectory = SafeFolder()
            };
            if (dlg.ShowDialog() != true) return;
            PlanTakeoffReturn r;
            try { r = PlanTakeoff.Read(File.ReadAllText(dlg.FileName), out string problem); if (r == null) { Status = problem; return; } }
            catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException) { Status = "Fichier illisible : " + ex.Message; return; }

            PlanImportResult res = PlanTakeoff.ToManualLines(r, PlanTakeoff.Articles(outcome?.Configuration), PlanCurrency);
            if (res.Lines.Count == 0) { Status = "Aucune quantité dans ce métré sur plan." + (res.Warnings.Count > 0 ? " " + res.Warnings[0] : string.Empty); return; }
            // Un nouvel import du meme plan remplace le precedent (pas de double compte).
            var old = ManualLines.Where(m => PlanTakeoff.FromPlan(m.ToManualLine(), res.Plan)).ToList();
            foreach (var m in old) ManualLines.Remove(m);
            foreach (var m in res.Lines) ManualLines.Add(ManualLineRow.From(m));
            var fr = CultureInfo.GetCultureInfo("fr-FR");
            int unpriced = res.Lines.Count(l => !l.UnitPrice.HasValue);
            SaveProject(true);
            Status = res.Lines.Count + " ouvrage(s) du plan « " + res.Plan + " » ajouté(s) aux forfaits" + (old.Count > 0 ? " (" + old.Count + " ligne(s) de l'import précédent remplacée(s))" : string.Empty) +
                     (unpriced > 0 ? ", dont " + unpriced + " sans prix (à chiffrer)" : string.Empty) + "." +
                     (res.Warnings.Count > 0 ? " " + string.Join(" ", res.Warnings.Take(2)) : string.Empty) +
                     (outcome != null ? " Recalcul du BOQ…" : " Analysez le projet pour les voir dans le BOQ.");
        }, _ => !IsBusy));

        private string SafeFolder()
        {
            try { return PlanFolder(); }
            catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException) { return Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments); }
        }
    }
}

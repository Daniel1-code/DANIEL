using System;
using System.Reflection;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Autodesk.Revit.UI;
using DanCI.BimDoctor.Addin.Commands;
using DanCI.Studio.RevitCommon;

namespace DanCI.BimDoctor.Addin
{
    /// <summary>
    /// Point d'entree : panneau « BIM Doctor » dans l'onglet « DanCI » (partage avec DanCI BOQ et les autres
    /// extensions du Studio). Ne lit rien et n'ouvre aucune fenetre au demarrage de Revit.
    /// </summary>
    public sealed class BimDoctorApp : IExternalApplication
    {
        public const string PanelName = "BIM Doctor";

        public Result OnStartup(UIControlledApplication application)
        {
            Host.Log.Info("Démarrage DanCI BIM Doctor " + Host.Shared.Version + " (Revit " + application.ControlledApplication.VersionNumber + ").");
            string baseProblem = StudioRibbon.CheckSharedBase(Host.Shared);
            try
            {
                RibbonPanel panel = StudioRibbon.Panel(application, PanelName);
                string asm = Assembly.GetExecutingAssembly().Location;
                PushButton run = (PushButton)panel.AddItem(new PushButtonData("DanCI_BD_Diagnose", "Diagnostic", asm, typeof(DiagnoseCommand).FullName)
                {
                    ToolTip = "Contrôle la santé de la maquette : avertissements, imports DAO, familles, vues, pièces, liens, niveaux… Note sur 100 et conseils de correction.",
                    LongDescription = "Lecture seule (seul le bouton « Épingler » modifie la maquette, annulable par Ctrl+Z). Seuils modifiables dans config/bim_doctor.json. Historique à côté de la maquette.",
                    AvailabilityClassName = typeof(ProjectAvailable).FullName,
                    LargeImage = Stethoscope(32), Image = Stethoscope(16)
                });
                panel.AddSeparator();
                StudioRibbon.AddCommonButtons(panel, Host.Shared, "DanCI_BD", typeof(SettingsCommand), typeof(LicenseCommand), typeof(AboutCommand), typeof(AlwaysAvailable));
                run.Enabled = baseProblem == null;
            }
            catch (Exception ex)
            {
                Host.Log.Error("Ruban non créé.", ex);
                return Result.Failed;
            }
            if (baseProblem != null)
            {
                Host.Log.Error(baseProblem);
                TaskDialog.Show("DanCI BIM Doctor", baseProblem);
            }
            return Result.Succeeded;
        }

        public Result OnShutdown(UIControlledApplication application) => Result.Succeeded;

        /// <summary>Icone dessinee en code : une croix medicale sur un cube (la maquette).</summary>
        private static BitmapSource Stethoscope(int s) => StudioIcons.Draw(s, (dc, k) =>
        {
            dc.DrawRoundedRectangle(StudioIcons.Dark, null, StudioIcons.R(2, 6, 22, 22, k), 3 * k, 3 * k);
            dc.DrawRectangle(Brushes.White, null, StudioIcons.R(6, 10, 14, 14, k));
            dc.DrawEllipse(StudioIcons.Green, null, StudioIcons.P(24, 10, k), 7.5 * k, 7.5 * k);
            dc.DrawRectangle(Brushes.White, null, StudioIcons.R(22.5, 5, 3, 10, k));
            dc.DrawRectangle(Brushes.White, null, StudioIcons.R(19, 8.5, 10, 3, k));
        });
    }
}

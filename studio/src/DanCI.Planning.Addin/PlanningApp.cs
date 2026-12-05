using System;
using System.Reflection;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Autodesk.Revit.UI;
using DanCI.Planning.Addin.Commands;
using DanCI.Studio.RevitCommon;

namespace DanCI.Planning.Addin
{
    /// <summary>
    /// Point d'entree : panneau « BIM Planning » dans l'onglet « DanCI ». Ne lit rien et n'ouvre aucune fenetre
    /// au demarrage de Revit.
    /// </summary>
    public sealed class PlanningApp : IExternalApplication
    {
        public const string PanelName = "BIM Planning";

        public Result OnStartup(UIControlledApplication application)
        {
            Host.Log.Info("Démarrage DanCI BIM Planning " + Host.Shared.Version + " (Revit " + application.ControlledApplication.VersionNumber + ").");
            string baseProblem = StudioRibbon.CheckSharedBase(Host.Shared);
            try
            {
                RibbonPanel panel = StudioRibbon.Panel(application, PanelName);
                string asm = Assembly.GetExecutingAssembly().Location;
                PushButton run = (PushButton)panel.AddItem(new PushButtonData("DanCI_PL_Planning", "Planning 4D", asm, typeof(PlanningCommand).FullName)
                {
                    ToolTip = "Importe un planning Primavera P6 (.xer), MS Project (.xml) ou CSV, rattache les éléments Revit aux tâches et colore la vue à une date choisie.",
                    LongDescription = "Seuls « Colorer la vue » et « Effacer » modifient la vue active (couleurs, annulables par Ctrl+Z). Le métré, le Gantt et le suivi financier restent dans DanCI BOQ.",
                    AvailabilityClassName = typeof(ProjectAvailable).FullName,
                    LargeImage = Gantt(32), Image = Gantt(16)
                });
                panel.AddSeparator();
                StudioRibbon.AddCommonButtons(panel, Host.Shared, "DanCI_PL", typeof(SettingsCommand), typeof(LicenseCommand), typeof(AboutCommand), typeof(AlwaysAvailable));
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
                TaskDialog.Show("DanCI BIM Planning", baseProblem);
            }
            return Result.Succeeded;
        }

        public Result OnShutdown(UIControlledApplication application) => Result.Succeeded;

        /// <summary>Icone dessinee en code : trois barres de Gantt (vert, orange, bleu) sur fond sombre.</summary>
        private static BitmapSource Gantt(int s) => StudioIcons.Draw(s, (dc, k) =>
        {
            dc.DrawRoundedRectangle(StudioIcons.Dark, null, StudioIcons.R(1, 3, 30, 26, k), 3 * k, 3 * k);
            dc.DrawRectangle(StudioIcons.Green, null, StudioIcons.R(4, 7, 12, 5, k));
            dc.DrawRectangle(StudioIcons.Orange, null, StudioIcons.R(11, 14, 13, 5, k));
            dc.DrawRectangle(StudioIcons.Cyan, null, StudioIcons.R(18, 21, 10, 5, k));
            dc.DrawRectangle(Brushes.White, null, StudioIcons.R(20, 5, 1.5, 22, k));
        });
    }
}

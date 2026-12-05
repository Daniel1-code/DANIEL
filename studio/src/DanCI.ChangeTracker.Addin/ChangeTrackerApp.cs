using System;
using System.Linq;
using System.Reflection;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Autodesk.Revit.UI;
using DanCI.ChangeTracker.Addin.Commands;
using DanCI.Studio.RevitCommon;

namespace DanCI.ChangeTracker.Addin
{
    /// <summary>
    /// Point d'entree : panneau « Change Tracker » dans l'onglet « DanCI » (partage avec DanCI BOQ et les autres
    /// extensions du Studio). Ne lit rien et n'ouvre aucune fenetre au demarrage de Revit.
    /// </summary>
    public sealed class ChangeTrackerApp : IExternalApplication
    {
        public const string PanelName = "Change Tracker";

        public Result OnStartup(UIControlledApplication application)
        {
            Host.Log.Info("Démarrage DanCI Change Tracker " + Host.Version + " (Revit " + application.ControlledApplication.VersionNumber + ").");
            string baseProblem = StudioRibbon.CheckSharedBase(Host.Shared);
            try
            {
                CreateRibbon(application, baseProblem == null);
            }
            catch (Exception ex)
            {
                Host.Log.Error("Ruban non créé.", ex);
                return Result.Failed;
            }
            if (baseProblem != null)
            {
                Host.Log.Error(baseProblem);
                TaskDialog.Show("DanCI Change Tracker", baseProblem);
            }
            return Result.Succeeded;
        }

        public Result OnShutdown(UIControlledApplication application) => Result.Succeeded;

        private static void CreateRibbon(UIControlledApplication app, bool enabled)
        {
            RibbonPanel panel = StudioRibbon.Panel(app, PanelName);
            string asm = Assembly.GetExecutingAssembly().Location;

            PushButton snap = (PushButton)panel.AddItem(new PushButtonData("DanCI_CT_Snapshot", "Instantané", asm, typeof(SnapshotCommand).FullName)
            {
                ToolTip = "Enregistre l'état actuel de la maquette (éléments, paramètres, position et, au choix, métré du BOQ) pour le comparer plus tard.",
                LongDescription = "Lecture seule : la maquette n'est pas modifiée. Fichier « .dancisnap » enregistré à côté de la maquette, dans « <maquette>_DanCI_instantanes ».",
                AvailabilityClassName = typeof(ProjectAvailable).FullName,
                LargeImage = Icons.Snapshot(32), Image = Icons.Snapshot(16)
            });
            PushButton compare = (PushButton)panel.AddItem(new PushButtonData("DanCI_CT_Compare", "Comparer", asm, typeof(CompareCommand).FullName)
            {
                ToolTip = "Compare deux versions de la maquette : éléments ajoutés, supprimés, modifiés, et coût de l'écart avec les prix du BOQ.",
                LongDescription = "Version A : un instantané. Version B : la maquette ouverte ou un autre instantané. Sélection et couleurs dans Revit, export Excel et CSV.",
                AvailabilityClassName = typeof(ProjectAvailable).FullName,
                LargeImage = Icons.Compare(32), Image = Icons.Compare(16)
            });
            panel.AddSeparator();
            StudioRibbon.AddCommonButtons(panel, Host.Shared, "DanCI_CT", typeof(SettingsCommand), typeof(LicenseCommand), typeof(AboutCommand), typeof(AlwaysAvailable));
            snap.Enabled = enabled;
            compare.Enabled = enabled;
        }
    }

    /// <summary>Icones de Change Tracker, dessinees en code.</summary>
    internal static class Icons
    {
        public static BitmapSource Snapshot(int s) => StudioIcons.Draw(s, (dc, k) =>
        {
            dc.DrawRoundedRectangle(StudioIcons.Dark, null, StudioIcons.R(3, 9, 26, 19, k), 3 * k, 3 * k);
            dc.DrawRectangle(StudioIcons.Dark, null, StudioIcons.R(10, 5, 12, 6, k));
            dc.DrawEllipse(StudioIcons.Cyan, null, StudioIcons.P(16, 18.5, k), 6.5 * k, 6.5 * k);
            dc.DrawEllipse(Brushes.White, null, StudioIcons.P(16, 18.5, k), 3 * k, 3 * k);
        });

        public static BitmapSource Compare(int s) => StudioIcons.Draw(s, (dc, k) =>
        {
            dc.DrawRoundedRectangle(StudioIcons.Cyan, null, StudioIcons.R(2, 4, 13, 24, k), 2 * k, 2 * k);
            dc.DrawRoundedRectangle(StudioIcons.Orange, null, StudioIcons.R(17, 4, 13, 24, k), 2 * k, 2 * k);
            dc.DrawRectangle(Brushes.White, null, StudioIcons.R(5, 9, 7, 2, k));
            dc.DrawRectangle(Brushes.White, null, StudioIcons.R(5, 14, 7, 2, k));
            dc.DrawRectangle(Brushes.White, null, StudioIcons.R(20, 9, 7, 2, k));
            dc.DrawRectangle(StudioIcons.Green, null, StudioIcons.R(20, 14, 7, 2, k));
            dc.DrawRectangle(Brushes.White, null, StudioIcons.R(20, 19, 7, 2, k));
        });
    }
}

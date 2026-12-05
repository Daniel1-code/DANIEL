using System;
using System.Linq;
using System.Reflection;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Autodesk.Revit.UI;
using DanCI.ChangeTracker.Addin.Commands;

namespace DanCI.ChangeTracker.Addin
{
    /// <summary>
    /// Point d'entree : panneau « Change Tracker » dans l'onglet « DanCI » (partage avec DanCI BOQ et les autres
    /// extensions du Studio). Ne lit rien et n'ouvre aucune fenetre au demarrage de Revit.
    /// </summary>
    public sealed class ChangeTrackerApp : IExternalApplication
    {
        public const string TabName = "DanCI";
        public const string PanelName = "Change Tracker";

        /// <summary>Version minimale du coeur du BOQ partage (licences par produit) : 0.132.0.</summary>
        private static readonly Version MinimumBoqCore = new Version(0, 132, 0);

        public Result OnStartup(UIControlledApplication application)
        {
            Host.Log.Info("Démarrage DanCI Change Tracker " + Host.Version + " (Revit " + application.ControlledApplication.VersionNumber + ").");
            string baseProblem = CheckSharedBase();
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

        /// <summary>
        /// Le BOQ et le Studio partagent DanCI.BOQ.Core.dll ; Revit n'en charge qu'UNE copie (la premiere chargee).
        /// Si c'est celle d'un BOQ trop ancien, Change Tracker ne pourrait pas verifier ses licences : on le dit clairement.
        /// </summary>
        private static string CheckSharedBase()
        {
            try
            {
                Assembly core = typeof(DanCI.BOQ.Core.Licensing.LicenseManager).Assembly;
                Version v = core.GetName().Version;
                Host.Log.Info("Base commune DanCI.BOQ.Core " + v + " chargée depuis " + core.Location);
                if (v != null && v < MinimumBoqCore)
                    return "DanCI BOQ installé est trop ancien (" + v.ToString(3) + ") pour DanCI Studio. Installez DanCI BOQ " + MinimumBoqCore.ToString(3) +
                           " ou plus récent (livré avec le Studio), puis redémarrez Revit.";
                return null;
            }
            catch (Exception ex)
            {
                return "Base commune DanCI illisible : " + ex.Message;
            }
        }

        private static void CreateRibbon(UIControlledApplication app, bool enabled)
        {
            try { app.CreateRibbonTab(TabName); }
            catch (Autodesk.Revit.Exceptions.ArgumentException) { /* onglet deja cree par une autre extension DanCI */ }
            RibbonPanel panel = app.GetRibbonPanels(TabName).FirstOrDefault(p => p.Name == PanelName) ?? app.CreateRibbonPanel(TabName, PanelName);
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
            var settings = new PushButtonData("DanCI_CT_Settings", "Réglages", asm, typeof(SettingsCommand).FullName)
            {
                ToolTip = "Pays, langue, monnaie et référence normative du projet (communs à DanCI Studio). Rien n'est imposé.",
                AvailabilityClassName = typeof(AlwaysAvailable).FullName, Image = Icons.Gear(16), LargeImage = Icons.Gear(32)
            };
            var license = new PushButtonData("DanCI_CT_License", "Licence", asm, typeof(LicenseCommand).FullName)
            {
                ToolTip = "Licence de Change Tracker (ou du pack DanCI Studio) : état, demande d'activation, clé.",
                AvailabilityClassName = typeof(AlwaysAvailable).FullName, Image = Icons.Key(16), LargeImage = Icons.Key(32)
            };
            var about = new PushButtonData("DanCI_CT_About", "À propos", asm, typeof(AboutCommand).FullName)
            {
                ToolTip = "Version, licence, code du PC, journal.",
                AvailabilityClassName = typeof(AlwaysAvailable).FullName, Image = Icons.Info(16), LargeImage = Icons.Info(32)
            };
            panel.AddStackedItems(settings, license, about);
            snap.Enabled = enabled;
            compare.Enabled = enabled;
        }
    }

    /// <summary>Icones dessinees en code (aucun fichier image a livrer).</summary>
    internal static class Icons
    {
        private static readonly Brush Cyan = Frozen(Color.FromRgb(0, 150, 200));
        private static readonly Brush Orange = Frozen(Color.FromRgb(255, 152, 0));
        private static readonly Brush Green = Frozen(Color.FromRgb(46, 160, 90));
        private static readonly Brush Dark = Frozen(Color.FromRgb(40, 55, 80));

        private static Brush Frozen(Color c)
        {
            var b = new SolidColorBrush(c);
            b.Freeze();
            return b;
        }

        private static BitmapSource Draw(int size, Action<DrawingContext, double> paint)
        {
            var v = new DrawingVisual();
            using (DrawingContext dc = v.RenderOpen()) paint(dc, size / 32.0);
            var bmp = new RenderTargetBitmap(size, size, 96, 96, PixelFormats.Pbgra32);
            bmp.Render(v);
            bmp.Freeze();
            return bmp;
        }

        private static System.Windows.Rect R(double x, double y, double w, double h, double k) => new System.Windows.Rect(x * k, y * k, w * k, h * k);

        public static BitmapSource Snapshot(int s) => Draw(s, (dc, k) =>
        {
            dc.DrawRoundedRectangle(Dark, null, R(3, 9, 26, 19, k), 3 * k, 3 * k);
            dc.DrawRectangle(Dark, null, R(10, 5, 12, 6, k));
            dc.DrawEllipse(Cyan, null, new System.Windows.Point(16 * k, 18.5 * k), 6.5 * k, 6.5 * k);
            dc.DrawEllipse(Brushes.White, null, new System.Windows.Point(16 * k, 18.5 * k), 3 * k, 3 * k);
        });

        public static BitmapSource Compare(int s) => Draw(s, (dc, k) =>
        {
            dc.DrawRoundedRectangle(Cyan, null, R(2, 4, 13, 24, k), 2 * k, 2 * k);
            dc.DrawRoundedRectangle(Orange, null, R(17, 4, 13, 24, k), 2 * k, 2 * k);
            dc.DrawRectangle(Brushes.White, null, R(5, 9, 7, 2, k));
            dc.DrawRectangle(Brushes.White, null, R(5, 14, 7, 2, k));
            dc.DrawRectangle(Brushes.White, null, R(20, 9, 7, 2, k));
            dc.DrawRectangle(Green, null, R(20, 14, 7, 2, k));
            dc.DrawRectangle(Brushes.White, null, R(20, 19, 7, 2, k));
        });

        public static BitmapSource Gear(int s) => Draw(s, (dc, k) =>
        {
            for (int i = 0; i < 8; i++)
            {
                dc.PushTransform(new RotateTransform(i * 45, 16 * k, 16 * k));
                dc.DrawRectangle(Dark, null, R(13.5, 2, 5, 8, k));
                dc.Pop();
            }
            dc.DrawEllipse(Dark, null, new System.Windows.Point(16 * k, 16 * k), 10 * k, 10 * k);
            dc.DrawEllipse(Brushes.White, null, new System.Windows.Point(16 * k, 16 * k), 4 * k, 4 * k);
        });

        public static BitmapSource Key(int s) => Draw(s, (dc, k) =>
        {
            dc.DrawEllipse(Orange, null, new System.Windows.Point(10 * k, 16 * k), 7 * k, 7 * k);
            dc.DrawEllipse(Brushes.White, null, new System.Windows.Point(9 * k, 16 * k), 2.5 * k, 2.5 * k);
            dc.DrawRectangle(Orange, null, R(15, 14.5, 15, 3, k));
            dc.DrawRectangle(Orange, null, R(25, 17, 3, 5, k));
        });

        public static BitmapSource Info(int s) => Draw(s, (dc, k) =>
        {
            dc.DrawEllipse(Cyan, null, new System.Windows.Point(16 * k, 16 * k), 13 * k, 13 * k);
            dc.DrawRectangle(Brushes.White, null, R(14.5, 14, 3, 10, k));
            dc.DrawEllipse(Brushes.White, null, new System.Windows.Point(16 * k, 9.5 * k), 2 * k, 2 * k);
        });
    }
}

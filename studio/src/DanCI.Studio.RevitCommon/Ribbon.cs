using System;
using System.Linq;
using System.Reflection;
using System.Windows.Media;
using Color = System.Windows.Media.Color;
using System.Windows.Media.Imaging;
using Autodesk.Revit.DB;
using Autodesk.Revit.UI;
using DanCI.BOQ.Core.Licensing;
using DanCI.Studio.Common;

namespace DanCI.Studio.RevitCommon
{
    // IMPORTANT : Revit cherche la classe de disponibilite d'un bouton (AvailabilityClassName) DANS LA DLL DE LA
    // COMMANDE. Une classe placee ici (DanCI.Studio.RevitCommon.dll) n'est pas trouvee et le bouton reste grise
    // pour toujours. Chaque extension declare donc ses propres classes, derivees de celles-ci :
    //   public sealed class AlwaysAvailable : AlwaysAvailableBase { }
    //   public sealed class ProjectAvailable : ProjectAvailableBase { }

    /// <summary>Disponible meme sans projet ouvert (licence, reglages, a propos). A deriver dans chaque extension.</summary>
    public abstract class AlwaysAvailableBase : IExternalCommandAvailability
    {
        public bool IsCommandAvailable(UIApplication applicationData, CategorySet selectedCategories) => true;
    }

    /// <summary>Disponible avec un projet ouvert (pas une famille). A deriver dans chaque extension.</summary>
    public abstract class ProjectAvailableBase : IExternalCommandAvailability
    {
        public bool IsCommandAvailable(UIApplication app, CategorySet selectedCategories) =>
            app?.ActiveUIDocument?.Document != null && !app.ActiveUIDocument.Document.IsFamilyDocument;
    }

    /// <summary>Onglet « DanCI » partage (BOQ et Studio) et boutons communs a toutes les extensions.</summary>
    public static class StudioRibbon
    {
        public const string TabName = "DanCI";

        /// <summary>Version minimale du coeur du BOQ partage (licences par produit).</summary>
        public static readonly Version MinimumBoqCore = new Version(0, 132, 0);

        public static RibbonPanel Panel(UIControlledApplication app, string panelName)
        {
            try { app.CreateRibbonTab(TabName); }
            catch (Autodesk.Revit.Exceptions.ArgumentException) { /* onglet deja cree par une autre extension DanCI */ }
            return app.GetRibbonPanels(TabName).FirstOrDefault(p => p.Name == panelName) ?? app.CreateRibbonPanel(TabName, panelName);
        }

        /// <summary>Boutons empiles « Reglages / Licence / A propos » (classes de commande de l'extension).</summary>
        public static void AddCommonButtons(RibbonPanel panel, ModuleHost host, string idPrefix, Type settings, Type license, Type about, Type alwaysAvailable)
        {
            string asm = host.Assembly.Location;
            CheckAvailability(alwaysAvailable, settings);
            var s = new PushButtonData(idPrefix + "_Settings", "Réglages", asm, settings.FullName)
            {
                ToolTip = "Pays, langue, monnaie et référence normative du projet (communs à DanCI Studio). Rien n'est imposé.",
                AvailabilityClassName = alwaysAvailable.FullName, Image = StudioIcons.Gear(16), LargeImage = StudioIcons.Gear(32)
            };
            var l = new PushButtonData(idPrefix + "_License", "Licence", asm, license.FullName)
            {
                ToolTip = "Licence de " + host.Module.Name + " (ou du pack DanCI Studio) : état, demande d'activation, clé.",
                AvailabilityClassName = alwaysAvailable.FullName, Image = StudioIcons.Key(16), LargeImage = StudioIcons.Key(32)
            };
            var a = new PushButtonData(idPrefix + "_About", "À propos", asm, about.FullName)
            {
                ToolTip = "Version, licence, code du PC, journal.",
                AvailabilityClassName = alwaysAvailable.FullName, Image = StudioIcons.Info(16), LargeImage = StudioIcons.Info(32)
            };
            panel.AddStackedItems(s, l, a);
        }

        /// <summary>
        /// Verifie qu'une classe de disponibilite est utilisable par Revit pour une commande : meme DLL, classe concrete,
        /// constructeur sans parametre. Sinon Revit griserait le bouton sans rien dire : on prefere une erreur claire.
        /// </summary>
        public static void CheckAvailability(Type availability, Type command)
        {
            if (availability == null || command == null) throw new ArgumentNullException(availability == null ? nameof(availability) : nameof(command));
            if (availability.Assembly != command.Assembly)
                throw new InvalidOperationException("Classe de disponibilité " + availability.FullName + " hors de la DLL de la commande " + command.FullName + " : Revit griserait le bouton.");
            if (availability.IsAbstract || !typeof(IExternalCommandAvailability).IsAssignableFrom(availability) || availability.GetConstructor(Type.EmptyTypes) == null)
                throw new InvalidOperationException("Classe de disponibilité invalide : " + availability.FullName);
        }

        /// <summary>
        /// Le BOQ et le Studio partagent DanCI.BOQ.Core.dll ; Revit n'en charge qu'UNE copie (la premiere chargee).
        /// Si c'est celle d'un BOQ trop ancien, l'extension ne pourrait pas verifier ses licences : on le dit clairement.
        /// Renvoie null si tout va bien, sinon le message a afficher.
        /// </summary>
        public static string CheckSharedBase(ModuleHost host)
        {
            try
            {
                Assembly core = typeof(LicenseManager).Assembly;
                Version v = core.GetName().Version;
                host.Log.Info("Base commune DanCI.BOQ.Core " + v + " chargée depuis " + core.Location);
                Assembly common = typeof(ModuleHost).Assembly;
                host.Log.Info("Base Revit du Studio " + common.GetName().Version + " chargée depuis " + common.Location);
                if (v != null && v < MinimumBoqCore)
                    return "DanCI BOQ installé est trop ancien (" + v.ToString(3) + ") pour DanCI Studio. Installez DanCI BOQ " + MinimumBoqCore.ToString(3) +
                           " ou plus récent (livré avec le Studio), puis redémarrez Revit.";
                Version mine = host.Assembly.GetName().Version, loaded = common.GetName().Version;
                if (mine != null && loaded != null && loaded < new Version(mine.Major, mine.Minor, mine.Build))
                    return "Une autre extension DanCI Studio plus ancienne (" + loaded.ToString(3) + ") est installée. Installez toutes les extensions du Studio " +
                           "depuis la même livraison (" + mine.ToString(3) + "), puis redémarrez Revit.";
                return null;
            }
            catch (Exception ex)
            {
                return "Base commune DanCI illisible : " + ex.Message;
            }
        }

        /// <summary>Texte de « A propos » commun.</summary>
        public static void ShowAbout(ModuleHost host, Localizer tr)
        {
            LicenseStatus s = host.Gate.Refresh();
            var td = new TaskDialog(host.Caption)
            {
                MainInstruction = "DanCI Studio — " + host.Module.Number + " " + host.Module.Name + " " + host.Version,
                MainContent = tr.T("about.text", host.Module.SummaryFr) + Environment.NewLine + Environment.NewLine +
                              s.Title + Environment.NewLine + s.Detail + Environment.NewLine + Environment.NewLine +
                              tr.T("about.pc", host.MachineCode) + Environment.NewLine + tr.T("about.log", host.Log.CurrentFile) + Environment.NewLine +
                              tr.T("about.folder", host.AddinFolder) + Environment.NewLine + Environment.NewLine + tr.T("about.untested"),
                CommonButtons = TaskDialogCommonButtons.Close
            };
            td.Show();
        }
    }

    /// <summary>Icones dessinees en code (aucun fichier image a livrer).</summary>
    public static class StudioIcons
    {
        public static readonly Brush Cyan = Frozen(Color.FromRgb(0, 150, 200));
        public static readonly Brush Orange = Frozen(Color.FromRgb(255, 152, 0));
        public static readonly Brush Green = Frozen(Color.FromRgb(46, 160, 90));
        public static readonly Brush Red = Frozen(Color.FromRgb(220, 50, 90));
        public static readonly Brush Dark = Frozen(Color.FromRgb(40, 55, 80));

        private static Brush Frozen(Color c)
        {
            var b = new SolidColorBrush(c);
            b.Freeze();
            return b;
        }

        /// <summary>Dessine une icone carree ; paint recoit le facteur d'echelle (dessin prevu en 32 x 32).</summary>
        public static BitmapSource Draw(int size, Action<DrawingContext, double> paint)
        {
            var v = new DrawingVisual();
            using (DrawingContext dc = v.RenderOpen()) paint(dc, size / 32.0);
            var bmp = new RenderTargetBitmap(size, size, 96, 96, PixelFormats.Pbgra32);
            bmp.Render(v);
            bmp.Freeze();
            return bmp;
        }

        public static System.Windows.Rect R(double x, double y, double w, double h, double k) => new System.Windows.Rect(x * k, y * k, w * k, h * k);

        public static System.Windows.Point P(double x, double y, double k) => new System.Windows.Point(x * k, y * k);

        public static BitmapSource Gear(int s) => Draw(s, (dc, k) =>
        {
            for (int i = 0; i < 8; i++)
            {
                dc.PushTransform(new RotateTransform(i * 45, 16 * k, 16 * k));
                dc.DrawRectangle(Dark, null, R(13.5, 2, 5, 8, k));
                dc.Pop();
            }
            dc.DrawEllipse(Dark, null, P(16, 16, k), 10 * k, 10 * k);
            dc.DrawEllipse(Brushes.White, null, P(16, 16, k), 4 * k, 4 * k);
        });

        public static BitmapSource Key(int s) => Draw(s, (dc, k) =>
        {
            dc.DrawEllipse(Orange, null, P(10, 16, k), 7 * k, 7 * k);
            dc.DrawEllipse(Brushes.White, null, P(9, 16, k), 2.5 * k, 2.5 * k);
            dc.DrawRectangle(Orange, null, R(15, 14.5, 15, 3, k));
            dc.DrawRectangle(Orange, null, R(25, 17, 3, 5, k));
        });

        public static BitmapSource Info(int s) => Draw(s, (dc, k) =>
        {
            dc.DrawEllipse(Cyan, null, P(16, 16, k), 13 * k, 13 * k);
            dc.DrawRectangle(Brushes.White, null, R(14.5, 14, 3, 10, k));
            dc.DrawEllipse(Brushes.White, null, P(16, 9.5, k), 2 * k, 2 * k);
        });
    }
}

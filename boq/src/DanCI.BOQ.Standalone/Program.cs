using System;
using System.IO;
using System.Linq;
using System.Windows;
using DanCI.BOQ.Addin;
using DanCI.BOQ.Core.Diagnostics;

namespace DanCI.BOQ.Standalone
{
    /// <summary>
    /// Point d'entree de DanCI autonome (DanCI.exe). « DanCI.exe plan.ifc » ouvre directement le fichier
    /// (double-clic sur un .ifc associe a DanCI). Meme licence que l'extension Revit.
    /// </summary>
    public static class Program
    {
        [STAThread]
        public static int Main(string[] args)
        {
            var app = new Application { ShutdownMode = ShutdownMode.OnExplicitShutdown };
            app.DispatcherUnhandledException += (s, e) =>
            {
                BoqLog.Error("Erreur non prévue (DanCI autonome).", e.Exception);
                MessageBox.Show("DanCI a rencontré une erreur :\n\n" + e.Exception.Message + "\n\nLe détail est dans le journal :\n" + BoqLog.CurrentFile,
                    "DanCI", MessageBoxButton.OK, MessageBoxImage.Warning);
                e.Handled = true;   // la fenetre reste ouverte : le travail en cours n'est pas perdu
            };
            AppDomain.CurrentDomain.UnhandledException += (s, e) => BoqLog.Error("Erreur fatale (DanCI autonome).", e.ExceptionObject as Exception);

            BoqLog.Info("DanCI autonome " + typeof(Program).Assembly.GetName().Version + " — démarrage.");
            // 0.255.0 : boite noire a part. Avant, DanCI autonome ecrivait le meme fichier temoin que l'extension Revit :
            // ouvert en meme temps que Revit, il faisait croire a une fermeture brutale de Revit (mode sans echec a tort).
            CrashGuard.UseFolder(Path.Combine(Path.GetDirectoryName(BoqLog.DefaultDirectory) ?? BoqLog.DefaultDirectory, "autonome"));
            if (!Directory.Exists(StandaloneAnalysis.ConfigDirectory))
            {
                MessageBox.Show("Dossier « config » introuvable à côté de DanCI.exe :\n" + StandaloneAnalysis.ConfigDirectory +
                                "\n\nRéinstallez DanCI (le catalogue et les prix de l'installation y sont rangés).", "DanCI", MessageBoxButton.OK, MessageBoxImage.Error);
                return 2;
            }
            if (!AddinLicense.EnsureCanOpen())
            {
                BoqLog.Info("DanCI autonome : licence non valide, fermeture.");
                return 1;
            }
            string ifc = args?.FirstOrDefault(a => a.EndsWith(".ifc", StringComparison.OrdinalIgnoreCase));
            var host = new StandaloneHost();
            Window w = host.Open(ifc);
            app.ShutdownMode = ShutdownMode.OnMainWindowClose;
            app.MainWindow = w;
            w.Closed += (s, e) => BoqLog.Info("DanCI autonome : fermeture normale.");
            return app.Run(w);
        }
    }
}

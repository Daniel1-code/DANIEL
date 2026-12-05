using System;
using DanCI.BOQ.Core.Licensing;
using DanCI.Studio.Common;

namespace DanCI.ChangeTracker.Addin
{
    /// <summary>
    /// Avant d'ouvrir Change Tracker : licence valide (de l'extension ou du pack) = ouverture directe ; sinon la fenetre
    /// d'activation du BOQ s'affiche, au nom de l'extension (une fois par session pendant l'essai, a chaque fois si bloque).
    /// </summary>
    internal static class LicenseGate
    {
        private static bool askedThisSession;

        public static LicenseStatus Current { get; private set; }

        public static LicenseStatus Refresh()
        {
            try
            {
                Current = Host.License.Evaluate(DateTime.Today);
            }
            catch (Exception ex)
            {
                Host.Log.Warn("Licence : " + ex.Message);
                Current = LicenseManager.Evaluate(null, Host.MachineCode, DateTime.Today, DateTime.Today);
            }
            return Current;
        }

        public static bool EnsureCanOpen()
        {
            LicenseStatus s = Refresh();
            if (s.State == LicenseState.Licensed || s.State == LicenseState.Grace) return true;
            if (!s.IsBlocked && askedThisSession) return true;
            askedThisSession = true;
            return Show(s);
        }

        /// <summary>Fenetre d'activation ; vrai si l'extension peut s'ouvrir ensuite.</summary>
        public static bool Show(LicenseStatus s = null)
        {
            ModuleLicense lic = Host.License;
            var w = new DanCI.BOQ.UI.Views.ActivationWindow(s ?? Refresh(), Host.MachineCode, (key, name, email) =>
            {
                LicenseStatus r = lic.Activate(key, name, email, DateTime.Today);
                if (r.State == LicenseState.Licensed || r.State == LicenseState.Grace)
                    Host.Log.Info("Licence activée : " + r.License?.Id + " (" + r.License?.Product + ", " + r.License?.Licensee + ").");
                return r;
            }, Host.Module.Product, "STUDIO · " + Host.Module.Number + " " + Host.Module.Name.ToUpperInvariant(), Host.Version);
            try { new System.Windows.Interop.WindowInteropHelper(w).Owner = System.Diagnostics.Process.GetCurrentProcess().MainWindowHandle; } catch (Exception) { }
            w.ShowDialog();
            LicenseStatus now = Refresh();
            return w.CanOpen || now.State == LicenseState.Licensed || now.State == LicenseState.Grace;
        }

        public static string ExportNotice => ModuleLicense.ExportNotice(Current ?? Refresh(), Host.Module);

        public static string Licensee => (Current ?? Refresh()).ExportLicensee;
    }
}

using System;
using DanCI.BOQ.Core.Licensing;
using DanCI.Studio.Common;

namespace DanCI.Studio.RevitCommon
{
    /// <summary>
    /// Avant d'ouvrir une extension : licence valide (de l'extension ou du pack) = ouverture directe ; sinon la fenetre
    /// d'activation du BOQ s'affiche, au nom de l'extension (une fois par session pendant l'essai, a chaque fois si bloque).
    /// </summary>
    public sealed class LicenseGate
    {
        private readonly ModuleHost host;
        private bool askedThisSession;

        internal LicenseGate(ModuleHost host)
        {
            this.host = host;
        }

        public LicenseStatus Current { get; private set; }

        public LicenseStatus Refresh()
        {
            try
            {
                Current = host.License.Evaluate(DateTime.Today);
            }
            catch (Exception ex)
            {
                host.Log.Warn("Licence : " + ex.Message);
                Current = LicenseManager.Evaluate(null, host.MachineCode, DateTime.Today, DateTime.Today);
            }
            return Current;
        }

        public bool EnsureCanOpen()
        {
            LicenseStatus s = Refresh();
            if (s.State == LicenseState.Licensed || s.State == LicenseState.Grace) return true;
            if (!s.IsBlocked && askedThisSession) return true;
            askedThisSession = true;
            return Show(s);
        }

        /// <summary>Fenetre d'activation ; vrai si l'extension peut s'ouvrir ensuite.</summary>
        public bool Show(LicenseStatus s = null)
        {
            ModuleLicense lic = host.License;
            var w = new DanCI.BOQ.UI.Views.ActivationWindow(s ?? Refresh(), host.MachineCode, (key, name, email) =>
            {
                LicenseStatus r = lic.Activate(key, name, email, DateTime.Today);
                if (r.State == LicenseState.Licensed || r.State == LicenseState.Grace)
                    host.Log.Info("Licence activée : " + r.License?.Id + " (" + r.License?.Product + ", " + r.License?.Licensee + ").");
                return r;
            }, host.Module.Product, "STUDIO · " + host.Module.Number + " " + host.Module.Name.ToUpperInvariant(), host.Version);
            try { new System.Windows.Interop.WindowInteropHelper(w).Owner = System.Diagnostics.Process.GetCurrentProcess().MainWindowHandle; } catch (Exception) { }
            w.ShowDialog();
            LicenseStatus now = Refresh();
            return w.CanOpen || now.State == LicenseState.Licensed || now.State == LicenseState.Grace;
        }

        public string ExportNotice => ModuleLicense.ExportNotice(Current ?? Refresh(), host.Module);

        public string Licensee => (Current ?? Refresh()).ExportLicensee;
    }
}

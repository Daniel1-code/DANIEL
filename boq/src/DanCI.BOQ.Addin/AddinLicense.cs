using System;
using DanCI.BOQ.Core.Licensing;

namespace DanCI.BOQ.Addin
{
    /// <summary>
    /// Licence de ce poste : lue au premier besoin, relue apres activation. Essai de 15 jours ; ensuite DanCI ne
    /// s'ouvre qu'avec une licence valide (nom + e-mail + PC), voir <see cref="EnsureCanOpen"/>.
    /// </summary>
    internal static class AddinLicense
    {
        private static LicenseStatus current;
        private static string machineCode;

        /// <summary>Code du poste, a communiquer pour une licence « poste ».</summary>
        public static string MachineCode => machineCode ?? (machineCode = LicenseManager.MachineCode(MachineId()));

        public static LicenseStatus Current
        {
            get
            {
                if (current == null) Refresh();
                return current;
            }
        }

        public static void Refresh()
        {
            try
            {
                DateTime start = LicenseManager.TrialStart();
                current = LicenseManager.Evaluate(LicenseManager.ReadInstalled(), MachineCode, DateTime.Today, start, null,
                    LicenseManager.ReadIdentity(), LicenseManager.LastSeen());
                // La date du jour devient la derniere utilisation (jamais en arriere) : un recul d'horloge sera detecte.
                if (current.State != LicenseState.ClockBack) LicenseManager.TouchLastSeen(DateTime.Today);
            }
            catch (Exception ex)
            {
                DanCI.BOQ.Core.Diagnostics.BoqLog.Warn("Licence : " + ex.Message);
                current = LicenseManager.Evaluate(null, MachineCode, DateTime.Today, DateTime.Today);
            }
        }

        private static bool askedThisSession;

        /// <summary>
        /// Avant d'ouvrir DanCI : licence valide = ouverture directe ; sinon la fenetre « Activer DanCI » s'affiche
        /// (une fois par session pendant l'essai, a chaque fois quand DanCI est bloque). Vrai si DanCI peut s'ouvrir.
        /// </summary>
        public static bool EnsureCanOpen()
        {
            Refresh();
            LicenseStatus s = current;
            if (s.State == LicenseState.Licensed || s.State == LicenseState.Grace) return true;
            if (!s.IsBlocked && askedThisSession) return true;
            askedThisSession = true;
            return ShowActivation(s);
        }

        /// <summary>Fenetre d'activation (aussi depuis Parametres > Licence). Vrai si DanCI peut s'ouvrir ensuite.</summary>
        public static bool ShowActivation(LicenseStatus s = null)
        {
            var w = new DanCI.BOQ.UI.Views.ActivationWindow(s ?? Current, MachineCode, (key, name, email) =>
            {
                LicenseStatus r = LicenseManager.Activate(key, name, email, MachineCode, DateTime.Today);
                if (r.State == LicenseState.Licensed || r.State == LicenseState.Grace)
                    DanCI.BOQ.Core.Diagnostics.BoqLog.Info("Licence activée : " + r.License?.Id + " (" + r.License?.Licensee + ").");
                return r;
            });
            try { new System.Windows.Interop.WindowInteropHelper(w).Owner = System.Diagnostics.Process.GetCurrentProcess().MainWindowHandle; } catch (Exception) { }
            w.ShowDialog();
            Refresh();
            return w.CanOpen || current.State == LicenseState.Licensed || current.State == LicenseState.Grace;
        }

        /// <summary>Identifiant stable de la machine : MachineGuid de Windows (registre) et nom du poste.</summary>
        private static string MachineId()
        {
            string guid = null;
            try
            {
                using (var key = Microsoft.Win32.RegistryKey.OpenBaseKey(Microsoft.Win32.RegistryHive.LocalMachine, Microsoft.Win32.RegistryView.Registry64)
                                                           .OpenSubKey(@"SOFTWARE\Microsoft\Cryptography"))
                {
                    guid = key?.GetValue("MachineGuid") as string;
                }
            }
            catch (Exception) { }
            return (guid ?? "sans-guid") + "|" + Environment.MachineName;
        }
    }
}

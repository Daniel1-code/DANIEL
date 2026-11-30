using System;
using DanCI.BOQ.Core.Licensing;

namespace DanCI.BOQ.Addin
{
    /// <summary>
    /// Licence de ce poste : lue au premier besoin, relue apres l'installation d'une licence. Ne bloque
    /// jamais rien : sans licence valide, les exports portent seulement la mention « version d'evaluation ».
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
                current = LicenseManager.Evaluate(LicenseManager.ReadInstalled(), MachineCode, DateTime.Today, LicenseManager.TrialStart());
            }
            catch (Exception ex)
            {
                DanCI.BOQ.Core.Diagnostics.BoqLog.Warn("Licence : " + ex.Message);
                current = LicenseManager.Evaluate(null, MachineCode, DateTime.Today, DateTime.Today);
            }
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

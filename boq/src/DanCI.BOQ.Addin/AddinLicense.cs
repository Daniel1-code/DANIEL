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

        /// <summary>Licences acceptees par le BOQ (0.132.0) : celles du BOQ seulement (une cle d'une extension du Studio est refusee).</summary>
        private static readonly string[] Products = { LicenseProducts.Boq };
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
                (DateTime start, DateTime? seen) = TrialDates();
                current = LicenseManager.Evaluate(LicenseManager.ReadInstalled(), MachineCode, DateTime.Today, start, null,
                    LicenseManager.ReadIdentity(), seen, Products);
                // La date du jour devient la derniere utilisation (jamais en arriere) : un recul d'horloge sera detecte.
                if (current.State != LicenseState.ClockBack) WriteMarkers(start, seen.HasValue && seen.Value > DateTime.Today ? seen.Value : DateTime.Today);
            }
            catch (Exception ex)
            {
                DanCI.BOQ.Core.Diagnostics.BoqLog.Warn("Licence : " + ex.Message);
                current = LicenseManager.Evaluate(null, MachineCode, DateTime.Today, DateTime.Today);
            }
        }

        private static bool askedThisSession;

        // ---- Marques d'essai : plusieurs emplacements que la desinstallation ne touche pas (utilisateur, poste,
        // registre). La date de debut la plus ancienne l'emporte ; une marque supprimee est reecrite ; une marque
        // modifiee a la main termine l'essai. Ancien fichier essai.json (en clair) lu aussi.
        private const string MarkerName = ".danci-e";
        private const string RegistryPath = @"Software\DanCI\BOQ";

        private static string[] MarkerFiles => new[]
        {
            System.IO.Path.Combine(LicenseManager.UserFolder, MarkerName),
            System.IO.Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "DanCI", MarkerName),
            System.IO.Path.Combine(LicenseManager.MachineFolder, MarkerName)
        };

        private static (DateTime Start, DateTime? Seen) TrialDates()
        {
            var markers = new System.Collections.Generic.List<string>();
            foreach (string f in MarkerFiles)
            {
                try { if (System.IO.File.Exists(f)) markers.Add(System.IO.File.ReadAllText(f)); } catch (Exception) { }
            }
            try
            {
                using (var k = Microsoft.Win32.Registry.CurrentUser.OpenSubKey(RegistryPath))
                    markers.Add(k?.GetValue("e") as string);
            }
            catch (Exception) { }
            // Ancien fichier en clair (versions 0.104 a 0.112.0).
            var legacyStart = new System.Collections.Generic.List<DateTime>();
            var legacySeen = new System.Collections.Generic.List<DateTime>();
            if (System.IO.File.Exists(LicenseManager.TrialPath))
            {
                legacyStart.Add(LicenseManager.TrialStart());
                DateTime? ls = LicenseManager.LastSeen();
                if (ls.HasValue) legacySeen.Add(ls.Value);
            }
            TrialMarker.Merged m = TrialMarker.Merge(markers, MachineCode, legacyStart, legacySeen);
            DateTime start = m.Start ?? DateTime.Today;
            if (m.Tampered)
            {
                // Marque modifiee a la main : l'essai est considere comme termine.
                DanCI.BOQ.Core.Diagnostics.BoqLog.Warn("Licence : marque d'essai modifiée ; essai considéré comme terminé.");
                start = DateTime.Today.AddDays(-LicenseManager.TrialDays - 1);
            }
            return (start, m.LastSeen);
        }

        private static void WriteMarkers(DateTime start, DateTime seen)
        {
            string marker = TrialMarker.Encode(start, seen, MachineCode);
            foreach (string f in MarkerFiles)
            {
                try
                {
                    System.IO.Directory.CreateDirectory(System.IO.Path.GetDirectoryName(f));
                    var fi = new System.IO.FileInfo(f);
                    if (fi.Exists && (fi.Attributes & System.IO.FileAttributes.Hidden) != 0) fi.Attributes &= ~System.IO.FileAttributes.Hidden;
                    System.IO.File.WriteAllText(f, marker);
                    System.IO.File.SetAttributes(f, System.IO.FileAttributes.Hidden);
                }
                catch (Exception) { }
            }
            try
            {
                using (var k = Microsoft.Win32.Registry.CurrentUser.CreateSubKey(RegistryPath))
                    k?.SetValue("e", marker);
            }
            catch (Exception) { }
            // L'ancien fichier en clair reste a jour (compatibilite), sans jamais reculer.
            LicenseManager.TouchLastSeen(seen);
        }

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
                LicenseStatus r = LicenseManager.Activate(key, name, email, MachineCode, DateTime.Today, null, null, Products);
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

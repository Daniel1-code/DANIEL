using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using Autodesk.Revit.DB;
using DanCI.BOQ.Core.Licensing;
using DanCI.ChangeTracker.Core;
using DanCI.Studio.Common;

namespace DanCI.ChangeTracker.Addin
{
    /// <summary>
    /// Contexte de l'extension : dossiers, configuration, langue, journal, licence. Tout est lu sur le poste
    /// (aucun acces Internet).
    /// </summary>
    internal static class Host
    {
        public static readonly StudioModule Module = StudioCatalog.ChangeTracker;
        public static readonly StudioLog Log = new StudioLog(Module.Folder);

        public static string AddinFolder => Path.GetDirectoryName(Assembly.GetExecutingAssembly().Location);
        public static string ConfigFolder => Path.Combine(AddinFolder, "config");
        public static string LanguagesFolder => Path.Combine(ConfigFolder, "langues");
        public static string BoqConfigFolder => Path.Combine(ConfigFolder, "boq");
        public static string RuleTemplatesFolder => Path.Combine(ConfigFolder, "regles", "modele");

        public static string Version
        {
            get
            {
                Version v = Assembly.GetExecutingAssembly().GetName().Version;
                return v == null ? "?" : v.Major + "." + v.Minor + "." + v.Build;
            }
        }

        private static MarketCatalog market;
        public static MarketCatalog Market => market ?? (market = MarketCatalog.Load(ConfigFolder));

        // ------------------------------------------------------------------ reglages du projet et langue

        /// <summary>Chemin du fichier de reglages du projet (null pour une maquette non enregistree ou dans le cloud).</summary>
        public static string SettingsPath(Document doc) => StudioProjectSettings.PathFor(doc?.PathName);

        public static StudioProjectSettings Settings(Document doc)
        {
            var problems = new List<string>();
            StudioProjectSettings s = StudioProjectSettings.Load(SettingsPath(doc), StudioProjectSettings.UserDefaultPath, problems);
            foreach (string p in problems) Log.Warn("Réglages : " + p);
            return s;
        }

        /// <summary>Textes dans la langue du projet ouvert (ou celle par defaut de l'utilisateur).</summary>
        public static Localizer Tr(Document doc = null)
        {
            StudioProjectSettings s = Settings(doc);
            return Localizer.Load(LanguagesFolder, s.Language);
        }

        public static CompareOptions CompareOptions()
        {
            var problems = new List<string>();
            CompareOptions o = StudioJson.Read<CompareOptions>(Path.Combine(ConfigFolder, "change_tracker.json"), problems);
            foreach (string p in problems) Log.Warn("Réglages de comparaison : " + p + " (valeurs par défaut utilisées).");
            return o ?? Core.CompareOptions.Default();
        }

        // ------------------------------------------------------------------ preferences de l'extension

        public sealed class Preferences
        {
            /// <summary>Bibliotheque de prix choisie pour chiffrer l'ecart (null : celle de l'entreprise ou de l'installation).</summary>
            public string PriceLibrary { get; set; }
            public bool WithQuantities { get; set; } = true;
        }

        public static string PreferencesPath =>
            Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "DanCI", "Studio", Module.Folder, "preferences.json");

        public static Preferences LoadPreferences() => StudioJson.Read<Preferences>(PreferencesPath, null) ?? new Preferences();

        public static void SavePreferences(Preferences p)
        {
            try { StudioJson.Write(PreferencesPath, p); }
            catch (Exception ex) { Log.Warn("Préférences non enregistrées : " + ex.Message); }
        }

        // ------------------------------------------------------------------ licence

        private static string machineCode;

        /// <summary>Code du PC : meme calcul que DanCI BOQ (un client a le meme code pour toutes les extensions DanCI).</summary>
        public static string MachineCode => machineCode ?? (machineCode = LicenseManager.MachineCode(MachineId()));

        public static ModuleLicense License => new ModuleLicense(Module, MachineCode, null, new RegistryMarker(Module.Folder));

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

        /// <summary>Marque d'essai dans le registre de l'utilisateur (HKCU\Software\DanCI\Studio\&lt;extension&gt;).</summary>
        private sealed class RegistryMarker : IMarkerStore
        {
            private readonly string path;

            public RegistryMarker(string folder)
            {
                path = @"Software\DanCI\Studio\" + folder;
            }

            public string Read()
            {
                using (var k = Microsoft.Win32.Registry.CurrentUser.OpenSubKey(path))
                    return k?.GetValue("e") as string;
            }

            public void Write(string marker)
            {
                using (var k = Microsoft.Win32.Registry.CurrentUser.CreateSubKey(path))
                    k?.SetValue("e", marker);
            }
        }
    }
}

using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using Autodesk.Revit.DB;
using DanCI.BOQ.Core.Licensing;
using DanCI.Studio.Common;

namespace DanCI.Studio.RevitCommon
{
    /// <summary>
    /// Contexte d'une extension du Studio dans Revit : dossiers, configuration, langue, journal, licence.
    /// Tout est lu sur le poste (aucun acces Internet). Une instance par extension.
    /// </summary>
    public sealed class ModuleHost
    {
        private MarketCatalog market;
        private string machineCode;

        public ModuleHost(StudioModule module, Assembly addinAssembly)
        {
            Module = module ?? throw new ArgumentNullException(nameof(module));
            Assembly = addinAssembly ?? throw new ArgumentNullException(nameof(addinAssembly));
            Log = new StudioLog(module.Folder);
            Gate = new LicenseGate(this);
        }

        public StudioModule Module { get; }
        public Assembly Assembly { get; }
        public StudioLog Log { get; }
        public LicenseGate Gate { get; }

        /// <summary>Titre des fenetres et messages : « DanCI Change Tracker ».</summary>
        public string Caption => "DanCI " + Module.Name;

        public string AddinFolder => Path.GetDirectoryName(Assembly.Location);
        public string ConfigFolder => Path.Combine(AddinFolder, "config");
        public string LanguagesFolder => Path.Combine(ConfigFolder, "langues");
        public string BoqConfigFolder => Path.Combine(ConfigFolder, "boq");
        public string RuleTemplatesFolder => Path.Combine(ConfigFolder, "regles", "modele");

        public string Version
        {
            get
            {
                Version v = Assembly.GetName().Version;
                return v == null ? "?" : v.Major + "." + v.Minor + "." + v.Build;
            }
        }

        public MarketCatalog Market => market ?? (market = MarketCatalog.Load(ConfigFolder));

        // ------------------------------------------------------------------ reglages du projet et langue

        /// <summary>Chemin du fichier de reglages du projet (null pour une maquette non enregistree ou dans le cloud).</summary>
        public string SettingsPath(Document doc) => StudioProjectSettings.PathFor(doc?.PathName);

        public StudioProjectSettings Settings(Document doc)
        {
            var problems = new List<string>();
            StudioProjectSettings s = StudioProjectSettings.Load(SettingsPath(doc), StudioProjectSettings.UserDefaultPath, problems);
            foreach (string p in problems) Log.Warn("Réglages : " + p);
            return s;
        }

        /// <summary>Textes dans la langue du projet ouvert (ou celle par defaut de l'utilisateur).</summary>
        public Localizer Tr(Document doc = null) => Localizer.Load(LanguagesFolder, Settings(doc).Language);

        /// <summary>Fichier de configuration de l'extension (config/&lt;nom&gt;) ; valeurs par defaut si absent ou illisible.</summary>
        public T ReadConfig<T>(string fileName, Func<T> fallback) where T : class
        {
            var problems = new List<string>();
            T value = StudioJson.Read<T>(Path.Combine(ConfigFolder, fileName), problems);
            foreach (string p in problems) Log.Warn(fileName + " : " + p + " (valeurs par défaut utilisées).");
            return value ?? fallback();
        }

        // ------------------------------------------------------------------ preferences de l'utilisateur

        public string PreferencesPath =>
            Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "DanCI", "Studio", Module.Folder, "preferences.json");

        public T LoadPreferences<T>() where T : class, new() => StudioJson.Read<T>(PreferencesPath, null) ?? new T();

        public void SavePreferences<T>(T value) where T : class
        {
            try { StudioJson.Write(PreferencesPath, value); }
            catch (Exception ex) { Log.Warn("Préférences non enregistrées : " + ex.Message); }
        }

        // ------------------------------------------------------------------ licence

        /// <summary>Code du PC : meme calcul que DanCI BOQ (un client a le meme code pour toutes les extensions DanCI).</summary>
        public string MachineCode => machineCode ?? (machineCode = LicenseManager.MachineCode(MachineId()));

        public ModuleLicense License => new ModuleLicense(Module, MachineCode, null, new RegistryMarker(Module.Folder));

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

using System.Collections.Generic;
using System.Reflection;
using Autodesk.Revit.DB;
using DanCI.BOQ.Core.Licensing;
using DanCI.ChangeTracker.Core;
using DanCI.Studio.Common;
using DanCI.Studio.RevitCommon;

namespace DanCI.ChangeTracker.Addin
{
    /// <summary>
    /// Contexte de Change Tracker : la base commune du Studio (<see cref="ModuleHost"/>) plus ce qui est propre
    /// a l'extension (reglages de comparaison, preferences).
    /// </summary>
    internal static class Host
    {
        public static readonly ModuleHost Shared = new ModuleHost(StudioCatalog.ChangeTracker, Assembly.GetExecutingAssembly());

        public static StudioModule Module => Shared.Module;
        public static StudioLog Log => Shared.Log;
        public static string AddinFolder => Shared.AddinFolder;
        public static string ConfigFolder => Shared.ConfigFolder;
        public static string BoqConfigFolder => Shared.BoqConfigFolder;
        public static string Version => Shared.Version;
        public static string MachineCode => Shared.MachineCode;
        public static MarketCatalog Market => Shared.Market;

        public static string SettingsPath(Document doc) => Shared.SettingsPath(doc);
        public static StudioProjectSettings Settings(Document doc) => Shared.Settings(doc);
        public static Localizer Tr(Document doc = null) => Shared.Tr(doc);

        public static CompareOptions CompareOptions() => Shared.ReadConfig("change_tracker.json", Core.CompareOptions.Default);

        public sealed class Preferences
        {
            /// <summary>Bibliotheque de prix choisie pour chiffrer l'ecart (null : celle de l'entreprise ou de l'installation).</summary>
            public string PriceLibrary { get; set; }
            public bool WithQuantities { get; set; } = true;
        }

        public static Preferences LoadPreferences() => Shared.LoadPreferences<Preferences>();

        public static void SavePreferences(Preferences p) => Shared.SavePreferences(p);
    }

    /// <summary>Porte de licence de Change Tracker (base commune).</summary>
    internal static class LicenseGate
    {
        public static LicenseStatus Refresh() => Host.Shared.Gate.Refresh();
        public static bool EnsureCanOpen() => Host.Shared.Gate.EnsureCanOpen();
        public static bool Show() => Host.Shared.Gate.Show();
        public static string ExportNotice => Host.Shared.Gate.ExportNotice;
        public static string Licensee => Host.Shared.Gate.Licensee;
    }
}

using System;
using System.IO;

namespace DanCI.Studio.Tests
{
    internal static class Paths
    {
        /// <summary>Dossier studio/ du depot (remonte depuis bin/...).</summary>
        public static string StudioRoot
        {
            get
            {
                string dir = AppContext.BaseDirectory;
                while (dir != null && !(File.Exists(Path.Combine(dir, "Directory.Build.props")) && Directory.Exists(Path.Combine(dir, "config", "langues"))))
                    dir = Path.GetDirectoryName(dir);
                return dir ?? throw new DirectoryNotFoundException("studio/ introuvable depuis " + AppContext.BaseDirectory);
            }
        }

        public static string Config => Path.Combine(StudioRoot, "config");
        public static string Languages => Path.Combine(Config, "langues");
        public static string RuleTemplates => Path.Combine(Config, "regles", "modele");
        public static string BoqConfig => Path.Combine(StudioRoot, "..", "boq", "config");

        public static string Temp()
        {
            string d = Path.Combine(Path.GetTempPath(), "danci-studio-tests", Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(d);
            return d;
        }
    }
}

using System.Reflection;

namespace DanCI.Structural.Core
{
    /// <summary>
    /// Versions du produit, en un seul endroit, lisibles par toutes les couches (moteur,
    /// documentation, interface, application). Une note de calcul doit dire avec quelle
    /// version elle a ete produite : la valeur ne peut donc pas etre recopiee a la main.
    /// </summary>
    public static class ProductVersions
    {
        public const string ProductName = "DanCI Structural Studio";

        /// <summary>Version de l'application, lue dans l'assembly (Directory.Build.props).</summary>
        public static string Application { get; } = ReadAssemblyVersion();

        /// <summary>Version du moteur de calcul : change des qu'un resultat peut changer.</summary>
        public const string CalculationEngine = "1.17.0";

        /// <summary>Version de la bibliotheque de clauses Eurocode.</summary>
        public const string EurocodeLibrary = "1.17.0";

        /// <summary>Version du schema des donnees stockees dans le modele Revit.</summary>
        public const string DesignDataSchema = "1";

        private static string ReadAssemblyVersion()
        {
            Assembly assembly = typeof(ProductVersions).Assembly;
            var informational = assembly.GetCustomAttribute<AssemblyInformationalVersionAttribute>();
            if (informational != null && !string.IsNullOrEmpty(informational.InformationalVersion))
            {
                // Le SDK ajoute « +<hash de commit> » : la note n'en a pas besoin.
                string value = informational.InformationalVersion;
                int plus = value.IndexOf('+');
                return plus > 0 ? value.Substring(0, plus) : value;
            }
            System.Version version = assembly.GetName().Version;
            return version == null ? "0.0.0" : version.ToString(3);
        }
    }
}

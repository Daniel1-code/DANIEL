using DanCI.Structural.Core;

namespace DanCI.Structural.App
{
    /// <summary>
    /// Identite et versions du produit. Quatre numeros independants sont suivis : savoir avec
    /// quelle version du moteur un calcul a ete produit fait partie de la tracabilite.
    /// Les valeurs viennent de <see cref="ProductVersions"/>, partage avec l'interface et la
    /// documentation, pour qu'aucune note ne puisse porter une version perimee.
    /// </summary>
    public static class ProductInfo
    {
        public const string Name = ProductVersions.ProductName;
        public const string Tagline = "Structural Design & Reinforcement Automation for Autodesk Revit";

        public static string ApplicationVersion => ProductVersions.Application;
        public const string CalculationEngineVersion = ProductVersions.CalculationEngine;
        public const string EurocodeLibraryVersion = ProductVersions.EurocodeLibrary;
        public const string DesignDataSchemaVersion = ProductVersions.DesignDataSchema;

        /// <summary>Version de Revit pour laquelle cette assembly a ete compilee.</summary>
#if REVIT2027
        public const string RevitVersion = "2027";
#else
        public const string RevitVersion = "2026";
#endif
    }
}

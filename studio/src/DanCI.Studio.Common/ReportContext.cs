using System;

namespace DanCI.Studio.Common
{
    /// <summary>Contexte d'un rapport (toutes les extensions) : langue, licence, projet.</summary>
    public sealed class ReportContext
    {
        public Localizer Tr { get; set; } = Localizer.Empty;
        /// <summary>Mention « version d'evaluation » (null avec une licence valide).</summary>
        public string LicenseNotice { get; set; }
        /// <summary>Titulaire de la licence imprime en pied (null pendant l'essai).</summary>
        public string Licensee { get; set; }
        public string ToolVersion { get; set; }
        public string CountryName { get; set; }
        public string ProjectCurrency { get; set; }
        public DateTime GeneratedAt { get; set; } = DateTime.Now;
    }
}

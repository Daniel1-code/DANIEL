using System.Text.RegularExpressions;
using DanCI.Structural.Core;
using DanCI.Structural.Documentation.Reports;
using Xunit;

namespace DanCI.Structural.Tests.Product
{
    /// <summary>
    /// La note de calcul doit porter la version qui l'a produite. Avant la 3.17.0, l'entete
    /// des notes exportees depuis les fenetres affichait « 3.0.0 / 1.0.0 » quelle que soit la
    /// version installee : ces tests empechent le retour d'une valeur recopiee a la main.
    /// </summary>
    public class ProductVersionsTests
    {
        [Fact]
        public void Application_version_is_read_from_the_assembly()
        {
            Assert.Matches(new Regex(@"^\d+\.\d+\.\d+"), ProductVersions.Application);
            Assert.DoesNotContain("+", ProductVersions.Application);
            Assert.Equal(typeof(ProductVersions).Assembly.GetName().Version.ToString(3),
                         ProductVersions.Application);
        }

        [Fact]
        public void Report_header_defaults_to_the_running_versions()
        {
            var header = new ReportHeader();
            Assert.Equal(ProductVersions.Application, header.ApplicationVersion);
            Assert.Equal(ProductVersions.CalculationEngine, header.EngineVersion);
        }

        [Fact]
        public void Exported_note_prints_the_running_versions()
        {
            string note = CalculationReport.Build(new ReportHeader(),
                new System.Collections.Generic.List<ColumnReportItem>());
            Assert.Contains("Version logiciel   : " + ProductVersions.Application, note);
            Assert.Contains("Version moteur     : " + ProductVersions.CalculationEngine, note);
        }
    }
}

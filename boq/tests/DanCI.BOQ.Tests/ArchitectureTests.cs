using System;
using System.IO;
using System.Linq;
using System.Reflection;
using DanCI.BOQ.Core;
using Xunit;

namespace DanCI.BOQ.Tests
{
    /// <summary>
    /// Regle d'architecture : le Core et l'Export ne connaissent pas Revit. Si cette regle
    /// tombe, les tests du metre ne peuvent plus tourner sans Revit.
    /// </summary>
    public class ArchitectureTests
    {
        [Theory]
        [InlineData("DanCI.BOQ.Core")]
        [InlineData("DanCI.BOQ.Export")]
        public void Assembly_ne_reference_pas_l_API_Revit(string assemblyName)
        {
            Assembly assembly = Assembly.Load(assemblyName);
            string[] revit = assembly.GetReferencedAssemblies()
                .Select(a => a.Name)
                .Where(n => n.StartsWith("RevitAPI", StringComparison.OrdinalIgnoreCase)
                         || n.StartsWith("Autodesk", StringComparison.OrdinalIgnoreCase))
                .ToArray();
            Assert.Empty(revit);
        }

        [Fact]
        public void Sources_du_Core_sans_using_Autodesk()
        {
            string coreDir = FindRepoDirectory(Path.Combine("src", "DanCI.BOQ.Core"));
            var offenders = Directory.GetFiles(coreDir, "*.cs", SearchOption.AllDirectories)
                .Where(f => !f.Contains(Path.DirectorySeparatorChar + "obj" + Path.DirectorySeparatorChar))
                .Where(f => File.ReadAllLines(f).Any(l => l.TrimStart().StartsWith("using Autodesk")))
                .ToArray();
            Assert.Empty(offenders);
        }

        /// <summary>
        /// DanCI autonome (DanCI.exe) doit s'installer sur un poste SANS Revit : aucune source « using Autodesk »,
        /// aucun paquet Revit, aucune reference aux projets qui lisent Revit.
        /// </summary>
        [Fact]
        public void DanCI_autonome_ne_depend_pas_de_Revit()
        {
            string dir = FindRepoDirectory(Path.Combine("src", "DanCI.BOQ.Standalone"));
            var offenders = Directory.GetFiles(dir, "*.cs", SearchOption.AllDirectories)
                .Where(f => !f.Contains(Path.DirectorySeparatorChar + "obj" + Path.DirectorySeparatorChar))
                .Where(f => File.ReadAllLines(f).Any(l => l.TrimStart().StartsWith("using Autodesk")))
                .ToArray();
            Assert.Empty(offenders);
            string csproj = File.ReadAllText(Path.Combine(dir, "DanCI.BOQ.Standalone.csproj"));
            Assert.DoesNotContain("Revit.Api", csproj);
            Assert.DoesNotContain("DanCI.BOQ.Addin.csproj", csproj);
            Assert.DoesNotContain("DanCI.BOQ.RevitAdapter", csproj);
            // Le seul fichier partage avec l'extension (la licence) ne doit pas non plus dependre de Revit.
            string license = File.ReadAllText(Path.Combine(FindRepoDirectory(Path.Combine("src", "DanCI.BOQ.Addin")), "AddinLicense.cs"));
            Assert.DoesNotContain("using Autodesk", license);
        }

        /// <summary>
        /// Setup.exe (NSIS) : installation SANS droit administrateur, dans un dossier fixe (pas de page de choix
        /// du dossier), et suppression recursive seulement du dossier du programme, quand il contient bien DanCI.
        /// </summary>
        [Fact]
        public void Setup_installe_sans_administrateur_et_ne_supprime_que_le_dossier_DanCI()
        {
            string nsi = File.ReadAllText(Path.Combine(FindRepoDirectory(Path.Combine("install", "autonome")), "DanCI-Setup.nsi"));
            var lines = nsi.Split('\n').Select(l => l.Trim()).Where(l => l.Length > 0 && !l.StartsWith(";")).ToArray();
            Assert.Contains("RequestExecutionLevel user", lines);
            Assert.Contains("InstallDir \"$LOCALAPPDATA\\Programs\\DanCI\"", lines);
            Assert.DoesNotContain(lines, l => l.Contains("MUI_PAGE_DIRECTORY") || l.Contains("InstallDirRegKey"));
            Assert.DoesNotContain(lines, l => l.StartsWith("WriteReg", StringComparison.Ordinal) && l.Contains("HKLM"));
            var rmdir = lines.Where(l => l.StartsWith("RMDir /r", StringComparison.OrdinalIgnoreCase)).ToArray();
            Assert.NotEmpty(rmdir);
            Assert.All(rmdir, l => Assert.Equal("RMDir /r \"$INSTDIR\"", l));
            // Chaque RMDir /r est precede (dans les 8 lignes) du controle DanCI.exe + DanCI.dll.
            for (int i = 0; i < lines.Length; i++)
                if (lines[i].StartsWith("RMDir /r", StringComparison.Ordinal))
                    Assert.Contains("DanCI.dll", string.Join(" ", lines.Skip(Math.Max(0, i - 8)).Take(8)));
        }

        [Fact]
        public void La_version_de_Revit_ciblee_est_inscrite_dans_l_assembly()
        {
            Assert.Contains(ProductInfo.TargetRevitVersion, new[] { "2025", "2026", "2027" });
            Assert.Equal("R" + ProductInfo.TargetRevitVersion, ProductInfo.BuildConfiguration);
        }

        [Fact]
        public void Le_framework_suit_la_configuration()
        {
            int expectedMajor = ProductInfo.TargetRevitVersion == "2027" ? 10 : 8;
            Assert.Equal(expectedMajor, Environment.Version.Major);
        }

        private static string FindRepoDirectory(string relative)
        {
            var dir = new DirectoryInfo(AppContext.BaseDirectory);
            while (dir != null)
            {
                string candidate = Path.Combine(dir.FullName, relative);
                if (Directory.Exists(candidate))
                {
                    return candidate;
                }
                dir = dir.Parent;
            }
            throw new DirectoryNotFoundException(relative);
        }
    }
}

namespace DanCI.BOQ.Tests
{
    public class VersionTests
    {
        [Fact]
        public void Le_schema_annonce_est_celui_que_lit_le_chargeur()
        {
            string announced = DanCI.BOQ.Core.ProductInfo.ConfigurationSchemaVersion;
            Assert.Equal(DanCI.BOQ.Core.Configuration.BoqConfiguration.SupportedSchemaVersion.ToString(), announced);
        }
    }
}

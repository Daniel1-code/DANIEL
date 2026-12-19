using System;
using System.IO;
using DanCI.BOQ.Core.Diagnostics;
using Xunit;

namespace DanCI.BOQ.Tests
{
    /// <summary>0.250.5 : boite noire des fermetures brutales de Revit et mode sans echec.</summary>
    [Collection("CrashGuard")]
    public class CrashGuardTests
    {
        [Fact]
        public void Fermeture_brutale_detectee_avec_son_etape_puis_mode_sans_echec()
        {
            string dir = Path.Combine(Path.GetTempPath(), "danci-crash-" + Guid.NewGuid().ToString("N"));
            try
            {
                CrashGuard.UseFolder(dir);
                CrashGuard.Step("Fenêtre DanCI : page « Tableau de bord »");
                // Revit se ferme ici sans rien appeler d'autre ; au demarrage suivant :
                CrashGuard.UseFolder(dir);
                CrashGuard.CheckPrevious();
                Assert.Contains("Tableau de bord", CrashGuard.PreviousCrash);
                Assert.True(CrashGuard.CrashNotShown);
                Assert.True(CrashGuard.SafeMode);
                CrashGuard.SetSafeMode(false);
                Assert.False(CrashGuard.SafeMode);
            }
            finally
            {
                CrashGuard.UseFolder(Path.Combine(Path.GetTempPath(), "danci-crash-none"));
                try { Directory.Delete(dir, true); } catch (IOException) { }
            }
        }

        [Fact]
        public void Fermeture_normale_rien_a_signaler()
        {
            string dir = Path.Combine(Path.GetTempPath(), "danci-crash-" + Guid.NewGuid().ToString("N"));
            try
            {
                CrashGuard.UseFolder(dir);
                CrashGuard.Step("Ouverture de la fenêtre DanCI");
                CrashGuard.Clear();
                CrashGuard.UseFolder(dir);
                CrashGuard.CheckPrevious();
                Assert.Null(CrashGuard.PreviousCrash);
                Assert.False(CrashGuard.SafeMode);
            }
            finally
            {
                CrashGuard.UseFolder(Path.Combine(Path.GetTempPath(), "danci-crash-none"));
                try { Directory.Delete(dir, true); } catch (IOException) { }
            }
        }
    }
}

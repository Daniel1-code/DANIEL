using System;
using System.IO;
using System.Text;

namespace DanCI.Structural.App.Diagnostics
{
    /// <summary>
    /// Journal d'erreurs sur disque : un fichier par jour dans
    /// %LOCALAPPDATA%\DanCI\Structural Studio\Logs. Un incident en production doit pouvoir
    /// etre transmis tel quel, avec la pile d'appel, la version du produit et celle de Revit.
    /// Le journal ne doit jamais faire tomber la commande qu'il documente.
    /// </summary>
    public static class ErrorLog
    {
        public static string Folder
        {
            get
            {
                return Path.Combine(
                    Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                    "DanCI", "Structural Studio", "Logs");
            }
        }

        /// <summary>Ecrit l'exception et rend le chemin du fichier, ou null si l'ecriture a echoue.</summary>
        public static string Write(string context, Exception exception)
        {
            try
            {
                Directory.CreateDirectory(Folder);
                string path = Path.Combine(Folder, DateTime.Now.ToString("yyyy-MM-dd") + ".log");
                var sb = new StringBuilder();
                sb.AppendLine(new string('=', 78));
                sb.AppendLine(DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss") + "  " + context);
                sb.AppendLine(ProductInfo.Name + " " + ProductInfo.ApplicationVersion +
                              " / moteur " + ProductInfo.CalculationEngineVersion +
                              " / Revit " + ProductInfo.RevitVersion +
                              " / " + Environment.Version);
                sb.AppendLine(exception == null ? "(aucune exception)" : exception.ToString());
                File.AppendAllText(path, sb.ToString(), Encoding.UTF8);
                return path;
            }
            catch (Exception)
            {
                return null;
            }
        }
    }
}

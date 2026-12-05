using System;
using System.Globalization;
using System.IO;
using System.Text;

namespace DanCI.Studio.Common
{
    /// <summary>
    /// Journal d'une extension du Studio : %AppData%\DanCI\Studio\logs\&lt;extension&gt;-AAAA-MM-JJ.log.
    /// Meme regle que le journal du BOQ (BoqLog) : le journal ne fait JAMAIS echouer une commande.
    /// Un journal par extension (et non BoqLog) : le BOQ et le Studio tournent dans le meme Revit,
    /// changer le dossier de BoqLog deplacerait aussi le journal du BOQ.
    /// </summary>
    public sealed class StudioLog
    {
        private readonly object gate = new object();

        public StudioLog(string moduleFolder, string directory = null)
        {
            Name = string.IsNullOrWhiteSpace(moduleFolder) ? "studio" : moduleFolder.ToLowerInvariant();
            Directory = directory ?? DefaultDirectory;
        }

        public static string DefaultDirectory =>
            Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "DanCI", "Studio", "logs");

        public string Name { get; }
        public string Directory { get; }

        public string CurrentFile => Path.Combine(Directory, Name + "-" + DateTime.Now.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture) + ".log");

        public void Info(string message) => Write("INFO ", message, null);
        public void Warn(string message) => Write("WARN ", message, null);
        public void Error(string message, Exception exception = null) => Write("ERROR", message, exception);

        private void Write(string level, string message, Exception exception)
        {
            try
            {
                var text = new StringBuilder();
                text.Append(DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss.fff", CultureInfo.InvariantCulture)).Append(' ').Append(level).Append(' ').Append(message);
                if (exception != null) text.AppendLine().Append(exception);
                text.AppendLine();
                lock (gate)
                {
                    System.IO.Directory.CreateDirectory(Directory);
                    File.AppendAllText(CurrentFile, text.ToString(), new UTF8Encoding(false));
                }
            }
            catch (Exception)
            {
                // Jamais d'echec a cause du journal.
            }
        }
    }
}

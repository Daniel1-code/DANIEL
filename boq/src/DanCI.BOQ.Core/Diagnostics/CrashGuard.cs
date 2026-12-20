using System;
using System.Globalization;
using System.IO;

namespace DanCI.BOQ.Core.Diagnostics
{
    /// <summary>
    /// 0.250.5 : boite noire des fermetures brutales de Revit.
    /// Tant que la fenetre DanCI est ouverte, l'etape en cours est ecrite dans « en_cours.txt ». A la fermeture
    /// normale (fenetre ou Revit), le fichier est supprime. S'il est encore la au demarrage suivant, Revit s'est
    /// ferme brusquement pendant cette etape : elle est notee dans le journal et le « mode sans echec » s'active
    /// (fenetre DanCI dessinee par le processeur, sans effets) jusqu'a ce que l'utilisateur le decoche.
    /// Ne modifie aucun calcul ; une erreur de fichier ne fait jamais echouer DanCI.
    /// </summary>
    public static class CrashGuard
    {
        private static readonly object Gate = new object();
        private static string folder = Path.GetDirectoryName(BoqLog.DefaultDirectory) ?? BoqLog.DefaultDirectory;

        private static string MarkerPath => Path.Combine(folder, "en_cours.txt");
        private static string SafePath => Path.Combine(folder, "sans_echec.txt");

        /// <summary>Etape ou Revit s'est ferme brusquement la derniere fois (null : fermeture normale).</summary>
        public static string PreviousCrash { get; private set; }

        /// <summary>Vrai tant que la fermeture brutale n'a pas encore ete signalee a l'utilisateur.</summary>
        public static bool CrashNotShown { get; set; }

        /// <summary>Tests : dossier de travail.</summary>
        public static void UseFolder(string path)
        {
            lock (Gate)
            {
                folder = path;
                PreviousCrash = null;
                CrashNotShown = false;
            }
        }

        /// <summary>A appeler au demarrage de Revit : detecte une fermeture brutale pendant une etape DanCI.</summary>
        public static void CheckPrevious()
        {
            try
            {
                lock (Gate)
                {
                    if (!File.Exists(MarkerPath)) return;
                    string step = File.ReadAllText(MarkerPath).Trim();
                    PreviousCrash = step.Length == 0 ? "(étape inconnue)" : step;
                    CrashNotShown = true;
                    File.Delete(MarkerPath);
                    File.WriteAllText(SafePath, "Activé après une fermeture brutale de Revit pendant : " + PreviousCrash);
                }
                BoqLog.Warn("FERMETURE BRUTALE DE REVIT détectée la dernière fois, pendant : " + PreviousCrash + ". Mode sans échec activé.");
            }
            catch (Exception ex) { BoqLog.Warn("Boîte noire : lecture impossible (" + ex.Message + ")."); }
        }

        /// <summary>Note l'etape en cours (fichier temoin + journal).</summary>
        public static void Step(string what)
        {
            try
            {
                string line = DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture) + " — " + what;
                lock (Gate)
                {
                    Directory.CreateDirectory(folder);
                    File.WriteAllText(MarkerPath, line);
                }
                BoqLog.Info("Étape : " + what);
            }
            catch (Exception) { /* jamais d'echec a cause de la boite noire */ }
        }

        /// <summary>Fermeture normale : plus rien en cours.</summary>
        public static void Clear()
        {
            try { lock (Gate) { if (File.Exists(MarkerPath)) File.Delete(MarkerPath); } }
            catch (Exception) { }
        }

        /// <summary>Mode sans echec : fenetre DanCI dessinee par le processeur, sans effets animes.</summary>
        public static bool SafeMode
        {
            get
            {
                try { lock (Gate) return File.Exists(SafePath); }
                catch (Exception) { return false; }
            }
        }

        public static void SetSafeMode(bool on)
        {
            try
            {
                lock (Gate)
                {
                    if (on)
                    {
                        Directory.CreateDirectory(folder);
                        File.WriteAllText(SafePath, "Activé à la main.");
                    }
                    else if (File.Exists(SafePath)) File.Delete(SafePath);
                }
                BoqLog.Info("Mode sans échec " + (on ? "activé" : "désactivé") + ".");
            }
            catch (Exception ex) { BoqLog.Warn("Mode sans échec : choix non enregistré (" + ex.Message + ")."); }
        }
    }
}

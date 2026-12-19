using System;
using System.IO;

namespace DanCI.BOQ.UI
{
    /// <summary>
    /// MODE LEGER (0.220.0). Sous Revit 2027, la fenetre DanCI avec tous ses effets animes en continu
    /// (graphiques vivants, batiment 3D qui tourne, balayages, halos, emblème) rendait Revit lent.
    /// En mode leger, ces effets continus sont coupes ; l'apparence (couleurs, cadres, icones, ecran
    /// d'ouverture court) ne change pas, ni aucun calcul.
    /// Par defaut : actif sous Revit 2027, inactif sous 2025 et 2026. Le choix fait dans Parametres
    /// est garde dans %AppData%\DanCI\BOQ\effets.txt (« leger » ou « complet ») et s'applique a la
    /// prochaine ouverture de la fenetre.
    /// </summary>
    public static class UiLight
    {
        private static bool? active;

#if REVIT2027_OR_GREATER
        /// <summary>Choix par defaut de cette version de Revit.</summary>
        public const bool DefaultOn = true;
#else
        public const bool DefaultOn = false;
#endif

        private static string FilePath
        {
            get
            {
                string dir = Path.GetDirectoryName(DanCI.BOQ.Core.Model.InterfaceSettingsStore.DefaultPath) ?? string.Empty;
                return Path.Combine(dir, "effets.txt");
            }
        }

        /// <summary>Vrai : effets animes continus coupes.</summary>
        public static bool Active
        {
            get
            {
                // 0.250.5 : le mode sans echec coupe aussi tous les effets.
                if (DanCI.BOQ.Core.Diagnostics.CrashGuard.SafeMode) return true;
                if (active.HasValue) return active.Value;
                bool on = DefaultOn;
                try
                {
                    if (File.Exists(FilePath))
                    {
                        string v = File.ReadAllText(FilePath).Trim().ToLowerInvariant();
                        if (v.StartsWith("leger", StringComparison.Ordinal) || v.StartsWith("léger", StringComparison.Ordinal)) on = true;
                        else if (v.StartsWith("complet", StringComparison.Ordinal)) on = false;
                    }
                }
                catch (Exception ex) { DanCI.BOQ.Core.Diagnostics.BoqLog.Warn("Mode léger : choix non relu (" + ex.Message + ")."); }
                active = on;
                DanCI.BOQ.Core.Diagnostics.BoqLog.Info("Effets animés : " + (on ? "mode léger (effets continus coupés)" : "complets") + ".");
                return on;
            }
        }

        /// <summary>Enregistre le choix ; il s'applique a la prochaine ouverture de la fenetre.</summary>
        public static void Save(bool light)
        {
            try
            {
                Directory.CreateDirectory(Path.GetDirectoryName(FilePath) ?? string.Empty);
                File.WriteAllText(FilePath, light ? "leger" : "complet");
            }
            catch (Exception ex) { DanCI.BOQ.Core.Diagnostics.BoqLog.Warn("Mode léger : choix non enregistré (" + ex.Message + ")."); }
            pending = light;
        }

        private static bool? pending;

        /// <summary>Choix enregistre (peut differer de l'etat actuel jusqu'a la reouverture).</summary>
        public static bool Chosen => pending ?? Active;

        /// <summary>Appele a l'ouverture d'une fenetre : le choix enregistre devient l'etat actuel.</summary>
        public static void ApplyPending()
        {
            if (pending.HasValue) { active = pending; pending = null; }
        }
    }
}

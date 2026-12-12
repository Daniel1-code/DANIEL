using System;

namespace DanCI.BOQ.UI
{
    /// <summary>
    /// MODE CALME (0.130.0). Les fenetres DanCI vivent dans le meme fil que Revit : tout ce qu'elles
    /// animent (graphiques vivants, batiment 3D qui tourne, halos, bandeaux) prend du temps a Revit.
    /// Pendant la lecture du Studio 4D, Revit doit redessiner sa vue a chaque image : DanCI se met alors
    /// en pause (plus d'animation, plus de dessin dans la fenetre principale) et reprend a l'arret.
    /// </summary>
    public static class UiCalm
    {
        private static int depth;

        /// <summary>Vrai pendant la lecture (ou l'enregistrement) du Studio 4D.</summary>
        public static bool Active => depth > 0;

        /// <summary>Change a chaque entree / sortie du mode calme (fil de l'interface).</summary>
        public static event EventHandler Changed;

        /// <summary>Entre (vrai) ou sort (faux) du mode calme pour une source donnee ; sans effet si deja dans cet etat.</summary>
        public static void Set(ref bool holder, bool on)
        {
            if (holder == on) return;
            holder = on;
            bool was = Active;
            depth = Math.Max(0, depth + (on ? 1 : -1));
            if (was == Active) return;
            try { Changed?.Invoke(null, EventArgs.Empty); }
            catch (Exception ex) { DanCI.BOQ.Core.Diagnostics.BoqLog.Error("Mode calme : un abonné a échoué (Revit continue).", ex); }
        }
    }
}

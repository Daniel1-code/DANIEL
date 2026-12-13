using Autodesk.Revit.UI;
using DanCI.BOQ.UI.Localization;

namespace DanCI.BOQ.Addin
{
    /// <summary>
    /// 0.239.0 : boites de dialogue Revit de DanCI dans la langue choisie (Parametres > Interface).
    /// En francais, rien ne change.
    /// </summary>
    internal static class DanciDialogs
    {
        public static string T(string french) => UiLanguage.T(french);

        /// <summary>Remplace TaskDialog.Show(titre, message).</summary>
        public static TaskDialogResult Show(string title, string message) => TaskDialog.Show(T(title), T(message));

        /// <summary>Traduit les textes d'une boite deja remplie, puis l'affiche.</summary>
        public static TaskDialogResult Show(TaskDialog dialog)
        {
            if (UiLanguage.IsEnglish)
            {
                if (!string.IsNullOrEmpty(dialog.Title)) dialog.Title = T(dialog.Title);
                if (!string.IsNullOrEmpty(dialog.MainInstruction)) dialog.MainInstruction = T(dialog.MainInstruction);
                if (!string.IsNullOrEmpty(dialog.MainContent)) dialog.MainContent = T(dialog.MainContent);
                if (!string.IsNullOrEmpty(dialog.FooterText)) dialog.FooterText = T(dialog.FooterText);
                if (!string.IsNullOrEmpty(dialog.ExpandedContent)) dialog.ExpandedContent = T(dialog.ExpandedContent);
                if (!string.IsNullOrEmpty(dialog.VerificationText)) dialog.VerificationText = T(dialog.VerificationText);
            }
            return dialog.Show();
        }
    }
}

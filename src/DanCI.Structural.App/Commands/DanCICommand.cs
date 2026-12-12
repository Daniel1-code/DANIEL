using System;
using Autodesk.Revit.DB;
using Autodesk.Revit.UI;
using DanCI.Structural.App.Diagnostics;

namespace DanCI.Structural.App.Commands
{
    /// <summary>
    /// Base de toutes les commandes du ruban. Elle garantit trois choses, identiques pour
    /// chaque module :
    /// <list type="bullet">
    /// <item>une annulation par Echap reste une annulation, jamais une erreur ;</item>
    /// <item>une exception imprevue est journalisee et expliquee a l'utilisateur, au lieu du
    /// message brut de Revit ; les transactions ouvertes en « using » sont deja annulees
    /// quand elle arrive ici, le modele n'est donc pas laisse a moitie modifie ;</item>
    /// <item>le nom de la commande figure dans le journal, pour savoir ou chercher.</item>
    /// </list>
    /// </summary>
    public abstract class DanCICommand : IExternalCommand
    {
        public Result Execute(ExternalCommandData commandData, ref string message, ElementSet elements)
        {
            try
            {
                return ExecuteCore(commandData, ref message, elements);
            }
            catch (Autodesk.Revit.Exceptions.OperationCanceledException)
            {
                return Result.Cancelled;
            }
            catch (Exception ex)
            {
                string logPath = ErrorLog.Write(GetType().Name, ex);
                ShowUnexpectedError(ex, logPath);
                return Result.Cancelled;
            }
        }

        /// <summary>Corps de la commande.</summary>
        protected abstract Result ExecuteCore(ExternalCommandData commandData, ref string message,
                                              ElementSet elements);

        private static void ShowUnexpectedError(Exception ex, string logPath)
        {
            var dialog = new TaskDialog(ProductInfo.Name)
            {
                MainIcon = TaskDialogIcon.TaskDialogIconError,
                MainInstruction = "La commande s'est interrompue sur une erreur imprevue.",
                MainContent =
                    "Toute operation en cours dans le modele a ete annulee." + Environment.NewLine +
                    Environment.NewLine + ex.Message +
                    (logPath == null
                        ? string.Empty
                        : Environment.NewLine + Environment.NewLine +
                          "Le detail est enregistre dans :" + Environment.NewLine + logPath),
                ExpandedContent = ex.ToString()
            };
            dialog.Show();
        }
    }
}

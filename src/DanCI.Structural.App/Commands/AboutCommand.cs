using System;
using System.Diagnostics;
using Autodesk.Revit.Attributes;
using Autodesk.Revit.DB;
using Autodesk.Revit.UI;
using DanCI.Structural.App.Diagnostics;

namespace DanCI.Structural.App.Commands
{
    /// <summary>Versions du produit, modules disponibles et regles de calcul appliquees.</summary>
    [Transaction(TransactionMode.ReadOnly)]
    public sealed class AboutCommand : DanCICommand
    {
        protected override Result ExecuteCore(ExternalCommandData commandData, ref string message,
                                              ElementSet elements)
        {
            string nl = Environment.NewLine;
            var dialog = new TaskDialog("A propos")
            {
                MainInstruction = ProductInfo.Name + " " + ProductInfo.ApplicationVersion +
                                  " pour Revit " + ProductInfo.RevitVersion,
                MainContent =
                    ProductInfo.Tagline + nl + nl +
                    "Versions :" + nl +
                    "  - Application         : " + ProductInfo.ApplicationVersion + nl +
                    "  - Moteur de calcul    : " + ProductInfo.CalculationEngineVersion + nl +
                    "  - Bibliotheque EC     : " + ProductInfo.EurocodeLibraryVersion + nl +
                    "  - Schema des donnees  : " + ProductInfo.DesignDataSchemaVersion + nl +
                    "  - Revit (compilation) : " + ProductInfo.RevitVersion + nl + nl +
                    "Modules disponibles :" + nl +
                    "  - Column, Beam, Slab, Wall, Stair (elements en elevation) ;" + nl +
                    "  - Footing, Strip, Grade Beam (fondations) ;" + nl +
                    "  - Batch : verification de la vue active et couleurs de controle ;" + nl +
                    "  - Steel Hangar : hangar a portiques metalliques, pieds de poteaux, jarrets, faitages et echantignolles." + nl + nl +
                    "Referentiel : EN 1990, EN 1992-1-1:2004+A1:2014, EN 1993-1-1 et EN 1993-1-8 avec leurs AN francaises, EN 1997-1 (sol), " +
                    "EN 1998-1 et EN 1998-5 en option ; ACI 318-19 pour les poteaux hors Europe." +
                    nl + nl +
                    "Le resultat est un avant-projet de ferraillage : il doit etre verifie et " +
                    "valide par l'ingenieur responsable du projet.",
                FooterText = "Journal des erreurs : " + ErrorLog.Folder
            };
            dialog.AddCommandLink(TaskDialogCommandLinkId.CommandLink1,
                                  "Ouvrir le dossier du journal des erreurs");
            if (dialog.Show() == TaskDialogResult.CommandLink1)
            {
                System.IO.Directory.CreateDirectory(ErrorLog.Folder);
                Process.Start(new ProcessStartInfo(ErrorLog.Folder) { UseShellExecute = true });
            }
            return Result.Succeeded;
        }
    }
}

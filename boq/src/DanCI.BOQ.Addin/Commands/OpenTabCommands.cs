using Autodesk.Revit.Attributes;
using Autodesk.Revit.DB;
using Autodesk.Revit.UI;

namespace DanCI.BOQ.Addin.Commands
{
    // 0.171.0 : un bouton du ruban par onglet principal de la fenetre (memes numeros d'onglet que BoqWindowViewModel.Pages).
    // Chaque commande ouvre la fenetre Métré & BOQ sur son onglet ; aucune ne modifie le modele.

    /// <summary>Ouvre la fenetre sur l'onglet « Audit de la maquette ». Lecture seule.</summary>
    [Transaction(TransactionMode.ReadOnly)]
    public sealed class OpenAuditCommand : IExternalCommand
    {
        public Result Execute(ExternalCommandData commandData, ref string message, ElementSet elements) =>
            ShowDashboardCommand.ShowTab(commandData, ref message, 2);
    }

    /// <summary>Ouvre la fenetre sur l'onglet « Éléments exclus ». Lecture seule.</summary>
    [Transaction(TransactionMode.ReadOnly)]
    public sealed class OpenExcludedCommand : IExternalCommand
    {
        public Result Execute(ExternalCommandData commandData, ref string message, ElementSet elements) =>
            ShowDashboardCommand.ShowTab(commandData, ref message, 5);
    }

    /// <summary>Ouvre la fenetre sur l'onglet « Matériaux ». Lecture seule.</summary>
    [Transaction(TransactionMode.ReadOnly)]
    public sealed class OpenMaterialsCommand : IExternalCommand
    {
        public Result Execute(ExternalCommandData commandData, ref string message, ElementSet elements) =>
            ShowDashboardCommand.ShowTab(commandData, ref message, 6);
    }

    /// <summary>Ouvre la fenetre sur l'onglet « Métré par niveau ». Lecture seule.</summary>
    [Transaction(TransactionMode.ReadOnly)]
    public sealed class OpenLevelsCommand : IExternalCommand
    {
        public Result Execute(ExternalCommandData commandData, ref string message, ElementSet elements) =>
            ShowDashboardCommand.ShowTab(commandData, ref message, 7);
    }

    /// <summary>Ouvre la fenetre sur l'onglet « BOQ descriptif » (0.172.0). Lecture seule.</summary>
    [Transaction(TransactionMode.ReadOnly)]
    public sealed class OpenDescriptiveCommand : IExternalCommand
    {
        public Result Execute(ExternalCommandData commandData, ref string message, ElementSet elements) =>
            ShowDashboardCommand.ShowTab(commandData, ref message, 13);
    }

    /// <summary>Ouvre la fenetre sur l'onglet « Bordereau des prix ». Lecture seule.</summary>
    [Transaction(TransactionMode.ReadOnly)]
    public sealed class OpenPricesCommand : IExternalCommand
    {
        public Result Execute(ExternalCommandData commandData, ref string message, ElementSet elements) =>
            ShowDashboardCommand.ShowTab(commandData, ref message, 12);
    }

    /// <summary>Ouvre la fenetre sur l'onglet « Validation et visas ». Lecture seule.</summary>
    [Transaction(TransactionMode.ReadOnly)]
    public sealed class OpenValidationCommand : IExternalCommand
    {
        public Result Execute(ExternalCommandData commandData, ref string message, ElementSet elements) =>
            ShowDashboardCommand.ShowTab(commandData, ref message, 4);
    }

    /// <summary>Ouvre la fenetre sur l'onglet « Appel d'offres ». Lecture seule.</summary>
    [Transaction(TransactionMode.ReadOnly)]
    public sealed class OpenTenderCommand : IExternalCommand
    {
        public Result Execute(ExternalCommandData commandData, ref string message, ElementSet elements) =>
            ShowDashboardCommand.ShowTab(commandData, ref message, 25);
    }

    /// <summary>Ouvre la fenetre sur l'onglet « Sous-détail des prix ». Lecture seule.</summary>
    [Transaction(TransactionMode.ReadOnly)]
    public sealed class OpenSubDetailCommand : IExternalCommand
    {
        public Result Execute(ExternalCommandData commandData, ref string message, ElementSet elements) =>
            ShowDashboardCommand.ShowTab(commandData, ref message, 15);
    }

    /// <summary>Ouvre la fenetre sur l'onglet « Temps unitaires ». Lecture seule.</summary>
    [Transaction(TransactionMode.ReadOnly)]
    public sealed class OpenTimesCommand : IExternalCommand
    {
        public Result Execute(ExternalCommandData commandData, ref string message, ElementSet elements) =>
            ShowDashboardCommand.ShowTab(commandData, ref message, 14);
    }

    /// <summary>Ouvre la fenetre sur l'onglet « Forfaits ». Lecture seule.</summary>
    [Transaction(TransactionMode.ReadOnly)]
    public sealed class OpenLumpsumCommand : IExternalCommand
    {
        public Result Execute(ExternalCommandData commandData, ref string message, ElementSet elements) =>
            ShowDashboardCommand.ShowTab(commandData, ref message, 3);
    }

    /// <summary>Ouvre la fenetre sur l'onglet « Planning et 4D ». Lecture seule.</summary>
    [Transaction(TransactionMode.ReadOnly)]
    public sealed class OpenPlanningCommand : IExternalCommand
    {
        public Result Execute(ExternalCommandData commandData, ref string message, ElementSet elements) =>
            ShowDashboardCommand.ShowTab(commandData, ref message, 8);
    }

    /// <summary>Ouvre la fenetre sur l'onglet « Suivi de chantier ». Lecture seule.</summary>
    [Transaction(TransactionMode.ReadOnly)]
    public sealed class OpenTrackingCommand : IExternalCommand
    {
        public Result Execute(ExternalCommandData commandData, ref string message, ElementSet elements) =>
            ShowDashboardCommand.ShowTab(commandData, ref message, 9);
    }

    /// <summary>Ouvre la fenetre sur l'onglet « Situations de travaux ». Lecture seule.</summary>
    [Transaction(TransactionMode.ReadOnly)]
    public sealed class OpenSituationsCommand : IExternalCommand
    {
        public Result Execute(ExternalCommandData commandData, ref string message, ElementSet elements) =>
            ShowDashboardCommand.ShowTab(commandData, ref message, 10);
    }

    /// <summary>Ouvre la fenetre sur l'onglet « Avenants ». Lecture seule.</summary>
    [Transaction(TransactionMode.ReadOnly)]
    public sealed class OpenAmendmentsCommand : IExternalCommand
    {
        public Result Execute(ExternalCommandData commandData, ref string message, ElementSet elements) =>
            ShowDashboardCommand.ShowTab(commandData, ref message, 16);
    }

    /// <summary>Ouvre la fenetre sur l'onglet « Trésorerie ». Lecture seule.</summary>
    [Transaction(TransactionMode.ReadOnly)]
    public sealed class OpenCashflowCommand : IExternalCommand
    {
        public Result Execute(ExternalCommandData commandData, ref string message, ElementSet elements) =>
            ShowDashboardCommand.ShowTab(commandData, ref message, 17);
    }

    /// <summary>Ouvre la fenetre sur l'onglet « Approvisionnements ». Lecture seule.</summary>
    [Transaction(TransactionMode.ReadOnly)]
    public sealed class OpenSupplyCommand : IExternalCommand
    {
        public Result Execute(ExternalCommandData commandData, ref string message, ElementSet elements) =>
            ShowDashboardCommand.ShowTab(commandData, ref message, 18);
    }

    /// <summary>Ouvre la fenetre sur l'onglet « Journal de chantier ». Lecture seule.</summary>
    [Transaction(TransactionMode.ReadOnly)]
    public sealed class OpenDiaryCommand : IExternalCommand
    {
        public Result Execute(ExternalCommandData commandData, ref string message, ElementSet elements) =>
            ShowDashboardCommand.ShowTab(commandData, ref message, 19);
    }

    /// <summary>Ouvre la fenetre sur l'onglet « Réserves ». Lecture seule.</summary>
    [Transaction(TransactionMode.ReadOnly)]
    public sealed class OpenReservesCommand : IExternalCommand
    {
        public Result Execute(ExternalCommandData commandData, ref string message, ElementSet elements) =>
            ShowDashboardCommand.ShowTab(commandData, ref message, 20);
    }

    /// <summary>Ouvre la fenetre sur l'onglet « Sous-traitants ». Lecture seule.</summary>
    [Transaction(TransactionMode.ReadOnly)]
    public sealed class OpenSubcontractsCommand : IExternalCommand
    {
        public Result Execute(ExternalCommandData commandData, ref string message, ElementSet elements) =>
            ShowDashboardCommand.ShowTab(commandData, ref message, 21);
    }

    /// <summary>Ouvre la fenetre sur l'onglet « Risques et réunions ». Lecture seule.</summary>
    [Transaction(TransactionMode.ReadOnly)]
    public sealed class OpenMeetingsCommand : IExternalCommand
    {
        public Result Execute(ExternalCommandData commandData, ref string message, ElementSet elements) =>
            ShowDashboardCommand.ShowTab(commandData, ref message, 22);
    }

    /// <summary>Ouvre la fenetre sur l'onglet « Rapport de chantier ». Lecture seule.</summary>
    [Transaction(TransactionMode.ReadOnly)]
    public sealed class OpenSiteReportCommand : IExternalCommand
    {
        public Result Execute(ExternalCommandData commandData, ref string message, ElementSet elements) =>
            ShowDashboardCommand.ShowTab(commandData, ref message, 23);
    }

    /// <summary>Ouvre la fenetre sur l'onglet « Plans et documents ». Lecture seule.</summary>
    [Transaction(TransactionMode.ReadOnly)]
    public sealed class OpenDocumentsCommand : IExternalCommand
    {
        public Result Execute(ExternalCommandData commandData, ref string message, ElementSet elements) =>
            ShowDashboardCommand.ShowTab(commandData, ref message, 24);
    }

    // 0.177.0 : exports et Studio 4D directement depuis le ruban. La fenetre s'ouvre sur le bon onglet ;
    // si le BOQ n'est pas encore calcule, l'analyse est lancee d'abord (modele entier), puis l'action suit.
    // Aucune ne modifie le modele : les exports ecrivent seulement des fichiers.

    /// <summary>Exporte Excel + PDF + Word (comme le bouton vert de la fenetre).</summary>
    [Transaction(TransactionMode.ReadOnly)]
    public sealed class RunExportAllCommand : IExternalCommand
    {
        public Result Execute(ExternalCommandData commandData, ref string message, ElementSet elements) =>
            ShowDashboardCommand.ShowTabAndRun(commandData, ref message, 1, vm => vm.ExportCommand, "Exporter Excel / PDF / Word");
    }

    /// <summary>Devis Word seul (.docx).</summary>
    [Transaction(TransactionMode.ReadOnly)]
    public sealed class RunExportWordCommand : IExternalCommand
    {
        public Result Execute(ExternalCommandData commandData, ref string message, ElementSet elements) =>
            ShowDashboardCommand.ShowTabAndRun(commandData, ref message, 1, vm => vm.ExportWordCommand, "Devis Word");
    }

    /// <summary>Devis illustre (PDF client court).</summary>
    [Transaction(TransactionMode.ReadOnly)]
    public sealed class RunExportIllustratedCommand : IExternalCommand
    {
        public Result Execute(ExternalCommandData commandData, ref string message, ElementSet elements) =>
            ShowDashboardCommand.ShowTabAndRun(commandData, ref message, 1, vm => vm.ExportIllustratedCommand, "Devis illustré");
    }

    /// <summary>Apercu du PDF et du classeur Excel, sans rien ecrire.</summary>
    [Transaction(TransactionMode.ReadOnly)]
    public sealed class RunPreviewCommand : IExternalCommand
    {
        public Result Execute(ExternalCommandData commandData, ref string message, ElementSet elements) =>
            ShowDashboardCommand.ShowTabAndRun(commandData, ref message, 1, vm => vm.PreviewCommand, "Aperçu");
    }

    /// <summary>Studio 4D (fenetre de lecture + vue 3D dediee).</summary>
    [Transaction(TransactionMode.ReadOnly)]
    public sealed class RunStudio4DCommand : IExternalCommand
    {
        public Result Execute(ExternalCommandData commandData, ref string message, ElementSet elements) =>
            ShowDashboardCommand.ShowTabAndRun(commandData, ref message, 8, vm => vm.OpenStudio4DCommand, "Studio 4D");
    }

    /// <summary>Planning au format XML de MS Project / Primavera P6.</summary>
    [Transaction(TransactionMode.ReadOnly)]
    public sealed class RunExportMsProjectCommand : IExternalCommand
    {
        public Result Execute(ExternalCommandData commandData, ref string message, ElementSet elements) =>
            ShowDashboardCommand.ShowTabAndRun(commandData, ref message, 8, vm => vm.ExportMsProjectCommand, "Export MS Project / P6");
    }

    /// <summary>
    /// 0.178.0 : nomenclatures Revit « DanCI — BOQ » et « DanCI — BOQ par niveau ». MODIFIE le modele (deux vues) :
    /// la confirmation est demandee comme depuis la fenetre ; annulable (Ctrl+Z). La transaction se fait dans l'evenement externe.
    /// </summary>
    [Transaction(TransactionMode.ReadOnly)]
    public sealed class RunSchedulesCommand : IExternalCommand
    {
        public Result Execute(ExternalCommandData commandData, ref string message, ElementSet elements) =>
            ShowDashboardCommand.ShowTabAndRun(commandData, ref message, 1, vm => vm.SchedulesCommand, "Nomenclatures BOQ");
    }

    /// <summary>
    /// 0.179.0 : ecrit DanCI_BOQ_Code et DanCI_BOQ_Lot sur les elements metres. MODIFIE le modele : la confirmation
    /// (« Non » par defaut) est demandee comme depuis la fenetre ; annulable (Ctrl+Z). Transaction dans l'evenement externe.
    /// </summary>
    [Transaction(TransactionMode.ReadOnly)]
    public sealed class RunWriteCodesCommand : IExternalCommand
    {
        public Result Execute(ExternalCommandData commandData, ref string message, ElementSet elements) =>
            ShowDashboardCommand.ShowTabAndRun(commandData, ref message, 1, vm => vm.WriteParametersCommand, "Écrire les codes dans le modèle");
    }

    /// <summary>0.180.0 : guide utilisateur PDF illustre par les captures des onglets. Lecture seule (seul un PDF est ecrit).</summary>
    [Transaction(TransactionMode.ReadOnly)]
    public sealed class RunUserGuideCommand : IExternalCommand
    {
        public Result Execute(ExternalCommandData commandData, ref string message, ElementSet elements)
        {
            try
            {
                Analysis.BoqHost.ShowWindowAndUserGuide(commandData.Application);
                return Result.Succeeded;
            }
            catch (System.Exception ex)
            {
                DanCI.BOQ.Core.Diagnostics.BoqLog.Error("Guide illustré depuis le ruban en échec.", ex);
                message = DanCI.BOQ.Addin.Analysis.BoqHost.Explain(ex);
                return Result.Failed;
            }
        }
    }
}

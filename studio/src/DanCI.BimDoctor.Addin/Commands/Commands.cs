using System;
using Autodesk.Revit.Attributes;
using Autodesk.Revit.DB;
using Autodesk.Revit.UI;
using DanCI.BimDoctor.Addin.Ui;
using DanCI.Studio.Common;
using DanCI.Studio.RevitCommon;
using DanCI.Studio.RevitCommon.Ui;

namespace DanCI.BimDoctor.Addin.Commands
{
    /// <summary>« Diagnostic » : lit la maquette ouverte et ouvre la fenetre des resultats.</summary>
    [Transaction(TransactionMode.Manual)]
    public sealed class DiagnoseCommand : IExternalCommand
    {
        public Result Execute(ExternalCommandData commandData, ref string message, ElementSet elements)
        {
            UIDocument uidoc = commandData.Application.ActiveUIDocument;
            Localizer tr = Host.Shared.Tr(uidoc?.Document);
            try
            {
                if (uidoc == null) return Result.Cancelled;
                if (!Host.Shared.Gate.EnsureCanOpen()) return Result.Cancelled;
                new DoctorWindow(uidoc, tr, Host.Shared.Settings(uidoc.Document)).ShowDialog();
                return Result.Succeeded;
            }
            catch (Exception ex)
            {
                Host.Log.Error("Fenêtre du diagnostic.", ex);
                message = tr.T("bd.window.failed", ex.Message, Host.Log.CurrentFile);
                return Result.Failed;
            }
        }
    }

    /// <summary>« Reglages » : pays, langue, monnaie, reference normative (communs au Studio).</summary>
    [Transaction(TransactionMode.ReadOnly)]
    public sealed class SettingsCommand : IExternalCommand
    {
        public Result Execute(ExternalCommandData commandData, ref string message, ElementSet elements)
        {
            Document doc = commandData.Application.ActiveUIDocument?.Document;
            try
            {
                new SettingsWindow(Host.Shared, Host.Shared.Settings(doc), Host.Shared.SettingsPath(doc), Host.Shared.Tr(doc)).ShowDialog();
                return Result.Succeeded;
            }
            catch (Exception ex)
            {
                Host.Log.Error("Réglages.", ex);
                message = ex.Message;
                return Result.Failed;
            }
        }
    }

    /// <summary>« Licence » : etat de la licence de l'extension et activation.</summary>
    [Transaction(TransactionMode.ReadOnly)]
    public sealed class LicenseCommand : IExternalCommand
    {
        public Result Execute(ExternalCommandData commandData, ref string message, ElementSet elements)
        {
            try
            {
                Host.Shared.Gate.Show();
                return Result.Succeeded;
            }
            catch (Exception ex)
            {
                Host.Log.Error("Licence.", ex);
                message = ex.Message;
                return Result.Failed;
            }
        }
    }

    /// <summary>« A propos » : version, licence, dossiers, journal.</summary>
    [Transaction(TransactionMode.ReadOnly)]
    public sealed class AboutCommand : IExternalCommand
    {
        public Result Execute(ExternalCommandData commandData, ref string message, ElementSet elements)
        {
            StudioRibbon.ShowAbout(Host.Shared, Host.Shared.Tr(commandData.Application.ActiveUIDocument?.Document));
            return Result.Succeeded;
        }
    }
}

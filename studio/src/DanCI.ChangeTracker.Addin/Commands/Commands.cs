using System;
using Autodesk.Revit.Attributes;
using Autodesk.Revit.DB;
using Autodesk.Revit.UI;
using DanCI.BOQ.Core.Licensing;
using DanCI.ChangeTracker.Addin.Revit;
using DanCI.ChangeTracker.Addin.Ui;
using DanCI.ChangeTracker.Core;
using DanCI.Studio.Common;

namespace DanCI.ChangeTracker.Addin.Commands
{
    /// <summary>Disponible meme sans projet ouvert (licence, reglages, a propos).</summary>
    public sealed class AlwaysAvailable : IExternalCommandAvailability
    {
        public bool IsCommandAvailable(UIApplication applicationData, CategorySet selectedCategories) => true;
    }

    /// <summary>Disponible avec un projet ouvert (pas une famille).</summary>
    public sealed class ProjectAvailable : IExternalCommandAvailability
    {
        public bool IsCommandAvailable(UIApplication app, CategorySet selectedCategories) =>
            app?.ActiveUIDocument?.Document != null && !app.ActiveUIDocument.Document.IsFamilyDocument;
    }

    /// <summary>« Instantane » : enregistre l'etat de la maquette ouverte (lecture seule de la maquette).</summary>
    [Transaction(TransactionMode.ReadOnly)]
    public sealed class SnapshotCommand : IExternalCommand
    {
        public Result Execute(ExternalCommandData commandData, ref string message, ElementSet elements)
        {
            Document doc = commandData.Application.ActiveUIDocument?.Document;
            Localizer tr = Host.Tr(doc);
            try
            {
                if (doc == null) return Result.Cancelled;
                if (!LicenseGate.EnsureCanOpen()) return Result.Cancelled;
                Host.Preferences prefs = Host.LoadPreferences();
                var dlg = new SnapshotDialog(doc.PathName, doc.Title, prefs.WithQuantities, tr);
                dlg.ShowDialog();
                if (!dlg.Accepted) return Result.Cancelled;
                prefs.WithQuantities = dlg.WithQuantities;
                Host.SavePreferences(prefs);

                ModelSnapshot s;
                using (var progress = DanCI.BOQ.UI.Progress.ProgressDialog.Start("DanCI Change Tracker"))
                    s = SnapshotReader.Read(doc, dlg.Label, dlg.WithQuantities, progress, Host.CompareOptions());
                SnapshotStore.Save(dlg.FilePath, s);
                Host.Log.Info("Instantané enregistré : " + dlg.FilePath);
                TaskDialog.Show("DanCI Change Tracker", tr.T("snap.done", s.Elements.Count, dlg.FilePath) +
                    (s.HasQuantities ? string.Empty : Environment.NewLine + Environment.NewLine + tr.T("snap.done_no_quantities")) +
                    (s.Notes.Count > 1 ? Environment.NewLine + Environment.NewLine + tr.T("snap.done_notes", s.Notes.Count) : string.Empty));
                return Result.Succeeded;
            }
            catch (OperationCanceledException)
            {
                return Result.Cancelled;
            }
            catch (Exception ex)
            {
                Host.Log.Error("Instantané impossible.", ex);
                message = tr.T("snap.failed", ex.Message, Host.Log.CurrentFile);
                return Result.Failed;
            }
        }
    }

    /// <summary>« Comparer » : fenetre de comparaison de deux versions.</summary>
    [Transaction(TransactionMode.Manual)]
    public sealed class CompareCommand : IExternalCommand
    {
        public Result Execute(ExternalCommandData commandData, ref string message, ElementSet elements)
        {
            UIDocument uidoc = commandData.Application.ActiveUIDocument;
            Localizer tr = Host.Tr(uidoc?.Document);
            try
            {
                if (uidoc == null) return Result.Cancelled;
                if (!LicenseGate.EnsureCanOpen()) return Result.Cancelled;
                new CompareWindow(uidoc, tr, Host.Settings(uidoc.Document)).ShowDialog();
                return Result.Succeeded;
            }
            catch (Exception ex)
            {
                Host.Log.Error("Fenêtre de comparaison.", ex);
                message = tr.T("compare.failed", ex.Message, Host.Log.CurrentFile);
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
            Localizer tr = Host.Tr(doc);
            try
            {
                new SettingsWindow(Host.Settings(doc), Host.SettingsPath(doc), tr).ShowDialog();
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
                LicenseGate.Show();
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
            Localizer tr = Host.Tr(commandData.Application.ActiveUIDocument?.Document);
            LicenseStatus s = LicenseGate.Refresh();
            var td = new TaskDialog("DanCI Change Tracker")
            {
                MainInstruction = "DanCI Studio — " + Host.Module.Number + " " + Host.Module.Name + " " + Host.Version,
                MainContent = tr.T("about.text", Host.Module.SummaryFr) + Environment.NewLine + Environment.NewLine +
                              s.Title + Environment.NewLine + s.Detail + Environment.NewLine + Environment.NewLine +
                              tr.T("about.pc", Host.MachineCode) + Environment.NewLine + tr.T("about.log", Host.Log.CurrentFile) + Environment.NewLine +
                              tr.T("about.folder", Host.AddinFolder) + Environment.NewLine + Environment.NewLine + tr.T("about.untested"),
                CommonButtons = TaskDialogCommonButtons.Close
            };
            td.Show();
            return Result.Succeeded;
        }
    }
}

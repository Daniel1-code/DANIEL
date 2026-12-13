using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using Autodesk.Revit.Attributes;
using Autodesk.Revit.DB;
using Autodesk.Revit.UI;
using DanCI.Structural.Engine.Steel;
using DanCI.Structural.Revit.Bars;
using DanCI.Structural.Revit.Steel;
using DanCI.Structural.UI.Views;

namespace DanCI.Structural.App.Commands
{
    /// <summary>
    /// DanCI Steel Hangar : parametrage et calcul d'un hangar a portiques (EN 1993-1-1),
    /// puis modelisation dans Revit en une transaction annulable d'un Ctrl+Z.
    /// </summary>
    [Transaction(TransactionMode.Manual)]
    public sealed class HangarDesignCommand : DanCICommand
    {
        private static HangarSettings _lastSettings = new HangarSettings();
        private static HangarGenerationOptions _lastOptions = new HangarGenerationOptions();

        protected override Result ExecuteCore(ExternalCommandData commandData, ref string message, ElementSet elements)
        {
            UIDocument uiDocument = commandData.Application.ActiveUIDocument;
            Document document = uiDocument.Document;

            var window = new HangarDesignWindow(_lastSettings, _lastOptions,
                                                new SteelTypeResolver(document).FootingTypeNames());
            new System.Windows.Interop.WindowInteropHelper(window) { Owner = commandData.Application.MainWindowHandle };
            bool? accepted = window.ShowDialog();
            _lastSettings = window.Settings;
            _lastOptions = window.Options;
            if (accepted != true || window.Result == null) return Result.Cancelled;

            Level level = ReferenceLevel(document, uiDocument.ActiveView);
            if (level == null)
            {
                TaskDialog.Show(ProductInfo.Name, "Le projet ne contient aucun niveau : creer un niveau, puis relancer.");
                return Result.Cancelled;
            }

            // Point d'insertion : intersection des files 1 et A, clique dans une vue en plan.
            XYZ origin = new XYZ(0, 0, level.Elevation);
            if (uiDocument.ActiveView is ViewPlan)
            {
                XYZ picked = uiDocument.Selection.PickPoint(
                    "DanCI Hangar : cliquez l'angle du hangar (intersection des files 1 et A). Echap pour annuler.");
                origin = new XYZ(picked.X, picked.Y, level.Elevation);
            }

            // Profiles absents du projet : chargement depuis la bibliotheque Revit, HORS transaction.
            var library = new SteelLibraryLoader(document);
            try
            {
                var members = window.Result.Layout.Members;
                var opts = window.Options;
                var framing = members.Where(m =>
                        (opts.CreateFrames && m.Role == HangarMemberRole.Rafter) ||
                        (opts.CreatePurlins && (m.Role == HangarMemberRole.Purlin || m.Role == HangarMemberRole.EavesBeam)) ||
                        (opts.CreateSideRails && m.Role == HangarMemberRole.SideRail) ||
                        (opts.CreateBracing && (m.Role == HangarMemberRole.RoofBracing || m.Role == HangarMemberRole.WallBracing)))
                    .Select(m => m.Section);
                var columns = members.Where(m =>
                        (opts.CreateFrames && m.Role == HangarMemberRole.Column) ||
                        (opts.CreateGablePosts && m.Role == HangarMemberRole.GablePost))
                    .Select(m => m.Section);
                library.Ensure(framing.ToList(), columns.ToList());
            }
            catch (Exception ex)
            {
                DanCI.Structural.App.Diagnostics.ErrorLog.Write("Chargement des profiles", ex);
                library.Messages.Add("Chargement automatique des profiles impossible : " + ex.Message);
            }

            // La famille du pied de poteau se genere et se charge HORS transaction.
            FamilySymbol columnBase = null;
            string baseMessage = null;
            if (window.Options.CreateColumnBases && window.Result.ColumnBase != null)
            {
                try
                {
                    columnBase = ColumnBaseFamilyBuilder.Ensure(document, window.Result.ColumnBase, out baseMessage);
                }
                catch (Exception ex)
                {
                    DanCI.Structural.App.Diagnostics.ErrorLog.Write("Famille du pied de poteau", ex);
                    baseMessage = "Famille du pied de poteau non generee : " + ex.Message;
                }
            }

            FamilySymbol eavesJoint = null;
            string jointMessage = null;
            if (window.Options.CreateEavesJoints && window.Result.EavesJoint != null)
            {
                try
                {
                    eavesJoint = EavesJointFamilyBuilder.Ensure(document, window.Result.EavesJoint, out jointMessage);
                }
                catch (Exception ex)
                {
                    DanCI.Structural.App.Diagnostics.ErrorLog.Write("Famille du jarret", ex);
                    jointMessage = "Famille du jarret non generee : " + ex.Message;
                }
            }

            FamilySymbol apexJoint = null;
            string apexMessage = null;
            if (window.Options.CreateApexJoints && window.Result.ApexJoint != null)
            {
                try
                {
                    apexJoint = ApexJointFamilyBuilder.Ensure(document, window.Result.ApexJoint, out apexMessage);
                }
                catch (Exception ex)
                {
                    DanCI.Structural.App.Diagnostics.ErrorLog.Write("Famille du faitage", ex);
                    apexMessage = "Famille du faitage non generee : " + ex.Message;
                }
            }

            FamilySymbol cleat = null, ridgeCleat = null;
            string cleatMessage = null;
            if (window.Options.CreatePurlinCleats && window.Result.PurlinCleat != null)
            {
                try
                {
                    cleat = PurlinCleatFamilyBuilder.Ensure(document, window.Result.PurlinCleat, window.Result.Settings.RoofPitchDeg, out cleatMessage);
                    ridgeCleat = PurlinCleatFamilyBuilder.Ensure(document, window.Result.PurlinCleat, 0, out string ridgeMessage);
                    cleatMessage = cleatMessage ?? ridgeMessage;
                }
                catch (Exception ex)
                {
                    DanCI.Structural.App.Diagnostics.ErrorLog.Write("Famille de l'echantignolle", ex);
                    cleatMessage = "Famille de l'echantignolle non generee : " + ex.Message;
                }
            }

            HangarBuildOutcome outcome;
            using (var transaction = new Transaction(document, "DanCI - Hangar metallique"))
            {
                transaction.Start();
                FailureHandlingOptions options = transaction.GetFailureHandlingOptions();
                options.SetFailuresPreprocessor(new WarningSwallower());
                options.SetClearAfterRollback(true);
                transaction.SetFailureHandlingOptions(options);

                var writer = new HangarWriter(document, new SteelTypeResolver(document), level, origin);
                outcome = writer.Write(window.Result, window.Options, columnBase, eavesJoint, apexJoint, cleat, ridgeCleat);
                if (cleatMessage != null) outcome.Messages.Add(cleatMessage);
                if (library.Loaded.Count > 0)
                    outcome.Messages.Insert(0, "Profiles charges depuis la bibliotheque Revit : " + string.Join(", ", library.Loaded) + ".");
                outcome.Messages.AddRange(library.Messages);
                if (jointMessage != null) outcome.Messages.Add(jointMessage);
                if (apexMessage != null) outcome.Messages.Add(apexMessage);
                if (baseMessage != null) outcome.Messages.Add(baseMessage);

                if (outcome.Created.Count == 0) transaction.RollBack();
                else transaction.Commit();
            }

            if (outcome.Created.Count > 0) uiDocument.Selection.SetElementIds(outcome.Created);
            ShowSummary(outcome, window.Result, level);
            return outcome.Created.Count > 0 ? Result.Succeeded : Result.Cancelled;
        }

        /// <summary>Niveau de la vue en plan active, sinon le niveau le plus bas du projet.</summary>
        private static Level ReferenceLevel(Document document, View view)
        {
            if (view is ViewPlan plan && plan.GenLevel != null) return plan.GenLevel;
            return new FilteredElementCollector(document).OfClass(typeof(Level)).Cast<Level>()
                .OrderBy(l => l.Elevation).FirstOrDefault();
        }

        private static void ShowSummary(HangarBuildOutcome outcome, HangarDesignResult result, Level level)
        {
            string nl = Environment.NewLine;
            var sb = new StringBuilder();
            if (outcome.Created.Count == 0)
            {
                sb.AppendLine("Aucun element n'a ete cree.");
            }
            else
            {
                sb.AppendLine("Elements crees sur le niveau « " + level.Name + " » :");
                foreach (KeyValuePair<string, int> kv in outcome.Counts.OrderBy(k => k.Key))
                {
                    sb.AppendLine("  - " + kv.Key + " : " + kv.Value);
                }
            }
            if (outcome.Messages.Count > 0)
            {
                sb.AppendLine();
                foreach (string m in outcome.Messages.Distinct().Take(20)) sb.AppendLine("- " + m);
            }
            sb.AppendLine();
            sb.AppendLine(result.IsValid
                ? "Toutes les verifications EN 1993-1-1 et EN 1993-1-8 sont satisfaites."
                : "ATTENTION : certaines verifications EN 1993-1-1 / 1-8 ne sont pas satisfaites (voir la note de calcul).");
            sb.AppendLine("Semelles : lancer le module Footing avec les actions en pied de poteau de la note.");

            var dialog = new TaskDialog(ProductInfo.Name)
            {
                MainInstruction = "DanCI Steel Hangar",
                MainContent = sb.ToString(),
                FooterText = "Pieds de poteaux, jarrets, faitages et echantignolles : familles DanCI generees."
            };
            dialog.Show();
        }
    }
}

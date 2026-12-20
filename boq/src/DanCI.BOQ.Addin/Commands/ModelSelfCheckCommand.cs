using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using Autodesk.Revit.Attributes;
using Autodesk.Revit.DB;
using Autodesk.Revit.UI;
using DanCI.BOQ.Addin.Analysis;
using DanCI.BOQ.Core;
using DanCI.BOQ.Core.Configuration;
using DanCI.BOQ.Core.Diagnostics;
using DanCI.BOQ.Core.Engine;
using DanCI.BOQ.Core.Extraction;
using DanCI.BOQ.Core.Model;
using DanCI.BOQ.Core.Validation;
using DanCI.BOQ.RevitAdapter;
using DanCI.BOQ.RevitAdapter.Extraction;

namespace DanCI.BOQ.Addin.Commands
{
    /// <summary>
    /// AUTO-CONTROLE (0.236.0) : construit des batiments d'essai aux dimensions connues dans des projets
    /// Revit vierges (jamais enregistres), les metre avec la vraie chaine de DanCI et compare au calcul
    /// fait a la main. En option, analyse deux fois le projet ouvert (lecture seule) : stabilite,
    /// recoupement avec Revit, ratios, charte. Resultat : un rapport HTML dans Documents\DanCI\BOQ.
    /// Le projet de l'utilisateur n'est jamais modifie.
    /// </summary>
    [Transaction(TransactionMode.Manual)]
    public sealed class ModelSelfCheckCommand : IExternalCommand
    {
        public Result Execute(ExternalCommandData commandData, ref string message, ElementSet elements)
        {
            try
            {
                UIApplication uiapp = commandData.Application;
                Document active = uiapp.ActiveUIDocument?.Document;
                bool canProject = active != null && !active.IsFamilyDocument;

                var ask = new TaskDialog("DanCI — auto-contrôle")
                {
                    MainInstruction = "Vérifier que le métré de DanCI est juste dans votre Revit",
                    MainContent = "DanCI construit trois bâtiments d'essai aux dimensions connues (maison, petit immeuble, parking métallique) " +
                                  "dans des projets vierges, les mètre, puis compare au calcul fait à la main.\n\n" +
                                  "Votre projet n'est pas modifié. Les projets d'essai sont fermés sans être enregistrés.",
                    CommonButtons = TaskDialogCommonButtons.Cancel,
                    FooterText = "Durée : environ une minute pour les bâtiments d'essai."
                };
                ask.AddCommandLink(TaskDialogCommandLinkId.CommandLink1, DanCI.BOQ.Addin.DanciDialogs.T("Contrôler sur les bâtiments d'essai"));
                if (canProject)
                    ask.AddCommandLink(TaskDialogCommandLinkId.CommandLink2, DanCI.BOQ.Addin.DanciDialogs.T("Bâtiments d'essai et mon projet ouvert"),
                        "« " + active.Title + " » est analysé deux fois en lecture seule : les deux métrés doivent être identiques. Plus long sur une grande maquette.");
                TaskDialogResult choice = DanCI.BOQ.Addin.DanciDialogs.Show(ask);
                if (choice != TaskDialogResult.CommandLink1 && choice != TaskDialogResult.CommandLink2) return Result.Cancelled;

                var host = RevitHostReader.Read(uiapp.Application);
                var report = new SelfCheckReport
                {
                    Software = ProductInfo.Name + " " + ProductInfo.ApplicationVersion,
                    RevitVersion = (host?.VersionName ?? uiapp.Application.VersionName) + " (" + (host?.SubVersionNumber ?? uiapp.Application.VersionNumber) + ")"
                };

                LoadResult load = AnalysisService.LoadConfiguration(null, null);
                foreach (TestBuilding b in ModelSelfCheck.Buildings())
                    report.Buildings.Add(RunBuilding(uiapp.Application, b, load));

                if (choice == TaskDialogResult.CommandLink2 && canProject)
                {
                    report.ProjectName = active.Title;
                    report.Project = ProjectChecks(uiapp.ActiveUIDocument);
                }

                string stamp = DateTime.Now.ToString("yyyyMMdd-HHmmss", CultureInfo.InvariantCulture);
                string dir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments), "DanCI", "BOQ");
                Directory.CreateDirectory(dir);
                string path = Path.Combine(dir, "Auto-controle_DanCI_" + stamp + ".html");
                SelfCheckReportPage.Write(report, path);
                string summary = ModelSelfCheck.Summary(report);
                BoqLog.Info("Auto-contrôle : " + summary.Replace(Environment.NewLine, " | ") + " — " + path);

                var done = new TaskDialog("DanCI — auto-contrôle")
                {
                    MainInstruction = report.Verdict,
                    MainContent = summary + "\n\nRapport : " + path,
                    CommonButtons = TaskDialogCommonButtons.Close,
                    FooterText = "Votre projet n'a pas été modifié."
                };
                done.AddCommandLink(TaskDialogCommandLinkId.CommandLink1, DanCI.BOQ.Addin.DanciDialogs.T("Ouvrir le rapport"));
                if (DanCI.BOQ.Addin.DanciDialogs.Show(done) == TaskDialogResult.CommandLink1)
                    Process.Start(new ProcessStartInfo(path) { UseShellExecute = true });
                return Result.Succeeded;
            }
            catch (Exception ex)
            {
                BoqLog.Error("Auto-contrôle en échec.", ex);
                message = BoqHost.Explain(ex);
                return Result.Failed;
            }
        }

        /// <summary>Construit, metre et compare un batiment d'essai ; le projet d'essai est toujours ferme sans enregistrer.</summary>
        private static SelfCheckBuildingResult RunBuilding(Autodesk.Revit.ApplicationServices.Application app, TestBuilding b, LoadResult load)
        {
            var result = new SelfCheckBuildingResult { Name = b.Name, Purpose = b.Purpose };
            var watch = Stopwatch.StartNew();
            BuiltTestBuilding built = null;
            try
            {
                built = TestBuildingBuilder.Build(app, b);
                result.Notes.AddRange(built.Notes);
                if (built.Failure != null) { result.NotRun = built.Failure; return result; }

                // Reglages de l'installation, avec les deux conventions dont dependent les attentes ramenees au defaut.
                ExtractionSettings settings = load.Configuration?.Extraction ?? new ExtractionSettings();
                settings.MasonryFace = MasonryMeasureFace.Moyenne;
                settings.OpeningDeduction = OpeningDeductionMode.AuDelaDuSeuil;
                settings.OpeningDeductionThresholdM2 = (decimal)ModelSelfCheck.DeductionThresholdM2;
                settings.Walls.NonStructuralAsMasonry = true;

                ExtractionReport extraction = ModelExtractor.Extract(built.Document, settings, load.Configuration?.SteelProfiles,
                    new ExtractionRequest(), NoProgress.Instance);

                var expectations = ModelSelfCheck.Expectations(b, built.Footing);
                if (b.Steel != null && built.Columns + built.Beams > 0)
                    expectations.AddRange(ModelSelfCheck.SteelExpectations(b, built.Columns, built.Beams, built.SteelVolumeM3, built.ColumnFamily, built.BeamFamily));
                result.Lines.AddRange(ModelSelfCheck.Compare(expectations, extraction.Quantities));

                // Information : les quantites du batiment d'essai trouvent-elles un article avec les regles de l'installation ?
                if (!load.HasErrors && load.Configuration != null)
                {
                    try
                    {
                        BoqResult boq = new BoqEngine().Build(extraction.Quantities, load.Configuration);
                        int unclassified = boq.AllLines.Where(l => l.IsUnclassified).Sum(l => l.Contributions.Count);
                        result.Notes.Add(unclassified == 0
                            ? "Toutes les quantités du bâtiment d'essai sont rattachées à un article du BOQ avec vos règles."
                            : unclassified + " quantité(s) du bâtiment d'essai sans article avec vos règles (à voir dans les règles de rattachement).");
                    }
                    catch (BoqConfigurationException) { result.Notes.Add("BOQ non calculé : configuration de l'installation invalide."); }
                }
            }
            catch (Exception ex)
            {
                BoqLog.Error("Auto-contrôle : « " + b.Name + " »", ex);
                result.NotRun = "erreur pendant le contrôle (" + ex.GetType().Name + " : " + ex.Message + ").";
            }
            finally
            {
                try { built?.Document?.Close(false); }
                catch (Exception ex) { BoqLog.Error("Auto-contrôle : fermeture du projet d'essai", ex); }
                result.Seconds = watch.Elapsed.TotalSeconds;
            }
            return result;
        }

        /// <summary>Projet ouvert, LECTURE SEULE : deux analyses identiques ? recoupement, ratios, charte.</summary>
        private static List<SelfCheckProjectItem> ProjectChecks(UIDocument uidoc)
        {
            var items = new List<SelfCheckProjectItem>();
            var fr = CultureInfo.GetCultureInfo("fr-FR");
            var first = AnalysisService.Run(uidoc, new AnalysisScope(), null, NoProgress.Instance);
            if (first.Failure != null)
            {
                items.Add(new SelfCheckProjectItem { Subject = "Analyse du projet", Value = "—", Status = ModelSelfCheck.Gap, Advice = first.Failure });
                return items;
            }
            var second = AnalysisService.Run(uidoc, new AnalysisScope(), null, NoProgress.Instance);
            RunComparisonReport cmp = RunComparer.Compare(first.Quantities.ToList(), second.Quantities.ToList());
            items.Add(new SelfCheckProjectItem
            {
                Subject = "Deux analyses de suite donnent le même métré",
                Value = cmp.Identical ? "empreinte " + QuantityFingerprint.Short(cmp.FingerprintA) : cmp.Differences.Count + " différence(s)",
                Status = cmp.Identical ? ModelSelfCheck.Ok : ModelSelfCheck.Gap,
                Advice = cmp.Identical
                    ? first.Quantities.Count + " quantités, analysées en " + first.Duration.TotalSeconds.ToString("0.0", fr) + " s puis " + second.Duration.TotalSeconds.ToString("0.0", fr) + " s."
                    : "Le métré change d'une analyse à l'autre : envoyez ce rapport et le fichier d'Autotest au support. Exemple : " +
                      string.Join(" ; ", cmp.Differences.Take(3).Select(d => d.Description + " (" + d.Nature + ")"))
            });

            if (first.Boq != null)
            {
                var cross = CrossCheck.Build(first.Boq, first.RevitTotals);
                var crossBad = cross.Where(c => c.IsWarning).ToList();
                items.Add(new SelfCheckProjectItem
                {
                    Subject = "Recoupement des totaux avec Revit",
                    Value = (cross.Count - crossBad.Count) + " / " + cross.Count + " conformes ou expliqués",
                    Status = crossBad.Count == 0 ? ModelSelfCheck.Ok : ModelSelfCheck.Check,
                    Advice = crossBad.Count == 0 ? "Volumes, surfaces et nombres retrouvés dans Revit (ou écart expliqué)."
                        : "À regarder : " + string.Join(" ; ", crossBad.Take(4).Select(c => c.Subject + " — " + c.Explanation))
                });
                var plaus = PlausibilityChecks.Build(first.Boq);
                var plausBad = plaus.Where(p => p.IsWarning).ToList();
                items.Add(new SelfCheckProjectItem
                {
                    Subject = "Ratios du chantier dans les fourchettes usuelles",
                    Value = (plaus.Count(p => p.Status != PlausibilityChecks.Info) - plausBad.Count) + " / " + plaus.Count(p => p.Status != PlausibilityChecks.Info),
                    Status = plausBad.Count == 0 ? ModelSelfCheck.Ok : ModelSelfCheck.Check,
                    Advice = plausBad.Count == 0 ? "Armatures, coffrage, fouilles, prix : rien d'inhabituel."
                        : "À regarder : " + string.Join(" ; ", plausBad.Take(4).Select(p => p.Subject + " (" + p.Value + ")"))
                });
            }
            var charter = DanCI.BOQ.Core.Audit.ModelCharter.Check(first.Quantities, first.Audit, first.LevelElevations);
            items.Add(new SelfCheckProjectItem
            {
                Subject = "Charte de modélisation",
                Value = charter.Score + " / 100",
                Status = charter.Score >= 85 ? ModelSelfCheck.Ok : ModelSelfCheck.Check,
                Advice = charter.Verdict + (charter.Failed + charter.Warnings > 0 ? " — détail dans l'onglet Audit de la maquette." : ".")
            });
            int errors = first.Audit?.ErrorCount ?? 0;
            items.Add(new SelfCheckProjectItem
            {
                Subject = "Erreurs de l'audit",
                Value = errors.ToString(fr),
                Status = errors == 0 ? ModelSelfCheck.Ok : ModelSelfCheck.Check,
                Advice = errors == 0 ? "Aucune erreur bloquante." : "Voir l'onglet Audit de la maquette avant de remettre le devis."
            });
            return items;
        }
    }
}

using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Autodesk.Revit.DB;
using Autodesk.Revit.DB.Architecture;
using DanCI.BimDoctor.Core;
using DanCI.BOQ.Core.Extraction;

namespace DanCI.BimDoctor.Addin.Revit
{
    /// <summary>
    /// Lit la maquette pour BIM Doctor. LECTURE SEULE : aucune transaction. Chaque partie est lue separement :
    /// si l'une echoue, elle est notee dans le rapport (Notes) et le controle correspondant devient « non disponible ».
    /// </summary>
    internal static class FactCollector
    {
        private const int MaxRefs = 2000;

        public static ModelFacts Read(Document doc, IProgressSink progress)
        {
            progress = progress ?? NoProgress.Instance;
            var f = new ModelFacts
            {
                ModelName = doc.Title,
                ModelPath = doc.PathName,
                CollectedAt = DateTime.Now,
                RevitVersion = doc.Application.VersionNumber,
                IsWorkshared = doc.IsWorkshared
            };
            var steps = new (string Label, Action Run)[]
            {
                ("Fichier", () => File(doc, f)),
                ("Éléments", () => Elements(doc, f)),
                ("Avertissements", () => Warnings(doc, f)),
                ("Familles", () => Families(doc, f)),
                ("Imports DAO et liens", () => CadAndLinks(doc, f)),
                ("Vues et feuilles", () => Views(doc, f)),
                ("Pièces", () => Rooms(doc, f)),
                ("Niveaux et quadrillages", () => Datums(doc, f)),
                ("Groupes", () => Groups(doc, f)),
                ("Sous-projets", () => Worksets(doc, f)),
                ("Éléments purgeables", () => Purgeable(doc, f)),
                ("Informations du projet", () => ProjectInfo(doc, f))
            };
            for (int i = 0; i < steps.Length; i++)
            {
                progress.Cancellation.ThrowIfCancellationRequested();
                progress.Report(steps[i].Label, i, steps.Length);
                try
                {
                    steps[i].Run();
                }
                catch (OperationCanceledException)
                {
                    throw;
                }
                catch (Exception ex)
                {
                    f.Notes.Add(steps[i].Label + " : lecture impossible (" + ex.Message + ").");
                    Host.Log.Warn("Lecture « " + steps[i].Label + " » : " + ex);
                }
            }
            progress.Report("Terminé", steps.Length, steps.Length);
            return f;
        }

        // ------------------------------------------------------------------ utilitaires

        private static ElementFact Ref(Document doc, Element e)
        {
            if (e == null) return null;
            string label = e.Category?.Name ?? e.GetType().Name;
            try
            {
                Element type = doc.GetElement(e.GetTypeId());
                if (type is FamilySymbol fs) label += " : " + fs.FamilyName + " : " + fs.Name;
                else if (type != null) label += " : " + type.Name;
                else if (!string.IsNullOrWhiteSpace(e.Name)) label += " : " + e.Name;
                if (e.LevelId != null && e.LevelId != ElementId.InvalidElementId)
                {
                    Element level = doc.GetElement(e.LevelId);
                    if (level != null) label += " (" + level.Name + ")";
                }
            }
            catch (Exception) { }
            return new ElementFact(e.Id.Value, e.UniqueId, label);
        }

        private static ElementFact Ref(Document doc, ElementId id) => id == null || id == ElementId.InvalidElementId ? null : Ref(doc, doc.GetElement(id)) ?? new ElementFact(id.Value, null, "#" + id.Value);

        private static string Bic(Element e)
        {
            try { return e.Category?.BuiltInCategory.ToString(); }
            catch (Exception) { return null; }
        }

        /// <summary>Elements de modele : instances placees d'une categorie de modele, hors vues, liens et imports.</summary>
        private static IEnumerable<Element> ModelElements(Document doc) =>
            new FilteredElementCollector(doc).WhereElementIsNotElementType().WhereElementIsViewIndependent()
                .Where(e => e.Category != null && e.Category.CategoryType == CategoryType.Model && !(e is View) && !(e is RevitLinkInstance) && !(e is ImportInstance)
                            && e.Category.BuiltInCategory != BuiltInCategory.OST_Cameras && e.Category.BuiltInCategory != BuiltInCategory.OST_SketchLines);

        // ------------------------------------------------------------------ lectures

        private static void File(Document doc, ModelFacts f)
        {
            string path = doc.PathName;
            if (!string.IsNullOrWhiteSpace(path) && Path.IsPathRooted(path) && System.IO.File.Exists(path))
                f.FileSizeBytes = new FileInfo(path).Length;
        }

        private static void Elements(Document doc, ModelFacts f)
        {
            int n = 0;
            foreach (Element e in ModelElements(doc))
            {
                n++;
                string bic = Bic(e) ?? e.Category.Name;
                f.CountByCategory[bic] = f.CountByCategory.TryGetValue(bic, out int c) ? c + 1 : 1;
                if (bic == "OST_GenericModel" && f.GenericModels.Count < MaxRefs) f.GenericModels.Add(Ref(doc, e));
            }
            f.ElementCount = n;
        }

        private static void Warnings(Document doc, ModelFacts f)
        {
            foreach (FailureMessage m in doc.GetWarnings())
            {
                var w = new WarningFact { Description = m.GetDescriptionText(), IsError = m.GetSeverity() == FailureSeverity.Error };
                foreach (ElementId id in m.GetFailingElements().Concat(m.GetAdditionalElements()).Distinct())
                {
                    ElementFact r = Ref(doc, id);
                    if (r != null) w.Elements.Add(r);
                }
                f.Warnings.Add(w);
            }
        }

        private static void Families(Document doc, ModelFacts f)
        {
            // Usage d'une famille : tout element (instance, etiquette, cartouche...) dont le type est un de ses types.
            var used = new Dictionary<long, List<Element>>();
            foreach (Element e in new FilteredElementCollector(doc).WhereElementIsNotElementType())
            {
                ElementId typeId = e.GetTypeId();
                if (typeId == null || typeId == ElementId.InvalidElementId) continue;
                if (!(doc.GetElement(typeId) is FamilySymbol fs)) continue;
                long fam = fs.Family?.Id.Value ?? -1;
                if (!used.TryGetValue(fam, out List<Element> list)) used[fam] = list = new List<Element>();
                list.Add(e);
            }
            foreach (Family fam in new FilteredElementCollector(doc).OfClass(typeof(Family)).Cast<Family>())
            {
                BuiltInCategory bic = BuiltInCategory.INVALID;
                try { bic = fam.FamilyCategory?.BuiltInCategory ?? BuiltInCategory.INVALID; } catch (Exception) { }
                // Profils : utilises par les murs, meneaux, balustrades sans instance propre ; jamais comptes inutilises.
                if (bic == BuiltInCategory.OST_ProfileFamilies) continue;
                used.TryGetValue(fam.Id.Value, out List<Element> inst);
                var ff = new FamilyFact { Name = fam.Name, Category = fam.FamilyCategory?.Name, InPlace = fam.IsInPlace, Instances = inst?.Count ?? 0 };
                if (fam.IsInPlace && inst != null) ff.Elements.AddRange(inst.Take(MaxRefs).Select(e => Ref(doc, e)));
                f.Families.Add(ff);
            }
        }

        private static void CadAndLinks(Document doc, ModelFacts f)
        {
            foreach (ImportInstance i in new FilteredElementCollector(doc).OfClass(typeof(ImportInstance)).Cast<ImportInstance>())
            {
                string owner = null;
                if (i.ViewSpecific && i.OwnerViewId != ElementId.InvalidElementId) owner = doc.GetElement(i.OwnerViewId)?.Name ?? "?";
                f.CadFiles.Add(new CadFact { Element = Ref(doc, i), Name = i.Category?.Name ?? i.Name, IsLinked = i.IsLinked, OwnerView = owner, Pinned = i.Pinned });
            }
            var instances = new FilteredElementCollector(doc).OfClass(typeof(RevitLinkInstance)).Cast<RevitLinkInstance>().ToList();
            foreach (RevitLinkType t in new FilteredElementCollector(doc).OfClass(typeof(RevitLinkType)).Cast<RevitLinkType>())
            {
                // Liens imbriques (attaches a un autre lien) : geres dans la maquette d'origine.
                if (t.IsNestedLink) continue;
                var mine = instances.Where(x => x.GetTypeId() == t.Id).ToList();
                f.RevitLinks.Add(new LinkFact
                {
                    Name = t.Name,
                    Loaded = RevitLinkType.IsLoaded(doc, t.Id),
                    Instances = mine.Select(x => Ref(doc, x)).ToList(),
                    UnpinnedInstances = mine.Count(x => !x.Pinned)
                });
            }
        }

        private static ViewKind Kind(View v)
        {
            switch (v.ViewType)
            {
                case ViewType.FloorPlan:
                case ViewType.EngineeringPlan:
                case ViewType.AreaPlan:
                    return ViewKind.Plan;
                case ViewType.CeilingPlan:
                    return ViewKind.Ceiling;
                case ViewType.Section:
                case ViewType.Detail:
                    return ViewKind.Section;
                case ViewType.Elevation:
                    return ViewKind.Elevation;
                case ViewType.ThreeD:
                    return ViewKind.ThreeD;
                case ViewType.DraftingView:
                    return ViewKind.Drafting;
                case ViewType.Legend:
                    return ViewKind.Legend;
                case ViewType.Schedule:
                case ViewType.ColumnSchedule:
                case ViewType.PanelSchedule:
                    return ViewKind.Schedule;
                default:
                    return ViewKind.Other;
            }
        }

        private static void Views(Document doc, ModelFacts f)
        {
            var sheets = new FilteredElementCollector(doc).OfClass(typeof(ViewSheet)).Cast<ViewSheet>().Where(s => !s.IsPlaceholder).ToList();
            var onSheet = new HashSet<long>();
            foreach (ViewSheet s in sheets)
            {
                ICollection<ElementId> placed = s.GetAllPlacedViews();
                foreach (ElementId id in placed) onSheet.Add(id.Value);
                f.Sheets.Add(new SheetFact { Element = Ref(doc, s), Number = s.SheetNumber, Name = s.Name, Views = placed.Count });
            }
            foreach (ScheduleSheetInstance ssi in new FilteredElementCollector(doc).OfClass(typeof(ScheduleSheetInstance)).Cast<ScheduleSheetInstance>())
                onSheet.Add(ssi.ScheduleId.Value);
            foreach (View v in new FilteredElementCollector(doc).OfClass(typeof(View)).Cast<View>())
            {
                if (v is ViewSheet || v.ViewType == ViewType.Internal || v.ViewType == ViewType.ProjectBrowser || v.ViewType == ViewType.SystemBrowser) continue;
                if (v is ViewSchedule vs && (vs.IsTitleblockRevisionSchedule || vs.IsInternalKeynoteSchedule)) continue;
                f.Views.Add(new ViewFact
                {
                    Element = new ElementFact(v.Id.Value, v.UniqueId, v.ViewType + " : " + v.Name),
                    Name = v.Name,
                    Kind = Kind(v),
                    IsTemplate = v.IsTemplate,
                    HasTemplate = v.ViewTemplateId != null && v.ViewTemplateId != ElementId.InvalidElementId,
                    OnSheet = onSheet.Contains(v.Id.Value)
                });
            }
        }

        private static void Rooms(Document doc, ModelFacts f)
        {
            foreach (Room r in new FilteredElementCollector(doc).OfCategory(BuiltInCategory.OST_Rooms).WhereElementIsNotElementType().OfType<Room>())
            {
                f.Rooms.Add(new RoomFact
                {
                    Element = new ElementFact(r.Id.Value, r.UniqueId, "Pièce " + r.Number + " " + r.Name),
                    Number = r.Number,
                    Name = r.Name,
                    Level = r.Level?.Name,
                    Placed = r.Location != null,
                    AreaM2 = UnitUtils.ConvertFromInternalUnits(r.Area, UnitTypeId.SquareMeters)
                });
            }
        }

        private static void Datums(Document doc, ModelFacts f)
        {
            foreach (Level l in new FilteredElementCollector(doc).OfClass(typeof(Level)).Cast<Level>())
                f.Levels.Add(new DatumFact
                {
                    Element = new ElementFact(l.Id.Value, l.UniqueId, "Niveau : " + l.Name),
                    Name = l.Name,
                    ElevationM = Math.Round(UnitUtils.ConvertFromInternalUnits(l.Elevation, UnitTypeId.Meters), 3),
                    Pinned = l.Pinned
                });
            foreach (Grid g in new FilteredElementCollector(doc).OfClass(typeof(Grid)).Cast<Grid>())
                f.Grids.Add(new DatumFact { Element = new ElementFact(g.Id.Value, g.UniqueId, "Quadrillage : " + g.Name), Name = g.Name, Pinned = g.Pinned });
        }

        private static void Groups(Document doc, ModelFacts f)
        {
            var counts = new FilteredElementCollector(doc).OfClass(typeof(Group)).Cast<Group>()
                .GroupBy(g => g.GroupType?.Id.Value ?? -1).ToDictionary(g => g.Key, g => g.Count());
            foreach (GroupType t in new FilteredElementCollector(doc).OfClass(typeof(GroupType)).Cast<GroupType>())
            {
                bool detail = false;
                try { detail = t.Category?.BuiltInCategory == BuiltInCategory.OST_IOSDetailGroups || t.Category?.BuiltInCategory == BuiltInCategory.OST_IOSAttachedDetailGroups; }
                catch (Exception) { }
                counts.TryGetValue(t.Id.Value, out int n);
                f.GroupTypes.Add(new GroupFact { Name = t.Name, IsDetail = detail, Instances = n, Type = new ElementFact(t.Id.Value, t.UniqueId, "Groupe : " + t.Name) });
            }
            f.DesignOptions = new FilteredElementCollector(doc).OfClass(typeof(DesignOption)).GetElementCount();
        }

        private static void Worksets(Document doc, ModelFacts f)
        {
            if (!doc.IsWorkshared) return;
            var byId = new FilteredWorksetCollector(doc).OfKind(WorksetKind.UserWorkset).ToWorksets().ToDictionary(w => w.Id.IntegerValue, w => new WorksetFact { Name = w.Name });
            foreach (Element e in ModelElements(doc))
                if (byId.TryGetValue(e.WorksetId.IntegerValue, out WorksetFact w)) w.Elements++;
            f.Worksets.AddRange(byId.Values.OrderBy(w => w.Name));
        }

        private static void Purgeable(Document doc, ModelFacts f)
        {
            // API Revit 2024+ : elements que « Purger les elements non utilises » proposerait (premiere passe).
            f.PurgeableCount = doc.GetUnusedElements(new HashSet<ElementId>()).Count;
        }

        private static void ProjectInfo(Document doc, ModelFacts f)
        {
            ProjectInfo p = doc.ProjectInformation;
            if (p == null) return;
            f.ProjectInfo["name"] = p.Name;
            f.ProjectInfo["number"] = p.Number;
            f.ProjectInfo["client"] = p.ClientName;
            f.ProjectInfo["address"] = p.Address;
            f.ProjectInfo["status"] = p.Status;
            f.ProjectInfo["issue_date"] = p.IssueDate;
        }
    }
}

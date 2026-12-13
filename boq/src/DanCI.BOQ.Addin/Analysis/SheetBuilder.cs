using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using Autodesk.Revit.DB;
using DanCI.BOQ.Core.Sheets;
using CoreProjectInfo = DanCI.BOQ.Core.Model.ProjectInfo;

namespace DanCI.BOQ.Addin.Analysis
{
    /// <summary>Compte rendu de la mise en feuille.</summary>
    internal sealed class SheetBuildOutcome
    {
        public List<string> Sheets { get; } = new List<string>();
        public List<string> Problems { get; } = new List<string>();
        public List<string> Missing { get; } = new List<string>();
        public ElementId FirstSheet { get; set; } = ElementId.InvalidElementId;
        public int Updated { get; set; }
    }

    /// <summary>
    /// 0.247.0 : mise en feuille des vues avec le cartouche DanCI.
    /// MODIFIE le modele, sans toucher aux vues existantes : DanCI place des COPIES « DanCI — … » des plans d'etage,
    /// coupes et elevations (cadrage et echelle reglés sur la copie seulement), cree au besoin deux coupes et une vue 3D,
    /// cree les feuilles (sans famille de cartouche) et y dessine cadre, cartouche (lignes et textes) et logos.
    /// Une seule annulation (Ctrl+Z). Les feuilles et vues qui ne sont pas a DanCI ne sont jamais modifiees.
    /// </summary>
    internal static class SheetBuilder
    {
        public const string Prefix = "DanCI — ";
        public const string View3DName = Prefix + "Vue 3D";
        private const string StylePaper = "DanCI feuille";
        private const string TextPrefix = "DanCI cartouche ", LogoPrefix = "DanCI logo ", FillPrefix = "DanCI feuille ";
        private const double Mm = 1.0 / 304.8;

        // ------------------------------------------------------------------ Creation
        public static SheetBuildOutcome Create(Document doc, SheetOptions options, CoreProjectInfo info)
        {
            var outcome = new SheetBuildOutcome();
            options = options ?? new SheetOptions();
            using (var t = new Transaction(doc, "DanCI BOQ — Mise en feuille"))
            {
                t.Start();
                try
                {
                    List<(View View, SheetViewKind Kind, double Order)> views = PrepareViews(doc, options, outcome);
                    if (views.Count == 0)
                    {
                        if (outcome.Problems.Count == 0) outcome.Problems.Add("Aucune vue à mettre en feuille (cochez au moins une famille de vues).");
                        t.RollBack();
                        return outcome;
                    }

                    // Mesure de chaque vue sur une feuille provisoire (taille reelle de ce qu'elle montre, annotations comprises).
                    var inputs = new List<SheetViewInput>();
                    var byKey = new Dictionary<string, View>();
                    ViewSheet probe = ViewSheet.Create(doc, ElementId.InvalidElementId);
                    foreach (var v in views)
                    {
                        string key = v.View.Id.ToString();
                        byKey[key] = v.View;
                        var input = new SheetViewInput { Key = key, Name = v.View.Name.StartsWith(Prefix, StringComparison.Ordinal) ? v.View.Name.Substring(Prefix.Length) : v.View.Name, Kind = v.Kind, Order = v.Order };
                        if (Viewport.CanAddViewToSheet(doc, probe.Id, v.View.Id))
                        {
                            Viewport vp = Viewport.Create(doc, probe.Id, v.View.Id, XYZ.Zero);
                            doc.Regenerate();
                            Outline o = vp.GetBoxOutline();
                            double scale = Math.Max(1, v.View.Scale);
                            input.WidthMm = (o.MaximumPoint.X - o.MinimumPoint.X) / Mm * scale;
                            input.HeightMm = (o.MaximumPoint.Y - o.MinimumPoint.Y) / Mm * scale;
                            doc.Delete(vp.Id);
                        }
                        inputs.Add(input);
                    }
                    doc.Delete(probe.Id);

                    IEnumerable<string> taken = new FilteredElementCollector(doc).OfClass(typeof(ViewSheet)).Cast<ViewSheet>().Select(s => s.SheetNumber);
                    SheetPlan plan = SheetPlanner.Plan(inputs, options, taken);
                    outcome.Problems.AddRange(plan.Problems);
                    var styles = new Styles(doc);
                    var logos = new Dictionary<string, ElementId>();
                    foreach (PlannedSheet ps in plan.Sheets)
                    {
                        ViewSheet sheet = ViewSheet.Create(doc, ElementId.InvalidElementId);
                        sheet.SheetNumber = ps.Number;
                        sheet.Name = ps.Name;
                        foreach (ViewPlacement p in ps.Views)
                        {
                            View view = byKey[p.View.Key];
                            SetScale(view, ps.Scale, outcome);
                            Viewport.Create(doc, sheet.Id, view.Id, new XYZ(p.CenterXMm * Mm, p.CenterYMm * Mm, 0));
                        }
                        SheetDrawing drawing = SheetDesign.Build(info, ps.Number, ps.Name, ps.ScaleText, plan.Format, options.Model, DateTime.Today);
                        Collect(outcome, drawing);
                        Draw(doc, sheet, drawing, styles, logos, outcome);
                        if (outcome.FirstSheet == ElementId.InvalidElementId) outcome.FirstSheet = sheet.Id;
                        outcome.Sheets.Add(ps.Number + " — " + ps.Name + " (" + ps.ScaleText + ", " + plan.Format.Name + ", " + ps.Views.Count + " vue(s))");
                    }
                    if (plan.Sheets.Count == 0) { t.RollBack(); return outcome; }
                    t.Commit();
                }
                catch (Exception ex)
                {
                    if (t.HasStarted() && !t.HasEnded()) t.RollBack();
                    outcome.Sheets.Clear();
                    outcome.FirstSheet = ElementId.InvalidElementId;
                    outcome.Problems.Add("Mise en feuille annulée : " + ex.Message);
                }
            }
            return outcome;
        }

        /// <summary>Redessine le cartouche de toutes les feuilles DanCI avec les fiches et l'identite actuelles.</summary>
        public static SheetBuildOutcome UpdateTitleBlocks(Document doc, CoreProjectInfo info, SheetModel model)
        {
            var outcome = new SheetBuildOutcome();
            List<ViewSheet> sheets = DanciSheets(doc);
            if (sheets.Count == 0)
            {
                outcome.Problems.Add("Aucune feuille DanCI dans ce projet : créez d'abord les feuilles.");
                return outcome;
            }
            using (var t = new Transaction(doc, "DanCI BOQ — Cartouches"))
            {
                t.Start();
                try
                {
                    // Les logos sont recharges : anciens types DanCI supprimes (leurs images disparaissent avec eux).
                    ICollection<ElementId> oldLogos = new FilteredElementCollector(doc).OfClass(typeof(ImageType))
                        .Where(x => x.Name.StartsWith(LogoPrefix, StringComparison.Ordinal)).Select(x => x.Id).ToList();
                    if (oldLogos.Count > 0) doc.Delete(oldLogos);
                    var styles = new Styles(doc);
                    var logos = new Dictionary<string, ElementId>();
                    foreach (ViewSheet sheet in sheets)
                    {
                        PaperFormat format = FormatOf(doc, sheet);
                        ClearDrawing(doc, sheet);
                        Rearrange(doc, sheet, format, outcome);
                        var scales = sheet.GetAllPlacedViews().Select(id => doc.GetElement(id) as View).Where(v => v != null).Select(v => v.Scale).Distinct().ToList();
                        string scaleText = scales.Count == 1 ? "1:" + scales[0].ToString(CultureInfo.InvariantCulture) : scales.Count == 0 ? string.Empty : "Diverses";
                        SheetDrawing drawing = SheetDesign.Build(info, sheet.SheetNumber, sheet.Name, scaleText, format, model, DateTime.Today);
                        Collect(outcome, drawing);
                        Draw(doc, sheet, drawing, styles, logos, outcome);
                        outcome.Updated++;
                        outcome.Sheets.Add(sheet.SheetNumber + " — " + sheet.Name);
                    }
                    t.Commit();
                }
                catch (Exception ex)
                {
                    if (t.HasStarted() && !t.HasEnded()) t.RollBack();
                    outcome.Updated = 0;
                    outcome.Sheets.Clear();
                    outcome.Problems.Add("Mise à jour annulée : " + ex.Message);
                }
            }
            return outcome;
        }

        /// <summary>Feuilles portant des vues DanCI (copies « DanCI — … ») ou un cadre DanCI.</summary>
        public static List<ViewSheet> DanciSheets(Document doc) =>
            new FilteredElementCollector(doc).OfClass(typeof(ViewSheet)).Cast<ViewSheet>()
                .Where(s => !s.IsPlaceholder && (s.GetAllPlacedViews().Any(id => (doc.GetElement(id) as View)?.Name.StartsWith(Prefix, StringComparison.Ordinal) == true)
                                                 || DanciCurves(doc, s).Any()))
                .OrderBy(s => s.SheetNumber, StringComparer.OrdinalIgnoreCase).ToList();

        // ------------------------------------------------------------------ Vues
        private static List<(View, SheetViewKind, double)> PrepareViews(Document doc, SheetOptions o, SheetBuildOutcome outcome)
        {
            var result = new List<(View, SheetViewKind, double)>();
            List<View> all = new FilteredElementCollector(doc).OfClass(typeof(View)).Cast<View>().Where(v => !v.IsTemplate).ToList();
            var names = new HashSet<string>(all.Select(v => v.Name), StringComparer.OrdinalIgnoreCase);
            var onSheet = new HashSet<ElementId>(new FilteredElementCollector(doc).OfClass(typeof(Viewport)).Cast<Viewport>().Select(v => v.ViewId));

            void Copies(IEnumerable<View> sources, SheetViewKind kind, Func<View, double> order, bool crop)
            {
                foreach (View src in sources)
                {
                    string name = Prefix + src.Name;
                    View existing = all.FirstOrDefault(v => v.Name == name && v.ViewType == src.ViewType);
                    if (existing != null && onSheet.Contains(existing.Id)) { outcome.Problems.Add("« " + src.Name + " » est déjà sur une feuille DanCI (copie « " + name + " »)."); continue; }
                    View copy = existing;
                    if (copy == null)
                    {
                        if (!src.CanViewBeDuplicated(ViewDuplicateOption.WithDetailing)) { outcome.Problems.Add("« " + src.Name + " » ne peut pas être copiée."); continue; }
                        copy = doc.GetElement(src.Duplicate(ViewDuplicateOption.WithDetailing)) as View;
                        if (copy == null) continue;
                        copy.Name = Unique(name, names);
                        if (crop)
                        {
                            try { CropToBuilding(doc, copy); }
                            catch (Autodesk.Revit.Exceptions.ApplicationException ex) { outcome.Problems.Add("« " + copy.Name + " » : cadrage automatique refusé (" + ex.Message + "), cadrage de la vue d'origine gardé."); }
                        }
                    }
                    result.Add((copy, kind, order(src)));
                }
            }

            bool Mine(View v) => v.Name.StartsWith(Prefix, StringComparison.Ordinal);
            if (o.Plans)
                Copies(all.OfType<ViewPlan>().Where(v => v.ViewType == ViewType.FloorPlan && v.GenLevel != null && v.CanBePrinted && !Mine(v)),
                       SheetViewKind.Plan, v => ((ViewPlan)v).GenLevel.Elevation, true);
            if (o.Sections)
            {
                List<View> sections = all.OfType<ViewSection>().Where(v => v.ViewType == ViewType.Section && v.CanBePrinted && !Mine(v)).Cast<View>().ToList();
                Copies(sections, SheetViewKind.Section, v => 0, false);
                bool anyDanciSection = all.OfType<ViewSection>().Any(v => v.ViewType == ViewType.Section && Mine(v));
                if (sections.Count == 0 && !anyDanciSection && o.CreateSections)
                    foreach (View s in CreateSections(doc, names, outcome)) result.Add((s, SheetViewKind.Section, 0));
                else if (sections.Count == 0 && !anyDanciSection)
                    outcome.Problems.Add("Le projet n'a aucune coupe (cochez « Créer 2 coupes » pour que DanCI les crée).");
            }
            if (o.Elevations)
                Copies(all.OfType<ViewSection>().Where(v => v.ViewType == ViewType.Elevation && v.CanBePrinted && !Mine(v)), SheetViewKind.Elevation, v => 0, false);
            if (o.View3D)
            {
                View3D v3 = all.OfType<View3D>().FirstOrDefault(v => v.Name == View3DName);
                if (v3 != null && onSheet.Contains(v3.Id)) outcome.Problems.Add("La vue 3D DanCI est déjà sur une feuille.");
                else
                {
                    if (v3 == null)
                    {
                        ViewFamilyType t3 = new FilteredElementCollector(doc).OfClass(typeof(ViewFamilyType)).Cast<ViewFamilyType>().FirstOrDefault(x => x.ViewFamily == ViewFamily.ThreeDimensional);
                        if (t3 == null) outcome.Problems.Add("Pas de type de vue 3D dans le projet : vue 3D non créée.");
                        else
                        {
                            v3 = View3D.CreateIsometric(doc, t3.Id);
                            v3.Name = Unique(View3DName, names);
                            try { v3.DisplayStyle = DisplayStyle.ShadingWithEdges; } catch (Exception) { /* style laisse par defaut */ }
                            try { v3.DetailLevel = ViewDetailLevel.Medium; } catch (Exception) { }
                        }
                    }
                    if (v3 != null) result.Add((v3, SheetViewKind.ThreeD, 0));
                }
            }
            return result;
        }

        private static string Unique(string name, HashSet<string> names)
        {
            string n = name;
            for (int i = 2; names.Contains(n); i++) n = name + " (" + i + ")";
            names.Add(n);
            return n;
        }

        private static readonly BuiltInCategory[] BuildingCategories =
        {
            BuiltInCategory.OST_Walls, BuiltInCategory.OST_Floors, BuiltInCategory.OST_Roofs, BuiltInCategory.OST_Columns,
            BuiltInCategory.OST_StructuralColumns, BuiltInCategory.OST_StructuralFraming, BuiltInCategory.OST_Doors,
            BuiltInCategory.OST_Windows, BuiltInCategory.OST_Stairs
        };

        private static BoundingBoxXYZ Extents(Document doc, ElementId viewId)
        {
            FilteredElementCollector c = viewId == null ? new FilteredElementCollector(doc) : new FilteredElementCollector(doc, viewId);
            List<BoundingBoxXYZ> boxes = c.WherePasses(new ElementMulticategoryFilter(BuildingCategories)).WhereElementIsNotElementType()
                .Select(e => e.get_BoundingBox(null)).Where(b => b != null).ToList();
            if (boxes.Count == 0) return null;
            return new BoundingBoxXYZ
            {
                Min = new XYZ(boxes.Min(b => b.Min.X), boxes.Min(b => b.Min.Y), boxes.Min(b => b.Min.Z)),
                Max = new XYZ(boxes.Max(b => b.Max.X), boxes.Max(b => b.Max.Y), boxes.Max(b => b.Max.Z))
            };
        }

        /// <summary>Cadre la copie d'un plan sur le batiment (+ 1,5 m pour les cotes et etiquettes). La vue d'origine n'est pas touchee.</summary>
        private static void CropToBuilding(Document doc, View view)
        {
            BoundingBoxXYZ ext = Extents(doc, view.Id);
            if (ext == null) return;
            BoundingBoxXYZ crop = view.CropBox;
            Transform inv = crop.Transform.Inverse;
            var pts = new List<XYZ>();
            foreach (double x in new[] { ext.Min.X, ext.Max.X })
                foreach (double y in new[] { ext.Min.Y, ext.Max.Y })
                    foreach (double z in new[] { ext.Min.Z, ext.Max.Z })
                        pts.Add(inv.OfPoint(new XYZ(x, y, z)));
            double m = 1500 * Mm;
            view.CropBox = new BoundingBoxXYZ
            {
                Transform = crop.Transform,
                Min = new XYZ(pts.Min(p => p.X) - m, pts.Min(p => p.Y) - m, crop.Min.Z),
                Max = new XYZ(pts.Max(p => p.X) + m, pts.Max(p => p.Y) + m, crop.Max.Z)
            };
            view.CropBoxActive = true;
            view.CropBoxVisible = false;
        }

        /// <summary>Deux coupes par le milieu du batiment : longitudinale (grand cote) et transversale.</summary>
        private static List<View> CreateSections(Document doc, HashSet<string> names, SheetBuildOutcome outcome)
        {
            var created = new List<View>();
            ViewFamilyType type = new FilteredElementCollector(doc).OfClass(typeof(ViewFamilyType)).Cast<ViewFamilyType>().FirstOrDefault(x => x.ViewFamily == ViewFamily.Section);
            BoundingBoxXYZ ext = Extents(doc, null);
            if (type == null || ext == null)
            {
                outcome.Problems.Add(type == null ? "Pas de type de coupe dans le projet : coupes non créées." : "Aucun mur, dalle ni toiture : coupes non créées.");
                return created;
            }
            XYZ c = (ext.Min + ext.Max) / 2;
            double dx = ext.Max.X - ext.Min.X, dy = ext.Max.Y - ext.Min.Y, m = 2000 * Mm;
            bool alongX = dx >= dy;
            foreach (bool longitudinal in new[] { true, false })
            {
                bool x = longitudinal ? alongX : !alongX;
                XYZ dir = x ? XYZ.BasisX : XYZ.BasisY;
                var tr = Transform.Identity;
                tr.Origin = new XYZ(c.X, c.Y, 0);
                tr.BasisX = dir;
                tr.BasisY = XYZ.BasisZ;
                tr.BasisZ = dir.CrossProduct(XYZ.BasisZ);     // la coupe regarde vers −BasisZ
                double half = (x ? dx : dy) / 2, depth = (x ? dy : dx) / 2;
                var box = new BoundingBoxXYZ
                {
                    Transform = tr,
                    Min = new XYZ(-half - m, ext.Min.Z - m, -depth - m),
                    Max = new XYZ(half + m, ext.Max.Z + m, 0)
                };
                ViewSection s = ViewSection.CreateSection(doc, type.Id, box);
                s.Name = Unique(Prefix + (longitudinal ? "Coupe longitudinale A-A" : "Coupe transversale B-B"), names);
                created.Add(s);
            }
            return created;
        }

        private static void SetScale(View view, int scale, SheetBuildOutcome outcome)
        {
            if (view.Scale == scale) return;
            Parameter p = view.get_Parameter(BuiltInParameter.VIEW_SCALE_PULLDOWN_METRIC) ?? view.get_Parameter(BuiltInParameter.VIEW_SCALE);
            if (p != null && p.IsReadOnly && view.ViewTemplateId != ElementId.InvalidElementId)
            {
                // Echelle imposee par le gabarit : on le retire de la COPIE DanCI seulement.
                view.ViewTemplateId = ElementId.InvalidElementId;
                outcome.Problems.Add("« " + view.Name + " » : gabarit de vue retiré de la copie DanCI pour régler l'échelle.");
            }
            try { view.Scale = scale; }
            catch (Exception ex) { outcome.Problems.Add("« " + view.Name + " » : échelle 1:" + scale + " refusée par Revit (" + ex.Message + ")."); }
        }

        // ------------------------------------------------------------------ Dessin de la feuille
        private static void Collect(SheetBuildOutcome outcome, SheetDrawing drawing)
        {
            foreach (string m in drawing.Missing) if (!outcome.Missing.Contains(m)) outcome.Missing.Add(m);
            if (drawing.Dropped.Count > 0) Note(outcome, "Format " + drawing.Format.Name + " : bloc(s) du cartouche omis faute de place : " + string.Join(", ", drawing.Dropped) + " (prenez un format plus grand).");
        }

        /// <summary>Replace les vues d'une feuille DanCI dans la zone libre a gauche de la bande du cartouche (meme echelle).</summary>
        private static void Rearrange(Document doc, ViewSheet sheet, PaperFormat format, SheetBuildOutcome outcome)
        {
            List<Viewport> vps = new FilteredElementCollector(doc, sheet.Id).OfClass(typeof(Viewport)).Cast<Viewport>().ToList();
            if (vps.Count == 0) return;
            var views = vps.Select(v => doc.GetElement(v.ViewId) as View).ToList();
            if (views.Any(v => v == null) || views.Select(v => v.Scale).Distinct().Count() != 1) return;
            int scale = views[0].Scale;
            var inputs = new List<SheetViewInput>();
            for (int i = 0; i < vps.Count; i++)
            {
                Outline o = vps[i].GetBoxOutline();
                inputs.Add(new SheetViewInput { Key = vps[i].Id.ToString(), Name = views[i].Name, WidthMm = (o.MaximumPoint.X - o.MinimumPoint.X) / Mm * scale, HeightMm = (o.MaximumPoint.Y - o.MinimumPoint.Y) / Mm * scale });
            }
            List<List<ViewPlacement>> pages = SheetPlanner.Arrange(inputs, scale, format);
            if (pages.Count == 0) return;
            foreach (ViewPlacement p in pages[0])
            {
                Viewport vp = vps.First(v => v.Id.ToString() == p.View.Key);
                vp.SetBoxCenter(new XYZ(p.CenterXMm * Mm, p.CenterYMm * Mm, 0));
            }
            if (pages.Count > 1) Note(outcome, sheet.SheetNumber + " : toutes les vues ne tiennent plus à côté du cartouche ; certaines sont restées en place.");
        }

        private sealed class Styles
        {
            private readonly Document doc;
            private readonly TextNoteType textSource;
            private readonly FilledRegionType regionSource;
            private readonly FillPatternElement solid;
            private readonly Dictionary<string, ElementId> cache = new Dictionary<string, ElementId>();
            public ElementId InvisibleLines { get; }

            public Styles(Document d)
            {
                doc = d;
                textSource = d.GetElement(d.GetDefaultElementTypeId(ElementTypeGroup.TextNoteType)) as TextNoteType
                    ?? new FilteredElementCollector(d).OfClass(typeof(TextNoteType)).Cast<TextNoteType>().FirstOrDefault();
                regionSource = new FilteredElementCollector(d).OfClass(typeof(FilledRegionType)).Cast<FilledRegionType>().FirstOrDefault();
                solid = new FilteredElementCollector(d).OfClass(typeof(FillPatternElement)).Cast<FillPatternElement>().FirstOrDefault(f => f.GetFillPattern().IsSolidFill);
                if (textSource == null) throw new InvalidOperationException("le projet n'a aucun type de texte.");
                try
                {
                    Category inv = Category.GetCategory(d, BuiltInCategory.OST_InvisibleLines);
                    InvisibleLines = inv?.GetGraphicsStyle(GraphicsStyleType.Projection)?.Id ?? ElementId.InvalidElementId;
                }
                catch (Exception) { InvisibleLines = ElementId.InvalidElementId; }
            }

            public bool CanFill => regionSource != null && solid != null;

            public ElementId Line(string hex, int weight, bool paper)
            {
                string name = paper ? StylePaper : "DanCI trait " + hex.TrimStart('#').ToUpperInvariant() + " " + weight;
                if (cache.TryGetValue(name, out ElementId id)) return id;
                Category lines = doc.Settings.Categories.get_Item(BuiltInCategory.OST_Lines);
                Category sub = lines.SubCategories.Cast<Category>().FirstOrDefault(c => c.Name == name) ?? doc.Settings.Categories.NewSubcategory(lines, name);
                sub.SetLineWeight(Math.Max(1, Math.Min(16, weight)), GraphicsStyleType.Projection);
                sub.LineColor = ToRevit(hex);
                id = sub.GetGraphicsStyle(GraphicsStyleType.Projection).Id;
                cache[name] = id;
                return id;
            }

            public ElementId Text(double sizeMm, bool bold, string hex)
            {
                string name = TextPrefix + sizeMm.ToString("0.0", CultureInfo.GetCultureInfo("fr-FR")) + " mm" + (bold ? " gras" : string.Empty) + " " + hex.TrimStart('#').ToUpperInvariant();
                if (cache.TryGetValue(name, out ElementId id)) return id;
                TextNoteType type = new FilteredElementCollector(doc).OfClass(typeof(TextNoteType)).Cast<TextNoteType>().FirstOrDefault(x => x.Name == name)
                    ?? (TextNoteType)textSource.Duplicate(name);
                SetP(type, BuiltInParameter.TEXT_SIZE, sizeMm * Mm);
                SetP(type, BuiltInParameter.TEXT_STYLE_BOLD, bold ? 1 : 0);
                SetP(type, BuiltInParameter.TEXT_BACKGROUND, 1);
                Color c = ToRevit(hex);
                SetP(type, BuiltInParameter.LINE_COLOR, c.Red + c.Green * 256 + c.Blue * 65536);
                SetP(type, BuiltInParameter.TEXT_WIDTH_SCALE, 1.0);
                Parameter font = type.get_Parameter(BuiltInParameter.TEXT_FONT);
                if (font != null && !font.IsReadOnly) font.Set("Arial");
                cache[name] = type.Id;
                return type.Id;
            }

            public ElementId Fill(string hex)
            {
                string name = FillPrefix + hex.TrimStart('#').ToUpperInvariant();
                if (cache.TryGetValue(name, out ElementId id)) return id;
                FilledRegionType type = new FilteredElementCollector(doc).OfClass(typeof(FilledRegionType)).Cast<FilledRegionType>().FirstOrDefault(x => x.Name == name)
                    ?? (FilledRegionType)regionSource.Duplicate(name);
                type.ForegroundPatternId = solid.Id;
                type.ForegroundPatternColor = ToRevit(hex);
                try { type.BackgroundPatternId = ElementId.InvalidElementId; }
                catch (Autodesk.Revit.Exceptions.ArgumentException) { /* fond laisse tel quel : le plein le recouvre */ }
                cache[name] = type.Id;
                return type.Id;
            }
        }

        private static Color ToRevit(string hex)
        {
            string h = (hex ?? "#000000").TrimStart('#');
            if (h.Length != 6) return new Color(0, 0, 0);
            return new Color(Convert.ToByte(h.Substring(0, 2), 16), Convert.ToByte(h.Substring(2, 2), 16), Convert.ToByte(h.Substring(4, 2), 16));
        }

        private static void SetP(Element e, BuiltInParameter bip, double v) { Parameter p = e.get_Parameter(bip); if (p != null && !p.IsReadOnly) p.Set(v); }
        private static void SetP(Element e, BuiltInParameter bip, int v) { Parameter p = e.get_Parameter(bip); if (p != null && !p.IsReadOnly) p.Set(v); }

        private static IEnumerable<CurveElement> DanciCurves(Document doc, ViewSheet sheet) =>
            new FilteredElementCollector(doc, sheet.Id).OfClass(typeof(CurveElement)).Cast<CurveElement>()
                .Where(c => c.LineStyle != null && c.LineStyle.Name.StartsWith("DanCI ", StringComparison.Ordinal));

        /// <summary>Efface seulement ce que DanCI a dessine sur la feuille (traits, aplats, textes et logos DanCI).</summary>
        private static void ClearDrawing(Document doc, ViewSheet sheet)
        {
            var ids = new List<ElementId>(DanciCurves(doc, sheet).Select(c => c.Id));
            ids.AddRange(new FilteredElementCollector(doc, sheet.Id).OfClass(typeof(TextNote)).Cast<TextNote>()
                .Where(x => doc.GetElement(x.GetTypeId())?.Name.StartsWith(TextPrefix, StringComparison.Ordinal) == true).Select(x => x.Id));
            ids.AddRange(new FilteredElementCollector(doc, sheet.Id).OfClass(typeof(FilledRegion)).Cast<FilledRegion>()
                .Where(x => doc.GetElement(x.GetTypeId())?.Name.StartsWith(FillPrefix, StringComparison.Ordinal) == true).Select(x => x.Id));
            ids.AddRange(new FilteredElementCollector(doc, sheet.Id).OfClass(typeof(ImageInstance)).Cast<ImageInstance>()
                .Where(x => doc.GetElement(x.GetTypeId())?.Name.StartsWith(LogoPrefix, StringComparison.Ordinal) == true).Select(x => x.Id));
            if (ids.Count > 0) doc.Delete(ids);
        }

        /// <summary>Format d'une feuille DanCI d'apres le bord du papier dessine ; A3 a defaut.</summary>
        private static PaperFormat FormatOf(Document doc, ViewSheet sheet)
        {
            List<Curve> paper = DanciCurves(doc, sheet).Where(c => c.LineStyle.Name == StylePaper).Select(c => c.GeometryCurve).ToList();
            if (paper.Count == 0) return PaperFormat.Find("A3");
            double w = paper.Max(c => Math.Max(c.GetEndPoint(0).X, c.GetEndPoint(1).X)) / Mm;
            return PaperFormat.All.OrderBy(f => Math.Abs(f.WidthMm - w)).First();
        }

        private static void Draw(Document doc, ViewSheet sheet, SheetDrawing drawing, Styles st, Dictionary<string, ElementId> logos, SheetBuildOutcome outcome)
        {
            // 1. Aplats (dessous), sans contour.
            if (st.CanFill)
            {
                foreach (DrawFill f in drawing.Fills)
                {
                    if (f.Points.Count < 3) continue;
                    var loop = new CurveLoop();
                    for (int i = 0; i < f.Points.Count; i++)
                    {
                        var a = f.Points[i]; var b = f.Points[(i + 1) % f.Points.Count];
                        if (Math.Abs(a.X - b.X) < 0.05 && Math.Abs(a.Y - b.Y) < 0.05) continue;
                        loop.Append(Line.CreateBound(new XYZ(a.X * Mm, a.Y * Mm, 0), new XYZ(b.X * Mm, b.Y * Mm, 0)));
                    }
                    FilledRegion region = FilledRegion.Create(doc, st.Fill(f.Color), sheet.Id, new List<CurveLoop> { loop });
                    if (st.InvisibleLines != ElementId.InvalidElementId)
                    {
                        try { region.SetLineStyleId(st.InvisibleLines); } catch (Exception) { /* contour laisse par defaut */ }
                    }
                }
            }
            else Note(outcome, "Le projet n'a pas de motif plein ou de type de région remplie : feuilles dessinées sans aplats de couleur.");

            // 2. Traits.
            foreach (DrawLine l in drawing.Lines)
            {
                if (Math.Abs(l.X1 - l.X2) < 0.05 && Math.Abs(l.Y1 - l.Y2) < 0.05) continue;
                DetailCurve dc = doc.Create.NewDetailCurve(sheet, Line.CreateBound(new XYZ(l.X1 * Mm, l.Y1 * Mm, 0), new XYZ(l.X2 * Mm, l.Y2 * Mm, 0)));
                dc.LineStyle = doc.GetElement(st.Line(l.Color, l.Weight, l.PaperEdge)) as GraphicsStyle;
            }

            // 3. Textes.
            foreach (DrawText tx in drawing.Texts)
            {
                var opts = new TextNoteOptions(st.Text(Math.Round(tx.SizeMm, 1), tx.Bold, tx.Color)) { HorizontalAlignment = HorizontalTextAlignment.Left, VerticalAlignment = VerticalTextAlignment.Top };
                TextNote.Create(doc, sheet.Id, new XYZ(tx.X * Mm, tx.YTop * Mm, 0), tx.Text, opts);
            }

            // 4. Logos, ajustes dans leur emplacement sans deformation.
            foreach (LogoSlot slot in drawing.Logos)
            {
                if (!File.Exists(slot.Path)) { Note(outcome, "Logo " + slot.Role + " introuvable : " + slot.Path); continue; }
                if (!logos.TryGetValue(slot.Role, out ElementId typeId))
                {
                    string name = LogoPrefix + slot.Role;
                    ImageType existing = new FilteredElementCollector(doc).OfClass(typeof(ImageType)).Cast<ImageType>().FirstOrDefault(x => x.Name == name);
                    if (existing != null) typeId = existing.Id;
                    else
                    {
                        try
                        {
                            ImageType it = ImageType.Create(doc, new ImageTypeOptions(slot.Path, false, ImageTypeSource.Import));
                            try { it.Name = name; } catch (Exception) { /* nom laisse par Revit */ }
                            typeId = it.Id;
                        }
                        catch (Exception ex) { Note(outcome, "Logo " + slot.Role + " non chargé (" + ex.Message + ")."); continue; }
                    }
                    logos[slot.Role] = typeId;
                }
                XYZ center = new XYZ((slot.X + slot.W / 2) * Mm, (slot.Y + slot.H / 2) * Mm, 0);
                ImageInstance img = ImageInstance.Create(doc, sheet, typeId, new ImagePlacementOptions(center, BoxPlacement.Center));
                img.LockProportions = true;
                double k = Math.Min(slot.W * Mm / img.Width, slot.H * Mm / img.Height);
                if (k > 0 && !double.IsInfinity(k)) img.Width = img.Width * k;
                img.SetLocation(center, BoxPlacement.Center);
            }
        }

        private static void Note(SheetBuildOutcome o, string s) { if (!o.Problems.Contains(s)) o.Problems.Add(s); }
    }
}

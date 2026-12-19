using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using Autodesk.Revit.DB;
using DanCI.BOQ.Core.Sheets;
using CoreProjectInfo = DanCI.BOQ.Core.Model.ProjectInfo;
using BoqLog = DanCI.BOQ.Core.Diagnostics.BoqLog;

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
        /// <summary>0.249.0 : styles du tableau d'aciers (jamais effaces par la mise a jour des cartouches).</summary>
        private const string TablePrefix = "DanCI tableau ";
        private const double Mm = 1.0 / 304.8;

        // ------------------------------------------------------------------ Creation
        public static SheetBuildOutcome Create(Document doc, SheetOptions options, CoreProjectInfo info,
            DanCI.BOQ.Core.Reinforcement.BarScheduleResult bars = null, string projectTitle = null)
        {
            var outcome = new SheetBuildOutcome();
            options = options ?? new SheetOptions();
            using (var t = new Transaction(doc, "DanCI BOQ — Mise en feuille"))
            {
                t.Start();
                pendingSkins = new List<(ElementId, XYZ)>();
                var total = System.Diagnostics.Stopwatch.StartNew();
                try
                {
                    var taken = new HashSet<string>(new FilteredElementCollector(doc).OfClass(typeof(ViewSheet)).Cast<ViewSheet>().Select(s => s.SheetNumber), StringComparer.OrdinalIgnoreCase);
                    var ctx = new BuildContext { Doc = doc, Options = options, Info = info, Format = PaperFormat.Find(options.Format), Taken = taken, Outcome = outcome, Styles = new Styles(doc, false) };
                    List<(View View, SheetViewKind Kind, double Order)> views = PrepareViews(doc, options, outcome);
                    if (views.Count > 0)
                    {
                        // Mesure de chaque vue sur une feuille provisoire (taille reelle de ce qu'elle montre, annotations comprises).
                        var inputs = new List<SheetViewInput>();
                        var byKey = new Dictionary<string, View>();
                        var clock = System.Diagnostics.Stopwatch.StartNew();
                        // 0.250.3 : toutes les vues mesurees ENSEMBLE (une seule regeneration du modele) au lieu d'une par vue.
                        Dictionary<ElementId, (double W, double H)> sizes = MeasureAll(doc, views.Select(x => x.View));
                        BoqLog.Info("Mise en feuille : " + views.Count + " vue(s) préparée(s) et mesurée(s) en " + clock.ElapsedMilliseconds + " ms.");
                        foreach (var v in views)
                        {
                            string key = v.View.Id.ToString();
                            byKey[key] = v.View;
                            var input = new SheetViewInput { Key = key, Name = v.View.Name.StartsWith(Prefix, StringComparison.Ordinal) ? v.View.Name.Substring(Prefix.Length) : v.View.Name, Kind = v.Kind, Order = v.Order };
                            // 0.250.0 : details et vues de dessin gardent leur echelle (leur contenu est dessine pour elle) ;
                            // une perspective n'a pas d'echelle reglable.
                            if (v.Kind == SheetViewKind.Detail || (v.View as View3D)?.IsPerspective == true) input.FixedScale = Math.Max(1, v.View.Scale);
                            var size = sizes.TryGetValue(v.View.Id, out var m) ? m : (0, 0);
                            input.WidthMm = size.W;
                            input.HeightMm = size.H;
                            inputs.Add(input);
                        }
                        // 0.249.3 : les annotations (niveaux, reperes, cotes) gardent leur taille sur papier quelle que soit
                        // l'echelle. Une vue mesuree au 1:100 puis posee au 1:500 deborde donc. On remesure chaque vue A
                        // L'ECHELLE CHOISIE et on refait le plan jusqu'a ce que les tailles ne bougent plus (3 passes au plus).
                        SheetPlan plan = SheetPlanner.Plan(inputs, options, taken);
                        var scaleNotes = new SheetBuildOutcome();
                        for (int pass = 0; pass < 3; pass++)
                        {
                            bool changed = false;
                            clock.Restart();
                            foreach (PlannedSheet ps in plan.Sheets)
                                foreach (ViewPlacement p in ps.Views)
                                    SetScale(byKey[p.View.Key], p.Scale > 0 ? p.Scale : ps.Scale, scaleNotes);
                            Dictionary<ElementId, (double W, double H)> again = MeasureAll(doc, plan.Sheets.SelectMany(ps => ps.Views).Select(p => byKey[p.View.Key]));
                            foreach (PlannedSheet ps in plan.Sheets)
                                foreach (ViewPlacement p in ps.Views)
                                {
                                    View view = byKey[p.View.Key];
                                    var size = again.TryGetValue(view.Id, out var m) ? m : (0, 0);
                                    if (!(size.W > 0 && size.H > 0)) continue;
                                    if (Math.Abs(size.W - p.View.WidthMm) > 0.02 * p.View.WidthMm || Math.Abs(size.H - p.View.HeightMm) > 0.02 * p.View.HeightMm)
                                    {
                                        p.View.WidthMm = size.W;
                                        p.View.HeightMm = size.H;
                                        changed = true;
                                    }
                                }
                            BoqLog.Info("Mise en feuille : échelles vérifiées (passe " + (pass + 1) + ") en " + clock.ElapsedMilliseconds + " ms.");
                            if (!changed) break;
                            plan = SheetPlanner.Plan(inputs, options, taken);
                        }
                        foreach (string m in scaleNotes.Problems) Note(outcome, m);

                        outcome.Problems.AddRange(plan.Problems);
                        foreach (PlannedSheet ps in plan.Sheets)
                        {
                            clock.Restart();
                            taken.Add(ps.Number);
                            ViewSheet sheet = NewSheet(doc, ps.Number, ps.Name);
                            foreach (ViewPlacement p in ps.Views)
                            {
                                View view = byKey[p.View.Key];
                                SetScale(view, p.Scale > 0 ? p.Scale : ps.Scale, outcome);
                                Place(doc, sheet.Id, view.Id, new XYZ(p.CenterXMm * Mm, p.CenterYMm * Mm, 0));
                            }
                            ctx.PlacedSheets.Add(sheet);
                            Finish(ctx, sheet, ps.ScaleText, ps.Views.Count + " vue(s)");
                            BoqLog.Info("Mise en feuille : " + sheet.SheetNumber + " faite en " + clock.ElapsedMilliseconds + " ms (" + ctx.PlacedSheets.Count + "/" + plan.Sheets.Count + ").");
                        }
                    }
                    // 0.250.2 : chevauchements verifies une seule fois, apres toutes les feuilles (une regeneration au lieu d'une par feuille).
                    if (ctx.PlacedSheets.Count > 0)
                    {
                        FlushSkins(doc);
                        foreach (ViewSheet s in ctx.PlacedSheets) CheckOverlaps(doc, s, outcome);
                    }
                    if (options.DanciViews) DanciViewSheets(ctx);
                    if (options.Schedules) ScheduleSheets(ctx);
                    if (options.BarTable) BarSheets(ctx, bars, projectTitle);
                    FlushSkins(doc);
                    if (outcome.Sheets.Count == 0)
                    {
                        if (outcome.Problems.Count == 0) outcome.Problems.Add("Rien à mettre en feuille (cochez au moins une famille de vues, les vues DanCI, les nomenclatures ou le ferraillage).");
                        t.RollBack();
                        return outcome;
                    }
                    t.Commit();
                }
                catch (Exception ex)
                {
                    if (t.HasStarted() && !t.HasEnded()) t.RollBack();
                    outcome.Sheets.Clear();
                    outcome.FirstSheet = ElementId.InvalidElementId;
                    // 0.250.4 : detail complet (pile d'appels) dans le journal DanCI pour trouver la cause du premier coup.
                    BoqLog.Error("Mise en feuille annulée.", ex);
                    outcome.Problems.Add("Mise en feuille annulée : " + ex.Message + " (détail dans le journal DanCI)");
                }
                finally
                {
                    pendingSkins = null;
                    BoqLog.Info("Mise en feuille : terminée en " + (total.ElapsedMilliseconds / 1000) + " s.");
                }
            }
            return outcome;
        }

        /// <summary>Ce qui sert a toutes les feuilles d'une meme creation.</summary>
        private sealed class BuildContext
        {
            public Document Doc;
            public SheetOptions Options;
            public CoreProjectInfo Info;
            public PaperFormat Format;
            public HashSet<string> Taken;
            public SheetBuildOutcome Outcome;
            public Styles Styles;
            public Styles TableStyles;
            public readonly Dictionary<string, ElementId> Logos = new Dictionary<string, ElementId>();
            /// <summary>0.250.2 : feuilles de vues du modele, verifiees ensemble a la fin.</summary>
            public readonly List<ViewSheet> PlacedSheets = new List<ViewSheet>();
            /// <summary>0.250.2 : boite du batiment calculee une fois pour toutes les vignettes.</summary>
            public BoundingBoxXYZ Building;
            public bool BuildingDone;
        }

        private static ViewSheet NewSheet(Document doc, string number, string name)
        {
            ViewSheet sheet = ViewSheet.Create(doc, ElementId.InvalidElementId);
            sheet.SheetNumber = SheetPlanner.SafeName(number);
            sheet.Name = SheetPlanner.SafeName(name);
            return sheet;
        }

        /// <summary>
        /// 0.250.3 : taille reelle (mm) de plusieurs vues, posees ensemble sur une feuille provisoire et mesurees apres
        /// UNE seule regeneration (avant : une regeneration complete du modele par vue, tres lent sur un gros projet).
        /// </summary>
        private static Dictionary<ElementId, (double W, double H)> MeasureAll(Document doc, IEnumerable<View> views)
        {
            var result = new Dictionary<ElementId, (double W, double H)>();
            List<View> list = views.Where(v => v != null).GroupBy(v => v.Id).Select(g => g.First()).ToList();
            if (list.Count == 0) return result;
            ViewSheet probe = ViewSheet.Create(doc, ElementId.InvalidElementId);
            var placed = new List<(View View, Viewport Port)>();
            foreach (View v in list)
            {
                if (!Viewport.CanAddViewToSheet(doc, probe.Id, v.Id)) { result[v.Id] = (0, 0); continue; }
                try { placed.Add((v, Place(doc, probe.Id, v.Id, XYZ.Zero))); }
                catch (Exception ex) when (ex is Autodesk.Revit.Exceptions.ApplicationException || ex is InvalidOperationException) { result[v.Id] = (0, 0); }
            }
            doc.Regenerate();
            foreach (var (v, vp) in placed)
            {
                Outline o = vp?.GetBoxOutline();
                if (o == null) { result[v.Id] = (0, 0); continue; }
                double scale = Math.Max(1, v.Scale);
                result[v.Id] = ((o.MaximumPoint.X - o.MinimumPoint.X) / Mm * scale, (o.MaximumPoint.Y - o.MinimumPoint.Y) / Mm * scale);
            }
            doc.Delete(probe.Id);
            return result;
        }

        /// <summary>
        /// 0.250.4 : pose d'une vue sur une feuille. Une vue tout juste creee ou modifiee, pas encore calculee par Revit,
        /// peut etre refusee sans erreur (Revit ne rend rien) : on fait alors calculer le modele une fois et on reessaie.
        /// Rapide quand tout va bien, plus jamais d'« Object reference not set to an instance of an object ».
        /// </summary>
        private static Viewport Place(Document doc, ElementId sheetId, ElementId viewId, XYZ at)
        {
            Viewport vp = Viewport.Create(doc, sheetId, viewId, at);
            if (vp != null) return vp;
            doc.Regenerate();
            vp = Viewport.Create(doc, sheetId, viewId, at);
            if (vp == null) throw new InvalidOperationException("Revit refuse de poser la vue « " + ((doc.GetElement(viewId) as View)?.Name ?? viewId.ToString()) + " » sur la feuille.");
            return vp;
        }

        /// <summary>0.250.3 : habillages poses sans regeneration ; recentres tous ensemble apres une seule regeneration.</summary>
        private static List<(ElementId Port, XYZ Want)> pendingSkins;

        private static void FlushSkins(Document doc)
        {
            doc.Regenerate();
            if (pendingSkins == null || pendingSkins.Count == 0) return;
            foreach (var (id, want) in pendingSkins)
            {
                if (doc.GetElement(id) is Viewport vp) { try { vp.SetBoxCenter(want); } catch (Autodesk.Revit.Exceptions.ApplicationException) { } }
            }
            pendingSkins.Clear();
            doc.Regenerate();
        }

        /// <summary>Taille reelle (mm) de ce que montre une vue, mesuree sur une feuille provisoire ; (0, 0) si impossible.</summary>
        private static (double W, double H) Measure(Document doc, ViewSheet probe, View view)
        {
            if (!Viewport.CanAddViewToSheet(doc, probe.Id, view.Id)) return (0, 0);
            Viewport vp = Place(doc, probe.Id, view.Id, XYZ.Zero);
            doc.Regenerate();
            Outline o = vp.GetBoxOutline();
            if (o == null) { doc.Delete(vp.Id); return (0, 0); }
            double scale = Math.Max(1, view.Scale);
            var r = ((o.MaximumPoint.X - o.MinimumPoint.X) / Mm * scale, (o.MaximumPoint.Y - o.MinimumPoint.Y) / Mm * scale);
            doc.Delete(vp.Id);
            return r;
        }

        /// <summary>0.249.4 : masque quadrillages et niveaux dans une vue 3D DanCI (pas dans les vues de l'utilisateur).</summary>
        private static void HideDatums(View v)
        {
            foreach (BuiltInCategory bic in new[] { BuiltInCategory.OST_Grids, BuiltInCategory.OST_Levels, BuiltInCategory.OST_SectionBox })
            {
                try
                {
                    Category c = Category.GetCategory(v.Document, bic);
                    if (c != null && v.CanCategoryBeHidden(c.Id)) v.SetCategoryHidden(c.Id, true);
                }
                catch (Exception ex) { DanCI.BOQ.Core.Diagnostics.BoqLog.Warn("Masquage " + bic + " dans " + v.Name + " : " + ex.Message); }
            }
        }

        /// <summary>Change l'echelle d'une vue 3D DanCI et redispose la legende qui y est dessinee (taille papier gardee).</summary>
        private static void ScaleWithLegend(Document doc, View v, int scale, List<TextNote> legendNotes, SheetBuildOutcome outcome)
        {
            int old = v.Scale;
            SetScale(v, scale, outcome);
            if (v.Scale != old && legendNotes.Count > 0)
            {
                try { CarbonLegend3D.Rescale(doc, v, legendNotes, old, v.Scale); }
                catch (Exception ex) { DanCI.BOQ.Core.Diagnostics.BoqLog.Warn("Légende 3D de " + v.Name + " non redisposée : " + ex.Message); }
            }
        }

        /// <summary>0.249.3 : signale (sans rien casser) une vue qui en chevauche une autre apres pose.</summary>
        private static void CheckOverlaps(Document doc, ViewSheet sheet, SheetBuildOutcome outcome)
        {
            List<Outline> boxes = new FilteredElementCollector(doc, sheet.Id).OfClass(typeof(Viewport)).Cast<Viewport>().Select(v => v.GetBoxOutline()).ToList();
            double tol = 1 * Mm;
            for (int i = 0; i < boxes.Count; i++)
                for (int j = i + 1; j < boxes.Count; j++)
                {
                    Outline a = boxes[i], b = boxes[j];
                    if (a.MinimumPoint.X + tol < b.MaximumPoint.X && b.MinimumPoint.X + tol < a.MaximumPoint.X
                        && a.MinimumPoint.Y + tol < b.MaximumPoint.Y && b.MinimumPoint.Y + tol < a.MaximumPoint.Y)
                    {
                        Note(outcome, sheet.SheetNumber + " : deux vues se touchent encore (annotations très étendues dans le modèle) — essayez « Une vue par feuille ».");
                        return;
                    }
                }
        }

        /// <summary>
        /// 0.249.3 : coupe les annotations (niveaux, quadrillages, cotes) juste autour du cadrage de la COPIE DanCI, pour
        /// que leur encombrement soit connu et petit. La vue d'origine n'est pas touchee.
        /// </summary>
        private static void TightAnnotations(View view)
        {
            try
            {
                if (!view.CropBoxActive) return;
                ViewCropRegionShapeManager m = view.GetCropRegionShapeManager();
                if (m == null || !m.CanHaveAnnotationCrop) return;
                Parameter p = view.get_Parameter(BuiltInParameter.VIEWER_ANNOTATION_CROP_ACTIVE);
                if (p == null || p.IsReadOnly) return;
                p.Set(1);
                // Distances sur papier : de quoi garder les tetes de niveaux et les bulles de quadrillage.
                m.LeftAnnotationCropOffset = 25 * Mm;
                m.RightAnnotationCropOffset = 25 * Mm;
                m.TopAnnotationCropOffset = 15 * Mm;
                m.BottomAnnotationCropOffset = 15 * Mm;
            }
            catch (Exception ex) { DanCI.BOQ.Core.Diagnostics.BoqLog.Warn("Rognage des annotations de " + view.Name + " : " + ex.Message); }
        }

        /// <summary>Cadre, cartouche, logos et vignette 3D d'une feuille, puis compte rendu.</summary>
        private static void Finish(BuildContext ctx, ViewSheet sheet, string scaleText, string what)
        {
            SheetDrawing drawing = SheetDesign.Build(ctx.Info, sheet.SheetNumber, sheet.Name, scaleText, ctx.Format, ctx.Options.Look, DateTime.Today);
            Collect(ctx.Outcome, drawing);
            Draw(ctx.Doc, sheet, drawing, ctx.Styles, ctx.Logos, ctx.Outcome);
            if (drawing.View3DSlot.HasValue)
            {
                if (!ctx.BuildingDone) { ctx.Building = Extents(ctx.Doc, null); ctx.BuildingDone = true; }
                Vignette(ctx.Doc, sheet, drawing.View3DSlot.Value, ctx.Outcome, ctx.Building);
            }
            if (ctx.Outcome.FirstSheet == ElementId.InvalidElementId) ctx.Outcome.FirstSheet = sheet.Id;
            ctx.Outcome.Sheets.Add(sheet.SheetNumber + " — " + sheet.Name + " (" + (string.IsNullOrEmpty(scaleText) ? string.Empty : scaleText + ", ") + ctx.Format.Name + ", " + what + ")");
        }

        // ------------------------------------------------------------------ Vignette 3D du cartouche (0.249.0)
        public const string VignettePrefix = Prefix + "Vignette 3D ";
        private const string NoTitleTypeName = "DanCI sans titre";

        /// <summary>Petite vue 3D isometrique du batiment, propre a la feuille, ajustee dans la case du cartouche, sans titre.</summary>
        private static void Vignette(Document doc, ViewSheet sheet, PaperRect slot, SheetBuildOutcome outcome, BoundingBoxXYZ building = null)
        {
            try
            {
                ViewFamilyType t3 = new FilteredElementCollector(doc).OfClass(typeof(ViewFamilyType)).Cast<ViewFamilyType>().FirstOrDefault(x => x.ViewFamily == ViewFamily.ThreeDimensional);
                if (t3 == null) { Note(outcome, "Pas de type de vue 3D : case « Vue 3D » du cartouche laissée vide."); return; }
                var names = new HashSet<string>(new FilteredElementCollector(doc).OfClass(typeof(View)).Cast<View>().Select(v => v.Name), StringComparer.OrdinalIgnoreCase);
                View3D v = View3D.CreateIsometric(doc, t3.Id);
                v.Name = Unique(VignettePrefix + sheet.SheetNumber, names);
                try { v.DisplayStyle = DisplayStyle.ShadingWithEdges; } catch (Exception) { }
                try { v.DetailLevel = ViewDetailLevel.Coarse; } catch (Exception) { }
                bool cropped = false;
                try { cropped = CropToBuilding(doc, v, building ?? Extents(doc, null), 0); } catch (Exception) { /* vue entiere */ }
                HideDatums(v);
                XYZ center = new XYZ((slot.X + slot.W / 2) * Mm, (slot.Y + slot.H / 2) * Mm, 0);
                if (cropped)
                {
                    // 0.250.2 : echelle calculee sur le cadrage (taille reelle connue), sans regeneration du modele :
                    // les regenerations repetees rendaient la mise en feuille de plus en plus lente.
                    BoundingBoxXYZ cb = v.CropBox;
                    double rw = (cb.Max.X - cb.Min.X) / Mm, rh = (cb.Max.Y - cb.Min.Y) / Mm;
                    double k = Math.Max(rw / slot.W, rh / slot.H) * 1.06;
                    if (k > 0 && !double.IsInfinity(k)) v.Scale = Math.Max(1, (int)Math.Ceiling(k));
                    if (!Viewport.CanAddViewToSheet(doc, sheet.Id, v.Id)) { doc.Delete(v.Id); return; }
                    Viewport placed = Place(doc, sheet.Id, v.Id, center);
                    NoTitle(doc, placed);
                    return;
                }
                doc.Regenerate();
                if (!Viewport.CanAddViewToSheet(doc, sheet.Id, v.Id)) { doc.Delete(v.Id); return; }
                Viewport vp = Place(doc, sheet.Id, v.Id, center);
                NoTitle(doc, vp);
                doc.Regenerate();
                Outline o = vp.GetBoxOutline();
                double w = (o.MaximumPoint.X - o.MinimumPoint.X) / Mm, h = (o.MaximumPoint.Y - o.MinimumPoint.Y) / Mm;
                double f = Math.Max(w / slot.W, h / slot.H);
                if (f > 0 && !double.IsInfinity(f))
                {
                    v.Scale = Math.Max(1, (int)Math.Ceiling(v.Scale * f * 1.04));
                    doc.Regenerate();
                }
                vp.SetBoxCenter(center);
            }
            catch (Exception ex) { Note(outcome, "Case « Vue 3D » du cartouche : vue non placée (" + ex.Message + ")."); }
        }

        /// <summary>Type de fenetre sans titre (cree au besoin en copiant le type courant).</summary>
        private static void NoTitle(Document doc, Viewport vp)
        {
            if (vp == null) return;
            try
            {
                bool Untitled(ElementType et) => et?.get_Parameter(BuiltInParameter.VIEWPORT_ATTR_SHOW_LABEL)?.AsInteger() == 0;
                ElementType cur = doc.GetElement(vp.GetTypeId()) as ElementType;
                if (cur == null || Untitled(cur)) return;
                ElementType target = vp.GetValidTypes().Select(id => doc.GetElement(id) as ElementType).FirstOrDefault(Untitled);
                if (target == null)
                {
                    target = cur.Duplicate(NoTitleTypeName);
                    Parameter sp = target.get_Parameter(BuiltInParameter.VIEWPORT_ATTR_SHOW_LABEL);
                    if (sp == null || sp.IsReadOnly) return;
                    sp.Set(0);
                }
                vp.ChangeTypeId(target.Id);
            }
            catch (Exception) { /* titre laisse */ }
        }

        /// <summary>Supprime les vignettes 3D placees sur la feuille (avant de redessiner).</summary>
        private static void DeleteVignettes(Document doc, ViewSheet sheet)
        {
            var ids = sheet.GetAllPlacedViews().Select(id => doc.GetElement(id) as View)
                .Where(v => v != null && v.Name.StartsWith(VignettePrefix, StringComparison.Ordinal)).Select(v => v.Id).ToList();
            if (ids.Count > 0) doc.Delete(ids);
        }

        // ------------------------------------------------------------------ Vues 3D colorees de DanCI (0.249.0)
        private static void DanciViewSheets(BuildContext ctx)
        {
            Document doc = ctx.Doc;
            var pairs = new[]
            {
                (ModelColorizer.TrackingViewName, (string)null),
                (ModelColorizer.CarbonViewName, CarbonLegendView.ViewName),
                (ModelColorizer.EnergyViewName, CarbonLegendView.EnergyViewName),
                (ModelColorizer.HeatLossViewName, CarbonLegendView.HeatLossViewName)
            };
            var onSheet = new HashSet<ElementId>(new FilteredElementCollector(doc).OfClass(typeof(Viewport)).Cast<Viewport>().Select(v => v.ViewId));
            PaperRect area = SheetPlanner.DrawingAreas(ctx.Format).OrderByDescending(a => a.W * a.H).First();
            int found = 0;
            foreach (var (viewName, legendName) in pairs)
            {
                View3D v = new FilteredElementCollector(doc).OfClass(typeof(View3D)).Cast<View3D>().FirstOrDefault(x => !x.IsTemplate && x.Name == viewName);
                if (v == null) continue;
                found++;
                if (onSheet.Contains(v.Id)) { Note(ctx.Outcome, "« " + viewName + " » est déjà sur une feuille."); continue; }
                ViewSheet sheet = NewSheet(doc, SheetPlanner.NextNumber("3D", ctx.Taken), viewName.Substring(Prefix.Length));
                double free = area.W;
                View legend = legendName == null ? null : new FilteredElementCollector(doc).OfClass(typeof(ViewDrafting)).Cast<View>().FirstOrDefault(x => x.Name == legendName);
                if (legend != null && !onSheet.Contains(legend.Id) && Viewport.CanAddViewToSheet(doc, sheet.Id, legend.Id))
                {
                    Viewport lp = Place(doc, sheet.Id, legend.Id, XYZ.Zero);
                    doc.Regenerate();
                    Outline o = lp.GetBoxOutline();
                    double lw = (o.MaximumPoint.X - o.MinimumPoint.X) / Mm, lh = (o.MaximumPoint.Y - o.MinimumPoint.Y) / Mm;
                    if (lw < area.W * 0.45 && lh <= area.H)
                    {
                        lp.SetBoxCenter(new XYZ((area.Right - lw / 2) * Mm, (area.Top - lh / 2) * Mm, 0));
                        free = area.W - lw - SheetPlanner.Gap;
                    }
                    else lp.SetBoxCenter(new XYZ((area.X + lw / 2) * Mm, (area.Top - lh / 2) * Mm, 0));
                }
                // 0.249.4 : quadrillages et niveaux masques dans cette vue DanCI (ils s'etalaient hors de la feuille), puis
                // echelle cherchee en MESURANT la vue a chaque echelle (la legende dessinee dans la 3D garde sa taille
                // papier et est redisposee a la nouvelle echelle, au lieu de se tasser).
                HideDatums(v);
                List<TextNote> legendNotes = CarbonLegend3D.Notes(doc, v);
                var probe = ViewSheet.Create(doc, ElementId.InvalidElementId);
                int? scale = null;
                IEnumerable<int> candidates = ctx.Options.Scale > 0 ? new[] { ctx.Options.Scale.Value } : SheetPlanner.StandardScales.Where(s => s >= 20);
                double needW = 0, needH = 0;
                foreach (int s in candidates)
                {
                    // 0.250.3 : la taille reelle mesuree ne fait que grandir avec l'echelle (la legende garde sa taille papier) :
                    // les echelles trop petites d'apres la derniere mesure sont sautees sans regenerer le modele.
                    if (needW > 0 && (needW / s * SheetPlanner.Safety > free || needH / s * SheetPlanner.Safety + SheetPlanner.TitleSpace > area.H)) continue;
                    ScaleWithLegend(doc, v, s, legendNotes, ctx.Outcome);
                    var size = Measure(doc, probe, v);
                    needW = Math.Max(needW, size.W);
                    needH = Math.Max(needH, size.H);
                    if (size.W > 0 && size.W / v.Scale * SheetPlanner.Safety <= free && size.H / v.Scale * SheetPlanner.Safety + SheetPlanner.TitleSpace <= area.H) { scale = v.Scale; break; }
                }
                doc.Delete(probe.Id);
                if (!scale.HasValue) Note(ctx.Outcome, "« " + viewName + " » : trop grande pour le format " + ctx.Format.Name + " (prenez un format plus grand).");
                Viewport vp3 = Place(doc, sheet.Id, v.Id, new XYZ((area.X + free / 2) * Mm, (area.Y + area.H / 2 + SheetPlanner.TitleSpace / 2) * Mm, 0));
                // Recentrage sur la boite reelle de la vue dans la zone libre.
                doc.Regenerate();
                Outline ob = vp3.GetBoxOutline();
                XYZ want = new XYZ((area.X + free / 2) * Mm, (area.Y + area.H / 2 + SheetPlanner.TitleSpace / 2) * Mm, 0);
                vp3.SetBoxCenter(vp3.GetBoxCenter() + (want - (ob.MinimumPoint + ob.MaximumPoint) / 2));
                Finish(ctx, sheet, "1:" + v.Scale.ToString(CultureInfo.InvariantCulture), legend != null ? "vue colorée + légende" : "vue colorée");
            }
            if (found == 0)
                Note(ctx.Outcome, "Aucune vue 3D colorée DanCI dans le projet : créez-les d'abord (pages Suivi de chantier, Bilan carbone, Déperditions → vue 3D colorée).");
        }

        // ------------------------------------------------------------------ Nomenclatures DanCI (0.249.0)
        private static void ScheduleSheets(BuildContext ctx)
        {
            Document doc = ctx.Doc;
            List<ViewSchedule> list = new FilteredElementCollector(doc).OfClass(typeof(ViewSchedule)).Cast<ViewSchedule>()
                .Where(v => !v.IsTemplate && !v.IsTitleblockRevisionSchedule && !v.IsInternalKeynoteSchedule && v.Name.StartsWith(Prefix, StringComparison.Ordinal))
                .OrderBy(v => v.Name, StringComparer.CurrentCultureIgnoreCase).ToList();
            if (list.Count == 0)
            {
                Note(ctx.Outcome, "Aucune nomenclature DanCI dans le projet : créez-les d'abord (bouton « Nomenclatures Revit » après l'analyse).");
                return;
            }
            var placed = new HashSet<ElementId>(new FilteredElementCollector(doc).OfClass(typeof(ScheduleSheetInstance)).Cast<ScheduleSheetInstance>().Select(x => x.ScheduleId));
            PaperRect area = SheetPlanner.DrawingAreas(ctx.Format).OrderByDescending(a => a.W * a.H).First();
            foreach (ViewSchedule vs in list)
            {
                if (placed.Contains(vs.Id)) { Note(ctx.Outcome, "« " + vs.Name + " » est déjà sur une feuille."); continue; }
                string title = vs.Name.Substring(Prefix.Length);
                ViewSheet sheet = NewSheet(doc, SheetPlanner.NextNumber("N", ctx.Taken), title);
                ScheduleSheetInstance first = ScheduleSheetInstance.Create(doc, sheet.Id, vs.Id, XYZ.Zero);
                doc.Regenerate();
                var (w, h) = Size(first, sheet);
                int segments = 1;
                if (h > area.H)
                {
                    segments = (int)Math.Ceiling(h / (area.H * 0.92));
                    try
                    {
                        doc.Delete(first.Id);
                        vs.Split(segments);
                        doc.Regenerate();
                        first = null;
                    }
                    catch (Exception ex)
                    {
                        segments = 1;
                        Note(ctx.Outcome, "« " + vs.Name + " » : trop longue pour une feuille, découpage refusé par Revit (" + ex.Message + ") ; découpez-la à la main.");
                        if (first == null || !first.IsValidObject) first = ScheduleSheetInstance.Create(doc, sheet.Id, vs.Id, XYZ.Zero);
                    }
                }
                if (segments == 1)
                {
                    MoveTopLeft(doc, first, sheet, area.X, area.Top);
                    if (w > area.W) Note(ctx.Outcome, "« " + vs.Name + " » est plus large que la zone de dessin du " + ctx.Format.Name + " : prenez un format plus grand.");
                    Finish(ctx, sheet, string.Empty, "nomenclature");
                    continue;
                }
                // Morceaux poses en colonnes de gauche a droite ; une nouvelle feuille quand la largeur est pleine.
                int page = 1;
                double x = area.X;
                for (int i = 0; i < segments; i++)
                {
                    ScheduleSheetInstance part = ScheduleSheetInstance.Create(doc, sheet.Id, vs.Id, XYZ.Zero, i);
                    doc.Regenerate();
                    var (pw, ph) = Size(part, sheet);
                    if (x > area.X && x + pw > area.Right)
                    {
                        Finish(ctx, sheet, string.Empty, "nomenclature, partie " + page);
                        doc.Delete(part.Id);
                        page++;
                        sheet = NewSheet(doc, SheetPlanner.NextNumber("N", ctx.Taken), title + " (" + page + ")");
                        part = ScheduleSheetInstance.Create(doc, sheet.Id, vs.Id, XYZ.Zero, i);
                        doc.Regenerate();
                        x = area.X;
                    }
                    MoveTopLeft(doc, part, sheet, x, area.Top);
                    x += pw + SheetPlanner.Gap;
                }
                Finish(ctx, sheet, string.Empty, "nomenclature" + (page > 1 ? ", partie " + page : string.Empty));
            }
        }

        private static (double W, double H) Size(ScheduleSheetInstance inst, ViewSheet sheet)
        {
            BoundingBoxXYZ bb = inst.get_BoundingBox(sheet);
            return bb == null ? (0, 0) : ((bb.Max.X - bb.Min.X) / Mm, (bb.Max.Y - bb.Min.Y) / Mm);
        }

        private static void MoveTopLeft(Document doc, ScheduleSheetInstance inst, ViewSheet sheet, double xMm, double topMm)
        {
            BoundingBoxXYZ bb = inst.get_BoundingBox(sheet);
            if (bb == null) return;
            XYZ delta = new XYZ(xMm * Mm - bb.Min.X, topMm * Mm - bb.Max.Y, 0);
            if (delta.GetLength() > 1e-9) ElementTransformUtils.MoveElement(doc, inst.Id, delta);
        }

        // ------------------------------------------------------------------ Nomenclature d'aciers (0.249.0)
        private static void BarSheets(BuildContext ctx, DanCI.BOQ.Core.Reinforcement.BarScheduleResult bars, string projectTitle)
        {
            List<BarSheetTable.Page> pages = BarSheetTable.Build(bars, ctx.Format, SheetDesign.Resolve(ctx.Options.Look), projectTitle);
            if (pages.Count == 0)
            {
                Note(ctx.Outcome, "Ferraillage : aucune armature dans la dernière analyse (modélisez les armatures puis relancez l'analyse).");
                return;
            }
            ctx.TableStyles = ctx.TableStyles ?? new Styles(ctx.Doc, true);
            for (int i = 0; i < pages.Count; i++)
            {
                ViewSheet sheet = NewSheet(ctx.Doc, SheetPlanner.NextNumber("F", ctx.Taken), "Nomenclature des aciers" + (pages.Count > 1 ? " (" + (i + 1) + "/" + pages.Count + ")" : string.Empty));
                var table = new SheetDrawing { Format = ctx.Format };
                table.Fills.AddRange(pages[i].Fills);
                table.Lines.AddRange(pages[i].Lines);
                table.Texts.AddRange(pages[i].Texts);
                Draw(ctx.Doc, sheet, table, ctx.TableStyles, ctx.Logos, ctx.Outcome);
                Finish(ctx, sheet, string.Empty, pages[i].BarRows + " ligne(s) de barres");
            }
        }

        /// <summary>Redessine le cartouche de toutes les feuilles DanCI avec les fiches et l'identite actuelles.</summary>
        public static SheetBuildOutcome UpdateTitleBlocks(Document doc, CoreProjectInfo info, SheetOptions look)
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
                pendingSkins = new List<(ElementId, XYZ)>();
                try
                {
                    // Les logos sont recharges : anciens types DanCI supprimes (leurs images disparaissent avec eux).
                    ICollection<ElementId> oldLogos = new FilteredElementCollector(doc).OfClass(typeof(ImageType))
                        .Where(x => x.Name.StartsWith(LogoPrefix, StringComparison.Ordinal)).Select(x => x.Id).ToList();
                    if (oldLogos.Count > 0) doc.Delete(oldLogos);
                    var styles = new Styles(doc, false);
                    var logos = new Dictionary<string, ElementId>();
                    look = look ?? new SheetOptions();
                    foreach (ViewSheet sheet in sheets)
                    {
                        PaperFormat format = FormatOf(doc, sheet);
                        ClearDrawing(doc, sheet);
                        DeleteVignettes(doc, sheet);
                        Rearrange(doc, sheet, format, outcome);
                        var scales = sheet.GetAllPlacedViews().Select(id => doc.GetElement(id) as View).Where(v => v != null && !IsDecor(v)).Select(v => v.Scale).Distinct().ToList();
                        string scaleText = scales.Count == 1 ? "1:" + scales[0].ToString(CultureInfo.InvariantCulture) : scales.Count == 0 ? string.Empty : "Diverses";
                        bool table = new FilteredElementCollector(doc, sheet.Id).OfClass(typeof(ScheduleSheetInstance)).Any()
                                     || DanciCurves(doc, sheet).Any(c => c.LineStyle.Name.StartsWith(TablePrefix, StringComparison.Ordinal))
                                     || sheet.GetAllPlacedViews().Any(id => (doc.GetElement(id) as View)?.Name.StartsWith(TableViewPrefix, StringComparison.Ordinal) == true);
                        if (table) scaleText = string.Empty;
                        SheetDrawing drawing = SheetDesign.Build(info, sheet.SheetNumber, sheet.Name, scaleText, format, look.Look, DateTime.Today);
                        Collect(outcome, drawing);
                        Draw(doc, sheet, drawing, styles, logos, outcome);
                        if (drawing.View3DSlot.HasValue) Vignette(doc, sheet, drawing.View3DSlot.Value, outcome);
                        outcome.Updated++;
                        outcome.Sheets.Add(sheet.SheetNumber + " — " + sheet.Name);
                    }
                    FlushSkins(doc);
                    t.Commit();
                }
                catch (Exception ex)
                {
                    if (t.HasStarted() && !t.HasEnded()) t.RollBack();
                    outcome.Updated = 0;
                    outcome.Sheets.Clear();
                    BoqLog.Error("Mise à jour des cartouches annulée.", ex);
                    outcome.Problems.Add("Mise à jour annulée : " + ex.Message + " (détail dans le journal DanCI)");
                }
                finally { pendingSkins = null; }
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

            int alreadyPlaced = 0;
            void Copies(IEnumerable<View> sources, SheetViewKind kind, Func<View, double> order, bool crop, bool skipPlaced = false)
            {
                foreach (View src in sources)
                {
                    // 0.250.0 : une vue deja posee sur une feuille de l'utilisateur est deja « en feuille » : pas recopiee.
                    if (skipPlaced && onSheet.Contains(src.Id)) { alreadyPlaced++; continue; }
                    // 0.250.1 : « {3D} » et autres noms avec des caracteres interdits par Revit ({ } [ ] : ; | < > ? ` ~ \).
                    string name = SheetPlanner.SafeName(Prefix + src.Name);
                    View existing = all.FirstOrDefault(v => v.Name == name && v.ViewType == src.ViewType);
                    if (existing != null && onSheet.Contains(existing.Id)) { outcome.Problems.Add("« " + src.Name + " » est déjà sur une feuille DanCI (copie « " + name + " »)."); continue; }
                    View copy = existing;
                    if (copy == null)
                    {
                        ViewDuplicateOption how = src.CanViewBeDuplicated(ViewDuplicateOption.WithDetailing) ? ViewDuplicateOption.WithDetailing : ViewDuplicateOption.Duplicate;
                        if (!src.CanViewBeDuplicated(how)) { outcome.Problems.Add("« " + src.Name + " » ne peut pas être copiée."); continue; }
                        try
                        {
                            copy = doc.GetElement(src.Duplicate(how)) as View;
                            if (copy == null) continue;
                            copy.Name = Unique(name, names);
                        }
                        catch (Exception ex) when (ex is Autodesk.Revit.Exceptions.ApplicationException || ex is System.ArgumentException || ex is System.InvalidOperationException)
                        {
                            // Une vue qui refuse d'etre copiee ne fait plus annuler toute la mise en feuille.
                            if (copy != null && copy.IsValidObject) { try { doc.Delete(copy.Id); } catch (Exception) { } }
                            outcome.Problems.Add("« " + src.Name + " » non copiée (" + ex.Message + ").");
                            continue;
                        }
                    }
                    // Copie DanCI (nouvelle ou deja la) : cadree sur le batiment, annotations rognees autour.
                    if (crop)
                    {
                        try { CropToBuilding(doc, copy); }
                        catch (Autodesk.Revit.Exceptions.ApplicationException ex) { outcome.Problems.Add("« " + copy.Name + " » : cadrage automatique refusé (" + ex.Message + "), cadrage de la vue d'origine gardé."); }
                    }
                    TightAnnotations(copy);
                    if (kind == SheetViewKind.ThreeD) HideDatums(copy);
                    result.Add((copy, kind, order(src)));
                }
            }

            bool Mine(View v) => v.Name.StartsWith(Prefix, StringComparison.Ordinal);
            if (o.Plans || o.AllViews)
                Copies(all.OfType<ViewPlan>().Where(v => v.ViewType == ViewType.FloorPlan && v.GenLevel != null && v.CanBePrinted && !Mine(v)),
                       SheetViewKind.Plan, v => ((ViewPlan)v).GenLevel.Elevation, true);
            if (o.AllViews)
            {
                // 0.250.0 : plans de plafond, de structure et de surfaces.
                Copies(all.OfType<ViewPlan>().Where(v => (v.ViewType == ViewType.CeilingPlan || v.ViewType == ViewType.EngineeringPlan || v.ViewType == ViewType.AreaPlan)
                                                         && v.GenLevel != null && v.CanBePrinted && !Mine(v)),
                       SheetViewKind.Plan, v => ((ViewPlan)v).GenLevel.Elevation + 0.001, true, true);
            }
            if (o.Sections || o.AllViews)
            {
                List<View> sections = all.OfType<ViewSection>().Where(v => v.ViewType == ViewType.Section && v.CanBePrinted && !Mine(v)).Cast<View>().ToList();
                Copies(sections, SheetViewKind.Section, v => 0, true);
                bool anyDanciSection = all.OfType<ViewSection>().Any(v => v.ViewType == ViewType.Section && Mine(v));
                if (sections.Count == 0 && !anyDanciSection && o.CreateSections)
                    foreach (View s in CreateSections(doc, names, outcome)) { TightAnnotations(s); result.Add((s, SheetViewKind.Section, 0)); }
                else if (sections.Count == 0 && !anyDanciSection)
                    outcome.Problems.Add("Le projet n'a aucune coupe (cochez « Créer 2 coupes » pour que DanCI les crée).");
            }
            if (o.Elevations || o.AllViews)
                Copies(all.OfType<ViewSection>().Where(v => v.ViewType == ViewType.Elevation && v.CanBePrinted && !Mine(v)), SheetViewKind.Elevation, v => 0, true);
            if (o.AllViews)
            {
                // 0.250.0 : details (vues de detail) et vues de dessin, a leur echelle ; toutes les vues 3D de l'utilisateur.
                Copies(all.Where(v => (v.ViewType == ViewType.Detail || v.ViewType == ViewType.DraftingView) && v.CanBePrinted && !Mine(v) && !v.Name.StartsWith("DanCI", StringComparison.Ordinal)),
                       SheetViewKind.Detail, v => v.ViewType == ViewType.Detail ? 0 : 1, false, true);
                Copies(all.OfType<View3D>().Where(v => v.CanBePrinted && !Mine(v) && !v.Name.StartsWith("DanCI", StringComparison.Ordinal)),
                       SheetViewKind.ThreeD, v => 0, false, true);
            }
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
                    if (v3 != null) { HideDatums(v3); result.Add((v3, SheetViewKind.ThreeD, 0)); }
                }
            }
            if (alreadyPlaced > 0)
                outcome.Problems.Add(alreadyPlaced + " vue(s) déjà posée(s) sur vos propres feuilles : laissée(s) où elle(s) sont (elles sont déjà en feuille).");
            return result;
        }

        private static string Unique(string name, HashSet<string> names)
        {
            name = SheetPlanner.SafeName(name);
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
        private static void CropToBuilding(Document doc, View view) => CropToBuilding(doc, view, Extents(doc, view.Id), 1500);

        /// <summary>Cadre la vue sur une boite donnee (+ marge en mm reels) ; faux si pas de boite.</summary>
        private static bool CropToBuilding(Document doc, View view, BoundingBoxXYZ ext, double marginMm)
        {
            if (ext == null) return false;
            BoundingBoxXYZ crop = view.CropBox;
            Transform inv = crop.Transform.Inverse;
            var pts = new List<XYZ>();
            foreach (double x in new[] { ext.Min.X, ext.Max.X })
                foreach (double y in new[] { ext.Min.Y, ext.Max.Y })
                    foreach (double z in new[] { ext.Min.Z, ext.Max.Z })
                        pts.Add(inv.OfPoint(new XYZ(x, y, z)));
            double m = marginMm * Mm;
            view.CropBox = new BoundingBoxXYZ
            {
                Transform = crop.Transform,
                Min = new XYZ(pts.Min(p => p.X) - m, pts.Min(p => p.Y) - m, crop.Min.Z),
                Max = new XYZ(pts.Max(p => p.X) + m, pts.Max(p => p.Y) + m, crop.Max.Z)
            };
            view.CropBoxActive = true;
            view.CropBoxVisible = false;
            return true;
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
            List<Viewport> vps = new FilteredElementCollector(doc, sheet.Id).OfClass(typeof(Viewport)).Cast<Viewport>()
                .Where(v => !IsDecor(doc.GetElement(v.ViewId) as View)).ToList();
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

            private readonly bool table;

            public Styles(Document d, bool tableStyles)
            {
                doc = d;
                table = tableStyles;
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
            public bool IsTable => table;

            public ElementId Line(string hex, int weight, bool paper)
            {
                string name = paper ? StylePaper : (table ? TablePrefix + "trait " : "DanCI trait ") + hex.TrimStart('#').ToUpperInvariant() + " " + weight;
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
                string name = (table ? TablePrefix : TextPrefix) + sizeMm.ToString("0.0", CultureInfo.GetCultureInfo("fr-FR")) + " mm" + (bold ? " gras" : string.Empty) + " " + hex.TrimStart('#').ToUpperInvariant();
                if (cache.TryGetValue(name, out ElementId id)) return id;
                TextNoteType type = new FilteredElementCollector(doc).OfClass(typeof(TextNoteType)).Cast<TextNoteType>().FirstOrDefault(x => x.Name == name)
                    ?? (TextNoteType)textSource.Duplicate(name);
                SetP(type, BuiltInParameter.TEXT_SIZE, sizeMm * Mm);
                SetP(type, BuiltInParameter.TEXT_STYLE_BOLD, bold ? 1 : 0);
                SetP(type, BuiltInParameter.TEXT_BACKGROUND, 1);
                // 0.249.3 : pas de cadre autour du texte, et pas de marge interne (sinon le texte glisse de 2 mm et se chevauche).
                TextTypeClean.NoBorder(type);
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
                string name = (table ? TablePrefix : FillPrefix) + hex.TrimStart('#').ToUpperInvariant();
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
            var ids = new List<ElementId>(DanciCurves(doc, sheet).Where(c => !c.LineStyle.Name.StartsWith(TablePrefix, StringComparison.Ordinal)).Select(c => c.Id));
            ids.AddRange(new FilteredElementCollector(doc, sheet.Id).OfClass(typeof(TextNote)).Cast<TextNote>()
                .Where(x => doc.GetElement(x.GetTypeId())?.Name.StartsWith(TextPrefix, StringComparison.Ordinal) == true).Select(x => x.Id));
            ids.AddRange(new FilteredElementCollector(doc, sheet.Id).OfClass(typeof(FilledRegion)).Cast<FilledRegion>()
                .Where(x => doc.GetElement(x.GetTypeId())?.Name.StartsWith(FillPrefix, StringComparison.Ordinal) == true).Select(x => x.Id));
            ids.AddRange(new FilteredElementCollector(doc, sheet.Id).OfClass(typeof(ImageInstance)).Cast<ImageInstance>()
                .Where(x => doc.GetElement(x.GetTypeId())?.Name.StartsWith(LogoPrefix, StringComparison.Ordinal) == true).Select(x => x.Id));
            ids.AddRange(sheet.GetAllPlacedViews().Select(id => doc.GetElement(id) as View)
                .Where(v => v != null && v.Name.StartsWith(SkinPrefix, StringComparison.Ordinal)).Select(v => v.Id));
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

        /// <summary>
        /// 0.249.1 : Revit refuse les regions remplies directement sur une feuille. Les aplats sont donc dessines dans une
        /// vue de dessin au 1:1 propre a la feuille (« DanCI — Habillage P01 », ou « DanCI — Tableau aciers F01 » pour le
        /// tableau d'aciers), coordonnees = millimetres du papier, posee sans titre et calee exactement sur la feuille.
        /// </summary>
        public const string SkinPrefix = Prefix + "Habillage ", TableViewPrefix = Prefix + "Tableau aciers ";

        /// <summary>Vues posees par DanCI pour l'habillage (aplats, vignette 3D) : jamais rangees comme des vues de projet.</summary>
        private static bool IsDecor(View v) =>
            v != null && (v.Name.StartsWith(SkinPrefix, StringComparison.Ordinal) || v.Name.StartsWith(TableViewPrefix, StringComparison.Ordinal) || v.Name.StartsWith(VignettePrefix, StringComparison.Ordinal));

        private static void DrawFills(Document doc, ViewSheet sheet, SheetDrawing drawing, Styles st, SheetBuildOutcome outcome)
        {
            var fills = drawing.Fills.Where(f => f.Points.Count >= 3).ToList();
            if (fills.Count == 0) return;
            ViewFamilyType type = new FilteredElementCollector(doc).OfClass(typeof(ViewFamilyType)).Cast<ViewFamilyType>().FirstOrDefault(x => x.ViewFamily == ViewFamily.Drafting);
            if (type == null) { Note(outcome, "Pas de type de vue de dessin dans le projet : feuilles dessinées sans aplats de couleur."); return; }
            var names = new HashSet<string>(new FilteredElementCollector(doc).OfClass(typeof(View)).Cast<View>().Select(v => v.Name), StringComparer.OrdinalIgnoreCase);
            ViewDrafting view = ViewDrafting.Create(doc, type.Id);
            view.Name = Unique((st.IsTable ? TableViewPrefix : SkinPrefix) + sheet.SheetNumber, names);
            view.Scale = 1;
            int skipped = 0;
            foreach (DrawFill f in fills)
            {
                // Sommets trop proches fusionnes (Revit refuse les bords plus courts que sa tolerance) ; un aplat refuse est omis.
                List<(double X, double Y)> pts = SheetDesign.CleanPolygon(f.Points);
                if (pts == null) { skipped++; continue; }
                try
                {
                    var loop = new CurveLoop();
                    for (int i = 0; i < pts.Count; i++)
                    {
                        var a = pts[i]; var b = pts[(i + 1) % pts.Count];
                        loop.Append(Line.CreateBound(new XYZ(a.X * Mm, a.Y * Mm, 0), new XYZ(b.X * Mm, b.Y * Mm, 0)));
                    }
                    FilledRegion region = FilledRegion.Create(doc, st.Fill(f.Color), view.Id, new List<CurveLoop> { loop });
                    if (st.InvisibleLines != ElementId.InvalidElementId)
                    {
                        try { region.SetLineStyleId(st.InvisibleLines); } catch (Exception) { /* contour laisse par defaut */ }
                    }
                }
                catch (Autodesk.Revit.Exceptions.ApplicationException) { skipped++; }
            }
            if (skipped > 0) DanCI.BOQ.Core.Diagnostics.BoqLog.Warn("Habillage " + view.Name + " : " + skipped + " aplat(s) trop petit(s) omis.");
            if (pendingSkins == null) doc.Regenerate();
            double minX = fills.Min(f => f.Points.Min(q => q.X)), maxX = fills.Max(f => f.Points.Max(q => q.X));
            double minY = fills.Min(f => f.Points.Min(q => q.Y)), maxY = fills.Max(f => f.Points.Max(q => q.Y));
            var want = new XYZ((minX + maxX) / 2 * Mm, (minY + maxY) / 2 * Mm, 0);
            Viewport vp = Place(doc, sheet.Id, view.Id, want);
            NoTitle(doc, vp);
            // 0.250.3 : pendant une mise en feuille, recentrage fait plus tard pour toutes les feuilles a la fois.
            pendingSkins?.Add((vp.Id, want));
            // 0.250.2 : le calage par « GetModelToProjectionTransforms » echouait toujours sur une vue de dessin
            // (« The view does not return transforms ») et coutait une regeneration par feuille. Vue a 1:1 et cadre
            // centre sur l'etendue des aplats : le centre suffit.
        }

        private static void Draw(Document doc, ViewSheet sheet, SheetDrawing drawing, Styles st, Dictionary<string, ElementId> logos, SheetBuildOutcome outcome)
        {
            // 1. Aplats (dessous), sans contour, dans la vue d'habillage de la feuille.
            if (st.CanFill)
            {
                try { DrawFills(doc, sheet, drawing, st, outcome); }
                catch (Autodesk.Revit.Exceptions.ApplicationException ex) { Note(outcome, "Aplats de couleur non dessinés (" + ex.Message + ") : feuilles faites avec traits et textes seulement."); }
            }
            else Note(outcome, "Le projet n'a pas de motif plein ou de type de région remplie : feuilles dessinées sans aplats de couleur.");

            // 2. Traits.
            foreach (DrawLine l in drawing.Lines)
            {
                // Revit refuse les traits plus courts que sa tolerance (≈ 0,8 mm) : omis plutot que d'annuler toute la feuille.
                if (Math.Sqrt((l.X1 - l.X2) * (l.X1 - l.X2) + (l.Y1 - l.Y2) * (l.Y1 - l.Y2)) < SheetDesign.MinEdgeMm) continue;
                try
                {
                    DetailCurve dc = doc.Create.NewDetailCurve(sheet, Line.CreateBound(new XYZ(l.X1 * Mm, l.Y1 * Mm, 0), new XYZ(l.X2 * Mm, l.Y2 * Mm, 0)));
                    dc.LineStyle = doc.GetElement(st.Line(l.Color, l.Weight, l.PaperEdge)) as GraphicsStyle;
                }
                catch (Autodesk.Revit.Exceptions.ApplicationException ex) { DanCI.BOQ.Core.Diagnostics.BoqLog.Warn("Trait omis sur " + sheet.SheetNumber + " : " + ex.Message); }
            }

            // 3. Textes.
            foreach (DrawText tx in drawing.Texts)
            {
                var opts = new TextNoteOptions(st.Text(Math.Round(tx.SizeMm, 1), tx.Bold, tx.Color)) { HorizontalAlignment = HorizontalTextAlignment.Left, VerticalAlignment = VerticalTextAlignment.Top };
                try { TextNote.Create(doc, sheet.Id, new XYZ(tx.X * Mm, tx.YTop * Mm, 0), tx.Text, opts); }
                catch (Autodesk.Revit.Exceptions.ApplicationException ex) { DanCI.BOQ.Core.Diagnostics.BoqLog.Warn("Texte omis sur " + sheet.SheetNumber + " : " + ex.Message); }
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

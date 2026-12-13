using System;
using System.Collections.Generic;
using System.Linq;
using Autodesk.Revit.DB;
using Autodesk.Revit.UI;
using DanCI.BOQ.Core.Carbon;
using DanCI.BOQ.Core.Diagnostics;

namespace DanCI.BOQ.Addin.Analysis
{
    /// <summary>
    /// 0.240.0 : legende et diagramme du bilan carbone A L'ECRAN DE REVIT, dans le style de la legende de couleurs
    /// des pieces (pastille de couleur + libelle). Revit n'accepte pas de regions remplies dans une vue 3D : la legende
    /// est donc une vue de dessin « DanCI — Légende bilan carbone », affichee en mosaique a cote de la vue 3D coloree.
    /// MODIFIE le modele : une vue de dessin, ses textes et ses regions remplies, quelques types (textes, remplissages
    /// « DanCI CO2 »). Les elements du modele ne sont pas touches. Une seule annulation (Ctrl+Z).
    /// 0.241.0 : la 3D et la legende sont placees ensemble sur la feuille « DanCI-CO2 — Bilan carbone ».
    /// </summary>
    internal static class CarbonLegendView
    {
        public const string ViewName = "DanCI — Légende bilan carbone";
        private const double Mm = 1.0 / 304.8;

        /// <summary>Cree ou redessine la vue de legende. Renvoie la vue, ou null (raison dans <paramref name="problem"/>).</summary>
        public static ViewDrafting Draw(Document doc, CarbonLegendDrawing drawing, out string problem)
        {
            problem = null;
            FillPatternElement solid = new FilteredElementCollector(doc).OfClass(typeof(FillPatternElement)).Cast<FillPatternElement>()
                .FirstOrDefault(f => f.GetFillPattern().IsSolidFill);
            ViewFamilyType draftingType = new FilteredElementCollector(doc).OfClass(typeof(ViewFamilyType)).Cast<ViewFamilyType>()
                .FirstOrDefault(v => v.ViewFamily == ViewFamily.Drafting);
            FilledRegionType anyRegion = new FilteredElementCollector(doc).OfClass(typeof(FilledRegionType)).Cast<FilledRegionType>().FirstOrDefault();
            TextNoteType anyText = doc.GetElement(doc.GetDefaultElementTypeId(ElementTypeGroup.TextNoteType)) as TextNoteType
                ?? new FilteredElementCollector(doc).OfClass(typeof(TextNoteType)).Cast<TextNoteType>().FirstOrDefault();
            if (solid == null || draftingType == null || anyRegion == null || anyText == null)
            {
                problem = "le projet n'a pas de " + (solid == null ? "motif plein" : draftingType == null ? "type de vue de dessin" : anyRegion == null ? "type de région remplie" : "type de texte") + ".";
                return null;
            }

            ViewDrafting view;
            using (var t = new Transaction(doc, "DanCI BOQ — " + ViewName))
            {
                t.Start();
                view = new FilteredElementCollector(doc).OfClass(typeof(ViewDrafting)).Cast<ViewDrafting>()
                    .FirstOrDefault(v => !v.IsTemplate && v.Name == ViewName);
                if (view == null)
                {
                    view = ViewDrafting.Create(doc, draftingType.Id);
                    view.Name = ViewName;
                }
                else
                {
                    // Redessin : on efface seulement ce que DanCI a pose dans SA vue.
                    ICollection<ElementId> old = new FilteredElementCollector(doc, view.Id)
                        .WherePasses(new LogicalOrFilter(new ElementClassFilter(typeof(TextNote)), new ElementClassFilter(typeof(FilledRegion))))
                        .ToElementIds();
                    if (old.Count > 0) doc.Delete(old);
                }
                view.Scale = 1; // millimetres papier = millimetres dessines

                var texts = new Dictionary<LegendTextStyle, ElementId>
                {
                    [LegendTextStyle.Title] = TextType(doc, anyText, "DanCI légende — titre 5 mm", 5.0, true),
                    [LegendTextStyle.Heading] = TextType(doc, anyText, "DanCI légende — en-tête 3 mm", 3.0, true),
                    [LegendTextStyle.Body] = TextType(doc, anyText, "DanCI légende — texte 2,5 mm", 2.5, false),
                    [LegendTextStyle.Note] = TextType(doc, anyText, "DanCI légende — note 1,8 mm", 1.8, false)
                };
                var regions = new Dictionary<string, ElementId>(StringComparer.OrdinalIgnoreCase);

                foreach (LegendBox b in drawing.Boxes)
                {
                    if (!regions.TryGetValue(b.Color, out ElementId typeId))
                    {
                        typeId = RegionType(doc, anyRegion, solid, b.Color);
                        regions[b.Color] = typeId;
                    }
                    double x0 = b.X * Mm, x1 = (b.X + b.Width) * Mm, y0 = -b.Y * Mm, y1 = -(b.Y + b.Height) * Mm;
                    var loop = CurveLoop.Create(new List<Curve>
                    {
                        Line.CreateBound(new XYZ(x0, y0, 0), new XYZ(x1, y0, 0)),
                        Line.CreateBound(new XYZ(x1, y0, 0), new XYZ(x1, y1, 0)),
                        Line.CreateBound(new XYZ(x1, y1, 0), new XYZ(x0, y1, 0)),
                        Line.CreateBound(new XYZ(x0, y1, 0), new XYZ(x0, y0, 0))
                    });
                    FilledRegion.Create(doc, typeId, view.Id, new List<CurveLoop> { loop });
                }
                foreach (LegendText tx in drawing.Texts)
                {
                    var options = new TextNoteOptions(texts[tx.Style])
                    {
                        HorizontalAlignment = HorizontalTextAlignment.Left,
                        VerticalAlignment = VerticalTextAlignment.Top
                    };
                    TextNote.Create(doc, view.Id, new XYZ(tx.X * Mm, -tx.Y * Mm, 0), tx.Text, options);
                }
                t.Commit();
            }
            return view;
        }

        public const string SheetNumber = "DanCI-CO2";
        public const string SheetName = "Bilan carbone";
        private const double Margin = 15 * Mm;

        /// <summary>
        /// 0.241.0 : la vue 3D coloree et la legende sur LA MEME FEUILLE « DanCI-CO2 — Bilan carbone » :
        /// legende en haut a droite, 3D a gauche, mise a l'echelle pour tenir dans la place restante.
        /// Reutilise la feuille si elle existe (relance). Cartouche : le premier du projet (A3 de preference) ;
        /// sans cartouche, la feuille est prevue en A3 paysage. Renvoie null si Revit refuse (raison dans <paramref name="note"/>).
        /// </summary>
        public static ViewSheet PlaceOnSheet(Document doc, View3D view3d, ViewDrafting legend, out string note)
        {
            note = null;
            ViewSheet sheet;
            using (var t = new Transaction(doc, "DanCI BOQ — feuille " + SheetName))
            {
                t.Start();
                sheet = new FilteredElementCollector(doc).OfClass(typeof(ViewSheet)).Cast<ViewSheet>()
                    .FirstOrDefault(v => !v.IsTemplate && v.SheetNumber == SheetNumber);
                if (sheet == null)
                {
                    List<FamilySymbol> blocks = new FilteredElementCollector(doc).OfCategory(BuiltInCategory.OST_TitleBlocks)
                        .WhereElementIsElementType().OfType<FamilySymbol>().ToList();
                    FamilySymbol block = blocks.FirstOrDefault(b => (b.FamilyName + " " + b.Name).IndexOf("A3", StringComparison.OrdinalIgnoreCase) >= 0)
                        ?? blocks.FirstOrDefault();
                    if (block != null && !block.IsActive) block.Activate();
                    sheet = ViewSheet.Create(doc, block?.Id ?? ElementId.InvalidElementId);
                    sheet.SheetNumber = SheetNumber;
                    sheet.Name = SheetName;
                }
                doc.Regenerate();

                // Zone utile de la feuille.
                double minU = 0, minV = 0, maxU = 420 * Mm, maxV = 297 * Mm;
                BoundingBoxUV o = sheet.Outline;
                if (o != null && o.Max.U - o.Min.U > 100 * Mm && o.Max.V - o.Min.V > 100 * Mm)
                {
                    minU = o.Min.U; minV = o.Min.V; maxU = o.Max.U; maxV = o.Max.V;
                }

                // Legende : en haut a droite.
                Viewport legendPort = Port(doc, sheet, legend);
                double legendLeft = maxU - Margin;
                if (legendPort != null)
                {
                    doc.Regenerate();
                    Outline lo = legendPort.GetBoxOutline();
                    double lw = lo.MaximumPoint.X - lo.MinimumPoint.X, lh = lo.MaximumPoint.Y - lo.MinimumPoint.Y;
                    legendPort.SetBoxCenter(new XYZ(maxU - Margin - lw / 2, maxV - Margin - lh / 2, 0));
                    legendLeft = maxU - Margin - lw;
                }
                else
                {
                    note = "la légende est déjà placée sur une autre feuille";
                }

                // 3D : a gauche, a l'echelle qui tient dans la place restante.
                Viewport port3d = Port(doc, sheet, view3d);
                if (port3d != null)
                {
                    double availW = legendLeft - Margin - (minU + Margin), availH = maxV - minV - 2 * Margin;
                    for (int pass = 0; pass < 2; pass++)
                    {
                        doc.Regenerate();
                        Outline bo = port3d.GetBoxOutline();
                        int scale = CarbonLegend.FitScale(bo.MaximumPoint.X - bo.MinimumPoint.X, bo.MaximumPoint.Y - bo.MinimumPoint.Y, view3d.Scale, availW, availH);
                        if (scale == view3d.Scale) break;
                        try { view3d.Scale = scale; }
                        catch (Autodesk.Revit.Exceptions.ApplicationException ex) { BoqLog.Warn("Échelle de la 3D sur la feuille : " + ex.Message); break; }
                    }
                    doc.Regenerate();
                    port3d.SetBoxCenter(new XYZ(minU + Margin + availW / 2, minV + Margin + availH / 2, 0));
                }
                else
                {
                    note = (note == null ? string.Empty : note + " ; ") + "la vue 3D est déjà placée sur une autre feuille";
                }
                t.Commit();
            }
            return sheet;
        }

        /// <summary>Fenetre de la vue sur la feuille (existante ou creee) ; null si la vue est deja sur une autre feuille.</summary>
        private static Viewport Port(Document doc, ViewSheet sheet, View view)
        {
            Viewport found = sheet.GetAllViewports().Select(id => doc.GetElement(id) as Viewport).FirstOrDefault(p => p != null && p.ViewId == view.Id);
            if (found != null) return found;
            return Viewport.CanAddViewToSheet(doc, sheet.Id, view.Id) ? Viewport.Create(doc, sheet.Id, view.Id, XYZ.Zero) : null;
        }

        /// <summary>Ouvre la feuille.</summary>
        public static void ShowSheet(UIApplication app, ViewSheet sheet)
        {
            UIDocument uidoc = app.ActiveUIDocument;
            try { uidoc.ActiveView = sheet; }
            catch (Exception ex) when (ex is Autodesk.Revit.Exceptions.ApplicationException || ex is InvalidOperationException)
            {
                try { uidoc.RequestViewChange(sheet); }
                catch (Autodesk.Revit.Exceptions.ApplicationException ex2) { BoqLog.Warn("Ouverture de la feuille impossible : " + ex.Message + " / " + ex2.Message); }
            }
        }

        /// <summary>Vue 3D coloree et legende cote a cote (mosaique). Si Revit refuse, la legende est ouverte seule.</summary>
        public static void ShowSideBySide(UIApplication app, View view3d, View legend)
        {
            UIDocument uidoc = app.ActiveUIDocument;
            try
            {
                uidoc.ActiveView = view3d;
                uidoc.ActiveView = legend;
                app.PostCommand(RevitCommandId.LookupPostableCommandId(PostableCommand.TileViews));
            }
            catch (Exception ex) when (ex is Autodesk.Revit.Exceptions.ApplicationException || ex is InvalidOperationException)
            {
                BoqLog.Warn("Mosaïque 3D + légende impossible : " + ex.Message);
                try { uidoc.RequestViewChange(legend); }
                catch (Autodesk.Revit.Exceptions.ApplicationException ex2) { BoqLog.Warn("Ouverture de la légende impossible : " + ex2.Message); }
            }
        }

        private static ElementId TextType(Document doc, TextNoteType source, string name, double sizeMm, bool bold)
        {
            TextNoteType type = new FilteredElementCollector(doc).OfClass(typeof(TextNoteType)).Cast<TextNoteType>().FirstOrDefault(x => x.Name == name)
                ?? (TextNoteType)source.Duplicate(name);
            Set(type, BuiltInParameter.TEXT_SIZE, sizeMm * Mm);
            Set(type, BuiltInParameter.TEXT_STYLE_BOLD, bold ? 1 : 0);
            Set(type, BuiltInParameter.TEXT_BACKGROUND, 1); // transparent
            Set(type, BuiltInParameter.LINE_COLOR, 0);      // noir (blanc sur le fond sombre de Revit), quelle que soit la couleur du type d'origine
            return type.Id;
        }

        private static ElementId RegionType(Document doc, FilledRegionType source, FillPatternElement solid, string hex)
        {
            string name = "DanCI CO2 " + hex.TrimStart('#').ToUpperInvariant();
            FilledRegionType type = new FilteredElementCollector(doc).OfClass(typeof(FilledRegionType)).Cast<FilledRegionType>().FirstOrDefault(x => x.Name == name)
                ?? (FilledRegionType)source.Duplicate(name);
            type.ForegroundPatternId = solid.Id;
            type.ForegroundPatternColor = ToRevit(hex);
            try { type.BackgroundPatternId = ElementId.InvalidElementId; }
            catch (Autodesk.Revit.Exceptions.ArgumentException) { /* fond laisse tel quel : le plein le recouvre */ }
            return type.Id;
        }

        private static void Set(Element e, BuiltInParameter bip, double value)
        {
            Parameter p = e.get_Parameter(bip);
            if (p != null && !p.IsReadOnly) p.Set(value);
        }

        private static void Set(Element e, BuiltInParameter bip, int value)
        {
            Parameter p = e.get_Parameter(bip);
            if (p != null && !p.IsReadOnly) p.Set(value);
        }

        private static Color ToRevit(string hex)
        {
            string h = hex.TrimStart('#');
            return new Color(Convert.ToByte(h.Substring(0, 2), 16), Convert.ToByte(h.Substring(2, 2), 16), Convert.ToByte(h.Substring(4, 2), 16));
        }
    }
}

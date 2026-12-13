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
    /// 0.242.0 : utilisee seulement si la legende ne peut pas etre dessinee dans la vue 3D elle-meme (CarbonLegend3D).
    /// </summary>
    internal static class CarbonLegendView
    {
        public const string ViewName = "DanCI — Légende bilan carbone";
        public const string EnergyViewName = "DanCI — Légende énergie grise";
        public const string HeatLossViewName = "DanCI — Légende déperditions";
        private const double Mm = 1.0 / 304.8;

        /// <summary>Cree ou redessine la vue de legende. Renvoie la vue, ou null (raison dans <paramref name="problem"/>).</summary>
        public static ViewDrafting Draw(Document doc, CarbonLegendDrawing drawing, out string problem, string viewName = ViewName)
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
            using (var t = new Transaction(doc, "DanCI BOQ — " + viewName))
            {
                t.Start();
                view = new FilteredElementCollector(doc).OfClass(typeof(ViewDrafting)).Cast<ViewDrafting>()
                    .FirstOrDefault(v => !v.IsTemplate && v.Name == viewName);
                if (view == null)
                {
                    view = ViewDrafting.Create(doc, draftingType.Id);
                    view.Name = viewName;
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
            TextTypeClean.NoBorder(type);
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

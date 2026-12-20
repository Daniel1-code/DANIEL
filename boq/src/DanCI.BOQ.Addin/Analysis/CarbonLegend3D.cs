using System;
using System.Collections.Generic;
using System.Linq;
using Autodesk.Revit.DB;
using DanCI.BOQ.Core.Carbon;

namespace DanCI.BOQ.Addin.Analysis
{
    /// <summary>
    /// 0.242.0 : legende et diagramme du bilan carbone DANS la vue 3D « DanCI — Bilan carbone », a droite du batiment.
    /// Revit refuse les regions remplies dans une vue 3D : les pastilles et les barres sont des textes de caracteres
    /// pleins « █ » de la couleur de la classe. Les textes d'une vue 3D exigent une vue verrouillee : la vue est
    /// verrouillee dans son orientation actuelle (deverrouiller pour tourner peut masquer la legende ; relancer la redessine).
    /// Seulement des annotations de CETTE vue et quelques types de texte « DanCI … 3D » : les elements ne sont pas touches.
    /// </summary>
    internal static class CarbonLegend3D
    {
        private const double Mm = 1.0 / 304.8;
        private const string TypePrefix = "DanCI légende 3D";
        private const string ColorPrefix = "DanCI CO2 3D";
        private const double BodySize = 2.5;

        /// <summary>Dessine la legende ; faux (raison dans <paramref name="problem"/>) si Revit refuse.</summary>
        public static bool Draw(Document doc, View3D view, CarbonLegendDrawing drawing, IEnumerable<long> coloredIds, out string problem)
        {
            problem = null;
            if (view.IsPerspective) { problem = "la vue 3D est en perspective"; return false; }
            TextNoteType source = doc.GetElement(doc.GetDefaultElementTypeId(ElementTypeGroup.TextNoteType)) as TextNoteType
                ?? new FilteredElementCollector(doc).OfClass(typeof(TextNoteType)).Cast<TextNoteType>().FirstOrDefault();
            if (source == null) { problem = "le projet n'a pas de type de texte"; return false; }

            // Boite du batiment (elements colores), dans les axes de la vue.
            XYZ right = view.RightDirection, up = view.UpDirection;
            double minR = double.MaxValue, maxR = double.MinValue, minU = double.MaxValue, maxU = double.MinValue;
            XYZ sum = XYZ.Zero;
            int n = 0;
            foreach (long id in coloredIds)
            {
                BoundingBoxXYZ b = doc.GetElement(new ElementId(id))?.get_BoundingBox(null);
                if (b == null) continue;
                foreach (XYZ c in Corners(b))
                {
                    double r = c.DotProduct(right), u = c.DotProduct(up);
                    minR = Math.Min(minR, r); maxR = Math.Max(maxR, r);
                    minU = Math.Min(minU, u); maxU = Math.Max(maxU, u);
                }
                sum += (b.Min + b.Max) / 2;
                n++;
            }
            if (n == 0) { problem = "aucun élément coloré à côté duquel placer la légende"; return false; }
            XYZ center = sum / n;

            using (var t = new Transaction(doc, "DanCI BOQ — légende dans la 3D"))
            {
                t.Start();
                if (!view.IsLocked)
                {
                    if (!view.CanBeLocked()) { t.RollBack(); problem = "Revit ne peut pas verrouiller cette vue 3D"; return false; }
                    view.SaveOrientationAndLock();
                }
                int scale = CarbonLegend.LegendScale((maxU - minU) / Mm, drawing.Height);
                if (view.Scale != scale)
                {
                    try { view.Scale = scale; } catch (Autodesk.Revit.Exceptions.ApplicationException) { scale = view.Scale; }
                }
                else scale = view.Scale;

                // Redessin : seuls les textes poses par DanCI (types « DanCI … 3D ») sont effaces.
                List<ElementId> old = new FilteredElementCollector(doc, view.Id).OfClass(typeof(TextNote)).Cast<TextNote>()
                    .Where(x => { string tn = doc.GetElement(x.GetTypeId())?.Name ?? string.Empty; return tn.StartsWith(TypePrefix, StringComparison.Ordinal) || tn.StartsWith(ColorPrefix, StringComparison.Ordinal); })
                    .Select(x => x.Id).ToList();
                if (old.Count > 0) doc.Delete(old);

                // Coin haut gauche de la legende : a droite du batiment (ecart de 25 mm papier), en haut.
                double gap = 25 * Mm * scale;
                XYZ origin = center + right * (maxR - center.DotProduct(right) + gap) + up * (maxU - center.DotProduct(up));
                XYZ At(double xMm, double yMm) => origin + right * (xMm * Mm * scale) - up * (yMm * Mm * scale);

                var styles = new Dictionary<LegendTextStyle, ElementId>
                {
                    [LegendTextStyle.Title] = TextType(doc, source, TypePrefix + " — titre", 5.0, true, 0),
                    [LegendTextStyle.Heading] = TextType(doc, source, TypePrefix + " — en-tête", 3.0, true, 0),
                    [LegendTextStyle.Body] = TextType(doc, source, TypePrefix + " — texte", BodySize, false, 0),
                    [LegendTextStyle.Note] = TextType(doc, source, TypePrefix + " — note", 1.8, false, 0)
                };
                var colors = new Dictionary<string, ElementId>(StringComparer.OrdinalIgnoreCase);
                foreach (LegendBox b in drawing.Boxes)
                {
                    if (!colors.TryGetValue(b.Color, out ElementId typeId))
                    {
                        typeId = TextType(doc, source, ColorPrefix + " " + b.Color.TrimStart('#').ToUpperInvariant(), BodySize, false, RevitColor(b.Color));
                        colors[b.Color] = typeId;
                    }
                    Note(doc, view, typeId, At(b.X, b.Y), CarbonLegend.Blocks(b.Width, BodySize));
                }
                foreach (LegendText tx in drawing.Texts)
                    Note(doc, view, styles[tx.Style], At(tx.X, tx.Y), tx.Text);
                t.Commit();
            }
            return true;
        }

        /// <summary>0.249.4 : textes de legende poses par DanCI dans cette vue 3D (vide s'il n'y en a pas).</summary>
        public static List<TextNote> Notes(Document doc, View view) =>
            new FilteredElementCollector(doc, view.Id).OfClass(typeof(TextNote)).Cast<TextNote>()
                .Where(x => { string tn = doc.GetElement(x.GetTypeId())?.Name ?? string.Empty; return tn.StartsWith(TypePrefix, StringComparison.Ordinal) || tn.StartsWith(ColorPrefix, StringComparison.Ordinal); })
                .ToList();

        /// <summary>
        /// 0.249.4 : apres un changement d'echelle de la vue, remet la legende comme si elle avait ete dessinee a la nouvelle
        /// echelle : memes distances sur papier entre ses lignes, et meme ecart de 25 mm papier a droite du batiment.
        /// Le coin haut gauche de la legende est le titre (x = 0, y = 0 du dessin).
        /// </summary>
        public static void Rescale(Document doc, View view, List<TextNote> notes, int oldScale, int newScale)
        {
            if (notes.Count == 0 || oldScale <= 0 || newScale <= 0 || oldScale == newScale) return;
            TextNote title = notes.FirstOrDefault(n => (doc.GetElement(n.GetTypeId())?.Name ?? string.Empty) == TypePrefix + " — titre");
            if (title == null) return;
            XYZ right = view.RightDirection;
            XYZ origin = title.Coord;
            XYZ originNew = origin + right * (25 * Mm * (newScale - oldScale));
            double k = (double)newScale / oldScale;
            foreach (TextNote n in notes)
            {
                XYZ p = n.Coord;
                XYZ target = originNew + (p - origin) * k;
                XYZ delta = target - p;
                if (delta.GetLength() > 1e-9) ElementTransformUtils.MoveElement(doc, n.Id, delta);
            }
        }

        private static void Note(Document doc, View view, ElementId type, XYZ at, string text)
        {
            var o = new TextNoteOptions(type) { HorizontalAlignment = HorizontalTextAlignment.Left, VerticalAlignment = VerticalTextAlignment.Top };
            TextNote.Create(doc, view.Id, at, text, o);
        }

        private static IEnumerable<XYZ> Corners(BoundingBoxXYZ b)
        {
            Transform tr = b.Transform ?? Transform.Identity;
            foreach (double x in new[] { b.Min.X, b.Max.X })
                foreach (double y in new[] { b.Min.Y, b.Max.Y })
                    foreach (double z in new[] { b.Min.Z, b.Max.Z })
                        yield return tr.OfPoint(new XYZ(x, y, z));
        }

        private static ElementId TextType(Document doc, TextNoteType source, string name, double sizeMm, bool bold, int color)
        {
            TextNoteType type = new FilteredElementCollector(doc).OfClass(typeof(TextNoteType)).Cast<TextNoteType>().FirstOrDefault(x => x.Name == name)
                ?? (TextNoteType)source.Duplicate(name);
            Set(type, BuiltInParameter.TEXT_SIZE, sizeMm * Mm);
            Set(type, BuiltInParameter.TEXT_STYLE_BOLD, bold ? 1 : 0);
            Set(type, BuiltInParameter.TEXT_BACKGROUND, 1); // transparent
            Set(type, BuiltInParameter.LINE_COLOR, color);
            Parameter font = type.get_Parameter(BuiltInParameter.TEXT_FONT);
            if (font != null && !font.IsReadOnly) font.Set("Arial"); // contient le caractere plein « █ »
            TextTypeClean.NoBorder(type);
            return type.Id;
        }

        /// <summary>Couleur Revit en entier : rouge + vert*256 + bleu*65536.</summary>
        private static int RevitColor(string hex)
        {
            string h = hex.TrimStart('#');
            int r = Convert.ToInt32(h.Substring(0, 2), 16), g = Convert.ToInt32(h.Substring(2, 2), 16), b = Convert.ToInt32(h.Substring(4, 2), 16);
            return r + (g << 8) + (b << 16);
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
    }
}

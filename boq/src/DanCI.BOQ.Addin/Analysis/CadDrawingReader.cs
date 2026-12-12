using System;
using System.Collections.Generic;
using System.Linq;
using Autodesk.Revit.DB;
using Autodesk.Revit.UI;
using DanCI.BOQ.Core.Takeoff;

namespace DanCI.BOQ.Addin.Analysis
{
    /// <summary>
    /// 0.237.0 : lit un dessin DWG/DXF/DGN importe ou lie dans Revit (ImportInstance), en LECTURE SEULE :
    /// lignes, arcs, polylignes et splines (discretises) par calque, et blocs inseres (nom, calque, point
    /// d'insertion). Coordonnees du modele, en metres, a plat (Z ignore). Rien n'est modifie.
    /// </summary>
    internal static class CadDrawingReader
    {
        private const double FtToM = 0.3048;

        /// <summary>Dessin selectionne, sinon le premier dessin visible dans la vue active.</summary>
        public static PlanDrawing ReadActive(UIDocument uidoc, out string problem)
        {
            problem = null;
            Document doc = uidoc?.Document;
            View view = uidoc?.ActiveView;
            if (doc == null || view == null) { problem = "Aucun projet Revit actif."; return null; }

            ImportInstance target = uidoc.Selection.GetElementIds().Select(id => doc.GetElement(id)).OfType<ImportInstance>().FirstOrDefault();
            List<ImportInstance> inView = new FilteredElementCollector(doc, view.Id).OfClass(typeof(ImportInstance)).Cast<ImportInstance>().ToList();
            if (target == null)
            {
                if (inView.Count == 0)
                {
                    problem = "Aucun dessin DWG dans la vue « " + view.Name + " ». Dans Revit : Insérer › Importer CAO (ou Lier CAO), choisissez le DWG, " +
                              "puis ouvrez la vue qui le montre et recliquez.";
                    return null;
                }
                target = inView[0];
                if (inView.Count > 1)
                    problem = inView.Count + " dessins dans la vue : seul « " + NameOf(doc, target) + " » est lu. Sélectionnez celui voulu dans Revit puis recliquez.";
            }

            var drawing = new PlanDrawing { Name = NameOf(doc, target) };
            var options = new Options { ComputeReferences = false, IncludeNonVisibleObjects = false };
            try { options.View = view; } catch (Autodesk.Revit.Exceptions.ArgumentException) { options.DetailLevel = ViewDetailLevel.Fine; }
            GeometryElement geometry = target.get_Geometry(options);
            if (geometry == null) { problem = "Le dessin « " + drawing.Name + " » n'a pas de géométrie lisible dans cette vue."; return null; }
            int vertices = 0;
            Walk(doc, geometry, Transform.Identity, drawing, ref vertices, 0, true);
            if (drawing.Polylines.Count == 0 && drawing.Blocks.Count == 0)
            {
                problem = "Le dessin « " + drawing.Name + " » ne contient ni ligne ni bloc lisible (calques masqués dans la vue ?).";
                return null;
            }
            return drawing;
        }

        private static string NameOf(Document doc, ImportInstance ii)
        {
            string n = ii.Category?.Name;
            if (string.IsNullOrWhiteSpace(n)) n = doc.GetElement(ii.GetTypeId())?.Name;
            return string.IsNullOrWhiteSpace(n) ? "dessin CAO" : n;
        }

        private static string LayerOf(Document doc, GeometryObject go)
        {
            if (go.GraphicsStyleId == null || go.GraphicsStyleId == ElementId.InvalidElementId) return null;
            var gs = doc.GetElement(go.GraphicsStyleId) as GraphicsStyle;
            return gs?.GraphicsStyleCategory?.Name ?? gs?.Name;
        }

        /// <summary>Parcours recursif ; le premier niveau d'instance est le fichier CAO lui-meme, les suivants sont des blocs.</summary>
        private static void Walk(Document doc, GeometryElement ge, Transform t, PlanDrawing d, ref int vertices, int depth, bool root)
        {
            if (depth > 12) return;
            foreach (GeometryObject go in ge)
            {
                if (vertices > PlanTakeoff.MaxVertices) { d.Truncated = true; return; }
                string layer = LayerOf(doc, go);
                switch (go)
                {
                    case GeometryInstance gi:
                    {
                        Transform inner = t.Multiply(gi.Transform);
                        if (!root)
                        {
                            XYZ o = inner.Origin;
                            d.Blocks.Add(new PlanBlock { Layer = d.LayerIndex(layer), Name = BlockName(doc, gi), X = R(o.X), Y = R(o.Y) });
                        }
                        GeometryElement sym = gi.GetSymbolGeometry();
                        if (sym != null) Walk(doc, sym, inner, d, ref vertices, depth + 1, false);
                        break;
                    }
                    case PolyLine pl:
                    {
                        IList<XYZ> pts = pl.GetCoordinates();
                        bool closed = pts.Count > 3 && pts[0].IsAlmostEqualTo(pts[pts.Count - 1]);
                        AddPoly(d, layer, closed ? pts.Take(pts.Count - 1) : pts, closed, t, ref vertices);
                        break;
                    }
                    case Line ln when ln.IsBound:
                        AddPoly(d, layer, new[] { ln.GetEndPoint(0), ln.GetEndPoint(1) }, false, t, ref vertices);
                        break;
                    case Curve c:
                    {
                        IList<XYZ> pts;
                        try { pts = c.Tessellate(); } catch (Autodesk.Revit.Exceptions.ApplicationException) { break; }
                        bool closed = !c.IsBound || (pts.Count > 3 && pts[0].IsAlmostEqualTo(pts[pts.Count - 1]));
                        if (closed && pts.Count > 1 && pts[0].IsAlmostEqualTo(pts[pts.Count - 1])) pts = pts.Take(pts.Count - 1).ToList();
                        AddPoly(d, layer, pts, closed, t, ref vertices);
                        break;
                    }
                }
            }
        }

        private static string BlockName(Document doc, GeometryInstance gi)
        {
            try
            {
                ElementId id = gi.GetSymbolGeometryId().SymbolId;
                string n = id != null && id != ElementId.InvalidElementId ? doc.GetElement(id)?.Name : null;
                if (!string.IsNullOrWhiteSpace(n)) return n;
            }
            catch (Autodesk.Revit.Exceptions.ApplicationException) { }
            return "Bloc";
        }

        private static void AddPoly(PlanDrawing d, string layer, IEnumerable<XYZ> pts, bool closed, Transform t, ref int vertices)
        {
            var pl = new PlanPolyline { Layer = d.LayerIndex(layer), Closed = closed };
            foreach (XYZ p in pts)
            {
                XYZ q = t.OfPoint(p);
                pl.Points.Add(R(q.X));
                pl.Points.Add(R(q.Y));
            }
            if (pl.Points.Count < 4) return;
            vertices += pl.Points.Count / 2;
            d.Polylines.Add(pl);
        }

        private static double R(double ft) => Math.Round(ft * FtToM, 4);
    }
}

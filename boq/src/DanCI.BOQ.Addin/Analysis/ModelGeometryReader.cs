using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using Autodesk.Revit.DB;
using Autodesk.Revit.DB.Architecture;
using DanCI.BOQ.Core.Diagnostics;
using DanCI.BOQ.Core.Model;

namespace DanCI.BOQ.Addin.Analysis
{
    /// <summary>
    /// Lit la forme 3D des elements du metre pour la maquette 3D interactive (export HTML).
    /// LECTURE SEULE : aucune transaction, le modele n'est pas modifie. Elements des liens RVT places
    /// avec la transformation du lien. Pieces : leur volume (ClosedShell). Familles trop detaillees,
    /// formes illisibles ou budget total depasse : boite englobante (signalee « volume simplifie »).
    /// Unites : pieds Revit convertis en metres.
    /// </summary>
    internal static class ModelGeometryReader
    {
        private const double FeetToMeters = 0.3048;

        /// <summary>Temps maximal de lecture (au-dela : boites englobantes) pour ne pas bloquer Revit sur un tres gros modele.</summary>
        private static readonly TimeSpan Budget = TimeSpan.FromSeconds(90);

        public static ModelGeometry Read(Document doc, IEnumerable<ElementQuantity> quantities, TimeSpan? budget = null, int maxTotalTriangles = ModelGeometry.MaxTotalTriangles)
        {
            TimeSpan limit = budget ?? Budget;
            var geo = new ModelGeometry();
            if (doc == null || quantities == null) return geo;
            var sw = Stopwatch.StartNew();
            var links = new Dictionary<long, (Document Doc, Transform T)>();
            var done = new HashSet<string>(StringComparer.Ordinal);
            int total = 0, boxes = 0, unreadable = 0;
            var options = new Options { DetailLevel = ViewDetailLevel.Medium, ComputeReferences = false, IncludeNonVisibleObjects = false };
            foreach (ElementQuantity q in quantities)
            {
                string key = ModelGeometry.KeyOf(q);
                if (!done.Add(key)) continue;
                try
                {
                    Document src = doc;
                    Transform t = Transform.Identity;
                    ElementRef r = ElementRef.Of(q);
                    if (r.IsLinked)
                    {
                        if (!links.TryGetValue(r.LinkInstanceId.Value, out var link))
                        {
                            var inst = doc.GetElement(new ElementId(r.LinkInstanceId.Value)) as RevitLinkInstance;
                            link = (inst?.GetLinkDocument(), inst?.GetTotalTransform() ?? Transform.Identity);
                            links[r.LinkInstanceId.Value] = link;
                        }
                        if (link.Doc == null) continue;
                        src = link.Doc;
                        t = link.T;
                    }
                    Element e = src.GetElement(new ElementId(q.ElementId));
                    if (e == null) continue;
                    var g = new ElementGeometry { Key = key, Color = Color(src, e), IsSpace = e is SpatialElement };
                    bool detailed = total < maxTotalTriangles && sw.Elapsed < limit;
                    if (detailed)
                    {
                        GeometryElement ge = e is SpatialElement room ? (room as Room)?.ClosedShell : e.get_Geometry(options);
                        if (ge == null || !Collect(ge, t, g) || g.TriangleCount == 0)
                        {
                            g.Positions.Clear();
                            detailed = false;
                        }
                    }
                    if (!detailed)
                    {
                        BoundingBoxXYZ bb = e.get_BoundingBox(null);
                        if (bb == null) { unreadable++; continue; }
                        Box(bb, t, g);
                        g.Simplified = true;
                        boxes++;
                    }
                    total += g.TriangleCount;
                    geo.Add(g);
                }
                catch (Exception ex)
                {
                    unreadable++;
                    BoqLog.Warn("Maquette 3D : forme de l'élément " + q.ElementId + " non lue (" + ex.Message + ").");
                }
            }
            if (boxes > 0) geo.Warnings.Add(boxes.ToString(CultureInfo.InvariantCulture) + " élément(s) montré(s) en volume simplifié (forme très détaillée ou modèle très lourd).");
            if (unreadable > 0) geo.Warnings.Add(unreadable.ToString(CultureInfo.InvariantCulture) + " élément(s) sans forme 3D lisible : absents de la maquette 3D (leurs quantités restent dans le BOQ).");
            BoqLog.Info("Maquette 3D : " + geo.Elements.Count + " éléments, " + total + " triangles, " + sw.ElapsedMilliseconds + " ms.");
            return geo;
        }

        private static bool Collect(GeometryElement ge, Transform t, ElementGeometry g)
        {
            foreach (GeometryObject o in ge)
            {
                if (g.TriangleCount > ModelGeometry.MaxTrianglesPerElement) return false;
                if (o is Solid solid && solid.Faces.Size > 0 && solid.Volume > 1e-9)
                {
                    foreach (Face f in solid.Faces)
                    {
                        Mesh m = f.Triangulate();
                        if (m == null) continue;
                        for (int i = 0; i < m.NumTriangles; i++)
                        {
                            MeshTriangle tr = m.get_Triangle(i);
                            XYZ a = t.OfPoint(tr.get_Vertex(0)), b = t.OfPoint(tr.get_Vertex(1)), c = t.OfPoint(tr.get_Vertex(2));
                            g.AddTriangle(a.X * FeetToMeters, a.Y * FeetToMeters, a.Z * FeetToMeters,
                                          b.X * FeetToMeters, b.Y * FeetToMeters, b.Z * FeetToMeters,
                                          c.X * FeetToMeters, c.Y * FeetToMeters, c.Z * FeetToMeters);
                        }
                    }
                }
                else if (o is GeometryInstance gi)
                {
                    GeometryElement inner = gi.GetInstanceGeometry();
                    if (inner != null && !Collect(inner, t, g)) return false;
                }
            }
            return g.TriangleCount <= ModelGeometry.MaxTrianglesPerElement;
        }

        private static void Box(BoundingBoxXYZ bb, Transform t, ElementGeometry g)
        {
            Transform full = t.Multiply(bb.Transform ?? Transform.Identity);
            double minX = double.MaxValue, minY = double.MaxValue, minZ = double.MaxValue, maxX = double.MinValue, maxY = double.MinValue, maxZ = double.MinValue;
            foreach (double x in new[] { bb.Min.X, bb.Max.X })
            foreach (double y in new[] { bb.Min.Y, bb.Max.Y })
            foreach (double z in new[] { bb.Min.Z, bb.Max.Z })
            {
                XYZ p = full.OfPoint(new XYZ(x, y, z));
                minX = Math.Min(minX, p.X); minY = Math.Min(minY, p.Y); minZ = Math.Min(minZ, p.Z);
                maxX = Math.Max(maxX, p.X); maxY = Math.Max(maxY, p.Y); maxZ = Math.Max(maxZ, p.Z);
            }
            g.AddBox(minX * FeetToMeters, minY * FeetToMeters, minZ * FeetToMeters, maxX * FeetToMeters, maxY * FeetToMeters, maxZ * FeetToMeters);
        }

        /// <summary>Couleur du materiau principal (couleur d'ombrage Revit), sinon couleur de la categorie.</summary>
        private static string Color(Document doc, Element e)
        {
            try
            {
                foreach (ElementId mid in e.GetMaterialIds(false))
                {
                    if (doc.GetElement(mid) is Material mat && mat.Color != null && mat.Color.IsValid)
                        return "#" + mat.Color.Red.ToString("X2") + mat.Color.Green.ToString("X2") + mat.Color.Blue.ToString("X2");
                }
            }
            catch (Exception)
            {
                // couleur de la categorie
            }
            string cat = e.Category?.BuiltInCategory.ToString() ?? string.Empty;
            return cat.Contains("Room") ? "#7FB8E0" : cat.Contains("Wall") ? "#D9D4C7" : cat.Contains("Floor") || cat.Contains("Slab") ? "#BDBDBD" :
                   cat.Contains("Roof") ? "#9C6B4E" : cat.Contains("Window") ? "#9EC3DE" : cat.Contains("Door") ? "#A0785A" :
                   cat.Contains("Rebar") ? "#B04A3A" : cat.Contains("Structural") ? "#B4B4B4" : "#C8CDD6";
        }
    }
}

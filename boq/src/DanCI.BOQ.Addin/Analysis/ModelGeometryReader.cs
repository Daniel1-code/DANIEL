using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.Linq;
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
            var coarseOptions = new Options { DetailLevel = ViewDetailLevel.Coarse, ComputeReferences = false, IncludeNonVisibleObjects = false };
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
                            // 0.222.0 : forme trop detaillee : on essaie le niveau de detail « gros » de Revit (plus
                            // simple, mais vraie forme) avant de la remplacer par une boite (qui deformait les elements
                            // en biais, courbes ou complexes).
                            if (!(e is SpatialElement))
                            {
                                GeometryElement gc = e.get_Geometry(coarseOptions);
                                if (gc != null && Collect(gc, t, g, ModelGeometry.MaxTrianglesPerElement * 4) && g.TriangleCount > 0) detailed = true;
                                else g.Positions.Clear();
                            }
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

        // =====================================================================================================
        // Batiment du tableau de bord (0.140.0) : montrer ce qu'on voit dans la maquette, rien d'autre.
        // =====================================================================================================

        /// <summary>Triangles maximum par element pour le tableau de bord (au-dela : niveau de detail « gros »).</summary>
        private const int BuildingMaxTrianglesPerElement = 60000;

        /// <summary>Triangles maximum pour un element hors metre (mobilier, garde-corps...) (0.222.0).</summary>
        private const int ContextMaxTrianglesPerElement = 12000;

        /// <summary>Categories jamais montrees : volumes d'air, terrain et vegetation, masses, groupes (deja montres par leurs membres)...</summary>
        private static readonly HashSet<BuiltInCategory> NotBuilding = new HashSet<BuiltInCategory>
        {
            BuiltInCategory.OST_Rooms, BuiltInCategory.OST_Areas, BuiltInCategory.OST_MEPSpaces, BuiltInCategory.OST_HVAC_Zones,
            BuiltInCategory.OST_Mass, BuiltInCategory.OST_Planting,
            BuiltInCategory.OST_Entourage, BuiltInCategory.OST_Cameras, BuiltInCategory.OST_IOSModelGroups, BuiltInCategory.OST_RvtLinks,
            BuiltInCategory.OST_SectionBox, BuiltInCategory.OST_PointClouds, BuiltInCategory.OST_Levels, BuiltInCategory.OST_Grids
        };

        /// <summary>Sol du site (0.225.0) : montre s'il a l'emprise du projet (dalle de parking), ecarte si c'est un grand terrain.</summary>
        private static readonly HashSet<BuiltInCategory> GroundCategories = new HashSet<BuiltInCategory>
        {
            BuiltInCategory.OST_Toposolid, BuiltInCategory.OST_Topography, BuiltInCategory.OST_BuildingPad
        };

        /// <summary>
        /// Ordre de lecture des elements hors metre (0.225.0) : l'enveloppe et le gros oeuvre d'abord (toits, dalles, murs,
        /// ossature, escaliers...), puis menuiseries et equipements, puis le reste (mobilier, vehicules, objets du site).
        /// Avant, l'ordre etait celui des numeros d'elements : des voitures tres detaillees pouvaient epuiser le temps de
        /// lecture et le toit n'etait jamais dessine.
        /// </summary>
        internal static int ContextPriority(Element e)
        {
            BuiltInCategory c = BuiltInCategory.INVALID;
            try { c = e?.Category?.BuiltInCategory ?? BuiltInCategory.INVALID; } catch (Exception) { }
            switch (c)
            {
                case BuiltInCategory.OST_Roofs: case BuiltInCategory.OST_Floors: case BuiltInCategory.OST_Walls:
                case BuiltInCategory.OST_StructuralColumns: case BuiltInCategory.OST_Columns: case BuiltInCategory.OST_StructuralFraming:
                case BuiltInCategory.OST_StructuralFoundation: case BuiltInCategory.OST_Ceilings: case BuiltInCategory.OST_CurtainWallPanels:
                case BuiltInCategory.OST_CurtainWallMullions: case BuiltInCategory.OST_Fascia: case BuiltInCategory.OST_Gutter:
                case BuiltInCategory.OST_RoofSoffit: case BuiltInCategory.OST_EdgeSlab: case BuiltInCategory.OST_StructuralTruss:
                    return 0;
                case BuiltInCategory.OST_Toposolid: case BuiltInCategory.OST_Topography: case BuiltInCategory.OST_BuildingPad:
                    return 1;
                case BuiltInCategory.OST_Stairs: case BuiltInCategory.OST_StairsRailing: case BuiltInCategory.OST_Ramps:
                case BuiltInCategory.OST_GenericModel: case BuiltInCategory.OST_StructConnections:
                    return 2;
                case BuiltInCategory.OST_Doors: case BuiltInCategory.OST_Windows:
                    return 3;
                case BuiltInCategory.OST_Furniture: case BuiltInCategory.OST_FurnitureSystems: case BuiltInCategory.OST_Casework:
                case BuiltInCategory.OST_Parking: case BuiltInCategory.OST_Site: case BuiltInCategory.OST_SpecialityEquipment:
                case BuiltInCategory.OST_PlumbingFixtures: case BuiltInCategory.OST_LightingFixtures:
                    return 5;
                default:
                    return 4;
            }
        }

        /// <summary>Categories simples qu'on peut montrer par leur boite si le temps de lecture est epuise.</summary>
        private static readonly HashSet<BuiltInCategory> BoxableCategories = new HashSet<BuiltInCategory>
        {
            BuiltInCategory.OST_Walls, BuiltInCategory.OST_Floors, BuiltInCategory.OST_StructuralColumns, BuiltInCategory.OST_Columns,
            BuiltInCategory.OST_StructuralFraming, BuiltInCategory.OST_StructuralFoundation, BuiltInCategory.OST_Ceilings
        };

        /// <summary>
        /// Vue 3D de reference : la vue 3D par defaut « {3D} » si elle n'a pas de zone de coupe active, sinon une autre vue 3D
        /// sans zone de coupe. Null si aucune : on montre alors seulement les elements du metre (comme avant).
        /// </summary>
        internal static View3D ReferenceView(Document doc)
        {
            try
            {
                List<View3D> views = new FilteredElementCollector(doc).OfClass(typeof(View3D)).Cast<View3D>()
                    .Where(v => v != null && !v.IsTemplate && v.CanBePrinted).ToList();
                bool Usable(View3D v) { try { return !v.IsSectionBoxActive; } catch (Exception) { return false; } }
                // 0.227.0 : d'abord la vue 3D OUVERTE dans Revit (ce que l'utilisateur regarde), si elle n'a pas de zone de coupe.
                // Avant, c'etait toujours « {3D} » : si les murs y etaient masques, ils manquaient au tableau de bord.
                View3D active = null;
                try { active = doc.ActiveView as View3D; } catch (Exception) { }
                if (active != null && !active.IsTemplate && Usable(active)) return active;
                return views.FirstOrDefault(v => v.Name.StartsWith("{3D", StringComparison.Ordinal) && Usable(v))
                       ?? views.FirstOrDefault(v => !v.IsPerspective && Usable(v));
            }
            catch (Exception ex)
            {
                BoqLog.Warn("Bâtiment 3D : vue 3D de référence introuvable (" + ex.Message + ").");
                return null;
            }
        }

        private static bool IsBuildingElement(Element e)
        {
            if (e == null || e.ViewSpecific || e is ElementType || e is RevitLinkInstance || e is SpatialElement) return false;
            Category c = e.Category;
            if (c == null || c.CategoryType != CategoryType.Model) return false;
            try { if (NotBuilding.Contains(c.BuiltInCategory)) return false; } catch (Exception) { }
            return true;
        }

        /// <summary>
        /// Formes du batiment pour le tableau de bord (0.140.0). LECTURE SEULE.
        /// - Avec une vue 3D de reference : seulement ce qui y est VISIBLE (elements caches, categories masquees, filtres,
        ///   phase et variantes de la vue respectes), elements du metre ET autres elements de construction (escaliers,
        ///   garde-corps, murs-rideaux, menuiseries...), avec le niveau de detail et la visibilite de la vue.
        /// - Sans vue : les elements du metre seulement.
        /// Pas de boite de remplacement pour une forme illisible (elle dessinait des blocs qui n'existent pas) ; boite seulement
        /// pour un mur, une dalle, un poteau, une poutre ou une fondation du metre quand le temps de lecture est epuise.
        /// </summary>
        public static ModelGeometry ReadBuilding(Document doc, IEnumerable<ElementQuantity> quantities, TimeSpan limit, int maxTotalTriangles, out string note)
        {
            note = null;
            var geo = new ModelGeometry();
            if (doc == null) return geo;
            var sw = Stopwatch.StartNew();
            List<ElementQuantity> boq = (quantities ?? Enumerable.Empty<ElementQuantity>()).Where(q => q != null).ToList();
            View3D view = ReferenceView(doc);

            // Liens du metre : instance -> (document, transformation, nom de source)
            var links = new Dictionary<long, (Document Doc, Transform T, string Source)>();
            foreach (ElementQuantity q in boq)
            {
                ElementRef r = ElementRef.Of(q);
                if (!r.IsLinked || links.ContainsKey(r.LinkInstanceId.Value)) continue;
                var inst = doc.GetElement(new ElementId(r.LinkInstanceId.Value)) as RevitLinkInstance;
                links[r.LinkInstanceId.Value] = (inst?.GetLinkDocument(), inst?.GetTotalTransform() ?? Transform.Identity, q.SourceDocument ?? string.Empty);
            }

            // Visibilite dans la vue de reference : hote, puis chaque lien du metre.
            HashSet<long> hostVisible = null;
            var linkVisible = new Dictionary<long, HashSet<long>>();
            if (view != null)
            {
                try
                {
                    hostVisible = new HashSet<long>(new FilteredElementCollector(doc, view.Id).WhereElementIsNotElementType().ToElementIds().Select(i => i.Value));
                    foreach (long linkId in links.Keys)
                    {
                        try
                        {
                            if (!hostVisible.Contains(linkId)) { linkVisible[linkId] = new HashSet<long>(); continue; }   // lien masque dans la vue
                            linkVisible[linkId] = new HashSet<long>(new FilteredElementCollector(doc, view.Id, new ElementId(linkId))
                                .WhereElementIsNotElementType().ToElementIds().Select(i => i.Value));
                        }
                        catch (Exception ex)
                        {
                            BoqLog.Warn("Bâtiment 3D : visibilité du lien " + linkId + " non lue (" + ex.Message + ") : tous ses éléments du métré sont montrés.");
                        }
                    }
                }
                catch (Exception ex)
                {
                    BoqLog.Warn("Bâtiment 3D : visibilité de la vue « " + view.Name + " » non lue (" + ex.Message + ").");
                    hostVisible = null;
                    view = null;
                }
            }

            var hostOptions = view != null
                ? new Options { View = view, ComputeReferences = false, IncludeNonVisibleObjects = false }
                : new Options { DetailLevel = ViewDetailLevel.Medium, ComputeReferences = false, IncludeNonVisibleObjects = false };
            var linkOptions = new Options { DetailLevel = ViewDetailLevel.Medium, ComputeReferences = false, IncludeNonVisibleObjects = false };
            var coarse = new Options { DetailLevel = ViewDetailLevel.Coarse, ComputeReferences = false, IncludeNonVisibleObjects = false };

            var done = new HashSet<string>(StringComparer.Ordinal);
            int total = 0, hidden = 0, unreadable = 0, boxes = 0, context = 0, tooDetailed = 0, late = 0;
            var levelCache = new Dictionary<Document, List<(string Name, double Z)>>();
            // 0.227.0 : elements du metre non dessines, par categorie (pour dire QUOI manque : « Murs : 12 masqués »).
            var hiddenByCat = new Dictionary<string, int>(StringComparer.Ordinal);
            var missingByCat = new Dictionary<string, int>(StringComparer.Ordinal);
            void Count(Dictionary<string, int> d, Element el)
            {
                string c = "Autres";
                try { if (el?.Category != null) c = el.Category.Name; } catch (Exception) { }
                d[c] = d.TryGetValue(c, out int n) ? n + 1 : 1;
            }

            void ReadOne(Document src, Element e, Transform t, string key, bool fromBoq, Options opt)
            {
                var g = new ElementGeometry { Key = key, Color = Color(src, e), IsContext = !fromBoq, Priority = fromBoq ? 0 : ContextPriority(e) };
                try { g.IsGround = !fromBoq && e.Category != null && GroundCategories.Contains(e.Category.BuiltInCategory); } catch (Exception) { }
                bool inTime = total < maxTotalTriangles && sw.Elapsed < limit;
                if (inTime)
                {
                    // 0.222.0 : un element hors metre tres detaille (mobilier, garde-corps...) ne doit pas consommer
                    // la place du reste du batiment : plafond plus bas pour lui.
                    int cap = fromBoq ? BuildingMaxTrianglesPerElement : ContextMaxTrianglesPerElement;
                    if (!TryCollect(e, opt, t, g, cap))
                    {
                        g.Positions.Clear();
                        // 0.222.0 : si meme le niveau « gros » est trop detaille, la forme lue est INCOMPLETE
                        // (lecture arretee en cours de route) : elle n'est plus dessinee (trous, morceaux).
                        if (!TryCollect(e, coarse, t, g, cap))
                        {
                            g.Positions.Clear();
                            BuiltInCategory bc = BuiltInCategory.INVALID;
                            try { bc = e.Category?.BuiltInCategory ?? BuiltInCategory.INVALID; } catch (Exception) { }
                            BoundingBoxXYZ fb = fromBoq && BoxableCategories.Contains(bc) && BoxIsFaithful(e) ? e.get_BoundingBox(null) : null;
                            if (fb == null) { tooDetailed++; if (fromBoq) Count(missingByCat, e); return; }
                            Box(fb, t, g);
                            g.Simplified = true;
                            boxes++;
                        }
                    }
                    if (g.TriangleCount == 0)
                    {
                        unreadable++;
                        if (fromBoq) Count(missingByCat, e);
                        return;   // pas de bloc invente
                    }
                }
                else
                {
                    BuiltInCategory bic = BuiltInCategory.INVALID;
                    try { bic = e.Category?.BuiltInCategory ?? BuiltInCategory.INVALID; } catch (Exception) { }
                    // 0.222.0 : la boite n'est fidele que pour un element droit et aligne sur les axes du projet ;
                    // un mur en biais ou courbe, une poutre inclinee devenaient un gros bloc deforme.
                    BoundingBoxXYZ bb = fromBoq && BoxableCategories.Contains(bic) && BoxIsFaithful(e) ? e.get_BoundingBox(null) : null;
                    if (bb == null) { late++; if (fromBoq) Count(missingByCat, e); return; }
                    Box(bb, t, g);
                    g.Simplified = true;
                    boxes++;
                }
                if (!fromBoq) { g.Level = LevelName(src, e, t, levelCache); context++; }
                total += g.TriangleCount;
                geo.Add(g);
            }

            // 1) Elements du metre (en premier : ils comptent).
            foreach (ElementQuantity q in boq)
            {
                string key = ModelGeometry.KeyOf(q);
                if (!done.Add(key)) continue;
                try
                {
                    ElementRef r = ElementRef.Of(q);
                    Document src = doc;
                    Transform t = Transform.Identity;
                    Options opt = hostOptions;
                    if (r.IsLinked)
                    {
                        if (!links.TryGetValue(r.LinkInstanceId.Value, out var link) || link.Doc == null) continue;
                        if (linkVisible.TryGetValue(r.LinkInstanceId.Value, out HashSet<long> vis) && !vis.Contains(q.ElementId))
                        {
                            hidden++;
                            try { Count(hiddenByCat, link.Doc.GetElement(new ElementId(q.ElementId))); } catch (Exception) { }
                            continue;
                        }
                        src = link.Doc;
                        t = link.T;
                        opt = linkOptions;
                    }
                    else if (hostVisible != null && !hostVisible.Contains(q.ElementId))
                    {
                        hidden++;
                        try { Count(hiddenByCat, doc.GetElement(new ElementId(q.ElementId))); } catch (Exception) { }
                        continue;
                    }
                    Element e = src.GetElement(new ElementId(q.ElementId));
                    if (e == null || e is SpatialElement) continue;
                    ReadOne(src, e, t, key, true, opt);
                }
                catch (Exception ex)
                {
                    unreadable++;
                    BoqLog.Warn("Bâtiment 3D : forme de l'élément " + q.ElementId + " non lue (" + ex.Message + ").");
                }
            }

            // 2) Autres elements de construction VISIBLES dans la vue (escaliers, garde-corps, menuiseries non metrees...).
            if (view != null)
            {
                foreach (long id in ByPriority(doc, hostVisible))
                {
                    if (sw.Elapsed >= limit || total >= maxTotalTriangles) break;
                    string key = ModelGeometry.KeyOf(string.Empty, id);
                    if (done.Contains(key)) continue;
                    try
                    {
                        Element e = doc.GetElement(new ElementId(id));
                        if (!IsBuildingElement(e)) continue;
                        done.Add(key);
                        ReadOne(doc, e, Transform.Identity, key, false, hostOptions);
                    }
                    catch (Exception ex) { BoqLog.Warn("Bâtiment 3D : élément " + id + " non lu (" + ex.Message + ")."); }
                }
                foreach (KeyValuePair<long, HashSet<long>> lv in linkVisible)
                {
                    if (!links.TryGetValue(lv.Key, out var link) || link.Doc == null) continue;
                    foreach (long id in ByPriority(link.Doc, lv.Value))
                    {
                        if (sw.Elapsed >= limit || total >= maxTotalTriangles) break;
                        string key = ModelGeometry.KeyOf(link.Source, id);
                        if (done.Contains(key)) continue;
                        try
                        {
                            Element e = link.Doc.GetElement(new ElementId(id));
                            if (!IsBuildingElement(e)) continue;
                            done.Add(key);
                            ReadOne(link.Doc, e, link.T, key, false, linkOptions);
                        }
                        catch (Exception ex) { BoqLog.Warn("Bâtiment 3D : élément " + id + " du lien non lu (" + ex.Message + ")."); }
                    }
                }
            }

            var parts = new List<string>();
            parts.Add(view != null ? "ce qui est visible dans la vue 3D « " + view.Name + " »" : "aucune vue 3D sans zone de coupe trouvée : éléments du métré seulement");
            if (context > 0) parts.Add(context + " élément(s) hors métré montré(s) (escaliers, garde-corps, menuiseries…)");
            string ByCat(Dictionary<string, int> d) => string.Join(", ", d.OrderByDescending(kv => kv.Value).Take(4).Select(kv => kv.Key + " " + kv.Value));
            if (hidden > 0) parts.Add(hidden + " élément(s) du métré masqué(s) dans cette vue, non dessiné(s) (" + ByCat(hiddenByCat) + ")");
            if (unreadable > 0) parts.Add(unreadable + " sans forme lisible, non dessiné(s)");
            if (tooDetailed > 0) parts.Add(tooDetailed + " trop détaillé(s) pour l'affichage, non dessiné(s)");
            if (boxes > 0) parts.Add(boxes + " en volume simplifié (forme trop détaillée ou temps de lecture épuisé)");
            if (late > 0) parts.Add(late + " non dessiné(s) faute de temps ou de place");
            if (missingByCat.Count > 0) parts.Add("du métré non dessiné : " + ByCat(missingByCat));
            if (sw.Elapsed >= limit) parts.Add("lecture arrêtée après " + (int)limit.TotalSeconds + " s");
            note = string.Join(" ; ", parts) + ".";
            BoqLog.Info("Bâtiment 3D : " + note + " " + geo.Elements.Count + " éléments, " + total + " triangles, " + sw.ElapsedMilliseconds + " ms.");
            return geo;
        }

        /// <summary>Identifiants ranges par priorite d'affichage (enveloppe d'abord), puis par numero (ordre stable).</summary>
        private static IEnumerable<long> ByPriority(Document d, IEnumerable<long> ids)
        {
            var list = new List<(long Id, int P)>();
            foreach (long id in ids)
            {
                int p = 4;
                try { p = ContextPriority(d.GetElement(new ElementId(id))); } catch (Exception) { }
                list.Add((id, p));
            }
            return list.OrderBy(x => x.P).ThenBy(x => x.Id).Select(x => x.Id).ToList();
        }

        /// <summary>Lit les solides ET les maillages (objets importes, DirectShape) ; faux si trop detaille.</summary>
        private static bool TryCollect(Element e, Options opt, Transform t, ElementGeometry g, int cap)
        {
            GeometryElement ge = e.get_Geometry(opt);
            return ge != null && CollectBuilding(ge, t, g, cap);
        }

        /// <summary>
        /// Vrai si la boite englobante represente bien l'element : mur ou poutre droit(e) aligne(e) sur X ou Y (a 1° pres),
        /// poteau vertical, dalle / fondation / plafond (plats). Faux pour un element en biais, courbe ou incline.
        /// </summary>
        private static bool BoxIsFaithful(Element e)
        {
            try
            {
                if (e.Location is LocationCurve lc)
                {
                    if (!(lc.Curve is Line line)) return false;          // mur courbe, poutre en arc
                    XYZ d = line.Direction;
                    double ax = Math.Abs(d.X), ay = Math.Abs(d.Y), az = Math.Abs(d.Z);
                    const double tol = 0.0175;                            // ~1 degre
                    if (e is FamilyInstance && az > 1 - tol) return true;  // poteau vertical
                    if (az > tol) return false;                           // poutre inclinee
                    return ax < tol || ay < tol;                           // aligne sur X ou Y
                }
                if (e is FamilyInstance fi)
                {
                    XYZ h = fi.HandOrientation;                            // poteau, semelle : rotation dans le plan
                    return h == null || Math.Abs(h.X) < 0.0175 || Math.Abs(h.Y) < 0.0175;
                }
                return true;                                               // dalle, plafond, fondation de dalle
            }
            catch (Exception) { return false; }
        }

        private static bool CollectBuilding(GeometryElement ge, Transform t, ElementGeometry g, int cap)
        {
            foreach (GeometryObject o in ge)
            {
                if (g.TriangleCount > cap) return false;
                if (o is Solid solid)
                {
                    if (solid.Faces.Size == 0) continue;
                    foreach (Face f in solid.Faces)
                    {
                        Mesh m;
                        try { m = f.Triangulate(); } catch (Exception) { continue; }
                        if (m != null) AddMesh(m, t, g);
                    }
                }
                else if (o is Mesh mesh)
                {
                    AddMesh(mesh, t, g);
                }
                else if (o is GeometryInstance gi)
                {
                    GeometryElement inner = gi.GetInstanceGeometry();
                    if (inner != null && !CollectBuilding(inner, t, g, cap)) return false;
                }
            }
            return g.TriangleCount <= cap;
        }

        private static void AddMesh(Mesh m, Transform t, ElementGeometry g)
        {
            for (int i = 0; i < m.NumTriangles; i++)
            {
                MeshTriangle tr = m.get_Triangle(i);
                XYZ a = t.OfPoint(tr.get_Vertex(0)), b = t.OfPoint(tr.get_Vertex(1)), c = t.OfPoint(tr.get_Vertex(2));
                g.AddTriangle(a.X * FeetToMeters, a.Y * FeetToMeters, a.Z * FeetToMeters,
                              b.X * FeetToMeters, b.Y * FeetToMeters, b.Z * FeetToMeters,
                              c.X * FeetToMeters, c.Y * FeetToMeters, c.Z * FeetToMeters);
            }
        }

        /// <summary>
        /// Niveau d'un element hors metre : son niveau Revit (ou niveau de reference / de base), sinon le niveau le plus haut
        /// sous le bas de l'element. Elements d'un lien : niveaux du lien. Null si le document n'a pas de niveau.
        /// </summary>
        private static string LevelName(Document src, Element e, Transform t, Dictionary<Document, List<(string Name, double Z)>> cache)
        {
            try
            {
                ElementId lid = e.LevelId;
                if (lid == null || lid == ElementId.InvalidElementId)
                {
                    foreach (BuiltInParameter bip in new[] { BuiltInParameter.INSTANCE_REFERENCE_LEVEL_PARAM, BuiltInParameter.FAMILY_LEVEL_PARAM,
                                                             BuiltInParameter.STAIRS_BASE_LEVEL_PARAM, BuiltInParameter.SCHEDULE_LEVEL_PARAM,
                                                             BuiltInParameter.INSTANCE_SCHEDULE_ONLY_LEVEL_PARAM, BuiltInParameter.WALL_BASE_CONSTRAINT })
                    {
                        Parameter p = e.get_Parameter(bip);
                        if (p != null && p.StorageType == StorageType.ElementId && p.AsElementId() != ElementId.InvalidElementId) { lid = p.AsElementId(); break; }
                    }
                }
                if ((lid == null || lid == ElementId.InvalidElementId) && e is FamilyInstance fi && fi.Host != null) lid = fi.Host.LevelId;
                if (lid != null && lid != ElementId.InvalidElementId && src.GetElement(lid) is Level lv) return lv.Name;

                if (!cache.TryGetValue(src, out var levels))
                {
                    levels = new FilteredElementCollector(src).OfClass(typeof(Level)).Cast<Level>().Select(l => (l.Name, l.Elevation)).OrderBy(l => l.Elevation).ToList();
                    cache[src] = levels;
                }
                BoundingBoxXYZ bb = e.get_BoundingBox(null);
                if (bb == null || levels.Count == 0) return null;
                double z = bb.Min.Z + 0.3;   // tolerance ~10 cm (pieds)
                string best = levels[0].Name;
                foreach (var l in levels) if (l.Z <= z) best = l.Name;
                return best;
            }
            catch (Exception)
            {
                return null;
            }
        }

        private static bool Collect(GeometryElement ge, Transform t, ElementGeometry g) => Collect(ge, t, g, ModelGeometry.MaxTrianglesPerElement);

        private static bool Collect(GeometryElement ge, Transform t, ElementGeometry g, int cap)
        {
            foreach (GeometryObject o in ge)
            {
                if (g.TriangleCount > cap) return false;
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
                    if (inner != null && !Collect(inner, t, g, cap)) return false;
                }
            }
            return g.TriangleCount <= cap;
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

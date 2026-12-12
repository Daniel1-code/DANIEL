using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Autodesk.Revit.DB;
using Autodesk.Revit.DB.Structure;
using DanCI.BOQ.Core.Extraction;
using DanCI.BOQ.Core.Model;
using DanCI.BOQ.Core.Reference;

namespace DanCI.BOQ.RevitAdapter.Extraction
{
    /// <summary>
    /// Armatures MODELISEES : jeux de barres (Rebar), barres des armatures surfaciques et
    /// lineaires (RebarInSystem) et treillis soudes (FabricSheet).
    /// Barres : masse = longueur totale du jeu (Rebar.TotalLength, toutes barres comprises) x
    /// masse lineique HA du diametre nominal. Treillis : masse du type de panneau.
    /// Les hotes des armatures sont notes : un element qui porte au moins une armature n'est
    /// jamais estime par ratio.
    /// </summary>
    internal sealed class RebarExtractor
    {
        public const string Name = "Armatures";

        private readonly ElementDescriber describer;

        private readonly IProgressSink progress;

        public RebarExtractor(ElementDescriber describer, IProgressSink progress)
        {
            this.describer = describer;
            this.progress = progress ?? NoProgress.Instance;
        }

        /// <summary>Cles (document|ElementId) des elements qui portent au moins une armature.</summary>
        public HashSet<string> Hosts { get; } = new HashSet<string>(StringComparer.Ordinal);

        public void Extract(ExtractionReport report)
        {
            Document doc = describer.Document;

            List<Element> all = new FilteredElementCollector(doc).OfClass(typeof(Rebar)).WhereElementIsNotElementType()
                .Concat(new FilteredElementCollector(doc).OfClass(typeof(RebarInSystem)).WhereElementIsNotElementType())
                .Concat(new FilteredElementCollector(doc).OfClass(typeof(FabricSheet)).WhereElementIsNotElementType())
                .ToList();

            int index = 0;
            foreach (Element e in all)
            {
                progress.Step("Armatures", ++index, all.Count);
                switch (e)
                {
                    case Rebar r:
                        if (!Skip(r, r.GetHostId(), report)) Try(r, report, () => AddBars(r, r.TotalLength, r.GetHostId(), r.Quantity, report));
                        break;
                    case RebarInSystem ris:
                        if (!Skip(ris, ris.GetHostId(), report)) Try(ris, report, () => AddBars(ris, ris.TotalLength, ris.GetHostId(), null, report));
                        break;
                    case FabricSheet f:
                        if (!Skip(f, f.HostId, report)) Try(f, report, () => AddFabric(f, report));
                        break;
                }
            }
        }

        /// <summary>Une armature est dans la portee si elle y est elle-meme, ou si son hote y est.</summary>
        private bool Skip(Element e, ElementId hostId, ExtractionReport report)
        {
            report.Count(report.ElementsScanned, Name);
            if (ElementDescriber.IsSecondaryOption(e))
            {
                report.Count(report.Skipped, "Option de conception secondaire");
                return true;
            }
            Element host = hostId != null && hostId != ElementId.InvalidElementId ? describer.Document.GetElement(hostId) : null;
            if (!describer.InScope(e) && !describer.InScope(host))
            {
                report.Count(report.Skipped, "Hors de la portée choisie");
                return true;
            }
            if (!describer.PhaseAllows(e, out string status, out string reason))
            {
                report.Count(report.Skipped, "Phase : " + reason);
                return true;
            }
            if (status == PhaseStatus.Demolished)
            {
                report.Count(report.Skipped, "Armature d'un ouvrage démoli");
                return true;
            }
            return false;
        }

        private static void Try(Element e, ExtractionReport report, Action action)
        {
            try
            {
                action();
            }
            catch (Autodesk.Revit.Exceptions.ApplicationException ex)
            {
                report.Note(IssueSeverity.Error, "EXTRACTION_ECHEC",
                    "Armature " + e.Id.Value + " illisible : " + ex.Message, e.Id.Value);
            }
        }

        private void AddBars(Element bar, double totalLengthInternal, ElementId hostId, int? count, ExtractionReport report)
        {
            Document doc = describer.Document;
            var barType = doc.GetElement(bar.GetTypeId()) as RebarBarType;
            double lengthM = RevitUnits.ToMeters(totalLengthInternal);
            int diameterMm = barType != null ? (int)Math.Round(RevitUnits.ToMillimeters(barType.BarNominalDiameter)) : 0;

            ElementQuantity q = Describe(bar, hostId);
            q.Material = barType?.Name ?? string.Empty;
            q.Parameters["DiametreMm"] = diameterMm.ToString(CultureInfo.InvariantCulture);
            q.Parameters["LongueurTotaleM"] = lengthM.ToString("0.###", CultureInfo.InvariantCulture);
            if (count.HasValue)
            {
                q.Parameters["NbBarres"] = count.Value.ToString(CultureInfo.InvariantCulture);
            }
            Schedule(bar, q);

            var fr = CultureInfo.GetCultureInfo("fr-FR");
            if (RebarMass.TryGet(diameterMm, out decimal kgm))
            {
                q.Value = lengthM * (double)kgm;
                q.MethodCode = "TOTAL_LENGTH_X_HA_MASS";
                q.MethodDescription = "Longueur totale du jeu " + lengthM.ToString("0.###", fr) + " m × " +
                                      kgm.ToString("0.###", fr) + " kg/m (HA" + diameterMm + ").";
            }
            else if (diameterMm > 0)
            {
                double theoretical = Math.PI * Math.Pow(diameterMm / 1000.0, 2) / 4.0 * 7850.0;
                q.Value = lengthM * theoretical;
                q.MethodCode = "TOTAL_LENGTH_X_THEORETICAL_MASS";
                q.MethodDescription = "Longueur totale × masse théorique πd²/4 × 7850.";
                q.Reliability = Reliability.Estimated;
                q.Assumption = "Diamètre " + diameterMm + " mm absent de la table HA6–HA40 : masse théorique " +
                               theoretical.ToString("0.###", fr) + " kg/m.";
            }
            else
            {
                q.Value = 0;
                q.MethodCode = "NONE";
                q.MethodDescription = "Diamètre de barre illisible.";
                q.Reliability = Reliability.Missing;
                q.Assumption = "Masse manquante : type de barre sans diamètre lisible.";
            }
            report.Quantities.Add(q);
        }

        /// <summary>
        /// 0.228.0 : donnees de la nomenclature d'aciers faconnes (repere, forme, longueur d'une barre, cotes A, B, C...,
        /// crochets). Lecture seule ; un parametre absent est simplement omis (jamais invente).
        /// Les parametres sont cherches par leur nom interne Revit (Enum.TryParse) pour rester compatibles 2025 a 2027.
        /// </summary>
        private void Schedule(Element bar, ElementQuantity q)
        {
            Document doc = describer.Document;
            Parameter P(string builtIn)
            {
                try { return Enum.TryParse(builtIn, out BuiltInParameter bip) ? bar.get_Parameter(bip) : null; }
                catch (Exception) { return null; }
            }
            string Text(Parameter p)
            {
                if (p == null || !p.HasValue) return null;
                try
                {
                    if (p.StorageType == StorageType.String) return p.AsString();
                    if (p.StorageType == StorageType.ElementId)
                    {
                        ElementId id = p.AsElementId();
                        return id != null && id != ElementId.InvalidElementId ? doc.GetElement(id)?.Name : null;
                    }
                    return p.AsValueString();
                }
                catch (Exception) { return null; }
            }
            void Length(string key, Parameter p)
            {
                try { if (p != null && p.HasValue && p.StorageType == StorageType.Double && p.AsDouble() > 0) q.Parameters[key] = RevitUnits.ToMeters(p.AsDouble()).ToString("0.####", CultureInfo.InvariantCulture); }
                catch (Exception) { }
            }
            void Put(string key, string v) { if (!string.IsNullOrWhiteSpace(v)) q.Parameters[key] = v.Trim(); }

            Put("Repere", Text(P("REBAR_NUMBER")) ?? Text(P("ALL_MODEL_MARK")));
            Put("Forme", Text(P("REBAR_SHAPE")));
            Put("CrochetDebut", Text(P("REBAR_ELEM_HOOK_START_TYPE")));
            Put("CrochetFin", Text(P("REBAR_ELEM_HOOK_END_TYPE")));
            Length("LongueurBarreM", P("REBAR_ELEM_LENGTH"));
            Length("LongueurMinM", P("REBAR_MIN_LENGTH"));
            Length("LongueurMaxM", P("REBAR_MAX_LENGTH"));
            if (!q.Parameters.ContainsKey("NbBarres"))
            {
                try
                {
                    Parameter n = P("REBAR_ELEM_QUANTITY_OF_BARS");
                    if (n != null && n.HasValue && n.StorageType == StorageType.Integer && n.AsInteger() > 0)
                        q.Parameters["NbBarres"] = n.AsInteger().ToString(CultureInfo.InvariantCulture);
                }
                catch (Exception) { }
            }
            // Cotes de la forme : parametres A, B, C... de la barre (forme Revit standard).
            var dims = new List<string>();
            foreach (string letter in new[] { "A", "B", "C", "D", "E", "F", "G", "H", "J", "K", "O", "R" })
            {
                try
                {
                    Parameter p = bar.LookupParameter(letter);
                    if (p != null && p.HasValue && p.StorageType == StorageType.Double && p.AsDouble() > 0)
                        dims.Add(letter + "=" + Math.Round(RevitUnits.ToMillimeters(p.AsDouble())).ToString(CultureInfo.InvariantCulture));
                }
                catch (Exception) { }
            }
            if (dims.Count > 0) q.Parameters["Cotes"] = string.Join(";", dims);
            Trace(bar, q);
        }

        /// <summary>
        /// 0.229.0 : croquis de faconnage. Ligne moyenne de la PREMIERE barre du jeu (crochets compris, plis a angle vif),
        /// ramenee dans son plan, en mm : « x,y x,y ... ». Rien n'est ecrit si la forme est illisible.
        /// </summary>
        private static void Trace(Element bar, ElementQuantity q)
        {
            try
            {
                IList<Curve> curves = null;
                if (bar is Rebar r) curves = r.GetCenterlineCurves(false, false, true, MultiplanarOption.IncludeOnlyPlanarCurves, 0);
                else if (bar is RebarInSystem ris) curves = ris.GetCenterlineCurves(false, false, true);
                if (curves == null || curves.Count == 0) return;
                var pts = new List<XYZ>();
                void Add(XYZ p)
                {
                    if (p != null && (pts.Count == 0 || pts[pts.Count - 1].DistanceTo(p) > 0.5 / 304.8)) pts.Add(p);
                }
                foreach (Curve c in curves)
                {
                    if (c is Line) { Add(c.GetEndPoint(0)); Add(c.GetEndPoint(1)); }
                    else foreach (XYZ p in c.Tessellate()) Add(p);
                }
                if (pts.Count < 2) return;
                XYZ o = pts[0];
                XYZ x = null, y = null;
                foreach (XYZ p in pts.Skip(1)) { XYZ d = p - o; if (d.GetLength() > 1e-6) { x = d.Normalize(); break; } }
                if (x == null) return;
                foreach (XYZ p in pts)
                {
                    XYZ d = p - o;
                    XYZ perp = d - x.Multiply(d.DotProduct(x));
                    if (perp.GetLength() > 1e-4) { y = perp.Normalize(); break; }
                }
                if (y == null) y = (Math.Abs(x.Z) < 0.9 ? XYZ.BasisZ : XYZ.BasisX).CrossProduct(x).Normalize();
                XYZ n = x.CrossProduct(y);
                bool planar = pts.All(p => Math.Abs((p - o).DotProduct(n)) < 5 / 304.8);
                // Au plus 80 points (spirales, cercles) : on garde un point sur k.
                int step = Math.Max(1, (int)Math.Ceiling(pts.Count / 80.0));
                var parts = new List<string>();
                for (int i = 0; i < pts.Count; i += step)
                {
                    XYZ d = pts[i] - o;
                    parts.Add(Math.Round(RevitUnits.ToMillimeters(d.DotProduct(x))).ToString(CultureInfo.InvariantCulture) + "," +
                              Math.Round(RevitUnits.ToMillimeters(d.DotProduct(y))).ToString(CultureInfo.InvariantCulture));
                }
                if ((pts.Count - 1) % step != 0)
                {
                    XYZ d = pts[pts.Count - 1] - o;
                    parts.Add(Math.Round(RevitUnits.ToMillimeters(d.DotProduct(x))).ToString(CultureInfo.InvariantCulture) + "," +
                              Math.Round(RevitUnits.ToMillimeters(d.DotProduct(y))).ToString(CultureInfo.InvariantCulture));
                }
                q.Parameters["Trace"] = string.Join(" ", parts);
                if (!planar) q.Parameters["Trace3D"] = "1";
            }
            catch (Exception) { }   // forme illisible : pas de croquis (jamais invente)
        }

        private void AddFabric(FabricSheet sheet, ExtractionReport report)
        {
            Document doc = describer.Document;
            var type = doc.GetElement(sheet.GetTypeId()) as FabricSheetType;
            ElementQuantity q = Describe(sheet, sheet.HostId);
            q.Material = type?.Name ?? string.Empty;
            double mass = type != null ? UnitUtils.ConvertFromInternalUnits(type.SheetMass, UnitTypeId.Kilograms) : 0;
            if (mass > 0)
            {
                q.Value = mass;
                q.MethodCode = "FABRIC_SHEET_MASS";
                q.MethodDescription = "Masse du panneau de treillis (FabricSheetType.SheetMass).";
            }
            else
            {
                q.Value = 0;
                q.MethodCode = "NONE";
                q.MethodDescription = "Masse du panneau de treillis illisible.";
                q.Reliability = Reliability.Missing;
                q.Assumption = "Masse du treillis manquante : renseigner la masse du type de panneau.";
            }
            report.Quantities.Add(q);
        }

        private ElementQuantity Describe(Element rebar, ElementId hostId)
        {
            ElementQuantity q = describer.Describe(rebar);
            q.Kind = QuantityKinds.Reinforcement;
            q.Unit = BoqUnit.Kilogram;
            Element host = hostId != null && hostId != ElementId.InvalidElementId ? describer.Document.GetElement(hostId) : null;
            if (host != null)
            {
                q.Parameters["HoteCategorie"] = ElementDescriber.CategoryName(host.Category);
                q.Parameters["HoteId"] = host.Id.Value.ToString(CultureInfo.InvariantCulture);
                // 0.228.0 : libelle de l'element porteur pour la nomenclature (type + repere de l'element).
                try
                {
                    string hostType = (describer.Document.GetElement(host.GetTypeId()) as ElementType)?.Name;
                    string hostMark = host.get_Parameter(BuiltInParameter.ALL_MODEL_MARK)?.AsString();
                    string label = string.Join(" ", new[] { hostType, string.IsNullOrWhiteSpace(hostMark) ? null : "(" + hostMark.Trim() + ")" }.Where(x => !string.IsNullOrWhiteSpace(x)));
                    if (label.Length > 0) q.Parameters["HoteLibelle"] = label;
                }
                catch (Exception) { }
                if (string.IsNullOrEmpty(q.Level))
                {
                    q.Level = describer.Describe(host).Level;
                }
                Hosts.Add(RebarRatioRule.HostKey(q.SourceDocument, host.Id.Value));
            }
            else
            {
                q.Parameters["HoteCategorie"] = string.Empty;
            }
            return q;
        }
    }
}

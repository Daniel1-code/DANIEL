using System;
using System.Collections.Generic;
using System.Linq;
using Autodesk.Revit.DB;
using Autodesk.Revit.DB.Structure;
using DanCI.Structural.Core.Steel;
using DanCI.Structural.Core.Units;
using DanCI.Structural.Engine.Steel;

namespace DanCI.Structural.Revit.Steel
{
    /// <summary>Bilan de la generation d'un hangar.</summary>
    public sealed class HangarBuildOutcome
    {
        public List<ElementId> Created { get; } = new List<ElementId>();
        public Dictionary<string, int> Counts { get; } = new Dictionary<string, int>();
        public List<string> Messages { get; } = new List<string>();

        public void Count(string what)
        {
            Counts.TryGetValue(what, out int n);
            Counts[what] = n + 1;
        }
    }

    /// <summary>
    /// Modelise dans Revit un hangar calcule par le moteur : quadrillage, poteaux,
    /// traverses, pannes, sablieres, lisses, potelets, contreventements et semelles.
    ///
    /// Les lignes d'axe du moteur sont calees ici selon les profiles reels :
    /// <list type="bullet">
    /// <item>traverses justifiees au centre, sur la ligne d'axe du portique ;</item>
    /// <item>pannes et sablieres posees SUR la traverse (decalees de h_traverse / 2 selon la
    /// normale au versant) et tournees de la pente, ame perpendiculaire au versant ;</item>
    /// <item>lisses fixees a l'exterieur des poteaux, ame horizontale ;</item>
    /// <item>potelets arretes sous la traverse de pignon ;</item>
    /// <item>poteaux et potelets orientes pour flechir selon leur axe fort.</item>
    /// </list>
    /// Toutes les barres portent le commentaire « DanCI Hangar - role » pour etre
    /// retrouvees et selectionnees ensemble.
    /// </summary>
    public sealed class HangarWriter
    {
        public const string CommentPrefix = "DanCI Hangar";

        private readonly Document _doc;
        private readonly SteelTypeResolver _types;
        private readonly Level _level;
        private readonly XYZ _origin;
        private readonly HangarBuildOutcome _outcome = new HangarBuildOutcome();

        public HangarWriter(Document doc, SteelTypeResolver types, Level level, XYZ origin)
        {
            _doc = doc;
            _types = types;
            _level = level;
            _origin = origin ?? new XYZ(0, 0, level.Elevation);
        }

        /// <summary>A appeler dans une transaction ouverte.</summary>
        public HangarBuildOutcome Write(HangarDesignResult result, HangarGenerationOptions options)
        {
            return Write(result, options, null, null, null);
        }

        /// <summary>
        /// A appeler dans une transaction ouverte. <paramref name="columnBase"/> : type de la
        /// famille de pied de poteau, genere au prealable HORS transaction par
        /// <see cref="ColumnBaseFamilyBuilder.Ensure"/> ; null = pas de pieds.
        /// </summary>
        public HangarBuildOutcome Write(HangarDesignResult result, HangarGenerationOptions options, FamilySymbol columnBase,
                                        FamilySymbol eavesJoint)
        {
            return Write(result, options, columnBase, eavesJoint, null);
        }

        /// <summary>A appeler dans une transaction ouverte, avec les familles d'assemblage generees au prealable.</summary>
        public HangarBuildOutcome Write(HangarDesignResult result, HangarGenerationOptions options, FamilySymbol columnBase,
                                        FamilySymbol eavesJoint, FamilySymbol apexJoint)
        {
            return Write(result, options, columnBase, eavesJoint, apexJoint, null, null);
        }

        /// <summary>
        /// A appeler dans une transaction ouverte. Les types de familles (pied de poteau, jarret,
        /// faitage) sont generes au prealable HORS transaction ; null = element non pose.
        /// </summary>
        /// <param name="cleat">Echantignolle des versants (geometrie inclinee de la pente).</param>
        /// <param name="ridgeCleat">Echantignolle de la panne faitiere (pente nulle).</param>
        public HangarBuildOutcome Write(HangarDesignResult result, HangarGenerationOptions options, FamilySymbol columnBase,
                                        FamilySymbol eavesJoint, FamilySymbol apexJoint, FamilySymbol cleat, FamilySymbol ridgeCleat)
        {
            HangarSettings s = result.Settings;
            HangarLayout layout = result.Layout;
            SteelSection rafter = SectionCatalog.Get(s.RafterSection);
            SteelSection column = SectionCatalog.Get(s.ColumnSection);

            if (options.CreateGrids) WriteGrids(s);

            foreach (HangarMember m in layout.Members)
            {
                switch (m.Role)
                {
                    case HangarMemberRole.Column:
                        if (options.CreateFrames) PlaceColumn(m, flangesAlongX: true);
                        break;
                    case HangarMemberRole.Rafter:
                        if (options.CreateFrames) PlaceBeam(m, m.Start, m.End, StructuralType.Beam, ZJustification.Center, 0);
                        break;
                    case HangarMemberRole.Purlin:
                    case HangarMemberRole.EavesBeam:
                        if (options.CreatePurlins) PlaceOnRoof(m, s, rafter);
                        break;
                    case HangarMemberRole.SideRail:
                        if (options.CreateSideRails) PlaceSideRail(m, s, column);
                        break;
                    case HangarMemberRole.GablePost:
                        if (options.CreateGablePosts) PlaceGablePost(m, s, rafter);
                        break;
                    case HangarMemberRole.RoofBracing:
                    case HangarMemberRole.WallBracing:
                        if (options.CreateBracing) PlaceBeam(m, m.Start, m.End, StructuralType.Brace, ZJustification.Center, 0);
                        break;
                }
            }

            if (options.CreateFootings && !string.IsNullOrEmpty(options.FootingType)) WriteFootings(layout, options);
            if (columnBase != null) WriteColumnBases(layout, columnBase);
            if (eavesJoint != null && result.EavesJoint != null) WriteEavesJoints(layout, s, result.EavesJoint.Geometry, eavesJoint);
            if (apexJoint != null && result.ApexJoint != null) WriteApexJoints(layout, result.ApexJoint.Geometry, apexJoint);
            if (cleat != null && result.PurlinCleat != null) WritePurlinCleats(layout, s, rafter, cleat, ridgeCleat);

            if (_types.MissingColumns.Count > 0)
            {
                _outcome.Messages.Add("Types de POTEAUX introuvables dans le projet et dans la bibliotheque Revit (categorie Poteaux porteurs) : " +
                                      string.Join(", ", _types.MissingColumns) + ".");
            }
            if (_types.MissingFraming.Count > 0)
            {
                _outcome.Messages.Add("Types d'OSSATURE introuvables dans le projet et dans la bibliotheque Revit (categorie Ossature) : " +
                                      string.Join(", ", _types.MissingFraming) + ".");
            }
            if (_types.MissingColumns.Count + _types.MissingFraming.Count > 0)
            {
                _outcome.Messages.Add("Charger les familles de profiles (Inserer > Charger la famille > Ossature " +
                                      "et Poteaux porteurs > Acier ; ronds : une famille d'ossature a section circulaire " +
                                      "dont le type s'appelle par exemple « Rond 20 » ou « RD20 ») avec les types manquants, puis relancer : " +
                                      "les barres deja creees peuvent etre supprimees en filtrant sur le commentaire « " +
                                      CommentPrefix + " ».");
            }
            return _outcome;
        }

        // ------------------------------------------------------------------ barres

        private void PlaceColumn(HangarMember m, bool flangesAlongX)
        {
            FamilySymbol symbol = _types.Column(m.Section);
            if (symbol == null) return;
            FamilyInstance fi = Create(Line.CreateBound(ToXyz(m.Start), ToXyz(m.End)), symbol, StructuralType.Column, m);
            if (fi == null) return;
            Orient(fi, SectionCatalog.Find(m.Section), ToXyz(m.Start), flangesAlongX);
        }

        private void PlaceGablePost(HangarMember m, HangarSettings s, SteelSection rafter)
        {
            // Le potelet s'arrete sous la traverse : h_traverse / 2 mesure perpendiculairement
            // au versant, soit h / (2 cos alpha) a la verticale.
            double cut = rafter.HeightMm / 2.0 / Math.Cos(s.PitchRad);
            var top = new Point3(m.End.X, m.End.Y, m.End.Z - cut);
            var trimmed = new HangarMember { Role = m.Role, Start = m.Start, End = top, Section = m.Section, Index = m.Index };
            FamilySymbol symbol = _types.Column(m.Section);
            if (symbol == null) return;
            FamilyInstance fi = Create(Line.CreateBound(ToXyz(trimmed.Start), ToXyz(trimmed.End)), symbol, StructuralType.Column, m);
            if (fi == null) return;
            // Le vent sur le pignon fait flechir le potelet dans le plan perpendiculaire au
            // pignon : semelles paralleles a la file (axe Y).
            Orient(fi, SectionCatalog.Find(m.Section), ToXyz(m.Start), flangesAlongX: false);
        }

        private void PlaceOnRoof(HangarMember m, HangarSettings s, SteelSection rafter)
        {
            // Normale exterieure au versant, selon le cote du faitage.
            bool ridge = Math.Abs(m.Start.Y - s.SpanMm / 2.0) < 1.0;
            bool left = m.Start.Y < s.SpanMm / 2.0;
            double sin = Math.Sin(s.PitchRad), cos = Math.Cos(s.PitchRad);
            double offset = rafter.HeightMm / 2.0;
            double ny = ridge ? 0 : left ? -sin : sin;
            double nz = ridge ? 1 : cos;
            var a = new Point3(m.Start.X, m.Start.Y + ny * offset, m.Start.Z + nz * offset);
            var b = new Point3(m.End.X, m.End.Y + ny * offset, m.End.Z + nz * offset);
            // Rotation de section : ame perpendiculaire au versant. La panne faitiere reste droite.
            double rotation = ridge ? 0 : left ? s.PitchRad : -s.PitchRad;
            PlaceBeam(m, a, b, StructuralType.Beam, ZJustification.Bottom, rotation);
        }

        private void PlaceSideRail(HangarMember m, HangarSettings s, SteelSection column)
        {
            SteelSection rail = SectionCatalog.Find(m.Section);
            double outward = m.Start.Y < s.SpanMm / 2.0 ? -1 : 1;
            double offset = column.HeightMm / 2.0 + (rail?.HeightMm ?? 0) / 2.0;
            var a = new Point3(m.Start.X, m.Start.Y + outward * offset, m.Start.Z);
            var b = new Point3(m.End.X, m.End.Y + outward * offset, m.End.Z);
            // Ame horizontale : la lisse flechit sous le vent selon son axe fort.
            PlaceBeam(m, a, b, StructuralType.Beam, ZJustification.Center, Math.PI / 2);
        }

        private void PlaceBeam(HangarMember m, Point3 a, Point3 b, StructuralType type, ZJustification z, double rotation)
        {
            FamilySymbol symbol = _types.Framing(m.Section);
            if (symbol == null) return;
            FamilyInstance fi = Create(Line.CreateBound(ToXyz(a), ToXyz(b)), symbol, type, m);
            if (fi == null) return;
            SetInt(fi, BuiltInParameter.Z_JUSTIFICATION, (int)z);
            if (rotation != 0) SetDouble(fi, BuiltInParameter.STRUCTURAL_BEND_DIR_ANGLE, rotation);
            if (type == StructuralType.Brace)
            {
                // Un tirant s'assemble sur gousset : il ne doit pas se raccourcir sur les profiles.
                try
                {
                    StructuralFramingUtils.DisallowJoinAtEnd(fi, 0);
                    StructuralFramingUtils.DisallowJoinAtEnd(fi, 1);
                }
                catch (Autodesk.Revit.Exceptions.ApplicationException)
                {
                }
            }
        }

        private FamilyInstance Create(Curve curve, FamilySymbol symbol, StructuralType type, HangarMember m)
        {
            try
            {
                if (!symbol.IsActive) symbol.Activate();
                FamilyInstance fi = _doc.Create.NewFamilyInstance(curve, symbol, _level, type);
                string role = Documentation.RoleName(m.Role);
                SetString(fi, BuiltInParameter.ALL_MODEL_INSTANCE_COMMENTS, CommentPrefix + " - " + role);
                _outcome.Created.Add(fi.Id);
                _outcome.Count(role);
                return fi;
            }
            catch (Exception ex)
            {
                _outcome.Messages.Add(string.Format("{0} {1} non cree : {2}", Documentation.RoleName(m.Role), m.Section, ex.Message));
                return null;
            }
        }

        /// <summary>
        /// Oriente un poteau pour qu'il flechisse selon son axe fort. L'orientation propre de
        /// chaque famille n'est pas connue a l'avance : on la lit sur l'encombrement de
        /// l'instance placee (largeur b selon X ou selon Y) et on tourne de 90 degres si besoin.
        /// Pour les HE presque carres (|h - b| &lt; 5 %), l'encombrement ne permet pas de
        /// conclure : l'orientation est laissee et signalee.
        /// </summary>
        private void Orient(FamilyInstance fi, SteelSection section, XYZ basePoint, bool flangesAlongX)
        {
            if (section == null) return;
            if (Math.Abs(section.HeightMm - section.WidthMm) / Math.Max(section.HeightMm, section.WidthMm) < 0.05)
            {
                if (!_ambiguousWarned)
                {
                    _outcome.Messages.Add(section.Name + " : hauteur et largeur trop proches pour verifier l'orientation " +
                                          "automatiquement ; controler que l'ame des poteaux est dans le plan des portiques.");
                    _ambiguousWarned = true;
                }
                return;
            }
            _doc.Regenerate();
            BoundingBoxXYZ box = fi.get_BoundingBox(null);
            if (box == null) return;
            double dx = box.Max.X - box.Min.X, dy = box.Max.Y - box.Min.Y;
            // Semelles selon X : l'encombrement selon X vaut b, selon Y vaut h (> b).
            bool flangesCurrentlyAlongX = dy > dx;
            if (flangesCurrentlyAlongX != flangesAlongX)
            {
                ElementTransformUtils.RotateElement(_doc, fi.Id, Line.CreateBound(basePoint, basePoint + XYZ.BasisZ), Math.PI / 2);
            }
        }

        private bool _ambiguousWarned;

        // ----------------------------------------------------------- quadrillage

        private void WriteGrids(HangarSettings s)
        {
            double over = 2000;
            var existing = new HashSet<string>(new FilteredElementCollector(_doc).OfClass(typeof(Grid)).Cast<Grid>().Select(g => g.Name));
            for (int i = 0; i <= s.BayCount; i++)
            {
                double x = i * s.BaySpacingMm;
                Grid(existing, (i + 1).ToString(), new Point3(x, -over, 0), new Point3(x, s.SpanMm + over, 0));
            }
            Grid(existing, "A", new Point3(-over, 0, 0), new Point3(s.LengthMm + over, 0, 0));
            Grid(existing, "B", new Point3(-over, s.SpanMm, 0), new Point3(s.LengthMm + over, s.SpanMm, 0));
        }

        private void Grid(HashSet<string> existing, string name, Point3 a, Point3 b)
        {
            if (existing.Contains(name))
            {
                _outcome.Messages.Add("La file « " + name + " » existe deja : elle n'est pas recreee.");
                return;
            }
            try
            {
                XYZ pa = ToXyz(a), pb = ToXyz(b);
                Autodesk.Revit.DB.Grid g = Autodesk.Revit.DB.Grid.Create(_doc, Line.CreateBound(new XYZ(pa.X, pa.Y, _level.Elevation), new XYZ(pb.X, pb.Y, _level.Elevation)));
                g.Name = name;
                existing.Add(name);
                _outcome.Created.Add(g.Id);
                _outcome.Count("File");
            }
            catch (Exception ex)
            {
                _outcome.Messages.Add("File « " + name + " » non creee : " + ex.Message);
            }
        }

        // ------------------------------------------------------- pieds de poteaux

        /// <summary>
        /// Pose la famille de pied de poteau sous chaque poteau de portique. L'axe X local de la
        /// famille (hauteur du profile) est tourne selon Y, plan des portiques.
        /// </summary>
        private void WriteColumnBases(HangarLayout layout, FamilySymbol symbol)
        {
            if (!symbol.IsActive) symbol.Activate();
            foreach (HangarMember m in layout.OfRole(HangarMemberRole.Column))
            {
                try
                {
                    XYZ at = ToXyz(m.Start);
                    FamilyInstance fi = _doc.Create.NewFamilyInstance(at, symbol, _level, StructuralType.NonStructural);
                    ElementTransformUtils.RotateElement(_doc, fi.Id, Line.CreateBound(at, at + XYZ.BasisZ), Math.PI / 2);
                    SetString(fi, BuiltInParameter.ALL_MODEL_INSTANCE_COMMENTS, CommentPrefix + " - Pied de poteau");
                    _outcome.Created.Add(fi.Id);
                    _outcome.Count("Pied de poteau");
                }
                catch (Exception ex)
                {
                    _outcome.Messages.Add("Pied de poteau non pose : " + ex.Message);
                }
            }
        }

        // ----------------------------------------------------------------- jarrets

        /// <summary>
        /// Pose le jarret a chaque angle : origine de la famille au haut de la platine, sur la face
        /// interieure du poteau ; X local tourne vers la traverse (+Y a gauche, -Y a droite).
        /// </summary>
        private void WriteEavesJoints(HangarLayout layout, HangarSettings s, Eurocodes.EC3.EavesJointGeometry g, FamilySymbol symbol)
        {
            if (!symbol.IsActive) symbol.Activate();
            double hc = g.Column.HeightMm;
            double rise = hc / 2 * Math.Tan(s.PitchRad) + g.RafterDepthVerticalMm / 2 + g.TopExtensionMm;
            foreach (HangarMember m in layout.OfRole(HangarMemberRole.Column))
            {
                try
                {
                    bool left = m.End.Y < s.SpanMm / 2;
                    double dir = left ? 1 : -1;
                    var p = new Point3(m.End.X, m.End.Y + dir * hc / 2, m.End.Z + rise);
                    XYZ at = ToXyz(p);
                    FamilyInstance fi = _doc.Create.NewFamilyInstance(at, symbol, _level, StructuralType.NonStructural);
                    SetOffset(fi, at.Z - _level.Elevation);
                    ElementTransformUtils.RotateElement(_doc, fi.Id, Line.CreateBound(at, at + XYZ.BasisZ), dir * Math.PI / 2);
                    SetString(fi, BuiltInParameter.ALL_MODEL_INSTANCE_COMMENTS, CommentPrefix + " - Jarret");
                    _outcome.Created.Add(fi.Id);
                    _outcome.Count("Jarret");
                }
                catch (Exception ex)
                {
                    _outcome.Messages.Add("Jarret non pose : " + ex.Message);
                }
            }
        }

        /// <summary>
        /// Pose le faitage de chaque portique : origine de la famille au haut des platines, sur le
        /// plan de contact ; X local tourne le long des traverses (Y du batiment).
        /// </summary>
        private void WriteApexJoints(HangarLayout layout, Eurocodes.EC3.ApexJointGeometry g, FamilySymbol symbol)
        {
            if (!symbol.IsActive) symbol.Activate();
            double rise = g.RafterDepthVerticalMm / 2 + g.TopExtensionMm;
            foreach (HangarConnection c in layout.Connections.Where(x => x.Kind == ConnectionKind.Apex))
            {
                try
                {
                    var p = new Point3(c.Location.X, c.Location.Y, c.Location.Z + rise);
                    XYZ at = ToXyz(p);
                    FamilyInstance fi = _doc.Create.NewFamilyInstance(at, symbol, _level, StructuralType.NonStructural);
                    SetOffset(fi, at.Z - _level.Elevation);
                    ElementTransformUtils.RotateElement(_doc, fi.Id, Line.CreateBound(at, at + XYZ.BasisZ), Math.PI / 2);
                    SetString(fi, BuiltInParameter.ALL_MODEL_INSTANCE_COMMENTS, CommentPrefix + " - Faitage");
                    _outcome.Created.Add(fi.Id);
                    _outcome.Count("Faitage");
                }
                catch (Exception ex)
                {
                    _outcome.Messages.Add("Faitage non pose : " + ex.Message);
                }
            }
        }

        /// <summary>
        /// Pose une echantignolle a chaque croisement panne-traverse : origine sur le dessus de la
        /// traverse, sous l'axe de la panne. La famille a son bas de pente vers +Y local : versant
        /// droit tel quel, versant gauche tourne de 180 degres ; faitiere avec la famille a pente nulle.
        /// </summary>
        private void WritePurlinCleats(HangarLayout layout, HangarSettings s, SteelSection rafter, FamilySymbol cleat, FamilySymbol ridgeCleat)
        {
            if (!cleat.IsActive) cleat.Activate();
            if (ridgeCleat != null && !ridgeCleat.IsActive) ridgeCleat.Activate();
            double sin = Math.Sin(s.PitchRad), cos = Math.Cos(s.PitchRad);
            double half = rafter.HeightMm / 2;
            foreach (HangarConnection c in layout.Connections.Where(x => x.Kind == ConnectionKind.PurlinCleat))
            {
                bool ridge = Math.Abs(c.Location.Y - s.SpanMm / 2) < 1.0;
                if (ridge && ridgeCleat == null) continue;
                bool left = c.Location.Y < s.SpanMm / 2;
                try
                {
                    double ny = ridge ? 0 : left ? -sin : sin, nz = ridge ? 1 : cos;
                    var p = new Point3(c.Location.X, c.Location.Y + ny * half, c.Location.Z + nz * half);
                    XYZ at = ToXyz(p);
                    FamilyInstance fi = _doc.Create.NewFamilyInstance(at, ridge ? ridgeCleat : cleat, _level, StructuralType.NonStructural);
                    SetOffset(fi, at.Z - _level.Elevation);
                    if (left) ElementTransformUtils.RotateElement(_doc, fi.Id, Line.CreateBound(at, at + XYZ.BasisZ), Math.PI);
                    SetString(fi, BuiltInParameter.ALL_MODEL_INSTANCE_COMMENTS, CommentPrefix + " - Echantignolle");
                    _outcome.Created.Add(fi.Id);
                    _outcome.Count("Echantignolle");
                }
                catch (Exception ex)
                {
                    _outcome.Messages.Add("Echantignolle non posee : " + ex.Message);
                }
            }
        }

        /// <summary>Hauteur d'une famille posee sur un niveau, si Revit ne l'a pas deduite du point.</summary>
        private static void SetOffset(FamilyInstance fi, double feet)
        {
            foreach (BuiltInParameter id in new[] { BuiltInParameter.INSTANCE_FREE_HOST_OFFSET_PARAM, BuiltInParameter.INSTANCE_ELEVATION_PARAM })
            {
                Parameter p = fi.get_Parameter(id);
                if (p != null && !p.IsReadOnly && Math.Abs(p.AsDouble() - feet) > 1e-6)
                {
                    p.Set(feet);
                    return;
                }
            }
        }

        // -------------------------------------------------------------- semelles

        private void WriteFootings(HangarLayout layout, HangarGenerationOptions options)
        {
            FamilySymbol symbol = _types.Footing(options.FootingType);
            if (symbol == null)
            {
                _outcome.Messages.Add("Type de semelle « " + options.FootingType + " » introuvable.");
                return;
            }
            if (!symbol.IsActive) symbol.Activate();
            foreach (Point3 p in layout.Footings)
            {
                try
                {
                    XYZ at = ToXyz(new Point3(p.X, p.Y, -options.FootingTopDepthMm));
                    FamilyInstance fi = _doc.Create.NewFamilyInstance(at, symbol, _level, StructuralType.Footing);
                    SetString(fi, BuiltInParameter.ALL_MODEL_INSTANCE_COMMENTS, CommentPrefix + " - Semelle");
                    _outcome.Created.Add(fi.Id);
                    _outcome.Count("Semelle");
                }
                catch (Exception ex)
                {
                    _outcome.Messages.Add("Semelle non creee en " + p + " : " + ex.Message);
                }
            }
        }

        // ---------------------------------------------------------------- outils

        private XYZ ToXyz(Point3 p)
        {
            return new XYZ(_origin.X + UnitConverter.MmToFeet(p.X),
                           _origin.Y + UnitConverter.MmToFeet(p.Y),
                           _origin.Z + UnitConverter.MmToFeet(p.Z));
        }

        private static void SetString(Element e, BuiltInParameter id, string value)
        {
            Parameter p = e.get_Parameter(id);
            if (p != null && !p.IsReadOnly) p.Set(value);
        }

        private static void SetInt(Element e, BuiltInParameter id, int value)
        {
            Parameter p = e.get_Parameter(id);
            if (p != null && !p.IsReadOnly) p.Set(value);
        }

        private static void SetDouble(Element e, BuiltInParameter id, double value)
        {
            Parameter p = e.get_Parameter(id);
            if (p != null && !p.IsReadOnly) p.Set(value);
        }

        /// <summary>Libelles des roles, identiques a ceux de la note de calcul.</summary>
        private static class Documentation
        {
            public static string RoleName(HangarMemberRole role) =>
                DanCI.Structural.Documentation.Reports.HangarReport.RoleName(role);
        }
    }
}

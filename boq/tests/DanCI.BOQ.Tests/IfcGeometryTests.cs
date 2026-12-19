using System;
using System.Collections.Generic;
using System.Linq;
using DanCI.BOQ.Core.Ifc;
using DanCI.BOQ.Core.Model;
using Xunit;

namespace DanCI.BOQ.Tests
{
    /// <summary>Formes 3D IFC (0.252.0, DanCI autonome) : unites, placements, extrusions, faces, types repetes, cles.</summary>
    public class IfcGeometryTests
    {
        private const string Head = @"ISO-10303-21;
HEADER;
FILE_NAME('geo.ifc','2027-01-10T10:00:00',(''),(''),'IFC','Test','');
FILE_SCHEMA(('IFC4'));
ENDSEC;
DATA;
#2=IFCUNITASSIGNMENT((#3));
#3=IFCSIUNIT(*,.LENGTHUNIT.,.MILLI.,.METRE.);
#5=IFCCARTESIANPOINT((0.,0.,0.));
#6=IFCAXIS2PLACEMENT3D(#5,$,$);
#7=IFCLOCALPLACEMENT($,#6);
#8=IFCCARTESIANPOINT((0.,0.,3000.));
#9=IFCAXIS2PLACEMENT3D(#8,$,$);
#10=IFCLOCALPLACEMENT(#7,#9);
#11=IFCBUILDINGSTOREY('0s',$,'R+1',$,$,#10,$,$,.ELEMENT.,3000.);
";
        private const string Tail = @"ENDSEC;
END-ISO-10303-21;
";

        private static (double X0, double Y0, double Z0, double X1, double Y1, double Z1) Bounds(ElementGeometry g)
        {
            double x0 = double.MaxValue, y0 = double.MaxValue, z0 = double.MaxValue, x1 = double.MinValue, y1 = double.MinValue, z1 = double.MinValue;
            for (int i = 0; i < g.Positions.Count; i += 3)
            {
                x0 = Math.Min(x0, g.Positions[i]); x1 = Math.Max(x1, g.Positions[i]);
                y0 = Math.Min(y0, g.Positions[i + 1]); y1 = Math.Max(y1, g.Positions[i + 1]);
                z0 = Math.Min(z0, g.Positions[i + 2]); z1 = Math.Max(z1, g.Positions[i + 2]);
            }
            return (x0, y0, z0, x1, y1, z1);
        }

        private const string Wall = @"
#20=IFCWALL('0w',$,'Mur',$,$,#21,#30,$,.STANDARD.);
#21=IFCLOCALPLACEMENT(#10,#22);
#22=IFCAXIS2PLACEMENT3D(#23,$,$);
#23=IFCCARTESIANPOINT((1000.,2000.,0.));
#30=IFCPRODUCTDEFINITIONSHAPE($,$,(#31,#39));
#31=IFCSHAPEREPRESENTATION(#99,'Body','SweptSolid',(#32));
#32=IFCEXTRUDEDAREASOLID(#33,#36,#38,2800.);
#33=IFCRECTANGLEPROFILEDEF(.AREA.,$,#34,5000.,200.);
#34=IFCAXIS2PLACEMENT2D(#35,$);
#35=IFCCARTESIANPOINT((2500.,100.));
#36=IFCAXIS2PLACEMENT3D(#5,$,$);
#38=IFCDIRECTION((0.,0.,1.));
#39=IFCSHAPEREPRESENTATION(#99,'Axis','Curve2D',(#40));
#40=IFCPOLYLINE((#5,#8));
#70=IFCRELCONTAINEDINSPATIALSTRUCTURE('0c',$,$,$,(#20),#11);
#80=IFCSTYLEDITEM(#32,(#81),$);
#81=IFCSURFACESTYLE($,.BOTH.,(#82));
#82=IFCSURFACESTYLERENDERING(#83,0.,$,$,$,$,$,$,.NOTDEFINED.);
#83=IFCCOLOURRGB($,1.,0.,0.);
";

        [Fact]
        public void Mur_extrude_en_mm_place_en_metres_avec_niveau_couleur_et_cle_du_metre()
        {
            IfcStepReader ifc = IfcStepReader.FromText(Head + Wall + Tail);
            ModelGeometry geo = IfcGeometryReader.Read(ifc);

            ElementGeometry g = Assert.Single(geo.Elements.Values);
            Assert.Equal(ModelGeometry.KeyOf(new ElementQuantity { SourceDocument = "IFC : geo.ifc", ElementId = 20 }), g.Key);
            Assert.Equal("R+1", g.Level);
            Assert.Equal("#FF0000", g.Color);
            Assert.False(g.IsContext);
            Assert.Equal(12, g.TriangleCount); // boite : 2 + 2 faces + 4 cotes x 2
            var b = Bounds(g);
            Assert.Equal(1.0, b.X0, 6); Assert.Equal(6.0, b.X1, 6);
            Assert.Equal(2.0, b.Y0, 6); Assert.Equal(2.2, b.Y1, 6);
            Assert.Equal(3.0, b.Z0, 6); Assert.Equal(5.8, b.Z1, 6);
        }

        [Fact]
        public void Element_hors_metre_marque_contexte()
        {
            IfcStepReader ifc = IfcStepReader.FromText(Head + Wall + Tail);
            ModelGeometry geo = IfcGeometryReader.Read(ifc, new HashSet<long> { 999 });
            Assert.True(Assert.Single(geo.Elements.Values).IsContext);
        }

        [Fact]
        public void Rotation_du_placement_appliquee()
        {
            // Mur tourne de 90 degres : sa longueur (5 m) part selon Y.
            string text = Head + Wall.Replace("#22=IFCAXIS2PLACEMENT3D(#23,$,$);", "#22=IFCAXIS2PLACEMENT3D(#23,$,#24);\n#24=IFCDIRECTION((0.,1.,0.));") + Tail;
            ElementGeometry g = Assert.Single(IfcGeometryReader.Read(IfcStepReader.FromText(text)).Elements.Values);
            var b = Bounds(g);
            Assert.Equal(0.2, b.X1 - b.X0, 6);
            Assert.Equal(5.0, b.Y1 - b.Y0, 6);
        }

        [Fact]
        public void Ensemble_de_triangles_et_brep_a_facettes()
        {
            string text = Head + @"
#20=IFCSLAB('0s',$,'Dalle',$,$,#7,#30,$,.FLOOR.);
#30=IFCPRODUCTDEFINITIONSHAPE($,$,(#31));
#31=IFCSHAPEREPRESENTATION(#99,'Body','Tessellation',(#32));
#32=IFCTRIANGULATEDFACESET(#33,$,.T.,((1,2,3),(1,3,4)),$);
#33=IFCCARTESIANPOINTLIST3D(((0.,0.,0.),(4000.,0.,0.),(4000.,3000.,0.),(0.,3000.,0.)));
#40=IFCCOLUMN('0c',$,'Poteau',$,$,#7,#41,$,.COLUMN.);
#41=IFCPRODUCTDEFINITIONSHAPE($,$,(#42));
#42=IFCSHAPEREPRESENTATION(#99,'Body','Brep',(#43));
#43=IFCFACETEDBREP(#44);
#44=IFCCLOSEDSHELL((#45));
#45=IFCFACE((#46));
#46=IFCFACEOUTERBOUND(#47,.T.);
#47=IFCPOLYLOOP((#48,#49,#50,#51,#52));
#48=IFCCARTESIANPOINT((0.,0.,0.));
#49=IFCCARTESIANPOINT((1000.,0.,0.));
#50=IFCCARTESIANPOINT((1000.,1000.,0.));
#51=IFCCARTESIANPOINT((500.,400.,0.));
#52=IFCCARTESIANPOINT((0.,1000.,0.));
" + Tail;
            ModelGeometry geo = IfcGeometryReader.Read(IfcStepReader.FromText(text));
            ElementGeometry slab = geo.Elements["IFC : geo.ifc|20"];
            Assert.Equal(2, slab.TriangleCount);
            Assert.Equal(4.0, Bounds(slab).X1, 6);
            ElementGeometry col = geo.Elements["IFC : geo.ifc|40"];
            Assert.Equal(3, col.TriangleCount); // pentagone concave -> 3 triangles
        }

        [Fact]
        public void Type_repete_place_par_element_mappe()
        {
            string text = Head + @"
#20=IFCFURNISHINGELEMENT('0f',$,'Table',$,$,#7,#30,$);
#30=IFCPRODUCTDEFINITIONSHAPE($,$,(#31));
#31=IFCSHAPEREPRESENTATION(#99,'Body','MappedRepresentation',(#32));
#32=IFCMAPPEDITEM(#33,#36);
#33=IFCREPRESENTATIONMAP(#6,#34);
#34=IFCSHAPEREPRESENTATION(#99,'Body','SweptSolid',(#35));
#35=IFCBLOCK(#6,1000.,1000.,1000.);
#36=IFCCARTESIANTRANSFORMATIONOPERATOR3D($,$,#37,$,$);
#37=IFCCARTESIANPOINT((10000.,0.,0.));
" + Tail;
            ElementGeometry g = Assert.Single(IfcGeometryReader.Read(IfcStepReader.FromText(text)).Elements.Values);
            var b = Bounds(g);
            Assert.Equal(10.0, b.X0, 6);
            Assert.Equal(11.0, b.X1, 6);
            Assert.Equal(3, g.Priority);
        }

        [Fact]
        public void Volee_sans_metre_rattachee_a_l_escalier_du_metre()
        {
            string text = Head + @"
#20=IFCSTAIR('0st',$,'Escalier',$,$,#7,$,$,.STRAIGHT_RUN_STAIR.);
#21=IFCSTAIRFLIGHT('0fl',$,'Volee',$,$,#7,#30,$,$,$,$,$,.STRAIGHT.);
#22=IFCRELAGGREGATES('0a',$,$,$,#20,(#21));
#30=IFCPRODUCTDEFINITIONSHAPE($,$,(#31));
#31=IFCSHAPEREPRESENTATION(#99,'Body','SweptSolid',(#32));
#32=IFCEXTRUDEDAREASOLID(#33,$,#38,200.);
#33=IFCCIRCLEPROFILEDEF(.AREA.,$,$,500.);
#38=IFCDIRECTION((0.,0.,1.));
" + Tail;
            ModelGeometry geo = IfcGeometryReader.Read(IfcStepReader.FromText(text), new HashSet<long> { 20 });
            ElementGeometry g = Assert.Single(geo.Elements.Values);
            Assert.Equal("IFC : geo.ifc|20", g.Key);
            Assert.False(g.IsContext);
            var b = Bounds(g);
            Assert.Equal(1.0, b.X1 - b.X0, 2);
            Assert.Equal(0.2, b.Z1 - b.Z0, 6);
        }

        [Fact]
        public void Forme_inconnue_signalee_sans_rien_inventer()
        {
            string text = Head + @"
#20=IFCWALL('0w',$,'Mur',$,$,#7,#30,$,.STANDARD.);
#30=IFCPRODUCTDEFINITIONSHAPE($,$,(#31));
#31=IFCSHAPEREPRESENTATION(#99,'Body','AdvancedBrep',(#32));
#32=IFCADVANCEDBREP(#33);
#40=IFCOPENINGELEMENT('0o',$,'Trou',$,$,#7,#41,$,$);
#41=IFCPRODUCTDEFINITIONSHAPE($,$,(#42));
#42=IFCSHAPEREPRESENTATION(#99,'Body','SweptSolid',(#43));
#43=IFCBLOCK(#6,1000.,1000.,1000.);
" + Tail;
            ModelGeometry geo = IfcGeometryReader.Read(IfcStepReader.FromText(text));
            Assert.Empty(geo.Elements);
            Assert.Contains(geo.Warnings, w => w.Contains("IFCADVANCEDBREP"));
        }

        [Fact]
        public void Profil_quelconque_en_polyligne_et_unite_metre()
        {
            string text = (Head + @"
#20=IFCSLAB('0s',$,'Dalle',$,$,#7,#30,$,.FLOOR.);
#30=IFCPRODUCTDEFINITIONSHAPE($,$,(#31));
#31=IFCSHAPEREPRESENTATION(#99,'Body','SweptSolid',(#32));
#32=IFCEXTRUDEDAREASOLID(#33,$,#38,0.2);
#33=IFCARBITRARYCLOSEDPROFILEDEF(.AREA.,$,#34);
#34=IFCPOLYLINE((#40,#41,#42,#43,#44,#40));
#40=IFCCARTESIANPOINT((0.,0.));
#41=IFCCARTESIANPOINT((6.,0.));
#42=IFCCARTESIANPOINT((6.,4.));
#43=IFCCARTESIANPOINT((3.,4.));
#44=IFCCARTESIANPOINT((3.,2.));
#38=IFCDIRECTION((0.,0.,-1.));
" + Tail).Replace(".MILLI.", "$");
            ElementGeometry g = Assert.Single(IfcGeometryReader.Read(IfcStepReader.FromText(text)).Elements.Values);
            var b = Bounds(g);
            Assert.Equal(6.0, b.X1, 6);
            Assert.Equal(-0.2, b.Z0, 6);
            Assert.Equal(0.0, b.Z1, 6);
            Assert.Equal(2 * 3 + 2 * 5, g.TriangleCount); // 2 x 3 triangles (pentagone) + 5 cotes x 2
        }
        [Fact]
        public void Profil_troue_cadre_de_fenetre_sans_remplir_le_trou()
        {
            string text = (Head + @"
#20=IFCWINDOW('0w',$,'Fenetre',$,$,#7,#30,$,1000.,1000.,$,$,$);
#30=IFCPRODUCTDEFINITIONSHAPE($,$,(#31));
#31=IFCSHAPEREPRESENTATION(#99,'Body','SweptSolid',(#32));
#32=IFCEXTRUDEDAREASOLID(#33,$,#38,0.1);
#33=IFCARBITRARYPROFILEDEFWITHVOIDS(.AREA.,$,#34,(#35));
#34=IFCPOLYLINE((#40,#41,#42,#43,#40));
#35=IFCPOLYLINE((#44,#45,#46,#47,#44));
#40=IFCCARTESIANPOINT((0.,0.));
#41=IFCCARTESIANPOINT((1.,0.));
#42=IFCCARTESIANPOINT((1.,1.));
#43=IFCCARTESIANPOINT((0.,1.));
#44=IFCCARTESIANPOINT((0.1,0.1));
#45=IFCCARTESIANPOINT((0.9,0.1));
#46=IFCCARTESIANPOINT((0.9,0.9));
#47=IFCCARTESIANPOINT((0.1,0.9));
#38=IFCDIRECTION((0.,0.,1.));
" + Tail).Replace(".MILLI.", "$");
            ElementGeometry g = Assert.Single(IfcGeometryReader.Read(IfcStepReader.FromText(text)).Elements.Values);
            // Aire du dessus = 1 - 0,8 x 0,8 = 0,36 m2 : le trou n'est pas rempli.
            double top = 0;
            var p = g.Positions;
            for (int i = 0; i < p.Count; i += 9)
            {
                if (Math.Abs(p[i + 2] - 0.1) > 1e-9 || Math.Abs(p[i + 5] - 0.1) > 1e-9 || Math.Abs(p[i + 8] - 0.1) > 1e-9) continue;
                top += Math.Abs((p[i + 3] - p[i]) * (p[i + 7] - p[i + 1]) - (p[i + 6] - p[i]) * (p[i + 4] - p[i + 1])) / 2;
            }
            Assert.Equal(0.36, top, 6);
        }
        [Fact]
        public void Formes_IFC_reliees_au_BOQ_pour_la_maquette_3D_HTML()
        {
            // Le mur metre de l'echantillon IFC recoit une forme : la maquette 3D des exports le reconnait.
            string text = IfcTests.Sample
                .Replace("#20=IFCWALL('0w1',$,'Mur 1',$,'Voile BA 20',$,$,$,.STANDARD.);",
                    "#20=IFCWALL('0w1',$,'Mur 1',$,'Voile BA 20',#900,#901,$,.STANDARD.);\n" +
                    "#900=IFCLOCALPLACEMENT($,#902);\n#902=IFCAXIS2PLACEMENT3D(#903,$,$);\n#903=IFCCARTESIANPOINT((0.,0.,0.));\n" +
                    "#901=IFCPRODUCTDEFINITIONSHAPE($,$,(#904));\n#904=IFCSHAPEREPRESENTATION($,'Body','SweptSolid',(#905));\n" +
                    "#905=IFCEXTRUDEDAREASOLID(#906,$,#907,3000.);\n#906=IFCRECTANGLEPROFILEDEF(.AREA.,$,$,5000.,200.);\n#907=IFCDIRECTION((0.,0.,1.));");
            IfcStepReader ifc = IfcStepReader.FromText(text);
            IfcExtraction x = IfcQuantityExtractor.Extract(ifc);
            BoqResult boq = new DanCI.BOQ.Core.Engine.BoqEngine().Build(x.Quantities, TestData.Config());
            ModelGeometry geo = IfcGeometryReader.Read(ifc, new HashSet<long>(x.Quantities.Select(q => q.ElementId)));

            ElementGeometry wall = Assert.Single(geo.Elements.Values);
            Assert.Equal("RDC", wall.Level);
            Assert.Equal(5.0, Bounds(wall).X1 - Bounds(wall).X0, 6);   // mm -> m
            var ctx = new DanCI.BOQ.Export.ExportContext { Boq = boq, Geometry = geo };
            Assert.True(DanCI.BOQ.Export.Viewer3D.BoqViewer3DWriter.CanWrite(ctx));
            var model = DanCI.BOQ.Core.Dashboard.BuildingModel3D.Build(geo, x.Quantities, new[] { "RDC", "Etage 1" });
            Assert.False(model.IsEmpty);
            Assert.Equal("RDC", model.Levels[0].Level);
        }
    }
}

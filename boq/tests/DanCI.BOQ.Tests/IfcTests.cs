using System;
using System.IO;
using System.Linq;
using DanCI.BOQ.Core.Ifc;
using DanCI.BOQ.Core.Model;
using Xunit;

namespace DanCI.BOQ.Tests
{
    /// <summary>Metre IFC : lecture STEP, unites, niveaux, materiaux, quantites de base, natures DanCI, BOQ.</summary>
    public class IfcTests
    {
        public const string Sample = @"ISO-10303-21;
HEADER;
FILE_DESCRIPTION(('ViewDefinition [ReferenceView]'),'2;1');
FILE_NAME('immeuble_test.ifc','2027-01-10T10:00:00',('Archi'),('Bureau'),'IFC','ArchiCAD 27','');
FILE_SCHEMA(('IFC4'));
ENDSEC;
DATA;
#1=IFCPROJECT('0proj',$,'Immeuble R+1',$,$,'Immeuble R+1 B\X2\00E9\X0\ton',$,$,#2);
#2=IFCUNITASSIGNMENT((#3,#4,#5,#6));
#3=IFCSIUNIT(*,.LENGTHUNIT.,.MILLI.,.METRE.);
#4=IFCSIUNIT(*,.AREAUNIT.,$,.SQUARE_METRE.);
#5=IFCSIUNIT(*,.VOLUMEUNIT.,$,.CUBIC_METRE.);
#6=IFCSIUNIT(*,.MASSUNIT.,.KILO.,.GRAM.);
#10=IFCBUILDINGSTOREY('0rdc',$,'RDC',$,$,$,$,$,.ELEMENT.,0.);
#11=IFCBUILDINGSTOREY('0r1',$,'Etage 1',$,$,$,$,$,.ELEMENT.,3200.);
/* mur beton */
#20=IFCWALL('0w1',$,'Mur 1',$,'Voile BA 20',$,$,$,.STANDARD.);
#21=IFCMATERIAL('B\X2\00E9\X0\ton C25/30',$,$);
#22=IFCRELASSOCIATESMATERIAL('0m1',$,$,$,(#20,#40),#21);
#23=IFCELEMENTQUANTITY('0q1',$,'Qto_WallBaseQuantities',$,$,(#24,#25,#26));
#24=IFCQUANTITYLENGTH('Length',$,$,5000.,$);
#25=IFCQUANTITYAREA('NetSideArea',$,$,15.,$);
#26=IFCQUANTITYVOLUME('NetVolume',$,$,3.,$);
#27=IFCRELDEFINESBYPROPERTIES('0r1',$,$,$,(#20),#23);
/* mur en blocs */
#30=IFCWALL('0w2',$,'Mur 2',$,'Bloc 20',$,$,$,.STANDARD.);
#31=IFCMATERIAL('Parpaing 20',$,$);
#32=IFCRELASSOCIATESMATERIAL('0m2',$,$,$,(#30),#31);
#33=IFCELEMENTQUANTITY('0q2',$,'Qto_WallBaseQuantities',$,$,(#34));
#34=IFCQUANTITYAREA('NetSideArea',$,$,22.5,$);
#35=IFCRELDEFINESBYPROPERTIES('0r2',$,$,$,(#30),#33);
/* dalle beton a l'etage */
#40=IFCSLAB('0s1',$,'Dalle',$,'Dalle 20',$,$,$,.FLOOR.);
#41=IFCELEMENTQUANTITY('0q3',$,'Qto_SlabBaseQuantities',$,$,(#42,#43));
#42=IFCQUANTITYAREA('NetArea',$,$,50.,$);
#43=IFCQUANTITYVOLUME('NetVolume',$,$,10.,$);
#44=IFCRELDEFINESBYPROPERTIES('0r3',$,$,$,(#40),#41);
/* poteau acier : masse dans un jeu de proprietes (Tekla) */
#50=IFCCOLUMN('0c1',$,'HEA200',$,'HEA200',$,$,$,.COLUMN.);
#51=IFCMATERIAL('S355',$,$);
#52=IFCRELASSOCIATESMATERIAL('0m3',$,$,$,(#50),#51);
#53=IFCPROPERTYSET('0p1',$,'Tekla Quantity',$,(#54));
#54=IFCPROPERTYSINGLEVALUE('Weight',$,IFCMASSMEASURE(126.5),$);
#55=IFCRELDEFINESBYPROPERTIES('0r4',$,$,$,(#50),#53);
/* porte, et une poutre sans quantite */
#60=IFCDOOR('0d1',$,'Porte',$,'P90',$,$,$,2100.,900.,.DOOR.,$,$);
#61=IFCBEAM('0b1',$,'Poutre',$,'Poutre 20x40',$,$,$,.BEAM.);
#70=IFCRELCONTAINEDINSPATIALSTRUCTURE('0c',$,$,$,(#20,#30,#50,#60,#61),#10);
#71=IFCRELCONTAINEDINSPATIALSTRUCTURE('0c2',$,$,$,(#40),#11);
ENDSEC;
END-ISO-10303-21;
";

        [Fact]
        public void Lecture_STEP_et_echappements()
        {
            IfcStepReader r = IfcStepReader.FromText(Sample);
            Assert.Equal("IFC4", r.Schema);
            Assert.Equal("immeuble_test.ifc", r.FileName);
            Assert.Equal("Béton C25/30", r.Entities[21].Str(0));
            Assert.Equal("3200", IfcStepReader.AsString(r.Entities[11].Arg(9)));
            Assert.Equal("STANDARD", r.Entities[20].Enum(8));
            Assert.Equal(126.5, IfcStepReader.AsNumber(r.Entities[54].Arg(2)));
            Assert.Equal("l'IFC", IfcStepReader.FromText("DATA;\n#1=IFCLABEL('l''IFC');\nENDSEC;").Entities[1].Str(0));
        }

        [Fact]
        public void Quantites_DanCI_depuis_l_IFC()
        {
            IfcExtraction x = IfcQuantityExtractor.Extract(IfcStepReader.FromText(Sample));
            Assert.Equal("Immeuble R+1 Béton", x.ProjectName);
            Assert.Equal(3.2, x.LevelElevations["Etage 1"]);                 // mm -> m
            ElementQuantity Of(string kind, long id) => x.Quantities.Single(q => q.Kind == kind && q.ElementId == id);

            ElementQuantity wall = Of(QuantityKinds.ConcreteVolume, 20);
            Assert.Equal(3.0, wall.Value);
            Assert.Equal("OST_Walls", wall.Category);
            Assert.Equal("RDC", wall.Level);
            Assert.Equal("Béton C25/30", wall.Material);
            Assert.Equal(Reliability.Measured, wall.Reliability);
            Assert.Equal(30.0, Of(QuantityKinds.Formwork, 20).Value);         // 2 faces, estime
            Assert.Equal(Reliability.Estimated, Of(QuantityKinds.Formwork, 20).Reliability);

            Assert.Equal(22.5, Of(QuantityKinds.Masonry, 30).Value);
            Assert.Equal(10.0, Of(QuantityKinds.ConcreteVolume, 40).Value);   // materiau partage avec le mur
            Assert.Equal("Etage 1", Of(QuantityKinds.ConcreteVolume, 40).Level);
            Assert.Equal(126.5, Of(QuantityKinds.StructuralSteel, 50).Value);
            Assert.Equal(1.0, Of(QuantityKinds.Count, 60).Value);
            Assert.Equal("OST_Doors", Of(QuantityKinds.Count, 60).Category);

            Assert.DoesNotContain(x.Quantities, q => q.ElementId == 61);      // poutre sans quantite : signalee, pas inventee
            Assert.Equal(1, x.WithoutQuantities);
            Assert.Contains(x.Notes, n => n.Code == "IFC_SANS_QUANTITES" && n.Message.Contains("Ossature"));
        }

        [Fact]
        public void BOQ_complet_depuis_l_IFC()
        {
            IfcExtraction x = IfcQuantityExtractor.Extract(IfcStepReader.FromText(Sample));
            BoqResult boq = new DanCI.BOQ.Core.Engine.BoqEngine().Build(x.Quantities, TestData.Config());
            Assert.True(boq.AllLines.Any());
            Assert.Contains(boq.AllLines, l => l.Contributions.Any(c => c.Element.ElementId == 20));
        }

        [Fact]
        public void Unites_imperiales_converties()
        {
            string ifc = "DATA;\n#2=IFCUNITASSIGNMENT((#3));\n#3=IFCCONVERSIONBASEDUNIT(#4,.LENGTHUNIT.,'FOOT',#5);\n#4=IFCDIMENSIONALEXPONENTS(1,0,0,0,0,0,0);\n" +
                         "#5=IFCMEASUREWITHUNIT(IFCLENGTHMEASURE(0.3048),#6);\n#6=IFCSIUNIT(*,.LENGTHUNIT.,$,.METRE.);\n" +
                         "#10=IFCBUILDINGSTOREY('s',$,'L1',$,$,$,$,$,.ELEMENT.,10.);\n#20=IFCRAILING('r',$,'GC',$,$,$,$,$,$);\n" +
                         "#21=IFCELEMENTQUANTITY('q',$,'Qto',$,$,(#22));\n#22=IFCQUANTITYLENGTH('Length',$,$,10.,$);\n#23=IFCRELDEFINESBYPROPERTIES('d',$,$,$,(#20),#21);\nENDSEC;";
            IfcExtraction x = IfcQuantityExtractor.Extract(IfcStepReader.FromText(ifc));
            Assert.Equal(3.048, x.LevelElevations["L1"], 3);
            Assert.Equal(3.048, x.Quantities.Single().Value, 3);
            Assert.Equal("OST_StairsRailing", x.Quantities.Single().Category);
        }
    

        [Fact]
        public void Exports_PDF_et_Excel_depuis_l_IFC()
        {
            IfcExtraction x = IfcQuantityExtractor.Extract(IfcStepReader.FromText(Sample));
            var config = TestData.Config();
            BoqResult boq = new DanCI.BOQ.Core.Engine.BoqEngine().Build(x.Quantities, config);
            var ctx = new DanCI.BOQ.Export.ExportContext
            {
                Project = new ProjectInfo { Name = x.ProjectName },
                Boq = boq,
                Audit = DanCI.BOQ.Core.Audit.BoqAuditor.Run(x.Quantities, x.Notes, boq, config.Extraction),
                Configuration = config,
                Quantities = x.Quantities,
                LevelElevations = x.LevelElevations,
                LevelOrder = x.LevelElevations.OrderBy(kv => kv.Value).Select(kv => kv.Key).ToList(),
                DocumentTitle = x.ProjectName,
                GeneratedAt = new DateTime(2027, 1, 10)
            };
            Assert.True(DanCI.BOQ.Export.Pdf.BoqPdfWriter.Generate(ctx).Length > 1000);
            string xlsx = Path.Combine(Path.GetTempPath(), "danci_ifc_" + Guid.NewGuid().ToString("N") + ".xlsx");
            try
            {
                DanCI.BOQ.Export.Excel.BoqWorkbookWriter.Write(ctx, xlsx);
                using (var wb = new ClosedXML.Excel.XLWorkbook(xlsx))
                    Assert.True(wb.Worksheets.Count > 10);
            }
            finally
            {
                File.Delete(xlsx);
            }
            Assert.Contains(ctx.Audit.Findings, f => f.Message.Contains("sans quantités"));
        }
    }
}

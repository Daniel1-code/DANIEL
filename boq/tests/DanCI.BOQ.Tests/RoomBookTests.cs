using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using ClosedXML.Excel;
using DanCI.BOQ.Core.Extraction;
using DanCI.BOQ.Core.Model;
using DanCI.BOQ.Core.Rooms;
using DanCI.BOQ.Export;
using DanCI.BOQ.Export.Excel;
using Xunit;

namespace DanCI.BOQ.Tests
{
    /// <summary>Carnet des pieces (0.223.0), inspire de Roombook : rien d'invente, tout vient de Revit ou du metre.</summary>
    public class RoomBookTests
    {
        private static RoomRecord Room(long id, string level, string number, string name, double area, double perimeter = 10, double height = 2.8,
            string floor = "Carrelage 40x40", string wall = "Peinture", string ceiling = "Enduit", string skirting = "Carreau", bool placed = true) =>
            new RoomRecord
            {
                ElementId = id, Level = level, Number = number, Name = name, AreaM2 = area, PerimeterM = perimeter, HeightM = height,
                VolumeM3 = area * height, FinishFloor = floor, FinishWall = wall, FinishCeiling = ceiling, FinishBase = skirting, Placed = placed,
                Doors = 1, Windows = 2
            };

        private static ElementQuantity Work(long roomId, string kind, double value, BoqUnit unit, string material = null, Reliability rel = Reliability.Measured,
            string param = null, string paramValue = null)
        {
            var q = new ElementQuantity { ElementId = roomId, Category = RoomBook.RoomsCategory, Kind = kind, Value = value, Unit = unit, Material = material, Reliability = rel };
            if (param != null) q.Parameters[param] = paramValue;
            return q;
        }

        private static List<RoomRecord> Sample() => new List<RoomRecord>
        {
            Room(1, "RDC", "10", "Salon", 25),
            Room(2, "RDC", "2", "Cuisine", 12, floor: "Carrelage 40x40"),
            Room(3, "Étage 1", "101", "Chambre", 14, floor: "Parquet", wall: null),
            Room(4, "Étage 1", "102", "Chambre 2", 0),                       // non fermee
            Room(5, "Étage 1", "101", "Bureau", 9, floor: "Parquet"),        // numero en double
            Room(6, "Étage 1", "103", "Réserve", 0, placed: false),          // non placee
        };

        [Fact]
        public void Pieces_triees_par_niveau_puis_numero_naturel()
        {
            RoomBookResult b = RoomBook.Build(Sample(), null, new[] { "RDC", "Étage 1" });
            Assert.Equal(new[] { "2", "10", "101", "101", "102", "103" }, b.Rows.Select(r => r.Room.Number).ToArray());
        }

        [Fact]
        public void Etats_signales_sans_rien_corriger()
        {
            RoomBookResult b = RoomBook.Build(Sample(), null, null);
            Assert.Equal(RoomState.NotEnclosed, b.Rows.Single(r => r.Room.ElementId == 4).State);
            Assert.Equal(RoomState.NotPlaced, b.Rows.Single(r => r.Room.ElementId == 6).State);
            Assert.Equal(2, b.Rows.Count(r => r.State == RoomState.DuplicateNumber));
            Assert.Equal(4, b.Problems);
            Assert.Equal("murs", b.Rows.Single(r => r.Room.ElementId == 3).MissingFinishes);
        }

        [Fact]
        public void Totaux_par_niveau_et_par_finition_sur_les_pieces_fermees()
        {
            RoomBookResult b = RoomBook.Build(Sample(), null, new[] { "RDC", "Étage 1" });
            Assert.Equal(new[] { "RDC", "Étage 1" }, b.ByLevel.Select(t => t.Key).ToArray());
            Assert.Equal(37, b.ByLevel[0].AreaM2, 6);
            Assert.Equal(23, b.ByLevel[1].AreaM2, 6);          // 14 + 9 ; la piece non fermee et la non placee ne comptent pas
            Assert.Equal(60, b.TotalAreaM2, 6);
            RoomBookTotal parquet = b.ByFloorFinish.Single(t => t.Key == "Parquet");
            Assert.Equal(2, parquet.Rooms);
            Assert.Equal(23, parquet.AreaM2, 6);
            Assert.Contains(b.ByWallFinish, t => t.Key == RoomBook.NoValue && t.Rooms == 1);
        }

        [Fact]
        public void Murs_bruts_seulement_si_perimetre_et_hauteur_connus()
        {
            var rooms = new List<RoomRecord> { Room(1, "RDC", "1", "A", 10, perimeter: 12, height: 2.5), Room(2, "RDC", "2", "B", 10, height: 0) };
            RoomBookResult b = RoomBook.Build(rooms, null, null);
            Assert.Equal(30, b.Rows[0].GrossWallAreaM2);
            Assert.Null(b.Rows[1].GrossWallAreaM2);
        }

        [Fact]
        public void Ouvrages_du_metre_rattaches_a_leur_piece_et_au_bon_document()
        {
            var works = new List<ElementQuantity>
            {
                Work(1, QuantityKinds.FloorFinish, 25, BoqUnit.SquareMeter, "Carrelage 40x40"),
                Work(1, QuantityKinds.Length, 16.2, BoqUnit.LinearMeter, null, Reliability.Measured, SkirtingRule.Parameter, SkirtingRule.Value),
                Work(1, QuantityKinds.Paint, 25, BoqUnit.SquareMeter, "Peinture sous plafond (estimée)", Reliability.Estimated, EstimatedFinishes.Parameter, EstimatedFinishes.Ceiling),
                Work(2, QuantityKinds.FloorFinish, 12, BoqUnit.SquareMeter, "Carrelage 40x40"),
                new ElementQuantity { ElementId = 1, SourceDocument = "Lien.rvt [9]", Category = RoomBook.RoomsCategory, Kind = QuantityKinds.FloorFinish, Value = 99, Unit = BoqUnit.SquareMeter },
                new ElementQuantity { ElementId = 1, Category = "OST_Walls", Kind = QuantityKinds.Plaster, Value = 50, Unit = BoqUnit.SquareMeter },
            };
            RoomBookResult b = RoomBook.Build(Sample(), works, null);
            RoomBookRow salon = b.Rows.Single(r => r.Room.ElementId == 1);
            Assert.Equal(3, salon.Finishes.Count);
            Assert.Contains(salon.Finishes, f => f.Work == "Plinthe" && f.Value == 16.2 && f.Unit == BoqUnit.LinearMeter);
            Assert.Contains(salon.Finishes, f => f.Work == "Revêtement de sol" && f.Value == 25);
            Assert.Contains(salon.Finishes, f => f.Work == "Peinture sous plafond" && f.Reliability == Reliability.Estimated);
            Assert.Single(b.Rows.Single(r => r.Room.ElementId == 2).Finishes);
        }

        [Fact]
        public void Carnet_vide_sans_piece()
        {
            Assert.True(RoomBook.Build(null, null, null).IsEmpty);
            Assert.False(RoomBookWorkbook.CanWrite(new ExportContext()));
        }

        [Fact]
        public void Classeur_carnet_des_pieces()
        {
            ExportContext ctx = ExportTests.Context();
            ctx.Rooms = Sample();
            ctx.Quantities = new[] { Work(1, QuantityKinds.FloorFinish, 25, BoqUnit.SquareMeter, "Carrelage 40x40") };
            string path = Path.Combine(Path.GetTempPath(), "danci-rooms-" + Guid.NewGuid().ToString("N") + ".xlsx");
            try
            {
                RoomBookWorkbook.Write(ctx, path);
                using (var wb = new XLWorkbook(path))
                {
                    Assert.Equal(RoomBookWorkbook.SheetNames, wb.Worksheets.Select(w => w.Name).ToArray());
                    IXLTable rooms = wb.Worksheet("Pièces").Tables.Single();
                    Assert.Equal(6, rooms.DataRange.RowCount());
                    IXLTable fix = wb.Worksheet("À corriger").Tables.Single();
                    Assert.Equal(4, fix.DataRange.RowCount());
                    IXLTable works = wb.Worksheet("Ouvrages par pièce").Tables.Single();
                    Assert.Equal(25, works.DataRange.Rows().Single().Field("Quantité").GetDouble(), 6);
                }
            }
            finally
            {
                if (File.Exists(path)) File.Delete(path);
            }
        }

        [Fact]
        public void Export_complet_ajoute_le_carnet_seulement_avec_des_pieces()
        {
            string dir = Path.Combine(Path.GetTempPath(), "danci-rooms-export-" + Guid.NewGuid().ToString("N"));
            try
            {
                ExportContext ctx = ExportTests.Context();
                ctx.Rooms = Sample();
                ExportResult r = BoqExporter.ExportAll(ctx, dir, "test");
                Assert.Empty(r.Errors);
                Assert.Single(r.Files, f => f.EndsWith("_Carnet_pieces.xlsx"));
                Assert.Equal(8, r.Files.Count);
            }
            finally
            {
                if (Directory.Exists(dir)) Directory.Delete(dir, true);
            }
        }
    }
}

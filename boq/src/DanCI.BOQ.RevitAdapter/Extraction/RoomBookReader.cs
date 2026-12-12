using System.Collections.Generic;
using System.Linq;
using Autodesk.Revit.DB;
using Autodesk.Revit.DB.Architecture;
using DanCI.BOQ.Core.Rooms;

namespace DanCI.BOQ.RevitAdapter.Extraction
{
    /// <summary>
    /// Carnet des pieces (0.223.0, inspire de Roombook) : lit chaque piece du document — numero, nom, service,
    /// surface, perimetre, hauteur et volume CALCULES PAR REVIT, finitions saisies dans la piece, portes et
    /// fenetres qui y donnent. LECTURE SEULE. Aucune valeur completee : un parametre vide reste vide.
    /// </summary>
    internal sealed class RoomBookReader
    {
        private readonly ElementDescriber describer;

        public RoomBookReader(ElementDescriber describer)
        {
            this.describer = describer;
        }

        public void Read(ExtractionReport report)
        {
            Document doc = describer.Document;
            List<Room> rooms = new FilteredElementCollector(doc).OfCategory(BuiltInCategory.OST_Rooms).WhereElementIsNotElementType()
                .OfType<Room>().ToList();
            if (rooms.Count == 0) return;

            // Portes et fenetres de chaque piece (cote « de » et cote « vers », dans la phase metree).
            var doors = new Dictionary<long, int>();
            var windows = new Dictionary<long, int>();
            Count(doc, BuiltInCategory.OST_Doors, doors);
            Count(doc, BuiltInCategory.OST_Windows, windows);

            foreach (Room room in rooms)
            {
                try
                {
                    if (describer.ShouldSkip(room, out _)) continue;
                    var probe = describer.Describe(room);
                    bool placed = room.Location != null;
                    long? link = null;
                    if (probe.Parameters.TryGetValue(DanCI.BOQ.Core.Model.ElementRef.LinkInstanceParameter, out string li) &&
                        long.TryParse(li, System.Globalization.NumberStyles.Integer, System.Globalization.CultureInfo.InvariantCulture, out long lv)) link = lv;
                    doors.TryGetValue(room.Id.Value, out int d);
                    windows.TryGetValue(room.Id.Value, out int w);
                    report.Rooms.Add(new RoomRecord
                    {
                        SourceDocument = probe.SourceDocument,
                        ElementId = room.Id.Value,
                        LinkInstanceId = link,
                        UniqueId = room.UniqueId,
                        Level = probe.Level,
                        Number = room.Number,
                        Name = Text(room, BuiltInParameter.ROOM_NAME),
                        Department = Text(room, BuiltInParameter.ROOM_DEPARTMENT),
                        AreaM2 = placed ? System.Math.Round(RevitUnits.ToSquareMeters(room.Area), 3) : 0,
                        PerimeterM = placed ? System.Math.Round(RevitUnits.ToMeters(room.Perimeter), 3) : 0,
                        HeightM = placed ? System.Math.Round(RevitUnits.ToMeters(room.UnboundedHeight), 3) : 0,
                        VolumeM3 = placed ? System.Math.Round(RevitUnits.ToCubicMeters(room.Volume), 3) : 0,
                        FinishFloor = Text(room, BuiltInParameter.ROOM_FINISH_FLOOR),
                        FinishWall = Text(room, BuiltInParameter.ROOM_FINISH_WALL),
                        FinishCeiling = Text(room, BuiltInParameter.ROOM_FINISH_CEILING),
                        FinishBase = Text(room, BuiltInParameter.ROOM_FINISH_BASE),
                        Comments = Text(room, BuiltInParameter.ALL_MODEL_INSTANCE_COMMENTS),
                        Doors = d,
                        Windows = w,
                        Placed = placed
                    });
                }
                catch (Autodesk.Revit.Exceptions.ApplicationException)
                {
                    // Piece illisible : ignoree dans le carnet seulement (le metre n'est pas touche).
                }
            }
        }

        private void Count(Document doc, BuiltInCategory category, Dictionary<long, int> map)
        {
            foreach (FamilyInstance fi in new FilteredElementCollector(doc).OfCategory(category).WhereElementIsNotElementType().OfType<FamilyInstance>())
            {
                try
                {
                    if (ElementDescriber.IsSecondaryOption(fi) || !describer.PhaseAllows(fi, out _, out _)) continue;
                    foreach (Room r in new[] { describer.FromRoom(fi), describer.ToRoom(fi) }.Where(r => r != null).GroupBy(r => r.Id.Value).Select(g => g.First()))
                    {
                        map.TryGetValue(r.Id.Value, out int n);
                        map[r.Id.Value] = n + 1;
                    }
                }
                catch (Autodesk.Revit.Exceptions.ApplicationException)
                {
                }
            }
        }

        private static string Text(Element e, BuiltInParameter bip)
        {
            string v = e.get_Parameter(bip)?.AsString();
            return string.IsNullOrWhiteSpace(v) ? null : v.Trim();
        }
    }
}

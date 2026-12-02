using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Autodesk.Revit.DB;
using Autodesk.Revit.DB.Architecture;
using DanCI.BOQ.Core.Extraction;
using DanCI.BOQ.Core.Model;

namespace DanCI.BOQ.RevitAdapter.Extraction
{
    /// <summary>
    /// Carrelage / revetement de sol PAR PIECE : les revetements modelises dans les sols (couches reconnues
    /// comme revetement de sol) sont remplaces, sol par sol, par la surface de chaque piece posee dessus.
    /// Piece rattachee au sol de son niveau dont l'emprise contient le point de la piece (le plus petit si
    /// plusieurs). Un sol sans piece garde la surface de sa couche. Lecture seule.
    /// </summary>
    internal static class RoomFloorFinishSplitter
    {
        private const double LevelToleranceFt = 1.0; // ~30 cm

        public static void Apply(ElementDescriber describer, FinishSettings settings, ExtractionReport report, int start)
        {
            if (settings != null && !settings.FloorFinishByRoom) return;
            Document doc = describer.Document;
            // Revetements de sol modelises des sols de CE document (hors finitions estimees).
            var finishes = new List<int>();
            for (int i = start; i < report.Quantities.Count; i++)
            {
                ElementQuantity q = report.Quantities[i];
                if (q.Kind == QuantityKinds.FloorFinish && q.Category == nameof(BuiltInCategory.OST_Floors) &&
                    !q.Parameters.ContainsKey(EstimatedFinishes.Parameter)) finishes.Add(i);
            }
            if (finishes.Count == 0) return;
            var byFloor = finishes.GroupBy(i => report.Quantities[i].ElementId).ToDictionary(g => g.Key, g => g.ToList());

            // Emprise et altitude du dessus de chaque sol.
            var floors = new List<(long Id, double MinX, double MinY, double MaxX, double MaxY, double TopZ, double Area)>();
            foreach (long id in byFloor.Keys)
            {
                Element f = doc.GetElement(new ElementId(id));
                BoundingBoxXYZ bb = f?.get_BoundingBox(null);
                if (bb == null) continue;
                floors.Add((id, bb.Min.X, bb.Min.Y, bb.Max.X, bb.Max.Y, bb.Max.Z, (bb.Max.X - bb.Min.X) * (bb.Max.Y - bb.Min.Y)));
            }
            if (floors.Count == 0) return;

            var rooms = new Dictionary<long, List<(Room Room, double Area, string Label)>>();
            foreach (Room room in new FilteredElementCollector(doc).OfCategory(BuiltInCategory.OST_Rooms).WhereElementIsNotElementType().OfType<Room>())
            {
                if (room.Area <= 0 || !(room.Location is LocationPoint lp) || describer.ShouldSkip(room, out _)) continue;
                double z = room.Level?.Elevation ?? lp.Point.Z;
                XYZ p = lp.Point;
                var hit = floors.Where(f => p.X >= f.MinX && p.X <= f.MaxX && p.Y >= f.MinY && p.Y <= f.MaxY && Math.Abs(f.TopZ - z) <= LevelToleranceFt)
                                .OrderBy(f => f.Area).FirstOrDefault();
                if (hit.Id == 0) continue;
                string label = FloorFinishByRoom.RoomLabel(room.get_Parameter(BuiltInParameter.ROOM_NAME)?.AsString(), room.Number);
                if (!rooms.TryGetValue(hit.Id, out var list)) rooms[hit.Id] = list = new List<(Room, double, string)>();
                list.Add((room, RevitUnits.ToSquareMeters(room.Area), label));
            }
            if (rooms.Count == 0) return;

            var remove = new HashSet<int>();
            var added = new List<ElementQuantity>();
            double layerTotal = 0, roomTotal = 0;
            foreach (var kv in rooms)
            {
                // Un materiau de revetement = une ligne par piece (ex. chape + carrelage : deux lignes).
                foreach (var byMaterial in byFloor[kv.Key].GroupBy(i => report.Quantities[i].Material ?? string.Empty))
                {
                    foreach (int i in byMaterial) { remove.Add(i); layerTotal += report.Quantities[i].Value; }
                    foreach (var r in kv.Value)
                    {
                        ElementQuantity q = FloorFinishByRoom.Fill(describer.Describe(r.Room), r.Label, r.Area,
                            string.IsNullOrWhiteSpace(byMaterial.Key) ? "Revêtement de sol" : byMaterial.Key, kv.Key);
                        added.Add(q);
                        roomTotal += r.Area;
                    }
                }
            }
            foreach (int i in remove.OrderByDescending(i => i)) report.Quantities.RemoveAt(i);
            report.Quantities.AddRange(added);
            var fr = CultureInfo.GetCultureInfo("fr-FR");
            report.Notes.Add(new BoqIssue(IssueSeverity.Info, "REVETEMENT_SOL_PAR_PIECE",
                "Revêtements de sol modélisés répartis par pièce" + (string.IsNullOrEmpty(report.CurrentSource) ? string.Empty : " [" + report.CurrentSource + "]") +
                " : " + rooms.Values.Sum(l => l.Count) + " pièce(s) sur " + rooms.Count + " sol(s) ; " + layerTotal.ToString("N2", fr) +
                " m² de couches remplacés par " + roomTotal.ToString("N2", fr) + " m² de surface des pièces (sous les murs non compté). " +
                "Les sols sans pièce gardent la surface de leur couche.") { LinkInstanceId = report.CurrentLinkInstance });
        }
    }
}

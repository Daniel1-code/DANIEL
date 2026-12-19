using System;
using System.Globalization;
using DanCI.BOQ.Core.Model;

namespace DanCI.BOQ.Core.Extraction
{
    /// <summary>
    /// Revetement de sol MODELISE (couche d'un sol) reparti piece par piece : chaque piece posee sur le sol
    /// recoit la surface de la piece (calculee par Revit) avec le materiau du revetement du sol. Rien n'est
    /// invente : une piece sur un sol sans revetement modelise n'a pas de carrelage.
    /// </summary>
    public static class FloorFinishByRoom
    {
        /// <summary>Parametre de ventilation du BOQ (article « par pièce ») : « Salon 01 — Carrelage 40x40 ».</summary>
        public const string Parameter = "Piece";
        /// <summary>Marque les quantites reparties par piece (regle du catalogue).</summary>
        public const string Marker = "SolParPiece";
        public const string MethodCode = "ROOM_AREA_FLOOR_FINISH";

        /// <summary>Nom affiche de la piece : « nom numero ».</summary>
        public static string RoomLabel(string name, string number)
        {
            name = (name ?? string.Empty).Trim();
            number = (number ?? string.Empty).Trim();
            if (name.Length == 0) return number.Length == 0 ? "Pièce" : "Pièce " + number;
            return number.Length == 0 ? name : name + " " + number;
        }

        /// <summary>Complete la quantite (decrite sur la piece) : nature, unite, surface, materiau, ventilation.</summary>
        public static ElementQuantity Fill(ElementQuantity roomProbe, string roomLabel, double roomAreaM2, string material, long floorId)
        {
            if (roomProbe == null) throw new ArgumentNullException(nameof(roomProbe));
            var fr = CultureInfo.GetCultureInfo("fr-FR");
            roomProbe.Kind = QuantityKinds.FloorFinish;
            roomProbe.Unit = BoqUnit.SquareMeter;
            roomProbe.Value = roomAreaM2;
            roomProbe.Material = material;
            roomProbe.MethodCode = MethodCode;
            roomProbe.MethodDescription = "Surface de la pièce « " + roomLabel + " » : " + roomAreaM2.ToString("0.00", fr) +
                                          " m² (calculée par Revit) ; revêtement « " + material + " » modélisé dans le sol " +
                                          floorId.ToString(CultureInfo.InvariantCulture) + ".";
            roomProbe.Reliability = Reliability.Measured;
            roomProbe.Parameters[Parameter] = roomLabel + " — " + material;
            roomProbe.Parameters[Marker] = "oui";
            roomProbe.Parameters["SolId"] = floorId.ToString(CultureInfo.InvariantCulture);
            return roomProbe;
        }
    }
}

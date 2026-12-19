using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using DanCI.BOQ.Core.Extraction;
using DanCI.BOQ.Core.Model;

namespace DanCI.BOQ.Core.Rooms
{
    /// <summary>
    /// Une piece Revit telle que lue dans le modele (0.223.0, « Carnet des pieces », inspire de Roombook) :
    /// surfaces et hauteurs CALCULEES PAR REVIT, finitions saisies dans les parametres de la piece.
    /// Rien n'est complete ni devine : un champ vide reste vide.
    /// </summary>
    public sealed class RoomRecord
    {
        /// <summary>Document d'origine : vide pour le modele hote, nom du lien RVT sinon.</summary>
        public string SourceDocument { get; set; } = string.Empty;
        public long ElementId { get; set; }
        /// <summary>Instance du lien RVT (null = modele hote) : pour selectionner la piece dans Revit.</summary>
        public long? LinkInstanceId { get; set; }
        public string UniqueId { get; set; }
        public string Level { get; set; }
        public string Number { get; set; }
        public string Name { get; set; }
        /// <summary>Service / departement (parametre de la piece).</summary>
        public string Department { get; set; }
        /// <summary>Surface nette calculee par Revit, m². 0 = piece non placee ou non fermee.</summary>
        public double AreaM2 { get; set; }
        public double PerimeterM { get; set; }
        /// <summary>Hauteur non liee de la piece (parametre Revit), m.</summary>
        public double HeightM { get; set; }
        /// <summary>Volume calcule par Revit, m³ (0 si le calcul des volumes est desactive dans Revit).</summary>
        public double VolumeM3 { get; set; }
        /// <summary>Finitions saisies dans la piece (Finition du sol, des murs, du plafond, de la plinthe).</summary>
        public string FinishFloor { get; set; }
        public string FinishWall { get; set; }
        public string FinishCeiling { get; set; }
        public string FinishBase { get; set; }
        /// <summary>Portes et fenetres qui donnent dans la piece (cote « de » ou « vers »).</summary>
        public int Doors { get; set; }
        public int Windows { get; set; }
        /// <summary>Portes et fenetres de la piece, avec leurs dimensions lues dans Revit (Roombook, 0.224.0).</summary>
        public List<RoomOpening> Openings { get; set; } = new List<RoomOpening>();
        /// <summary>Piece placee dans le plan (false = non placee : elle n'existe que dans les nomenclatures).</summary>
        public bool Placed { get; set; } = true;
        public string Comments { get; set; }

        /// <summary>« Salon 01 » (nom puis numero).</summary>
        public string Label => FloorFinishByRoom.RoomLabel(Name, Number);
    }

    /// <summary>Porte ou fenetre donnant dans une piece : dimensions lues dans Revit (0 = inconnue).</summary>
    public sealed class RoomOpening
    {
        public bool IsDoor { get; set; }
        public string Type { get; set; }
        public double WidthM { get; set; }
        public double HeightM { get; set; }
        public string KindText => IsDoor ? "Porte" : "Fenêtre";
        public bool HasSize => WidthM > 0 && HeightM > 0;
        public double AreaM2 => HasSize ? WidthM * HeightM : 0;
    }

    /// <summary>Etat d'une piece dans le carnet.</summary>
    public enum RoomState
    {
        Ok = 0,
        /// <summary>Placee mais surface 0 : contour ouvert (murs ou lignes de separation manquants).</summary>
        NotEnclosed = 1,
        /// <summary>Non placee : n'existe que dans les nomenclatures.</summary>
        NotPlaced = 2,
        /// <summary>Meme numero qu'une autre piece du meme document.</summary>
        DuplicateNumber = 3
    }

    /// <summary>Ouvrage du metre DanCI rattache a la piece (carrelage, plinthe, enduit, peinture...).</summary>
    public sealed class RoomFinishLine
    {
        public string Work { get; set; }
        public string Material { get; set; }
        public double Value { get; set; }
        public BoqUnit Unit { get; set; }
        public Reliability Reliability { get; set; }
        public string UnitSymbol => Unit.Symbol();
        public string ReliabilityText => Reliability == Reliability.Measured ? "mesuré" : Reliability == Reliability.Estimated ? "estimé" : "saisi";
    }

    public sealed class RoomBookRow
    {
        public RoomRecord Room { get; set; }
        public RoomState State { get; set; }
        public string StateText { get; set; }
        /// <summary>Surface brute des murs = perimetre × hauteur (portes et fenetres NON deduites) ; null si une donnee manque.</summary>
        public double? GrossWallAreaM2 { get; set; }
        public List<RoomFinishLine> Finishes { get; } = new List<RoomFinishLine>();
        /// <summary>Finitions Revit non renseignees (« sol, murs »...), vide si tout est saisi.</summary>
        public string MissingFinishes { get; set; }
    }

    /// <summary>Total d'un groupe (niveau, finition, service) — « Areabook » / « Buildingbook ».</summary>
    public sealed class RoomBookTotal
    {
        public string Key { get; set; }
        public int Rooms { get; set; }
        public double AreaM2 { get; set; }
        public double PerimeterM { get; set; }
        public double VolumeM3 { get; set; }
    }

    public sealed class RoomBookResult
    {
        public List<RoomBookRow> Rows { get; } = new List<RoomBookRow>();
        public List<RoomBookTotal> ByLevel { get; } = new List<RoomBookTotal>();
        public List<RoomBookTotal> ByFloorFinish { get; } = new List<RoomBookTotal>();
        public List<RoomBookTotal> ByWallFinish { get; } = new List<RoomBookTotal>();
        public List<RoomBookTotal> ByCeilingFinish { get; } = new List<RoomBookTotal>();
        public List<RoomBookTotal> ByDepartment { get; } = new List<RoomBookTotal>();
        public int Problems => Rows.Count(r => r.State != RoomState.Ok);
        public double TotalAreaM2 => Rows.Where(r => r.State != RoomState.NotPlaced).Sum(r => r.Room.AreaM2);
        public bool IsEmpty => Rows.Count == 0;
    }

    /// <summary>
    /// Carnet des pieces : une fiche par piece (surfaces Revit, finitions saisies, ouvrages du metre DanCI
    /// rattaches a la piece) et des totaux par niveau, par finition et par service. AUCUNE valeur inventee :
    /// les surfaces viennent de Revit, les ouvrages viennent du metre deja calcule (memes chiffres que le BOQ).
    /// </summary>
    public static class RoomBook
    {
        public const string NoValue = "(non renseigné)";
        public const string RoomsCategory = "OST_Rooms";

        public static RoomBookResult Build(IEnumerable<RoomRecord> rooms, IEnumerable<ElementQuantity> quantities,
            IReadOnlyList<string> levelOrder = null)
        {
            var result = new RoomBookResult();
            List<RoomRecord> list = (rooms ?? Enumerable.Empty<RoomRecord>()).Where(r => r != null).ToList();
            if (list.Count == 0) return result;

            // Ouvrages du metre portes par une piece (decrits sur la piece par les extracteurs) : cle document + id.
            var byRoom = new Dictionary<string, List<ElementQuantity>>(StringComparer.Ordinal);
            foreach (ElementQuantity q in quantities ?? Enumerable.Empty<ElementQuantity>())
            {
                if (q == null || q.Category != RoomsCategory || q.ExcludedByUser) continue;
                string key = Key(q.SourceDocument, q.ElementId);
                if (!byRoom.TryGetValue(key, out List<ElementQuantity> l)) byRoom[key] = l = new List<ElementQuantity>();
                l.Add(q);
            }

            // Numeros en double, par document (Revit avertit mais laisse faire).
            var duplicates = new HashSet<string>(list.Where(r => r.Placed && !string.IsNullOrWhiteSpace(r.Number))
                .GroupBy(r => (r.SourceDocument ?? string.Empty) + "|" + r.Number.Trim(), StringComparer.OrdinalIgnoreCase)
                .Where(g => g.Count() > 1).Select(g => g.Key), StringComparer.OrdinalIgnoreCase);

            var order = LevelRank(levelOrder);
            foreach (RoomRecord r in list
                         .OrderBy(r => order(r.Level))
                         .ThenBy(r => r.Level ?? string.Empty, StringComparer.OrdinalIgnoreCase)
                         .ThenBy(r => r.Number ?? string.Empty, NaturalComparer.Instance)
                         .ThenBy(r => r.Name ?? string.Empty, StringComparer.OrdinalIgnoreCase))
            {
                var row = new RoomBookRow { Room = r };
                if (!r.Placed) { row.State = RoomState.NotPlaced; row.StateText = "Non placée : n'existe que dans les nomenclatures"; }
                else if (r.AreaM2 <= 0) { row.State = RoomState.NotEnclosed; row.StateText = "Non fermée : contour ouvert, surface 0"; }
                else if (!string.IsNullOrWhiteSpace(r.Number) && duplicates.Contains((r.SourceDocument ?? string.Empty) + "|" + r.Number.Trim()))
                { row.State = RoomState.DuplicateNumber; row.StateText = "Numéro « " + r.Number.Trim() + " » en double"; }
                else row.StateText = "OK";

                if (r.PerimeterM > 0 && r.HeightM > 0) row.GrossWallAreaM2 = Math.Round(r.PerimeterM * r.HeightM, 2);
                var missing = new List<string>();
                if (string.IsNullOrWhiteSpace(r.FinishFloor)) missing.Add("sol");
                if (string.IsNullOrWhiteSpace(r.FinishWall)) missing.Add("murs");
                if (string.IsNullOrWhiteSpace(r.FinishCeiling)) missing.Add("plafond");
                if (string.IsNullOrWhiteSpace(r.FinishBase)) missing.Add("plinthe");
                row.MissingFinishes = string.Join(", ", missing);

                if (byRoom.TryGetValue(Key(r.SourceDocument, r.ElementId), out List<ElementQuantity> works))
                {
                    foreach (var g in works.GroupBy(q => (Work(q), q.Material ?? string.Empty, q.Unit, q.Reliability))
                                 .OrderBy(g => g.Key.Item1, StringComparer.OrdinalIgnoreCase).ThenBy(g => g.Key.Item2, StringComparer.OrdinalIgnoreCase))
                    {
                        row.Finishes.Add(new RoomFinishLine
                        {
                            Work = g.Key.Item1, Material = g.Key.Item2, Unit = g.Key.Unit, Reliability = g.Key.Reliability,
                            Value = Math.Round(g.Sum(q => q.Value), 3)
                        });
                    }
                }
                result.Rows.Add(row);
            }

            // Totaux : pieces placees et fermees seulement (une surface 0 ne s'additionne pas).
            List<RoomBookRow> counted = result.Rows.Where(x => x.State == RoomState.Ok || x.State == RoomState.DuplicateNumber).ToList();
            result.ByLevel.AddRange(Totals(counted, x => Blank(x.Room.Level)).OrderBy(t => order(t.Key)).ThenBy(t => t.Key, StringComparer.OrdinalIgnoreCase));
            result.ByFloorFinish.AddRange(Totals(counted, x => Blank(x.Room.FinishFloor)).OrderByDescending(t => t.AreaM2));
            result.ByWallFinish.AddRange(Totals(counted, x => Blank(x.Room.FinishWall)).OrderByDescending(t => t.AreaM2));
            result.ByCeilingFinish.AddRange(Totals(counted, x => Blank(x.Room.FinishCeiling)).OrderByDescending(t => t.AreaM2));
            result.ByDepartment.AddRange(Totals(counted, x => Blank(x.Room.Department)).OrderByDescending(t => t.AreaM2));
            return result;
        }

        /// <summary>
        /// Murs nets = murs bruts (perimetre x hauteur) moins les portes et fenetres de dimensions connues ;
        /// null si les murs bruts sont inconnus. <paramref name="unknown"/> = ouvertures sans dimensions (non deduites).
        /// </summary>
        public static double? NetWallArea(RoomBookRow row, out int unknown)
        {
            List<RoomOpening> o = row?.Room?.Openings ?? new List<RoomOpening>();
            unknown = o.Count(x => !x.HasSize);
            if (row?.GrossWallAreaM2 == null) return null;
            return Math.Round(Math.Max(0, row.GrossWallAreaM2.Value - o.Sum(x => x.AreaM2)), 2);
        }

        /// <summary>Plinthe = perimetre moins la largeur des portes (meme regle que le metre) ; null sans perimetre.</summary>
        public static double? SkirtingLength(RoomRecord r)
        {
            if (r == null || r.PerimeterM <= 0) return null;
            return Math.Round(SkirtingRule.Length(r.PerimeterM, (r.Openings ?? new List<RoomOpening>()).Where(x => x.IsDoor).Select(x => x.WidthM)), 2);
        }

        /// <summary>Que faire pour corriger une piece (fenetre et classeur).</summary>
        public static string Remedy(RoomState s)
        {
            switch (s)
            {
                case RoomState.NotPlaced: return "Placez la pièce dans un plan (Architecture → Pièce) ou supprimez-la.";
                case RoomState.NotEnclosed: return "Fermez le contour : murs « délimitant une pièce » ou lignes de séparation de pièce.";
                case RoomState.DuplicateNumber: return "Donnez un numéro unique à chaque pièce.";
                default: return string.Empty;
            }
        }

        /// <summary>Nom lisible de l'ouvrage porte par la piece.</summary>
        public static string Work(ElementQuantity q)
        {
            bool estimated = EstimatedFinishes.IsEstimated(q);
            string face = null, o = null;
            q.Parameters?.TryGetValue(EstimatedFinishes.Parameter, out face);
            q.Parameters?.TryGetValue(SkirtingRule.Parameter, out o);
            if (o == SkirtingRule.Value) return "Plinthe";
            switch (q.Kind)
            {
                case QuantityKinds.FloorFinish: return face == EstimatedFinishes.WallTiles ? "Faïence murale" : "Revêtement de sol";
                case QuantityKinds.Plaster: return face == EstimatedFinishes.Ceiling ? "Enduit sous plafond" : "Enduit";
                case QuantityKinds.Paint: return face == EstimatedFinishes.Ceiling ? "Peinture sous plafond" : "Peinture";
                case QuantityKinds.Area: return "Surface";
                case QuantityKinds.Length: return "Longueur";
                default: return estimated ? q.Kind + " (estimé)" : q.Kind;
            }
        }

        private static IEnumerable<RoomBookTotal> Totals(IEnumerable<RoomBookRow> rows, Func<RoomBookRow, string> key) =>
            rows.GroupBy(key, StringComparer.OrdinalIgnoreCase).Select(g => new RoomBookTotal
            {
                Key = g.Key,
                Rooms = g.Count(),
                AreaM2 = Math.Round(g.Sum(x => x.Room.AreaM2), 2),
                PerimeterM = Math.Round(g.Sum(x => x.Room.PerimeterM), 2),
                VolumeM3 = Math.Round(g.Sum(x => x.Room.VolumeM3), 2)
            });

        private static string Blank(string s) => string.IsNullOrWhiteSpace(s) ? NoValue : s.Trim();

        private static string Key(string doc, long id) => (doc ?? string.Empty) + "|" + id.ToString(CultureInfo.InvariantCulture);

        private static Func<string, int> LevelRank(IReadOnlyList<string> levelOrder)
        {
            var rank = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
            if (levelOrder != null) for (int i = 0; i < levelOrder.Count; i++) if (levelOrder[i] != null && !rank.ContainsKey(levelOrder[i])) rank[levelOrder[i]] = i;
            return level => level != null && rank.TryGetValue(level, out int i) ? i : int.MaxValue;
        }

        /// <summary>Tri « naturel » des numeros : 2 avant 10, « A2 » avant « A10 ».</summary>
        private sealed class NaturalComparer : IComparer<string>
        {
            public static readonly NaturalComparer Instance = new NaturalComparer();

            public int Compare(string a, string b)
            {
                a = a ?? string.Empty; b = b ?? string.Empty;
                int i = 0, j = 0;
                while (i < a.Length && j < b.Length)
                {
                    if (char.IsDigit(a[i]) && char.IsDigit(b[j]))
                    {
                        int si = i, sj = j;
                        while (i < a.Length && char.IsDigit(a[i])) i++;
                        while (j < b.Length && char.IsDigit(b[j])) j++;
                        string na = a.Substring(si, i - si).TrimStart('0'), nb = b.Substring(sj, j - sj).TrimStart('0');
                        int c = na.Length.CompareTo(nb.Length);
                        if (c == 0) c = string.CompareOrdinal(na, nb);
                        if (c != 0) return c;
                    }
                    else
                    {
                        int c = char.ToUpperInvariant(a[i]).CompareTo(char.ToUpperInvariant(b[j]));
                        if (c != 0) return c;
                        i++; j++;
                    }
                }
                return (a.Length - i).CompareTo(b.Length - j);
            }
        }
    }
}

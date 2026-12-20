using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using DanCI.BOQ.Core.Model;

namespace DanCI.BOQ.Core.Validation
{
    /// <summary>Une ligne du recoupement : total du BOQ / meme total calcule par Revit.</summary>
    public sealed class CrossCheckItem
    {
        public string Subject { get; set; }
        public string Unit { get; set; }
        public double Boq { get; set; }
        public double Revit { get; set; }
        public double? GapPct => Revit > 1e-9 ? (Boq - Revit) / Revit * 100.0 : (double?)null;
        /// <summary>« Conforme », « Écart expliqué », « À vérifier ».</summary>
        public string Status { get; set; }
        public string Explanation { get; set; }
        public bool IsWarning => Status == CrossCheck.Check;
    }

    /// <summary>
    /// RECOUPEMENT AVEC REVIT : les totaux du BOQ compares aux valeurs que Revit calcule lui-meme
    /// (volumes et surfaces des elements, nombres d'elements, longueurs de canalisations), modele hote.
    /// Un ecart n'est pas forcement une erreur : il est explique (couches non beton, ouvertures, exclusions).
    /// </summary>
    public static class CrossCheck
    {
        public const string Ok = "Conforme";
        public const string Explained = "Écart expliqué";
        public const string Check = "À vérifier";

        private static readonly (string Cat, string Label)[] ConcreteCats =
        {
            ("OST_StructuralFoundation", "Béton des fondations"), ("OST_StructuralColumns", "Béton des poteaux"), ("OST_StructuralFraming", "Béton des poutres"),
            ("OST_Floors", "Béton des dalles"), ("OST_Walls", "Béton des voiles et pieds-droits"), ("OST_Stairs", "Béton des escaliers")
        };

        private static readonly (string Cat, string Label)[] Counts =
        {
            ("OST_Doors", "Nombre de portes"), ("OST_Windows", "Nombre de fenêtres"), ("OST_StructuralColumns", "Nombre de poteaux"),
            ("OST_StructuralFraming", "Nombre de poutres"), ("OST_StructuralFoundation", "Nombre de fondations"), ("OST_PlumbingFixtures", "Nombre d'appareils sanitaires")
        };

        public static List<CrossCheckItem> Build(BoqResult boq, IReadOnlyDictionary<string, double> revitTotals)
        {
            var list = new List<CrossCheckItem>();
            if (boq == null) return list;
            var host = boq.AllLines.Where(l => !l.IsUnclassified).SelectMany(l => l.Contributions).Select(c => c.Element)
                .Where(e => string.IsNullOrEmpty(e.SourceDocument)).ToList();
            double? Num(ElementQuantity e, string key) =>
                e.Parameters != null && e.Parameters.TryGetValue(key, out string v) && double.TryParse(v, NumberStyles.Float, CultureInfo.InvariantCulture, out double d) ? d : (double?)null;
            string Key(ElementQuantity e) => e.ElementId.ToString(CultureInfo.InvariantCulture);

            void Add(string subject, string unit, double b, double r, double okPct, string whyExplained, string whyCheck)
            {
                if (b <= 1e-9 && r <= 1e-9) return;
                double gap = r > 1e-9 ? Math.Abs(b - r) / r * 100.0 : 100.0;
                string status = gap <= okPct ? Ok : b < r && whyExplained != null ? Explained : Check;
                list.Add(new CrossCheckItem
                {
                    Subject = subject, Unit = unit, Boq = b, Revit = r, Status = status,
                    Explanation = status == Ok ? "Le BOQ retrouve la valeur de Revit." : status == Explained ? whyExplained : whyCheck
                });
            }

            // Volumes de beton : volume du materiau beton (BOQ) / volume de l'element calcule par Revit, memes elements.
            foreach (var (cat, label) in ConcreteCats)
            {
                var concrete = host.Where(e => e.Kind == QuantityKinds.ConcreteVolume && e.Category == cat && Num(e, RevitValues.VolumeM3).HasValue).ToList();
                if (concrete.Count == 0) continue;
                double b = concrete.Sum(e => e.Value);
                double r = concrete.GroupBy(Key).Sum(g => g.Max(e => Num(e, RevitValues.VolumeM3).Value));
                Add(label, "m³", b, r, 1.0,
                    "Le BOQ ne compte que le matériau béton : les couches d'enduit, d'isolant ou de finition incluses dans le volume de Revit sont exclues.",
                    "Le BOQ dépasse le volume de Revit : vérifier les jointures entre éléments (béton compté deux fois ?).");
            }
            // Surfaces de maconnerie : surface metree (BOQ) / surface du mur calculee par Revit.
            var walls = host.Where(e => e.Kind == QuantityKinds.Masonry && Num(e, RevitValues.AreaM2).HasValue).ToList();
            if (walls.Count > 0)
                Add("Surface des murs en maçonnerie", "m²", walls.Sum(e => e.Value), walls.GroupBy(Key).Sum(g => g.Max(e => Num(e, RevitValues.AreaM2).Value)), 2.0,
                    "Écart dû à la face mesurée et à la règle des ouvertures (petites ouvertures non déduites) : voir Hypothèses.",
                    "Le BOQ dépasse la surface de Revit : vérifier la face mesurée (Réglages du métré) et la règle des ouvertures.");

            // Nombres d'elements et longueurs : comptes par Revit sans les regles du metre.
            if (revitTotals != null)
            {
                foreach (var (cat, label) in Counts)
                {
                    if (!revitTotals.TryGetValue(RevitValues.CountKey(cat), out double r)) continue;
                    double b = host.Where(e => e.Category == cat).Select(Key).Distinct().Count();
                    Add(label, "U", b, r, 0.0,
                        "Éléments présents dans Revit mais absents du BOQ : exclus (paramètre DanCI_BOQ_Exclure), non classés ou non métrables — voir l'onglet Exclus.",
                        "Le BOQ compte plus d'éléments que Revit : vérifier les doublons (liens, pièces).");
                }
                if (revitTotals.TryGetValue(RevitValues.LengthKey("OST_PipeCurves"), out double pipes))
                    Add("Longueur des canalisations", "ml", host.Where(e => e.Category == "OST_PipeCurves" && e.Kind == QuantityKinds.Length).Sum(e => e.Value), pipes, 0.5,
                        "Canalisations présentes dans Revit mais absentes du BOQ : exclues ou non classées — voir l'onglet Exclus.",
                        "Le BOQ dépasse la longueur de Revit : vérifier les doublons.");
            }
            return list;
        }
    }
}

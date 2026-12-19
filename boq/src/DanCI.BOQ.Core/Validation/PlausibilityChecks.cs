using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using DanCI.BOQ.Core.Model;

namespace DanCI.BOQ.Core.Validation
{
    /// <summary>Un controle de vraisemblance : ratio du projet compare a une fourchette usuelle.</summary>
    public sealed class PlausibilityCheck
    {
        public string Subject { get; set; }
        public string Value { get; set; }
        public string UsualRange { get; set; }
        /// <summary>« Conforme », « À vérifier », « Information ».</summary>
        public string Status { get; set; }
        public string Advice { get; set; }
        public bool IsWarning => Status == PlausibilityChecks.Check;
    }

    /// <summary>
    /// CONTROLES DE VRAISEMBLANCE du metre : ratios de chantier usuels (acier / beton, coffrage / beton,
    /// fouilles / beton de fondation...) et bilan des terres, compares a des fourchettes de batiment courant.
    /// Un ratio hors fourchette n'est pas une erreur : c'est un point a regarder avant de remettre le devis.
    /// </summary>
    public static class PlausibilityChecks
    {
        public const string Ok = "Conforme";
        public const string Check = "À vérifier";
        public const string Info = "Information";
        private static readonly CultureInfo Fr = CultureInfo.GetCultureInfo("fr-FR");

        public static List<PlausibilityCheck> Build(BoqResult boq)
        {
            var list = new List<PlausibilityCheck>();
            if (boq == null) return list;
            var q = boq.AllLines.Where(l => !l.IsUnclassified).SelectMany(l => l.Contributions).Select(c => c.Element).ToList();
            double Sum(Func<ElementQuantity, bool> f) => q.Where(f).Sum(e => e.Value);
            bool Cat(ElementQuantity e, params string[] cats) => cats.Contains(e.Category);
            string Host(ElementQuantity e) => e.Parameters != null && e.Parameters.TryGetValue("HoteCategorie", out string h) && !string.IsNullOrEmpty(h) ? h : e.Category;

            void Ratio(string subject, double num, double den, string unit, double min, double max, string advice, string fmt = "0.0")
            {
                if (den <= 1e-9 || num <= 0) return;
                double r = num / den;
                list.Add(new PlausibilityCheck
                {
                    Subject = subject, Value = r.ToString(fmt, Fr) + " " + unit, UsualRange = min.ToString("0.##", Fr) + " à " + max.ToString("0.##", Fr) + " " + unit,
                    Status = r >= min && r <= max ? Ok : Check, Advice = r >= min && r <= max ? "Dans la fourchette usuelle." : advice
                });
            }

            double concrete = Sum(e => e.Kind == QuantityKinds.ConcreteVolume);
            double rebar = Sum(e => e.Kind == QuantityKinds.Reinforcement && e.Unit == BoqUnit.Kilogram);
            Ratio("Armatures / béton armé (ensemble)", rebar, concrete, "kg/m³", 70, 140,
                "Comparer avec la note de calcul ; vérifier les ratios d'armatures (Réglages du métré) et les armatures modélisées.");
            foreach (var (label, cats, min, max) in new[]
            {
                ("Armatures / béton — fondations", new[] { "OST_StructuralFoundation" }, 40.0, 90.0),
                ("Armatures / béton — poteaux", new[] { "OST_StructuralColumns", "OST_Columns" }, 100.0, 200.0),
                ("Armatures / béton — poutres", new[] { "OST_StructuralFraming" }, 90.0, 160.0),
                ("Armatures / béton — dalles", new[] { "OST_Floors", "OST_Roofs" }, 60.0, 120.0),
                ("Armatures / béton — voiles et pieds-droits", new[] { "OST_Walls" }, 40.0, 100.0)
            })
            {
                Ratio(label, Sum(e => e.Kind == QuantityKinds.Reinforcement && e.Unit == BoqUnit.Kilogram && cats.Contains(Host(e))),
                    Sum(e => e.Kind == QuantityKinds.ConcreteVolume && Cat(e, cats)), "kg/m³", min, max,
                    "Ratio inhabituel pour cette famille d'éléments : vérifier le ratio utilisé ou les armatures modélisées.");
            }
            double formwork = Sum(e => e.Kind == QuantityKinds.Formwork);
            double superConcrete = Sum(e => e.Kind == QuantityKinds.ConcreteVolume && !Cat(e, "OST_StructuralFoundation"));
            Ratio("Coffrage / béton de superstructure", Sum(e => e.Kind == QuantityKinds.Formwork && !Cat(e, "OST_StructuralFoundation")), superConcrete, "m²/m³", 4, 10,
                "Trop faible : éléments non coffrés (non structurels ?) ; trop fort : éléments minces ou contacts non déduits.");
            double foundConcrete = Sum(e => e.Kind == QuantityKinds.ConcreteVolume && Cat(e, "OST_StructuralFoundation"));
            double pits = Sum(e => e.Kind == QuantityKinds.Excavation && Cat(e, "OST_StructuralFoundation") &&
                                   !(e.Parameters != null && e.Parameters.TryGetValue(ExcavationKinds.Parameter, out string k) && k == ExcavationKinds.Buried));
            Ratio("Fouilles des fondations / béton des fondations", pits, foundConcrete, "m³/m³", 1.2, 4.5,
                "Vérifier le niveau du terrain naturel (Réglages du métré) et la surlargeur de travail.");
            Ratio("Béton de propreté / béton des fondations", Sum(e => e.Kind == QuantityKinds.BlindingConcrete), foundConcrete, "m³/m³", 0.03, 0.30,
                "Vérifier l'épaisseur et le débord du béton de propreté (extraction.json).", "0.00");

            // Bilan des terres : deblais = remblai + evacuation / foisonnement.
            double cut = Sum(e => e.Kind == QuantityKinds.Excavation || e.Kind == QuantityKinds.BulkExcavation);
            double fill = Sum(e => e.Kind == QuantityKinds.Backfill);
            double spoil = Sum(e => e.Kind == QuantityKinds.SpoilRemoval);
            if (cut > 0)
            {
                list.Add(new PlausibilityCheck
                {
                    Subject = "Bilan des terres", Status = Info, UsualRange = "—",
                    Value = "déblais " + cut.ToString("N1", Fr) + " m³ ; remblai " + fill.ToString("N1", Fr) + " m³ ; évacuation " + spoil.ToString("N1", Fr) + " m³ (foisonnés)",
                    Advice = "Déblais en place = remblai + évacuation ÷ foisonnement. Le remblai est réutilisé sur place, le reste est évacué."
                });
                if (fill > cut + 1e-6)
                    list.Add(new PlausibilityCheck { Subject = "Remblai supérieur aux déblais", Value = fill.ToString("N1", Fr) + " m³", UsualRange = "≤ déblais", Status = Check,
                        Advice = "Incohérent : vérifier les fouilles et les volumes de béton enterrés." });
            }

            // Fiabilite et completude.
            if (boq.ReliabilityIndex.HasValue)
                list.Add(new PlausibilityCheck
                {
                    Subject = "Part du montant issue de quantités mesurées", Value = (boq.ReliabilityIndex.Value * 100m).ToString("0.0", Fr) + " %", UsualRange = "≥ 70 %",
                    Status = boq.ReliabilityIndex.Value >= 0.70m ? Ok : Check,
                    Advice = boq.ReliabilityIndex.Value >= 0.70m ? "Le devis repose surtout sur des quantités mesurées dans la maquette."
                        : "Beaucoup d'estimations : modéliser les ouvrages importants (armatures, finitions) ou faire valider les hypothèses."
                });
            int unpriced = boq.AllLines.Count(l => !l.IsUnclassified && l.Quantity != 0m && !l.UnitPrice.HasValue);
            list.Add(new PlausibilityCheck { Subject = "Lignes sans prix unitaire", Value = unpriced.ToString(Fr), UsualRange = "0", Status = unpriced == 0 ? Ok : Check,
                Advice = unpriced == 0 ? "Toutes les lignes sont chiffrées." : "Le total est un minorant : compléter le bordereau des prix." });
            int unclassified = boq.AllLines.Where(l => l.IsUnclassified).Sum(l => l.Contributions.Count);
            list.Add(new PlausibilityCheck { Subject = "Éléments non classés", Value = unclassified.ToString(Fr), UsualRange = "0", Status = unclassified == 0 ? Ok : Check,
                Advice = unclassified == 0 ? "Tous les éléments métrés sont rattachés à un article." : "Rattacher ces éléments à un article (règles de mapping) ou les exclure." });
            return list;
        }
    }
}

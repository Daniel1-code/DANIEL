using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using DanCI.BOQ.Core;
using DanCI.BOQ.Core.Extraction;
using DanCI.BOQ.Core.Model;
using DanCI.BOQ.Core.Pricing;

namespace DanCI.BOQ.Export
{
    /// <summary>
    /// NOTE DE METHODE (une page) : comment ce devis a ete etabli — source des quantites, ce qui est mesure,
    /// ce qui est estime et selon quelles conventions (valeurs du projet), comment lire le document.
    /// Tiree des reglages et des resultats reels de l'analyse : rien n'est generique.
    /// </summary>
    public static class MethodNote
    {
        private static readonly CultureInfo Fr = CultureInfo.GetCultureInfo("fr-FR");

        public static List<(string Title, List<string> Lines)> Build(ExportContext ctx)
        {
            var sections = new List<(string, List<string>)>();
            BoqResult boq = ctx?.Boq;
            if (boq == null) return sections;
            ExtractionSettings x = ctx.Configuration?.Extraction ?? new ExtractionSettings();
            EstimateSettings s = ctx.Configuration?.Settings ?? new EstimateSettings();
            var elements = boq.AllLines.Where(l => !l.IsUnclassified).SelectMany(l => l.Contributions).Select(c => c.Element).ToList();
            int elementCount = elements.Select(ElementRef.Of).Distinct().Count();
            string F(double v, string fmt = "0.##") => v.ToString(fmt, Fr);

            sections.Add(("Objet et source", new List<string>
            {
                "Projet : " + ctx.ProjectTitle + (string.IsNullOrWhiteSpace(ctx.Project?.Number) ? string.Empty : " — n° " + ctx.Project.Number) + ". Maquette : " +
                    (ctx.DocumentTitle ?? "—") + " (" + (ctx.ScopeDescription ?? "modèle entier") + ").",
                "Toutes les quantités sont extraites de la maquette Revit par " + ProductInfo.Name + " " + ProductInfo.ApplicationVersion +
                    ", en lecture seule, le " + ctx.GeneratedAt.ToString("dd/MM/yyyy à HH:mm", Fr) + " : " + elementCount.ToString("N0", Fr) + " élément(s) métré(s).",
                "Empreinte du métré : " + DanCI.BOQ.Core.Validation.QuantityFingerprint.Short(ctx.Fingerprint) +
                    "… Une nouvelle analyse de la même maquette redonne la même empreinte (code QR en fin de document)."
            }));

            var measuredKinds = elements.Where(e => e.Reliability == Reliability.Measured).Select(e => KindLabel(e.Kind)).Where(k => k != null).Distinct().ToList();
            sections.Add(("Ce qui est mesuré dans la maquette", new List<string>
            {
                measuredKinds.Count == 0 ? "Quantités saisies ou estimées seulement (aucune mesure directe identifiée)." : "Mesuré : " + string.Join(", ", measuredKinds) + ".",
                "Désignations : familles, types, matériaux et dimensions de la maquette (sections, hauteurs, longueurs, épaisseurs lues dans Revit) ; " +
                    "descriptif : Description et Commentaires des types Revit.",
                boq.ReliabilityIndex.HasValue ? "Part du montant issue de quantités mesurées : " + (boq.ReliabilityIndex.Value * 100m).ToString("0.0", Fr) + " %." : "Montant : prix à compléter."
            }));

            var est = new List<string>();
            bool Has(string kind) => elements.Any(e => e.Kind == kind && e.Reliability == Reliability.Estimated);
            if (Has(QuantityKinds.Reinforcement))
                est.Add("Armatures non modélisées : ratio kg/m³ par famille d'éléments structurels (" +
                        string.Join(", ", (x.RebarRatios ?? new List<RebarRatio>()).Take(5).Select(r => r.Designation + " " + r.KgPerM3.ToString("0", Fr))) + ").");
            if (elements.Any(e => e.Kind == QuantityKinds.Formwork))
                est.Add("Coffrage : faces latérales et sous-faces des éléments structurels en béton, moins les contacts ; dessus de pente < " + F(x.Formwork?.MaxUncoveredTopSlopeDeg ?? 30, "0") + "° non coffrés.");
            if (elements.Any(e => e.Kind == QuantityKinds.Excavation))
                est.Add("Terrassement depuis le terrain naturel « " + (x.Excavation?.NaturalGroundLevel ?? "non désigné") + " » (décalage " + F(x.Excavation?.OffsetM ?? 0) + " m) : " +
                        "fouilles sous poteaux et sous semelles (surlargeur " + F(x.Excavation?.WorkingMarginM ?? 0.3) + " m), rigoles sous murs du premier niveau (profondeur " +
                        F(x.WallTrenches?.DepthM ?? 0.8) + " m), volumes enterrés des éléments.");
            if (Has(QuantityKinds.BlindingConcrete)) est.Add("Béton de propreté : épaisseur " + F(x.Blinding?.ThicknessM ?? 0.05) + " m, débord " + F(x.Blinding?.OverhangM ?? 0.05) + " m.");
            if (elements.Any(e => e.Kind == QuantityKinds.Backfill || e.Kind == QuantityKinds.SpoilRemoval))
                est.Add("Remblai = fouille − béton enterré − propreté ; évacuation = (déblais − remblai) × foisonnement " + F(x.GeneralEarthworks?.BulkingFactor ?? 1.25) + ".");
            if (Has(QuantityKinds.Plaster) || Has(QuantityKinds.Paint) || Has(QuantityKinds.FloorFinish))
                est.Add("Finitions non modélisées (enduits, peinture, revêtements de sol, faïence h = " + F(x.EstimatedFinishes?.WallTilingHeightM ?? 2.1) + " m, plafonds) : à partir des faces des murs et des pièces.");
            if (Has(QuantityKinds.Hardcore) || Has(QuantityKinds.Polythene))
                est.Add("Dallage sur terre-plein : hérisson " + F(x.SlabsOnGrade?.HardcoreThicknessM ?? 0.2) + " m et polyane sous les dallages.");
            if (elements.Any(e => e.Kind == QuantityKinds.Masonry && e.Reliability == Reliability.Estimated))
                est.Add("Murs non structurels modélisés en béton : métrés en maçonnerie de blocs de ciment creux de 15 ou 20 cm selon l'épaisseur.");
            if (est.Count == 0) est.Add("Aucune quantité estimée.");
            est.Add("Jamais estimés : charpente métallique, assemblages, plomberie, électricité et CVC — seuls les éléments présents dans la maquette entrent au BOQ.");
            sections.Add(("Ce qui est estimé, et comment", est));

            var materials = ctx.Configuration?.Materials;
            sections.Add(("Conventions du devis", new List<string>
            {
                "Organisation du BOQ : corps d'état (Gros œuvre, Second œuvre, Lots techniques, VRD) > lot (Terrassements, Maçonnerie, Menuiseries – Huisserie, Plomberie…) > " +
                    "catégorie Revit (Poteaux, Murs, Portes, Appareils sanitaires…) ou nature du travail (Coffrages, Armatures, Fouilles) > une ligne par type Revit.",
                "Béton armé dosé à " + (materials?.Concretes?.FirstOrDefault()?.CementKg.ToString("0", Fr) ?? "350") + " kg/m³ de ciment ; coffrage et armatures pour les seuls éléments structurels ; " +
                    "murs non structurels en blocs de ciment creux.",
                (s.PricedQuantity == PricedQuantity.Brute ? "Quantités valorisées BRUTES (nettes × coefficients de pertes) : prix unitaires hors pertes. "
                                                          : "Quantités valorisées NETTES : pertes comprises dans les prix unitaires. ") +
                    "Devise " + s.Currency + ", TVA " + s.VatPercent.ToString("0.##", Fr) + " %.",
                "Aucun prix n'est fourni par le logiciel : prix saisis par l'entreprise (bordereau) ou calculés par le sous-détail (déboursé sec × K)."
            }));

            sections.Add(("Comment lire ce document", new List<string>
            {
                "Mesuré = lu sur la géométrie ou un paramètre de Revit ; Estimé = calculé selon une convention, l'hypothèse est toujours affichée ; Manuel = forfait saisi ; À chiffrer = sans prix.",
                "Pages de contrôle : « Hypothèses à valider » (tout ce qui est estimé, avec visa), « Contrôles de vraisemblance » (ratios du projet / fourchettes usuelles), " +
                    "« Recoupement avec Revit » (totaux du BOQ / valeurs calculées par Revit).",
                "Traçabilité : le classeur Excel donne, pour chaque ligne, les éléments Revit, leur méthode de mesure et leur hypothèse (feuille Détail du métré)."
            }));
            return sections;
        }

        private static string KindLabel(string kind)
        {
            switch (kind)
            {
                case QuantityKinds.ConcreteVolume: return "volumes de béton (par matériau, après jointures)";
                case QuantityKinds.Reinforcement: return "armatures modélisées";
                case QuantityKinds.Masonry: return "surfaces de maçonnerie (ouvertures déduites)";
                case QuantityKinds.StructuralSteel: return "charpente métallique";
                case QuantityKinds.Count: return "menuiseries, appareils et équipements (nombres)";
                case QuantityKinds.Length: return "canalisations, conduits et linéaires";
                case QuantityKinds.Roofing: return "couverture";
                case QuantityKinds.Waterproofing: return "étanchéité";
                case QuantityKinds.FloorFinish: return "revêtements modélisés";
                case QuantityKinds.Area: return "surfaces (faux-plafonds, murs-rideaux…)";
                default: return null;
            }
        }
    }
}

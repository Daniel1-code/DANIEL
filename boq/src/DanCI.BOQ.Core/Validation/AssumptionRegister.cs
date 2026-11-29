using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using DanCI.BOQ.Core.Configuration;
using DanCI.BOQ.Core.Model;
using DanCI.BOQ.Core.Planning;
using DanCI.BOQ.Core.Pricing;

namespace DanCI.BOQ.Core.Validation
{
    /// <summary>Une hypothese a faire valider (maitre d'ouvrage, controleur, entreprise).</summary>
    public sealed class AssumptionItem
    {
        public int Number { get; set; }
        public string Domain { get; set; }
        public string Subject { get; set; }
        public string Value { get; set; }
        /// <summary>Ou elle intervient : articles, elements, heures, montant expose.</summary>
        public string UsedIn { get; set; }
        /// <summary>Montant HT des articles concernes (exposition), null si sans objet.</summary>
        public decimal? Exposure { get; set; }
        public string Source { get; set; }
        /// <summary>« À VALIDER », « À RENSEIGNER », « Validé ».</summary>
        public string Status { get; set; }
        public bool IsOpen => Status != AssumptionRegister.Validated;
    }

    /// <summary>
    /// REGISTRE DES HYPOTHESES A VALIDER : tout ce que l'extension ESTIME, en un seul endroit, avec la
    /// valeur retenue, l'endroit ou elle intervient, le montant expose et le fichier ou la modifier.
    /// Ne montre que ce qui sert reellement au projet analyse (articles presents dans le modele).
    /// </summary>
    public static class AssumptionRegister
    {
        public const string ToValidate = "À VALIDER";
        public const string ToFill = "À RENSEIGNER";
        public const string Validated = "Validé";
        private static readonly CultureInfo Fr = CultureInfo.GetCultureInfo("fr-FR");

        public static List<AssumptionItem> Build(BoqResult boq, BoqConfiguration cfg, WorkPlan plan = null, SubDetailSettings subDetail = null)
        {
            var items = new List<AssumptionItem>();
            if (boq == null) return items;
            cfg = cfg ?? new BoqConfiguration();
            string cur = boq.Currency.ToString();
            var lines = boq.AllLines.Where(l => !l.IsUnclassified && l.Quantity != 0m).ToList();
            void Add(string domain, string subject, string value, string usedIn, decimal? exposure, string source, string status) =>
                items.Add(new AssumptionItem { Domain = domain, Subject = subject, Value = value, UsedIn = usedIn, Exposure = exposure, Source = source, Status = status });
            string Lines(IEnumerable<BoqLine> ls)
            {
                var codes = ls.Select(l => l.ArticleCode ?? l.Code).Distinct().ToList();
                return codes.Count + " article(s) : " + string.Join(", ", codes.Take(8)) + (codes.Count > 8 ? "…" : string.Empty);
            }
            decimal? Amount(IEnumerable<BoqLine> ls)
            {
                var a = ls.Where(l => l.Amount.HasValue).ToList();
                return a.Count == 0 ? (decimal?)null : a.Sum(l => l.Amount.Value);
            }

            // 1. Quantites ESTIMEES par le metre (ratios, finitions estimees, valeurs par defaut).
            var estimated = lines.SelectMany(l => l.Contributions.Where(c => c.Element.Reliability == Reliability.Estimated).Select(c => (Line: l, c.Element)))
                .GroupBy(x => (Article: x.Line.ArticleCode ?? x.Line.Code, Kind: x.Element.Kind));
            foreach (var g in estimated.OrderBy(g => g.Key.Article, StringComparer.Ordinal))
            {
                var ls = g.Select(x => x.Line).Distinct().ToList();
                // Montant expose : part estimee de chaque ligne (au prorata des quantites).
                decimal? exposure = null;
                foreach (BoqLine l in ls.Where(l => l.Amount.HasValue))
                {
                    double all = l.Contributions.Sum(c => c.Element.Value), est = g.Where(x => x.Line == l).Sum(x => x.Element.Value);
                    if (all > 0) exposure = (exposure ?? 0m) + l.Amount.Value * (decimal)(est / all);
                }
                string example = g.Select(x => x.Element.Assumption).FirstOrDefault(a => !string.IsNullOrWhiteSpace(a)) ?? "valeur estimée";
                Add("Métré", "Quantités estimées — " + g.Key.Article + " " + ls[0].Designation.Trim(),
                    example.Length > 160 ? example.Substring(0, 157) + "…" : example,
                    g.Count() + " élément(s), " + g.Sum(x => x.Element.Value).ToString("N2", Fr) + " " + ls[0].Unit.Symbol(),
                    exposure.HasValue ? Math.Round(exposure.Value, 2) : (decimal?)null, "extraction.json / coefficients.json (voir l'origine de chaque élément)", ToValidate);
            }

            // 2. Ratios d'armatures effectivement utilises.
            var ratioLines = lines.Where(l => l.Contributions.Any(c => c.Element.Kind == QuantityKinds.Reinforcement && c.Element.Reliability == Reliability.Estimated)).ToList();
            foreach (var r in cfg.Extraction?.RebarRatios ?? new List<DanCI.BOQ.Core.Extraction.RebarRatio>())
            {
                if (ratioLines.Count == 0) break;
                Add("Métré", "Ratio d'armatures — " + (r.Designation ?? r.Category?.ToString()), r.KgPerM3.ToString("0.##", Fr) + " kg/m³ de béton",
                    "éléments en béton sans armature modélisée (" + Lines(ratioLines) + ")", null, "extraction.json « ratiosArmatures »" + (string.IsNullOrWhiteSpace(r.Source) ? string.Empty : " — " + r.Source),
                    r.NeedsValidation ? ToValidate : Validated);
            }

            // 3. Coefficients de pertes et de foisonnement appliques.
            foreach (var g in lines.SelectMany(l => l.Coefficients.Select(c => (Line: l, Coef: c))).GroupBy(x => x.Coef.Code))
            {
                var c = g.First().Coef;
                var ls = g.Select(x => x.Line).Distinct().ToList();
                Add("Métré", "Coefficient " + c.Code + " — " + c.Designation, "+" + (c.Value * 100m).ToString("0.##", Fr) + " %", Lines(ls), Amount(ls),
                    "coefficients.json", c.NeedsValidation ? ToValidate : Validated);
            }

            // 4. Rendements et effectifs (temps unitaires et durees du planning).
            PlanningSettings ps = cfg.Planning ?? new PlanningSettings();
            var times = UnitTimes.Build(boq, ps, cfg.Prices);
            foreach (var g in times.GroupBy(t => t.Basis).OrderBy(g => g.First().LotCode, StringComparer.Ordinal))
            {
                UnitTimeRow t = g.First();
                Add("Planning", "Rendement — lot " + t.LotCode + " " + t.LotDesignation + " (" + t.Unit.Symbol() + ")",
                    t.PerDay.ToString("0.##", Fr) + " " + t.Unit.Symbol() + "/jour, équipe de " + t.Workers + " ouvrier(s)",
                    g.Count() + " article(s), " + g.Sum(x => x.TotalHours).ToString("N0", Fr) + " heures-homme",
                    null, t.IsDefaultRate ? "planning.json « rendements » : aucun rendement pour cet article (10/j par défaut)" : t.Basis, t.IsDefaultRate ? ToFill : ToValidate);
            }
            Add("Planning", "Calendrier", ps.WorkingDaysPerWeek + " jours ouvrés/semaine, " + ps.HoursPerDay.ToString("0.#", Fr) + " h/jour, " + (ps.Holidays?.Count ?? 0) + " jour(s) férié(s)",
                "toutes les durées et dates", null, "planning.json « joursOuvresParSemaine », « heuresParJour », « feries »", ToValidate);
            Add("Planning", "Durées et délais forfaitaires",
                "installation de chantier " + ps.SiteSetupDays + " j ; séchage entre niveaux " + ps.LevelLagDays + " j ; maçonnerie après structure " + ps.MasonryLagDays + " j ; durée mini " + ps.MinDays + " j",
                plan != null ? plan.Tasks.Count + " tâches, réception le " + plan.FinishDate.ToString("dd/MM/yyyy", Fr) : "planning", null,
                "planning.json « installationChantierJours », « delaiEntreNiveauxJours », « delaiMaconnerieJours »", ToValidate);

            // 5. Dosages et conversions en materiaux (approvisionnements, sous-detail).
            var m = cfg.Materials;
            if (m != null)
            {
                foreach (var mix in m.Concretes ?? new List<DanCI.BOQ.Core.Materials.ConcreteMix>())
                    Add("Matériaux", "Dosage du béton " + mix.Designation, mix.CementKg.ToString("0", Fr) + " kg de ciment, " + mix.SandM3.ToString("0.##", Fr) + " m³ de sable, " +
                        mix.GravelM3.ToString("0.##", Fr) + " m³ de gravier, " + mix.WaterL.ToString("0", Fr) + " l d'eau par m³", "approvisionnements, sous-détail du béton", null, "materiaux.json « betons »", ToValidate);
                Add("Matériaux", "Maçonnerie", m.BlocksPerM2.ToString("0.##", Fr) + " blocs/m², mortier de pose " + m.LayingMortarM3PerM2.ToString("0.###", Fr) + " m³/m²",
                    "approvisionnements, sous-détail", null, "materiaux.json « blocsParM2 », « mortierPoseM3ParM2 »", ToValidate);
                Add("Matériaux", "Enduits, coffrage, peinture", "enduit " + (m.PlasterThicknessM * 1000m).ToString("0.#", Fr) + " mm ; coffrage " + m.FormworkReuses.ToString("0.#", Fr) +
                    " réemplois ; peinture " + m.PaintCoats.ToString("0", Fr) + " couches à " + m.PaintCoverageM2PerL.ToString("0.#", Fr) + " m²/l",
                    "approvisionnements, sous-détail", null, "materiaux.json", ToValidate);
            }

            // 6. Sous-detail de prix.
            SubDetailSettings sd = subDetail ?? cfg.SubDetail ?? new SubDetailSettings();
            Add("Prix", "Taux horaire chargé de la main-d'œuvre", sd.HourlyRate.HasValue ? sd.HourlyRate.Value.ToString("N2", Fr) + " " + cur + "/h" : "non renseigné",
                "main-d'œuvre de tous les sous-détails", null, "onglet Sous-détail des prix / sous_detail.json", sd.HourlyRate.HasValue ? ToValidate : ToFill);
            Add("Prix", "Coefficient de vente K", sd.SaleCoefficient.ToString("0.000", Fr) + " (frais de chantier " + sd.SiteCostsPct.ToString("0.#", Fr) + " %, frais généraux " +
                sd.OverheadPct.ToString("0.#", Fr) + " %, aléas " + sd.RiskPct.ToString("0.#", Fr) + " %, bénéfice " + sd.ProfitPct.ToString("0.#", Fr) + " %)",
                "prix de vente calculés", null, "onglet Sous-détail des prix", sd.SaleCoefficient == 1m ? ToFill : ToValidate);
            var subRows = PriceSubDetail.Build(boq, cfg.Materials, ps, sd, cfg.Prices);
            var missingPrices = subRows.SelectMany(r => r.Components).Where(c => !c.Price.HasValue).Select(c => c.Material).Distinct().ToList();
            if (missingPrices.Count > 0)
                Add("Prix", "Prix d'achat des matériaux", missingPrices.Count + " prix manquant(s) : " + string.Join(", ", missingPrices.Take(6)) + (missingPrices.Count > 6 ? "…" : string.Empty),
                    subRows.Count(r => !r.IsComplete) + " sous-détail(s) incomplet(s)", null, "onglet Sous-détail des prix", ToFill);
            foreach (var rule in (sd.Compositions ?? new List<CompositionRule>()).Where(r => subRows.Any(x => x.Components.Any(c => c.Basis != null && r.Designation != null && c.Basis.Contains(r.Designation)))))
                Add("Prix", "Composition — " + rule.Designation, string.Join(" ; ", rule.Items.Select(i => i.PerUnit.ToString("0.###", Fr) + " " + i.Unit + " " + i.Material.Replace(" — {type}", string.Empty).Replace(" — {materiau}", string.Empty))),
                    "sous-détail des articles " + rule.Articles, null, "sous_detail.json « compositions »", ToValidate);

            // 7. Prix unitaires manquants et descriptions types.
            var unpriced = lines.Where(l => !l.UnitPrice.HasValue && !l.IsManual).ToList();
            if (unpriced.Count > 0)
                Add("Prix", "Prix unitaires manquants", unpriced.Count + " ligne(s) sans prix : montant du devis incomplet", Lines(unpriced), null, "Bordereau des prix (onglet BPU)", ToFill);
            var typed = DescriptiveBoq.Build(boq, cfg.Mapping).Where(r => !r.PrescriptionFromCatalog).ToList();
            if (typed.Count > 0)
                Add("Descriptif", "Descriptions absentes du modèle", typed.Count + " ligne(s) sans description dans le modèle Revit", string.Join(", ", typed.Select(t => t.Code).Distinct().Take(10)) + (typed.Count > 10 ? "…" : string.Empty),
                    null, "Revit : propriétés du type > Description / Commentaires du type", ToFill);

            for (int i = 0; i < items.Count; i++) items[i].Number = i + 1;
            return items;
        }
    }
}

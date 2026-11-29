using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Globalization;
using System.Linq;
using System.Windows.Data;
using System.Windows.Input;
using DanCI.BOQ.Core.Pricing;
using DanCI.BOQ.UI.Mvvm;

namespace DanCI.BOQ.UI.ViewModels
{
    /// <summary>Prix d'achat d'un materiau saisi dans l'onglet « Sous-détail des prix ».</summary>
    public sealed class MaterialPriceRow : ObservableObject
    {
        private string priceInput;
        public string Material { get; set; }
        public string Unit { get; set; }
        /// <summary>Nombre d'articles du modele qui utilisent ce materiau.</summary>
        public int UsedBy { get; set; }
        public string UsedText => UsedBy > 0 ? UsedBy + " article(s)" : "non utilisé";
        public string PriceInput { get => priceInput; set => Set(ref priceInput, value); }
    }

    /// <summary>Onglet « Sous-détail des prix » : hypotheses du projet, deboursé sec par article, adoption des prix calcules.</summary>
    public sealed partial class BoqWindowViewModel
    {
        private SubDetailSettings savedSubDetail;
        private List<SubDetailRow> subDetailRows = new List<SubDetailRow>();
        private string hourlyRateInput, siteCostsInput, overheadInput, riskInput, profitInput, equipmentInput;
        private ICommand saveSubDetailCommand, adoptSubDetailCommand;

        /// <summary>Sous-detail enregistre dans le projet ; null = celui de l'installation (config\sous_detail.json).</summary>
        public SubDetailSettings ProjectSubDetail => savedSubDetail;

        private SubDetailSettings EffectiveSubDetail => SubDetailSettings.Merge(savedSubDetail, outcome?.Configuration?.SubDetail);

        public ObservableCollection<MaterialPriceRow> SubDetailMaterials { get; } = new ObservableCollection<MaterialPriceRow>();
        public System.ComponentModel.ICollectionView SubDetailView { get; private set; }
        public string SubDetailSummary { get; private set; } = "Lancez l'analyse : le sous-détail se calcule pour chaque article à partir des temps unitaires et des dosages.";
        public string SaleCoefficientText { get; private set; } = "K = 1,000";

        public string HourlyRateInput { get => hourlyRateInput; set => Set(ref hourlyRateInput, value); }
        public string SiteCostsInput { get => siteCostsInput; set { if (Set(ref siteCostsInput, value)) RefreshK(); } }
        public string OverheadInput { get => overheadInput; set { if (Set(ref overheadInput, value)) RefreshK(); } }
        public string RiskInput { get => riskInput; set { if (Set(ref riskInput, value)) RefreshK(); } }
        public string ProfitInput { get => profitInput; set { if (Set(ref profitInput, value)) RefreshK(); } }
        public string EquipmentInput { get => equipmentInput; set => Set(ref equipmentInput, value); }


        private static string Show(decimal? v) => v.HasValue ? v.Value.ToString("0.####", Fr) : string.Empty;

        private static bool TryNumber(string text, string label, List<string> errors, out decimal? value)
        {
            value = null;
            string t = (text ?? string.Empty).Replace(" ", string.Empty).Replace(" ", string.Empty).Replace(',', '.').Trim();
            if (t.Length == 0) return true;
            if (decimal.TryParse(t, NumberStyles.Number, CultureInfo.InvariantCulture, out decimal v) && v >= 0m)
            {
                value = v;
                return true;
            }
            errors.Add(label + " « " + text + " » invalide");
            return false;
        }

        private void RefreshK()
        {
            var e = new List<string>();
            TryNumber(siteCostsInput, "", e, out decimal? a);
            TryNumber(overheadInput, "", e, out decimal? b);
            TryNumber(riskInput, "", e, out decimal? c);
            TryNumber(profitInput, "", e, out decimal? d);
            decimal k = (1 + (a ?? 0) / 100m) * (1 + (b ?? 0) / 100m) * (1 + (c ?? 0) / 100m) * (1 + (d ?? 0) / 100m);
            SaleCoefficientText = e.Count > 0 ? "K : valeur invalide" : "K = " + k.ToString("0.000", Fr);
            Raise(nameof(SaleCoefficientText));
        }

        /// <summary>Calcule le sous-detail ; fillInputs = recharger les champs depuis les hypotheses enregistrees.</summary>
        private void LoadSubDetail(AnalysisOutcome result, bool fillInputs)
        {
            if (result?.Boq == null) return;
            SubDetailSettings s = EffectiveSubDetail;
            subDetailRows = PriceSubDetail.Build(result.Boq, result.Configuration?.Materials, result.Configuration?.Planning ?? new DanCI.BOQ.Core.Planning.PlanningSettings(),
                s, result.Configuration?.Prices);
            if (fillInputs)
            {
                hourlyRateInput = Show(s.HourlyRate);
                siteCostsInput = Show(s.SiteCostsPct);
                overheadInput = Show(s.OverheadPct);
                riskInput = Show(s.RiskPct);
                profitInput = Show(s.ProfitPct);
                equipmentInput = Show(s.EquipmentPctFor("*"));
                foreach (string n in new[] { nameof(HourlyRateInput), nameof(SiteCostsInput), nameof(OverheadInput), nameof(RiskInput), nameof(ProfitInput), nameof(EquipmentInput) }) Raise(n);
                RefreshK();
                // Materiaux : ceux reellement utilises par les articles du modele en tete.
                var used = subDetailRows.SelectMany(r => r.Components.Select(c => (r.ArticleCode, c.Material, c.Unit)))
                    .GroupBy(x => x.Material, StringComparer.OrdinalIgnoreCase)
                    .ToDictionary(g => g.Key, g => (Count: g.Select(x => x.ArticleCode).Distinct().Count(), Unit: g.First().Unit), StringComparer.OrdinalIgnoreCase);
                var list = (s.MaterialPrices ?? new List<MaterialPrice>()).Select(m => new MaterialPriceRow
                {
                    Material = m.Material, Unit = m.Unit, PriceInput = Show(m.Price), UsedBy = used.TryGetValue(m.Material ?? string.Empty, out var u) ? u.Count : 0
                }).ToList();
                foreach (var kv in used.Where(kv => list.All(m => !string.Equals(m.Material, kv.Key, StringComparison.OrdinalIgnoreCase))))
                    list.Add(new MaterialPriceRow { Material = kv.Key, Unit = kv.Value.Unit, UsedBy = kv.Value.Count });
                // Seuls les materiaux REELLEMENT utilises par le modele sont proposes (les autres prix restent enregistres).
                SubDetailMaterials.Clear();
                foreach (var m in list.Where(m => m.UsedBy > 0).OrderBy(m => m.Material, StringComparer.CurrentCulture)) SubDetailMaterials.Add(m);
            }
            SubDetailView = CollectionViewSource.GetDefaultView(subDetailRows);
            SubDetailView.GroupDescriptions.Add(new PropertyGroupDescription(nameof(SubDetailRow.LotDesignation)));
            int complete = subDetailRows.Count(r => r.IsComplete);
            int noPrice = subDetailRows.Count(r => r.IsComplete && !r.CurrentPrice.HasValue);
            int far = subDetailRows.Count(r => r.GapPct.HasValue && Math.Abs(r.GapPct.Value) > 15m);
            string cur = result.Boq.Currency.ToString();
            decimal total = subDetailRows.Where(r => r.IsComplete).Sum(r => r.SalePrice.Value * r.Quantity);
            SubDetailSummary = complete + " article(s) sur " + subDetailRows.Count + " ont un sous-détail complet" +
                               (complete > 0 ? " — total au prix calculé : " + total.ToString("N0", Fr) + " " + cur + " HT" : string.Empty) +
                               (far > 0 ? " — ⚠ " + far + " PU actuel(s) à plus de 15 % du prix calculé" : string.Empty) +
                               (noPrice > 0 ? " — " + noPrice + " article(s) sans prix peuvent recevoir le prix calculé" : string.Empty) +
                               (complete < subDetailRows.Count ? ". Les autres sont à renseigner (taux horaire, prix d'achat ou composition : voir la dernière colonne)." : ".") +
                               (savedSubDetail == null ? " Hypothèses : installation (config\\sous_detail.json)." : " Hypothèses : enregistrées dans le projet.");
            foreach (string n in new[] { nameof(SubDetailView), nameof(SubDetailSummary) }) Raise(n);
        }

        private SubDetailSettings BuildSubDetail(List<string> errors)
        {
            SubDetailSettings b = EffectiveSubDetail;
            TryNumber(hourlyRateInput, "Taux horaire", errors, out decimal? rate);
            TryNumber(siteCostsInput, "Frais de chantier", errors, out decimal? fc);
            TryNumber(overheadInput, "Frais généraux", errors, out decimal? fg);
            TryNumber(riskInput, "Aléas", errors, out decimal? al);
            TryNumber(profitInput, "Bénéfice", errors, out decimal? bn);
            TryNumber(equipmentInput, "Matériel", errors, out decimal? eq);
            var s = new SubDetailSettings
            {
                SchemaVersion = 1, HourlyRate = rate,
                HourlyRateByLot = new Dictionary<string, decimal>(b.HourlyRateByLot ?? new Dictionary<string, decimal>(), StringComparer.Ordinal),
                EquipmentPctOfLabour = new Dictionary<string, decimal>(b.EquipmentPctOfLabour ?? new Dictionary<string, decimal>(), StringComparer.Ordinal),
                SiteCostsPct = fc ?? 0m, OverheadPct = fg ?? 0m, RiskPct = al ?? 0m, ProfitPct = bn ?? 0m,
                Compositions = savedSubDetail?.Compositions ?? new List<CompositionRule>(), // compositions propres au projet seulement : celles de l'installation restent a jour
                MaterialPrices = new List<MaterialPrice>()
            };
            s.EquipmentPctOfLabour["*"] = eq ?? 0m;
            foreach (MaterialPriceRow m in SubDetailMaterials)
            {
                TryNumber(m.PriceInput, "Prix de « " + m.Material + " »", errors, out decimal? p);
                s.MaterialPrices.Add(new MaterialPrice { Material = m.Material, Unit = m.Unit, Price = p });
            }
            // Prix deja saisis pour des materiaux absents de ce modele : conserves.
            foreach (MaterialPrice old in b.MaterialPrices ?? new List<MaterialPrice>())
                if (old.Price.HasValue && s.Price(old.Material) == null) s.MaterialPrices.Add(new MaterialPrice { Material = old.Material, Unit = old.Unit, Price = old.Price });
            return s;
        }

        /// <summary>Enregistre les hypotheses dans le projet et recalcule le sous-detail (PDF et Excel suivent).</summary>
        public ICommand SaveSubDetailCommand => saveSubDetailCommand ?? (saveSubDetailCommand = new RelayCommand(_ =>
        {
            var errors = new List<string>();
            SubDetailSettings s = BuildSubDetail(errors);
            if (errors.Count > 0)
            {
                Status = "Sous-détail NON enregistré : " + string.Join(" | ", errors.Take(4));
                return;
            }
            savedSubDetail = s;
            LoadSubDetail(outcome, fillInputs: false);
            if (string.IsNullOrEmpty(ProjectFilePath))
            {
                Status = "Sous-détail recalculé (le projet n'est pas encore enregistré : enregistrez le fichier Revit pour conserver ces hypothèses).";
                return;
            }
            host.RequestSaveProject(BuildProjectFile());
            Status = "Sous-détail enregistré dans le projet et recalculé — " + SubDetailSummary;
        }, _ => !IsBusy && outcome?.Boq != null));

        /// <summary>
        /// Donne aux articles SANS prix le prix de vente calcule (decompose matériaux / main-d'oeuvre / materiel x K).
        /// Les prix existants ne sont jamais remplaces.
        /// </summary>
        public ICommand AdoptSubDetailCommand => adoptSubDetailCommand ?? (adoptSubDetailCommand = new RelayCommand(_ =>
        {
            var cur = outcome?.Boq?.Currency ?? DanCI.BOQ.Core.Pricing.Currency.USD;
            var edits = new List<PriceEdit>();
            foreach (var g in subDetailRows.Where(r => !r.CurrentPrice.HasValue).GroupBy(r => (r.ArticleCode, r.LotCode)))
            {
                if (g.Any(r => !r.IsComplete)) continue;
                decimal q = g.Sum(r => r.Quantity);
                if (q <= 0m) continue;
                // Article reparti sur plusieurs lignes : moyenne ponderee par les quantites.
                decimal k = g.First().SaleCoefficient;
                decimal mat = Math.Round(g.Sum(r => r.Materials.Value * r.Quantity) / q * k, 2);
                decimal lab = Math.Round(g.Sum(r => r.Labour.Value * r.Quantity) / q * k, 2);
                decimal pu = Math.Round(g.Sum(r => r.SalePrice.Value * r.Quantity) / q, 2);
                if (pu <= 0m) continue;
                edits.Add(new PriceEdit
                {
                    Code = g.Key.ArticleCode, LotCode = g.Key.LotCode, Designation = g.First().Designation.Trim().TrimStart('–').Trim(), Unit = g.First().Unit,
                    UnitPrice = pu, Currency = cur, Date = DateTime.Today, Source = "Sous-détail DanCI (déboursé sec × K " + k.ToString("0.000", Fr) + ")",
                    Materials = mat, Labour = lab, Equipment = pu - mat - lab
                });
            }
            if (edits.Count == 0)
            {
                Status = "Aucun article sans prix n'a de sous-détail complet : renseignez le taux horaire et les prix d'achat, puis enregistrez.";
                return;
            }
            IsBusy = outcome != null;
            Status = "Adoption du prix calculé pour " + edits.Count + " article(s) sans prix (bibliothèque du projet) puis recalcul du BOQ…";
            host.RequestSaveSettings(BuildProjectFile(), edits, savedCompany);
        }, _ => !IsBusy && subDetailRows.Any(r => r.IsComplete && !r.CurrentPrice.HasValue)));
    }
}

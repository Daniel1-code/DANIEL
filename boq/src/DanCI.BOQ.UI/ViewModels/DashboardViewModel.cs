using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using DanCI.BOQ.Core.Dashboard;
using DanCI.BOQ.Core.Model;

namespace DanCI.BOQ.UI.ViewModels
{
    /// <summary>Couleurs du tableau de bord (theme nuit), en texte : WPF les convertit en pinceaux.</summary>
    public static class Neon
    {
        public const string Cyan = "#FF00E5FF";
        public const string Orange = "#FFFF8A00";
        public const string Green = "#FF21E6A1";
        public const string Yellow = "#FFFFC233";
        public const string Red = "#FFFF4D6D";
        public const string Muted = "#FF8AA4C8";

        public static string For(SignalLevel level)
        {
            switch (level)
            {
                case SignalLevel.Critique: return Red;
                case SignalLevel.Attention: return Yellow;
                case SignalLevel.Info: return Cyan;
                default: return Green;
            }
        }
    }

    /// <summary>Une information de la bande defilante du tableau de bord : libelle, valeur, couleur.</summary>
    public sealed class TickerItem
    {
        public string Label { get; set; }
        public string Value { get; set; }
        public string Color { get; set; } = Neon.Cyan;
        /// <summary>Voyant d'alerte (libelle en « ⚠ ») : la pastille clignote dans la bande.</summary>
        public bool IsAlert => Label != null && Label.StartsWith("⚠", System.StringComparison.Ordinal);
    }

    public sealed class KpiTile
    {
        public string Label { get; set; }
        public string Value { get; set; }
        public string Sub { get; set; }
        public string Color { get; set; } = "#FFE6F1FF";
        /// <summary>Liseré de couleur en haut de la tuile (chaque tuile a la sienne).</summary>
        public string Accent { get; set; } = Neon.Cyan;
        /// <summary>Jauge 0..1 (null = pas de jauge).</summary>
        public double? Gauge { get; set; }
        public double GaugeWidth => (Gauge ?? 0) * 180.0;
        /// <summary>0.188.0 : jauge en proportions (colonnes « * ») et en texte. Affichage seulement.</summary>
        public System.Windows.GridLength GaugeStar => new System.Windows.GridLength(System.Math.Max(0.0001, System.Math.Min(1, Gauge ?? 0)), System.Windows.GridUnitType.Star);
        public System.Windows.GridLength GaugeRestStar => new System.Windows.GridLength(System.Math.Max(0.0001, 1 - System.Math.Min(1, Gauge ?? 0)), System.Windows.GridUnitType.Star);
        public string GaugeText => Gauge.HasValue ? (System.Math.Max(0, System.Math.Min(1, Gauge.Value)) * 100).ToString("0", System.Globalization.CultureInfo.GetCultureInfo("fr-FR")) + " %" : string.Empty;
        public bool HasGauge => Gauge.HasValue;
        /// <summary>Ou mene un clic : boq, prix, audit, identite, devis.</summary>
        public string Target { get; set; } = "boq";
        public string Hint { get; set; }

        /// <summary>
        /// 0.151.0 — Affichage seulement : le nombre en grand et son unite en petit (« 301 915,95 » + « USD »).
        /// On ne coupe que si la partie avant est purement numerique ; sinon tout reste dans <see cref="ValueMain"/>.
        /// </summary>
        public string ValueMain => Split().Main;
        public string ValueUnit => Split().Unit;

        private (string Main, string Unit) Split()
        {
            string v = Value ?? string.Empty;
            int i = v.LastIndexOf(' ');
            if (i <= 0 || i >= v.Length - 1) return (v, string.Empty);
            string head = v.Substring(0, i), tail = v.Substring(i + 1);
            bool numeric = head.All(c => char.IsDigit(c) || c == ' ' || c == '\u00A0' || c == '\u202F' || c == ',' || c == '.' || c == '-' || c == '+');
            bool unit = tail.Length <= 6 && !tail.Any(char.IsDigit) || tail == "kg/m³";
            return numeric && unit && head.Any(char.IsDigit) ? (head, tail) : (v, string.Empty);
        }
    }

    public sealed class LotBar
    {
        public string Code { get; set; }
        public string Designation { get; set; }
        public string Amount { get; set; }
        public string Share { get; set; }
        public double BarWidth { get; set; }
        public string Color { get; set; }
        /// <summary>Secteur de l'anneau de repartition (chemin WPF).</summary>
        public string Arc { get; set; }
        public string Tooltip => Code + " — " + Designation + " : " + Amount + " (" + Share + ")";
    }

    public sealed class SignalRow
    {
        public string Target { get; set; }
        public string Color { get; set; }
        public string Level { get; set; }
        public string Title { get; set; }
        public string Detail { get; set; }
        public string Action { get; set; }
    }

    public sealed class ParetoRow
    {
        public string Rank { get; set; }
        public string Code { get; set; }
        public string Designation { get; set; }
        public string Amount { get; set; }
        public string Cumulative { get; set; }
        public double CumulativeWidth { get; set; }
    }

    public sealed class KeyQuantityRow
    {
        public string Kind { get; set; }
        public string Label { get; set; }
        public string Value { get; set; }
        public string Measured { get; set; }
        public string MeasuredColor { get; set; }
    }

    /// <summary>Part du montant selon l'origine de la quantite (barre empilee cliquable).</summary>
    public sealed class OriginSegment
    {
        public string Label { get; set; }
        public string Share { get; set; }
        public double Width { get; set; }
        public string Color { get; set; }
        public string Tooltip { get; set; }
        public string Target { get; set; }
        /// <summary>0.188.0 : montant de la part (texte) et explication courte, pour la liste sous la barre.</summary>
        public string Amount { get; set; }
        public string Hint { get; set; }
    }

    /// <summary>Article sans prix : un clic ouvre la saisie de son prix.</summary>
    public sealed class MissingPriceRow
    {
        public string Code { get; set; }
        public string Designation { get; set; }
        public string Quantity { get; set; }
    }

    /// <summary>Tableau de bord affiche dans la fenetre (calcule par Core : aucune valeur ajoutee ici).</summary>
    public sealed class DashboardViewModel
    {
        private static readonly CultureInfo Fr = CultureInfo.GetCultureInfo("fr-FR");
        public const double LotBarMax = 260.0;
        public const double ParetoBarMax = 120.0;

        public static DashboardViewModel Empty { get; } = new DashboardViewModel();

        private DashboardViewModel()
        {
        }

        public bool HasData { get; private set; }
        /// <summary>Visuels (0.121.0) : batiment eclate, corps d'etat, courbe en S, radar, beton par niveau.</summary>
        public DanCI.BOQ.Core.Dashboard.DashboardVisuals Visuals { get; set; }
        /// <summary>Cartes chiffres, fiche du niveau, simulation 4D, extrait du BOQ (0.123.0).</summary>
        public DashboardScene Scene { get; set; } = DashboardScene.Empty;
        public string Title { get; private set; } = "Lancez l'analyse : le tableau de bord se remplit à partir du BOQ, de l'audit et du métré.";
        public int Score { get; private set; }
        public string ScoreText => HasData ? Score + " / 100" : "—";
        public string ScoreColor { get; private set; } = Neon.Muted;
        public double ScoreAngleWidth => HasData ? Score * 1.8 : 0;
        public List<KpiTile> Tiles { get; } = new List<KpiTile>();
        public List<LotBar> Lots { get; } = new List<LotBar>();
        public List<SignalRow> Signals { get; } = new List<SignalRow>();
        public List<ParetoRow> Pareto { get; } = new List<ParetoRow>();
        public List<KeyQuantityRow> KeyQuantities { get; } = new List<KeyQuantityRow>();
        public string MissingPricesText { get; private set; } = string.Empty;

        // ---- anneau de repartition par lot
        public const double DonutSize = 170.0;
        public string DonutCenterValue { get; private set; } = "—";
        public string DonutCenterLabel { get; private set; } = string.Empty;
        public bool HasDonut => Lots.Any(l => !string.IsNullOrEmpty(l.Arc));

        // ---- origine des montants (mesure / estime / manuel)
        public const double OriginBarMax = 360.0;
        public List<OriginSegment> Origins { get; } = new List<OriginSegment>();
        public bool HasOrigins => Origins.Count > 0;
        public bool ShowNoOrigins => HasData && !HasOrigins;

        // ---- articles sans prix (cliquables)
        public List<MissingPriceRow> MissingPriceRows { get; } = new List<MissingPriceRow>();
        public bool HasMissingPrices => MissingPriceRows.Count > 0;
        public bool ShowAllPriced => HasData && !HasMissingPrices;
        public string MissingPricesHeader { get; private set; } = string.Empty;

        /// <summary>Message quand le Pareto est vide (aucun montant) : un panneau vide n'est jamais muet.</summary>
        public string ParetoEmpty => HasData && Pareto.Count == 0
            ? "Aucun montant pour l'instant : saisissez les prix unitaires (Paramètres du projet > Prix unitaires), puis enregistrez."
            : string.Empty;

        public static DashboardViewModel From(BoqDashboard d, string projectTitle)
        {
            if (d == null)
            {
                return Empty;
            }
            string cur = d.Currency;
            var vm = new DashboardViewModel
            {
                HasData = true,
                Title = projectTitle,
                Score = d.HealthScore,
                ScoreColor = d.HealthScore >= 85 ? Neon.Green : d.HealthScore >= 60 ? Neon.Yellow : Neon.Red
            };
            vm.Tiles.Add(new KpiTile { Label = "Total travaux HT", Target = "boq", Hint = "Ouvrir le BOQ", Value = Money(d.WorksTotal) + " " + cur, Sub = "majorations " + Money(d.MarkupsTotal), Accent = DanCI.BOQ.Core.Dashboard.Palette.Blue, Color = DanCI.BOQ.Core.Dashboard.Palette.Blue });
            vm.Tiles.Add(new KpiTile
            {
                Label = "Total TTC", Target = "boq", Hint = "Ouvrir le BOQ",
                Accent = DanCI.BOQ.Core.Dashboard.Palette.Green,
                Value = Money(d.TotalIncludingVat) + " " + cur,
                Sub = d.TotalIncludingVatSecondary.HasValue ? "soit " + Money(d.TotalIncludingVatSecondary.Value) + " " + d.SecondaryCurrency
                    : "TVA " + d.VatPercent.ToString("0.##", Fr) + " % : " + Money(d.Vat),
                Color = d.IsComplete ? DanCI.BOQ.Core.Dashboard.Palette.Green : Neon.Yellow
            });
            vm.Tiles.Add(new KpiTile
            {
                Label = "Coût TTC au m²", Target = "identite", Hint = "Saisir la surface de référence",
                Accent = DanCI.BOQ.Core.Dashboard.Palette.Violet,
                Color = DanCI.BOQ.Core.Dashboard.Palette.Violet,
                Value = d.CostPerSquareMeter.HasValue ? Money(d.CostPerSquareMeter.Value) + " " + cur : "—",
                Sub = d.ReferenceArea.HasValue ? Money(d.ReferenceArea.Value) + " m² " + d.ReferenceAreaLabel : "surface de référence à saisir"
            });
            vm.Tiles.Add(new KpiTile
            {
                Label = "Prix renseignés", Target = "prix", Hint = "Saisir les prix manquants",
                Accent = DanCI.BOQ.Core.Dashboard.Palette.Amber,
                Value = Percent(d.PriceCoverage),
                Sub = d.PricedLineCount + " / " + d.LineCount + " lignes",
                Color = d.PriceCoverage >= 1m ? Neon.Green : Neon.Red,
                Gauge = (double)d.PriceCoverage
            });
            vm.Tiles.Add(new KpiTile
            {
                Label = "Fiabilité du métré", Target = "audit", Hint = "Voir ce qui est estimé (onglet Audit)",
                Accent = DanCI.BOQ.Core.Dashboard.Palette.Teal,
                Value = d.ReliabilityIndex.HasValue ? Percent(d.ReliabilityIndex.Value) : "—",
                Sub = "part du montant issue de quantités mesurées",
                Color = d.ReliabilityIndex >= 0.8m ? Neon.Green : Neon.Yellow,
                Gauge = d.ReliabilityIndex.HasValue ? (double)d.ReliabilityIndex.Value : (double?)null
            });
            vm.Tiles.Add(new KpiTile
            {
                Label = "Audit du modèle", Target = "audit", Hint = "Ouvrir l'onglet Audit",
                Accent = DanCI.BOQ.Core.Dashboard.Palette.Magenta,
                Value = d.AuditErrors + " err. · " + d.AuditWarnings + " av.",
                Sub = d.ElementCount + " éléments · " + d.ExcludedCount + " exclus",
                Color = d.AuditErrors > 0 ? Neon.Red : d.AuditWarnings > 0 ? Neon.Yellow : Neon.Green
            });
            vm.Tiles.Add(new KpiTile
            {
                Label = "Ratio acier", Target = "boq", Hint = "Ouvrir le BOQ",
                Accent = DanCI.BOQ.Core.Dashboard.Palette.Orange,
                Color = DanCI.BOQ.Core.Dashboard.Palette.Orange,
                Value = d.RebarRatio.HasValue ? d.RebarRatio.Value.ToString("N0", Fr) + " kg/m³" : "—",
                Sub = "armatures / béton (nets)"
            });

            decimal max = d.Lots.Count == 0 ? 0m : d.Lots.Max(l => l.Share);
            foreach (LotShare l in d.Lots)
            {
                vm.Lots.Add(new LotBar
                {
                    Code = l.Code,
                    Designation = l.Designation + (l.IsComplete ? string.Empty : "  (" + l.LinesWithoutPrice + " sans prix)"),
                    Amount = Money(l.Amount),
                    Share = Percent(l.Share),
                    BarWidth = max > 0m ? (double)(l.Share / max) * LotBarMax : 0,
                    Color = DanCI.BOQ.Core.Dashboard.Palette.ForLot(l.Code)
                });
            }
            var arcs = DonutGeometry.Split(d.Lots.Select(l => l.Share).ToList());
            double c = DonutSize / 2;
            for (int i = 0; i < vm.Lots.Count; i++)
            {
                if (arcs[i].Sweep >= DonutGeometry.MinVisibleShare)
                {
                    // Petit espace entre secteurs pour la lisibilite (sauf secteur unique).
                    double gap = arcs[i].Sweep < 0.999 ? 0.003 : 0;
                    vm.Lots[i].Arc = DonutGeometry.Segment(c, c, c - 2, c - 30, arcs[i].Start + gap / 2, arcs[i].Sweep - gap);
                }
            }
            vm.DonutCenterValue = d.LotCount.ToString(Fr);
            vm.DonutCenterLabel = d.LotCount > 1 ? "lots chiffrés" : "lot chiffré";

            decimal originTotal = d.MeasuredAmount + d.EstimatedAmount + d.ManualAmount;
            if (originTotal > 0m)
            {
                vm.AddOrigin("Mesuré", d.MeasuredAmount, originTotal, DanCI.BOQ.Core.Dashboard.Palette.Green, cur, "Quantités lues dans la maquette");
                vm.AddOrigin("Estimé", d.EstimatedAmount, originTotal, DanCI.BOQ.Core.Dashboard.Palette.Amber, cur, "Quantités estimées : à vérifier (onglet Audit)");
                vm.AddOrigin("Manuel", d.ManualAmount, originTotal, DanCI.BOQ.Core.Dashboard.Palette.Violet, cur, "Forfaits et saisies manuelles");
            }

            foreach (MissingPrice m in d.MissingPrices.Take(8))
            {
                vm.MissingPriceRows.Add(new MissingPriceRow
                {
                    Code = m.Code,
                    Designation = m.Designation,
                    Quantity = m.Quantity.ToString(m.Unit == BoqUnit.Kilogram ? "N0" : "N2", Fr) + " " + m.Unit.Symbol()
                });
            }
            vm.MissingPricesHeader = d.MissingPrices.Count == 0 ? string.Empty
                : d.MissingPrices.Count + " article(s) sans prix" + (d.MissingPrices.Count > 8 ? " — les 8 premiers" : string.Empty);

            foreach (DashboardSignal s in d.Signals)
            {
                vm.Signals.Add(new SignalRow
                {
                    Color = Neon.For(s.Level),
                    Level = s.Level.ToString().ToUpperInvariant(),
                    Title = s.Title,
                    Detail = s.Detail,
                    Action = s.Action,
                    Target = s.Target
                });
            }
            foreach (ParetoLine p in d.Pareto)
            {
                vm.Pareto.Add(new ParetoRow
                {
                    Rank = p.Rank.ToString(Fr),
                    Code = p.Code,
                    Designation = p.Designation + (p.Reliability == Reliability.Estimated ? " (E)" : string.Empty),
                    Amount = Money(p.Amount),
                    Cumulative = Percent(p.CumulativeShare),
                    CumulativeWidth = (double)p.CumulativeShare * ParetoBarMax
                });
            }
            foreach (KeyQuantity k in d.KeyQuantities)
            {
                vm.KeyQuantities.Add(new KeyQuantityRow
                {
                    Kind = k.Kind,
                    Label = k.Label,
                    Value = k.Value.ToString(k.Unit == BoqUnit.Kilogram ? "N0" : "N2", Fr) + " " + k.Unit.Symbol(),
                    Measured = Percent(k.MeasuredShare) + " mesuré",
                    MeasuredColor = k.MeasuredShare >= 1m ? Neon.Green : Neon.Yellow
                });
            }
            vm.MissingPricesText = d.MissingPrices.Count == 0 ? string.Empty :
                "Prix à saisir : " + string.Join(", ", d.MissingPrices.Take(15).Select(m => m.Code)) + (d.MissingPrices.Count > 15 ? "…" : string.Empty);
            return vm;
        }

        private void AddOrigin(string label, decimal amount, decimal total, string color, string cur, string hint)
        {
            if (amount <= 0m) return;
            decimal share = amount / total;
            Origins.Add(new OriginSegment
            {
                Label = label,
                Share = Percent(share),
                Width = (double)share * OriginBarMax,
                Color = color,
                Tooltip = label + " : " + Money(amount) + " " + cur + " (" + Percent(share) + "). " + hint,
                Amount = Money(amount) + " " + cur,
                Hint = hint,
                Target = label == "Manuel" ? "forfaits" : "audit"
            });
        }

        private static string Money(decimal v) => v.ToString("N2", Fr);
        private static string Percent(decimal share) => (share * 100m).ToString("0.0", Fr) + " %";
    }
}

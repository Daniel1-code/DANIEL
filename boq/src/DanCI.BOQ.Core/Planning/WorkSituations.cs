using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text.Json.Serialization;
using DanCI.BOQ.Core.Engine;
using DanCI.BOQ.Core.Model;

namespace DanCI.BOQ.Core.Planning
{
    /// <summary>Clauses financieres du marche utilisees par les situations de travaux.</summary>
    public sealed class SituationSettings
    {
        /// <summary>Retenue de garantie, en % du montant cumule (souvent 5 %).</summary>
        [JsonPropertyName("retenueGarantie")] public decimal RetentionPercent { get; set; } = 5m;
        /// <summary>Avance de demarrage, en % du marche HT (0 = pas d'avance).</summary>
        [JsonPropertyName("avance")] public decimal AdvancePercent { get; set; }
        /// <summary>Le remboursement de l'avance commence quand le cumul atteint ce % du marche...</summary>
        [JsonPropertyName("remboursementDebut")] public decimal AdvanceRepayStart { get; set; }
        /// <summary>... et se termine quand il atteint ce % (remboursement lineaire entre les deux).</summary>
        [JsonPropertyName("remboursementFin")] public decimal AdvanceRepayEnd { get; set; } = 80m;
    }

    /// <summary>Situation enregistree (figee) : ce qui a ete facture, pour calculer la suivante.</summary>
    public sealed class SituationRecord
    {
        [JsonPropertyName("numero")] public int Number { get; set; }
        [JsonPropertyName("date")] public DateTime Date { get; set; }
        /// <summary>Montant cumule HT des travaux (hors majorations) par article.</summary>
        [JsonPropertyName("cumulArticles")] public Dictionary<string, decimal> Lines { get; set; } = new Dictionary<string, decimal>(StringComparer.Ordinal);
        [JsonPropertyName("cumulHT")] public decimal CumulativeHT { get; set; }
        [JsonPropertyName("revisionCumulee")] public decimal RevisionCumulative { get; set; }
        [JsonPropertyName("penalitesCumulees")] public decimal PenaltiesCumulative { get; set; }
        [JsonPropertyName("retenue")] public decimal Retention { get; set; }
        [JsonPropertyName("remboursementAvance")] public decimal AdvanceRepaid { get; set; }
        [JsonPropertyName("netHT")] public decimal NetHT { get; set; }
        [JsonPropertyName("netTTC")] public decimal NetTTC { get; set; }
        [JsonPropertyName("aPayerTTC")] public decimal DueTTC { get; set; }
        /// <summary>Saisies de la situation (pour la rouvrir telle quelle).</summary>
        [JsonPropertyName("coefRevision")] public decimal RevisionCoefficient { get; set; } = 1m;
        [JsonPropertyName("penalitesPeriode")] public decimal PenaltiesPeriod { get; set; }
        [JsonPropertyName("corrections")] public Dictionary<string, decimal> Overrides { get; set; } = new Dictionary<string, decimal>(StringComparer.Ordinal);
    }

    /// <summary>Donnees des situations dans le fichier projet.</summary>
    public sealed class SituationData
    {
        [JsonPropertyName("clauses")] public SituationSettings Settings { get; set; } = new SituationSettings();
        [JsonPropertyName("historique")] public List<SituationRecord> History { get; set; } = new List<SituationRecord>();
        /// <summary>Avancement cumule corrige a la main, par article (%), pour la situation en cours.</summary>
        [JsonPropertyName("corrections")] public Dictionary<string, decimal> Overrides { get; set; } = new Dictionary<string, decimal>(StringComparer.Ordinal);
        /// <summary>Coefficient de revision des prix de la periode (1 = pas de revision).</summary>
        [JsonPropertyName("coefRevision")] public decimal RevisionCoefficient { get; set; } = 1m;
        /// <summary>Penalites de la periode (HT, a deduire).</summary>
        [JsonPropertyName("penalites")] public decimal Penalties { get; set; }

        [JsonIgnore] public bool IsEmpty => History.Count == 0 && Overrides.Count == 0 && RevisionCoefficient == 1m && Penalties == 0m &&
                                           Settings.RetentionPercent == 5m && Settings.AdvancePercent == 0m && Settings.AdvanceRepayStart == 0m && Settings.AdvanceRepayEnd == 80m;
    }

    /// <summary>Une ligne de la situation : un article du BOQ.</summary>
    public sealed class SituationLine
    {
        public string Lot { get; set; }
        public string LotDesignation { get; set; }
        public string Code { get; set; }
        public string Designation { get; set; }
        public BoqUnit Unit { get; set; }
        public decimal Quantity { get; set; }
        public decimal? UnitPrice { get; set; }
        /// <summary>Montant du marche (HT, hors majorations).</summary>
        public decimal Amount { get; set; }
        /// <summary>Avancement cumule deduit du suivi (%).</summary>
        public decimal PlannedFromTracking { get; set; }
        /// <summary>Avancement cumule retenu (%), corrige ou non.</summary>
        public decimal CumulativePercent { get; set; }
        public bool IsOverridden { get; set; }
        public decimal CumulativeQuantity { get; set; }
        public decimal CumulativeAmount { get; set; }
        public decimal PreviousAmount { get; set; }
        public decimal PeriodAmount => CumulativeAmount - PreviousAmount;
    }

    /// <summary>Situation de travaux calculee (projet de la situation n° Number).</summary>
    public sealed class SituationReport
    {
        public int Number { get; set; }
        public DateTime Date { get; set; }
        public string Currency { get; set; }
        public SituationSettings Settings { get; set; }
        public decimal RevisionCoefficient { get; set; }
        public decimal PenaltiesPeriod { get; set; }
        /// <summary>Cette situation est deja enregistree (meme numero, meme date).</summary>
        public bool IsSaved { get; set; }
        /// <summary>Une situation de meme numero a une autre date, ou une situation suivante, existe deja.</summary>
        public bool HasLaterSituation { get; set; }
        public List<SituationLine> Lines { get; } = new List<SituationLine>();

        /// <summary>Marche : travaux HT (somme des articles) et total HT apres majorations.</summary>
        public decimal MarketWorks { get; set; }
        public decimal MarketHT { get; set; }
        /// <summary>Coefficient des majorations (frais, imprevus...) : total HT / travaux HT.</summary>
        public decimal MarkupFactor { get; set; }
        public decimal VatPercent { get; set; }

        public decimal CumulativeWorks { get; set; }
        /// <summary>Montant cumule HT (majorations comprises), avant revision.</summary>
        public decimal CumulativeHT { get; set; }
        public decimal PreviousCumulativeHT { get; set; }
        public decimal PeriodHT => CumulativeHT - PreviousCumulativeHT;
        public decimal CumulativeShare => MarketHT == 0m ? 0m : CumulativeHT / MarketHT;
        public decimal RevisionPeriod { get; set; }
        public decimal RevisionCumulative { get; set; }
        public decimal CumulativeRevisedHT => CumulativeHT + RevisionCumulative;
        public decimal Retention { get; set; }
        public decimal Advance { get; set; }
        public decimal AdvanceRepaid { get; set; }
        public decimal PenaltiesCumulative { get; set; }
        public decimal NetHT { get; set; }
        public decimal Vat { get; set; }
        public decimal NetTTC { get; set; }
        public decimal PreviousNetTTC { get; set; }
        public decimal DueTTC => NetTTC - PreviousNetTTC;
        public List<string> Notes { get; } = new List<string>();

        /// <summary>Fige la situation (a enregistrer dans l'historique).</summary>
        public SituationRecord ToRecord()
        {
            var r = new SituationRecord
            {
                Number = Number, Date = Date, CumulativeHT = CumulativeHT, RevisionCumulative = RevisionCumulative,
                PenaltiesCumulative = PenaltiesCumulative, Retention = Retention, AdvanceRepaid = AdvanceRepaid,
                NetHT = NetHT, NetTTC = NetTTC, DueTTC = DueTTC, RevisionCoefficient = RevisionCoefficient, PenaltiesPeriod = PenaltiesPeriod
            };
            foreach (SituationLine l in Lines.Where(x => x.IsOverridden)) r.Overrides[l.Code] = l.CumulativePercent;
            foreach (SituationLine l in Lines) r.Lines[l.Code] = (r.Lines.TryGetValue(l.Code, out decimal v) ? v : 0m) + l.CumulativeAmount;
            return r;
        }
    }

    /// <summary>
    /// Situations de travaux (decomptes mensuels) a partir du suivi de chantier : le % realise de chaque
    /// tache (lot × niveau) donne l'avancement de ses articles ; le decompte applique revision des prix,
    /// retenue de garantie, remboursement de l'avance, penalites et TVA, puis deduit les situations deja payees.
    /// </summary>
    public static class WorkSituations
    {
        private static readonly CultureInfo Fr = CultureInfo.GetCultureInfo("fr-FR");

        public static SituationReport Build(BoqResult boq, WorkPlan plan, SituationData data, DateTime date)
        {
            if (boq == null) throw new ArgumentNullException(nameof(boq));
            data = data ?? new SituationData();
            SituationSettings s = data.Settings ?? new SituationSettings();
            // Situation precedente : la derniere enregistree AVANT la date d'etat. Une situation deja
            // enregistree a cette date est celle qu'on recalcule (elle peut etre reenregistree).
            SituationRecord previous = data.History.Where(h => h.Date.Date < date.Date).OrderBy(h => h.Number).LastOrDefault();
            // Situation deja enregistree a cette date, sans nouvelle saisie : on la rouvre avec ses saisies.
            SituationRecord same = data.History.FirstOrDefault(h => h.Date.Date == date.Date && h.Number == (previous?.Number ?? 0) + 1);
            bool blank = (data.Overrides == null || data.Overrides.Count == 0) && data.Penalties == 0m && (data.RevisionCoefficient == 1m || data.RevisionCoefficient <= 0m);
            var overrides = blank && same != null ? same.Overrides ?? new Dictionary<string, decimal>() : data.Overrides ?? new Dictionary<string, decimal>();
            decimal coef = blank && same != null ? same.RevisionCoefficient : data.RevisionCoefficient;
            decimal penalties = blank && same != null ? same.PenaltiesPeriod : data.Penalties;
            var report = new SituationReport
            {
                Number = (previous?.Number ?? 0) + 1,
                Date = date.Date,
                Currency = boq.Currency.ToString(),
                Settings = s,
                RevisionCoefficient = coef <= 0m ? 1m : coef,
                PenaltiesPeriod = Math.Max(0m, penalties),
                MarketWorks = boq.WorksTotal,
                MarketHT = boq.TotalExcludingVat,
                VatPercent = boq.VatPercent
            };
            report.IsSaved = data.History.Any(h => h.Number == report.Number && h.Date.Date == date.Date);
            report.HasLaterSituation = data.History.Any(h => h.Number > report.Number || (h.Number == report.Number && h.Date.Date != date.Date));
            report.MarkupFactor = boq.WorksTotal == 0m ? 1m : boq.TotalExcludingVat / boq.WorksTotal;

            // Avancement de chaque article : moyenne, ponderee par les montants, des % des taches lot × niveau qui le portent.
            var tasks = plan?.Tasks ?? new List<PlanTask>();
            double TaskPercent(PlanTask t) => Math.Max(0, Math.Min(100, t.ActualPercent ?? 0));
            decimal LotAverage(string lot)
            {
                var list = tasks.Where(t => t.Lot == lot).ToList();
                decimal amount = list.Sum(t => t.Amount);
                if (list.Count == 0) return 0m;
                return amount > 0m ? list.Sum(t => t.Amount * (decimal)TaskPercent(t)) / amount : (decimal)list.Average(TaskPercent);
            }
            decimal PercentAt(string lot, string level)
            {
                string lv = level == LevelBreakdown.NoLevel ? null : level;
                PlanTask t = tasks.FirstOrDefault(x => x.Lot == lot && x.Level == lv)
                             ?? tasks.FirstOrDefault(x => x.Lot == lot && x.Level == null && lv != null && tasks.Count(y => y.Lot == lot) == 1);
                return t != null ? (decimal)TaskPercent(t) : LotAverage(lot);
            }

            var earnedByCode = new Dictionary<string, decimal>(StringComparer.Ordinal);
            var qtyShareByCode = new Dictionary<string, decimal>(StringComparer.Ordinal);
            foreach (LevelBlock b in LevelBreakdown.Build(boq, null, null, null, null, plan?.GroundLevel))
            {
                foreach (LevelLot lot in b.Lots)
                {
                    foreach (LevelArticle a in lot.Articles)
                    {
                        decimal pct = PercentAt(lot.Code, b.Level) / 100m;
                        earnedByCode[a.Code] = (earnedByCode.TryGetValue(a.Code, out decimal e) ? e : 0m) + (a.Amount ?? 0m) * pct;
                        qtyShareByCode[a.Code] = (qtyShareByCode.TryGetValue(a.Code, out decimal q) ? q : 0m) + a.Quantity * pct;
                    }
                }
            }

            foreach (BoqLotResult lot in boq.Lots)
            {
                foreach (BoqLine line in lot.Lines)
                {
                    decimal amount = line.Amount ?? 0m;
                    decimal fromTracking;
                    if (amount != 0m) fromTracking = (earnedByCode.TryGetValue(line.Code, out decimal e) ? e : 0m) / amount * 100m;
                    else fromTracking = line.Quantity == 0m ? 0m : (qtyShareByCode.TryGetValue(line.Code, out decimal q) ? q : 0m) / line.Quantity * 100m;
                    fromTracking = Clamp(Math.Round(fromTracking, 1));
                    bool over = overrides.TryGetValue(line.Code, out decimal ov);
                    decimal pct = over ? Clamp(ov) : fromTracking;
                    decimal prev = previous != null && previous.Lines.TryGetValue(line.Code, out decimal pv) ? pv : 0m;
                    report.Lines.Add(new SituationLine
                    {
                        Lot = lot.Code, LotDesignation = lot.Designation, Code = line.Code, Designation = line.Designation, Unit = line.Unit,
                        Quantity = line.Quantity, UnitPrice = line.UnitPrice, Amount = amount,
                        PlannedFromTracking = fromTracking, CumulativePercent = pct, IsOverridden = over,
                        CumulativeQuantity = Math.Round(line.Quantity * pct / 100m, 2),
                        CumulativeAmount = Math.Round(amount * pct / 100m, 2),
                        PreviousAmount = prev
                    });
                }
            }

            // Decompte.
            report.CumulativeWorks = report.Lines.Sum(l => l.CumulativeAmount);
            report.CumulativeHT = Math.Round(report.CumulativeWorks * report.MarkupFactor, 2);
            report.PreviousCumulativeHT = previous?.CumulativeHT ?? 0m;
            report.RevisionPeriod = Math.Round(report.PeriodHT * (report.RevisionCoefficient - 1m), 2);
            report.RevisionCumulative = (previous?.RevisionCumulative ?? 0m) + report.RevisionPeriod;
            report.Retention = Math.Round(report.CumulativeRevisedHT * s.RetentionPercent / 100m, 2);
            report.Advance = Math.Round(report.MarketHT * s.AdvancePercent / 100m, 2);
            report.AdvanceRepaid = Math.Round(report.Advance * RepayShare(report.CumulativeShare * 100m, s), 2);
            report.PenaltiesCumulative = (previous?.PenaltiesCumulative ?? 0m) + report.PenaltiesPeriod;
            report.NetHT = report.CumulativeRevisedHT - report.Retention - report.AdvanceRepaid - report.PenaltiesCumulative;
            report.Vat = Math.Round(report.NetHT * report.VatPercent / 100m, 2);
            report.NetTTC = report.NetHT + report.Vat;
            report.PreviousNetTTC = previous?.NetTTC ?? 0m;

            report.Notes.Add("Avancement de chaque article = % réalisé des tâches du planning (lot × niveau) saisi dans le Suivi de chantier, pondéré par les montants ; corrigeable article par article.");
            report.Notes.Add("Montant cumulé HT = travaux cumulés × " + report.MarkupFactor.ToString("0.####", Fr) + " (majorations du devis). Montant de la période = cumul − cumul de la situation précédente.");
            report.Notes.Add("Retenue de garantie " + s.RetentionPercent.ToString("0.##", Fr) + " % du cumul révisé ; avance " + s.AdvancePercent.ToString("0.##", Fr) +
                             " % du marché HT, remboursée linéairement entre " + s.AdvanceRepayStart.ToString("0.##", Fr) + " % et " + s.AdvanceRepayEnd.ToString("0.##", Fr) + " % d'exécution.");
            report.Notes.Add("Les clauses du marché (CCAP) prévalent : vérifiez les taux avant d'émettre la situation.");
            if (previous != null && date.Date < previous.Date)
                report.Notes.Add("Attention : la date d'état est antérieure à la situation n° " + previous.Number + " (" + previous.Date.ToString("dd/MM/yyyy", Fr) + ").");
            if (report.Lines.Any(l => l.CumulativeAmount < l.PreviousAmount))
                report.Notes.Add("Attention : certains articles ont un cumul inférieur à la situation précédente (montant de période négatif).");
            return report;
        }

        /// <summary>Part de l'avance remboursee (0 a 1) selon le % d'execution du marche.</summary>
        public static decimal RepayShare(decimal executedPercent, SituationSettings s)
        {
            if (s.AdvanceRepayEnd <= s.AdvanceRepayStart) return executedPercent >= s.AdvanceRepayStart ? 1m : 0m;
            decimal x = (executedPercent - s.AdvanceRepayStart) / (s.AdvanceRepayEnd - s.AdvanceRepayStart);
            return Math.Max(0m, Math.Min(1m, x));
        }

        /// <summary>Enregistre la situation dans l'historique (remplace celle de meme numero et de meme date). Faux si une situation suivante existe.</summary>
        public static bool Save(SituationData data, SituationReport report)
        {
            if (report.HasLaterSituation) return false;
            data.History.RemoveAll(h => h.Number == report.Number);
            data.History.Add(report.ToRecord());
            data.History.Sort((a, b) => a.Number.CompareTo(b.Number));
            data.Overrides.Clear();
            data.Penalties = 0m;
            data.RevisionCoefficient = 1m;
            return true;
        }

        private static decimal Clamp(decimal p) => Math.Max(0m, Math.Min(100m, p));
    }
}

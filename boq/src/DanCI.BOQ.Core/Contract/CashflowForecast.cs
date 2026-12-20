using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using DanCI.BOQ.Core.Configuration;
using DanCI.BOQ.Core.Model;
using DanCI.BOQ.Core.Planning;

namespace DanCI.BOQ.Core.Contract
{
    /// <summary>
    /// Hypotheses de tresorerie saisies par l'utilisateur (0.134.0). Rien n'est suppose a sa place :
    /// delais a 0 et cout de revient vide tant qu'ils ne sont pas renseignes.
    /// </summary>
    public sealed class CashflowSettings
    {
        /// <summary>Delai de paiement du client apres chaque situation (jours).</summary>
        [JsonPropertyName("delaiClientJours")] public int ClientDelayDays { get; set; }
        /// <summary>Cout de revient en % du montant HT facture (null = depenses non calculees).</summary>
        [JsonPropertyName("coutRevientPct")] public decimal? CostPercent { get; set; }
        /// <summary>Delai de paiement des fournisseurs et sous-traitants (jours).</summary>
        [JsonPropertyName("delaiFournisseursJours")] public int SupplierDelayDays { get; set; }
        /// <summary>Tresorerie disponible au demarrage du chantier.</summary>
        [JsonPropertyName("tresorerieDepart")] public decimal StartingCash { get; set; }
        /// <summary>Restitution de la retenue de garantie, en mois apres la fin des travaux (null = non prevue dans la periode).</summary>
        [JsonPropertyName("restitutionRetenueMois")] public int? RetentionReleaseMonths { get; set; }
    }

    public static class CashflowSettingsStore
    {
        public const string Suffix = "_DanCI_tresorerie.json";

        public static string PathFor(string projectFilePath)
        {
            string stem = Path.GetFileName(projectFilePath ?? "projet");
            if (stem.EndsWith(ProjectFile.Extension, StringComparison.OrdinalIgnoreCase)) stem = stem.Substring(0, stem.Length - ProjectFile.Extension.Length);
            return Path.Combine(Path.GetDirectoryName(projectFilePath ?? string.Empty) ?? string.Empty, stem + Suffix);
        }

        /// <summary>Absent : reglages vides. Illisible : null et un message.</summary>
        public static CashflowSettings Load(string path, List<BoqIssue> issues)
        {
            if (string.IsNullOrEmpty(path) || !File.Exists(path)) return new CashflowSettings();
            return ConfigurationLoader.ReadText<CashflowSettings>(File.ReadAllText(path), Path.GetFileName(path), issues);
        }

        public static void Save(string path, CashflowSettings settings)
        {
            if (settings == null) throw new ArgumentNullException(nameof(settings));
            Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(path)));
            string temp = path + ".tmp";
            File.WriteAllText(temp, JsonSerializer.Serialize(settings, BoqJson.Options), new UTF8Encoding(false));
            if (File.Exists(path)) File.Replace(temp, path, null);
            else File.Move(temp, path);
        }
    }

    /// <summary>Un mois de la tresorerie previsionnelle (montants HT).</summary>
    public sealed class CashflowMonth
    {
        public DateTime Month { get; set; }
        /// <summary>Travaux prevus au planning ce mois-ci (HT, majorations et avenants valides compris).</summary>
        public decimal PlannedWorks { get; set; }
        /// <summary>Cumul des travaux prevus a la fin du mois.</summary>
        public decimal CumulativeWorks { get; set; }
        /// <summary>Net HT de la situation emise en fin de mois (apres retenue et remboursement de l'avance).</summary>
        public decimal Billed { get; set; }
        /// <summary>Encaissements du mois : situations payees, avance, restitution de la retenue.</summary>
        public decimal Received { get; set; }
        public decimal AdvanceReceived { get; set; }
        public decimal RetentionReleased { get; set; }
        /// <summary>Depenses du mois (null : cout de revient non renseigne).</summary>
        public decimal? Spent { get; set; }
        public decimal? Balance => Spent.HasValue ? Received - Spent.Value : (decimal?)null;
        /// <summary>Tresorerie a la fin du mois (null sans depenses).</summary>
        public decimal? Cash { get; set; }
        /// <summary>Situations reellement enregistrees ce mois-ci (net HT de la periode), pour comparaison.</summary>
        public decimal? ActualBilled { get; set; }
    }

    public sealed class CashflowForecastResult
    {
        public List<CashflowMonth> Months { get; } = new List<CashflowMonth>();
        public List<string> Notes { get; } = new List<string>();
        public string Currency { get; set; }
        public decimal MarketHT { get; set; }
        public decimal Advance { get; set; }
        public decimal RetentionTotal { get; set; }
        public decimal TotalReceived => Months.Sum(m => m.Received);
        public decimal? TotalSpent => Months.All(m => m.Spent.HasValue) ? Months.Sum(m => m.Spent.Value) : (decimal?)null;
        public bool HasExpenses => Months.Count > 0 && Months.All(m => m.Spent.HasValue);
        /// <summary>Tresorerie la plus basse (besoin de financement si negative) et son mois.</summary>
        public CashflowMonth Lowest => HasExpenses ? Months.OrderBy(m => m.Cash.Value).ThenBy(m => m.Month).First() : null;
        public decimal? FinalCash => HasExpenses ? Months.Last().Cash : null;
    }

    /// <summary>
    /// Tresorerie previsionnelle (0.134.0), en HT (la TVA collectee est reversee : elle n'est pas comptee).
    /// Travaux du mois = repartition du planning (montant de chaque tache etale sur ses jours ouvres) ×
    /// majorations du devis, augmentee des avenants valides au prorata. Chaque fin de mois : une situation
    /// calculee avec les clauses du marche (retenue de garantie, avance et son remboursement), payee apres le
    /// delai client. Depenses = cout de revient (% saisi) des travaux du mois, payees apres le delai fournisseurs.
    /// </summary>
    public static class CashflowForecast
    {
        private static readonly CultureInfo Fr = CultureInfo.GetCultureInfo("fr-FR");

        /// <param name="plannedWorks">Travaux par mois (WorkPlan.CashFlow), hors majorations.</param>
        /// <param name="worksTotal">Total des travaux du devis (hors majorations).</param>
        /// <param name="marketHT">Total HT du devis (majorations comprises).</param>
        /// <param name="validatedAmendments">Avenants valides (HT travaux), ajoutes au prorata des mois.</param>
        /// <param name="actual">Situations enregistrees (pour comparaison), peut etre null.</param>
        public static CashflowForecastResult Build(IReadOnlyList<CashMonth> plannedWorks, decimal worksTotal, decimal marketHT, string currency,
            SituationSettings clauses, CashflowSettings settings, decimal validatedAmendments = 0m, IEnumerable<SituationRecord> actual = null)
        {
            var r = new CashflowForecastResult { Currency = currency };
            clauses = clauses ?? new SituationSettings();
            settings = settings ?? new CashflowSettings();
            List<CashMonth> plan = (plannedWorks ?? new List<CashMonth>()).OrderBy(m => m.Month).ToList();
            decimal planTotal = plan.Sum(m => m.Amount);
            if (plan.Count == 0 || planTotal <= 0m || worksTotal <= 0m)
            {
                r.Notes.Add("Pas de planning chiffré : lancez l'analyse (le planning répartit les montants des tâches sur leurs jours ouvrés).");
                return r;
            }
            decimal markup = marketHT > 0m ? marketHT / worksTotal : 1m;
            decimal amendmentHT = Math.Round(validatedAmendments * markup, 2);
            decimal market = Math.Round(marketHT + amendmentHT, 2);
            r.MarketHT = market;
            decimal scale = planTotal == 0m ? 0m : market / planTotal;   // planning ramene au marche actualise
            decimal advance = Math.Round(market * clauses.AdvancePercent / 100m, 2);
            r.Advance = advance;

            DateTime first = new DateTime(plan[0].Month.Year, plan[0].Month.Month, 1);
            DateTime lastWork = new DateTime(plan[plan.Count - 1].Month.Year, plan[plan.Count - 1].Month.Month, 1);
            var receipts = new SortedDictionary<DateTime, decimal>();
            var expenses = new SortedDictionary<DateTime, decimal>();
            var months = new Dictionary<DateTime, CashflowMonth>();
            void Add(SortedDictionary<DateTime, decimal> map, DateTime when, decimal v)
            {
                var m = new DateTime(when.Year, when.Month, 1);
                map[m] = (map.TryGetValue(m, out decimal x) ? x : 0m) + v;
            }
            CashflowMonth Month(DateTime m)
            {
                if (!months.TryGetValue(m, out CashflowMonth cm)) months[m] = cm = new CashflowMonth { Month = m };
                return cm;
            }

            // Avance de demarrage : versee au demarrage (apres le delai client).
            if (advance > 0m)
            {
                DateTime when = first.AddDays(settings.ClientDelayDays);
                Add(receipts, when, advance);
                Month(new DateTime(when.Year, when.Month, 1)).AdvanceReceived += advance;
            }

            decimal cum = 0m, previousNet = 0m, retention = 0m;
            foreach (CashMonth pm in plan)
            {
                DateTime m = new DateTime(pm.Month.Year, pm.Month.Month, 1);
                decimal works = Math.Round(pm.Amount * scale, 2);
                cum += works;
                if (pm == plan[plan.Count - 1]) { works += market - cum; cum = market; }   // reliquat des arrondis
                CashflowMonth cm = Month(m);
                cm.PlannedWorks = works;
                cm.CumulativeWorks = cum;
                decimal share = market == 0m ? 0m : cum / market * 100m;
                retention = Math.Round(cum * clauses.RetentionPercent / 100m, 2);
                decimal repaid = Math.Round(advance * WorkSituations.RepayShare(share, clauses), 2);
                decimal net = cum - retention - repaid;
                cm.Billed = net - previousNet;
                previousNet = net;
                DateTime endOfMonth = m.AddMonths(1).AddDays(-1);
                Add(receipts, endOfMonth.AddDays(settings.ClientDelayDays), cm.Billed);
                if (settings.CostPercent.HasValue)
                    Add(expenses, endOfMonth.AddDays(settings.SupplierDelayDays), Math.Round(works * settings.CostPercent.Value / 100m, 2));
            }
            // Avance pas entierement remboursee a la fin : le reliquat est deduit de la derniere situation.
            decimal unpaid = advance - Math.Round(advance * WorkSituations.RepayShare(100m, clauses), 2);
            if (unpaid > 0m)
            {
                Month(lastWork).Billed -= unpaid;
                Add(receipts, lastWork.AddMonths(1).AddDays(-1 + settings.ClientDelayDays), -unpaid);
                r.Notes.Add("Le remboursement de l'avance n'est pas fini à 100 % d'exécution : le reliquat (" + unpaid.ToString("N2", Fr) + ") est déduit de la dernière situation.");
            }
            r.RetentionTotal = retention;
            if (retention > 0m && settings.RetentionReleaseMonths.HasValue)
            {
                DateTime when = lastWork.AddMonths(1 + Math.Max(0, settings.RetentionReleaseMonths.Value)).AddDays(-1);
                Add(receipts, when, retention);
                Month(new DateTime(when.Year, when.Month, 1)).RetentionReleased += retention;
            }

            // Calendrier complet : du premier mois au dernier mouvement.
            DateTime lastMonth = new[] { lastWork }.Concat(receipts.Keys).Concat(expenses.Keys).Max();
            for (DateTime m = first; m <= lastMonth; m = m.AddMonths(1)) Month(m);
            var actualByMonth = (actual ?? Enumerable.Empty<SituationRecord>()).OrderBy(h => h.Number).ToList();
            decimal cash = settings.StartingCash, prevActual = 0m;
            var actualMap = new Dictionary<DateTime, decimal>();
            foreach (SituationRecord h in actualByMonth)
            {
                var m = new DateTime(h.Date.Year, h.Date.Month, 1);
                actualMap[m] = (actualMap.TryGetValue(m, out decimal x) ? x : 0m) + (h.NetHT - prevActual);
                prevActual = h.NetHT;
            }
            foreach (CashflowMonth cm in months.Values.OrderBy(x => x.Month))
            {
                cm.Received = receipts.TryGetValue(cm.Month, out decimal rc) ? rc : 0m;
                if (settings.CostPercent.HasValue)
                {
                    cm.Spent = expenses.TryGetValue(cm.Month, out decimal ex) ? ex : 0m;
                    cash += cm.Received - cm.Spent.Value;
                    cm.Cash = cash;
                }
                if (actualMap.TryGetValue(cm.Month, out decimal ab)) cm.ActualBilled = ab;
                r.Months.Add(cm);
            }

            r.Notes.Add("Montants HT : la TVA facturée au client est reversée à l'État, elle n'est pas comptée dans la trésorerie.");
            r.Notes.Add("Travaux du mois = planning (montant de chaque tâche réparti sur ses jours ouvrés), ramené au marché HT" +
                        (amendmentHT != 0m ? " actualisé par les avenants validés (" + amendmentHT.ToString("N2", Fr) + " HT, répartis au prorata)." : "."));
            r.Notes.Add("Une situation par fin de mois : retenue de garantie " + clauses.RetentionPercent.ToString("0.##", Fr) + " %, avance " +
                        clauses.AdvancePercent.ToString("0.##", Fr) + " % remboursée entre " + clauses.AdvanceRepayStart.ToString("0.##", Fr) + " % et " +
                        clauses.AdvanceRepayEnd.ToString("0.##", Fr) + " % d'exécution (clauses de l'onglet Situations).");
            r.Notes.Add(settings.ClientDelayDays == 0
                ? "Délai de paiement du client non renseigné (0 jour) : chaque situation est supposée payée le jour où elle est émise."
                : "Chaque situation est payée " + settings.ClientDelayDays + " jours après son émission.");
            if (!settings.CostPercent.HasValue)
                r.Notes.Add("Coût de revient non renseigné : les dépenses et le solde de trésorerie ne sont pas calculés.");
            else
                r.Notes.Add("Dépenses = " + settings.CostPercent.Value.ToString("0.##", Fr) + " % des travaux du mois, payées " + settings.SupplierDelayDays + " jours après la fin du mois.");
            if (retention > 0m && !settings.RetentionReleaseMonths.HasValue)
                r.Notes.Add("Restitution de la retenue de garantie (" + retention.ToString("N2", Fr) + ") non prévue : indiquez le nombre de mois après la fin des travaux.");
            r.Notes.Add("Prévision à partir du planning : les clauses du marché et les dates réelles de paiement prévalent.");
            return r;
        }
    }
    /// <summary>Demande d'export Excel de la tresorerie previsionnelle (0.134.0).</summary>
    public sealed class CashflowExportRequest
    {
        public string ProjectFilePath { get; set; }
        public string ProjectTitle { get; set; }
        public CashflowSettings Settings { get; set; }
        public CashflowForecastResult Forecast { get; set; }

        public string FileStem
        {
            get
            {
                string stem = Path.GetFileName(ProjectFilePath ?? "projet");
                if (stem.EndsWith(ProjectFile.Extension, StringComparison.OrdinalIgnoreCase)) stem = stem.Substring(0, stem.Length - ProjectFile.Extension.Length);
                return stem + "_Tresorerie";
            }
        }
    }
}

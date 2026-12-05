using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using DanCI.BOQ.Core.Configuration;
using DanCI.BOQ.Core.Engine;
using DanCI.BOQ.Core.Model;
using DanCI.BOQ.Core.Pricing;

namespace DanCI.ChangeTracker.Core
{
    /// <summary>Ecart sur un article du BOQ entre la version A et la version B.</summary>
    public sealed class CostLine
    {
        public string Code { get; set; }
        public string Lot { get; set; }
        public string Designation { get; set; }
        public string Unit { get; set; }
        public decimal? QuantityA { get; set; }
        public decimal? QuantityB { get; set; }
        /// <summary>Prix unitaire du BOQ (le meme pour A et B : une seule bibliotheque de prix).</summary>
        public decimal? UnitPrice { get; set; }
        public decimal? AmountA { get; set; }
        public decimal? AmountB { get; set; }
        public ChangeKind? Kind { get; set; }

        public decimal QuantityDelta => (QuantityB ?? 0m) - (QuantityA ?? 0m);

        /// <summary>Ecart chiffre ; null si l'article n'a pas de prix (jamais de prix invente).</summary>
        public decimal? Delta => UnitPrice.HasValue ? (AmountB ?? 0m) - (AmountA ?? 0m) : (decimal?)null;

        public bool IsPriced => UnitPrice.HasValue;
        public bool HasChanged => Kind.HasValue;
    }

    /// <summary>Cout de l'ecart entre deux versions, calcule par le moteur du BOQ avec les MEMES prix des deux cotes.</summary>
    public sealed class CostImpact
    {
        /// <summary>Faux : rien n'est chiffre (metre absent, configuration invalide) ; voir <see cref="Reason"/>.</summary>
        public bool Available { get; set; }
        public Notice Reason { get; set; }
        /// <summary>Monnaie des prix du BOQ (aucune conversion n'est faite).</summary>
        public string Currency { get; set; }
        /// <summary>D'ou viennent les prix : fichier choisi, bibliotheque de l'entreprise, ou installation.</summary>
        public string PriceSource { get; set; }
        public List<CostLine> Lines { get; } = new List<CostLine>();
        public List<Notice> Notes { get; } = new List<Notice>();
        /// <summary>Messages du moteur et de la configuration du BOQ (prix absents, regles...).</summary>
        public List<BoqIssue> Issues { get; } = new List<BoqIssue>();

        public IEnumerable<CostLine> Changed => Lines.Where(l => l.HasChanged);

        /// <summary>Total des ecarts CHIFFRES (articles avec prix).</summary>
        public decimal PricedDelta => Changed.Where(l => l.IsPriced).Sum(l => l.Delta ?? 0m);

        /// <summary>Articles modifies sans prix : leur ecart n'est pas dans le total.</summary>
        public int UnpricedChanged => Changed.Count(l => !l.IsPriced);

        public decimal TotalA => Lines.Where(l => l.IsPriced).Sum(l => l.AmountA ?? 0m);
        public decimal TotalB => Lines.Where(l => l.IsPriced).Sum(l => l.AmountB ?? 0m);
    }

    /// <summary>Configuration du BOQ pour le chiffrage : regles et coefficients livres, prix choisis.</summary>
    public sealed class CostConfiguration
    {
        public BoqConfiguration Configuration { get; set; }
        public List<BoqIssue> Issues { get; } = new List<BoqIssue>();
        public string PriceSource { get; set; }
        public bool HasErrors => Configuration == null || Issues.Any(i => i.Severity == IssueSeverity.Error);

        /// <summary>
        /// Regles du BOQ livrees avec l'extension, puis les prix : la bibliotheque choisie si elle est donnee ; sinon celle de
        /// l'ENTREPRISE si ce poste en a une (reglage du BOQ) ; sinon celle de l'installation (vide : rien n'est chiffre).
        /// Bibliotheque choisie mais introuvable ou illisible : ERREUR, jamais de repli silencieux sur d'autres prix.
        /// </summary>
        public static CostConfiguration Load(string configDirectory, string priceLibraryPath, bool useCompanyLibrary = true)
        {
            var c = new CostConfiguration();
            LoadResult load = ConfigurationLoader.LoadDirectory(configDirectory);
            c.Configuration = load.Configuration;
            c.Issues.AddRange(load.Issues);
            c.PriceSource = "installation";
            if (c.Configuration == null) return c;

            PriceLibrary lib = null;
            if (!string.IsNullOrWhiteSpace(priceLibraryPath))
            {
                if (!File.Exists(priceLibraryPath))
                {
                    c.Issues.Add(new BoqIssue(IssueSeverity.Error, "BIBLIOTHEQUE_INTROUVABLE", "Bibliothèque de prix introuvable : " + priceLibraryPath + "."));
                    return c;
                }
                var issues = new List<BoqIssue>();
                lib = PriceLibraryStore.Load(priceLibraryPath, issues);
                c.Issues.AddRange(issues);
                if (lib == null) return c;
                c.PriceSource = priceLibraryPath;
            }
            else if (useCompanyLibrary)
            {
                string shared = null;
                try { shared = SharedPriceLibrary.LoadSettings().Path; } catch (Exception) { }
                if (!string.IsNullOrWhiteSpace(shared))
                {
                    SharedLibraryState state = SharedPriceLibrary.Load(shared);
                    if (state.IsAvailable)
                    {
                        lib = state.Library;
                        c.PriceSource = shared + (state.FromCache ? " (copie locale)" : string.Empty);
                    }
                    else
                    {
                        c.Issues.Add(new BoqIssue(IssueSeverity.Warning, "BIBLIOTHEQUE_ENTREPRISE_INACCESSIBLE",
                            "Bibliothèque de prix de l'entreprise inaccessible (" + state.Error + ") : prix de l'installation utilisés."));
                    }
                }
            }
            if (lib != null)
            {
                c.Configuration.Prices = lib;
                c.Issues.RemoveAll(i => i.File == BoqConfiguration.PricesFileName);
                c.Issues.AddRange(ConfigurationValidator.Validate(c.Configuration).Where(i => i.File == BoqConfiguration.PricesFileName));
            }
            return c;
        }
    }

    /// <summary>
    /// Chiffre l'ecart : le moteur du BOQ calcule le devis de A et celui de B avec la meme configuration (memes regles,
    /// memes coefficients, memes prix) ; la difference vient donc uniquement de la maquette. Chaque ecart d'article est
    /// reparti sur ses elements au prorata de leur quantite (estimation par element ; le total par article fait foi).
    /// Un article sans prix n'est jamais chiffre : il est compte a part.
    /// </summary>
    public static class ChangeCosting
    {
        public static CostImpact Compute(ComparisonResult comparison, CostConfiguration cost)
        {
            var impact = new CostImpact { PriceSource = cost?.PriceSource };
            if (comparison == null) throw new ArgumentNullException(nameof(comparison));
            if (!comparison.A.HasQuantities || !comparison.B.HasQuantities)
            {
                impact.Reason = new Notice("cost.no_quantities", !comparison.A.HasQuantities ? "A" : "B");
                return impact;
            }
            if (cost == null || cost.HasErrors)
            {
                impact.Reason = new Notice("cost.config_error");
                if (cost != null) impact.Issues.AddRange(cost.Issues);
                return impact;
            }
            impact.Issues.AddRange(cost.Issues.Where(i => i.Severity != IssueSeverity.Info));

            BoqResult boqA, boqB;
            try
            {
                var engine = new BoqEngine();
                boqA = engine.Build(comparison.A.Quantities, cost.Configuration);
                boqB = engine.Build(comparison.B.Quantities, cost.Configuration);
            }
            catch (BoqConfigurationException ex)
            {
                impact.Reason = new Notice("cost.config_error");
                impact.Issues.AddRange(ex.Issues);
                return impact;
            }

            impact.Available = true;
            impact.Currency = boqB.Currency.ToString();
            Dictionary<string, BoqLine> linesA = ByCode(boqA), linesB = ByCode(boqB);
            foreach (string code in linesA.Keys.Union(linesB.Keys).OrderBy(k => k, StringComparer.Ordinal))
            {
                linesA.TryGetValue(code, out BoqLine la);
                linesB.TryGetValue(code, out BoqLine lb);
                BoqLine any = lb ?? la;
                var line = new CostLine
                {
                    Code = code, Lot = any.LotCode, Designation = any.Designation, Unit = any.Unit.Symbol(),
                    QuantityA = la?.Quantity, QuantityB = lb?.Quantity,
                    UnitPrice = lb?.UnitPrice ?? la?.UnitPrice,
                    AmountA = la?.Amount, AmountB = lb?.Amount
                };
                line.Kind = la == null ? ChangeKind.Added : lb == null ? ChangeKind.Removed
                    : la.Quantity != lb.Quantity || la.Amount != lb.Amount ? ChangeKind.Modified : (ChangeKind?)null;
                impact.Lines.Add(line);
            }

            // Repartition par element.
            Dictionary<string, (decimal Amount, bool Incomplete)> shareA = Shares(boqA), shareB = Shares(boqB);
            foreach (ElementChange c in comparison.Changes)
            {
                bool inA = shareA.TryGetValue(c.UniqueId, out var a);
                bool inB = shareB.TryGetValue(c.UniqueId, out var b);
                if (!inA && !inB) continue;
                c.CostDelta = Math.Round((inB ? b.Amount : 0m) - (inA ? a.Amount : 0m), 2, MidpointRounding.AwayFromZero);
                c.CostIncomplete = (inA && a.Incomplete) || (inB && b.Incomplete);
            }

            if (impact.UnpricedChanged > 0) impact.Notes.Add(new Notice("cost.unpriced", impact.UnpricedChanged));
            if (boqA.Currency != boqB.Currency) impact.Notes.Add(new Notice("cost.currency_mismatch"));
            return impact;
        }

        /// <summary>Signale une monnaie de projet differente de celle des prix du BOQ (aucune conversion).</summary>
        public static Notice CurrencyWarning(CostImpact impact, string projectCurrency) =>
            impact?.Available == true && !string.IsNullOrWhiteSpace(projectCurrency) &&
            !string.Equals(impact.Currency, projectCurrency, StringComparison.OrdinalIgnoreCase)
                ? new Notice("cost.project_currency", impact.Currency, projectCurrency) : null;

        private static Dictionary<string, BoqLine> ByCode(BoqResult r) =>
            r.AllLines.Where(l => !string.IsNullOrWhiteSpace(l.Code)).GroupBy(l => l.Code, StringComparer.Ordinal)
             .ToDictionary(g => g.Key, g => g.First(), StringComparer.Ordinal);

        /// <summary>Montant de chaque element : montant de la ligne au prorata de sa quantite dans la ligne.</summary>
        private static Dictionary<string, (decimal Amount, bool Incomplete)> Shares(BoqResult r)
        {
            var map = new Dictionary<string, (decimal Amount, bool Incomplete)>(StringComparer.Ordinal);
            foreach (BoqLine line in r.AllLines)
            {
                var parts = line.Contributions.Where(c => !string.IsNullOrWhiteSpace(c.Element?.UniqueId)).ToList();
                decimal sum = parts.Sum(c => (decimal)c.Element.Value);
                foreach (LineContribution c in parts)
                {
                    map.TryGetValue(c.Element.UniqueId, out var cur);
                    if (line.Amount.HasValue && sum > 0)
                        cur.Amount += line.Amount.Value * (decimal)c.Element.Value / sum;
                    else if (!line.Amount.HasValue && c.Element.Value != 0)
                        cur.Incomplete = true;
                    map[c.Element.UniqueId] = cur;
                }
            }
            return map;
        }
    }
}

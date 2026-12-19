using System;
using System.Collections.Generic;
using System.Text.Json.Serialization;
using DanCI.BOQ.Core.Model;

namespace DanCI.BOQ.Core.Pricing
{
    /// <summary>
    /// Taux de change saisi a la main et date : 1 [devise de base] = [taux] [devise cotee]. Jamais
    /// recupere automatiquement : le taux d'un devis est celui qu'on peut justifier a la date du devis.
    /// Sans devises precisees (fichiers d'avant 0.207.0) : 1 USD = [taux] CDF, comme avant.
    /// </summary>
    public sealed class ExchangeRate
    {
        /// <summary>Nombre d'unites de la devise cotee pour 1 unite de la devise de base (nom historique : CDF pour 1 USD).</summary>
        [JsonPropertyName("cdfParUsd")] public decimal CdfPerUsd { get; set; }
        [JsonPropertyName("date")] public DateTime? Date { get; set; }
        [JsonPropertyName("source")] public string Source { get; set; }

        /// <summary>Devise de base (absente : USD). Ecrite seulement si elle differe de USD.</summary>
        [JsonPropertyName("deviseDeBase")]
        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
        public Currency? From { get; set; }

        /// <summary>Devise cotee (absente : CDF). Ecrite seulement si elle differe de CDF.</summary>
        [JsonPropertyName("deviseCotee")]
        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
        public Currency? To { get; set; }

        [JsonIgnore] public Currency Base => From ?? Currency.USD;
        [JsonIgnore] public Currency Quote => To ?? Currency.CDF;

        /// <summary>« 1 USD = 2 850 CDF » : vrai si ce taux relie ces deux devises (dans un sens ou l'autre).</summary>
        public bool CanConvert(Currency from, Currency to) =>
            from == to || (CdfPerUsd > 0m && ((from == Base && to == Quote) || (from == Quote && to == Base)));

        public decimal Convert(decimal amount, Currency from, Currency to)
        {
            if (from == to)
            {
                return amount;
            }
            if (CdfPerUsd <= 0)
            {
                throw new InvalidOperationException("Taux de change " + Base + "/" + Quote + " non renseigné.");
            }
            if (from == Base && to == Quote) return amount * CdfPerUsd;
            if (from == Quote && to == Base) return amount / CdfPerUsd;
            throw new InvalidOperationException("Le taux saisi (1 " + Base + " = … " + Quote + ") ne permet pas de convertir " + from + " en " + to + ".");
        }

        /// <summary>« 1 USD = 2 850,0000 CDF ».</summary>
        public string Describe(IFormatProvider culture) => "1 " + Base + " = " + CdfPerUsd.ToString("N4", culture) + " " + Quote;

        public ExchangeRate Clone() => new ExchangeRate { CdfPerUsd = CdfPerUsd, Date = Date, Source = Source, From = From, To = To };
    }

    /// <summary>Base de calcul d'une majoration de pied de devis.</summary>
    public enum MarkupBase
    {
        /// <summary>Sur le total des travaux (somme des lots), sans cascade.</summary>
        Travaux,
        /// <summary>Sur le cumul courant : travaux + majorations precedentes (cascade).</summary>
        Cumul
    }

    /// <summary>Frais generaux, imprevus, benefice... : pourcentage de pied de devis.</summary>
    public sealed class Markup
    {
        [JsonPropertyName("code")] public string Code { get; set; }
        [JsonPropertyName("designation")] public string Designation { get; set; }
        [JsonPropertyName("pourcentage")] public decimal Percent { get; set; }
        [JsonPropertyName("base")] public MarkupBase Base { get; set; } = MarkupBase.Travaux;
    }

    /// <summary>Quantite multipliee par le prix unitaire.</summary>
    public static class BoqPresentation
    {
        public const string ByLevel = "niveau";
        public const string ByLot = "lot";
    }

    public enum PricedQuantity
    {
        /// <summary>Quantite brute (nette x coefficients). Les PU ne doivent PAS deja inclure les pertes.</summary>
        Brute,
        /// <summary>Quantite nette en place. Les pertes sont alors reputees incluses dans les PU.</summary>
        Nette
    }

    /// <summary>Contenu de parametres_devis.json.</summary>
    public sealed class EstimateSettings
    {
        [JsonPropertyName("schemaVersion")] public int SchemaVersion { get; set; }

        /// <summary>Devise dans laquelle le devis est etabli.</summary>
        [JsonPropertyName("devise")] public Currency Currency { get; set; } = Currency.USD;

        /// <summary>Devise secondaire affichee pour le total TTC (conversion au taux ci-dessous).</summary>
        [JsonPropertyName("deviseSecondaire")] public Currency? SecondaryCurrency { get; set; }

        [JsonPropertyName("tauxDeChange")] public ExchangeRate ExchangeRate { get; set; }

        /// <summary>TVA en pourcentage (RDC : 16).</summary>
        [JsonPropertyName("tvaPourcentage")] public decimal VatPercent { get; set; } = 16m;

        /// <summary>Majorations de pied de devis, appliquees dans cet ordre.</summary>
        [JsonPropertyName("majorations")] public List<Markup> Markups { get; set; } = new List<Markup>();

        [JsonPropertyName("quantiteValorisee")] public PricedQuantity PricedQuantity { get; set; } = PricedQuantity.Nette;

        /// <summary>Presentation du BOQ exporte et affiche : « niveau » (niveaux puis sous-lots, par defaut) ou « lot ».</summary>
        [JsonPropertyName("presentation")] public string Presentation { get; set; } = BoqPresentation.ByLevel;

        /// <summary>
        /// Designations tirees du MODELE (famille : type et materiau de Revit), une ligne par type, au lieu
        /// des intitules generiques du catalogue (le code d'article et le lot restent ceux du catalogue).
        /// </summary>
        [JsonPropertyName("designationsDuModele")] public bool ModelDesignations { get; set; } = true;

        [JsonIgnore] public bool IsByLevel => !string.Equals(Presentation, BoqPresentation.ByLot, StringComparison.OrdinalIgnoreCase);

        /// <summary>Decimales des quantites affichees et valorisees (par defaut).</summary>
        [JsonPropertyName("decimalesQuantite")] public int QuantityDecimals { get; set; } = 2;

        /// <summary>Exceptions par unite (ex. kg : 0, U : 0).</summary>
        [JsonPropertyName("decimalesQuantiteParUnite")]
        public Dictionary<BoqUnit, int> QuantityDecimalsByUnit { get; set; } = new Dictionary<BoqUnit, int>();

        /// <summary>Decimales des prix unitaires et des montants.</summary>
        [JsonPropertyName("decimalesMontant")] public int AmountDecimals { get; set; } = 2;

        public int DecimalsFor(BoqUnit unit) =>
            QuantityDecimalsByUnit != null && QuantityDecimalsByUnit.TryGetValue(unit, out int d) ? d : QuantityDecimals;
    }
}

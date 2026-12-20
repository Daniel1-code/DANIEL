using System;
using System.Collections.Generic;
using System.Linq;

namespace DanCI.BOQ.Core.Pricing
{
    /// <summary>Une devise : code ISO 4217, nom en francais (singulier, pluriel), symbole court.</summary>
    public sealed class CurrencyInfo
    {
        internal CurrencyInfo(Currency code, string name, string plural, string symbol, string sub, string subPlural)
        {
            Code = code;
            Name = name;
            Plural = plural;
            Symbol = symbol;
            Sub = sub;
            SubPlural = subPlural;
        }

        public Currency Code { get; }

        /// <summary>« dollar américain ».</summary>
        public string Name { get; }

        /// <summary>« dollars américains ».</summary>
        public string Plural { get; }

        /// <summary>« $ », « FC », « € » ; a defaut le code.</summary>
        public string Symbol { get; }

        /// <summary>Sous-unite au singulier (« cent », « centime »).</summary>
        public string Sub { get; }

        public string SubPlural { get; }

        /// <summary>« EUR — euro » (listes deroulantes).</summary>
        public string Label => Code + " — " + Name;
    }

    /// <summary>
    /// Toutes les devises en circulation (ISO 4217). Le devis peut etre etabli dans n'importe laquelle ;
    /// les conversions utilisent le taux saisi a la main (jamais recupere automatiquement).
    /// </summary>
    public static class CurrencyCatalog
    {
        // CODE|nom|pluriel (vide : regle automatique)|symbole (vide : le code)
        private static readonly string[] Table =
        {
            "USD|dollar américain|dollars américains|$",
            "CDF|franc congolais|francs congolais|FC",
            "AED|dirham des Émirats arabes unis|dirhams des Émirats arabes unis|",
            "AFN|afghani||؋",
            "ALL|lek albanais||",
            "AMD|dram arménien||֏",
            "ANG|florin des Antilles néerlandaises||ƒ",
            "AOA|kwanza angolais||Kz",
            "ARS|peso argentin||$",
            "AUD|dollar australien||A$",
            "AWG|florin arubais||ƒ",
            "AZN|manat azerbaïdjanais||₼",
            "BAM|mark convertible de Bosnie-Herzégovine|marks convertibles de Bosnie-Herzégovine|KM",
            "BBD|dollar barbadien||$",
            "BDT|taka bangladais||৳",
            "BGN|lev bulgare|leva bulgares|лв",
            "BHD|dinar bahreïni||",
            "BIF|franc burundais||FBu",
            "BMD|dollar bermudien||$",
            "BND|dollar brunéien||$",
            "BOB|boliviano bolivien||Bs",
            "BRL|réal brésilien|réais brésiliens|R$",
            "BSD|dollar bahaméen||$",
            "BTN|ngultrum bhoutanais||",
            "BWP|pula botswanais||P",
            "BYN|rouble biélorusse||Br",
            "BZD|dollar bélizien||$",
            "CAD|dollar canadien||C$",
            "CHF|franc suisse||CHF",
            "CLP|peso chilien||$",
            "CNY|yuan renminbi chinois|yuans renminbi chinois|¥",
            "COP|peso colombien||$",
            "CRC|colón costaricien|colones costariciens|₡",
            "CUP|peso cubain||$",
            "CVE|escudo cap-verdien||Esc",
            "CZK|couronne tchèque||Kč",
            "DJF|franc djiboutien||Fdj",
            "DKK|couronne danoise||kr",
            "DOP|peso dominicain||$",
            "DZD|dinar algérien||DA",
            "EGP|livre égyptienne||E£",
            "ERN|nakfa érythréen||Nfk",
            "ETB|birr éthiopien||Br",
            "EUR|euro||€",
            "FJD|dollar fidjien||$",
            "FKP|livre des îles Malouines|livres des îles Malouines|£",
            "GBP|livre sterling|livres sterling|£",
            "GEL|lari géorgien||₾",
            "GHS|cedi ghanéen||GH₵",
            "GIP|livre de Gibraltar|livres de Gibraltar|£",
            "GMD|dalasi gambien||D",
            "GNF|franc guinéen||FG",
            "GTQ|quetzal guatémaltèque||Q",
            "GYD|dollar guyanien||$",
            "HKD|dollar de Hong Kong|dollars de Hong Kong|HK$",
            "HNL|lempira hondurien||L",
            "HTG|gourde haïtienne||G",
            "HUF|forint hongrois||Ft",
            "IDR|roupie indonésienne||Rp",
            "ILS|shekel israélien||₪",
            "INR|roupie indienne||₹",
            "IQD|dinar irakien||",
            "IRR|rial iranien||",
            "ISK|couronne islandaise||kr",
            "JMD|dollar jamaïcain||$",
            "JOD|dinar jordanien||",
            "JPY|yen japonais||¥",
            "KES|shilling kényan||KSh",
            "KGS|som kirghize||",
            "KHR|riel cambodgien||៛",
            "KMF|franc comorien||FC",
            "KPW|won nord-coréen||₩",
            "KRW|won sud-coréen||₩",
            "KWD|dinar koweïtien||",
            "KYD|dollar des îles Caïmans|dollars des îles Caïmans|$",
            "KZT|tenge kazakh||₸",
            "LAK|kip laotien||₭",
            "LBP|livre libanaise||L£",
            "LKR|roupie srilankaise||Rs",
            "LRD|dollar libérien||$",
            "LSL|loti lesothan|maloti lesothans|L",
            "LYD|dinar libyen||LD",
            "MAD|dirham marocain||DH",
            "MDL|leu moldave|lei moldaves|L",
            "MGA|ariary malgache||Ar",
            "MKD|denar macédonien||ден",
            "MMK|kyat birman||K",
            "MNT|tugrik mongol||₮",
            "MOP|pataca de Macao|patacas de Macao|MOP$",
            "MRU|ouguiya mauritanien||UM",
            "MUR|roupie mauricienne||Rs",
            "MVR|rufiyaa maldivienne||Rf",
            "MWK|kwacha malawite||MK",
            "MXN|peso mexicain||$",
            "MYR|ringgit malaisien||RM",
            "MZN|metical mozambicain|meticais mozambicains|MT",
            "NAD|dollar namibien||N$",
            "NGN|naira nigérian||₦",
            "NIO|córdoba nicaraguayen||C$",
            "NOK|couronne norvégienne||kr",
            "NPR|roupie népalaise||Rs",
            "NZD|dollar néo-zélandais||NZ$",
            "OMR|rial omanais||",
            "PAB|balboa panaméen||B/.",
            "PEN|sol péruvien|soles péruviens|S/",
            "PGK|kina papou-néo-guinéen||K",
            "PHP|peso philippin||₱",
            "PKR|roupie pakistanaise||Rs",
            "PLN|złoty polonais||zł",
            "PYG|guaraní paraguayen||₲",
            "QAR|riyal qatari||",
            "RON|leu roumain|lei roumains|lei",
            "RSD|dinar serbe||din",
            "RUB|rouble russe||₽",
            "RWF|franc rwandais||FRw",
            "SAR|riyal saoudien||",
            "SBD|dollar des îles Salomon|dollars des îles Salomon|$",
            "SCR|roupie seychelloise||Rs",
            "SDG|livre soudanaise||",
            "SEK|couronne suédoise||kr",
            "SGD|dollar de Singapour|dollars de Singapour|S$",
            "SHP|livre de Sainte-Hélène|livres de Sainte-Hélène|£",
            "SLE|leone sierra-léonais||Le",
            "SOS|shilling somalien||Sh",
            "SRD|dollar surinamais||$",
            "SSP|livre sud-soudanaise||£",
            "STN|dobra santoméen||Db",
            "SVC|colón salvadorien|colones salvadoriens|₡",
            "SYP|livre syrienne||£S",
            "SZL|lilangeni swazi|emalangeni swazis|E",
            "THB|baht thaïlandais||฿",
            "TJS|somoni tadjik||",
            "TMT|manat turkmène||m",
            "TND|dinar tunisien||DT",
            "TOP|pa'anga tongien||T$",
            "TRY|livre turque||₺",
            "TTD|dollar de Trinité-et-Tobago|dollars de Trinité-et-Tobago|TT$",
            "TWD|nouveau dollar de Taïwan|nouveaux dollars de Taïwan|NT$",
            "TZS|shilling tanzanien||TSh",
            "UAH|hryvnia ukrainienne||₴",
            "UGX|shilling ougandais||USh",
            "UYU|peso uruguayen||$U",
            "UZS|sum ouzbek||",
            "VES|bolivar vénézuélien||Bs",
            "VND|dông vietnamien||₫",
            "VUV|vatu vanuatais||VT",
            "WST|tala samoan||WS$",
            "XAF|franc CFA (BEAC)|francs CFA (BEAC)|FCFA",
            "XCD|dollar des Caraïbes orientales|dollars des Caraïbes orientales|EC$",
            "XCG|florin caribéen||Cg",
            "XOF|franc CFA (BCEAO)|francs CFA (BCEAO)|FCFA",
            "XPF|franc CFP|francs CFP|F",
            "YER|rial yéménite||",
            "ZAR|rand sud-africain||R",
            "ZMW|kwacha zambien||ZK",
            "ZWG|or du Zimbabwe (ZiG)|or du Zimbabwe (ZiG)|ZiG",
        };

        private static readonly Dictionary<Currency, CurrencyInfo> byCode = Build();

        /// <summary>USD et CDF en tete (devises habituelles des devis en RDC), puis les autres par code.</summary>
        public static IReadOnlyList<CurrencyInfo> All { get; } = byCode.Values
            .OrderBy(c => c.Code == Currency.USD ? 0 : c.Code == Currency.CDF ? 1 : 2)
            .ThenBy(c => c.Code.ToString(), StringComparer.Ordinal).ToList();

        public static CurrencyInfo Get(Currency c) =>
            byCode.TryGetValue(c, out CurrencyInfo i) ? i : new CurrencyInfo(c, c.ToString(), c.ToString(), c.ToString(), "centime", "centimes");

        /// <summary>« EUR », « eur », « EUR — euro » : la devise ; sinon faux.</summary>
        public static bool TryParse(string text, out Currency currency)
        {
            currency = Currency.USD;
            string t = (text ?? string.Empty).Trim();
            if (t.Length < 3) return false;
            t = t.Substring(0, 3).ToUpperInvariant();
            return t.All(ch => ch >= 'A' && ch <= 'Z') && Enum.TryParse(t, false, out currency) && Enum.IsDefined(typeof(Currency), currency);
        }

        /// <summary>Symbole court d'un code texte (« $ » si le code est inconnu, comme avant).</summary>
        public static string Symbol(string code) => TryParse(code, out Currency c) ? Get(c).Symbol : "$";

        private static Dictionary<Currency, CurrencyInfo> Build()
        {
            var d = new Dictionary<Currency, CurrencyInfo>();
            foreach (string row in Table)
            {
                string[] p = row.Split('|');
                if (!Enum.TryParse(p[0], false, out Currency code)) continue;
                string name = p[1];
                string plural = p.Length > 2 && p[2].Length > 0 ? p[2] : Pluralize(name);
                string symbol = p.Length > 3 && p[3].Length > 0 ? p[3] : p[0];
                // USD : « cent(s) » comme dans les devis deja emis ; les autres : « centime(s) ».
                bool usd = code == Currency.USD;
                d[code] = new CurrencyInfo(code, name, plural, symbol, usd ? "cent" : "centime", usd ? "cents" : "centimes");
            }
            return d;
        }

        /// <summary>« dollar australien » → « dollars australiens » ; s'arrete a « de », « des », « (».</summary>
        public static string Pluralize(string name)
        {
            string[] words = name.Split(' ');
            for (int i = 0; i < words.Length; i++)
            {
                string w = words[i];
                if (w == "de" || w == "des" || w == "du" || w.StartsWith("(", StringComparison.Ordinal)) break;
                if (w.Length > 1 && w.ToUpperInvariant() == w) continue;   // CFA, CFP
                if (w.EndsWith("s", StringComparison.Ordinal) || w.EndsWith("x", StringComparison.Ordinal) || w.EndsWith("z", StringComparison.Ordinal)) continue;
                words[i] = w.EndsWith("eau", StringComparison.Ordinal) ? w + "x" : w + "s";
            }
            return string.Join(" ", words);
        }
    }
}

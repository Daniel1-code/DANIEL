using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.Json;
using DanCI.BOQ.Core.Model;
using DanCI.BOQ.Core.Pricing;

namespace DanCI.BOQ.Core.Localization
{
    /// <summary>
    /// Glossaire francais -> anglais du bordereau en anglais. Rien n'est traduit « a l'aveugle » :
    /// un texte absent du glossaire reste en francais et est liste (feuille « To translate »),
    /// pour que l'utilisateur complete son glossaire.
    /// </summary>
    public sealed class EnglishGlossary
    {
        private readonly Dictionary<string, string> terms = new Dictionary<string, string>(StringComparer.Ordinal);
        private readonly HashSet<string> missing = new HashSet<string>(StringComparer.Ordinal);
        private readonly List<string> missingOrder = new List<string>();

        /// <summary>Fichier du glossaire de l'utilisateur (Documents\DanCI\BOQ\glossaire_anglais.json).</summary>
        public const string UserFileName = "glossaire_anglais.json";

        /// <summary>Glossaire fourni avec DanCI, complete (et corrige) par le fichier de l'utilisateur s'il existe.</summary>
        public static EnglishGlossary Load(string userFile, out string problem)
        {
            problem = null;
            var g = new EnglishGlossary();
            using (Stream s = typeof(EnglishGlossary).Assembly.GetManifestResourceStream("DanCI.BOQ.Core.glossaire_en.json"))
            using (var r = new StreamReader(s, Encoding.UTF8))
            {
                g.Add(Parse(r.ReadToEnd()));
            }
            if (!string.IsNullOrEmpty(userFile) && File.Exists(userFile))
            {
                try { g.Add(Parse(File.ReadAllText(userFile, Encoding.UTF8))); }
                catch (Exception ex) when (ex is JsonException || ex is IOException)
                {
                    problem = "Glossaire anglais « " + Path.GetFileName(userFile) + " » illisible (" + ex.Message + ") : seul le glossaire de DanCI est utilisé.";
                }
            }
            return g;
        }

        private static IEnumerable<KeyValuePair<string, string>> Parse(string json)
        {
            var opts = new JsonDocumentOptions { CommentHandling = JsonCommentHandling.Skip, AllowTrailingCommas = true };
            using (JsonDocument doc = JsonDocument.Parse(json, opts))
            {
                var list = new List<KeyValuePair<string, string>>();
                foreach (JsonProperty p in doc.RootElement.EnumerateObject())
                {
                    if (p.Name.StartsWith("_", StringComparison.Ordinal) || p.Value.ValueKind != JsonValueKind.String) continue;
                    string v = p.Value.GetString();
                    if (!string.IsNullOrWhiteSpace(v)) list.Add(new KeyValuePair<string, string>(p.Name, v.Trim()));
                }
                return list;
            }
        }

        public void Add(IEnumerable<KeyValuePair<string, string>> pairs)
        {
            foreach (var kv in pairs) terms[Key(kv.Key)] = kv.Value;
        }

        public int Count => terms.Count;

        /// <summary>Textes restes en francais, dans l'ordre ou ils ont ete rencontres.</summary>
        public IReadOnlyList<string> Missing => missingOrder;

        private static string Key(string s) =>
            string.Join(" ", (s ?? string.Empty).Normalize(NormalizationForm.FormC).Trim().ToLowerInvariant()
                .Split(new[] { ' ', ' ' }, StringSplitOptions.RemoveEmptyEntries));

        /// <summary>Traduction exacte ; sinon chaque morceau separe par « — » ; sinon le texte francais (note comme manquant).</summary>
        public string T(string french)
        {
            if (string.IsNullOrWhiteSpace(french)) return french;
            if (terms.TryGetValue(Key(french), out string en)) return en;
            string[] parts = french.Split(new[] { " — " }, StringSplitOptions.None);
            if (parts.Length > 1)
            {
                return string.Join(" — ", parts.Select(p => Part(p)));
            }
            return Part(french);
        }

        /// <summary>Vrai si le texte entier est connu (sans le noter manquant).</summary>
        public bool Knows(string french) =>
            !string.IsNullOrWhiteSpace(french) &&
            (terms.ContainsKey(Key(french)) || french.Split(new[] { " — " }, StringSplitOptions.None).All(p => terms.ContainsKey(Key(p)) || IsNeutral(p)));

        private string Part(string p)
        {
            if (terms.TryGetValue(Key(p), out string en)) return en;
            // « 20 U » (nombre d'elements dans une designation du modele) -> « 20 No. ».
            var count = System.Text.RegularExpressions.Regex.Match(p, @"^(\s*[\d\s\u00A0\u202F]+)\sU(\s*)$");
            if (count.Success) return count.Groups[1].Value + " No." + count.Groups[2].Value;
            if (IsNeutral(p)) return p;
            string k = p.Trim();
            if (missing.Add(k)) missingOrder.Add(k);
            return p;
        }

        /// <summary>Codes, nombres et dimensions (« 20x20 », « 600 x 600 mm », « C25/30 ») : identiques dans les deux langues.</summary>
        private static bool IsNeutral(string p)
        {
            string s = p.Trim();
            if (s.Length == 0) return true;
            int letters = s.Count(char.IsLetter);
            string lettersOnly = new string(s.Where(char.IsLetter).ToArray()).ToLowerInvariant();
            return letters == 0 || (letters <= 3 && s.Any(char.IsDigit)) || lettersOnly == "x" || lettersOnly == "mm" || lettersOnly == "cm" || lettersOnly == "xmm";
        }

        /// <summary>Modele du glossaire utilisateur : les textes manquants, a traduire (valeur vide = ignoree).</summary>
        public static string UserTemplate(IEnumerable<string> missingTexts, string existingJson)
        {
            var existing = new List<KeyValuePair<string, string>>();
            if (!string.IsNullOrWhiteSpace(existingJson))
            {
                try { existing.AddRange(Parse(existingJson)); } catch (JsonException) { }
            }
            var keys = new HashSet<string>(existing.Select(e => Key(e.Key)), StringComparer.Ordinal);
            var sb = new StringBuilder();
            sb.Append("{\n  \"_lisez_moi\": \"Vos traductions en anglais. Écrivez l'anglais entre les guillemets de droite ; une valeur vide est ignorée. Elles passent avant le glossaire de DanCI.\"");
            foreach (var e in existing) sb.Append(",\n  ").Append(JsonSerializer.Serialize(e.Key)).Append(": ").Append(JsonSerializer.Serialize(e.Value));
            foreach (string m in missingTexts ?? Enumerable.Empty<string>())
            {
                if (keys.Add(Key(m))) sb.Append(",\n  ").Append(JsonSerializer.Serialize(m)).Append(": \"\"");
            }
            sb.Append("\n}\n");
            return sb.ToString();
        }
    }

    /// <summary>Unites, niveaux et montant en lettres pour les documents en anglais.</summary>
    public static class English
    {
        public static readonly CultureInfo Culture = CultureInfo.GetCultureInfo("en-GB");

        /// <summary>Unites des BOQ anglophones : m, m², m³, kg, t, No., LS (lump sum).</summary>
        public static string Unit(BoqUnit unit)
        {
            switch (unit)
            {
                case BoqUnit.LinearMeter: return "m";
                case BoqUnit.Each: return "No.";
                case BoqUnit.LumpSum: return "LS";
                default: return unit.Symbol();
            }
        }

        /// <summary>« Level 1 (+3.20 m) » ; le nom du niveau Revit est traduit seulement s'il est dans le glossaire.</summary>
        public static string LevelLabel(string level, IReadOnlyDictionary<string, double> elevationsM, EnglishGlossary g)
        {
            if (level == null || level == Engine.LevelBreakdown.NoLevel) return "(no level / lump sums)";
            string name = g != null && g.Knows(level) ? g.T(level) : level;
            if (elevationsM == null || !elevationsM.TryGetValue(level, out double z)) return name;
            string v = Math.Abs(z) < 0.005 ? "± 0.00" : (z > 0 ? "+" : "−") + Math.Abs(z).ToString("0.00", CultureInfo.InvariantCulture);
            return name + " (" + v + " m)";
        }

        private static readonly Dictionary<Currency, (string One, string Many, string Sub, string Subs)> Names =
            new Dictionary<Currency, (string, string, string, string)>
            {
                { Currency.USD, ("United States dollar", "United States dollars", "cent", "cents") },
                { Currency.CDF, ("Congolese franc", "Congolese francs", "centime", "centimes") },
                { Currency.EUR, ("euro", "euros", "cent", "cents") },
                { Currency.GBP, ("pound sterling", "pounds sterling", "penny", "pence") },
                { Currency.XAF, ("CFA franc (BEAC)", "CFA francs (BEAC)", "centime", "centimes") },
                { Currency.XOF, ("CFA franc (BCEAO)", "CFA francs (BCEAO)", "centime", "centimes") },
                { Currency.KES, ("Kenyan shilling", "Kenyan shillings", "cent", "cents") },
                { Currency.UGX, ("Ugandan shilling", "Ugandan shillings", "cent", "cents") },
                { Currency.TZS, ("Tanzanian shilling", "Tanzanian shillings", "cent", "cents") },
                { Currency.RWF, ("Rwandan franc", "Rwandan francs", "centime", "centimes") },
                { Currency.BIF, ("Burundian franc", "Burundian francs", "centime", "centimes") },
                { Currency.NGN, ("Nigerian naira", "Nigerian naira", "kobo", "kobo") },
                { Currency.GHS, ("Ghanaian cedi", "Ghanaian cedis", "pesewa", "pesewas") },
                { Currency.ZAR, ("South African rand", "South African rand", "cent", "cents") },
                { Currency.ZMW, ("Zambian kwacha", "Zambian kwacha", "ngwee", "ngwee") },
                { Currency.MWK, ("Malawian kwacha", "Malawian kwacha", "tambala", "tambala") },
                { Currency.AOA, ("Angolan kwanza", "Angolan kwanzas", "cêntimo", "cêntimos") },
                { Currency.ETB, ("Ethiopian birr", "Ethiopian birr", "santim", "santim") },
                { Currency.SSP, ("South Sudanese pound", "South Sudanese pounds", "piaster", "piasters") },
                { Currency.ZWG, ("Zimbabwe Gold", "Zimbabwe Gold", "cent", "cents") },
                { Currency.BWP, ("Botswana pula", "Botswana pula", "thebe", "thebe") },
                { Currency.NAD, ("Namibian dollar", "Namibian dollars", "cent", "cents") },
                { Currency.MZN, ("Mozambican metical", "Mozambican meticais", "centavo", "centavos") },
                { Currency.MAD, ("Moroccan dirham", "Moroccan dirhams", "centime", "centimes") },
                { Currency.EGP, ("Egyptian pound", "Egyptian pounds", "piastre", "piastres") },
                { Currency.SLE, ("Sierra Leonean leone", "Sierra Leonean leones", "cent", "cents") },
                { Currency.LRD, ("Liberian dollar", "Liberian dollars", "cent", "cents") },
                { Currency.GMD, ("Gambian dalasi", "Gambian dalasis", "butut", "bututs") },
                { Currency.CAD, ("Canadian dollar", "Canadian dollars", "cent", "cents") },
                { Currency.CHF, ("Swiss franc", "Swiss francs", "centime", "centimes") },
                { Currency.CNY, ("Chinese yuan", "Chinese yuan", "fen", "fen") },
                { Currency.INR, ("Indian rupee", "Indian rupees", "paisa", "paise") },
                { Currency.AED, ("UAE dirham", "UAE dirhams", "fils", "fils") }
            };

        /// <summary>« one hundred and twenty thousand United States dollars and fifty cents ».</summary>
        public static string AmountInWords(decimal amount, Currency currency)
        {
            if (amount < 0m) throw new ArgumentOutOfRangeException(nameof(amount), "Negative amount.");
            decimal rounded = Math.Round(amount, 2, MidpointRounding.AwayFromZero);
            long whole = (long)Math.Floor(rounded);
            int cents = (int)Math.Round((rounded - whole) * 100m);
            bool known = Names.TryGetValue(currency, out var n);
            string unit = known ? (whole == 1 ? n.One : n.Many) : currency.ToString();
            string text = Number(whole) + " " + unit;
            if (cents > 0)
            {
                text += " and " + Number(cents) + " " + (known ? (cents == 1 ? n.Sub : n.Subs) : "hundredths");
            }
            return text;
        }

        /// <summary>Phrase du pied de bordereau.</summary>
        public static string AmountSentence(decimal amount, Currency currency)
        {
            string w = AmountInWords(amount, currency);
            return "Total amount of this estimate, all taxes included: " + char.ToUpperInvariant(w[0]) + w.Substring(1) + ".";
        }

        private static readonly string[] Small =
        {
            "zero", "one", "two", "three", "four", "five", "six", "seven", "eight", "nine", "ten",
            "eleven", "twelve", "thirteen", "fourteen", "fifteen", "sixteen", "seventeen", "eighteen", "nineteen"
        };

        private static readonly string[] TensWords = { "", "", "twenty", "thirty", "forty", "fifty", "sixty", "seventy", "eighty", "ninety" };

        /// <summary>Entier positif en lettres (anglais britannique : « one hundred and five »).</summary>
        public static string Number(long n)
        {
            if (n == 0) return "zero";
            var parts = new List<string>();
            string[] scales = { "", " thousand", " million", " billion", " trillion" };
            int scale = 0;
            var groups = new List<(int Value, int Scale)>();
            while (n > 0)
            {
                groups.Add(((int)(n % 1000), scale));
                n /= 1000;
                scale++;
            }
            groups.Reverse();
            for (int i = 0; i < groups.Count; i++)
            {
                var (v, s) = groups[i];
                if (v == 0) continue;
                string words = Hundreds(v);
                // « one thousand and five » : « and » devant le dernier groupe s'il est < 100.
                if (s == 0 && v < 100 && parts.Count > 0) words = "and " + words;
                parts.Add(words + scales[s]);
            }
            return string.Join(" ", parts);
        }

        private static string Hundreds(int n)
        {
            int h = n / 100, rest = n % 100;
            string r = rest == 0 ? string.Empty : rest < 20 ? Small[rest] : TensWords[rest / 10] + (rest % 10 > 0 ? "-" + Small[rest % 10] : string.Empty);
            if (h == 0) return r;
            return Small[h] + " hundred" + (rest > 0 ? " and " + r : string.Empty);
        }
    }
}

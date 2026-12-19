using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text;
using System.Text.RegularExpressions;
using System.Text.Json;

namespace DanCI.BOQ.Core.Localization
{
    /// <summary>
    /// 0.239.0 : textes de l'interface DanCI en anglais (francais → anglais).
    /// Seul l'affichage change : les donnees, les calculs et les exports francais restent identiques.
    /// Trois facons de trouver la traduction, dans l'ordre :
    /// 1. le texte entier (espaces ignores) ;
    /// 2. le texte entier avec d'autres nombres (« 12 article(s) » = « 3 article(s) ») ;
    /// 3. les morceaux connus d'un message assemble par le programme (« Mercuriale « X » lue : 12 ligne(s) »),
    ///    remplaces de gauche a droite, le plus long d'abord, sans couper un mot.
    /// </summary>
    public sealed class UiDictionary
    {
        public const string ResourceName = "DanCI.BOQ.Core.interface_en.json";

        private static readonly Regex Spaces = new Regex(@"\s+", RegexOptions.Compiled);
        private static readonly Regex Digits = new Regex(@"\d+(?:[   .,]\d+)*", RegexOptions.Compiled);

        private readonly Dictionary<string, string> exact = new Dictionary<string, string>(StringComparer.Ordinal);
        private readonly Dictionary<string, string> numeric = new Dictionary<string, string>(StringComparer.Ordinal);
        private readonly Dictionary<string, List<KeyValuePair<string, string>>> fragments = new Dictionary<string, List<KeyValuePair<string, string>>>(StringComparer.Ordinal);
        private const int Prefix = 3;

        private static readonly Lazy<UiDictionary> english = new Lazy<UiDictionary>(LoadEmbedded, true);

        /// <summary>Dictionnaire integre (charge une fois, sur n'importe quel fil).</summary>
        public static UiDictionary English => english.Value;

        public int Count => exact.Count;

        public static UiDictionary LoadEmbedded()
        {
            using (Stream s = typeof(UiDictionary).Assembly.GetManifestResourceStream(ResourceName))
            {
                if (s == null) return new UiDictionary();
                using (var r = new StreamReader(s, Encoding.UTF8)) return FromJson(r.ReadToEnd());
            }
        }

        /// <summary>Objet JSON { "francais": "english" } ; les cles « _… » et les valeurs vides sont ignorees.</summary>
        public static UiDictionary FromJson(string json)
        {
            var d = new UiDictionary();
            using (JsonDocument doc = JsonDocument.Parse(json, new JsonDocumentOptions { AllowTrailingCommas = true, CommentHandling = JsonCommentHandling.Skip }))
            {
                foreach (JsonProperty p in doc.RootElement.EnumerateObject())
                {
                    if (p.Name.StartsWith("_", StringComparison.Ordinal)) continue;
                    string en = p.Value.ValueKind == JsonValueKind.String ? p.Value.GetString() : null;
                    if (!string.IsNullOrWhiteSpace(en)) d.Add(p.Name, en);
                }
            }
            return d;
        }

        public void Add(string french, string englishText)
        {
            if (string.IsNullOrWhiteSpace(french) || englishText == null) return;
            string k = Normalize(french);
            if (!exact.ContainsKey(k)) exact[k] = englishText.Trim();
            string n = Digits.Replace(k, "#");
            if (n != k && !numeric.ContainsKey(n)) numeric[n] = englishText.Trim();

            // Morceaux de messages : au moins deux mots, ou un morceau qui commence/finit par un espace ou une ponctuation.
            if (french.Length >= 4 && (Words(french) >= 2 || french != french.Trim()))
            {
                string head = french.Substring(0, Prefix);
                if (!fragments.TryGetValue(head, out List<KeyValuePair<string, string>> list)) fragments[head] = list = new List<KeyValuePair<string, string>>();
                list.Add(new KeyValuePair<string, string>(french, KeepSpaces(french, englishText.Trim())));
            }
        }

        private bool sorted;

        private void SortFragments()
        {
            if (sorted) return;
            foreach (List<KeyValuePair<string, string>> list in fragments.Values) list.Sort((a, b) => b.Key.Length.CompareTo(a.Key.Length));
            sorted = true;
        }

        /// <summary>Vrai si le texte entier est connu (ou connu a des nombres pres).</summary>
        public bool Knows(string french) => Exact(french) != null;

        /// <summary>Traduction, ou null si rien n'est connu (le texte reste tel quel).</summary>
        public string Translate(string text, bool allowFragments = true)
        {
            if (string.IsNullOrWhiteSpace(text)) return null;
            string e = Exact(text);
            if (e != null) return e == text ? null : e;
            if (!allowFragments) return null;
            if (text.IndexOf('\n') >= 0)
            {
                // Plusieurs lignes : chacune pour elle-meme.
                string[] lines = text.Split('\n');
                bool any = false;
                for (int i = 0; i < lines.Length; i++)
                {
                    string t = Translate(lines[i].TrimEnd('\r'), true);
                    if (t != null)
                    {
                        lines[i] = t + (lines[i].EndsWith("\r", StringComparison.Ordinal) ? "\r" : string.Empty);
                        any = true;
                    }
                }
                return any ? string.Join("\n", lines) : null;
            }
            string f = Fragments(text);
            return f == text ? null : f;
        }

        private string Exact(string text)
        {
            if (string.IsNullOrWhiteSpace(text)) return null;
            string k = Normalize(text);
            if (exact.TryGetValue(k, out string en)) return KeepSpaces(text, en);
            if (numeric.Count == 0 || !Digits.IsMatch(k)) return null;
            var values = new List<string>();
            string n = Digits.Replace(k, m =>
            {
                values.Add(m.Value);
                return "#";
            });
            if (!numeric.TryGetValue(n, out en)) return null;
            int i = 0, count = Digits.Matches(en).Count;
            if (count != values.Count) return count == 0 ? KeepSpaces(text, en) : null;
            return KeepSpaces(text, Digits.Replace(en, _ => values[i++]));
        }

        private string Fragments(string text)
        {
            SortFragments();
            var sb = new StringBuilder(text.Length + 16);
            bool changed = false;
            int pos = 0;
            while (pos < text.Length)
            {
                bool hit = false;
                if (pos + Prefix <= text.Length && fragments.TryGetValue(text.Substring(pos, Prefix), out List<KeyValuePair<string, string>> list))
                {
                    foreach (KeyValuePair<string, string> kv in list)
                    {
                        if (string.CompareOrdinal(text, pos, kv.Key, 0, kv.Key.Length) != 0) continue;
                        // Ne pas couper un mot : « Mur » ne remplace pas le debut de « Murs ».
                        if (char.IsLetterOrDigit(kv.Key[0]) && pos > 0 && char.IsLetterOrDigit(text[pos - 1])) continue;
                        int end = pos + kv.Key.Length;
                        if (char.IsLetterOrDigit(kv.Key[kv.Key.Length - 1]) && end < text.Length && char.IsLetterOrDigit(text[end])) continue;
                        sb.Append(kv.Value);
                        pos = end;
                        hit = changed = true;
                        break;
                    }
                }
                if (!hit)
                {
                    sb.Append(text[pos]);
                    pos++;
                }
            }
            return changed ? sb.ToString() : text;
        }

        public static string Normalize(string s) => Spaces.Replace(s.Trim(), " ");

        private static int Words(string s) => Regex.Matches(s, @"[\p{L}]{2,}").Count;

        /// <summary>Garde les espaces de debut et de fin du francais (morceaux de messages).</summary>
        private static string KeepSpaces(string french, string en)
        {
            int a = 0, b = 0;
            while (a < french.Length && char.IsWhiteSpace(french[a])) a++;
            while (b < french.Length - a && char.IsWhiteSpace(french[french.Length - 1 - b])) b++;
            return french.Substring(0, a) + en.Trim() + french.Substring(french.Length - b);
        }
    }
}

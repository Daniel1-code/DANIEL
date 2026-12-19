using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;

namespace DanCI.BOQ.Core.Pricing
{
    /// <summary>Une ligne de prix d'une mercuriale (liste officielle de prix publiee par une administration).</summary>
    public sealed class MercurialeLine
    {
        /// <summary>Feuille et numero de ligne dans le fichier d'origine (« Feuil1 / ligne 12 »).</summary>
        public string Where { get; set; }
        public string Code { get; set; }
        public string Designation { get; set; }
        public string Unit { get; set; }
        /// <summary>Dernier intertitre rencontre au-dessus de la ligne (chapitre de la mercuriale).</summary>
        public string Section { get; set; }
        /// <summary>Prix par colonne de prix (une colonne par ville, par zone ou par annee).</summary>
        public Dictionary<string, decimal> Prices { get; } = new Dictionary<string, decimal>(StringComparer.Ordinal);
    }

    /// <summary>Mercuriale lue : lignes de prix et noms des colonnes de prix.</summary>
    public sealed class MercurialeTable
    {
        public string Name { get; set; }
        public List<string> PriceColumns { get; } = new List<string>();
        public List<MercurialeLine> Lines { get; } = new List<MercurialeLine>();
        /// <summary>Remarques de lecture (feuilles ignorees, lignes illisibles).</summary>
        public List<string> Notes { get; } = new List<string>();
    }

    public enum MercurialeTargetKind
    {
        /// <summary>Article du devis : prix unitaire de l'ouvrage (onglet Prix).</summary>
        Article,
        /// <summary>Materiau du sous-detail : prix d'achat (onglet Sous-detail des prix).</summary>
        Material
    }

    /// <summary>Prix de DanCI a rapprocher : article du catalogue ou materiau du sous-detail.</summary>
    public sealed class MercurialeTarget
    {
        public MercurialeTargetKind Kind { get; set; }
        /// <summary>Code de l'article, ou nom du materiau.</summary>
        public string Key { get; set; }
        public string Designation { get; set; }
        public string Unit { get; set; }
        public decimal? CurrentPrice { get; set; }
    }

    /// <summary>Ligne de mercuriale candidate pour un prix de DanCI.</summary>
    public sealed class MercurialeCandidate
    {
        public MercurialeLine Line { get; set; }
        /// <summary>Ressemblance des designations, de 0 a 1.</summary>
        public double Score { get; set; }
        /// <summary>Nombre d'unites de DanCI dans une unite de la mercuriale (sac de 50 kg -> 50).</summary>
        public decimal Factor { get; set; } = 1m;
        /// <summary>Prix de la mercuriale ramene a l'unite de DanCI ; null si la colonne est vide sur cette ligne.</summary>
        public decimal? Price { get; set; }
        /// <summary>Explication de la conversion d'unite (vide si aucune).</summary>
        public string UnitNote { get; set; }
    }

    /// <summary>Proposition de prix pour un article ou un materiau.</summary>
    public sealed class MercurialeProposal
    {
        public MercurialeTarget Target { get; set; }
        /// <summary>Candidats du meilleur au moins bon (5 au plus).</summary>
        public List<MercurialeCandidate> Candidates { get; } = new List<MercurialeCandidate>();
        public MercurialeCandidate Best => Candidates.Count > 0 ? Candidates[0] : null;
        /// <summary>Rapprochement sur : propose coche. Sinon propose a verifier (non coche).</summary>
        public bool Confident { get; set; }
    }

    /// <summary>
    /// Lecture et rapprochement des mercuriales. Rien n'est devine sur les prix : une ligne n'est
    /// proposee que si son unite est compatible, et l'utilisateur coche ce qu'il applique.
    /// </summary>
    public static class Mercuriale
    {
        public const double ProposeThreshold = 0.45;
        public const double ConfidentThreshold = 0.75;

        private static readonly CultureInfo Inv = CultureInfo.InvariantCulture;

        // ---------------------------------------------------------------- lecture

        /// <summary>Lit une mercuriale CSV (separateur ; , ou tabulation, detecte).</summary>
        public static MercurialeTable ReadCsv(string text, string name, out string problem)
        {
            var grid = ParseCsv(text ?? string.Empty);
            return FromSheets(new[] { new KeyValuePair<string, IList<string[]>>(null, grid) }, name, out problem);
        }

        /// <summary>
        /// Construit la mercuriale a partir de grilles de texte (une par feuille). Chaque feuille doit
        /// avoir une ligne de titres avec une colonne « Désignation » (ou Libellé, Description, Produit…).
        /// </summary>
        public static MercurialeTable FromSheets(IEnumerable<KeyValuePair<string, IList<string[]>>> sheets, string name, out string problem)
        {
            problem = null;
            var table = new MercurialeTable { Name = name };
            foreach (var sheet in sheets)
            {
                ReadSheet(table, sheet.Key, sheet.Value ?? new List<string[]>());
            }
            if (table.Lines.Count == 0)
            {
                problem = "Aucune ligne de prix trouvée. La mercuriale doit avoir une ligne de titres avec une colonne « Désignation » " +
                          "(ou « Libellé », « Description », « Produit ») et au moins une colonne de prix.";
                return null;
            }
            return table;
        }

        private static void ReadSheet(MercurialeTable table, string sheet, IList<string[]> grid)
        {
            string where0 = string.IsNullOrEmpty(sheet) ? "ligne " : sheet + " / ligne ";
            int header = -1, des = -1, code = -1, unit = -1;
            for (int r = 0; r < Math.Min(grid.Count, 25) && header < 0; r++)
            {
                string[] row = grid[r];
                for (int c = 0; c < row.Length; c++)
                {
                    string h = Fold(row[c]);
                    if (des < 0 && Regex.IsMatch(h, @"\b(designation|libelle|description|intitule|produit|article|materiau|materiaux|nature|ouvrage|biens|item description)\b"))
                    {
                        des = c;
                    }
                }
                if (des < 0) continue;
                header = r;
                for (int c = 0; c < row.Length; c++)
                {
                    if (c == des) continue;
                    string h = Fold(row[c]);
                    if (unit < 0 && Regex.IsMatch(h, @"^(u|um|unit|unite|unites|unite de mesure|conditionnement|udm)$|\bunite\b|\bunit\b")) unit = c;
                    else if (code < 0 && Regex.IsMatch(h, @"^(n|no|n°|num|numero|code|ref|reference|item|poste|art)\b|\bcode\b|\bref")) code = c;
                }
            }
            if (header < 0)
            {
                if (grid.Count > 0) table.Notes.Add((sheet ?? "Fichier") + " : pas de ligne de titres avec « Désignation », feuille ignorée.");
                return;
            }

            string[] titles = grid[header];
            int width = grid.Skip(header).Select(r => r.Length).DefaultIfEmpty(0).Max();
            var data = grid.Skip(header + 1).ToList();
            // Colonnes de prix : en-tete de prix, ou au moins la moitie des lignes remplies sont des nombres.
            var priceCols = new List<int>();
            for (int c = 0; c < width; c++)
            {
                if (c == des || c == code || c == unit) continue;
                string h = c < titles.Length ? Fold(titles[c]) : string.Empty;
                if (Regex.IsMatch(h, @"\b(quantite|qte|qty|observation|remarque|note|tva|taux)\b")) continue;
                int filled = 0, numbers = 0;
                foreach (string[] row in data)
                {
                    string v = c < row.Length ? row[c] : null;
                    if (string.IsNullOrWhiteSpace(v)) continue;
                    filled++;
                    if (TryNumber(v, out decimal d) && d > 0) numbers++;
                }
                bool priceTitle = Regex.IsMatch(h, @"\b(prix|pu|p u|montant|tarif|cout|price|rate|usd|cdf|fc|xaf|xof|fcfa|eur)\b");
                if (numbers > 0 && (priceTitle || numbers * 2 >= filled)) priceCols.Add(c);
            }
            if (priceCols.Count == 0)
            {
                table.Notes.Add((sheet ?? "Fichier") + " : aucune colonne de prix reconnue, feuille ignorée.");
                return;
            }
            var colNames = new Dictionary<int, string>();
            foreach (int c in priceCols)
            {
                string t = c < titles.Length ? Clean(titles[c]) : string.Empty;
                if (t.Length == 0) t = "Colonne " + ColumnLetter(c);
                colNames[c] = t;
                if (!table.PriceColumns.Contains(t)) table.PriceColumns.Add(t);
            }

            string section = null;
            for (int i = 0; i < data.Count; i++)
            {
                string[] row = data[i];
                string d = des < row.Length ? Clean(row[des]) : string.Empty;
                if (d.Length == 0) continue;
                var line = new MercurialeLine
                {
                    Where = where0 + (header + 2 + i).ToString(Inv),
                    Designation = d,
                    Code = code >= 0 && code < row.Length ? NullIfEmpty(Clean(row[code])) : null,
                    Unit = unit >= 0 && unit < row.Length ? NullIfEmpty(Clean(row[unit])) : null
                };
                foreach (int c in priceCols)
                {
                    if (c < row.Length && TryNumber(row[c], out decimal p) && p > 0) line.Prices[colNames[c]] = p;
                }
                if (line.Prices.Count == 0)
                {
                    if (line.Unit == null) section = d; // intertitre (chapitre)
                    continue;
                }
                line.Section = section;
                table.Lines.Add(line);
            }
        }

        /// <summary>Lecture CSV : guillemets, guillemets doubles, retours a la ligne dans un champ.</summary>
        public static List<string[]> ParseCsv(string text)
        {
            if (text.Length > 0 && text[0] == '﻿') text = text.Substring(1);
            char sep = DetectSeparator(text);
            var rows = new List<string[]>();
            var row = new List<string>();
            var cell = new StringBuilder();
            bool quoted = false;
            for (int i = 0; i < text.Length; i++)
            {
                char ch = text[i];
                if (quoted)
                {
                    if (ch == '"')
                    {
                        if (i + 1 < text.Length && text[i + 1] == '"') { cell.Append('"'); i++; }
                        else quoted = false;
                    }
                    else cell.Append(ch);
                }
                else if (ch == '"' && cell.Length == 0) quoted = true;
                else if (ch == sep) { row.Add(cell.ToString()); cell.Clear(); }
                else if (ch == '\r') { }
                else if (ch == '\n') { row.Add(cell.ToString()); cell.Clear(); rows.Add(row.ToArray()); row.Clear(); }
                else cell.Append(ch);
            }
            if (cell.Length > 0 || row.Count > 0) { row.Add(cell.ToString()); rows.Add(row.ToArray()); }
            return rows;
        }

        private static char DetectSeparator(string text)
        {
            int semi = 0, comma = 0, tab = 0, lines = 0;
            bool q = false;
            foreach (char ch in text)
            {
                if (ch == '"') q = !q;
                if (q) continue;
                if (ch == ';') semi++;
                else if (ch == ',') comma++;
                else if (ch == '\t') tab++;
                else if (ch == '\n' && ++lines >= 30) break;
            }
            if (tab > semi && tab > 0) return '\t';
            if (semi > 0) return ';';
            return comma > 0 ? ',' : ';';
        }

        /// <summary>
        /// Nombre ecrit a la francaise ou a l'anglaise : « 12 500,50 », « 12.500 », « 1,250,000 », « $ 12.5 », « 4 500 FC ».
        /// Une seule virgule = decimales ; un seul point suivi d'exactement 3 chiffres = milliers.
        /// </summary>
        public static bool TryNumber(string text, out decimal value)
        {
            value = 0;
            if (string.IsNullOrWhiteSpace(text)) return false;
            string s = Regex.Replace(text.Trim(), @"[\s  ']", string.Empty);
            s = Regex.Replace(s, @"^[^\d\-\.,]+|[^\d\.,]+$", string.Empty); // devise avant ou apres
            if (!Regex.IsMatch(s, @"^-?[\d\.,]+$") || !Regex.IsMatch(s, @"\d")) return false;
            int commas = s.Count(ch => ch == ','), dots = s.Count(ch => ch == '.');
            if (commas > 0 && dots > 0)
            {
                bool commaDecimal = s.LastIndexOf(',') > s.LastIndexOf('.');
                s = commaDecimal ? s.Replace(".", string.Empty).Replace(',', '.') : s.Replace(",", string.Empty);
            }
            else if (commas > 1) s = s.Replace(",", string.Empty);
            else if (commas == 1) s = s.Replace(',', '.');
            else if (dots > 1) s = s.Replace(".", string.Empty);
            else if (dots == 1 && Regex.IsMatch(s, @"^-?\d{1,3}\.\d{3}$")) s = s.Replace(".", string.Empty);
            return decimal.TryParse(s, NumberStyles.Number, Inv, out value);
        }

        // ---------------------------------------------------------------- unites

        /// <summary>Unite de base (m, m2, m3, kg, l, u, ens, ff) et nombre d'unites de base dans l'unite lue.</summary>
        public static bool TryUnit(string raw, out string baseUnit, out decimal factor)
        {
            baseUnit = null; factor = 1m;
            if (string.IsNullOrWhiteSpace(raw)) return false;
            string u = Fold(raw).Replace("²", "2").Replace("³", "3").Replace(".", string.Empty).Trim();
            Match pack = Regex.Match(u, @"^(?:le |la |l |un |une |1 )?(?:sac|sacs|bidon|fut|paquet|rouleau|seau|carton|bouteille|boite|botte|bag|drum|tin|pot)\s*(?:de|d|of)?\s*(\d+(?:[,.]\d+)?)\s*(kg|kgs|kilos?|l|litres?|liters?|t|tonnes?)\b");
            if (pack.Success)
            {
                decimal n = decimal.Parse(pack.Groups[1].Value.Replace(',', '.'), Inv);
                string pu = pack.Groups[2].Value;
                if (pu.StartsWith("k")) { baseUnit = "kg"; factor = n; }
                else if (pu.StartsWith("t")) { baseUnit = "kg"; factor = n * 1000m; }
                else { baseUnit = "l"; factor = n; }
                return n > 0;
            }
            u = Regex.Replace(u, @"^(le |la |l |par |per |the |un |une |1 )", string.Empty).Trim();
            switch (u)
            {
                case "m": case "ml": case "mlin": case "metre": case "metres": case "metre lineaire": case "metres lineaires": case "lm": case "rm":
                    baseUnit = "m"; return true;
                case "m2": case "metre carre": case "metres carres": case "sqm": case "sq m":
                    baseUnit = "m2"; return true;
                case "m3": case "mc": case "metre cube": case "metres cubes": case "cum": case "cu m":
                    baseUnit = "m3"; return true;
                case "kg": case "kgs": case "kilo": case "kilos": case "kilogramme": case "kilogrammes":
                    baseUnit = "kg"; return true;
                case "t": case "tonne": case "tonnes": case "tn": case "ton":
                    baseUnit = "kg"; factor = 1000m; return true;
                case "l": case "lt": case "litre": case "litres": case "liter":
                    baseUnit = "l"; return true;
                case "u": case "un": case "unite": case "unites": case "piece": case "pieces": case "pce": case "pc": case "pcs": case "nombre": case "nb": case "no": case "nr": case "each": case "ea":
                    baseUnit = "u"; return true;
                case "ens": case "ensemble": case "jeu": case "set": case "kit":
                    baseUnit = "ens"; return true;
                case "ff": case "forfait": case "fft": case "ls": case "lump sum": case "global":
                    baseUnit = "ff"; return true;
            }
            return false;
        }

        /// <summary>Conversion de l'unite de la mercuriale vers celle de DanCI : facteur, ou faux si incompatibles.</summary>
        public static bool Convert(string fromMercuriale, string toDanci, out decimal factor, out string note)
        {
            factor = 1m; note = null;
            if (!TryUnit(fromMercuriale, out string a, out decimal fa) || !TryUnit(toDanci, out string b, out decimal fb)) return false;
            if (a != b)
            {
                // Un ensemble et une unite se valent (bloc-porte, quincaillerie) ; rien d'autre.
                bool each = (a == "u" || a == "ens") && (b == "u" || b == "ens");
                if (!each) return false;
            }
            factor = fa / fb;
            if (factor != 1m)
            {
                note = "prix « " + fromMercuriale.Trim() + " » ÷ " + factor.ToString("0.###", CultureInfo.GetCultureInfo("fr-FR")) + " = prix par " + toDanci;
            }
            return true;
        }

        // ---------------------------------------------------------------- rapprochement

        /// <summary>Rapproche chaque prix de DanCI des lignes de la mercuriale, pour la colonne de prix choisie.</summary>
        public static List<MercurialeProposal> Match(MercurialeTable table, string priceColumn, IEnumerable<MercurialeTarget> targets)
        {
            var result = new List<MercurialeProposal>();
            if (table == null) return result;
            var prepared = table.Lines.Select(l => new { Line = l, Tokens = Tokens(l.Designation), Code = Fold(l.Code ?? string.Empty) }).ToList();
            foreach (MercurialeTarget t in targets ?? Enumerable.Empty<MercurialeTarget>())
            {
                var p = new MercurialeProposal { Target = t };
                HashSet<string> tt = Tokens(t.Designation);
                string key = Fold(t.Key ?? string.Empty);
                var all = new List<MercurialeCandidate>();
                foreach (var l in prepared)
                {
                    decimal factor = 1m; string note = null;
                    bool unitKnown = l.Line.Unit != null;
                    if (unitKnown && !Convert(l.Line.Unit, t.Unit, out factor, out note)) continue;
                    double score = t.Kind == MercurialeTargetKind.Article && key.Length > 0 && l.Code == key
                        ? 1.0
                        : Similarity(tt, l.Tokens);
                    if (!unitKnown)
                    {
                        score -= 0.15;
                        note = "unité absente de la mercuriale : à vérifier";
                    }
                    if (score < ProposeThreshold) continue;
                    decimal? price = null;
                    if (priceColumn != null && l.Line.Prices.TryGetValue(priceColumn, out decimal raw) && factor > 0) price = raw / factor;
                    all.Add(new MercurialeCandidate { Line = l.Line, Score = Math.Round(Math.Min(score, 1.0), 3), Factor = factor, Price = price, UnitNote = note });
                }
                p.Candidates.AddRange(all.OrderByDescending(c => c.Score).ThenByDescending(c => c.Price.HasValue).Take(5));
                MercurialeCandidate best = p.Best;
                double second = p.Candidates.Count > 1 ? p.Candidates[1].Score : 0;
                p.Confident = best != null && best.Price.HasValue && best.Score >= ConfidentThreshold &&
                              (best.Score - second >= 0.1 || best.Score >= 0.999) && best.Line.Unit != null;
                result.Add(p);
            }
            return result;
        }

        /// <summary>Ressemblance de deux designations : part des mots de DanCI retrouves (60 %) et de ceux de la mercuriale (40 %).</summary>
        public static double Similarity(HashSet<string> danci, HashSet<string> mercuriale)
        {
            if (danci.Count == 0 || mercuriale.Count == 0) return 0;
            int a = danci.Count(t => Contains(mercuriale, t));
            int b = mercuriale.Count(t => Contains(danci, t));
            return 0.6 * a / danci.Count + 0.4 * b / mercuriale.Count;
        }

        private static bool Contains(HashSet<string> set, string token)
        {
            if (set.Contains(token)) return true;
            if (token.Length < 5 || char.IsDigit(token[0])) return false;
            return set.Any(s => s.Length >= 5 && !char.IsDigit(s[0]) && (s.StartsWith(token, StringComparison.Ordinal) || token.StartsWith(s, StringComparison.Ordinal)));
        }

        private static readonly HashSet<string> Stop = new HashSet<string>(StringComparer.Ordinal)
        {
            "de", "du", "des", "la", "le", "les", "l", "d", "en", "et", "a", "au", "aux", "pour", "par", "sur", "avec",
            "y", "compris", "yc", "ou", "un", "une", "dans", "the", "of", "and", "for", "with", "type", "fourniture",
            "pose", "mise", "oeuvre", "f", "p", "fp", "prix", "unitaire", "ml", "m2", "m3", "kg", "u", "ff", "ens"
        };

        private static readonly Dictionary<string, string> Synonyms = new Dictionary<string, string>(StringComparer.Ordinal)
        {
            { "parpaing", "bloc" }, { "parpaings", "bloc" }, { "agglo", "bloc" }, { "agglos", "bloc" }, { "agglomere", "bloc" }, { "agglomeres", "bloc" },
            { "blocs", "bloc" }, { "moellon", "bloc" },
            { "fer", "acier" }, { "fers", "acier" }, { "armature", "acier" }, { "armatures", "acier" }, { "rond", "acier" }, { "tor", "ha" },
            { "carreau", "carrelage" }, { "carreaux", "carrelage" }, { "faience", "carrelage" },
            { "cpa", "ciment" }, { "cpj", "ciment" }, { "cem", "ciment" },
            { "gravillon", "gravier" }, { "gravillons", "gravier" }, { "concasse", "gravier" }, { "caillasse", "gravier" },
            { "tole", "toles" }, { "bac", "toles" },
            { "contreplaque", "coffrage" }, { "planche", "coffrage" }, { "planches", "coffrage" }, { "madrier", "coffrage" }, { "madriers", "coffrage" }
        };

        /// <summary>Mots significatifs d'une designation, sans accents, au singulier, avec quelques synonymes du batiment.</summary>
        public static HashSet<string> Tokens(string text)
        {
            var set = new HashSet<string>(StringComparer.Ordinal);
            string f = Fold(text ?? string.Empty).Replace("×", "x");
            f = Regex.Replace(f, @"(\d)\s*x\s*(\d)", "$1x$2");
            foreach (Match m in Regex.Matches(f, @"[a-z0-9]+(?:x[0-9]+)*"))
            {
                string w = m.Value;
                if (Stop.Contains(w)) continue;
                if (Synonyms.TryGetValue(w, out string syn)) w = syn;
                else if (w.Length > 3 && !char.IsDigit(w[0]) && (w.EndsWith("s") || w.EndsWith("x"))) w = w.Substring(0, w.Length - 1);
                if (Synonyms.TryGetValue(w, out syn)) w = syn;
                set.Add(w);
            }
            // « Bloc de ciment » (nom DanCI) = parpaing, agglo : le ciment n'est pas un mot distinctif ici.
            if (set.Contains("bloc")) set.Remove("ciment");
            return set;
        }

        /// <summary>Minuscules sans accents ni ligatures (œ -> oe).</summary>
        public static string Fold(string s)
        {
            if (string.IsNullOrEmpty(s)) return string.Empty;
            string d = s.ToLowerInvariant().Replace("œ", "oe").Replace("æ", "ae").Normalize(NormalizationForm.FormD);
            var sb = new StringBuilder(d.Length);
            foreach (char c in d)
            {
                if (CharUnicodeInfo.GetUnicodeCategory(c) != UnicodeCategory.NonSpacingMark) sb.Append(c);
            }
            return Regex.Replace(sb.ToString(), @"\s+", " ").Trim();
        }

        private static string Clean(string s) => s == null ? string.Empty : Regex.Replace(s, @"\s+", " ").Trim();

        private static string NullIfEmpty(string s) => string.IsNullOrEmpty(s) ? null : s;

        private static string ColumnLetter(int c)
        {
            string s = string.Empty;
            for (c++; c > 0; c = (c - 1) / 26) s = (char)('A' + (c - 1) % 26) + s;
            return s;
        }

        /// <summary>Texte de la source enregistree avec le prix : « Mercuriale X — colonne — ligne (désignation) ».</summary>
        public static string SourceText(MercurialeTable table, string column, MercurialeCandidate c) =>
            "Mercuriale « " + table?.Name + " »" + (string.IsNullOrEmpty(column) ? string.Empty : ", " + column) + ", " + c.Line.Where +
            (c.Line.Code != null ? " (" + c.Line.Code + ")" : string.Empty) + " : " + c.Line.Designation +
            (c.UnitNote != null && c.Factor != 1m ? " — " + c.UnitNote : string.Empty);
    }
}

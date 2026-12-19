using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;

namespace DanCI.BOQ.Core.Ifc
{
    /// <summary>Reference a une autre entite (#123).</summary>
    public readonly struct IfcRef
    {
        public IfcRef(int id) { Id = id; }
        public int Id { get; }
        public override string ToString() => "#" + Id;
    }

    /// <summary>Valeur typee : IFCLABEL('x'), IFCLENGTHMEASURE(2.5)...</summary>
    public sealed class IfcTyped
    {
        public string Type { get; set; }
        public object Value { get; set; }
    }

    /// <summary>Enumeration ou booleen : .T., .ELEMENT., .MILLI.</summary>
    public sealed class IfcEnum
    {
        public IfcEnum(string v) { Value = v; }
        public string Value { get; }
        public override string ToString() => Value;
    }

    /// <summary>Une entite du fichier : #id=TYPE(arguments).</summary>
    public sealed class IfcEntity
    {
        public int Id { get; set; }
        public string Type { get; set; }
        public List<object> Args { get; set; } = new List<object>();

        public object Arg(int i) => i < Args.Count ? Args[i] : null;
        public string Str(int i) => IfcStepReader.AsString(Arg(i));
        public IfcRef? Ref(int i) => Arg(i) is IfcRef r ? r : (IfcRef?)null;
        public List<object> List(int i) => Arg(i) as List<object> ?? new List<object>();
        public double? Num(int i) => IfcStepReader.AsNumber(Arg(i));
        public string Enum(int i) => (Arg(i) as IfcEnum)?.Value;
    }

    /// <summary>
    /// Lecteur de fichiers IFC au format STEP (ISO 10303-21) : IFC2x3 et IFC4. Lit toutes les entites
    /// de la section DATA (references, chaines avec echappements \X2\, nombres, enumerations, listes,
    /// valeurs typees). Ne calcule aucune geometrie : DanCI utilise les quantites de base exportees.
    /// </summary>
    public sealed class IfcStepReader
    {
        public Dictionary<int, IfcEntity> Entities { get; } = new Dictionary<int, IfcEntity>();
        public string Schema { get; private set; } = string.Empty;
        public string FileName { get; private set; } = string.Empty;

        public static IfcStepReader Load(string path)
        {
            using (var r = new StreamReader(path, Encoding.UTF8, true))
            {
                var reader = new IfcStepReader();
                reader.Parse(r.ReadToEnd());
                return reader;
            }
        }

        public static IfcStepReader FromText(string text)
        {
            var reader = new IfcStepReader();
            reader.Parse(text);
            return reader;
        }

        public IEnumerable<IfcEntity> OfType(params string[] types)
        {
            var set = new HashSet<string>(types, StringComparer.OrdinalIgnoreCase);
            foreach (IfcEntity e in Entities.Values) if (set.Contains(e.Type)) yield return e;
        }

        public IfcEntity Get(IfcRef? r) => r.HasValue && Entities.TryGetValue(r.Value.Id, out IfcEntity e) ? e : null;
        public IfcEntity Get(object o) => o is IfcRef r && Entities.TryGetValue(r.Id, out IfcEntity e) ? e : null;

        private void Parse(string text)
        {
            int i = 0, n = text.Length;
            // En-tete : schema et nom de fichier.
            int header = text.IndexOf("FILE_SCHEMA", StringComparison.OrdinalIgnoreCase);
            if (header >= 0)
            {
                int q1 = text.IndexOf('\'', header), q2 = q1 >= 0 ? text.IndexOf('\'', q1 + 1) : -1;
                if (q1 >= 0 && q2 > q1) Schema = text.Substring(q1 + 1, q2 - q1 - 1);
            }
            int fn = text.IndexOf("FILE_NAME", StringComparison.OrdinalIgnoreCase);
            if (fn >= 0)
            {
                int q1 = text.IndexOf('\'', fn), q2 = q1 >= 0 ? text.IndexOf('\'', q1 + 1) : -1;
                if (q1 >= 0 && q2 > q1) FileName = Decode(text.Substring(q1 + 1, q2 - q1 - 1));
            }
            int data = text.IndexOf("DATA;", StringComparison.OrdinalIgnoreCase);
            i = data < 0 ? 0 : data + 5;
            while (i < n)
            {
                SkipSpaceAndComments(text, ref i);
                if (i >= n) break;
                if (text[i] != '#')
                {
                    if (string.Compare(text, i, "ENDSEC", 0, 6, StringComparison.OrdinalIgnoreCase) == 0) break;
                    i++;
                    continue;
                }
                i++;
                int id = ReadInt(text, ref i);
                SkipSpaceAndComments(text, ref i);
                if (i >= n || text[i] != '=') { SkipToSemicolon(text, ref i); continue; }
                i++;
                SkipSpaceAndComments(text, ref i);
                int start = i;
                while (i < n && (char.IsLetterOrDigit(text[i]) || text[i] == '_')) i++;
                string type = text.Substring(start, i - start).ToUpperInvariant();
                SkipSpaceAndComments(text, ref i);
                var e = new IfcEntity { Id = id, Type = type };
                if (i < n && text[i] == '(') e.Args = ReadList(text, ref i);
                SkipToSemicolon(text, ref i);
                Entities[id] = e;
            }
        }

        private static void SkipSpaceAndComments(string t, ref int i)
        {
            while (i < t.Length)
            {
                if (char.IsWhiteSpace(t[i])) { i++; continue; }
                if (t[i] == '/' && i + 1 < t.Length && t[i + 1] == '*')
                {
                    int end = t.IndexOf("*/", i + 2, StringComparison.Ordinal);
                    i = end < 0 ? t.Length : end + 2;
                    continue;
                }
                break;
            }
        }

        private static void SkipToSemicolon(string t, ref int i)
        {
            bool inString = false;
            while (i < t.Length)
            {
                char c = t[i++];
                if (c == '\'') { if (inString && i < t.Length && t[i] == '\'') { i++; continue; } inString = !inString; }
                else if (c == ';' && !inString) return;
            }
        }

        private static int ReadInt(string t, ref int i)
        {
            int start = i;
            while (i < t.Length && char.IsDigit(t[i])) i++;
            return int.Parse(t.Substring(start, i - start), CultureInfo.InvariantCulture);
        }

        private static List<object> ReadList(string t, ref int i)
        {
            var list = new List<object>();
            i++; // (
            while (i < t.Length)
            {
                SkipSpaceAndComments(t, ref i);
                if (i >= t.Length) break;
                char c = t[i];
                if (c == ')') { i++; break; }
                if (c == ',') { i++; continue; }
                list.Add(ReadValue(t, ref i));
            }
            return list;
        }

        private static object ReadValue(string t, ref int i)
        {
            char c = t[i];
            if (c == '$' || c == '*') { i++; return null; }
            if (c == '#') { i++; return new IfcRef(ReadInt(t, ref i)); }
            if (c == '(') return ReadList(t, ref i);
            if (c == '\'')
            {
                var sb = new StringBuilder();
                i++;
                while (i < t.Length)
                {
                    if (t[i] == '\'')
                    {
                        if (i + 1 < t.Length && t[i + 1] == '\'') { sb.Append('\''); i += 2; continue; }
                        i++;
                        break;
                    }
                    sb.Append(t[i++]);
                }
                return Decode(sb.ToString());
            }
            if (c == '.')
            {
                int end = t.IndexOf('.', i + 1);
                string v = t.Substring(i + 1, end - i - 1);
                i = end + 1;
                return new IfcEnum(v);
            }
            if (c == '"')
            {
                int end = t.IndexOf('"', i + 1);
                string v = t.Substring(i + 1, end - i - 1);
                i = end + 1;
                return v;
            }
            if (char.IsLetter(c))
            {
                int start = i;
                while (i < t.Length && (char.IsLetterOrDigit(t[i]) || t[i] == '_')) i++;
                string type = t.Substring(start, i - start).ToUpperInvariant();
                SkipSpaceAndComments(t, ref i);
                List<object> inner = i < t.Length && t[i] == '(' ? ReadList(t, ref i) : new List<object>();
                return new IfcTyped { Type = type, Value = inner.Count == 1 ? inner[0] : inner };
            }
            // Nombre.
            int s = i;
            while (i < t.Length && "+-0123456789.Ee".IndexOf(t[i]) >= 0) i++;
            string num = t.Substring(s, i - s);
            if (num.Length == 0) { i++; return null; }
            return double.TryParse(num, NumberStyles.Float, CultureInfo.InvariantCulture, out double d) ? (object)d : num;
        }

        /// <summary>Decode les echappements STEP : \X2\00E9\X0\ (UTF-16), \X\E9 (8 bits), \S\c (ISO 8859 + 128).</summary>
        public static string Decode(string s)
        {
            if (string.IsNullOrEmpty(s) || s.IndexOf('\\') < 0) return s;
            var sb = new StringBuilder();
            for (int i = 0; i < s.Length; i++)
            {
                if (s[i] == '\\' && i + 3 < s.Length && s[i + 1] == 'X' && s[i + 2] == '2' && s[i + 3] == '\\')
                {
                    int j = i + 4;
                    int end = s.IndexOf("\\X0\\", j, StringComparison.Ordinal);
                    if (end < 0) end = s.Length;
                    for (; j + 4 <= end; j += 4)
                        sb.Append((char)int.Parse(s.Substring(j, 4), NumberStyles.HexNumber, CultureInfo.InvariantCulture));
                    i = end + 3;
                    continue;
                }
                if (s[i] == '\\' && i + 4 < s.Length && s[i + 1] == 'X' && s[i + 2] == '\\')
                {
                    sb.Append((char)int.Parse(s.Substring(i + 3, 2), NumberStyles.HexNumber, CultureInfo.InvariantCulture));
                    i += 4;
                    continue;
                }
                if (s[i] == '\\' && i + 3 < s.Length && s[i + 1] == 'S' && s[i + 2] == '\\')
                {
                    sb.Append((char)(s[i + 3] + 128));
                    i += 3;
                    continue;
                }
                if (s[i] == '\\' && i + 1 < s.Length && s[i + 1] == '\\') { sb.Append('\\'); i++; continue; }
                sb.Append(s[i]);
            }
            return sb.ToString();
        }

        public static string AsString(object o)
        {
            if (o is string s) return s;
            if (o is IfcTyped t) return AsString(t.Value);
            if (o is IfcEnum e) return e.Value;
            if (o is double d) return d.ToString(CultureInfo.InvariantCulture);
            return null;
        }

        public static double? AsNumber(object o)
        {
            if (o is double d) return d;
            if (o is IfcTyped t) return AsNumber(t.Value);
            return null;
        }
    }
}

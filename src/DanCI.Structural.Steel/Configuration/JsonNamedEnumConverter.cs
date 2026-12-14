using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace DanCI.Structural.Steel.Configuration
{
    /// <summary>Nom JSON d'une valeur d'enumeration.</summary>
    [AttributeUsage(AttributeTargets.Field)]
    public sealed class JsonNameAttribute : Attribute
    {
        public string Name { get; }

        public JsonNameAttribute(string name)
        {
            Name = name;
        }
    }

    /// <summary>
    /// Ecrit et lit une enumeration sous le nom declare par <see cref="JsonNameAttribute"/>.
    /// <para>
    /// System.Text.Json 8 n'offre pas de nom par valeur (l'attribut equivalent arrive avec
    /// .NET 9). On n'embarque pas une autre version de System.Text.Json dans Revit, qui
    /// charge deja la sienne : ce convertisseur de quarante lignes evite le conflit.
    /// </para>
    /// <para>La lecture ignore la casse ; une valeur inconnue est refusee avec la liste des valeurs admises.</para>
    /// </summary>
    public sealed class JsonNamedEnumConverter<TEnum> : JsonConverter<TEnum> where TEnum : struct, Enum
    {
        private static readonly Dictionary<TEnum, string> ToName = BuildNames();

        private static Dictionary<TEnum, string> BuildNames()
        {
            var names = new Dictionary<TEnum, string>();
            foreach (FieldInfo field in typeof(TEnum).GetFields(BindingFlags.Public | BindingFlags.Static))
            {
                var attribute = field.GetCustomAttribute<JsonNameAttribute>();
                names[(TEnum)field.GetValue(null)] = attribute != null ? attribute.Name : field.Name;
            }
            return names;
        }

        /// <summary>Les valeurs admises, dans l'ordre de declaration.</summary>
        public static IReadOnlyList<string> AllowedNames
        {
            get { return ToName.Values.ToList(); }
        }

        public static string NameOf(TEnum value)
        {
            return ToName[value];
        }

        public override TEnum Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
        {
            if (reader.TokenType != JsonTokenType.String)
                throw new JsonException("Valeur texte attendue parmi : " + string.Join(", ", AllowedNames) + ".");

            string text = reader.GetString();
            foreach (KeyValuePair<TEnum, string> pair in ToName)
            {
                if (string.Equals(pair.Value, text, StringComparison.OrdinalIgnoreCase)) return pair.Key;
            }
            throw new JsonException("Valeur \"" + text + "\" inconnue. Valeurs admises : " +
                                    string.Join(", ", AllowedNames) + ".");
        }

        public override void Write(Utf8JsonWriter writer, TEnum value, JsonSerializerOptions options)
        {
            writer.WriteStringValue(ToName[value]);
        }
    }
}

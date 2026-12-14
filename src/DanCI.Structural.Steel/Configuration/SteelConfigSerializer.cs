using System;
using System.IO;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace DanCI.Structural.Steel.Configuration
{
    public enum MessageSeverity
    {
        Info,
        Warning,
        Error
    }

    /// <summary>Message de lecture ou de validation, rattache a un chemin JSON.</summary>
    public sealed class ConfigMessage
    {
        public MessageSeverity Severity { get; }

        /// <summary>Chemin JSON du champ concerne, par exemple "project.span". Vide si global.</summary>
        public string Path { get; }

        public string Text { get; }

        public ConfigMessage(MessageSeverity severity, string path, string text)
        {
            Severity = severity;
            Path = path ?? string.Empty;
            Text = text;
        }

        public override string ToString()
        {
            string prefix = Severity == MessageSeverity.Error ? "ERREUR"
                : Severity == MessageSeverity.Warning ? "AVERTISSEMENT" : "INFO";
            return Path.Length == 0 ? prefix + " : " + Text : prefix + " [" + Path + "] : " + Text;
        }
    }

    /// <summary>Resultat d'une lecture : la configuration, ou l'erreur qui l'a empechee.</summary>
    public sealed class ConfigReadResult
    {
        public SteelProjectConfig Config { get; }

        public ConfigMessage Error { get; }

        public bool Success
        {
            get { return Config != null; }
        }

        private ConfigReadResult(SteelProjectConfig config, ConfigMessage error)
        {
            Config = config;
            Error = error;
        }

        public static ConfigReadResult Ok(SteelProjectConfig config)
        {
            return new ConfigReadResult(config, null);
        }

        public static ConfigReadResult Failed(ConfigMessage error)
        {
            return new ConfigReadResult(null, error);
        }
    }

    /// <summary>
    /// Lecture et ecriture du JSON de configuration.
    /// <para>
    /// Une cle inconnue est une <b>erreur</b>, pas un detail : "bay_spacnig" mal orthographie
    /// serait sinon ignore en silence, et la charpente generee avec l'entraxe par defaut.
    /// </para>
    /// </summary>
    public static class SteelConfigSerializer
    {
        private static readonly JsonSerializerOptions Options = CreateOptions();

        private static JsonSerializerOptions CreateOptions()
        {
            return new JsonSerializerOptions
            {
                PropertyNamingPolicy = JsonNamingPolicy.SnakeCaseLower,
                UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow,
                DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
                ReadCommentHandling = JsonCommentHandling.Skip,
                AllowTrailingCommas = true,
                WriteIndented = true
            };
        }

        public static string Serialize(SteelProjectConfig config)
        {
            if (config == null) throw new ArgumentNullException(nameof(config));
            return JsonSerializer.Serialize(config, Options);
        }

        public static ConfigReadResult Deserialize(string json)
        {
            if (string.IsNullOrWhiteSpace(json))
                return ConfigReadResult.Failed(new ConfigMessage(MessageSeverity.Error, "", "Le fichier JSON est vide."));

            try
            {
                SteelProjectConfig config = JsonSerializer.Deserialize<SteelProjectConfig>(json, Options);
                if (config == null)
                    return ConfigReadResult.Failed(new ConfigMessage(MessageSeverity.Error, "", "Le JSON ne contient aucun objet."));

                // Une section absente du fichier garde ses valeurs par defaut ; une section
                // ecrite "null" est traitee de meme plutot que de faire planter le moteur.
                if (config.Project == null) config.Project = new ProjectSection();
                if (config.Structure == null) config.Structure = new StructureSection();
                if (config.Components == null) config.Components = new ComponentsSection();
                if (config.Purlins == null) config.Purlins = new PurlinSection();
                if (config.SideGirts == null) config.SideGirts = new SideGirtSection();
                if (config.Bracing == null) config.Bracing = new BracingSection();
                return ConfigReadResult.Ok(config);
            }
            catch (JsonException ex)
            {
                string path = string.IsNullOrEmpty(ex.Path) ? "" : ex.Path.TrimStart('$', '.');
                return ConfigReadResult.Failed(new ConfigMessage(MessageSeverity.Error, path, Describe(ex)));
            }
        }

        public static ConfigReadResult Load(string filePath)
        {
            if (!File.Exists(filePath))
                return ConfigReadResult.Failed(new ConfigMessage(MessageSeverity.Error, "", "Fichier introuvable : " + filePath));
            return Deserialize(File.ReadAllText(filePath, Encoding.UTF8));
        }

        public static void Save(SteelProjectConfig config, string filePath)
        {
            File.WriteAllText(filePath, Serialize(config), new UTF8Encoding(false));
        }

        private static string Describe(JsonException ex)
        {
            string message = ex.Message ?? "JSON invalide.";
            // Le message .NET d'une cle inconnue est en anglais et cite le type C# : on le traduit.
            if (message.Contains("could not be mapped"))
            {
                int start = message.IndexOf('\'');
                int end = start >= 0 ? message.IndexOf('\'', start + 1) : -1;
                string key = start >= 0 && end > start ? message.Substring(start + 1, end - start - 1) : "?";
                return "Cle inconnue \"" + key + "\" : verifier l'orthographe.";
            }
            if (ex.LineNumber.HasValue)
                return message + " (ligne " + (ex.LineNumber.Value + 1) + ")";
            return message;
        }
    }
}

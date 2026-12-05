using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;

namespace DanCI.Studio.Common
{
    /// <summary>Lecture et ecriture des fichiers JSON du Studio (modifiables a la main : commentaires et virgules finales acceptes).</summary>
    public static class StudioJson
    {
        public static readonly JsonSerializerOptions Options = new JsonSerializerOptions
        {
            WriteIndented = true,
            ReadCommentHandling = JsonCommentHandling.Skip,
            AllowTrailingCommas = true,
            PropertyNameCaseInsensitive = true,
            Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping
        };

        /// <summary>Lit un fichier ; absent ou illisible : null et un message clair (fichier et ligne) dans problems.</summary>
        public static T Read<T>(string path, List<string> problems) where T : class
        {
            if (string.IsNullOrWhiteSpace(path) || !File.Exists(path))
            {
                problems?.Add("Fichier introuvable : " + path);
                return null;
            }
            try
            {
                return JsonSerializer.Deserialize<T>(File.ReadAllText(path), Options);
            }
            catch (JsonException ex)
            {
                problems?.Add("Fichier illisible : " + Path.GetFileName(path) + (ex.LineNumber.HasValue ? ", ligne " + (ex.LineNumber + 1) : string.Empty) + " — " + ex.Message);
                return null;
            }
            catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException)
            {
                problems?.Add("Lecture impossible : " + path + " — " + ex.Message);
                return null;
            }
        }

        /// <summary>Ecriture atomique (fichier temporaire puis remplacement).</summary>
        public static void Write<T>(string path, T value)
        {
            Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(path)));
            string temp = path + ".tmp";
            File.WriteAllText(temp, JsonSerializer.Serialize(value, Options), new UTF8Encoding(false));
            if (File.Exists(path)) File.Replace(temp, path, null);
            else File.Move(temp, path);
        }
    }
}

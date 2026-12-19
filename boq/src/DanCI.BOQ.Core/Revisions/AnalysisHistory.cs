using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using DanCI.BOQ.Core.Configuration;
using DanCI.BOQ.Core.Model;

namespace DanCI.BOQ.Core.Revisions
{
    /// <summary>Une analyse memorisee : son perimetre (modele entier, vue, selection...) et son devis.</summary>
    public sealed class AnalysisRecord
    {
        [JsonPropertyName("perimetre")] public string Scope { get; set; }
        [JsonPropertyName("devis")] public BoqSnapshot Snapshot { get; set; }
    }

    /// <summary>Fichier « &lt;projet&gt;_DanCI_analyses.json » : les dernieres analyses DIFFERENTES du projet.</summary>
    public sealed class AnalysisHistoryFile
    {
        [JsonPropertyName("schemaVersion")] public int SchemaVersion { get; set; } = 1;
        [JsonPropertyName("analyses")] public List<AnalysisRecord> Analyses { get; set; } = new List<AnalysisRecord>();
    }

    /// <summary>
    /// « CE QUI A CHANGE » (0.122.0) : chaque analyse de la maquette est comparee a la precedente analyse
    /// du MEME perimetre qui donnait un devis different. Une analyse identique a la derniere n'est pas
    /// rememorisee (relancer l'analyse ne fait pas disparaitre les changements). Le fichier est a cote
    /// du fichier projet ; il ne touche jamais la maquette. Les 20 dernieres analyses differentes sont gardees.
    /// </summary>
    public static class AnalysisHistory
    {
        public const int MaxRecords = 20;
        public const string Suffix = "_DanCI_analyses.json";

        public static string PathFor(string projectFilePath)
        {
            string stem = Path.GetFileName(projectFilePath ?? "projet");
            if (stem.EndsWith(ProjectFile.Extension, StringComparison.OrdinalIgnoreCase)) stem = stem.Substring(0, stem.Length - ProjectFile.Extension.Length);
            return Path.Combine(Path.GetDirectoryName(projectFilePath ?? string.Empty) ?? string.Empty, stem + Suffix);
        }

        /// <summary>Fichier absent : historique vide. Fichier illisible : historique vide et un message.</summary>
        public static AnalysisHistoryFile Load(string path, List<BoqIssue> issues)
        {
            if (string.IsNullOrEmpty(path) || !File.Exists(path)) return new AnalysisHistoryFile();
            AnalysisHistoryFile f = ConfigurationLoader.ReadText<AnalysisHistoryFile>(File.ReadAllText(path), Path.GetFileName(path), issues);
            if (f?.Analyses == null) return new AnalysisHistoryFile();
            f.Analyses.RemoveAll(a => a?.Snapshot == null);
            return f;
        }

        public static void Save(string path, AnalysisHistoryFile file)
        {
            Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(path)));
            string temp = path + ".tmp";
            File.WriteAllText(temp, JsonSerializer.Serialize(file, BoqJson.Options), new UTF8Encoding(false));
            if (File.Exists(path)) File.Replace(temp, path, null);
            else File.Move(temp, path);
        }

        /// <summary>Vrai si les deux devis different (une ligne, un total ou le metre).</summary>
        public static bool Differs(RevisionComparison c) =>
            c.Lines.Any(l => l.Kind != ChangeKind.Unchanged) || c.A.TotalIncludingVat != c.B.TotalIncludingVat ||
            c.A.Currency != c.B.Currency || !string.Equals(c.A.Fingerprint, c.B.Fingerprint, StringComparison.Ordinal);

        /// <summary>
        /// Memorise l'analyse courante (si elle differe de la derniere du meme perimetre) et renvoie la
        /// comparaison avec la plus recente analyse differente du meme perimetre. Premiere analyse : null.
        /// Si toutes les analyses precedentes sont identiques : comparaison sans changement avec la derniere.
        /// </summary>
        public static RevisionComparison Record(AnalysisHistoryFile history, BoqSnapshot current, string scope)
        {
            if (history == null) throw new ArgumentNullException(nameof(history));
            if (current == null) throw new ArgumentNullException(nameof(current));
            string key = scope ?? string.Empty;
            List<AnalysisRecord> same = history.Analyses
                .Where(a => string.Equals(a.Scope ?? string.Empty, key, StringComparison.Ordinal))
                .OrderByDescending(a => a.Snapshot.Date).ToList();

            RevisionComparison result = null;
            foreach (AnalysisRecord r in same)
            {
                RevisionComparison c = RevisionComparer.Compare(r.Snapshot, current);
                if (Differs(c))
                {
                    result = c;
                    break;
                }
            }
            if (result == null && same.Count > 0) result = RevisionComparer.Compare(same[0].Snapshot, current);

            bool newState = same.Count == 0 || Differs(RevisionComparer.Compare(same[0].Snapshot, current));
            if (newState)
            {
                history.Analyses.Add(new AnalysisRecord { Scope = key, Snapshot = current });
                // On garde les plus recentes.
                List<AnalysisRecord> keep = history.Analyses.OrderByDescending(a => a.Snapshot.Date).Take(MaxRecords).ToList();
                history.Analyses.Clear();
                history.Analyses.AddRange(keep.OrderBy(a => a.Snapshot.Date));
            }
            return result;
        }
    }
}

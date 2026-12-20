using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using DanCI.BOQ.Core.Configuration;

namespace DanCI.BOQ.Core.Model
{
    /// <summary>
    /// Fichier projet « &lt;projet&gt;.danciboq.json », a cote du .rvt : ce qui appartient au projet
    /// et doit survivre a une reanalyse — forfaits saisis, phase, liens retenus.
    /// </summary>
    public sealed class ProjectFile
    {
        public const string Extension = ".danciboq.json";

        [JsonPropertyName("schemaVersion")] public int SchemaVersion { get; set; } = 1;

        /// <summary>Forfaits saisis (installation de chantier, etudes, essais...).</summary>
        [JsonPropertyName("forfaits")] public List<ManualLine> ManualLines { get; set; } = new List<ManualLine>();

        [JsonPropertyName("phase")] public string Phase { get; set; }
        [JsonPropertyName("inclureDemolition")] public bool IncludeDemolition { get; set; }

        /// <summary>Liens RVT inclus au metre (noms des types de lien).</summary>
        [JsonPropertyName("liens")] public List<string> Links { get; set; } = new List<string>();

        /// <summary>
        /// Bibliotheque de prix du projet (chemin absolu, ou relatif au dossier du fichier projet).
        /// Absente : la bibliotheque de l'installation (config\prix_unitaires.json).
        /// </summary>
        [JsonPropertyName("bibliothequePrix")] public string PriceLibrary { get; set; }

        /// <summary>Region du projet : coefficient applique aux prix de la bibliotheque de l'entreprise (vide = aucun).</summary>
        [JsonPropertyName("regionPrix")] public string PriceRegion { get; set; }

        /// <summary>Identite du projet (page de garde, devis). Champ vide : valeur de Revit.</summary>
        [JsonPropertyName("identite")] public ProjectDetails Details { get; set; }

        /// <summary>Devise, TVA, majorations, taux du projet. Absent : ceux de l'installation.</summary>
        [JsonPropertyName("devis")] public ProjectEstimate Estimate { get; set; }

        [JsonPropertyName("pageDeGarde")] public CoverSettings Cover { get; set; }

        /// <summary>Fiche du client (maitre d'ouvrage) : coordonnees, contact, logo.</summary>
        [JsonPropertyName("client")] public PartyInfo ClientParty { get; set; }

        /// <summary>Planning financier (periode de chaque lot) ; absent : pas d'echeancier.</summary>
        /// <summary>Reglages du metre du projet (terrain naturel, foisonnement, ouvrages...) ; absent : ceux de l'installation.</summary>
        [JsonPropertyName("metre")] public DanCI.BOQ.Core.Extraction.ProjectExtraction Extraction { get; set; }

        [JsonPropertyName("echeancier")] public DanCI.BOQ.Core.Planning.ProjectSchedule Schedule { get; set; }

        /// <summary>Modifications du planning faites dans le Gantt (durees, decalages, equipes).</summary>
        [JsonPropertyName("planning")] public DanCI.BOQ.Core.Planning.PlanOverrides Planning { get; set; }

        /// <summary>Suivi d'execution : releve du chantier par element, date d'etat, depenses reelles par lot.</summary>
        [JsonPropertyName("suivi")] public DanCI.BOQ.Core.Planning.SiteProgressData Progress { get; set; }

        /// <summary>Sous-detail de prix du projet (taux horaire, prix d'achat, K) ; null = celui de l'installation.</summary>
        [JsonPropertyName("sousDetail")] public DanCI.BOQ.Core.Pricing.SubDetailSettings SubDetail { get; set; }

        /// <summary>Situations de travaux : clauses du marche, situations enregistrees, corrections en cours.</summary>
        [JsonPropertyName("situations")] public DanCI.BOQ.Core.Planning.SituationData Situations { get; set; }

        /// <summary>Roles du projet et circuit de validation (journal des visas).</summary>
        [JsonPropertyName("validation")] public DanCI.BOQ.Core.Validation.ApprovalData Approval { get; set; }

        [JsonPropertyName("modifieLe")] public DateTime? SavedAt { get; set; }

        /// <summary>Chemin absolu de la bibliotheque de prix, ou null.</summary>
        public string ResolvePriceLibrary(string projectFilePath) => ResolvePath(PriceLibrary, projectFilePath);

        /// <summary>Chemin absolu (un chemin relatif l'est au dossier du fichier projet), ou null.</summary>
        public static string ResolvePath(string path, string projectFilePath)
        {
            if (string.IsNullOrWhiteSpace(path)) return null;
            return Path.IsPathRooted(path)
                ? path
                : Path.GetFullPath(Path.Combine(Path.GetDirectoryName(projectFilePath ?? string.Empty) ?? string.Empty, path));
        }
    }

    /// <summary>Lecture et ecriture du fichier projet. Ecriture atomique : jamais de fichier a moitie ecrit.</summary>
    public static class ProjectFileStore
    {
        /// <summary>Chemin du fichier projet pour un .rvt (meme dossier, meme nom).</summary>
        public static string PathFor(string rvtPath, string fallbackFolder, string title)
        {
            if (!string.IsNullOrEmpty(rvtPath) && File.Exists(rvtPath))
            {
                return Path.Combine(Path.GetDirectoryName(rvtPath), Path.GetFileNameWithoutExtension(rvtPath) + ProjectFile.Extension);
            }
            string name = string.IsNullOrWhiteSpace(title) ? "projet" : title;
            foreach (char c in Path.GetInvalidFileNameChars())
            {
                name = name.Replace(c, '_');
            }
            if (name.EndsWith(".rvt", StringComparison.OrdinalIgnoreCase))
            {
                name = name.Substring(0, name.Length - 4);
            }
            return Path.Combine(fallbackFolder, name + ProjectFile.Extension);
        }

        /// <summary>Fichier absent : projet vide. Fichier invalide : erreur explicite (jamais ecrase en silence).</summary>
        public static ProjectFile Load(string path, List<BoqIssue> issues)
        {
            if (!File.Exists(path))
            {
                return new ProjectFile();
            }
            ProjectFile file = ConfigurationLoader.ReadText<ProjectFile>(File.ReadAllText(path), Path.GetFileName(path), issues);
            return file ?? new ProjectFile();
        }

        public static void Save(string path, ProjectFile file)
        {
            file.SavedAt = DateTime.Now;
            Directory.CreateDirectory(Path.GetDirectoryName(path));
            string json = JsonSerializer.Serialize(file, BoqJson.Options);
            string temp = path + ".tmp";
            File.WriteAllText(temp, json, new UTF8Encoding(false));
            if (File.Exists(path))
            {
                File.Replace(temp, path, path + ".bak");
            }
            else
            {
                File.Move(temp, path);
            }
        }
    }
}

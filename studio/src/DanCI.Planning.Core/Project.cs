using System;
using System.Collections.Generic;
using System.IO;
using DanCI.Studio.Common;

namespace DanCI.Planning.Core
{
    /// <summary>
    /// Fichier de l'extension pour une maquette, enregistre a cote d'elle : « &lt;maquette&gt;_DanCI_planning4d.json ».
    /// Contient le planning importe (copie : le fichier d'origine peut etre deplace), les regles de rattachement et la
    /// derniere date affichee. La maquette Revit n'est jamais modifiee pour stocker ces informations.
    /// </summary>
    public sealed class PlanningProject
    {
        public const string Suffix = "_DanCI_planning4d.json";

        public int Schema { get; set; } = 1;
        public PlanSchedule Schedule { get; set; }
        public List<LinkRule> Rules { get; set; } = new List<LinkRule>();
        public DateTime? LastDate { get; set; }
        public FourDMode Mode { get; set; } = FourDMode.Planned;
        /// <summary>Parametres lus pour les regles « parametre » (en plus de ceux des regles).</summary>
        public List<string> ExtraParameters { get; set; } = new List<string>();
        public DateTime? SavedAt { get; set; }

        public static string PathFor(string modelPath)
        {
            if (string.IsNullOrWhiteSpace(modelPath) || !Path.IsPathRooted(modelPath)) return null;
            return Path.Combine(Path.GetDirectoryName(modelPath), Path.GetFileNameWithoutExtension(modelPath) + Suffix);
        }

        public static PlanningProject Load(string path, List<string> problems = null)
        {
            if (path == null || !File.Exists(path)) return new PlanningProject();
            PlanningProject p = StudioJson.Read<PlanningProject>(path, problems) ?? new PlanningProject();
            p.Rules = p.Rules ?? new List<LinkRule>();
            p.ExtraParameters = p.ExtraParameters ?? new List<string>();
            if (p.Schema > 1) problems?.Add("Fichier créé par une version plus récente de DanCI BIM Planning : mettez l'extension à jour.");
            return p;
        }

        public void Save(string path)
        {
            if (path == null) throw new InvalidOperationException("Maquette non enregistrée : enregistrez-la avant de rattacher un planning.");
            SavedAt = DateTime.Now;
            StudioJson.Write(path, this);
        }

        /// <summary>Noms des parametres a lire dans la maquette (regles « parametre » + parametres ajoutes).</summary>
        public IEnumerable<string> ParametersToRead()
        {
            var set = new HashSet<string>(ExtraParameters, StringComparer.OrdinalIgnoreCase);
            foreach (LinkRule r in Rules)
                if (r.Kind == LinkKind.Parameter && !string.IsNullOrWhiteSpace(r.ParameterName)) set.Add(r.ParameterName.Trim());
            return set;
        }

        /// <summary>
        /// Nouveau planning importe : les regles des taches qui existent encore sont gardees, les autres sont conservees
        /// a part (signalees « orphelines ») pour ne rien perdre si le code d'une tache a change.
        /// </summary>
        public void ReplaceSchedule(PlanSchedule schedule)
        {
            Schedule = schedule ?? throw new ArgumentNullException(nameof(schedule));
            if (LastDate == null || schedule.FirstDate.HasValue && (LastDate < schedule.FirstDate || LastDate > schedule.LastDate))
                LastDate = schedule.StatusDate ?? schedule.FirstDate;
        }
    }
}

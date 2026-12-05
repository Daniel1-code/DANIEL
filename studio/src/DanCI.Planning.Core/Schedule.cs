using System;
using System.Collections.Generic;
using System.Linq;
using DanCI.Studio.Common;

namespace DanCI.Planning.Core
{
    /// <summary>Une tache du planning importe (activite P6, tache MS Project, ligne CSV).</summary>
    public sealed class PlanActivity
    {
        /// <summary>Code unique de la tache (Activity ID de P6, UID de MS Project, colonne code du CSV).</summary>
        public string Code { get; set; }
        public string Name { get; set; }
        /// <summary>Chemin dans l'organigramme (WBS) : « Gros oeuvre / RDC ».</summary>
        public string Wbs { get; set; }
        /// <summary>Debut et fin prevus. Null si absents du fichier : jamais devines.</summary>
        public DateTime? Start { get; set; }
        public DateTime? Finish { get; set; }
        public DateTime? ActualStart { get; set; }
        public DateTime? ActualFinish { get; set; }
        /// <summary>Avancement 0-100 donne par le fichier (null si absent).</summary>
        public double? PercentComplete { get; set; }
        public bool IsMilestone { get; set; }

        public bool HasDates => Start.HasValue && Finish.HasValue;

        public string Label => string.IsNullOrWhiteSpace(Wbs) ? Code + " — " + Name : Code + " — " + Name + " (" + Wbs + ")";
    }

    /// <summary>Formats de planning lus.</summary>
    public enum PlanFormat
    {
        PrimaveraXer,
        MsProjectXml,
        Csv
    }

    /// <summary>Planning importe : taches et date d'avancement (« data date » de P6, « date d'état » de MS Project).</summary>
    public sealed class PlanSchedule
    {
        public string SourceFile { get; set; }
        public PlanFormat Format { get; set; }
        public DateTime ImportedAt { get; set; } = DateTime.Now;
        public string ProjectName { get; set; }
        public DateTime? StatusDate { get; set; }
        public List<PlanActivity> Activities { get; set; } = new List<PlanActivity>();

        public PlanActivity Find(string code) => Activities.FirstOrDefault(a => string.Equals(a.Code, code, StringComparison.OrdinalIgnoreCase));

        public DateTime? FirstDate => Activities.Where(a => a.Start.HasValue).Select(a => a.Start.Value).DefaultIfEmpty().Min() is DateTime d && d != default ? d : (DateTime?)null;
        public DateTime? LastDate => Activities.Where(a => a.Finish.HasValue).Select(a => a.Finish.Value).DefaultIfEmpty().Max() is DateTime d && d != default ? d : (DateTime?)null;
    }

    /// <summary>Resultat d'un import : le planning et les remarques (lignes ignorees, dates absentes...).</summary>
    public sealed class ImportResult
    {
        public PlanSchedule Schedule { get; set; }
        public List<LocalText> Problems { get; } = new List<LocalText>();
    }
}

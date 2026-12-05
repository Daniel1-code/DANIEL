using System;
using System.Collections.Generic;
using System.Linq;

namespace DanCI.Planning.Core
{
    /// <summary>Dates utilisees pour la 4D.</summary>
    public enum FourDMode
    {
        /// <summary>Dates prevues du planning.</summary>
        Planned,
        /// <summary>Avancement reel (debut et fin reels, % d'avancement) quand le planning les donne.</summary>
        Actual
    }

    /// <summary>Etat d'une tache ou d'un element a une date.</summary>
    public enum FourDState
    {
        /// <summary>Tache sans dates : etat inconnu, jamais devine.</summary>
        Unknown,
        NotStarted,
        InProgress,
        Done,
        /// <summary>Mode reel : devrait etre termine a cette date selon le prevu, et ne l'est pas.</summary>
        Late
    }

    public static class FourDEngine
    {
        /// <summary>
        /// Etat d'une tache a la fin de la journee « date ».
        /// Prevu : terminee si la fin prevue est passee ou aujourd'hui, en cours si le debut l'est, a venir sinon.
        /// Reel : selon les debut et fin reels et l'avancement, a la date d'avancement au plus tard (au-dela, le
        /// planning ne dit rien du reel : on n'invente pas) ; « en retard » si la fin prevue est passee sans fin reelle.
        /// </summary>
        public static FourDState StateOf(PlanActivity a, DateTime date, FourDMode mode, DateTime? statusDate = null)
        {
            if (a == null) return FourDState.Unknown;
            DateTime day = date.Date;
            if (mode == FourDMode.Planned)
            {
                if (!a.HasDates) return FourDState.Unknown;
                if (a.Finish.Value.Date <= day) return FourDState.Done;
                if (a.Start.Value.Date <= day) return FourDState.InProgress;
                return FourDState.NotStarted;
            }
            if (statusDate.HasValue && day > statusDate.Value.Date) day = statusDate.Value.Date;
            bool done = a.ActualFinish.HasValue ? a.ActualFinish.Value.Date <= day
                      : a.PercentComplete >= 100 && (!a.Finish.HasValue || a.Finish.Value.Date <= day);
            if (done) return FourDState.Done;
            bool started = a.ActualStart.HasValue ? a.ActualStart.Value.Date <= day : a.PercentComplete > 0;
            if (a.Finish.HasValue && a.Finish.Value.Date < day) return FourDState.Late;
            if (started) return FourDState.InProgress;
            if (!a.Start.HasValue && !a.ActualStart.HasValue) return FourDState.Unknown;
            return FourDState.NotStarted;
        }

        /// <summary>
        /// Etat d'un element rattache a plusieurs taches (ex. gros oeuvre puis finitions) : en retard si l'une l'est,
        /// termine si toutes le sont, a venir si aucune n'a commence, en cours sinon.
        /// </summary>
        public static FourDState Combine(IEnumerable<FourDState> states)
        {
            var s = states.Where(x => x != FourDState.Unknown).ToList();
            if (s.Count == 0) return FourDState.Unknown;
            if (s.Contains(FourDState.Late)) return FourDState.Late;
            if (s.All(x => x == FourDState.Done)) return FourDState.Done;
            if (s.All(x => x == FourDState.NotStarted)) return FourDState.NotStarted;
            return FourDState.InProgress;
        }

        /// <summary>Etat de chaque element rattache, a une date.</summary>
        public static Dictionary<string, FourDState> ElementStates(PlanSchedule schedule, LinkResult links, DateTime date, FourDMode mode)
        {
            var taskState = schedule.Activities.ToDictionary(a => a.Code, a => StateOf(a, date, mode, schedule.StatusDate), StringComparer.OrdinalIgnoreCase);
            var r = new Dictionary<string, FourDState>(StringComparer.Ordinal);
            foreach (var kv in links.TasksByElement)
                r[kv.Key] = Combine(kv.Value.Select(c => taskState.TryGetValue(c, out FourDState s) ? s : FourDState.Unknown));
            return r;
        }

        /// <summary>Nombre d'elements par etat (pour la legende).</summary>
        public static Dictionary<FourDState, int> Count(Dictionary<string, FourDState> states) =>
            Enum.GetValues(typeof(FourDState)).Cast<FourDState>().ToDictionary(s => s, s => states.Values.Count(v => v == s));
    }
}

using System.Collections.Generic;
using System.Linq;
using DanCI.Structural.Steel.Model;
using DanCI.Structural.Steel.Profiles;

namespace DanCI.Structural.Steel.Takeoff
{
    /// <summary>Ligne de quantitatif : un role et un profil.</summary>
    public sealed class TakeoffLine
    {
        public MemberRole Role { get; set; }

        public string Profile { get; set; }

        public int Count { get; set; }

        /// <summary>Longueur cumulee d'axe, m.</summary>
        public double TotalLengthM { get; set; }

        public double MassPerMetre { get; set; }

        /// <summary>Masse theorique, kg.</summary>
        public double MassKg
        {
            get { return TotalLengthM * MassPerMetre; }
        }
    }

    /// <summary>
    /// Quantitatif <b>theorique</b>, calcule sur le modele genere, avant ecriture dans Revit.
    /// <para>
    /// Il sert a l'apercu et de reference aux tests. Le quantitatif officiel (phase 5) sera lu
    /// sur les elements reellement presents dans le modele Revit, qui peuvent avoir ete
    /// retouches a la main. Les longueurs sont des longueurs d'axe, sans coupe ni assemblage.
    /// </para>
    /// </summary>
    public static class TheoreticalTakeoff
    {
        public static IReadOnlyList<TakeoffLine> Compute(SteelStructureModel model, ProfileCatalog catalog = null)
        {
            catalog = catalog ?? ProfileCatalog.Default;
            return model.Members
                .GroupBy(m => new { m.Role, m.ProfileName })
                .Select(grp => new TakeoffLine
                {
                    Role = grp.Key.Role,
                    Profile = grp.Key.ProfileName,
                    Count = grp.Count(),
                    TotalLengthM = grp.Sum(m => m.Length) / 1000.0,
                    MassPerMetre = catalog.Get(grp.Key.ProfileName).MassPerMetre
                })
                .OrderBy(l => l.Role)
                .ThenBy(l => l.Profile)
                .ToList();
        }

        public static double TotalMassKg(IEnumerable<TakeoffLine> lines)
        {
            return lines.Sum(l => l.MassKg);
        }
    }
}

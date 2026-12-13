using System;
using System.Collections.Generic;
using System.Linq;

namespace DanCI.Structural.Core.Steel
{
    /// <summary>
    /// Catalogue des profiles IPE, HEA et HEB (dimensions nominales EN 10365 /
    /// Euronorm 19-57 et 53-62). Seules les cinq dimensions sont saisies : tout le reste est
    /// calcule par <see cref="SteelSection"/>.
    /// </summary>
    public static class SectionCatalog
    {
        // h, b, tw, tf, r (mm)
        private static readonly double[,] Ipe =
        {
            { 80, 80, 46, 3.8, 5.2, 5 },
            { 100, 100, 55, 4.1, 5.7, 7 },
            { 120, 120, 64, 4.4, 6.3, 7 },
            { 140, 140, 73, 4.7, 6.9, 7 },
            { 160, 160, 82, 5.0, 7.4, 9 },
            { 180, 180, 91, 5.3, 8.0, 9 },
            { 200, 200, 100, 5.6, 8.5, 12 },
            { 220, 220, 110, 5.9, 9.2, 12 },
            { 240, 240, 120, 6.2, 9.8, 15 },
            { 270, 270, 135, 6.6, 10.2, 15 },
            { 300, 300, 150, 7.1, 10.7, 15 },
            { 330, 330, 160, 7.5, 11.5, 18 },
            { 360, 360, 170, 8.0, 12.7, 18 },
            { 400, 400, 180, 8.6, 13.5, 21 },
            { 450, 450, 190, 9.4, 14.6, 21 },
            { 500, 500, 200, 10.2, 16.0, 21 },
            { 550, 550, 210, 11.1, 17.2, 24 },
            { 600, 600, 220, 12.0, 19.0, 24 }
        };

        private static readonly double[,] Hea =
        {
            { 100, 96, 100, 5.0, 8.0, 12 },
            { 120, 114, 120, 5.0, 8.0, 12 },
            { 140, 133, 140, 5.5, 8.5, 12 },
            { 160, 152, 160, 6.0, 9.0, 15 },
            { 180, 171, 180, 6.0, 9.5, 15 },
            { 200, 190, 200, 6.5, 10.0, 18 },
            { 220, 210, 220, 7.0, 11.0, 18 },
            { 240, 230, 240, 7.5, 12.0, 21 },
            { 260, 250, 260, 7.5, 12.5, 24 },
            { 280, 270, 280, 8.0, 13.0, 24 },
            { 300, 290, 300, 8.5, 14.0, 27 },
            { 320, 310, 300, 9.0, 15.5, 27 },
            { 340, 330, 300, 9.5, 16.5, 27 },
            { 360, 350, 300, 10.0, 17.5, 27 },
            { 400, 390, 300, 11.0, 19.0, 27 },
            { 450, 440, 300, 11.5, 21.0, 27 },
            { 500, 490, 300, 12.0, 23.0, 27 },
            { 550, 540, 300, 12.5, 24.0, 27 },
            { 600, 590, 300, 13.0, 25.0, 27 }
        };

        private static readonly double[,] Heb =
        {
            { 100, 100, 100, 6.0, 10.0, 12 },
            { 120, 120, 120, 6.5, 11.0, 12 },
            { 140, 140, 140, 7.0, 12.0, 12 },
            { 160, 160, 160, 8.0, 13.0, 15 },
            { 180, 180, 180, 8.5, 14.0, 15 },
            { 200, 200, 200, 9.0, 15.0, 18 },
            { 220, 220, 220, 9.5, 16.0, 18 },
            { 240, 240, 240, 10.0, 17.0, 21 },
            { 260, 260, 260, 10.0, 17.5, 24 },
            { 280, 280, 280, 10.5, 18.0, 24 },
            { 300, 300, 300, 11.0, 19.0, 27 },
            { 320, 320, 300, 11.5, 20.5, 27 },
            { 340, 340, 300, 12.0, 21.5, 27 },
            { 360, 360, 300, 12.5, 22.5, 27 },
            { 400, 400, 300, 13.5, 24.0, 27 },
            { 450, 450, 300, 14.0, 26.0, 27 },
            { 500, 500, 300, 14.5, 28.0, 27 },
            { 550, 550, 300, 15.0, 29.0, 27 },
            { 600, 600, 300, 15.5, 30.0, 27 }
        };

        private static readonly Lazy<List<SteelSection>> All = new Lazy<List<SteelSection>>(Build);

        /// <summary>Tous les profiles, par famille puis par hauteur croissante.</summary>
        public static IReadOnlyList<SteelSection> Sections => All.Value;

        public static IEnumerable<SteelSection> OfFamily(SectionFamily family)
        {
            return All.Value.Where(s => s.Family == family);
        }

        /// <summary>
        /// Retrouve un profile par sa designation, tolerante a la casse et aux espaces :
        /// « IPE 300 », « IPE300 », « ipe-300 ». Rend null si la designation est inconnue.
        /// </summary>
        public static SteelSection Find(string designation)
        {
            if (string.IsNullOrWhiteSpace(designation)) return null;
            string key = Normalize(designation);
            return All.Value.FirstOrDefault(s => Normalize(s.Name) == key);
        }

        public static SteelSection Get(string designation)
        {
            SteelSection section = Find(designation);
            if (section == null)
            {
                throw new ArgumentException("Profile inconnu du catalogue : " + designation);
            }
            return section;
        }

        /// <summary>Forme canonique d'une designation : lettres et chiffres, en majuscules.</summary>
        public static string Normalize(string designation)
        {
            var chars = designation.ToUpperInvariant().Where(char.IsLetterOrDigit).ToArray();
            return new string(chars);
        }

        private static List<SteelSection> Build()
        {
            var list = new List<SteelSection>();
            Add(list, SectionFamily.IPE, Ipe);
            Add(list, SectionFamily.HEA, Hea);
            Add(list, SectionFamily.HEB, Heb);
            return list;
        }

        private static void Add(List<SteelSection> list, SectionFamily family, double[,] table)
        {
            for (int i = 0; i < table.GetLength(0); i++)
            {
                list.Add(new SteelSection(family, (int)table[i, 0], table[i, 1], table[i, 2],
                                          table[i, 3], table[i, 4], table[i, 5]));
            }
        }
    }
}

using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;

namespace DanCI.BOQ.Core.Sheets
{
    /// <summary>Famille de vue a mettre en feuille (0.247.0).</summary>
    public enum SheetViewKind { Plan, Section, Elevation, ThreeD }

    /// <summary>Format de papier ISO 216, en paysage (mm).</summary>
    public sealed class PaperFormat
    {
        public string Name { get; set; }
        public double WidthMm { get; set; }
        public double HeightMm { get; set; }

        public static readonly PaperFormat[] All =
        {
            new PaperFormat { Name = "A0", WidthMm = 1189, HeightMm = 841 },
            new PaperFormat { Name = "A1", WidthMm = 841, HeightMm = 594 },
            new PaperFormat { Name = "A2", WidthMm = 594, HeightMm = 420 },
            new PaperFormat { Name = "A3", WidthMm = 420, HeightMm = 297 },
            new PaperFormat { Name = "A4", WidthMm = 297, HeightMm = 210 }
        };

        public static PaperFormat Find(string name) =>
            All.FirstOrDefault(f => string.Equals(f.Name, (name ?? string.Empty).Trim(), StringComparison.OrdinalIgnoreCase)) ?? All[3];
    }

    /// <summary>Choix de l'utilisateur pour la creation des feuilles.</summary>
    public sealed class SheetOptions
    {
        public string Format { get; set; } = "A3";
        /// <summary>Echelle imposee (denominateur, ex. 100 pour 1:100) ; null = automatique.</summary>
        public int? Scale { get; set; }
        public bool Plans { get; set; } = true;
        public bool Sections { get; set; } = true;
        /// <summary>Creer une coupe longitudinale et une transversale si le projet n'a aucune coupe.</summary>
        public bool CreateSections { get; set; } = true;
        public bool Elevations { get; set; } = true;
        public bool View3D { get; set; } = true;
    }

    /// <summary>Une vue a placer : taille reelle de ce qu'elle montre (mm), mesuree dans Revit.</summary>
    public sealed class SheetViewInput
    {
        public string Key { get; set; }
        public string Name { get; set; }
        public SheetViewKind Kind { get; set; }
        /// <summary>Largeur reelle montree (mm, grandeur nature).</summary>
        public double WidthMm { get; set; }
        /// <summary>Hauteur reelle montree (mm, grandeur nature).</summary>
        public double HeightMm { get; set; }
        /// <summary>Ordre de tri (altitude du niveau pour les plans).</summary>
        public double Order { get; set; }
    }

    /// <summary>Position d'une vue sur la feuille (mm, origine en bas a gauche du papier).</summary>
    public sealed class ViewPlacement
    {
        public SheetViewInput View { get; set; }
        public double CenterXMm { get; set; }
        public double CenterYMm { get; set; }
        /// <summary>Taille sur le papier (mm) a l'echelle de la feuille.</summary>
        public double WidthMm { get; set; }
        public double HeightMm { get; set; }
    }

    public sealed class PlannedSheet
    {
        public string Number { get; set; }
        public string Name { get; set; }
        public SheetViewKind Kind { get; set; }
        /// <summary>Denominateur de l'echelle (100 pour 1:100).</summary>
        public int Scale { get; set; }
        public string ScaleText => "1:" + Scale.ToString(CultureInfo.InvariantCulture);
        public List<ViewPlacement> Views { get; } = new List<ViewPlacement>();
    }

    public sealed class SheetPlan
    {
        public PaperFormat Format { get; set; }
        public List<PlannedSheet> Sheets { get; } = new List<PlannedSheet>();
        /// <summary>Vues non placees et pourquoi.</summary>
        public List<string> Problems { get; } = new List<string>();
    }

    /// <summary>Rectangle sur le papier (mm, origine en bas a gauche).</summary>
    public struct PaperRect
    {
        public double X, Y, W, H;
        public PaperRect(double x, double y, double w, double h) { X = x; Y = y; W = w; H = h; }
        public double Right => X + W;
        public double Top => Y + H;
    }

    /// <summary>
    /// Mise en page des feuilles (0.247.0) : cadre, place du cartouche DanCI en bas a droite, echelle normalisee
    /// la plus grande ou la vue tient, rangement des coupes et elevations en rangees. Aucun calcul Revit ici.
    /// </summary>
    public static class SheetPlanner
    {
        /// <summary>Echelles courantes du dessin de batiment (denominateurs).</summary>
        public static readonly int[] StandardScales = { 1, 2, 5, 10, 20, 25, 50, 75, 100, 125, 150, 200, 250, 500, 1000, 2000, 5000 };
        /// <summary>Marge de reliure a gauche, marges ailleurs (mm).</summary>
        public const double MarginLeft = 20, Margin = 10;
        /// <summary>Espace entre vues et reserve sous chaque vue pour son titre (mm).</summary>
        public const double Gap = 12, TitleSpace = 12;
        /// <summary>Reserve pour les annotations qui debordent un peu de la vue.</summary>
        public const double Safety = 1.04;

        /// <summary>Cadre interieur (mm).</summary>
        public static PaperRect Frame(PaperFormat f) => new PaperRect(MarginLeft, Margin, f.WidthMm - MarginLeft - Margin, f.HeightMm - 2 * Margin);

        /// <summary>Cartouche DanCI : en bas a droite du cadre.</summary>
        public static PaperRect TitleBlock(PaperFormat f)
        {
            PaperRect fr = Frame(f);
            double w = Math.Min(TitleBlockLayout.WidthMm, fr.W), h = Math.Min(TitleBlockLayout.HeightMm, fr.H);
            return new PaperRect(fr.Right - w, fr.Y, w, h);
        }

        /// <summary>Les deux grandes zones libres : au-dessus du cartouche (pleine largeur) et a sa gauche (pleine hauteur).</summary>
        public static PaperRect[] DrawingAreas(PaperFormat f)
        {
            PaperRect fr = Frame(f), tb = TitleBlock(f);
            const double pad = 6;
            var above = new PaperRect(fr.X + pad, tb.Top + pad, fr.W - 2 * pad, fr.Top - tb.Top - 2 * pad);
            var left = new PaperRect(fr.X + pad, fr.Y + pad, tb.X - fr.X - 2 * pad, fr.H - 2 * pad);
            return new[] { above, left }.Where(a => a.W > 20 && a.H > 20).ToArray();
        }

        /// <summary>Taille sur papier (mm) avec la reserve du titre, a une echelle donnee.</summary>
        public static (double W, double H) PaperSize(SheetViewInput v, int scale) =>
            (v.WidthMm / scale * Safety, v.HeightMm / scale * Safety + TitleSpace);

        /// <summary>Plus grande echelle (plus petit denominateur) ou la vue tient dans une des zones ; null si aucune.</summary>
        public static int? BestScale(SheetViewInput v, PaperFormat f)
        {
            PaperRect[] areas = DrawingAreas(f);
            foreach (int s in StandardScales)
            {
                var (w, h) = PaperSize(v, s);
                if (areas.Any(a => w <= a.W && h <= a.H)) return s;
            }
            return null;
        }

        public static string Prefix(SheetViewKind k) => k == SheetViewKind.Plan ? "P" : k == SheetViewKind.Section ? "C" : k == SheetViewKind.Elevation ? "E" : "3D";

        public static string KindTitle(SheetViewKind k) => k == SheetViewKind.Plan ? "Plan" : k == SheetViewKind.Section ? "Coupes" : k == SheetViewKind.Elevation ? "Élévations" : "Vue 3D";

        /// <summary>
        /// Plan de mise en feuille. Plans : un par feuille, meme echelle pour tous. Coupes et elevations : meme echelle
        /// par famille, rangees sur autant de feuilles que necessaire. 3D : une feuille. Numeros P01, C01, E01, 3D01
        /// (en evitant ceux deja pris dans le projet).
        /// </summary>
        public static SheetPlan Plan(IEnumerable<SheetViewInput> views, SheetOptions options, IEnumerable<string> takenNumbers)
        {
            options = options ?? new SheetOptions();
            var plan = new SheetPlan { Format = PaperFormat.Find(options.Format) };
            var taken = new HashSet<string>(takenNumbers ?? Enumerable.Empty<string>(), StringComparer.OrdinalIgnoreCase);
            var list = (views ?? Enumerable.Empty<SheetViewInput>()).Where(v => v != null).ToList();
            foreach (SheetViewKind kind in new[] { SheetViewKind.Plan, SheetViewKind.Section, SheetViewKind.Elevation, SheetViewKind.ThreeD })
            {
                List<SheetViewInput> group = list.Where(v => v.Kind == kind).OrderBy(v => v.Order).ThenBy(v => v.Name, StringComparer.CurrentCultureIgnoreCase).ToList();
                var usable = new List<SheetViewInput>();
                foreach (SheetViewInput v in group)
                {
                    if (!(v.WidthMm > 0 && v.HeightMm > 0)) plan.Problems.Add("« " + v.Name + " » : taille de la vue inconnue, non placée.");
                    else if (!BestScale(v, plan.Format).HasValue) plan.Problems.Add("« " + v.Name + " » : trop grande pour le format " + plan.Format.Name + " même au 1:" + StandardScales.Last() + ".");
                    else usable.Add(v);
                }
                if (usable.Count == 0) continue;
                int scale = options.Scale > 0 ? options.Scale.Value : usable.Max(v => BestScale(v, plan.Format).Value);
                if (options.Scale > 0)
                {
                    foreach (SheetViewInput v in usable.ToList())
                    {
                        var (w, h) = PaperSize(v, scale);
                        if (!DrawingAreas(plan.Format).Any(a => w <= a.W && h <= a.H))
                        {
                            plan.Problems.Add("« " + v.Name + " » : ne tient pas au 1:" + scale + " sur un " + plan.Format.Name + ", non placée (choisissez « Auto » ou un plus grand format).");
                            usable.Remove(v);
                        }
                    }
                }
                List<List<ViewPlacement>> pages = kind == SheetViewKind.Plan || kind == SheetViewKind.ThreeD
                    ? usable.Select(v => new List<ViewPlacement> { Single(v, scale, plan.Format) }).ToList()
                    : Pack(usable, scale, plan.Format);
                int n = 0;
                foreach (List<ViewPlacement> page in pages)
                {
                    var sheet = new PlannedSheet { Kind = kind, Scale = scale, Number = NextNumber(Prefix(kind), taken) };
                    sheet.Views.AddRange(page);
                    n++;
                    sheet.Name = kind == SheetViewKind.Plan ? "Plan — " + page[0].View.Name
                        : KindTitle(kind) + (pages.Count > 1 ? " (" + n + "/" + pages.Count + ")" : string.Empty);
                    plan.Sheets.Add(sheet);
                }
            }
            return plan;
        }

        private static string NextNumber(string prefix, HashSet<string> taken)
        {
            for (int i = 1; ; i++)
            {
                string n = prefix + i.ToString("00", CultureInfo.InvariantCulture);
                if (taken.Add(n)) return n;
            }
        }

        /// <summary>Une vue seule, centree dans la zone ou elle a le plus de place.</summary>
        private static ViewPlacement Single(SheetViewInput v, int scale, PaperFormat f)
        {
            var (w, h) = PaperSize(v, scale);
            PaperRect area = DrawingAreas(f).Where(a => w <= a.W && h <= a.H).OrderByDescending(a => Math.Min(a.W - w, a.H - h)).FirstOrDefault();
            if (area.W <= 0) area = DrawingAreas(f).OrderByDescending(a => a.W * a.H).First();
            double cx = area.X + area.W / 2, slotTop = area.Y + area.H / 2 + h / 2;
            double vh = h - TitleSpace;
            return new ViewPlacement { View = v, CenterXMm = cx, CenterYMm = slotTop - vh / 2, WidthMm = w, HeightMm = vh };
        }

        /// <summary>Rangees de vues de haut en bas ; une rangee qui descend au niveau du cartouche s'arrete a sa gauche.</summary>
        private static List<List<ViewPlacement>> Pack(List<SheetViewInput> views, int scale, PaperFormat f)
        {
            PaperRect fr = Frame(f), tb = TitleBlock(f);
            const double pad = 6;
            double left = fr.X + pad, top = fr.Top - pad, bottom = fr.Y + pad;
            double WidthAt(double rowBottom) => (rowBottom >= tb.Top + pad ? fr.Right - pad : tb.X - pad) - left;

            var pages = new List<List<ViewPlacement>>();
            var rows = new List<List<(SheetViewInput V, double W, double H)>>();
            var rowTops = new List<double>();
            void Flush()
            {
                if (rows.Count == 0) return;
                var page = new List<ViewPlacement>();
                for (int r = 0; r < rows.Count; r++)
                {
                    double rowH = rows[r].Max(x => x.H);
                    double limit = WidthAt(rowTops[r] - rowH);
                    double used = rows[r].Sum(x => x.W) + Gap * (rows[r].Count - 1);
                    double x0 = left + Math.Max(0, (limit - used) / 2);
                    foreach (var it in rows[r])
                    {
                        double vh = it.H - TitleSpace;
                        page.Add(new ViewPlacement { View = it.V, CenterXMm = x0 + it.W / 2, CenterYMm = rowTops[r] - vh / 2, WidthMm = it.W, HeightMm = vh });
                        x0 += it.W + Gap;
                    }
                }
                pages.Add(page);
                rows.Clear();
                rowTops.Clear();
            }

            double rowTop = top;
            foreach (SheetViewInput v in views)
            {
                var (w, h) = PaperSize(v, scale);
                bool placed = false;
                for (int attempt = 0; attempt < 3 && !placed; attempt++)
                {
                    if (rows.Count > 0)
                    {
                        var row = rows[rows.Count - 1];
                        double rowH = Math.Max(row.Max(x => x.H), h);
                        double used = row.Sum(x => x.W) + Gap * row.Count + w;
                        if (rowTops[rows.Count - 1] - rowH >= bottom && used <= WidthAt(rowTops[rows.Count - 1] - rowH))
                        {
                            row.Add((v, w, h));
                            placed = true;
                            break;
                        }
                        rowTop = rowTops[rows.Count - 1] - row.Max(x => x.H) - Gap;
                    }
                    if (rowTop - h >= bottom && w <= WidthAt(rowTop - h))
                    {
                        rows.Add(new List<(SheetViewInput, double, double)> { (v, w, h) });
                        rowTops.Add(rowTop);
                        placed = true;
                    }
                    else
                    {
                        if (rows.Count == 0)
                        {
                            // Ne tient qu'en dehors des rangees (zone a gauche du cartouche) : seule sur sa feuille.
                            pages.Add(new List<ViewPlacement> { Single(v, scale, f) });
                            placed = true;
                        }
                        else
                        {
                            Flush();
                            rowTop = top;
                        }
                    }
                }
            }
            Flush();
            return pages;
        }
    }
}

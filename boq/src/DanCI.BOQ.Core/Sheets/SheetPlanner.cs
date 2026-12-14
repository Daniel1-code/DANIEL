using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;

namespace DanCI.BOQ.Core.Sheets
{
    /// <summary>Famille de vue a mettre en feuille (0.247.0).</summary>
    public enum SheetViewKind { Plan, Section, Elevation, ThreeD, Detail, Mixed }
    // 0.250.0 : Detail = vues de detail et vues de dessin (gardent leur echelle) ; Mixed = types melanges sur une feuille.

    /// <summary>
    /// Disposition des vues sur les feuilles (0.248.0). Auto : plans et 3D seuls, coupes et elevations regroupees.
    /// Grouped : plusieurs vues par feuille pour toutes les familles. Single : une vue par feuille, a la plus grande echelle.
    /// </summary>
    public enum SheetLayout { Auto, Grouped, Single }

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
        /// <summary>0.248.0 : modele graphique de la feuille et du cartouche.</summary>
        public SheetModel Model { get; set; } = SheetModel.Holo;
        /// <summary>0.248.0 : vues seules ou plusieurs vues par feuille.</summary>
        public SheetLayout Layout { get; set; } = SheetLayout.Auto;
        /// <summary>0.249.0 : couleur d'accent choisie (« #RRGGBB ») ; vide = couleur du modele.</summary>
        public string Accent { get; set; }
        /// <summary>0.249.0 : couleur foncee choisie (« #RRGGBB ») ; vide = couleur du modele.</summary>
        public string Dark { get; set; }
        /// <summary>0.249.0 : degrades sur la bande du cartouche.</summary>
        public bool Gradient { get; set; } = true;
        /// <summary>0.249.0 : case « Vue 3D du batiment » dans le cartouche, remplie par DanCI.</summary>
        public bool TitleView3D { get; set; } = true;
        /// <summary>0.249.0 : vues 3D colorees de DanCI (suivi, carbone, energie grise, deperditions) avec leur legende.</summary>
        public bool DanciViews { get; set; }
        /// <summary>0.249.0 : nomenclatures Revit « DanCI — … » (BOQ, BOQ par lot…).</summary>
        public bool Schedules { get; set; }
        /// <summary>0.249.0 : nomenclature d'aciers faconnes dessinee en tableau, avec croquis.</summary>
        public bool BarTable { get; set; }
        /// <summary>
        /// 0.250.0 : toutes les vues du modele (plans, plafonds, plans de structure et de surfaces, coupes, elevations,
        /// details, vues de dessin, toutes les vues 3D), rien n'est laisse. Les vues deja sur une feuille de l'utilisateur
        /// (autres que plans, coupes, elevations) y restent.
        /// </summary>
        public bool AllViews { get; set; } = true;
        /// <summary>0.250.0 : 3D, coupes, details… melanges sur une meme feuille (au moins deux vues par feuille si possible).</summary>
        public bool MixKinds { get; set; }

        public SheetLook Look => new SheetLook { Model = Model, Accent = Accent, Dark = Dark, Gradient = Gradient, View3DBox = TitleView3D };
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
        /// <summary>0.250.0 : echelle propre a garder (details, vues de dessin) si la vue tient a cette echelle ; null = libre.</summary>
        public int? FixedScale { get; set; }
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
        /// <summary>0.250.0 : echelle de CETTE vue (denominateur) ; les vues d'une feuille peuvent differer.</summary>
        public int Scale { get; set; }
    }

    public sealed class PlannedSheet
    {
        public string Number { get; set; }
        public string Name { get; set; }
        public SheetViewKind Kind { get; set; }
        /// <summary>Denominateur de l'echelle (100 pour 1:100) ; 0 si les vues de la feuille ont des echelles differentes.</summary>
        public int Scale { get; set; }
        public string ScaleText => Scale > 0 ? "1:" + Scale.ToString(CultureInfo.InvariantCulture) : "Diverses";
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
    /// Mise en page des feuilles (0.247.0, 0.248.0) : cadre, bande du cartouche DanCI a droite, echelle normalisee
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

        /// <summary>Largeur de la bande du cartouche selon le format (mm).</summary>
        public static double StripWidth(PaperFormat f) =>
            f.Name == "A0" ? 96 : f.Name == "A1" ? 82 : f.Name == "A2" ? 72 : f.Name == "A4" ? 56 : 64;

        /// <summary>Cartouche DanCI (0.248.0) : bande verticale a droite, du haut au bas du cadre.</summary>
        public static PaperRect TitleBlock(PaperFormat f)
        {
            PaperRect fr = Frame(f);
            double w = Math.Min(StripWidth(f), fr.W / 3);
            return new PaperRect(fr.Right - w, fr.Y, w, fr.H);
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
        public static (double W, double H) PaperSize(SheetViewInput v, int scale)
        {
            int s = v.FixedScale ?? scale;
            return (v.WidthMm / s * Safety, v.HeightMm / s * Safety + TitleSpace);
        }

        /// <summary>Plus grande echelle (plus petit denominateur) ou la vue tient dans une des zones ; null si aucune.</summary>
        public static int? BestScale(SheetViewInput v, PaperFormat f)
        {
            PaperRect[] areas = DrawingAreas(f);
            if (v.FixedScale > 0)
            {
                var (fw, fh) = PaperSize(v, v.FixedScale.Value);
                if (areas.Any(a => fw <= a.W && fh <= a.H)) return v.FixedScale;
            }
            foreach (int s in StandardScales)
            {
                double w = v.WidthMm / s * Safety, h = v.HeightMm / s * Safety + TitleSpace;
                if (areas.Any(a => w <= a.W && h <= a.H)) return s;
            }
            return null;
        }

        /// <summary>
        /// 0.249.0 : plus grande echelle normalisee ou une vue de taille reelle (mm) tient dans une zone (mm), titre compris ;
        /// null si aucune.
        /// </summary>
        public static int? FitScale(double realWmm, double realHmm, double areaW, double areaH)
        {
            if (!(realWmm > 0 && realHmm > 0)) return null;
            foreach (int s in StandardScales)
                if (realWmm / s * Safety <= areaW && realHmm / s * Safety + TitleSpace <= areaH) return s;
            return null;
        }

        public static string Prefix(SheetViewKind k) => k == SheetViewKind.Plan ? "P" : k == SheetViewKind.Section ? "C" : k == SheetViewKind.Elevation ? "E"
            : k == SheetViewKind.Detail ? "D" : k == SheetViewKind.Mixed ? "V" : "3D";

        public static string KindTitle(SheetViewKind k) => k == SheetViewKind.Plan ? "Plan" : k == SheetViewKind.Section ? "Coupes" : k == SheetViewKind.Elevation ? "Élévations"
            : k == SheetViewKind.Detail ? "Détails" : k == SheetViewKind.Mixed ? "Vues" : "Vue 3D";

        /// <summary>
        /// 0.250.0 : echelle d'une vue pour qu'au moins deux vues tiennent par feuille (moitie de la grande zone, en largeur
        /// ou en hauteur) ; a defaut, la plus grande echelle ou elle tient seule. Echelle propre gardee si elle tient.
        /// </summary>
        public static int HalfScale(SheetViewInput v, PaperFormat f)
        {
            if (v.FixedScale > 0 && BestScale(v, f) == v.FixedScale) return v.FixedScale.Value;
            PaperRect a = DrawingAreas(f).OrderByDescending(x => x.W * x.H).First();
            int? byW = FitScale(v.WidthMm, v.HeightMm, a.W / 2 - Gap / 2, a.H);
            int? byH = FitScale(v.WidthMm, v.HeightMm, a.W, a.H / 2 - Gap / 2);
            int? best = byW.HasValue && byH.HasValue ? Math.Min(byW.Value, byH.Value) : byW ?? byH;
            return best ?? BestScale(v, f) ?? StandardScales.Last();
        }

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
            var kindOrder = new[] { SheetViewKind.Plan, SheetViewKind.Section, SheetViewKind.Elevation, SheetViewKind.Detail, SheetViewKind.ThreeD };
            // Une echelle propre qui ne tient pas sur le format est abandonnee (la vue prend alors une echelle qui tient).
            foreach (SheetViewInput v in list)
                if (v.FixedScale > 0 && BestScale(v, plan.Format) != v.FixedScale) v.FixedScale = null;
            IEnumerable<SheetViewKind> kinds = options.MixKinds ? new[] { SheetViewKind.Mixed } : kindOrder;
            foreach (SheetViewKind kind in kinds)
            {
                List<SheetViewInput> group = (kind == SheetViewKind.Mixed ? list : list.Where(v => v.Kind == kind))
                    .OrderBy(v => Array.IndexOf(kindOrder, v.Kind)).ThenBy(v => v.Order).ThenBy(v => v.Name, StringComparer.CurrentCultureIgnoreCase).ToList();
                var usable = new List<SheetViewInput>();
                foreach (SheetViewInput v in group)
                {
                    if (!(v.WidthMm > 0 && v.HeightMm > 0)) plan.Problems.Add("« " + v.Name + " » : taille de la vue inconnue, non placée.");
                    else if (!BestScale(v, plan.Format).HasValue) plan.Problems.Add("« " + v.Name + " » : trop grande pour le format " + plan.Format.Name + " même au 1:" + StandardScales.Last() + ".");
                    else usable.Add(v);
                }
                if (usable.Count == 0) continue;
                bool alone = options.Layout == SheetLayout.Single
                             || (options.Layout == SheetLayout.Auto && (kind == SheetViewKind.Plan || (kind == SheetViewKind.ThreeD && usable.Count == 1)));
                // 0.250.0 : 3D, details et types melanges : chaque vue a sa propre echelle, choisie pour tenir au moins a deux par feuille.
                bool own = !alone && !(options.Scale > 0) && (kind == SheetViewKind.ThreeD || kind == SheetViewKind.Detail || kind == SheetViewKind.Mixed);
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
                // Une vue seule : chaque vue a sa plus grande echelle (meme echelle pour tous les plans d'etage, par usage).
                // Regroupees : echelle qui remplit le mieux les feuilles (moins de feuilles, vues plus grandes).
                var pages = new List<(List<ViewPlacement> Views, int Scale)>();
                if (alone)
                {
                    foreach (SheetViewInput v in usable)
                    {
                        int s = v.FixedScale > 0 ? v.FixedScale.Value : options.Scale > 0 || kind == SheetViewKind.Plan ? scale : BestScale(v, plan.Format).Value;
                        pages.Add((new List<ViewPlacement> { Single(v, s, plan.Format) }, s));
                    }
                }
                else if (own)
                {
                    var scales = usable.ToDictionary(v => v, v => HalfScale(v, plan.Format));
                    pages.AddRange(Pack(usable, v => scales[v], plan.Format).Select(p => (p, p.Select(x => x.Scale).Distinct().Count() == 1 ? p[0].Scale : 0)));
                }
                else
                {
                    if (!(options.Scale > 0)) scale = FillingScale(usable, scale, plan.Format, options.Layout == SheetLayout.Grouped);
                    pages.AddRange(Pack(usable, scale, plan.Format).Select(p => (p, p.Select(x => x.Scale).Distinct().Count() == 1 ? p[0].Scale : 0)));
                }
                int n = 0;
                foreach (var page in pages)
                {
                    var sheet = new PlannedSheet { Kind = kind, Scale = page.Scale, Number = NextNumber(Prefix(kind), taken) };
                    sheet.Views.AddRange(page.Views);
                    n++;
                    sheet.Name = SheetName(kind, page.Views, n, pages.Count);
                    plan.Sheets.Add(sheet);
                }
            }
            return plan;
        }

        /// <summary>Titre de feuille : nom de la vue si elle est seule, sinon la famille (et les niveaux pour les plans).</summary>
        private static string SheetName(SheetViewKind kind, List<ViewPlacement> views, int n, int count)
        {
            if (views.Count == 1 && kind == SheetViewKind.Mixed) return views[0].View.Name ?? KindTitle(kind);
            if (views.Count == 1 && (kind != SheetViewKind.ThreeD || count > 1))
            {
                string word = kind == SheetViewKind.Plan ? "Plan" : kind == SheetViewKind.Section ? "Coupe" : kind == SheetViewKind.Elevation ? "Élévation"
                    : kind == SheetViewKind.Detail ? "Détail" : "Vue 3D";
                string name = views[0].View.Name ?? string.Empty;
                // « Coupe AA » reste « Coupe AA » (pas « Coupe — Coupe AA »).
                return name.StartsWith(word, StringComparison.CurrentCultureIgnoreCase) ? name : word + " — " + name;
            }
            if (kind == SheetViewKind.Plan && views.Count <= 3)
                return "Plans — " + string.Join(", ", views.Select(v => v.View.Name));
            string title = kind == SheetViewKind.Plan ? "Plans" : kind == SheetViewKind.ThreeD && views.Count > 1 ? "Vues 3D" : KindTitle(kind);
            return title + (count > 1 ? " (" + n + "/" + count + ")" : string.Empty);
        }

        /// <summary>Part de la zone de dessin occupee par les vues (0 a 1), sur l'ensemble des feuilles.</summary>
        public static double FillRatio(IEnumerable<List<ViewPlacement>> pages, PaperFormat f)
        {
            var list = pages.ToList();
            PaperRect area = DrawingAreas(f).OrderByDescending(a => a.W * a.H).FirstOrDefault();
            if (list.Count == 0 || area.W <= 0) return 0;
            return list.Sum(p => p.Sum(v => v.WidthMm * (v.HeightMm + TitleSpace))) / (list.Count * area.W * area.H);
        }

        /// <summary>
        /// Echelle des vues regroupees, en partant de la plus grande ou chaque vue tient et en essayant les 3 echelles suivantes.
        /// fewestSheets (disposition « plusieurs vues par feuille ») : le moins de feuilles possible, a la plus grande echelle
        /// qui y parvient. Sinon : l'echelle qui remplit le mieux les feuilles (une echelle plus petite n'est retenue que si
        /// elle fait gagner des feuilles).
        /// </summary>
        private static int FillingScale(List<SheetViewInput> views, int start, PaperFormat f, bool fewestSheets)
        {
            int best = start, bestPages = int.MaxValue;
            double bestFill = -1;
            foreach (int s in StandardScales.Where(x => x >= start).Take(4))
            {
                List<List<ViewPlacement>> pages = Pack(views, s, f);
                double fill = FillRatio(pages, f);
                bool better = fewestSheets
                    ? pages.Count < bestPages
                    : fill > bestFill + 1e-9;
                if (better) { best = s; bestPages = pages.Count; bestFill = fill; }
            }
            return best;
        }

        /// <summary>
        /// 0.250.1 : nom accepte par Revit (vues, feuilles) : sans { } [ ] : ; | &lt; &gt; ? ` ~ \ ni retour a la ligne.
        /// « {3D} » devient « 3D ». Jamais vide.
        /// </summary>
        public static string SafeName(string name)
        {
            const string bad = "{}[]:;|<>?`~\\";
            var sb = new System.Text.StringBuilder();
            foreach (char c in name ?? string.Empty)
            {
                if (bad.IndexOf(c) >= 0) continue;
                sb.Append(char.IsControl(c) ? ' ' : c);
            }
            string r = System.Text.RegularExpressions.Regex.Replace(sb.ToString(), @"\s+", " ").Trim();
            return r.Length == 0 ? "Vue" : r;
        }

        /// <summary>Premier numero libre « prefixe + 01, 02… » ; le numero rendu est ajoute aux numeros pris.</summary>
        public static string NextNumber(string prefix, HashSet<string> taken)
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
            return new ViewPlacement { View = v, CenterXMm = cx, CenterYMm = slotTop - vh / 2, WidthMm = w, HeightMm = vh, Scale = v.FixedScale ?? scale };
        }

        /// <summary>
        /// Range des vues de meme echelle (deja placees, par exemple) dans la zone de dessin : une liste par feuille ;
        /// la premiere est ce qui tient sur la feuille actuelle.
        /// </summary>
        public static List<List<ViewPlacement>> Arrange(IEnumerable<SheetViewInput> views, int scale, PaperFormat f) =>
            Pack((views ?? Enumerable.Empty<SheetViewInput>()).ToList(), scale, f);

        /// <summary>Rangees de vues de haut en bas ; une rangee qui descend au niveau du cartouche s'arrete a sa gauche.</summary>
        private static List<List<ViewPlacement>> Pack(List<SheetViewInput> views, int scale, PaperFormat f) =>
            Pack(views, v => v.FixedScale ?? scale, f);

        /// <summary>0.250.0 : rangement ou chaque vue a sa propre echelle.</summary>
        private static List<List<ViewPlacement>> Pack(List<SheetViewInput> views, Func<SheetViewInput, int> scaleOf, PaperFormat f)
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
                // Remplissage : l'espace libre est reparti entre les rangees (et au-dessus/au-dessous), puis entre les vues
                // d'une rangee, avec un ecart supplementaire plafonne ; le reste centre le bloc.
                const double maxExtra = 40;
                double usedH = rows.Sum(r => r.Max(x => x.H)) + Gap * (rows.Count - 1);
                double spareH = Math.Max(0, rowTops[0] - bottom - usedH);
                double ey = Math.Min(spareH / (rows.Count + 1), maxExtra);
                double y = rowTops[0] - (spareH - ey * (rows.Count - 1)) / 2;
                for (int r = 0; r < rows.Count; r++)
                {
                    double rowH = rows[r].Max(x => x.H);
                    double limit = WidthAt(rowTops[r] - rowH);
                    double used = rows[r].Sum(x => x.W) + Gap * (rows[r].Count - 1);
                    double spareW = Math.Max(0, limit - used);
                    double ex = Math.Min(spareW / (rows[r].Count + 1), maxExtra);
                    double x0 = left + (spareW - ex * (rows[r].Count - 1)) / 2;
                    foreach (var it in rows[r])
                    {
                        double vh = it.H - TitleSpace;
                        // Vues moins hautes que la rangee : centrees verticalement dans la rangee.
                        double top0 = y - (rowH - it.H) / 2;
                        page.Add(new ViewPlacement { View = it.V, CenterXMm = x0 + it.W / 2, CenterYMm = top0 - vh / 2, WidthMm = it.W, HeightMm = vh, Scale = scaleOf(it.V) });
                        x0 += it.W + Gap + ex;
                    }
                    y -= rowH + Gap + ey;
                }
                pages.Add(page);
                rows.Clear();
                rowTops.Clear();
            }

            double rowTop = top;
            foreach (SheetViewInput v in views)
            {
                var (w, h) = PaperSize(v, scaleOf(v));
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
                            pages.Add(new List<ViewPlacement> { Single(v, scaleOf(v), f) });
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

using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Security;
using System.Text;

namespace DanCI.BOQ.Export.Pdf
{
    /// <summary>
    /// Maquettes d'ecran annotees du guide utilisateur (SVG) : dessinees d'apres les vrais libelles des
    /// fenetres de l'extension, avec des pastilles numerotees renvoyant aux explications du guide.
    /// </summary>
    internal static class GuideMockups
    {
        private const int W = 760;
        private const string Dark = "#0F1B2D", Panel = "#16263D", Line = "#2A3F5C", Ink = "#E6EEF8", Muted = "#8FA3BF";
        private const string Cyan = "#00E5FF", Green = "#21E6A1", Orange = "#FF8A00", Badge = "#E8590C";
        private static readonly CultureInfo Inv = CultureInfo.InvariantCulture;

        /// <summary>Controle d'une barre d'outils : texte, genre (b = bouton, p = bouton principal, c = case, l = libelle, s = liste, i = saisie), pastille.</summary>
        internal readonly struct Ctl
        {
            public readonly string Text; public readonly char Kind; public readonly int Callout;
            public Ctl(string text, char kind = 'b', int callout = 0) { Text = text; Kind = kind; Callout = callout; }
        }

        internal static Ctl B(string t, int n = 0) => new Ctl(t, 'b', n);
        internal static Ctl Pr(string t, int n = 0) => new Ctl(t, 'p', n);
        internal static Ctl C(string t, int n = 0) => new Ctl(t, 'c', n);
        internal static Ctl L(string t, int n = 0) => new Ctl(t, 'l', n);
        internal static Ctl S(string t, int n = 0) => new Ctl(t, 's', n);
        internal static Ctl I(string t, int n = 0) => new Ctl(t, 'i', n);

        private static string E(string s) => SecurityElement.Escape(s ?? string.Empty);
        private static string F(double v) => v.ToString("0.#", Inv);
        private static double TextW(string s, double size) => (s ?? string.Empty).Length * size * 0.56;

        private sealed class Svg
        {
            public readonly StringBuilder Sb = new StringBuilder();
            public readonly List<(double X, double Y, int N)> Badges = new List<(double, double, int)>();
            public void Rect(double x, double y, double w, double h, string fill, string stroke = null, double r = 3) =>
                Sb.Append("<rect x='" + F(x) + "' y='" + F(y) + "' width='" + F(w) + "' height='" + F(h) + "' rx='" + F(r) + "' fill='" + fill + "'" +
                          (stroke != null ? " stroke='" + stroke + "' stroke-width='1'" : string.Empty) + "/>");
            public void Text(double x, double y, string t, double size, string fill, bool bold = false, string anchor = "start") =>
                Sb.Append("<text x='" + F(x) + "' y='" + F(y) + "' font-family='Lato' font-size='" + F(size) + "' fill='" + fill + "'" +
                          (bold ? " font-weight='bold'" : string.Empty) + (anchor != "start" ? " text-anchor='" + anchor + "'" : string.Empty) + ">" + E(t) + "</text>");
            public void Badge(double x, double y, int n) { if (n > 0) Badges.Add((x, y, n)); }
            public string Close(double height)
            {
                foreach (var b in Badges)
                {
                    Sb.Append("<circle cx='" + F(b.X) + "' cy='" + F(b.Y) + "' r='9' fill='" + Badge + "' stroke='white' stroke-width='1.5'/>");
                    Text(b.X, b.Y + 3.6, b.N.ToString(Inv), 10, "white", true, "middle");
                }
                return "<svg xmlns='http://www.w3.org/2000/svg' width='" + W + "' height='" + F(height) + "' viewBox='0 0 " + W + " " + F(height) + "'>" +
                       "<rect width='" + W + "' height='" + F(height) + "' fill='" + Dark + "'/>" + Sb + "</svg>";
            }
        }

        /// <summary>Barre de titre d'une fenetre.</summary>
        private static double TitleBar(Svg s, string title)
        {
            s.Rect(0, 0, W, 26, "#0A1322", null, 0);
            s.Text(12, 17, title, 11.5, Ink, true);
            foreach (var (x, c) in new[] { (W - 60, "#5C6B80"), (W - 40, "#5C6B80"), (W - 20, "#C0392B") })
                s.Sb.Append("<circle cx='" + x + "' cy='13' r='5' fill='" + c + "'/>");
            return 26;
        }

        /// <summary>Barre d'outils (passe a la ligne si besoin) ; renvoie la hauteur suivante.</summary>
        private static double Toolbar(Svg s, double y, IEnumerable<Ctl> controls)
        {
            double x = 10, rowH = 26;
            s.Rect(0, y, W, rowH + 8, Panel, null, 0);
            y += 4;
            foreach (Ctl c in controls)
            {
                double w = c.Kind == 'l' ? TextW(c.Text, 10) + 4 : c.Kind == 'c' ? TextW(c.Text, 10) + 22 : c.Kind == 's' ? Math.Max(90, TextW(c.Text, 10) + 26) :
                           c.Kind == 'i' ? Math.Max(60, TextW(c.Text, 10) + 14) : TextW(c.Text, 10) + 18;
                if (x + w > W - 8)
                {
                    x = 10; y += rowH + 4;
                    s.Rect(0, y - 4, W, rowH + 8, Panel, null, 0);
                }
                switch (c.Kind)
                {
                    case 'l': s.Text(x, y + 17, c.Text, 10, Muted); break;
                    case 'c':
                        s.Rect(x, y + 7, 12, 12, "#0B2440", Cyan, 2);
                        s.Sb.Append("<path d='M" + F(x + 2.5) + " " + F(y + 13) + " l3 3 l5 -6' stroke='" + Cyan + "' stroke-width='1.8' fill='none'/>");
                        s.Text(x + 17, y + 17, c.Text, 10, Ink); break;
                    case 's':
                        s.Rect(x, y + 3, w, 20, "#0B2440", Line, 3);
                        s.Text(x + 7, y + 17, c.Text, 10, Ink);
                        s.Sb.Append("<path d='M" + F(x + w - 14) + " " + F(y + 11) + " l4 5 l4 -5' stroke='" + Muted + "' fill='none'/>"); break;
                    case 'i':
                        s.Rect(x, y + 3, w, 20, "#FFFFFF", "#9FB3C8", 2);
                        s.Text(x + 6, y + 17, c.Text, 10, "#1A2533"); break;
                    default:
                        s.Rect(x, y + 3, w, 20, c.Kind == 'p' ? "#0B6E99" : "#1E3554", c.Kind == 'p' ? Cyan : Line, 4);
                        s.Text(x + w / 2, y + 17, c.Text, 10, Ink, c.Kind == 'p', "middle"); break;
                }
                s.Badge(x + w - 2, y + 2, c.Callout);
                x += w + 8;
            }
            return y + rowH + 6;
        }

        /// <summary>Tableau : en-tetes, lignes (une ligne commencant par « # » = bandeau de lot / niveau).</summary>
        private static double Table(Svg s, double y, double[] widths, string[] head, IEnumerable<string[]> rows, Dictionary<int, int> columnCallouts = null, int inputColumn = -1)
        {
            double total = widths.Sum(), scale = (W - 20) / total, x0 = 10;
            double x = x0;
            s.Rect(x0, y, W - 20, 20, "#1F4E79", null, 0);
            for (int i = 0; i < head.Length; i++)
            {
                double w = widths[i] * scale;
                s.Text(x + 5, y + 14, head[i], 9.5, "white", true);
                if (columnCallouts != null && columnCallouts.TryGetValue(i, out int n)) s.Badge(x + w - 6, y, n);
                x += w;
            }
            y += 20;
            int k = 0;
            foreach (string[] r in rows)
            {
                if (r.Length > 0 && r[0].StartsWith("#", StringComparison.Ordinal))
                {
                    s.Rect(x0, y, W - 20, 19, "#16324F", null, 0);
                    s.Text(x0 + 6, y + 13.5, r[0].Substring(1), 9.5, Cyan, true);
                    y += 19;
                    continue;
                }
                s.Rect(x0, y, W - 20, 18, k++ % 2 == 0 ? "#132238" : "#172A44", null, 0);
                x = x0;
                for (int i = 0; i < head.Length && i < r.Length; i++)
                {
                    double w = widths[i] * scale;
                    if (i == inputColumn) s.Rect(x + 3, y + 2, w - 6, 14, "#FFFFFF", "#9FB3C8", 2);
                    string txt = r[i] ?? string.Empty;
                    int max = (int)(w / (9 * 0.52));
                    if (txt.Length > max) txt = txt.Substring(0, Math.Max(1, max - 1)) + "…";
                    string color = i == inputColumn ? "#1A2533" : txt.StartsWith("À", StringComparison.Ordinal) || txt.StartsWith("à ", StringComparison.Ordinal) ? Orange :
                                   txt == "Mesuré" ? Green : txt == "Estimé" ? "#FFC233" : Ink;
                    s.Text(x + 5, y + 13, txt, 9, color);
                    x += w;
                }
                y += 18;
            }
            return y + 6;
        }

        private static double Note(Svg s, double y, string text, int callout = 0)
        {
            s.Text(12, y + 12, text, 9.5, Muted);
            s.Badge(14 + TextW(text, 9.5), y + 4, callout);
            return y + 18;
        }

        // ================================================================ ecrans

        public static string Ribbon()
        {
            var s = new Svg();
            s.Rect(0, 0, W, 24, "#2B3A4F", null, 0);
            double tx = 10;
            foreach (string t in new[] { "Fichier", "Architecture", "Structure", "Systèmes", "Insérer", "Annoter", "Vue", "Gérer", "Compléments", "DanCI" })
            {
                bool on = t == "DanCI";
                double w = TextW(t, 10) + 16;
                if (on) s.Rect(tx, 2, w, 22, "#F3F6FA", null, 2);
                s.Text(tx + w / 2, 16, t, 10, on ? "#1F4E79" : "#DCE4EE", on, "middle");
                if (on) s.Badge(tx + w - 2, 4, 1);
                tx += w + 2;
            }
            s.Rect(0, 24, W, 96, "#F3F6FA", null, 0);
            string[] buttons = { "Métré & BOQ", "Paramètres projet", "Tableau de bord", "Diagramme 3D", "Diagnostic métré", "Autotest", "À propos" };
            double x = 14;
            for (int i = 0; i < buttons.Length; i++)
            {
                double w = 92;
                s.Rect(x, 32, w, 62, i == 0 ? "#DDEBFF" : "#FFFFFF", "#B8C7D9", 4);
                s.Rect(x + w / 2 - 14, 38, 28, 24, i == 0 ? "#1F4E79" : "#2E75B6", null, 3);
                s.Text(x + w / 2, 80, buttons[i], 9.5, "#1A2533", i == 0, "middle");
                s.Badge(x + w - 4, 34, i + 2);
                x += w + 10;
            }
            s.Text(W / 2.0 - 40, 112, "Métré & BOQ", 9.5, "#5A6B80", false, "middle");
            return s.Close(122);
        }

        /// <summary>Etape du travail de chaque page (navigation laterale de la fenetre, 0.108.0).</summary>
        private static readonly Dictionary<string, string> PageGroups = new Dictionary<string, string>
        {
            { "Tableau de bord", "PILOTAGE" }, { "BOQ", "ÉTAPE 2 · MÉTRÉ" }, { "Audit (12)", "ÉTAPE 1 · MAQUETTE" }, { "Forfaits", "ÉTAPE 2 · MÉTRÉ" },
            { "Bordereau des prix (BPU)", "ÉTAPE 3 · PRIX & DEVIS" }, { "BOQ descriptif", "ÉTAPE 2 · MÉTRÉ" }, { "Temps unitaires", "ÉTAPE 3 · PRIX & DEVIS" },
            { "Sous-détail des prix", "ÉTAPE 3 · PRIX & DEVIS" }, { "Planning (138 j)", "ÉTAPE 4 · PLANNING" }, { "Paramètres du projet", "PROJET" }
        };

        /// <summary>Navigation laterale : etapes numerotees et leurs pages.</summary>
        private static readonly (string Step, string[] Pages)[] Nav =
        {
            ("PILOTAGE", new[] { "Tableau de bord" }),
            ("1  MAQUETTE", new[] { "Audit (12)", "Matériaux (24)", "Exclus (3)" }),
            ("2  MÉTRÉ", new[] { "BOQ", "Par niveau (4)", "BOQ descriptif", "Forfaits" }),
            ("3  PRIX & DEVIS", new[] { "Bordereau des prix (BPU)", "Sous-détail des prix", "Temps unitaires", "Validation et visas" }),
            ("4  PLANNING", new[] { "Planning (138 j)" }),
            ("5  CHANTIER", new[] { "Suivi de chantier", "Situations de travaux" })
        };

        /// <summary>Icone et couleur d'une page de la navigation (memes traces que la fenetre).</summary>
        private static (string Icon, string Color) PageIcon(string page)
        {
            string p = page.Split(' ')[0];
            switch (p)
            {
                case "Tableau": return (DanCI.BOQ.Core.Model.UiIcons.Dashboard, "#00E5FF");
                case "Audit": return (DanCI.BOQ.Core.Model.UiIcons.Audit, "#FFC233");
                case "Matériaux": return (DanCI.BOQ.Core.Model.UiIcons.Materials, "#2DD4BF");
                case "Exclus": return (DanCI.BOQ.Core.Model.UiIcons.Excluded, "#FF5CA8");
                case "BOQ": return page == "BOQ descriptif" ? (DanCI.BOQ.Core.Model.UiIcons.Descriptive, "#9AD0FF") : (DanCI.BOQ.Core.Model.UiIcons.Boq, "#21E6A1");
                case "Par": return (DanCI.BOQ.Core.Model.UiIcons.Levels, "#A3E635");
                case "Forfaits": return (DanCI.BOQ.Core.Model.UiIcons.Lumpsum, "#B388FF");
                case "Bordereau": return (DanCI.BOQ.Core.Model.UiIcons.Prices, "#FFD54F");
                case "Sous-détail": return (DanCI.BOQ.Core.Model.UiIcons.SubDetail, "#8BE28B");
                case "Temps": return (DanCI.BOQ.Core.Model.UiIcons.Times, "#FFB86B");
                case "Validation": return (DanCI.BOQ.Core.Model.UiIcons.Validation, "#4DA3FF");
                case "Planning": return (DanCI.BOQ.Core.Model.UiIcons.Planning, "#FF7A59");
                case "Suivi": return (DanCI.BOQ.Core.Model.UiIcons.Tracking, "#3DDC84");
                case "Situations": return (DanCI.BOQ.Core.Model.UiIcons.Situations, "#5CC8FF");
                default: return (DanCI.BOQ.Core.Model.UiIcons.Settings, "#FF8A00");
            }
        }

        /// <summary>Bandeau de marque de la fenetre : DanCI, projet, actions principales.</summary>
        private static double BrandBar(Svg s, double y, bool numbered)
        {
            int n(int v) => numbered ? v : 0;
            s.Rect(0, y, W, 40, "#14295A", null, 0);
            s.Rect(0, y + 38, W, 2, Cyan, null, 0);
            // Marque : tuile degradee et batiment a etages.
            s.Sb.Append("<defs><linearGradient id='mk' x1='0' y1='0' x2='1' y2='1'><stop offset='0' stop-color='#00E5FF'/><stop offset='1' stop-color='#7C5CFF'/></linearGradient></defs>");
            s.Sb.Append("<rect x='10' y='" + F(y + 7) + "' width='26' height='26' rx='7' fill='url(#mk)'/>");
            s.Sb.Append("<path transform='translate(16," + F(y + 13) + ") scale(0.5833)' d='" + DanCI.BOQ.Core.Model.UiIcons.Levels + "' fill='#0B1730'/>");
            s.Text(42, y + 26, "DanCI", 19, "white");
            s.Text(100, y + 18, "MÉTRÉ & BOQ", 8.5, "#6FD3E6", true);
            s.Text(100, y + 30, "Dan Consult Intelligence", 8, "#9FB4D6");
            s.Text(218, y + 18, "Immeuble R+3 Gombe", 8.5, "#D6E4F7");
            s.Text(218, y + 30, "Analyse : 134 lignes", 8, "#8FA6C8");
            double x = W - 10;
            foreach (var (t, kind, c) in new[] { ("Exporter Excel / PDF / Word", 'g', 4), ("Aperçu…", 'v', 3), ("IFC…", 'b', 0), ("Analyser", 'p', 2) })
            {
                double w = TextW(t, 9.5) + 18;
                x -= w;
                string fill = kind == 'p' ? "#0B6E99" : kind == 'g' ? "#17694F" : kind == 'v' ? "#3B2F7A" : "#1E3554";
                s.Rect(x, y + 9, w, 22, fill, kind == 'p' ? Cyan : Line, 4);
                s.Text(x + w / 2, y + 24, t, 9.5, Ink, kind == 'p' || kind == 'g', "middle");
                s.Badge(x + w - 2, y + 8, n(c));
                x -= 6;
            }
            return y + 40;
        }

        /// <summary>Fil d'Ariane au-dessus de la page : etape, page.</summary>
        private static double Breadcrumb(Svg s, double x, double y, double w, string page)
        {
            s.Rect(x, y, w, 24, "#13233C", Line, 4);
            var (icon, color) = PageIcon(page);
            s.Sb.Append("<rect x='" + F(x + 5) + "' y='" + F(y + 3) + "' width='18' height='18' rx='5' fill='" + color + "'/>");
            s.Sb.Append("<path transform='translate(" + F(x + 8) + "," + F(y + 6) + ") scale(0.5)' d='" + icon + "' fill='#0B1730'/>");
            string group = PageGroups.TryGetValue(page, out string g) ? g : string.Empty;
            s.Text(x + 30, y + 16, group, 8.5, "#6FD3E6", true);
            s.Text(x + 40 + TextW(group, 8.5) * 1.12, y + 16.5, "›  " + page, 11, Ink, true);
            // Progression : etape n sur 5 (pastille allongee sur l'etape en cours).
            if (group.StartsWith("ÉTAPE ", StringComparison.Ordinal) && int.TryParse(group.Substring(6, 1), out int step))
            {
                double dx = x + w - 8;
                for (int n = 5; n >= 1; n--)
                {
                    double dw = n == step ? 16 : 6;
                    dx -= dw;
                    s.Sb.Append("<rect x='" + F(dx) + "' y='" + F(y + 9) + "' width='" + F(dw) + "' height='6' rx='3' fill='" + color + "' fill-opacity='" + (n <= step ? "1" : "0.25") + "'/>");
                    dx -= 3;
                }
                s.Text(dx - 4, y + 15.5, "ÉTAPE " + step + " SUR 5", 7.5, Muted, true, "end");
            }
            return y + 28;
        }

        /// <summary>
        /// En-tete d'une page de la fenetre : bandeau de marque puis fil d'Ariane (la navigation laterale
        /// n'est dessinee que sur la figure de la fenetre complete).
        /// </summary>
        private static double MainHeader(Svg s, string activeTab, bool numbered, int tabCallout = 0)
        {
            double y = TitleBar(s, "DanCI — Métré & BOQ · Immeuble R+3 Gombe");
            y = BrandBar(s, y, numbered);
            return Breadcrumb(s, 0, y + 2, W, activeTab);
        }

        public static string MainWindow()
        {
            var s = new Svg();
            double y = TitleBar(s, "DanCI — Métré & BOQ · Immeuble R+3 Gombe");
            y = BrandBar(s, y, true);
            y = Toolbar(s, y + 2, new[]
            {
                L("Portée :"), S("Modèle entier", 1), S("Niveaux", 0), L("Phase :"), S("Nouvelle construction", 6),
                C("Démolitions", 7), S("Liens RVT", 8)
            });

            // Navigation laterale
            double side = 172, top = y + 4, ny = top;
            int sideRect = s.Sb.Length; // fond de la colonne, insere a la fin (hauteur connue alors)
            ny += 2;
            foreach (var (step, pages) in Nav)
            {
                ny += 13;
                s.Text(14, ny, step, 8, "#6FD3E6", true);
                ny += 3;
                foreach (string page in pages)
                {
                    bool on = page == "Tableau de bord";
                    var (icon, color) = PageIcon(page);
                    if (on)
                    {
                        s.Rect(10, ny + 0.5, side - 12, 16, "#1F4170", null, 4);
                        s.Rect(10, ny + 3.5, 3, 10, color, null, 1.5);
                    }
                    // Tuile d'icone : teinte de la page, pleine sur la page affichee (comme dans la fenetre).
                    s.Sb.Append("<rect x='16' y='" + F(ny + 1.5) + "' width='14' height='14' rx='4' fill='" + color + "' fill-opacity='" + (on ? "1" : "0.18") + "'/>");
                    s.Sb.Append("<path transform='translate(18," + F(ny + 3.5) + ") scale(0.4167)' d='" + icon + "' fill='" + (on ? "#0B1730" : color) + "'/>");
                    s.Text(36, ny + 12, page, 9, on ? "white" : Ink, on);
                    ny += 17;
                }
            }
            s.Badge(side - 4, top + 34, 14);
            ny += 8;
            s.Text(14, ny + 10, "Paramètres du projet", 9.5, Ink);
            ny += 20;
            // Carte bibliotheque de prix
            s.Rect(10, ny, side - 12, 58, "#182C4A", Line, 5);
            s.Text(18, ny + 13, "BIBLIOTHÈQUE DE PRIX", 8, "#6FD3E6", true);
            s.Rect(18, ny + 19, side - 28, 15, "#5C4A12", "#FFD54F", 3);
            s.Text(18 + (side - 28) / 2, ny + 30, "Saisir les prix…", 8.5, Ink, false, "middle");
            s.Badge(side - 8, ny + 20, 10);
            s.Rect(18, ny + 38, (side - 32) / 2, 15, "#1E3554", Line, 3);
            s.Text(18 + (side - 32) / 4, ny + 49, "Choisir…", 8.5, Ink, false, "middle");
            s.Rect(22 + (side - 32) / 2, ny + 38, (side - 32) / 2, 15, "#1E3554", Line, 3);
            s.Text(22 + 3 * (side - 32) / 4, ny + 49, "Installation", 8.5, Ink, false, "middle");
            s.Badge(side - 8, ny + 40, 9);
            ny += 64;
            // Carte outils Revit
            s.Rect(10, ny, side - 12, 74, "#182C4A", Line, 5);
            s.Text(18, ny + 13, "DANS REVIT", 8, "#6FD3E6", true);
            double bx = 18;
            foreach (string t in new[] { "Lot", "Statut", "Prix" })
            {
                s.Rect(bx, ny + 19, 44, 15, "#5A3410", "#FF8A00", 3);
                s.Text(bx + 22, ny + 30, t, 8.5, Ink, false, "middle");
                bx += 48;
            }
            s.Badge(side - 8, ny + 20, 11);
            s.Rect(18, ny + 38, side - 28, 14, "#1E3554", Line, 3);
            s.Text(24, ny + 48, "Nomenclatures · Diagramme", 8.5, Ink);
            s.Badge(side - 8, ny + 39, 12);
            s.Rect(18, ny + 55, side - 28, 14, "#1E3554", Line, 3);
            s.Text(24, ny + 65, "Écrire les codes dans le modèle", 8.5, Ink);
            s.Badge(side - 8, ny + 56, 5);
            ny += 80;
            s.Sb.Insert(sideRect, "<rect x='4' y='" + F(top) + "' width='" + F(side) + "' height='" + F(ny - top) + "' rx='6' fill='#13233C' stroke='" + Line + "' stroke-width='1'/>");

            // Page : fil d'Ariane et tableau de bord
            double cx = side + 10, cw = W - cx - 4;
            double py = Breadcrumb(s, cx, top, cw, "Tableau de bord");
            string[] tiles = { "NOTE DE SANTÉ  82/100", "PRIX À SAISIR  3", "VOYANTS  2 alertes", "PARETO" };
            double tx = cx;
            for (int i = 0; i < tiles.Length; i++)
            {
                double tw = (cw - 18) / 4;
                s.Rect(tx, py + 4, tw, 64, Panel, Line, 6);
                s.Text(tx + 8, py + 22, tiles[i], 9, Cyan, true);
                s.Rect(tx + 8, py + 38, tw - 16, 8, "#0B2440", null, 3);
                s.Rect(tx + 8, py + 38, Math.Min(tw - 16, 30 + tiles[i].Length * 2.5), 8, Green, null, 3);
                tx += tw + 6;
            }
            double panelH = Math.Max(200, ny - (py + 76));
            s.Rect(cx, py + 76, cw, panelH, Panel, Line, 6);
            s.Text(cx + 10, py + 94, "RÉPARTITION PAR LOT", 9, Cyan, true);
            double ly = py + 108;
            foreach (var (lot, share) in new[] { ("03 Gros œuvre", 0.62), ("05 Maçonnerie", 0.18), ("08 Revêtements", 0.11), ("01 Terrassements", 0.06), ("07 Menuiseries", 0.03) })
            {
                s.Text(cx + 10, ly + 9, lot, 9, Ink);
                s.Rect(cx + 120, ly + 1, (cw - 140) * share, 10, Green, null, 3);
                ly += 22;
            }
            s.Text(cx + 10, py + 76 + panelH - 12, "Cliquez sur une tuile, un lot ou un voyant pour ouvrir le détail.", 9, Muted);

            // Pied de devis : totaux en tuiles
            double fy = Math.Max(ny, py + 76 + panelH) + 6;
            s.Rect(0, fy, W, 40, Panel, null, 0);
            double fx = 10;
            foreach (var (label, value, strong) in new[] { ("TOTAL TRAVAUX HT", "412 860 USD", false), ("TOTAL HT", "433 503 USD", false), ("TVA 16 %", "69 361 USD", false), ("TOTAL TTC", "502 864 USD", true) })
            {
                double fw = strong ? 150 : 128;
                s.Rect(fx, fy + 5, fw, 30, strong ? "#1F4A2A" : "#14223F", strong ? Green : Line, 5);
                s.Text(fx + 8, fy + 16, label, 7.5, Muted, true);
                s.Text(fx + 8, fy + 29, value, strong ? 11 : 10, strong ? Green : Ink, true);
                fx += fw + 8;
            }
            s.Badge(fx - 6, fy + 6, 13);
            return s.Close(fy + 42);
        }

        public static string BoqTab()
        {
            var s = new Svg();
            double y = MainHeader(s, "BOQ", false);
            y = Toolbar(s, y, new[] { L("Présentation :"), C("Par niveau (niveaux puis lots)", 1), B("Par lot"), B("Afficher tous les lots", 2), C("Fouilles en 3D", 3) });
            y = Table(s, y + 4, new double[] { 7, 34, 5, 9, 9, 9, 11, 8 },
                new[] { "N°", "Désignation", "Unité", "Qté nette", "Quantité", "PU", "Montant", "Statut" },
                new[]
                {
                    new[] { "#NIVEAU RDC (cote 0,00 m) — Lot 03 Gros œuvre / Superstructure" },
                    new[] { "03.01", "Béton armé dosé à 350 kg/m³ pour poteaux", "m³", "16,00", "16,80", "185,00", "3 108,00", "Mesuré" },
                    new[] { "03.02", "Béton armé dosé à 350 kg/m³ pour poutres", "m³", "22,40", "23,52", "185,00", "4 351,20", "Mesuré" },
                    new[] { "03.05", "Armatures HA (ratio 100 kg/m³)", "kg", "1 600", "1 680", "1,45", "2 436,00", "Estimé" },
                    new[] { "#NIVEAU RDC — Lot 05 Maçonnerie" },
                    new[] { "05.01", "Maçonnerie de blocs creux ép. 15", "m²", "312,50", "321,88", "", "", "À chiffrer" }
                }, new Dictionary<int, int> { { 4, 4 }, { 7, 5 } });
            y = Note(s, y, "Double-clic sur une ligne : sélectionner et zoomer ses éléments dans Revit. Le détail (éléments, méthode, hypothèse) s'affiche dessous.", 6);
            return s.Close(y + 4);
        }

        public static string AuditTab()
        {
            var s = new Svg();
            double y = MainHeader(s, "Audit (12)", false);
            y = Table(s, y + 6, new double[] { 9, 18, 6, 60 }, new[] { "Gravité", "Code", "Élém.", "Constat" },
                new[]
                {
                    new[] { "Erreur", "PHASE_ABSENTE_DU_LIEN", "—", "Le lien « Structure.rvt » n'a pas de phase « Nouvelle construction » : toutes phases comptées." },
                    new[] { "Avertissement", "PIECE_NON_FERMEE", "1", "Pièce 12 « Cuisine » non fermée (surface nulle) : contour à compléter." },
                    new[] { "Avertissement", "MATERIAU_PAR_DEFAUT", "4", "Éléments au matériau « Par défaut » : classe de béton inconnue." },
                    new[] { "Info", "LIEN_IMBRIQUE", "—", "Le lien « Archi.rvt » contient lui-même des liens : ils ne sont PAS métrés." }
                }, new Dictionary<int, int> { { 0, 1 }, { 3, 2 } });
            Toolbar(s, y, new[] { B("Sélectionner", 3) });
            return s.Close(y + 40);
        }

        public static string ForfaitsTab()
        {
            var s = new Svg();
            double y = MainHeader(s, "Forfaits", false);
            y = Note(s, y + 2, "Lignes non métrables (installation de chantier, études, essais…), conservées dans le fichier projet.");
            y = Table(s, y, new double[] { 6, 9, 30, 6, 8, 9, 7, 25 }, new[] { "Lot", "Code", "Désignation", "Unité", "Quantité", "PU", "Devise", "Justification" },
                new[]
                {
                    new[] { "00", "00.01", "Installation de chantier", "Ff", "1", "8 500,00", "USD", "Clôture, bureau, branchements" },
                    new[] { "00", "00.02", "Études d'exécution", "Ff", "1", "4 200,00", "USD", "Devis BET du 12/10" }
                }, new Dictionary<int, int> { { 2, 1 }, { 7, 2 } }, 4);
            y = Toolbar(s, y, new[] { B("Ajouter", 3), B("Supprimer"), Pr("Enregistrer et recalculer", 4) });
            return s.Close(y + 4);
        }

        public static string BpuTab()
        {
            var s = new Svg();
            double y = MainHeader(s, "Bordereau des prix (BPU)", false);
            y = Toolbar(s, y, new[] { C("Seulement les lignes à chiffrer", 1), Pr("Enregistrer les prix et recalculer", 4) });
            y = Table(s, y + 4, new double[] { 7, 36, 5, 9, 5, 10, 28 }, new[] { "N°", "Désignation (article, puis – variantes)", "Unité", "Quantité", "Élém.", "PU", "Origine du prix" },
                new[]
                {
                    new[] { "#Lot 03 — Gros œuvre / Superstructure" },
                    new[] { "03.01", "Béton armé pour poteaux", "m³", "64,00", "48", "185,00", "Bibliothèque du projet" },
                    new[] { "03.01", "– Poteau béton : 30x30 · Béton C25/30", "m³", "41,20", "31", "190,00", "Prix propre à la variante" },
                    new[] { "#Lot 05 — Maçonnerie" },
                    new[] { "05.01", "Maçonnerie de blocs creux ép. 15", "m²", "1 287,0", "96", "", "À chiffrer" }
                }, new Dictionary<int, int> { { 1, 2 }, { 5, 3 } }, 5);
            return s.Close(y + 6);
        }

        public static string SubDetailTab()
        {
            var s = new Svg();
            double y = MainHeader(s, "Sous-détail des prix", false);
            double top = y + 6;
            // Colonne gauche : hypotheses
            s.Rect(8, top, 250, 250, Panel, Line, 4);
            s.Text(18, top + 18, "Hypothèses du projet", 10.5, Ink, true);
            string[] labels = { "Taux horaire chargé (par heure)", "Matériel (% de la main-d'œuvre)", "Frais de chantier (%)", "Frais généraux (%)", "Aléas (%)", "Bénéfice (%)" };
            string[] values = { "3,50", "8", "6", "10", "3", "8" };
            for (int i = 0; i < labels.Length; i++)
            {
                s.Text(18, top + 40 + i * 20, labels[i], 9, Ink);
                s.Rect(192, top + 28 + i * 20, 56, 16, "#FFFFFF", "#9FB3C8", 2);
                s.Text(198, top + 40 + i * 20, values[i], 9, "#1A2533");
            }
            s.Badge(248, top + 30, 1);
            s.Badge(248, top + 70, 2);
            s.Text(18, top + 168, "K = 1,286", 11, Cyan, true);
            s.Badge(80, top + 158, 3);
            s.Text(18, top + 190, "Prix d'achat des matériaux", 10, Ink, true);
            s.Rect(18, top + 198, 230, 16, "#FFFFFF", "#9FB3C8", 2);
            s.Text(22, top + 210, "Ciment  kg   0,22   12 article(s)", 9, "#1A2533");
            s.Rect(18, top + 216, 230, 16, "#FFFFFF", "#9FB3C8", 2);
            s.Text(22, top + 228, "Bloc-porte — Porte : 90x210   U   ", 9, Orange);
            s.Badge(248, top + 200, 4);
            // Boutons
            s.Rect(8, top + 258, 250, 22, "#0B6E99", Cyan, 4);
            s.Text(133, top + 273, "Enregistrer et recalculer", 10, Ink, true, "middle");
            s.Badge(256, top + 258, 5);
            s.Rect(8, top + 284, 250, 22, "#1E3554", Line, 4);
            s.Text(133, top + 299, "Donner le prix calculé aux articles sans prix", 9.5, Ink, false, "middle");
            s.Badge(256, top + 284, 6);
            // Tableau a droite
            var sub = new Svg();
            double ty = top;
            string[] head = { "N°", "M.O./u", "Mat./u", "Matér./u", "DÉB. SEC", "P.V./u", "PU act.", "Écart", "À renseigner" };
            double[] wd = { 40, 50, 50, 50, 56, 52, 50, 40, 100 };
            double x = 266;
            s.Rect(266, ty, W - 274, 20, "#1F4E79", null, 0);
            for (int i = 0; i < head.Length; i++) { s.Text(x + 3, ty + 14, head[i], 8.5, "white", true); x += wd[i] * (W - 274) / wd.Sum(); }
            string[][] rows =
            {
                new[] { "03.01", "28,00", "96,40", "2,24", "126,64", "162,86", "185,00", "+13,6", "complet" },
                new[] { "05.01", "4,20", "9,85", "0,34", "14,39", "18,51", "—", "—", "complet" },
                new[] { "07.01", "11,20", "—", "0,90", "—", "—", "—", "—", "prix d'achat : Bloc-porte…" }
            };
            ty += 20;
            foreach (var r in rows)
            {
                x = 266;
                s.Rect(266, ty, W - 274, 18, "#132238", null, 0);
                for (int i = 0; i < r.Length; i++) { s.Text(x + 3, ty + 13, r[i], 8.5, r[i].StartsWith("prix", StringComparison.Ordinal) ? Orange : Ink); x += wd[i] * (W - 274) / wd.Sum(); }
                ty += 18;
            }
            s.Badge(W - 120, top, 7);
            s.Badge(W - 186, top, 8);
            return s.Close(top + 316);
        }

        public static string PlanningTab()
        {
            var s = new Svg();
            double y = MainHeader(s, "Planning (138 j)", false);
            y = Toolbar(s, y, new[]
            {
                L("Zoom :"), S("Semaine"), L("Date :"), I("12/04/27", 1), Pr("Studio 4D", 2), B("Voir dans Revit à cette date", 3), B("Réinitialiser le planning", 4),
                B("Figer la référence", 5), B("Effacer la référence"), Pr("Exporter vers MS Project / Primavera…", 6)
            });
            y = Toolbar(s, y, new[] { L("Filtrer :"), S("Tous les niveaux", 7), S("Tous les lots"), C("Chemin critique seulement"), C("Sous-tâches", 8), C("Afficher les liens", 9) });
            // Gantt
            string[] head = { "Réel %", "Tâche (lot · niveau)", "Durée", "Début", "Fin", "Marge" };
            double[] wd = { 40, 170, 40, 58, 58, 36 };
            double x = 10, gx = 10 + wd.Sum() + 6, gw = W - gx - 10;
            s.Rect(10, y + 4, W - 20, 20, "#1F4E79", null, 0);
            foreach (var (h, i) in head.Select((h, i) => (h, i))) { s.Text(x + 3, y + 18, h, 9, "white", true); x += wd[i]; }
            for (int wk = 0; wk < 10; wk++) s.Text(gx + wk * gw / 10 + 2, y + 18, "S" + (wk + 1), 8.5, "white");
            var tasks = new[]
            {
                ("100", "Lot 00 · Installation de chantier", 10, 0, 10, false), ("60", "Lot 01 · Terrassements", 12, 10, 12, true),
                ("", "Lot 02 · Fondations", 16, 22, 16, true), ("", "   - Coffrage des semelles", 5, 22, 5, false), ("", "   - Ferraillage", 5, 27, 5, false),
                ("", "   - Béton des semelles", 6, 32, 6, false), ("", "Lot 03 — RDC · Gros œuvre", 17, 38, 17, true), ("", "Lot 05 — RDC · Maçonnerie", 9, 58, 9, false)
            };
            double ty = y + 24;
            foreach (var t in tasks)
            {
                x = 10;
                s.Rect(10, ty, W - 20, 18, "#132238", null, 0);
                string[] cells = { t.Item1, t.Item2, t.Item3 + " j", "j " + t.Item4, "j " + (t.Item4 + t.Item5), t.Item6 ? "0" : "4" };
                for (int i = 0; i < cells.Length; i++)
                {
                    if (i == 0 || i == 2 || i == 3) s.Rect(x + 2, ty + 2, wd[i] - 4, 14, "#FFFFFF", "#9FB3C8", 2);
                    s.Text(x + 4, ty + 13, cells[i], 8.5, i == 0 || i == 2 || i == 3 ? "#1A2533" : Ink);
                    x += wd[i];
                }
                double bx = gx + t.Item4 * gw / 70, bw = Math.Max(3, t.Item5 * gw / 70);
                s.Rect(bx, ty + 4, bw, 10, t.Item6 ? "#E5484D" : t.Item2.StartsWith("   -", StringComparison.Ordinal) ? "#4DA3FF" : Green, null, 2);
                ty += 18;
            }
            s.Sb.Append("<line x1='" + F(gx + 30 * gw / 70) + "' y1='" + F(y + 4) + "' x2='" + F(gx + 30 * gw / 70) + "' y2='" + F(ty) + "' stroke='" + Green + "' stroke-width='2'/>");
            s.Badge(14 + 40 - 6, y + 4, 10);
            s.Badge(10 + 40 + 170 + 40 - 6, y + 4, 11);
            s.Badge(10 + 40 + 170 + 40 + 58 - 6, y + 4, 12);
            s.Badge(gx + 30 * gw / 70, y + 4, 13);
            return s.Close(ty + 10);
        }

        public static string SettingsTab()
        {
            var s = new Svg();
            double y = MainHeader(s, "Paramètres du projet", false);
            string[] sub = { "Identité du projet", "Modèles de devis", "Client", "Notre entreprise", "Devis : TVA, devise", "Prix unitaires", "Réglages du métré", "Échéancier", "Page de garde", "Interface" };
            for (int i = 0; i < sub.Length; i++)
            {
                bool on = sub[i] == "Réglages du métré";
                s.Rect(8, y + 6 + i * 24, 150, 22, on ? "#1E3554" : Panel, on ? Cyan : null, 3);
                s.Text(16, y + 21 + i * 24, sub[i], 9.5, on ? Cyan : Ink, on);
            }
            s.Badge(156, y + 6 + 6 * 24, 1);
            double fx = 172, fy = y + 8;
            s.Text(fx, fy + 12, "Réglages du métré (propres à ce projet)", 11, Ink, true);
            var rows = new (string Label, string Value, int N)[]
            {
                ("Niveau du terrain naturel :", "RDC    décalage (m) : -0,45", 2), ("Coefficient de foisonnement :", "1,25", 3),
                ("Décapage de terre végétale, épaisseur (m) :", "0,20", 4), ("Fouille en pleine masse sous les sous-sols", "oui (case cochée)", 0),
                ("Épaisseur du hérisson (m) :", "0,15", 5), ("Estimer les finitions que la maquette ne modélise pas", "oui (case cochée)", 6),
                ("Hauteur de faïence des pièces humides (m) :", "2,10", 7)
            };
            for (int i = 0; i < rows.Length; i++)
            {
                double ry = fy + 32 + i * 26;
                s.Text(fx, ry + 12, rows[i].Label, 9.5, Ink);
                s.Rect(fx + 300, ry, 200, 18, "#FFFFFF", "#9FB3C8", 2);
                s.Text(fx + 306, ry + 13, rows[i].Value, 9.5, "#1A2533");
                s.Badge(fx + 498, ry, rows[i].N);
            }
            double by = fy + 32 + rows.Length * 26 + 10;
            s.Rect(fx, by, 240, 22, "#0B6E99", Cyan, 4);
            s.Text(fx + 120, by + 15, "Enregistrer les paramètres du projet", 10, Ink, true, "middle");
            s.Badge(fx + 238, by, 8);
            return s.Close(Math.Max(by + 34, y + 6 + sub.Length * 24 + 10));
        }

        public static string Studio()
        {
            var s = new Svg();
            double y = TitleBar(s, "Studio 4D — DanCI");
            s.Text(12, y + 18, "STUDIO 4D — CONSTRUCTION DU BÂTIMENT", 12, Cyan, true);
            y += 26;
            y = Toolbar(s, y, new[]
            {
                B("|<", 1), B("<"), Pr("Lecture", 2), B(">"), B(">|"), S("Normale (2 images / s)", 3), S("1 jour par image", 4), C("Rotation du bâtiment", 5), B("-30°"), B("+30°"),
                C("Lecture rapide (sans arêtes)", 6), C("Environnement de chantier", 7), L("Couleurs :"), S("Matériaux réels", 8), C("Rangs en volumes réels", 9), C("Liens"),
                B("Enregistrer la vidéo", 10), B("Rapport", 11), B("MS Project / Primavera…", 12), B("Masquer le Gantt")
            });
            // Curseur de date
            s.Rect(10, y + 8, W - 20, 6, "#0B2440", null, 3);
            s.Rect(10, y + 8, (W - 20) * 0.42, 6, Green, null, 3);
            s.Sb.Append("<circle cx='" + F(10 + (W - 20) * 0.42) + "' cy='" + F(y + 11) + "' r='7' fill='" + Green + "'/>");
            s.Text(10 + (W - 20) * 0.42 + 12, y + 30, "mardi 12 avril 2027 — jour 58 / 138", 10, Green, true);
            s.Badge(10 + (W - 20) * 0.42, y - 2, 13);
            y += 40;
            // Indicateurs
            string[] kpi = { "TERMINÉES  14", "EN COURS  3", "AVANCEMENT (MONTANT)  41 %" };
            double x = 10;
            foreach (string k in kpi) { s.Rect(x, y, 200, 34, Panel, Line, 5); s.Text(x + 10, y + 22, k, 10.5, Ink, true); x += 208; }
            s.Badge(x - 10, y, 14);
            y += 42;
            // Courbe en S et histogramme
            s.Rect(10, y, 370, 70, Panel, Line, 5);
            s.Text(20, y + 16, "COURBE EN S — montant cumulé prévu", 9.5, Muted, true);
            s.Sb.Append("<path d='M20 " + F(y + 64) + " C 120 " + F(y + 62) + ", 220 " + F(y + 30) + ", 370 " + F(y + 22) + "' stroke='" + Orange + "' stroke-width='2.5' fill='none'/>");
            s.Rect(388, y, W - 398, 70, Panel, Line, 5);
            s.Text(398, y + 16, "MONTANT PAR SEMAINE", 9.5, Muted, true);
            for (int i = 0; i < 16; i++)
            {
                double h = 8 + 34 * Math.Abs(Math.Sin(i * 0.5));
                s.Rect(398 + i * 22, y + 64 - h, 14, h, "#4DA3FF", null, 1);
            }
            s.Badge(378, y, 15);
            return s.Close(y + 80);
        }

        public static string Installer()
        {
            var s = new Svg();
            s.Rect(0, 0, W, 24, "#1F1F1F", null, 0);
            s.Text(10, 16, "C:\\Windows\\System32\\cmd.exe", 10, "#DDDDDD");
            string[] lines =
            {
                "Paquet : C:\\Users\\vous\\Downloads\\ETAPE1_Extension_DanCI-BOQ_Revit2026",
                "Revit 2026 : version installee 0.60.0  ->  nouvelle version 0.61.2",
                "Ancienne configuration sauvegardee : ...\\DanCI\\BOQ\\sauvegardes\\config_Revit2026_...",
                "DanCI - Metre & BOQ installe pour Revit 2026 :",
                "  composant PDF questpdf_skia.dll installe (depuis ETAPE2_Composants-PDF_partie1.zip)",
                "Controle : version 0.61.2 en place pour Revit 2026.",
                "Composants PDF COMPLETS : l'export PDF est disponible.",
                "Demarrez Revit 2026 : onglet DanCI > panneau Metre & BOQ > A propos.",
                "Appuyez sur une touche pour continuer..."
            };
            double y = 26;
            s.Rect(0, y, W, lines.Length * 17 + 14, "#0C0C0C", null, 0);
            for (int i = 0; i < lines.Length; i++)
            {
                string c = lines[i].StartsWith("Controle", StringComparison.Ordinal) || lines[i].StartsWith("Composants", StringComparison.Ordinal) || lines[i].StartsWith("DanCI", StringComparison.Ordinal) ? "#16C60C" : "#CCCCCC";
                s.Text(10, y + 18 + i * 17, lines[i], 10, c);
            }
            s.Badge(W - 30, y + 30, 1);
            s.Badge(W - 30, y + 18 + 5 * 17 - 4, 2);
            s.Badge(W - 30, y + 18 + 6 * 17 - 4, 3);
            return s.Close(y + lines.Length * 17 + 16);
        }
    }
}

using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using DanCI.BOQ.Core.Model;

namespace DanCI.BOQ.Core.Sheets
{
    /// <summary>Modele graphique de feuille (0.248.0).</summary>
    public enum SheetModel { Holo, Signal, Epure }

    /// <summary>Couleurs d'un modele.</summary>
    public sealed class SheetPalette
    {
        public string Name { get; set; }
        public string Description { get; set; }
        /// <summary>Fond des blocs forts (en-tete, numero) ; vide = pas de fond (modele clair).</summary>
        public string Dark { get; set; }
        public string Accent { get; set; }
        public string Line { get; set; }
        public string Text { get; set; }
        public string Muted { get; set; }
        public string OnDark { get; set; }
        public string OnDarkMuted { get; set; }
        public bool DarkBlocks => !string.IsNullOrEmpty(Dark);
    }

    public sealed class DrawFill
    {
        public List<(double X, double Y)> Points { get; } = new List<(double, double)>();
        public string Color { get; set; }
    }

    public sealed class DrawLine
    {
        public double X1 { get; set; }
        public double Y1 { get; set; }
        public double X2 { get; set; }
        public double Y2 { get; set; }
        public string Color { get; set; }
        /// <summary>Epaisseur de trait Revit (1 fin … 8 tres epais).</summary>
        public int Weight { get; set; } = 1;
        /// <summary>Bord du papier (sert a reconnaitre le format d'une feuille DanCI).</summary>
        public bool PaperEdge { get; set; }
    }

    public sealed class DrawText
    {
        /// <summary>Coin haut-gauche du texte (mm papier).</summary>
        public double X { get; set; }
        public double YTop { get; set; }
        public string Text { get; set; }
        public double SizeMm { get; set; }
        public bool Bold { get; set; }
        public string Color { get; set; }
    }

    /// <summary>Emplacement d'un logo (mm papier, coin bas-gauche).</summary>
    public sealed class LogoSlot
    {
        public string Role { get; set; }
        public string Path { get; set; }
        public double X { get; set; }
        public double Y { get; set; }
        public double W { get; set; }
        public double H { get; set; }
    }

    /// <summary>
    /// Apparence choisie (0.249.0) : modele, couleurs personnalisees (vide = couleurs du modele), degrades,
    /// case « Vue 3D » du batiment dans le cartouche.
    /// </summary>
    public sealed class SheetLook
    {
        public SheetModel Model { get; set; } = SheetModel.Holo;
        /// <summary>Couleur d'accent « #RRGGBB » ; vide = celle du modele.</summary>
        public string Accent { get; set; }
        /// <summary>Couleur foncee « #RRGGBB » (blocs, traits, textes) ; vide = celle du modele.</summary>
        public string Dark { get; set; }
        public bool Gradient { get; set; } = true;
        public bool View3DBox { get; set; } = true;
    }

    /// <summary>Tout ce que DanCI dessine sur une feuille (hors vues) : cadre, bande du cartouche, textes, logos.</summary>
    public sealed class SheetDrawing
    {
        public PaperFormat Format { get; set; }
        public SheetModel Model { get; set; }
        public List<DrawFill> Fills { get; } = new List<DrawFill>();
        public List<DrawLine> Lines { get; } = new List<DrawLine>();
        public List<DrawText> Texts { get; } = new List<DrawText>();
        public List<LogoSlot> Logos { get; } = new List<LogoSlot>();
        /// <summary>0.249.0 : case du cartouche ou DanCI place une petite vue 3D du batiment ; null = pas de case.</summary>
        public PaperRect? View3DSlot { get; set; }
        /// <summary>Couleurs effectivement utilisees.</summary>
        public SheetPalette Palette { get; set; }
        /// <summary>Champs vides dans DanCI (affiches « — »).</summary>
        public List<string> Missing { get; } = new List<string>();
        /// <summary>Blocs omis faute de place (petit format).</summary>
        public List<string> Dropped { get; } = new List<string>();
        /// <summary>Champs du cartouche (pour l'apercu texte).</summary>
        public List<(string Field, string Value)> Fields { get; } = new List<(string, string)>();
    }

    /// <summary>
    /// Modeles de feuille DanCI (0.248.0). Cadre avec marge de reliure, coins de visee et reperes de milieu ;
    /// cartouche en BANDE VERTICALE A DROITE, du haut au bas du cadre : en-tete du bureau d'etudes (logo),
    /// projet, maitre d'ouvrage, intervenants, vue 3D du batiment (0.249.0), tableau des indices (place libre), echelle / format / date /
    /// phase / dessine / verifie, titre de la feuille et grand numero. Rien n'est invente : un champ vide reste « — ».
    /// </summary>
    public static class SheetDesign
    {
        public const string Empty = "—";
        /// <summary>Largeur moyenne d'un caractere Arial gras rapportee a la hauteur du texte Revit (hauteur des majuscules : prudente).</summary>
        public const double CharWidth = 0.8;
        public const string RoleCompany = "entreprise", RoleClient = "maître d'ouvrage";

        public static readonly IReadOnlyDictionary<SheetModel, SheetPalette> Palettes = new Dictionary<SheetModel, SheetPalette>
        {
            [SheetModel.Holo] = new SheetPalette
            {
                Name = "Holo", Description = "bleu nuit et cyan, blocs foncés aux coins coupés",
                Dark = "#0E2236", Accent = "#00B4D8", Line = "#0E2236", Text = "#0E2236", Muted = "#5B7083", OnDark = "#FFFFFF", OnDarkMuted = "#8FD3E8"
            },
            [SheetModel.Signal] = new SheetPalette
            {
                Name = "Signal", Description = "anthracite et orange, blocs foncés aux coins coupés",
                Dark = "#1E1F24", Accent = "#FF6A13", Line = "#1E1F24", Text = "#1E1F24", Muted = "#6B6F76", OnDark = "#FFFFFF", OnDarkMuted = "#FFB98A"
            },
            [SheetModel.Epure] = new SheetPalette
            {
                Name = "Épure", Description = "clair, filets fins et accents turquoise (économe en encre)",
                Dark = null, Accent = "#0FA3A3", Line = "#2B3440", Text = "#1B2430", Muted = "#6B7785", OnDark = "#1B2430", OnDarkMuted = "#6B7785"
            }
        };

        /// <summary>« #RRGGBB » valide ? (renvoie la forme normalisee en majuscules).</summary>
        public static string NormalizeHex(string hex)
        {
            string h = (hex ?? string.Empty).Trim().TrimStart('#');
            if (h.Length != 6) return null;
            foreach (char c in h) if (!Uri.IsHexDigit(c)) return null;
            return "#" + h.ToUpperInvariant();
        }

        /// <summary>Melange de deux couleurs : t = 0 → a, t = 1 → b.</summary>
        public static string Mix(string a, string b, double t)
        {
            string ha = NormalizeHex(a) ?? "#000000", hb = NormalizeHex(b) ?? "#000000";
            t = Math.Max(0, Math.Min(1, t));
            int C(string h, int i) => Convert.ToInt32(h.Substring(1 + 2 * i, 2), 16);
            var sb = new System.Text.StringBuilder("#");
            for (int i = 0; i < 3; i++) sb.Append(((int)Math.Round(C(ha, i) + (C(hb, i) - C(ha, i)) * t)).ToString("X2", CultureInfo.InvariantCulture));
            return sb.ToString();
        }

        /// <summary>Couleurs du modele, avec l'accent et/ou la couleur foncee choisis par l'utilisateur.</summary>
        public static SheetPalette Resolve(SheetLook look)
        {
            look = look ?? new SheetLook();
            SheetPalette b = Palettes[look.Model];
            var p = new SheetPalette
            {
                Name = b.Name, Description = b.Description, Dark = b.Dark, Accent = b.Accent, Line = b.Line, Text = b.Text,
                Muted = b.Muted, OnDark = b.OnDark, OnDarkMuted = b.OnDarkMuted
            };
            string accent = NormalizeHex(look.Accent), dark = NormalizeHex(look.Dark);
            if (accent != null)
            {
                p.Accent = accent;
                if (b.DarkBlocks) p.OnDarkMuted = Mix(accent, "#FFFFFF", 0.45);
            }
            if (dark != null)
            {
                if (b.DarkBlocks) p.Dark = dark;
                else p.OnDark = dark;
                p.Line = dark;
                p.Text = dark;
                p.Muted = Mix(dark, "#FFFFFF", 0.42);
            }
            return p;
        }

        /// <summary>
        /// Plus petit trait accepte (mm papier). Revit refuse les courbes plus courtes que sa tolerance (≈ 0,8 mm) :
        /// tout trait ou bord d'aplat plus court est fusionne ou omis (0.249.2).
        /// </summary>
        public const double MinEdgeMm = 1.0;

        /// <summary>Retire les sommets trop proches (bords &lt; MinEdgeMm) ; null si le polygone devient trop petit.</summary>
        public static List<(double X, double Y)> CleanPolygon(IEnumerable<(double X, double Y)> points)
        {
            var pts = (points ?? Enumerable.Empty<(double X, double Y)>()).ToList();
            bool changed = true;
            while (changed && pts.Count >= 3)
            {
                changed = false;
                for (int i = 0; i < pts.Count; i++)
                {
                    var a = pts[i]; var b = pts[(i + 1) % pts.Count];
                    if (Math.Sqrt((a.X - b.X) * (a.X - b.X) + (a.Y - b.Y) * (a.Y - b.Y)) < MinEdgeMm)
                    {
                        pts.RemoveAt((i + 1) % pts.Count);
                        changed = true;
                        break;
                    }
                }
            }
            if (pts.Count < 3) return null;
            double area = 0;
            for (int i = 0; i < pts.Count; i++) area += pts[i].X * pts[(i + 1) % pts.Count].Y - pts[(i + 1) % pts.Count].X * pts[i].Y;
            return Math.Abs(area) / 2 < MinEdgeMm * MinEdgeMm ? null : pts;
        }

        /// <summary>Partie d'un polygone convexe comprise entre deux hauteurs (Sutherland-Hodgman).</summary>
        public static List<(double X, double Y)> ClipY(IList<(double X, double Y)> poly, double yLow, double yHigh)
        {
            List<(double X, double Y)> Clip(IList<(double X, double Y)> pts, double y, bool keepAbove)
            {
                var res = new List<(double X, double Y)>();
                bool In((double X, double Y) q) => keepAbove ? q.Y >= y - 1e-9 : q.Y <= y + 1e-9;
                for (int i = 0; i < pts.Count; i++)
                {
                    var a = pts[i]; var c = pts[(i + 1) % pts.Count];
                    bool ia = In(a), ic = In(c);
                    if (ia) res.Add(a);
                    if (ia != ic && Math.Abs(c.Y - a.Y) > 1e-12)
                    {
                        double t = (y - a.Y) / (c.Y - a.Y);
                        res.Add((a.X + (c.X - a.X) * t, y));
                    }
                }
                return res;
            }
            return Clip(Clip(poly, yLow, true), yHigh, false);
        }

        public static SheetModel ParseModel(string name)
        {
            foreach (var kv in Palettes)
                if (string.Equals(kv.Value.Name, (name ?? string.Empty).Trim(), StringComparison.CurrentCultureIgnoreCase) || string.Equals(kv.Key.ToString(), name, StringComparison.OrdinalIgnoreCase))
                    return kv.Key;
            return SheetModel.Holo;
        }

        /// <summary>Coupe un texte trop long (largeur moyenne d'un caractere ≈ 0,6 × hauteur).</summary>
        public static string Fit(string text, double widthMm, double sizeMm)
        {
            string t = (text ?? string.Empty).Replace('\r', ' ').Replace('\n', ' ').Trim();
            int max = Math.Max(3, (int)Math.Floor(widthMm / (CharWidth * sizeMm)));
            return t.Length <= max ? t : t.Substring(0, max - 1).TrimEnd() + "…";
        }

        /// <summary>Coupe un texte en lignes par mots ; la derniere ligne est raccourcie si besoin.</summary>
        public static List<string> Wrap(string text, double widthMm, double sizeMm, int maxLines)
        {
            var lines = new List<string>();
            string t = (text ?? string.Empty).Replace('\r', ' ').Replace('\n', ' ').Trim();
            if (t.Length == 0) return lines;
            int max = Math.Max(3, (int)Math.Floor(widthMm / (CharWidth * sizeMm)));
            string current = string.Empty;
            string[] words = t.Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries);
            for (int i = 0; i < words.Length; i++)
            {
                string w = words[i];
                string candidate = current.Length == 0 ? w : current + " " + w;
                if (candidate.Length <= max) { current = candidate; continue; }
                if (current.Length > 0) lines.Add(current);
                current = w;
                if (lines.Count == maxLines - 1)
                {
                    lines.Add(Fit(string.Join(" ", new[] { current }.Concat(words.Skip(i + 1))), widthMm, sizeMm));
                    return lines;
                }
            }
            if (current.Length > 0) lines.Add(Fit(current, widthMm, sizeMm));
            return lines;
        }

        public static SheetDrawing Build(ProjectInfo info, string sheetNumber, string sheetName, string scaleText, PaperFormat format, SheetModel model, DateTime today) =>
            Build(info, sheetNumber, sheetName, scaleText, format, new SheetLook { Model = model }, today);

        public static SheetDrawing Build(ProjectInfo info, string sheetNumber, string sheetName, string scaleText, PaperFormat format, SheetLook look, DateTime today)
        {
            info = info ?? new ProjectInfo();
            format = format ?? PaperFormat.Find("A3");
            look = look ?? new SheetLook();
            SheetPalette p = Resolve(look);
            var d = new SheetDrawing { Format = format, Model = look.Model, Palette = p };
            PartyInfo company = info.Company, client = info.ClientParty;

            string V(string s, string field, string label)
            {
                string v = string.IsNullOrWhiteSpace(s) ? Empty : s.Trim();
                if (v == Empty && field != null && !d.Missing.Contains(field)) d.Missing.Add(field);
                if (label != null) d.Fields.Add((label, v));
                return v;
            }
            void Line(double x1, double y1, double x2, double y2, string color, int w, bool paper = false)
            {
                if (Math.Sqrt((x2 - x1) * (x2 - x1) + (y2 - y1) * (y2 - y1)) >= MinEdgeMm)
                    d.Lines.Add(new DrawLine { X1 = x1, Y1 = y1, X2 = x2, Y2 = y2, Color = color, Weight = w, PaperEdge = paper });
            }
            void Fill(string color, params (double, double)[] pts)
            {
                List<(double X, double Y)> clean = CleanPolygon(pts.Select(q => (q.Item1, q.Item2)));
                if (clean == null) return;
                var f = new DrawFill { Color = color };
                f.Points.AddRange(clean);
                d.Fills.Add(f);
            }
            // Degrade vertical (0.249.0) : bandes horizontales de couleur, du haut (top) vers le bas (bottom) du polygone.
            void Gradient(string top, string bottom, int bands, params (double, double)[] pts)
            {
                if (!look.Gradient || bands < 2) { Fill(top == bottom ? top : Mix(top, bottom, 0.5), pts); return; }
                double yMax = pts.Max(q => q.Item2), yMin = pts.Min(q => q.Item2), h = (yMax - yMin) / bands;
                for (int i = 0; i < bands; i++)
                {
                    List<(double X, double Y)> part = CleanPolygon(ClipY(pts.Select(q => (q.Item1, q.Item2)).ToList(), yMax - (i + 1) * h, yMax - i * h));
                    if (part == null) continue;
                    var f = new DrawFill { Color = Mix(top, bottom, (i + 0.5) / bands) };
                    f.Points.AddRange(part);
                    d.Fills.Add(f);
                }
            }
            void Text(double x, double yTop, string text, double size, bool bold, string color)
            {
                if (!string.IsNullOrWhiteSpace(text)) d.Texts.Add(new DrawText { X = x, YTop = yTop, Text = text, SizeMm = size, Bold = bold, Color = color });
            }

            // ---- Papier, cadre, coins de visee, reperes de milieu.
            double pw = format.WidthMm, ph = format.HeightMm;
            Line(0, 0, pw, 0, p.Line, 1, true); Line(pw, 0, pw, ph, p.Line, 1, true); Line(pw, ph, 0, ph, p.Line, 1, true); Line(0, ph, 0, 0, p.Line, 1, true);
            PaperRect fr = SheetPlanner.Frame(format);
            Line(fr.X, fr.Y, fr.Right, fr.Y, p.Line, 4); Line(fr.Right, fr.Y, fr.Right, fr.Top, p.Line, 4);
            Line(fr.Right, fr.Top, fr.X, fr.Top, p.Line, 4); Line(fr.X, fr.Top, fr.X, fr.Y, p.Line, 4);
            const double gap = 2.5, arm = 9;
            foreach (var (cx, cy, sx, sy) in new[] { (fr.X, fr.Y, -1, -1), (fr.Right, fr.Y, 1, -1), (fr.Right, fr.Top, 1, 1), (fr.X, fr.Top, -1, 1) })
            {
                double ox = cx + sx * gap, oy = cy + sy * gap;
                Line(ox, oy, ox - sx * arm, oy, p.Accent, 5);
                Line(ox, oy, ox, oy - sy * arm, p.Accent, 5);
            }
            double mx = fr.X + (fr.W - SheetPlanner.StripWidth(format)) / 2, my = fr.Y + fr.H / 2;
            Line(mx, fr.Y, mx, fr.Y - 4, p.Accent, 3); Line(mx, fr.Top, mx, fr.Top + 4, p.Accent, 3);
            Line(fr.X, my, fr.X - 5, my, p.Accent, 3); Line(fr.Right, my, fr.Right + 4, my, p.Accent, 3);

            // ---- Bande du cartouche.
            PaperRect st = SheetPlanner.TitleBlock(format);
            double k = Math.Max(0.85, Math.Min(1.45, st.W / 64.0));
            double stripe = 1.4 * k;
            double xL = st.X + stripe, x1 = st.Right, pad = 3 * k, innerW = x1 - xL - 2 * pad, tx = xL + pad;
            Line(st.X, st.Y, st.X, st.Top, p.Line, 4);
            Gradient(p.Accent, Mix(p.Accent, p.Line, 0.55), 10, (st.X, st.Y), (st.X + stripe, st.Y), (st.X + stripe, st.Top), (st.X, st.Top));
            double cut = 6 * k;
            string strong = p.DarkBlocks ? p.OnDark : p.Text, strongMuted = p.DarkBlocks ? p.OnDarkMuted : p.Muted;

            double Label(double y, string text, bool onDark = false)
            {
                Fill(p.Accent, (tx, y - 1.7 * k), (tx + 3.2 * k, y - 1.7 * k), (tx + 3.2 * k, y), (tx, y));
                Text(tx + 4.5 * k, y + 0.1 * k, text.ToUpper(CultureInfo.GetCultureInfo("fr-FR")), 1.7 * k, true, onDark ? p.OnDarkMuted : p.Accent);
                return y - 1.7 * k * 2.0;
            }
            double Lines(double y, IEnumerable<string> lines, double size, bool bold, string color, double spacing = 1.45)
            {
                foreach (string l in lines) { Text(tx, y, l, size, bold, color); y -= size * spacing; }
                return y;
            }
            void Separator(double y) => Line(xL, y, x1, y, p.Line, 1);

            // Bas de bande (de bas en haut) : numero, titre de la feuille, grille d'informations.
            double numberH = 24 * k, y0 = st.Y;
            string glow = Mix(p.Dark ?? p.Line, p.Accent, 0.38);
            if (p.DarkBlocks) Gradient(glow, p.Dark, 6, (xL, y0), (x1, y0), (x1, y0 + numberH), (xL + cut, y0 + numberH), (xL, y0 + numberH - cut));
            else
            {
                Line(xL, y0 + numberH, x1, y0 + numberH, p.Accent, 6);
            }
            string num = string.IsNullOrWhiteSpace(sheetNumber) ? Empty : sheetNumber.Trim();
            d.Fields.Add(("N° de feuille", num));
            Text(tx, y0 + numberH - (p.DarkBlocks ? cut * 0.55 : 2.2 * k), "N° FEUILLE", 1.7 * k, true, p.DarkBlocks ? p.OnDarkMuted : p.Accent);
            double numSize = Math.Min(10 * k, innerW / (CharWidth * Math.Max(2, num.Length)));
            Text(tx, y0 + numberH - 6.5 * k, num, numSize, true, strong);
            Text(x1 - pad - 10 * k, y0 + 1.6 * k + 1.4 * k, "DanCI", 1.4 * k, true, strongMuted);
            double y = y0 + numberH;

            List<string> title = Wrap(string.IsNullOrWhiteSpace(sheetName) ? Empty : sheetName, innerW, 3.0 * k, 2);
            d.Fields.Add(("Feuille", string.Join(" ", title)));
            double titleH = pad + 1.7 * k * 2.0 + title.Count * 3.0 * k * 1.4 + pad * 0.6;
            Separator(y + titleH);
            Label(y + titleH - pad, "Feuille");
            Lines(y + titleH - pad - 1.7 * k * 2.0, title, 3.0 * k, true, p.Text, 1.4);
            y += titleH;

            string date = string.IsNullOrWhiteSpace(info.IssueDate) ? today.ToString("dd/MM/yyyy", CultureInfo.InvariantCulture) : info.IssueDate.Trim();
            var grid = new[]
            {
                ("Dessiné", V(info.Author, "Dessiné par (rédacteur)", "Dessiné")), ("Vérifié", V(info.CheckedBy, "Vérifié par", "Vérifié")),
                ("Date", date), ("Phase", V(info.Status, "Phase (statut)", "Phase")),
                ("Échelle", string.IsNullOrWhiteSpace(scaleText) ? Empty : scaleText), ("Format", format.Name)
            };
            d.Fields.Add(("Date", date)); d.Fields.Add(("Échelle", grid[4].Item2)); d.Fields.Add(("Format", format.Name));
            double rowH = 8.5 * k, colW = (x1 - xL) / 2;
            for (int r = 0; r < 3; r++)
            {
                for (int c = 0; c < 2; c++)
                {
                    var (label, value) = grid[r * 2 + c];
                    double cx = xL + c * colW + pad, top = y + (r + 1) * rowH;
                    Text(cx, top - 1.0 * k, label, 1.5 * k, false, p.Muted);
                    Text(cx, top - 3.6 * k, Fit(value, colW - 2 * pad, 2.4 * k), 2.4 * k, true, p.Text);
                }
                Separator(y + (r + 1) * rowH);
            }
            Line(xL + colW, y, xL + colW, y + 3 * rowH, p.Line, 1);
            y += 3 * rowH;
            double bottomTop = y;

            // Haut de bande (de haut en bas).
            double top0 = st.Top, yc = top0;
            // En-tete : bureau d'etudes / entreprise.
            var headLines = new List<(string, double, bool, string)>();
            string studyName = company == null || company.IsEmpty ? V(info.Engineer, "Fiche entreprise (bureau d'études)", null) : company.DisplayShort;
            d.Fields.Add(("Bureau d'études / entreprise", studyName));
            foreach (string l in Wrap(studyName, innerW, 4.0 * k, 2)) headLines.Add((l, 4.0 * k, true, strong));
            if (company != null)
            {
                if (!string.IsNullOrWhiteSpace(company.Name) && company.Name.Trim() != studyName)
                    foreach (string l in Wrap(company.Name, innerW, 1.8 * k, 2)) headLines.Add((l, 1.8 * k, true, strong));
                foreach (string s in new[] { company.Activity, company.AddressLine, company.ContactLine, PartyInfo.JoinPublic(", ", company.Contact, company.ContactRole), company.LegalLine })
                    foreach (string l in Wrap(s, innerW, 1.6 * k, 2)) headLines.Add((l, 1.6 * k, false, strongMuted));
            }
            bool companyLogo = !string.IsNullOrWhiteSpace(company?.Logo);
            double logoH = 15 * k;
            double headH = pad + (companyLogo ? logoH + 2.5 * k : 0) + 1.7 * k * 2.0 + headLines.Sum(h => h.Item2 * 1.45) + pad + cut * 0.4;
            if (p.DarkBlocks) Gradient(p.Dark, glow, 8, (xL, top0), (x1, top0), (x1, top0 - headH), (xL + cut, top0 - headH), (xL, top0 - headH + cut));
            else Line(xL, top0 - headH, x1, top0 - headH, p.Accent, 6);
            yc = top0 - pad;
            if (companyLogo) { d.Logos.Add(new LogoSlot { Role = RoleCompany, Path = company.Logo, X = tx, Y = yc - logoH, W = innerW, H = logoH }); yc -= logoH + 2.5 * k; }
            yc = Label(yc, "Bureau d'études", p.DarkBlocks);
            foreach (var (l, size, bold, color) in headLines) { Text(tx, yc, l, size, bold, color); yc -= size * 1.45; }
            yc = top0 - headH;
            // Voile degrade leger sous l'en-tete (couleur d'accent qui s'efface vers le bas), jusqu'a la grille.
            if (look.Gradient)
            {
                double vTop = p.DarkBlocks ? yc : top0;
                Gradient(Mix("#FFFFFF", p.Accent, 0.14), Mix("#FFFFFF", p.Accent, 0.015), 10, (xL, bottomTop), (x1, bottomTop), (x1, vTop), (xL, vTop));
            }

            bool Fits(double h) => yc - h >= bottomTop + 4 * k;

            // Projet.
            List<string> projectName = Wrap(V(info.Name, "Nom du projet", "Projet"), innerW, 3.4 * k, 3);
            List<string> purpose = Wrap(info.Purpose, innerW, 1.7 * k, 2);
            string place = V(info.Location, "Lieu", "Lieu");
            string number = string.IsNullOrWhiteSpace(info.Number) ? null : "Projet n° " + info.Number.Trim();
            double projH = pad + 1.7 * k * 2.0 + projectName.Count * 3.4 * k * 1.35 + purpose.Count * 1.7 * k * 1.45 + 2.2 * k * 1.5 + (number != null ? 1.7 * k * 1.45 : 0) + pad * 0.6;
            if (Fits(projH))
            {
                double yy = Label(yc - pad, "Projet");
                yy = Lines(yy, projectName, 3.4 * k, true, p.Text, 1.35);
                yy = Lines(yy, purpose, 1.7 * k, false, p.Muted);
                yy = Lines(yy, new[] { Fit(place, innerW, 2.2 * k) }, 2.2 * k, false, p.Text, 1.5);
                if (number != null) Lines(yy, new[] { Fit(number, innerW, 1.7 * k) }, 1.7 * k, false, p.Muted);
                yc -= projH;
                Separator(yc);
            }
            else d.Dropped.Add("Projet");

            // Maitre d'ouvrage.
            string clientName = client != null && !client.IsEmpty ? client.DisplayShort : V(info.Client, "Maître d'ouvrage", null);
            d.Fields.Add(("Maître d'ouvrage", clientName));
            var clientLines = Wrap(clientName, innerW, 2.8 * k, 2).Select(l => (l, 2.8 * k, true, p.Text)).ToList();
            if (client != null)
            {
                if (!string.IsNullOrWhiteSpace(client.Name) && client.Name.Trim() != clientName)
                    clientLines.AddRange(Wrap(client.Name, innerW, 1.7 * k, 2).Select(l => (l, 1.7 * k, false, p.Text)));
                foreach (string s in new[] { client.AddressLine, PartyInfo.JoinPublic(", ", client.Contact, client.ContactRole) })
                    clientLines.AddRange(Wrap(s, innerW, 1.6 * k, 2).Select(l => (l, 1.6 * k, false, p.Muted)));
            }
            // 0.249.0 : plus de logo du maitre d'ouvrage ; seul le logo du bureau d'etudes / de l'entreprise figure.
            double clientH = pad + 1.7 * k * 2.0 + clientLines.Sum(c => c.Item2 * 1.45) + pad * 0.6;
            if (Fits(clientH))
            {
                double yy = Label(yc - pad, "Maître d'ouvrage");
                foreach (var (l, size, bold, color) in clientLines) { Text(tx, yy, l, size, bold, color); yy -= size * 1.45; }
                yc -= clientH;
                Separator(yc);
            }
            else d.Dropped.Add("Maître d'ouvrage");

            // Intervenants.
            string engineer = !string.IsNullOrWhiteSpace(info.Engineer) ? info.Engineer.Trim() : company != null && !company.IsEmpty ? (company.Name ?? company.DisplayShort).Trim() : null;
            var actors = new[]
            {
                ("Maître d'œuvre", V(info.Architect, "Maître d'œuvre", "Maître d'œuvre")),
                ("Bureau d'études", V(engineer, "Bureau d'études", null)),
                ("Entreprise", V(info.Contractor, "Entreprise (travaux)", "Entreprise"))
            };
            double actorsH = pad + 1.7 * k * 2.0 + actors.Length * (1.5 * k * 1.4 + 2.2 * k * 1.55) + pad * 0.4;
            if (Fits(actorsH))
            {
                double yy = Label(yc - pad, "Intervenants");
                foreach (var (label, value) in actors)
                {
                    Text(tx, yy, label, 1.5 * k, false, p.Muted); yy -= 1.5 * k * 1.4;
                    Text(tx, yy, Fit(value, innerW, 2.2 * k), 2.2 * k, true, p.Text); yy -= 2.2 * k * 1.55;
                }
                yc -= actorsH;
                Separator(yc);
            }
            else d.Dropped.Add("Intervenants");

            // Case « Vue 3D » (0.249.0) : DanCI y place une petite vue 3D du batiment ; la place des indices reste garantie.
            if (look.View3DBox)
            {
                double keep = pad + 1.7 * k * 2.0 + 5.5 * k * 3 + 2 * k;
                double labelSpace = pad + 1.7 * k * 2.0;
                double boxH = Math.Min(innerW * 0.78, yc - bottomTop - keep - labelSpace - pad);
                if (boxH >= 18 * k)
                {
                    double yy = Label(yc - pad, "Vue 3D du bâtiment");
                    double bTop = yy - 0.6 * k, bBot = bTop - boxH, bl = tx, br = tx + innerW;
                    Line(bl, bBot, br, bBot, p.Line, 1); Line(br, bBot, br, bTop, p.Line, 1);
                    Line(br, bTop, bl, bTop, p.Line, 1); Line(bl, bTop, bl, bBot, p.Line, 1);
                    double a = 3.2 * k;
                    foreach (var (cx, cy, sx, sy) in new[] { (bl, bBot, 1, 1), (br, bBot, -1, 1), (br, bTop, -1, -1), (bl, bTop, 1, -1) })
                    {
                        Line(cx, cy, cx + sx * a, cy, p.Accent, 4);
                        Line(cx, cy, cx, cy + sy * a, p.Accent, 4);
                    }
                    d.View3DSlot = new PaperRect(bl + 1.2 * k, bBot + 1.2 * k, innerW - 2.4 * k, boxH - 2.4 * k);
                    yc = bBot - pad;
                    Separator(yc);
                }
                else d.Dropped.Add("Vue 3D du bâtiment");
            }

            // Tableau des indices, pose juste au-dessus de la grille ; la place restante devient la zone « Notes ».
            double free = yc - bottomTop - 2 * k;
            double headRow = 5.5 * k, row = 5.5 * k, labelH = 1.7 * k * 2.0;
            if (free >= pad + labelH + headRow + row)
            {
                int rows = Math.Max(1, Math.Min(5, (int)Math.Floor((free - pad - labelH - headRow) / row)));
                double tableH = pad + labelH + headRow + rows * row;
                if (free - tableH >= 14 * k)
                {
                    Label(yc - pad, "Notes");
                    Separator(bottomTop + tableH);
                }
                double yy = Label(bottomTop + tableH - pad, "Indices");
                double c1 = xL + (x1 - xL) * 0.18, c2 = xL + (x1 - xL) * 0.47;
                double tTop = yy, tBottom = yy - headRow - rows * row;
                Line(xL, tTop, x1, tTop, p.Line, 2);
                Text(xL + 1.2 * k, tTop - 1.4 * k, "Ind.", 1.5 * k, true, p.Muted);
                Text(c1 + 1.2 * k, tTop - 1.4 * k, "Date", 1.5 * k, true, p.Muted);
                Text(c2 + 1.2 * k, tTop - 1.4 * k, "Objet", 1.5 * k, true, p.Muted);
                for (int r = 0; r < rows; r++) Line(xL, tTop - headRow - r * row, x1, tTop - headRow - r * row, p.Line, r == 0 ? 2 : 1);   // le bas = haut de la grille
                Line(c1, tTop, c1, tBottom, p.Line, 1); Line(c2, tTop, c2, tBottom, p.Line, 1);
                string rev = V(info.Revision, "Indice", "Indice");
                double ry = tTop - headRow - 1.4 * k;
                Text(xL + 1.2 * k, ry, Fit(rev, c1 - xL - 2 * k, 2.0 * k), 2.0 * k, true, p.Text);
                Text(c1 + 1.2 * k, ry, Fit(date, c2 - c1 - 2 * k, 2.0 * k), 2.0 * k, false, p.Text);
                Text(c2 + 1.2 * k, ry, Fit(string.IsNullOrWhiteSpace(info.Status) ? "Émission" : info.Status.Trim(), x1 - c2 - 2 * k, 2.0 * k), 2.0 * k, false, p.Text);
            }
            return d;
        }
    }
}

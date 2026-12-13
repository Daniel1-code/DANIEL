using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using DanCI.BOQ.Core.Model;

namespace DanCI.BOQ.Core.Sheets
{
    public enum TitleTextSize { Label, Value, Large, Title }

    /// <summary>Case du cartouche (mm, origine en bas a gauche du cartouche).</summary>
    public sealed class TitleCell
    {
        public double X { get; set; }
        public double Y { get; set; }
        public double W { get; set; }
        public double H { get; set; }
        /// <summary>Petit intitule en haut de la case (ex. « Échelle ») ; vide = aucun.</summary>
        public string Label { get; set; } = string.Empty;
        /// <summary>Lignes de texte sous l'intitule.</summary>
        public List<(string Text, TitleTextSize Size, bool Bold)> Lines { get; } = new List<(string, TitleTextSize, bool)>();
        /// <summary>Faux = case sans bordure (texte a cote d'un logo).</summary>
        public bool Border { get; set; } = true;
    }

    /// <summary>Emplacement d'un logo (mm, origine en bas a gauche du cartouche).</summary>
    public sealed class LogoSlot
    {
        public string Role { get; set; }
        public string Path { get; set; }
        public double X { get; set; }
        public double Y { get; set; }
        public double W { get; set; }
        public double H { get; set; }
    }

    /// <summary>Ce qui s'ecrit dans le cartouche d'une feuille.</summary>
    public sealed class TitleBlockContent
    {
        public double WidthMm { get; set; } = TitleBlockLayout.WidthMm;
        public double HeightMm { get; set; } = TitleBlockLayout.HeightMm;
        public List<TitleCell> Cells { get; } = new List<TitleCell>();
        public List<LogoSlot> Logos { get; } = new List<LogoSlot>();
        /// <summary>Champs vides dans DanCI (a completer dans Parametres).</summary>
        public List<string> Missing { get; } = new List<string>();
    }

    /// <summary>
    /// Cartouche DanCI (0.247.0), 180 × 78 mm en bas a droite de la feuille :
    /// bureau d'etudes / entreprise et son logo, maitre d'ouvrage et son logo, projet, lieu, maitre d'oeuvre, entreprise,
    /// titre et numero de la feuille, echelle, format, date, indice, phase, dessine, verifie.
    /// Tout vient de la fiche entreprise, de la fiche client et de l'identite du projet : un champ vide reste « — ».
    /// </summary>
    public static class TitleBlockLayout
    {
        public const double WidthMm = 180, HeightMm = 78;
        public const string RoleCompany = "entreprise", RoleClient = "maître d'ouvrage";
        public const string Empty = "—";

        /// <summary>Hauteur des textes (mm sur papier).</summary>
        public static double SizeMm(TitleTextSize s) => s == TitleTextSize.Label ? 1.8 : s == TitleTextSize.Value ? 2.5 : s == TitleTextSize.Large ? 3.5 : 5.0;

        /// <summary>Coupe un texte trop long pour sa case (largeur moyenne d'un caractere ≈ 0,62 × hauteur).</summary>
        public static string Fit(string text, double widthMm, TitleTextSize size)
        {
            string t = (text ?? string.Empty).Replace('\r', ' ').Replace('\n', ' ').Trim();
            int max = Math.Max(3, (int)Math.Floor((widthMm - 3) / (0.62 * SizeMm(size))));
            return t.Length <= max ? t : t.Substring(0, max - 1).TrimEnd() + "…";
        }

        public static TitleBlockContent Build(ProjectInfo info, string sheetNumber, string sheetName, string scaleText, string format, DateTime today)
        {
            info = info ?? new ProjectInfo();
            var c = new TitleBlockContent();
            PartyInfo company = info.Company;
            PartyInfo client = info.ClientParty;
            string V(string s, string field)
            {
                if (!string.IsNullOrWhiteSpace(s)) return s.Trim();
                if (field != null && !c.Missing.Contains(field)) c.Missing.Add(field);
                return Empty;
            }
            TitleCell Cell(double x, double y, double w, double h, string label, string value, TitleTextSize size = TitleTextSize.Value, bool bold = false)
            {
                var cell = new TitleCell { X = x, Y = y, W = w, H = h, Label = label ?? string.Empty };
                if (value != null) cell.Lines.Add((Fit(value, w, size), size, bold));
                c.Cells.Add(cell);
                return cell;
            }

            // Ligne du bas (10 mm) : 7 cases.
            string[] labels = { "Échelle", "Format", "Date", "Indice", "Phase", "Dessiné", "Vérifié" };
            string[] values =
            {
                string.IsNullOrWhiteSpace(scaleText) ? Empty : scaleText, string.IsNullOrWhiteSpace(format) ? Empty : format,
                string.IsNullOrWhiteSpace(info.IssueDate) ? today.ToString("dd/MM/yyyy", CultureInfo.InvariantCulture) : info.IssueDate.Trim(),
                V(info.Revision, "Indice"), V(info.Status, "Phase (statut)"), V(info.Author, "Dessiné par (rédacteur)"), V(info.CheckedBy, "Vérifié par")
            };
            double w7 = WidthMm / 7;
            for (int i = 0; i < 7; i++) Cell(i * w7, 0, w7, 10, labels[i], values[i]);

            // Titre et numero de la feuille (16 mm).
            Cell(0, 10, 140, 16, "Feuille", string.IsNullOrWhiteSpace(sheetName) ? Empty : sheetName, TitleTextSize.Large, true);
            Cell(140, 10, 40, 16, "N°", string.IsNullOrWhiteSpace(sheetNumber) ? Empty : sheetNumber, TitleTextSize.Title, true);

            // Maitre d'oeuvre et entreprise (10 mm).
            Cell(0, 26, 90, 10, "Maître d'œuvre", V(info.Architect, "Maître d'œuvre"));
            Cell(90, 26, 90, 10, "Entreprise", V(info.Contractor, "Entreprise (travaux)"));

            // Projet et lieu (14 mm).
            TitleCell project = Cell(0, 36, 120, 14, "Projet", V(info.Name, "Nom du projet"), TitleTextSize.Large, true);
            if (!string.IsNullOrWhiteSpace(info.Purpose)) project.Lines.Add((Fit(info.Purpose, 120, TitleTextSize.Label), TitleTextSize.Label, false));
            TitleCell place = Cell(120, 36, 60, 14, "Lieu", V(info.Location, "Lieu"));
            if (!string.IsNullOrWhiteSpace(info.Number)) place.Lines.Add((Fit("Projet n° " + info.Number.Trim(), 60, TitleTextSize.Label), TitleTextSize.Label, false));

            // Haut (28 mm) : bureau d'etudes / entreprise a gauche, maitre d'ouvrage a droite, chacun avec son logo.
            const double top = 50, topH = 28, logoW = 34, logoH = 22;
            var studyBox = new TitleCell { X = 0, Y = top, W = 100, H = topH, Label = "Bureau d'études / entreprise" };
            c.Cells.Add(studyBox);
            string studyName = company == null || company.IsEmpty ? V(info.Engineer, "Fiche entreprise (bureau d'études)") : company.DisplayShort;
            var studyText = new TitleCell { X = logoW + 3, Y = top, W = 100 - logoW - 3, H = topH, Border = false };
            studyText.Lines.Add((Fit(studyName, studyText.W, TitleTextSize.Large), TitleTextSize.Large, true));
            if (company != null)
            {
                if (!string.IsNullOrWhiteSpace(company.Name) && company.Name.Trim() != studyName) studyText.Lines.Add((Fit(company.Name, studyText.W, TitleTextSize.Label), TitleTextSize.Label, false));
                foreach (string s in new[] { company.Activity, company.AddressLine, company.ContactLine, company.Contact })
                    if (!string.IsNullOrWhiteSpace(s)) studyText.Lines.Add((Fit(s, studyText.W, TitleTextSize.Label), TitleTextSize.Label, false));
            }
            c.Cells.Add(studyText);
            if (!string.IsNullOrWhiteSpace(company?.Logo)) c.Logos.Add(new LogoSlot { Role = RoleCompany, Path = company.Logo, X = 2, Y = top + 2, W = logoW - 2, H = logoH });

            var clientBox = new TitleCell { X = 100, Y = top, W = 80, H = topH, Label = "Maître d'ouvrage" };
            c.Cells.Add(clientBox);
            string clientName = client != null && !client.IsEmpty ? client.DisplayShort : V(info.Client, "Maître d'ouvrage");
            bool clientLogo = !string.IsNullOrWhiteSpace(client?.Logo);
            double tx = clientLogo ? 100 + 28 : 100;
            var clientText = new TitleCell { X = tx, Y = top, W = 180 - tx, H = topH, Border = false };
            clientText.Lines.Add((Fit(clientName, clientText.W, TitleTextSize.Large), TitleTextSize.Large, true));
            if (client != null)
            {
                if (!string.IsNullOrWhiteSpace(client.Name) && client.Name.Trim() != clientName) clientText.Lines.Add((Fit(client.Name, clientText.W, TitleTextSize.Label), TitleTextSize.Label, false));
                foreach (string s in new[] { client.AddressLine, client.Contact })
                    if (!string.IsNullOrWhiteSpace(s)) clientText.Lines.Add((Fit(s, clientText.W, TitleTextSize.Label), TitleTextSize.Label, false));
            }
            c.Cells.Add(clientText);
            if (clientLogo) c.Logos.Add(new LogoSlot { Role = RoleClient, Path = client.Logo, X = 102, Y = top + 2, W = 24, H = logoH });
            return c;
        }

        /// <summary>
        /// Traits des cases, fusionnes (un trait par alignement, sans recouvrement : Revit signale les lignes superposees).
        /// skipFrameEdges : sans les bords droit et bas, deja dessines par le cadre de la feuille.
        /// </summary>
        public static List<(double X1, double Y1, double X2, double Y2)> Segments(TitleBlockContent c, bool skipFrameEdges)
        {
            const double eps = 0.01;
            var horiz = new List<(double Fixed, double A, double B)>();
            var vert = new List<(double Fixed, double A, double B)>();
            foreach (TitleCell x in c.Cells.Where(k => k.Border))
            {
                horiz.Add((x.Y, x.X, x.X + x.W)); horiz.Add((x.Y + x.H, x.X, x.X + x.W));
                vert.Add((x.X, x.Y, x.Y + x.H)); vert.Add((x.X + x.W, x.Y, x.Y + x.H));
            }
            List<(double Fixed, double A, double B)> Merge(List<(double Fixed, double A, double B)> segs)
            {
                var r = new List<(double, double, double)>();
                foreach (var g in segs.GroupBy(z => Math.Round(z.Fixed / eps) * eps))
                {
                    var ordered = g.OrderBy(z => z.A).ToList();
                    double a0 = ordered[0].A, b0 = ordered[0].B;
                    foreach (var z in ordered.Skip(1))
                    {
                        if (z.A <= b0 + eps) b0 = Math.Max(b0, z.B);
                        else { r.Add((g.Key, a0, b0)); a0 = z.A; b0 = z.B; }
                    }
                    r.Add((g.Key, a0, b0));
                }
                return r;
            }
            var result = new List<(double, double, double, double)>();
            foreach (var h in Merge(horiz)) if (!(skipFrameEdges && Math.Abs(h.Fixed) < eps)) result.Add((h.A, h.Fixed, h.B, h.Fixed));
            foreach (var v in Merge(vert)) if (!(skipFrameEdges && Math.Abs(v.Fixed - c.WidthMm) < eps)) result.Add((v.Fixed, v.A, v.Fixed, v.B));
            return result;
        }

        /// <summary>Apercu texte (champ : valeur) pour la fenetre.</summary>
        public static List<(string Field, string Value)> Preview(TitleBlockContent c)
        {
            string LabelOf(TitleCell x) => !string.IsNullOrEmpty(x.Label) ? x.Label
                : c.Cells.FirstOrDefault(b => b.Border && x.X >= b.X - 0.01 && x.X < b.X + b.W && Math.Abs(x.Y - b.Y) < 0.01)?.Label ?? Empty;
            return c.Cells.Where(x => x.Lines.Count > 0).Select(x => (LabelOf(x), string.Join(" · ", x.Lines.Select(l => l.Text)))).ToList();
        }

        /// <summary>
        /// Textes a poser dans une case : coin haut-gauche de chaque texte (mm, origine du cartouche), hauteur, gras.
        /// Intitule en haut, puis les lignes ; ce qui deborde en bas de la case n'est pas pose.
        /// </summary>
        public static List<(double X, double YTop, string Text, double SizeMm, bool Bold)> Texts(TitleCell cell)
        {
            var r = new List<(double, double, string, double, bool)>();
            double x = cell.X + 1.2, y = cell.Y + cell.H - 1.0;
            if (!string.IsNullOrEmpty(cell.Label))
            {
                r.Add((x, y, cell.Label, SizeMm(TitleTextSize.Label), false));
                y -= SizeMm(TitleTextSize.Label) * 1.6;
            }
            else y -= 1.5;
            foreach (var l in cell.Lines)
            {
                double h = SizeMm(l.Size);
                if (y - h < cell.Y + 0.4) break;
                r.Add((x, y, l.Text, h, l.Bold));
                y -= h * 1.55;
            }
            return r;
        }
    }
}

using System;
using System.Globalization;
using System.Text;

namespace DanCI.BOQ.Export.Pdf
{
    /// <summary>
    /// 0.195.0 — Habillage « cockpit » des documents PDF, dans l'esprit du tableau de bord : aurores lumineuses,
    /// equerres aux angles, ligne d'horizon, coins coupes. Pur decor dessine en SVG (aucune donnee, aucun
    /// quadrillage) ; les pages interieures restent claires pour l'impression.
    /// </summary>
    internal static class PdfChrome
    {
        private static readonly CultureInfo Inv = CultureInfo.InvariantCulture;
        private static string F(double v) => v.ToString("0.##", Inv);

        /// <summary>Fond de couverture sombre : nuit, deux aurores (cyan, violette), ligne d'horizon,
        /// cadre a coins coupes et equerres lumineuses aux quatre angles. Sans quadrillage.</summary>
        public static string CoverArt(double w = 595, double h = 842, bool building = true)
        {
            var sb = new StringBuilder();
            sb.Append("<svg xmlns='http://www.w3.org/2000/svg' width='").Append(F(w)).Append("' height='").Append(F(h))
              .Append("' viewBox='0 0 ").Append(F(w)).Append(' ').Append(F(h)).Append("' preserveAspectRatio='none'><defs>")
              .Append("<linearGradient id='bg' x1='0' y1='0' x2='1' y2='1'><stop offset='0' stop-color='#0A1730'/><stop offset='0.55' stop-color='#0C1D3C'/><stop offset='1' stop-color='#050A15'/></linearGradient>")
              .Append("<radialGradient id='a1' cx='0.12' cy='0.1' r='0.7'><stop offset='0' stop-color='#22E4FF' stop-opacity='0.26'/><stop offset='0.45' stop-color='#22E4FF' stop-opacity='0.07'/><stop offset='1' stop-color='#22E4FF' stop-opacity='0'/></radialGradient>")
              .Append("<radialGradient id='a2' cx='0.95' cy='0.9' r='0.65'><stop offset='0' stop-color='#8B6CFF' stop-opacity='0.26'/><stop offset='0.45' stop-color='#8B6CFF' stop-opacity='0.07'/><stop offset='1' stop-color='#8B6CFF' stop-opacity='0'/></radialGradient>")
              .Append("<linearGradient id='hz' x1='0' x2='1'><stop offset='0' stop-color='#22E4FF' stop-opacity='0'/><stop offset='0.35' stop-color='#22E4FF' stop-opacity='0.7'/><stop offset='0.5' stop-color='#E6FDFF'/><stop offset='0.65' stop-color='#8B6CFF' stop-opacity='0.7'/><stop offset='1' stop-color='#8B6CFF' stop-opacity='0'/></linearGradient>")
              .Append("<linearGradient id='ed' x1='0' y1='0' x2='1' y2='1'><stop offset='0' stop-color='#22E4FF' stop-opacity='0.55'/><stop offset='0.5' stop-color='#8B6CFF' stop-opacity='0.18'/><stop offset='1' stop-color='#22E4FF' stop-opacity='0.45'/></linearGradient>")
              .Append("</defs>");
            sb.Append("<rect width='").Append(F(w)).Append("' height='").Append(F(h)).Append("' fill='url(#bg)'/>");
            // Aurores : grandes ellipses floues (degrades radiaux).
            sb.Append("<rect width='").Append(F(w)).Append("' height='").Append(F(h)).Append("' fill='url(#a1)'/>");
            sb.Append("<rect width='").Append(F(w)).Append("' height='").Append(F(h)).Append("' fill='url(#a2)'/>");
            // Ruban d'aurore ondule (deux courbes remplies, tres transparentes).
            sb.Append("<path d='M0 ").Append(F(h * 0.36)).Append(" C ").Append(F(w * 0.25)).Append(' ').Append(F(h * 0.3)).Append(' ').Append(F(w * 0.5)).Append(' ').Append(F(h * 0.42)).Append(' ').Append(F(w)).Append(' ').Append(F(h * 0.33))
              .Append(" L ").Append(F(w)).Append(' ').Append(F(h * 0.37)).Append(" C ").Append(F(w * 0.55)).Append(' ').Append(F(h * 0.46)).Append(' ').Append(F(w * 0.3)).Append(' ').Append(F(h * 0.34)).Append(" 0 ").Append(F(h * 0.41)).Append(" Z' fill='#22E4FF' fill-opacity='0.05'/>");
            // Particules de lumiere (positions fixes).
            var rnd = new Random(7);
            for (int i = 0; i < 34; i++)
            {
                double x = rnd.NextDouble() * w, y = rnd.NextDouble() * h, r = 0.5 + rnd.NextDouble() * 1.1;
                string c = rnd.Next(4) == 0 ? "#C9B8FF" : "#BDF6FF";
                sb.Append("<circle cx='").Append(F(x)).Append("' cy='").Append(F(y)).Append("' r='").Append(F(r * 2.6)).Append("' fill='").Append(c).Append("' fill-opacity='0.08'/>");
                sb.Append("<circle cx='").Append(F(x)).Append("' cy='").Append(F(y)).Append("' r='").Append(F(r)).Append("' fill='").Append(c).Append("' fill-opacity='").Append(F(0.35 + rnd.NextDouble() * 0.5)).Append("'/>");
            }
            if (building)
            {
                // Silhouette d'immeuble en filets lumineux, posee sur l'horizon.
                double gy = h * 0.905, bx = w * 0.6;
                sb.Append("<g fill='none' stroke='#22E4FF' stroke-opacity='0.22' stroke-width='0.9'>");
                for (int i = 0; i < 6; i++)
                    sb.Append("<rect x='").Append(F(bx)).Append("' y='").Append(F(gy - (i + 1) * 34)).Append("' width='150' height='34'/>");
                sb.Append("<rect x='").Append(F(bx - 62)).Append("' y='").Append(F(gy - 102)).Append("' width='62' height='102'/>");
                sb.Append("</g>");
                for (int i = 0; i < 6; i++)
                    sb.Append("<rect x='").Append(F(bx - 4)).Append("' y='").Append(F(gy - (i + 1) * 34 - 1)).Append("' width='158' height='2' rx='1' fill='").Append(i % 2 == 0 ? "#22E4FF" : "#8B6CFF").Append("' fill-opacity='0.35'/>");
            }
            // Ligne d'horizon lumineuse.
            sb.Append("<rect x='0' y='").Append(F(h * 0.905)).Append("' width='").Append(F(w)).Append("' height='1.3' fill='url(#hz)'/>");
            sb.Append("<rect x='0' y='").Append(F(h * 0.905 - 3)).Append("' width='").Append(F(w)).Append("' height='7' fill='url(#hz)' fill-opacity='0.18'/>");
            // Cadre a coins coupes + equerres.
            sb.Append(Frame(14, 14, w - 28, h - 28, 22, "url(#ed)", "#22E4FF", 0.8, 34));
            sb.Append("</svg>");
            return sb.ToString();
        }

        /// <summary>Cadre a coins coupes (haut gauche, bas droite) avec equerres lumineuses (SVG partiel).</summary>
        public static string Frame(double x, double y, double w, double h, double cut, string edge, string accent, double edgeWidth = 0.8, double bracket = 30)
        {
            var sb = new StringBuilder();
            sb.Append("<path d='M").Append(F(x + cut)).Append(' ').Append(F(y)).Append(" L").Append(F(x + w - 4)).Append(' ').Append(F(y)).Append(" L").Append(F(x + w)).Append(' ').Append(F(y + 4))
              .Append(" L").Append(F(x + w)).Append(' ').Append(F(y + h - cut)).Append(" L").Append(F(x + w - cut)).Append(' ').Append(F(y + h)).Append(" L").Append(F(x + 4)).Append(' ').Append(F(y + h))
              .Append(" L").Append(F(x)).Append(' ').Append(F(y + h - 4)).Append(" L").Append(F(x)).Append(' ').Append(F(y + cut)).Append(" Z' fill='none' stroke='").Append(edge).Append("' stroke-width='").Append(F(edgeWidth)).Append("'/>");
            string tl = "M" + F(x) + " " + F(y + cut + bracket) + " L" + F(x) + " " + F(y + cut) + " L" + F(x + cut) + " " + F(y) + " L" + F(x + cut + bracket) + " " + F(y);
            string br = "M" + F(x + w) + " " + F(y + h - cut - bracket) + " L" + F(x + w) + " " + F(y + h - cut) + " L" + F(x + w - cut) + " " + F(y + h) + " L" + F(x + w - cut - bracket) + " " + F(y + h);
            foreach (string d in new[] { tl, br })
            {
                sb.Append("<path d='").Append(d).Append("' fill='none' stroke='").Append(accent).Append("' stroke-opacity='0.25' stroke-width='5'/>");
                sb.Append("<path d='").Append(d).Append("' fill='none' stroke='").Append(accent).Append("' stroke-width='1.8'/>");
            }
            for (int i = 0; i < 3; i++)
            {
                double tx = x + w - 20 - i * 8;
                sb.Append("<rect x='").Append(F(tx - 5)).Append("' y='").Append(F(y - 0.9)).Append("' width='5' height='1.8' fill='").Append(accent).Append("'/>");
            }
            return sb.ToString();
        }

        /// <summary>Habillage discret d'une page claire : rail lumineux sur le bord droit, equerres aux angles
        /// bas, petit halo en haut a droite. N'empiete pas sur le contenu ; imprime proprement.</summary>
        public static string LightPage(double w, double h)
        {
            var sb = new StringBuilder();
            sb.Append("<svg xmlns='http://www.w3.org/2000/svg' width='").Append(F(w)).Append("' height='").Append(F(h)).Append("' viewBox='0 0 ").Append(F(w)).Append(' ').Append(F(h)).Append("'><defs>")
              .Append("<linearGradient id='rl' x1='0' y1='0' x2='0' y2='1'><stop offset='0' stop-color='#00C8E6'/><stop offset='0.55' stop-color='#7B5CF0' stop-opacity='0.75'/><stop offset='1' stop-color='#7B5CF0' stop-opacity='0'/></linearGradient>")
              .Append("<radialGradient id='hl' cx='1' cy='0' r='0.3'><stop offset='0' stop-color='#22E4FF' stop-opacity='0.07'/><stop offset='1' stop-color='#22E4FF' stop-opacity='0'/></radialGradient>")
              .Append("</defs>");
            sb.Append("<rect width='").Append(F(w)).Append("' height='").Append(F(h)).Append("' fill='url(#hl)'/>");
            sb.Append("<rect x='").Append(F(w - 3)).Append("' y='0' width='3' height='").Append(F(h * 0.7)).Append("' fill='url(#rl)'/>");
            // equerres en bas
            sb.Append("<path d='M10 ").Append(F(h - 34)).Append(" L10 ").Append(F(h - 18)).Append(" L18 ").Append(F(h - 10)).Append(" L34 ").Append(F(h - 10)).Append("' fill='none' stroke='#00B8D4' stroke-width='1.2'/>");
            sb.Append("<path d='M").Append(F(w - 10)).Append(' ').Append(F(h - 34)).Append(" L").Append(F(w - 10)).Append(' ').Append(F(h - 18)).Append(" L").Append(F(w - 18)).Append(' ').Append(F(h - 10)).Append(" L").Append(F(w - 34)).Append(' ').Append(F(h - 10)).Append("' fill='none' stroke='#7B5CF0' stroke-width='1.2'/>");
            sb.Append("</svg>");
            return sb.ToString();
        }

        /// <summary>Bandeau sombre en tete de page (pleine largeur) : nuit, aurores, filet lumineux en bas,
        /// coin coupe en bas a droite, equerre a gauche.</summary>
        public static string HeaderBand(double w, double h)
        {
            var sb = new StringBuilder();
            sb.Append("<svg xmlns='http://www.w3.org/2000/svg' width='").Append(F(w)).Append("' height='").Append(F(h)).Append("' viewBox='0 0 ").Append(F(w)).Append(' ').Append(F(h)).Append("' preserveAspectRatio='none'><defs>")
              .Append("<linearGradient id='b' x1='0' y1='0' x2='1' y2='1'><stop offset='0' stop-color='#0C1D3C'/><stop offset='1' stop-color='#070F22'/></linearGradient>")
              .Append("<radialGradient id='c' cx='0.1' cy='0' r='0.6'><stop offset='0' stop-color='#22E4FF' stop-opacity='0.30'/><stop offset='1' stop-color='#22E4FF' stop-opacity='0'/></radialGradient>")
              .Append("<radialGradient id='v' cx='0.95' cy='1' r='0.5'><stop offset='0' stop-color='#8B6CFF' stop-opacity='0.28'/><stop offset='1' stop-color='#8B6CFF' stop-opacity='0'/></radialGradient>")
              .Append("<linearGradient id='l' x1='0' x2='1'><stop offset='0' stop-color='#22E4FF'/><stop offset='0.6' stop-color='#8B6CFF'/><stop offset='1' stop-color='#8B6CFF' stop-opacity='0.1'/></linearGradient>")
              .Append("</defs>");
            double cut = Math.Min(16, h / 3);
            string shape = "M0 0 L" + F(w) + " 0 L" + F(w) + " " + F(h - cut) + " L" + F(w - cut) + " " + F(h) + " L0 " + F(h) + " Z";
            sb.Append("<path d='").Append(shape).Append("' fill='url(#b)'/>");
            sb.Append("<path d='").Append(shape).Append("' fill='url(#c)'/>");
            sb.Append("<path d='").Append(shape).Append("' fill='url(#v)'/>");
            sb.Append("<rect x='0' y='").Append(F(h - 1.6)).Append("' width='").Append(F(w - cut)).Append("' height='1.6' fill='url(#l)'/>");
            sb.Append("<path d='M").Append(F(w - cut - 0.5)).Append(' ').Append(F(h - 0.8)).Append(" L").Append(F(w - 0.5)).Append(' ').Append(F(h - cut - 0.3)).Append("' stroke='#8B6CFF' stroke-width='1.6'/>");
            // equerre lumineuse a gauche, petits reperes a droite
            sb.Append("<path d='M12 ").Append(F(h - 12)).Append(" L12 12 L28 12' fill='none' stroke='#22E4FF' stroke-opacity='0.3' stroke-width='4'/>");
            sb.Append("<path d='M12 ").Append(F(h - 12)).Append(" L12 12 L28 12' fill='none' stroke='#22E4FF' stroke-width='1.4'/>");
            for (int i = 0; i < 3; i++)
                sb.Append("<rect x='").Append(F(w - 30 - i * 8)).Append("' y='6' width='5' height='1.6' fill='#22E4FF'/>");
            sb.Append("</svg>");
            return sb.ToString();
        }

        /// <summary>Puce de titre : petit losange coupe cyan → violet.</summary>
        public static string TitleMark() =>
            "<svg xmlns='http://www.w3.org/2000/svg' width='12' height='12' viewBox='0 0 12 12'><defs><linearGradient id='m' x1='0' y1='0' x2='1' y2='1'>" +
            "<stop offset='0' stop-color='#00C8E6'/><stop offset='1' stop-color='#7B5CF0'/></linearGradient></defs>" +
            "<path d='M3 0 L12 0 L12 9 L9 12 L0 12 L0 3 Z' fill='url(#m)'/><path d='M3.5 3.5 L8.5 3.5 L8.5 8.5 L3.5 8.5 Z' fill='#FFFFFF' fill-opacity='0.85'/></svg>";
    }
}

namespace DanCI.BOQ.Export.Pdf
{
    using System.Linq;
    using QuestPDF.Fluent;
    using QuestPDF.Helpers;
    using QuestPDF.Infrastructure;

    /// <summary>0.195.0 : bandeau « cockpit » en image PNG (pour Excel), dessine avec le meme fond que le PDF.</summary>
    internal static class ChromeImages
    {
        public static byte[] Banner(float widthPt, float heightPt)
        {
            BoqPdfWriter.EnsureConfigured();
            var doc = Document.Create(c => c.Page(p =>
            {
                p.Size(new PageSize(widthPt, heightPt));
                p.Margin(0);
                p.Background().Svg(PdfChrome.CoverArt(widthPt, heightPt, building: false));
                p.Content().Text(string.Empty);
            }));
            return doc.GenerateImages(new ImageGenerationSettings { ImageFormat = ImageFormat.Png, RasterDpi = 144 }).First();
        }
    }
}

using System;
using System.Collections.Generic;
using System.Linq;
using DanCI.BOQ.Core;
using DanCI.BOQ.Core.Audit;
using QuestPDF.Fluent;
using QuestPDF.Helpers;
using QuestPDF.Infrastructure;

namespace DanCI.BOQ.Export.Pdf
{
    /// <summary>
    /// GUIDE UTILISATEUR en francais (PDF) : installation, premiers pas, reglages du metre, prix,
    /// sous-detail, planning et Gantt, Studio 4D, exports, hypotheses a valider, depannage.
    /// Les illustrations sont produites par l'extension sur un projet exemple (tableau de bord,
    /// Gantt) et par des schemas : ce ne sont pas des captures d'ecran de Revit.
    /// </summary>
    public static class UserGuidePdf
    {
        // Palette « chic » : bleu nuit, cyan et violet (memes teintes que la fenetre), orange pour les pastilles.
        private const string Blue = "#13294B";
        private const string Night = "#0B1730";
        private const string Cyan = "#0097B2";
        private const string Violet = "#6E56CF";
        private const string Accent = "#D9480F";
        private const string Soft = "#F3F7FC";
        private const string Ink = "#1E2A3B";
        private const string Muted = "#6B7A90";
        public const string LinkedInUrl = "https://www.linkedin.com/in/daniel-amisi-ridvan-6a7267214";
        private const string LinkedInLabel = "linkedin.com/in/daniel-amisi-ridvan-6a7267214";
        private const string Email = "ridvadany@gmail.com";
        private const string Email2 = "ridvadany@outlook.com";

        /// <summary>Filet en degrade cyan → violet qui s'efface (SVG).</summary>
        private static string Rule(int width = 600) =>
            "<svg xmlns='http://www.w3.org/2000/svg' width='" + width + "' height='4' viewBox='0 0 " + width + " 4'><defs><linearGradient id='g' x1='0' x2='1'>" +
            "<stop offset='0' stop-color='#00B8D4'/><stop offset='0.55' stop-color='#6E56CF'/><stop offset='1' stop-color='#6E56CF' stop-opacity='0'/></linearGradient></defs>" +
            "<rect width='" + width + "' height='2.4' rx='1.2' fill='url(#g)'/></svg>";

        /// <param name="dashboardSvg">Tableau de bord exporte d'un projet exemple (facultatif).</param>
        /// <param name="ganttSvgs">Pages de Gantt d'un projet exemple (facultatif).</param>
        /// <param name="captures">Vraies captures des fenetres sur le poste de l'utilisateur (PNG), par ecran :
        /// fenetre, boq, audit, forfaits, bpu, sousdetail, planning, parametres, studio, descriptif, temps (facultatif).</param>
        public static byte[] Generate(string dashboardSvg = null, IReadOnlyList<string> ganttSvgs = null, IReadOnlyDictionary<string, byte[]> captures = null)
        {
            BoqPdfWriter.EnsureConfigured();
            shots = captures ?? new Dictionary<string, byte[]>();
            return Document.Create(doc =>
            {
                // Couverture pleine page, bleu nuit.
                doc.Page(page =>
                {
                    page.Size(PageSizes.A4);
                    page.Margin(0);
                    page.PageColor(Night);
                    page.Background().Svg(CoverBackground());
                    page.Content().Element(Cover);
                    page.Footer().Element(CoverFooter);
                });
                doc.Page(page =>
                {
                    page.Size(PageSizes.A4);
                    page.MarginHorizontal(46);
                    page.MarginTop(30);
                    page.MarginBottom(34);
                    page.DefaultTextStyle(t => t.FontSize(9.8f).LineHeight(1.42f).FontColor(Ink));
                    page.Header().PaddingBottom(10).Column(h =>
                    {
                        h.Item().Row(r =>
                        {
                            r.RelativeItem().Text(t =>
                            {
                                t.Span("DanCI").SemiBold().FontColor(Blue).FontSize(8.5f);
                                t.Span("   Métré & BOQ · Guide utilisateur").FontColor(Muted).FontSize(8);
                            });
                            r.ConstantItem(120).AlignRight().Text("version " + ProductInfo.ApplicationVersion).FontSize(8).FontColor(Muted);
                        });
                        h.Item().PaddingTop(3).Height(3).Svg(Rule(520)).FitArea();
                    });
                    page.Footer().Row(r =>
                    {
                        r.RelativeItem().AlignBottom().Text("Daniel AMISI RIDVAN · DanCI — Métré & BOQ").FontSize(7.5f).FontColor(Muted);
                        r.AutoItem().Background(Blue).CornerRadius(8).PaddingVertical(2).PaddingHorizontal(9).Text(t =>
                        {
                            t.DefaultTextStyle(x => x.FontSize(8).FontColor(Colors.White).SemiBold());
                            t.CurrentPageNumber();
                            t.Span(" / ");
                            t.TotalPages();
                        });
                    });
                    page.Content().Column(col =>
                    {
                        col.Spacing(7);
                        Author(col, first: true);
                        Contents(col);
                        foreach (var section in Sections(dashboardSvg, ganttSvgs)) section(col);
                    });
                });
                // Quatrieme de couverture : bleu nuit, contact de l'auteur.
                doc.Page(page =>
                {
                    page.Size(PageSizes.A4);
                    page.Margin(0);
                    page.PageColor(Night);
                    page.Background().Svg(CoverBackground());
                    page.Content().Element(BackCover);
                });
            }).GeneratePdf();
        }

        [ThreadStatic] private static IReadOnlyDictionary<string, byte[]> shots;

        /// <summary>Maquette annotee, puis la vraie capture de l'ecran si elle a ete prise sur le poste.</summary>
        private static void Screen(ColumnDescriptor col, string svg, string caption, float height, string captureKey)
        {
            Figure(col, svg, caption + " (maquette annotée : les numéros renvoient aux explications).", height);
            if (captureKey != null && shots != null && shots.TryGetValue(captureKey, out byte[] png) && png != null && png.Length > 0)
            {
                col.Item().PaddingTop(6).Border(0.6f).BorderColor("#D5DFEC").CornerRadius(8).Padding(3).Image(png).FitWidth();
                col.Item().AlignCenter().Text("Capture réelle de cet écran sur votre projet.").FontSize(8).Italic().FontColor(Colors.Grey.Darken2);
            }
        }

        /// <summary>Vraie capture seule (ecrans sans maquette).</summary>
        private static void Shot(ColumnDescriptor col, string key, string caption)
        {
            if (shots == null || !shots.TryGetValue(key, out byte[] png) || png == null || png.Length == 0) return;
            col.Item().PaddingTop(6).Border(0.6f).BorderColor("#D5DFEC").CornerRadius(8).Padding(3).Image(png).FitWidth();
            col.Item().AlignCenter().Text(caption + " — capture réelle sur votre projet.").FontSize(8).Italic().FontColor(Colors.Grey.Darken2);
        }

        /// <summary>Explication des pastilles numerotees.</summary>
        private static void Callouts(ColumnDescriptor col, params string[] items)
        {
            int i = 0;
            foreach (string s in items)
            {
                i++;
                col.Item().PaddingLeft(4).Row(r =>
                {
                    r.ConstantItem(17).Height(17).Background(Accent).CornerRadius(8.5f).AlignCenter().AlignMiddle().Text(i.ToString()).FontColor(Colors.White).Bold().FontSize(8f);
                    r.ConstantItem(7);
                    r.RelativeItem().Text(T(s));
                });
            }
        }

        // ------------------------------------------------------------ mise en forme
        /// <summary>Ouverture de chapitre : grand numero fin, titre fin, filet degrade.</summary>
        private static void H1(ColumnDescriptor col, string number, string title)
        {
            col.Item().PageBreak();
            col.Item().Section("ch" + number).PaddingTop(6).Row(r =>
            {
                r.AutoItem().AlignBottom().Text(number.PadLeft(2, '0')).FontSize(40).Light().FontColor(Cyan);
                r.ConstantItem(14);
                r.RelativeItem().AlignBottom().PaddingBottom(7).Column(c =>
                {
                    c.Item().Text("CHAPITRE " + number).FontSize(7.5f).SemiBold().LetterSpacing(0.18f).FontColor(Muted);
                    c.Item().Text(title).FontSize(20).Light().FontColor(Blue);
                });
            });
            col.Item().PaddingBottom(4).Height(3).Svg(Rule(520)).FitArea();
            int idx = int.TryParse(number, out int nn) ? nn - 1 : -1;
            if (idx >= 0 && idx < Leads.Length)
                col.Item().PaddingBottom(6).Text(Leads[idx]).FontSize(11).Light().Italic().FontColor(Muted);
        }

        /// <summary>Intertitre : filet cyan a gauche, texte bleu nuit demi-gras.</summary>
        private static void H2(ColumnDescriptor col, string title) =>
            col.Item().PaddingTop(10).PaddingBottom(1).Row(r =>
            {
                r.ConstantItem(3).Background(Cyan).CornerRadius(1.5f);
                r.ConstantItem(8);
                r.RelativeItem().Text(title).FontSize(12.5f).SemiBold().FontColor(Blue);
            });

        /// <summary>Symboles absents de la police du PDF : retires (le texte reste lisible sans eux).</summary>
        private static string T(string s)
        {
            if (string.IsNullOrEmpty(s)) return s;
            foreach (string sym in new[] { "✅", "⚠️", "⚠", "✍", "💾", "🎬", "📌", "📄", "⏺", "⏸", "▶", "▤", "⊙", "↺", "▮▮", "✕", "✓", "◐", "○" })
                s = s.Replace(sym + " ", string.Empty).Replace(sym, string.Empty);
            return s.Replace("Voir (dans la fenêtre)", "Voir");
        }

        private static void P(ColumnDescriptor col, string text) => col.Item().Text(T(text));

        private static void Steps(ColumnDescriptor col, params string[] steps)
        {
            int i = 0;
            foreach (string s in steps)
            {
                i++;
                col.Item().PaddingLeft(6).Row(r =>
                {
                    r.ConstantItem(18).Height(18).Background(Blue).CornerRadius(9).AlignCenter().AlignMiddle().Text(i.ToString()).FontColor(Colors.White).Bold().FontSize(8.5f);
                    r.ConstantItem(8);
                    r.RelativeItem().Text(T(s));
                });
            }
        }

        private static void Bullets(ColumnDescriptor col, params string[] items)
        {
            foreach (string s in items)
                col.Item().PaddingLeft(10).Row(r =>
                {
                    r.ConstantItem(12).PaddingTop(4.5f).Height(5).Width(5).Background(Cyan).CornerRadius(2.5f);
                    r.RelativeItem().Text(T(s));
                });
        }

        /// <summary>Encadre : carte arrondie, filet de couleur a gauche, titre en petites capitales.</summary>
        private static void Note(ColumnDescriptor col, string title, string text, string color = Accent) =>
            col.Item().PaddingVertical(5).Background(Soft).CornerRadius(8).Border(0.6f).BorderColor("#DCE6F2").Row(r =>
            {
                r.ConstantItem(4).Background(color == Blue ? Cyan : color).CornerRadius(2);
                r.RelativeItem().Padding(10).Column(c =>
                {
                    c.Item().Text(title.ToUpperInvariant()).FontSize(8).SemiBold().LetterSpacing(0.08f).FontColor(color == Blue ? Cyan : color);
                    c.Item().PaddingTop(2).Text(T(text));
                });
            });

        private static void Table(ColumnDescriptor col, string[] head, params string[][] rows) =>
            col.Item().PaddingVertical(4).Table(t =>
            {
                t.ColumnsDefinition(c =>
                {
                    c.RelativeColumn(1.1f);
                    for (int i = 1; i < head.Length; i++) c.RelativeColumn(2.4f);
                });
                t.Header(h =>
                {
                    foreach (string x in head) h.Cell().Background(Blue).PaddingVertical(5).PaddingHorizontal(6).Text(x.ToUpperInvariant()).FontColor(Colors.White).SemiBold().FontSize(7.8f).LetterSpacing(0.05f);
                });
                int k = 0;
                foreach (string[] row in rows)
                {
                    bool z = k++ % 2 == 1;
                    for (int i = 0; i < row.Length; i++)
                    {
                        var text = t.Cell().Background(z ? "#F6F9FD" : Colors.White).BorderBottom(0.5f).BorderColor("#E3EAF3").PaddingVertical(4.5f).PaddingHorizontal(6)
                            .Text(T(row[i])).FontSize(8.5f);
                        if (i == 0) text.SemiBold().FontColor(Blue);
                    }
                }
            });

        private static void Figure(ColumnDescriptor col, string svg, string caption, float height)
        {
            if (string.IsNullOrEmpty(svg)) return;
            col.Item().PaddingTop(8).Border(0.6f).BorderColor("#D5DFEC").CornerRadius(8).Padding(4).MaxHeight(Math.Max(height, 330)).Svg(svg).FitArea();
            col.Item().PaddingTop(2).AlignCenter().Text(caption).FontSize(8).Italic().FontColor(Muted);
        }

        // ------------------------------------------------------------ couverture et sommaire
        /// <summary>Fond de couverture : degrade nuit, halo cyan, filets de construction (SVG pleine page A4).</summary>
        /// <summary>Fond de couverture (0.195.0 : habillage « cockpit » commun, sans quadrillage).</summary>
        internal static string CoverBackground(bool forQuote = false) =>
            forQuote ? PdfChrome.CoverArt()
                     : PdfChrome.CoverArt().Replace("</svg>", "<rect x='56' y='300' width='230' height='2.5' rx='1.2' fill='url(#hz)'/></svg>");

        /// <summary>Quatrieme de couverture : promesse du logiciel, auteur et lien LinkedIn.</summary>
        private static void BackCover(IContainer container)
        {
            container.PaddingHorizontal(56).PaddingTop(200).Column(col =>
            {
                col.Item().Text("DanCI").FontSize(40).Light().FontColor("#F2F6FF");
                col.Item().Text("Métré & BOQ pour Revit").FontSize(16).Light().FontColor("#BFEFFF");
                col.Item().PaddingTop(12).Width(230).Height(3).Svg(Rule(230)).FitArea();
                col.Item().PaddingTop(18).Width(360).Text("Un métré juste, lisible et vérifiable : chaque quantité vient de la maquette ou porte son hypothèse, " +
                    "chaque ligne du devis renvoie à ses éléments Revit, et le même modèle alimente le planning, la simulation 4D et le dossier d'exports.")
                    .FontSize(11).Light().FontColor("#C9D6EA").LineHeight(1.5f);
                col.Item().PaddingTop(60).Text("CONÇU PAR").FontSize(8).SemiBold().LetterSpacing(0.25f).FontColor("#6FD3E6");
                col.Item().PaddingTop(4).Text("Daniel AMISI RIDVAN").FontSize(16).Light().FontColor("#F2F6FF");
                col.Item().Text("Ingénieur civil BTP — coordination Architecture · Structure · MEP, BIM et supervision de projets").FontSize(9).Italic().FontColor("#8FA6C8");
                col.Item().PaddingTop(10).Row(r =>
                {
                    r.ConstantItem(26).Height(26).Background("#0A66C2").CornerRadius(5).AlignCenter().AlignMiddle().Text("in").FontSize(13).Bold().FontColor(Colors.White);
                    r.ConstantItem(10);
                    r.RelativeItem().AlignMiddle().Hyperlink(LinkedInUrl).Text(LinkedInLabel).FontSize(10).Underline().FontColor("#BFEFFF");
                });
                col.Item().PaddingTop(6).Row(r =>
                {
                    r.ConstantItem(26).Height(26).Background("#00B8D4").CornerRadius(5).AlignCenter().AlignMiddle().Text("@").FontSize(13).Bold().FontColor("#0B1730");
                    r.ConstantItem(10);
                    r.RelativeItem().AlignMiddle().Text(t =>
                    {
                        t.Hyperlink(Email, "mailto:" + Email).FontSize(10).Underline().FontColor("#BFEFFF");
                        t.Span("   ·   ").FontSize(10).FontColor("#8FA6C8");
                        t.Hyperlink(Email2, "mailto:" + Email2).FontSize(10).Underline().FontColor("#BFEFFF");
                    });
                });
                col.Item().PaddingTop(80).Text("Version " + ProductInfo.ApplicationVersion + "  ·  Revit 2025 · 2026 · 2027").FontSize(8.5f).FontColor("#8FA6C8");
            });
        }

        /// <summary>Bas de couverture : auteur, version, mention des illustrations.</summary>
        private static void CoverFooter(IContainer container)
        {
            container.PaddingHorizontal(56).PaddingBottom(44).Column(col =>
            {
                col.Item().Row(r =>
                {
                    r.RelativeItem().Column(c =>
                    {
                        c.Item().Text("Daniel AMISI RIDVAN").FontSize(12).SemiBold().FontColor("#F2F6FF");
                        c.Item().Text("Ingénieur civil BTP · BIM · Autodesk Certified Instructor").FontSize(9).Italic().FontColor("#8FA6C8");
                        c.Item().Hyperlink(LinkedInUrl).Text(LinkedInLabel).FontSize(8.5f).FontColor("#6FD3E6");
                        c.Item().Hyperlink("mailto:" + Email).Text(Email).FontSize(8.5f).FontColor("#6FD3E6");
                    });
                    r.AutoItem().AlignBottom().Border(0.8f).BorderColor("#5500E5FF").CornerRadius(10).PaddingVertical(4).PaddingHorizontal(12)
                        .Text("Version " + ProductInfo.ApplicationVersion + "  ·  Revit 2025 · 2026 · 2027").FontSize(9).FontColor("#BFEFFF");
                });
                col.Item().PaddingTop(16).Text("Les figures sont produites par l'extension sur un projet exemple ou sont des schémas ; l'aspect exact des fenêtres peut différer légèrement selon votre écran.")
                    .FontSize(7.5f).Italic().FontColor("#6B7FA0");
            });
        }

        private static void Cover(IContainer container)
        {
            container.PaddingHorizontal(56).PaddingTop(150).PaddingBottom(48).Column(col =>
            {
                col.Item().Text("GUIDE UTILISATEUR").FontSize(10).SemiBold().LetterSpacing(0.3f).FontColor("#6FD3E6");
                col.Item().PaddingTop(10).Text("DanCI").FontSize(64).Light().FontColor("#F2F6FF");
                col.Item().Text("Métré & BOQ pour Revit").FontSize(24).Light().FontColor("#BFEFFF");
                col.Item().Height(30);
                col.Item().PaddingTop(8).Width(300).Text("Du modèle Revit au devis : métré, bordereau des prix, sous-détail, planning, simulation 4D et dossier d'exports.")
                    .FontSize(11.5f).Light().Italic().FontColor("#C9D6EA");
            });
        }

        /// <summary>Le mot de l'auteur : qui a concu l'extension, pourquoi, et pourquoi dans Revit.</summary>
        /// <summary>Photo de l'auteur (ressource incorporee) ; null si absente.</summary>
        private static byte[] AuthorPhoto()
        {
            try
            {
                using (var st = typeof(UserGuidePdf).Assembly.GetManifestResourceStream("DanCI.BOQ.Export.author.png"))
                {
                    if (st == null) return null;
                    using (var ms = new System.IO.MemoryStream()) { st.CopyTo(ms); return ms.ToArray(); }
                }
            }
            catch (Exception) { return null; }
        }

        /// <summary>Chiffre cle de l'auteur : grand nombre fin, legende courte.</summary>
        private static void KeyFigure(RowDescriptor r, string value, string label)
        {
            r.RelativeItem().Background(Soft).CornerRadius(8).Border(0.6f).BorderColor("#DCE6F2").PaddingVertical(8).PaddingHorizontal(8).Column(c =>
            {
                c.Item().AlignCenter().Text(value).FontSize(20).Light().FontColor(Cyan);
                c.Item().AlignCenter().Text(label).FontSize(7.8f).FontColor(Muted).LineHeight(1.2f);
            });
        }

        /// <summary>
        /// Le mot de l'auteur : presentation de Daniel AMISI RIDVAN (d'apres son CV), sa vision des projets, sa
        /// maniere de les gerer, et pourquoi les utilisateurs de Revit ont besoin d'un outil comme DanCI.
        /// </summary>
        private static void Author(ColumnDescriptor col, bool first = false)
        {
            if (!first) col.Item().PageBreak();
            col.Item().Text("Le mot de l'auteur").FontSize(24).Light().FontColor(Blue);
            col.Item().PaddingBottom(6).Height(3).Svg(Rule(300)).FitArea();

            // Carte d'identite
            byte[] photo = AuthorPhoto();
            col.Item().Background(Night).CornerRadius(10).Padding(16).Row(card =>
            {
                if (photo != null)
                {
                    card.ConstantItem(92).AlignMiddle().Height(92).Width(92).Image(photo).FitArea();
                    card.ConstantItem(16);
                }
                card.RelativeItem().AlignMiddle().Column(c =>
            {
                c.Item().Text("DANIEL AMISI RIDVAN").FontSize(17).Light().LetterSpacing(0.06f).FontColor("#F2F6FF");
                c.Item().PaddingTop(2).Text("Ingénieur civil BTP — Coordination Architecture · Structure · MEP, BIM et supervision de projets")
                    .FontSize(10).FontColor("#BFEFFF");
                c.Item().PaddingTop(6).Text("Autodesk Certified Instructor · Partenaire Autodesk pour l'Afrique centrale · Kinshasa, République démocratique du Congo")
                    .FontSize(8.5f).Italic().FontColor("#8FA6C8");
                c.Item().PaddingTop(3).Text("Mastère Spécialisé Avancé en cours — Énergies renouvelables et durabilité dans le bâtiment (2026-2028)")
                    .FontSize(8.5f).FontColor("#6FD3E6");
                c.Item().PaddingTop(10).Row(r =>
                {
                    r.ConstantItem(22).Height(22).Background("#0A66C2").CornerRadius(4).AlignCenter().AlignMiddle().Text("in").FontSize(11).Bold().FontColor(Colors.White);
                    r.ConstantItem(8);
                    r.RelativeItem().AlignMiddle().Hyperlink(LinkedInUrl).Text(LinkedInLabel).FontSize(9).Underline().FontColor("#6FD3E6");
                });
                c.Item().PaddingTop(5).Row(r =>
                {
                    r.ConstantItem(22).Height(22).Background("#00B8D4").CornerRadius(4).AlignCenter().AlignMiddle().Text("@").FontSize(11).Bold().FontColor("#0B1730");
                    r.ConstantItem(8);
                    r.AutoItem().AlignMiddle().Hyperlink("mailto:" + Email).Text(Email).FontSize(9).Underline().FontColor("#6FD3E6");
                    r.AutoItem().AlignMiddle().Text("   ·   ").FontSize(9).FontColor("#8FA6C8");
                    r.AutoItem().AlignMiddle().Hyperlink("mailto:" + Email2).Text(Email2).FontSize(9).Underline().FontColor("#6FD3E6");
                });
            });
            });

            // Chiffres cles (tires du CV)
            col.Item().PaddingTop(4).Row(r =>
            {
                KeyFigure(r, "2019", "dans la construction\ndepuis");
                r.ConstantItem(6);
                KeyFigure(r, "40+", "ingénieurs et architectes\nformés à Revit");
                r.ConstantItem(6);
                KeyFigure(r, "6", "pays africains\nde mission");
                r.ConstantItem(6);
                KeyFigure(r, "4", "chantiers supervisés\nen parallèle");
                r.ConstantItem(6);
                KeyFigure(r, "60 j", "d'avance sur l'échéance\ncontractuelle");
            });

            // Les questions a l'origine du logiciel (texte de l'auteur).
            col.Item().PaddingTop(6).ShowEntire().Column(q =>
            {
                H2(q, "Les questions qui ont fait naître DanCI");
                q.Item().PaddingTop(2).Text("Ce que je me suis demandé en concevant ce logiciel :").Italic().FontColor(Muted);
                foreach (string question in new[]
                {
                    "Comment maîtriser réellement la planification d'un projet de construction sans disposer d'outils visuels adaptés ?",
                    "Comment présenter un rapport de planification digne d'un véritable planificateur de projet, avec des arguments techniques et financiers convaincants ?",
                    "Comment documenter efficacement son planning, maîtriser les coûts par rapport à l'avancement des travaux, vérifier la fiabilité des quantités de matériaux et anticiper les éventuels déficits budgétaires ?",
                    "Quelle méthode adopter ? Quels outils utiliser ? Et surtout, comment automatiser les tâches répétitives de planification et de suivi ?",
                    "Et la question fondamentale : comment produire, à partir d'une seule maquette, les livrables d'un Avant-Projet Détaillé (APD) et d'un Dossier d'Appel d'Offres (DAO) ?"
                })
                {
                    q.Item().PaddingTop(4).Background(Soft).CornerRadius(8).Row(r =>
                    {
                        r.ConstantItem(4).Background(Cyan).CornerRadius(2);
                        r.ConstantItem(26).AlignMiddle().AlignCenter().Text("?").FontSize(16).Light().FontColor(Cyan);
                        r.RelativeItem().PaddingVertical(7).PaddingRight(10).Text(question).FontSize(10).Light().Italic().FontColor(Blue);
                    });
                }
            });
            // APD et DAO : les livrables attendus, et ce que DanCI en produit.
            col.Item().PaddingTop(6).ShowEntire().Column(ad =>
            {
                ad.Item().Text("APD et DAO : les livrables attendus, et la part que DanCI produit depuis la maquette").FontSize(10.5f).SemiBold().FontColor(Blue);
                ad.Item().PaddingTop(4).Row(r =>
                {
                    void Phase(RowDescriptor row, string title, (string Item, int Level)[] items)
                    {
                        row.RelativeItem().Background(Soft).CornerRadius(8).Border(0.6f).BorderColor("#DCE6F2").Padding(9).Column(c =>
                        {
                            c.Item().Text(title).FontSize(9.5f).SemiBold().FontColor(Blue);
                            foreach (var (item, level) in items)
                            {
                                c.Item().PaddingTop(4).Row(l =>
                                {
                                    string bg = level == 2 ? "#00B8D4" : "#FFC24D";
                                    string fg = "#0B1730";
                                    string tag = level == 2 ? "DanCI" : "À joindre";
                                    l.ConstantItem(52).AlignTop().PaddingTop(1).Background(bg).CornerRadius(6).PaddingVertical(1).AlignCenter()
                                        .Text(tag).FontSize(6.5f).SemiBold().FontColor(fg);
                                    l.ConstantItem(6);
                                    l.RelativeItem().Text(item).FontSize(8.3f).LineHeight(1.25f);
                                });
                            }
                        });
                    }
                    Phase(r, "Avant-Projet Détaillé (APD)", new[]
                    {
                        ("Plans d'exécution : vue 3D, plans de chaque niveau, coupes, façades, détails (paillasses, implantation des équipements) — extraits automatiquement de la maquette", 2),
                        ("Plans techniques des réseaux : vues électricité, plomberie, ventilation et hottes, sécurité incendie, schémas unifilaires — extraits automatiquement de la maquette", 2),
                        ("Cahier des Spécifications Techniques Détaillées (CSTD) — rédigé depuis les descriptions du modèle (BOQ descriptif)", 2),
                        ("Métré quantitatif détaillé et Bordereau des Prix Unitaires (BPU)", 2),
                        ("PGES type du site (déchets, poussières, bruit, santé et sécurité, prévention des infections, EAS/HS, plaintes), conforme au CGES", 1)
                    });
                    r.ConstantItem(8);
                    Phase(r, "Dossier d'Appel d'Offres (DAO)", new[]
                    {
                        ("Cadre du Devis Quantitatif et Estimatif (DQE)", 2),
                        ("Clauses environnementales et sociales (poussières, protection des ouvriers, déchets de chantier, biomédicaux et dangereux, prévention des infections, maintien des services de l'hôpital, retrait de l'amiante le cas échéant)", 1),
                        ("Projet de calendrier d'exécution des travaux — planning et export MS Project / Primavera", 2)
                    });
                });
                ad.Item().PaddingTop(4).Text("DanCI extrait automatiquement de la maquette les plans, coupes, façades, détails et plans des réseaux, et produit le métré, le BPU, le DQE, " +
                                             "le CSTD et le calendrier d'exécution, sans ressaisie. Le PGES et les clauses environnementales et sociales, propres au site et au CGES du projet, sont à joindre au dossier.")
                    .FontSize(8.5f).Italic().FontColor(Muted);
            });
            P(col, "Chaque fois que je travaille sur un projet, je me retrouve confronté à ces réalités : passer des heures à refaire les mêmes métrés, comparer plusieurs " +
                   "quantifications, reprendre les plannings, vérifier les budgets et recommencer certaines opérations plusieurs fois, pour finalement constater des écarts " +
                   "ou des erreurs qui auraient pu être anticipés.");
            // Citation mise en avant
            col.Item().PaddingVertical(6).BorderLeft(3).BorderColor(Cyan).PaddingLeft(14).PaddingVertical(4)
                .Text("L'ingénieur ne recherche pas simplement des raccourcis. Il recherche l'automatisation, la fiabilité et surtout la maîtrise de ses projets.")
                .FontSize(14).Light().Italic().FontColor(Blue).LineHeight(1.35f);
            P(col, "Je travaille quotidiennement sur cette problématique. Je ne prétends pas avoir trouvé une solution miracle à 100 %, mais j'ai déjà réussi à résoudre " +
                   "une grande partie de ces difficultés.");
            P(col, "Imaginez pouvoir passer de la conception à la quantification des matériaux, puis à la planification des tâches, à la budgétisation et au suivi " +
                   "automatisé des coûts, sans quitter votre environnement de travail. C'est précisément ce que j'ai développé : une extension qui centralise ces " +
                   "fonctionnalités directement dans Revit, dans un seul environnement, avec un poids d'environ 4 Mo seulement.");
            // Parcours de la valeur : conception -> quantites -> planning -> budget -> suivi
            col.Item().PaddingVertical(4).Row(r =>
            {
                string[] steps = { "Conception", "Quantités", "Planification", "Budget", "Suivi des coûts" };
                for (int i = 0; i < steps.Length; i++)
                {
                    string st = steps[i];
                    bool last = i == steps.Length - 1;
                    r.RelativeItem().Background(i == 0 ? Night : Blue).CornerRadius(12).PaddingVertical(6).AlignCenter()
                        .Text(st).FontSize(8.5f).SemiBold().FontColor(i == 0 ? "#6FD3E6" : Colors.White);
                    if (!last) r.ConstantItem(14).AlignMiddle().AlignCenter().Text("›").FontSize(14).FontColor(Cyan);
                }
            });
            Bullets(col,
                "Moins de manipulations inutiles.",
                "Moins de fichiers dispersés.",
                "Moins de tâches répétitives.",
                "Davantage de temps consacré à l'analyse et à la prise de décision.");
            col.Item().PaddingTop(4).Background(Night).CornerRadius(10).PaddingVertical(12).PaddingHorizontal(16)
                .Text("La technologie doit nous permettre de mieux concevoir, mais aussi de mieux planifier, mieux gérer et mieux contrôler nos projets.")
                .FontSize(12).Light().Italic().FontColor("#F2F6FF").LineHeight(1.35f);

            H2(col, "Parcours");
            P(col, "Ingénieur civil BTP (INBTP Kinshasa, constructions industrielles, bâtiments et infrastructures), je travaille dans la construction depuis 2019. " +
                   "J'ai commencé en agence d'architecture, auprès de l'architecte Selmani Stanis : études techniques, métrés, études de prix, contrôle de conformité " +
                   "des plans aux cahiers des charges, expertises et contre-expertises — dont l'audit du site FECOFA, où il fallait confronter les quantités exécutées " +
                   "au décompte de l'entreprise. Neuf projets menés à Kinshasa m'ont appris à lire un projet du point de vue de l'architecte avant de le vérifier du point de vue de l'ingénieur.");
            P(col, "Ce double regard est devenu ma manière de travailler. Chez ELK'S CONSTRUCT, j'ai conçu l'architecture et la structure d'un immeuble R+7-1 à usage multiple " +
                   "(salles de fête, parking, suites, piscine, restaurant panoramique), avec ses métrés et ses études de prix. Sur le projet PDLT, j'ai supervisé quatre chantiers " +
                   "publics en même temps — deux écoles, deux centres de santé — et le projet a été livré soixante jours avant l'échéance. Aujourd'hui, avec Consultations et " +
                   "Projets d'Afrique, je coordonne des projets BIM architecture / structure / MEP et je forme des ingénieurs et des architectes en RDC, en Guinée, au Gabon, " +
                   "au Cameroun, au Burkina Faso et au Congo-Brazzaville.");

            H2(col, "Ma vision des projets");
            P(col, "Un projet réussit quand les disciplines convergent. Mon métier, au quotidien, est de faire converger les intentions architecturales, les contraintes de " +
                   "structure et les réseaux MEP en un dossier cohérent, constructible et conforme. Ingénieur concepteur, je conçois les ouvrages, puis je contrôle, " +
                   "je coordonne et je fais aboutir les livrables d'un portefeuille de projets.");
            Bullets(col,
                "Une seule vérité : la maquette. Plans, quantités, prix et planning doivent venir du même modèle, pour que personne ne travaille sur une version périmée.",
                "La conformité se vérifie, elle ne se suppose pas : chaque élément est confronté aux plans approuvés, aux normes et aux exigences du contrat.",
                "La traçabilité avant tout : chaque remarque, chaque version, chaque validation laisse une trace que l'on peut retrouver et expliquer.");

            // Intertitre et paragraphe gardes ensemble (pas de titre isole en bas de page).
            col.Item().ShowEntire().Column(keep =>
            {
                H2(keep, "Ma manière de gérer un projet");
                P(keep, "Formé au référentiel PMBOK et utilisateur de MS Project et de Primavera P6, je pilote par l'anticipation : des plannings réalistes, un suivi d'avancement " +
                   "régulier, des non-conformités levées tôt avec les équipes de terrain, des rapports et des comptes rendus qui disent la vérité sur l'état du chantier. " +
                   "C'est cette gestion proactive des délais qui a permis de livrer le projet PDLT avec deux mois d'avance. Gérer, c'est aussi savoir arbitrer sous contrainte " +
                   "de délai et de budget, et rendre ces arbitrages lisibles pour le maître d'ouvrage.");
            });

            H2(col, "Pourquoi un outil comme DanCI pour les utilisateurs de Revit");
            P(col, "En formant plus de quarante ingénieurs et architectes à Revit, j'ai vu partout le même paradoxe : la maquette contient la géométrie exacte, les familles, " +
                   "les types, les matériaux, les niveaux et les phases… et pourtant le métré est refait à la main, sur des plans imprimés ou dans un tableur, à côté du modèle. " +
                   "On perd du temps, on oublie des éléments, on compte deux fois, et le devis ne suit plus la maquette dès qu'elle change.");
            Bullets(col,
                "Un devis défendable : chaque quantité vient de la maquette ou porte son hypothèse écrite ; chaque ligne renvoie à ses éléments Revit, en un double-clic.",
                "Le langage du chantier : gros œuvre, second œuvre, menuiseries – huisserie, lots techniques, niveau par niveau — avec, dedans, les éléments réels du modèle.",
                "Une chaîne continue : du modèle au BOQ, au bordereau des prix, au sous-détail, au planning, à la simulation 4D et à MS Project / Primavera, sans ressaisie.",
                "Un évaluateur rassuré : note de méthode, hypothèses à valider, contrôles de vraisemblance et recoupement avec les valeurs de Revit accompagnent chaque devis.");
            P(col, "DanCI est l'outil que j'aurais voulu avoir pour l'audit FECOFA et pour chaque étude de prix : un métré juste, lisible et vérifiable, qui reste attaché à la maquette.");

            // ---- Elements importants du CV
            H2(col, "Expériences et références de projets");
            foreach (var (when, role, org, what) in new[]
            {
                ("2024 – aujourd'hui", "Ingénieur BIM et consultant structure — formateur Autodesk certifié", "Consultations et Projets d'Afrique (CPA) · missions internationales",
                 "Coordination BIM architecture / structure / MEP ; formation de plus de 40 ingénieurs et architectes dans six pays ; hangars métalliques et usine sucrière (SARIS Congo) ; " +
                 "collecteur en béton armé de 60 m en Guinée (TECHNELEM & TotalEnergies) ; réservoirs métalliques de 30 m et pylônes (programme GIZ / INROS LACKNER)."),
                ("Octobre 2025", "Ingénieur structure — hangar industriel mixte acier-béton", "SCAN AFRICA · Libreville, Gabon",
                 "Conception et dimensionnement (EC2 / EC3), modélisation Revit, plans d'exécution et de détails."),
                ("Mai – juillet 2025", "Ingénieur conception architecturale et structure — études de prix", "ELK'S CONSTRUCT SARL · Kinshasa",
                 "Immeuble R+7-1 à usage multiple : conception, coordination architecture / structure, calculs EC2 sous Robot, métrés et études de prix."),
                ("2023 – 2025", "Ingénieur suivi, contrôle technique et supervision des travaux — projet PDLT", "BLACKTHARI · Province de l'Équateur, RDC",
                 "Quatre chantiers simultanés (deux écoles, deux centres de santé) ; contrôle qualité, réception, rapports ; livraison 60 jours avant l'échéance."),
                ("Novembre 2022", "Ingénieur d'études hydrauliques et infrastructures", "HIGH TEC CORPORATION · Kinshasa",
                 "Réseau d'adduction d'eau potable et dimensionnement de trois réservoirs de 17 m."),
                ("2020", "Ingénieur de chantier — infrastructures Banque mondiale / UNOPS", "TRAMINCO SARL · RDC",
                 "Supervision, contrôle qualité, suivi des délais contractuels et reporting auprès des partenaires."),
                ("2019 – 2022", "Ingénieur assistant technique en agence d'architecture", "Architecte Selmani Stanis · Kinshasa",
                 "Études, métrés, études de prix, contrôle de conformité, expertises ; audit du site FECOFA ; neuf projets menés.")
            })
            {
                col.Item().ShowEntire().PaddingTop(3).Row(r =>
                {
                    r.ConstantItem(86).PaddingTop(1).Text(when).FontSize(8.5f).SemiBold().FontColor(Cyan);
                    r.ConstantItem(12).PaddingTop(4).AlignCenter().Height(7).Width(7).Background(Cyan).CornerRadius(3.5f);
                    r.RelativeItem().PaddingLeft(4).BorderLeft(0.8f).BorderColor("#DCE6F2").PaddingLeft(8).PaddingBottom(4).Column(c =>
                    {
                        c.Item().Text(role).FontSize(9.8f).SemiBold().FontColor(Blue);
                        c.Item().Text(org).FontSize(8.5f).Italic().FontColor(Muted);
                        c.Item().PaddingTop(1).Text(what).FontSize(9f);
                    });
                });
            }

            col.Item().ShowEntire().Column(ex =>
            {
                H2(ex, "Domaines d'expertise");
                var areas = new[]
                {
                    ("Coordination multidisciplinaire", "Interface architecture / structure / MEP, synthèse technique, détection des clashs sous Navisworks, gestion documentaire sous Autodesk Docs / Build."),
                    ("Revue et validation de livrables", "Contrôle des plans architecturaux et techniques, cohérence inter-lots, recommandations écrites et vérification de leur intégration."),
                    ("Conformité réglementaire", "Vérification au regard des normes, des réglementations et des exigences contractuelles ; dossiers d'autorisation."),
                    ("Supervision de chantier", "Plusieurs chantiers en parallèle, contrôle qualité, non-conformités, réception des ouvrages et levée des réserves."),
                    ("Reporting et pilotage", "Rapports d'avancement, comptes rendus, registres et attachements, communication avec les maîtres d'ouvrage."),
                    ("Conception et calculs", "Béton armé, acier, mixte et bois aux Eurocodes ; métrés, études de prix et optimisation technico-économique.")
                };
                for (int i = 0; i < areas.Length; i += 2)
                {
                    int k = i;
                    ex.Item().PaddingTop(4).Row(r =>
                    {
                        for (int j = k; j < Math.Min(k + 2, areas.Length); j++)
                        {
                            var (t, d) = areas[j];
                            if (j > k) r.ConstantItem(8);
                            r.RelativeItem().Background(Soft).CornerRadius(8).Border(0.6f).BorderColor("#DCE6F2").Padding(9).Column(c =>
                            {
                                c.Item().Text(t).FontSize(9.5f).SemiBold().FontColor(Blue);
                                c.Item().PaddingTop(2).Text(d).FontSize(8.5f).FontColor(Ink);
                            });
                        }
                    });
                }
            });

            col.Item().ShowEntire().Column(fo =>
            {
                H2(fo, "Formation et certifications");
                foreach (var (title, detail, current) in new[]
                {
                    ("Mastère Spécialisé Avancé — Énergies renouvelables et durabilité dans le bâtiment", "Tech Global University · 2026-2028 · en cours", true),
                    ("Ingénieur civil BTP — BAC+5", "INBTP Kinshasa · constructions industrielles, bâtiments et infrastructures · cycle achevé en 2021 (diplôme en cours de signature ministérielle)", false),
                    ("Ingénieur technicien en bâtiment et travaux publics — BAC+3", "IBTP Kisangani · 2015-2019 · 74,2 %, avec distinction", false),
                    ("Autodesk Certified Instructor · Partenaire Autodesk pour l'Afrique centrale", "Autodesk Inc. · 2024", false),
                    ("Référentiel PMBOK — 36 heures", "ProjectUP (Maroc) · novembre 2022", false),
                    ("Expert analyste en modélisation financière", "Institut de Finance des Entreprises de Bordeaux · 2024", false),
                    ("IA appliquée — six modules courts", "Coursiv · 2026 · automatisation des flux de travail, gestion de projet assistée par IA, analyse de données, visualisation architecturale", false)
                })
                {
                    fo.Item().PaddingTop(3).Row(r =>
                    {
                        r.ConstantItem(4).Background(current ? "#3DDC84" : Cyan).CornerRadius(2);
                        r.ConstantItem(8);
                        r.RelativeItem().Column(c =>
                        {
                            c.Item().Text(t =>
                            {
                                t.Span(title).FontSize(9.5f).SemiBold().FontColor(Blue);
                                if (current) t.Span("   EN COURS").FontSize(7).SemiBold().LetterSpacing(0.12f).FontColor("#1E9E5A");
                            });
                            c.Item().Text(detail).FontSize(8.5f).Italic().FontColor(Muted);
                        });
                    });
                }
            });

            // ---- La famille d'outils DanCI
            col.Item().ShowEntire().Column(tools =>
            {
                H2(tools, "La famille d'outils DanCI");
                tools.Item().PaddingTop(2).Text("En parallèle de mon activité et de ma formation, j'ai développé plusieurs outils pour automatiser les tâches répétitives de l'ingénieur :")
                    .FontSize(9.8f);
                var family = new[]
                {
                    ("DanCI — Métré & BOQ", "Ce logiciel : du modèle Revit au devis, au bordereau des prix, au planning, à la simulation 4D et au dossier d'exports.", "#00B8D4"),
                    ("DanCI Hangar BIM", "Modélisation BIM des structures métalliques, simples et complexes.", "#6E56CF"),
                    ("CivilPlan", "La gestion des projets.", "#FF7A59"),
                    ("DanCI Structural Studio", "Les plans de ferraillage automatiques dans Revit.", "#3DDC84")
                };
                for (int i = 0; i < family.Length; i += 2)
                {
                    int k = i;
                    tools.Item().PaddingTop(5).Row(r =>
                    {
                        for (int j = k; j < Math.Min(k + 2, family.Length); j++)
                        {
                            var (name, desc, color) = family[j];
                            if (j > k) r.ConstantItem(8);
                            r.RelativeItem().Background(Night).CornerRadius(10).Padding(11).Row(card =>
                            {
                                card.ConstantItem(4).Background(color).CornerRadius(2);
                                card.ConstantItem(10);
                                card.RelativeItem().Column(c =>
                                {
                                    c.Item().Text(name).FontSize(11).Light().FontColor("#F2F6FF");
                                    c.Item().PaddingTop(2).Text(desc).FontSize(8.5f).FontColor("#C9D6EA");
                                });
                            });
                        }
                    });
                }
            });

            col.Item().PaddingTop(8).Text(t =>
            {
                t.Span("LANGUES   ").FontSize(7.5f).SemiBold().LetterSpacing(0.15f).FontColor(Muted);
                t.Span("Français (langue de travail) · Lingala et swahili (courant) · Anglais (notions professionnelles)").FontSize(9).FontColor(Ink);
            });

            // Signature
            col.Item().PaddingTop(10).AlignRight().Column(c =>
            {
                c.Item().AlignRight().Text("Daniel AMISI RIDVAN").FontSize(13).Light().Italic().FontColor(Blue);
                c.Item().AlignRight().Text("Ingénieur civil BTP · BIM · Autodesk Certified Instructor").FontSize(8.5f).FontColor(Muted);
            });

            // Competences en pastilles
            col.Item().PaddingTop(8).Text("OUTILS PRATIQUÉS ET ENSEIGNÉS").FontSize(7.5f).SemiBold().LetterSpacing(0.15f).FontColor(Muted);
            col.Item().PaddingTop(2).Inlined(i =>
            {
                i.Spacing(5);
                foreach (string tool in new[] { "Revit Architecture", "Revit Structure", "Revit MEP", "Navisworks Manage", "Autodesk Docs / Build", "Robot Structural Analysis",
                                                "Civil 3D", "AutoCAD", "MS Project", "Primavera P6", "Python" })
                    i.Item().Background(Soft).Border(0.6f).BorderColor("#DCE6F2").CornerRadius(9).PaddingVertical(2).PaddingHorizontal(8).Text(tool).FontSize(8).FontColor(Blue);
            });
        }

        private static readonly string[] Chapters =
        {
            "Avant de commencer", "Installation et mise à jour", "La fenêtre Métré & BOQ", "Première analyse, pas à pas", "Le BOQ : lire, vérifier, montrer dans Revit",
            "Audit, exclus, validation et révisions", "Réglages du métré", "Forfaits : lignes non métrables", "Les prix : bordereau des prix (BPU)",
            "Sous-détail des prix : déboursé sec", "BOQ descriptif et temps unitaires", "Planning et Gantt", "Studio 4D : simulation de la construction", "Suivi de chantier : le réalisé face au planifié",
            "Exports : Excel, PDF, MS Project, CSV, nomenclatures", "Hypothèses à valider", "Paramètres du projet", "Fichiers de configuration (utilisateurs avancés)",
            "Dépannage et questions fréquentes"
        };

        /// <summary>Chapeau de chaque chapitre : ce que le lecteur va apprendre (une phrase).</summary>
        private static readonly string[] Leads =
        {
            "Le principe de l'extension, ce que la maquette doit contenir et les trois règles d'or.",
            "Télécharger, installer en un double-clic et retrouver l'onglet DanCI dans Revit.",
            "Les zones de la fenêtre, ses commandes et ses onglets, d'un coup d'œil.",
            "De la maquette au premier devis : la portée, la phase, l'analyse et la lecture du résultat.",
            "Corps d'état, lots, catégories Revit et types : lire le BOQ et vérifier chaque quantité dans la maquette.",
            "Corriger la maquette, comprendre les exclusions, valider le métré et suivre les révisions du devis.",
            "Régler le métré à votre méthode : bétons, coffrages, armatures, terrassements, maçonnerie.",
            "Ajouter les lignes que la maquette ne peut pas mesurer, toujours marquées « Manuel ».",
            "Saisir les prix unitaires, article par article ou variante par variante, en chiffres et en lettres.",
            "Construire un prix : main-d'œuvre, matériaux, matériel et coefficient K.",
            "Le devis décrit comme un CCTP et les heures de main-d'œuvre par unité.",
            "Le planning calculé à partir des quantités, niveau par niveau, et le Gantt interactif.",
            "Voir le bâtiment se construire dans Revit, niveau par niveau, et en faire une vidéo.",
            "Relever sur la maquette ce qui est réalisé sur le terrain, le comparer au planning et au budget, et le voir en couleur en 3D.",
            "Le dossier complet : Excel, PDF, MS Project / Primavera, CSV et nomenclatures Revit.",
            "Les hypothèses à faire valider avant de remettre le devis.",
            "L'identité du projet, la présentation du devis et les réglages enregistrés avec le fichier Revit.",
            "Les fichiers de configuration, pour adapter le catalogue et les règles à votre entreprise.",
            "Les réponses aux questions fréquentes et la marche à suivre en cas de problème."
        };

        private static void Contents(ColumnDescriptor col)
        {
            col.Item().PageBreak();
            col.Item().Text("Sommaire").FontSize(24).Light().FontColor(Blue);
            col.Item().PaddingBottom(8).Height(3).Svg(Rule(300)).FitArea();
            for (int i = 0; i < Chapters.Length; i++)
            {
                int k = i;
                string id = "ch" + (k + 1);
                col.Item().SectionLink(id).BorderBottom(0.5f).BorderColor("#E3EAF3").PaddingVertical(4.5f).Row(r =>
                {
                    r.ConstantItem(34).Text((k + 1).ToString("00")).FontSize(13).Light().FontColor(Cyan);
                    r.RelativeItem().AlignMiddle().Text(Chapters[k]).FontSize(11).FontColor(Ink);
                    r.ConstantItem(40).AlignMiddle().AlignRight().Text(t =>
                    {
                        t.DefaultTextStyle(x => x.FontSize(10).Light().FontColor(Muted));
                        t.BeginPageNumberOfSection(id);
                    });
                });
            }
            col.Item().PaddingTop(14);
            Note(col, "Comment lire ce guide",
                "Chaque chapitre suit le même plan : à quoi sert l'écran, une maquette annotée de l'écran (les pastilles orange numérotées renvoient " +
                "à la liste d'explications placée dessous), puis les étapes à suivre et les points d'attention. Le bouton « Guide illustré » de la fenêtre " +
                "Métré & BOQ produit ce même guide avec, en plus, les vraies captures des écrans sur votre projet.", Blue);
        }

        private static IEnumerable<Action<ColumnDescriptor>> Sections(string dashboardSvg, IReadOnlyList<string> gantt)
        {
            int n = 0;
            string N() => (++n).ToString();

            // 1 ------------------------------------------------------------------------------------------------
            yield return col =>
            {
                H1(col, N(), Chapters[0]);
                P(col, "DanCI — Métré & BOQ est une extension de Revit qui transforme une maquette en dossier de prix : bordereau des quantités (BOQ), " +
                       "bordereau des prix unitaires, sous-détail des prix, planning de chantier, simulation 4D et dossier d'exports Excel / PDF.");
                Note(col, "Le principe : rien n'est inventé",
                    "Tout ce qui est mesuré sur la maquette est marqué « Mesuré ». Tout ce qui est estimé (ratio, valeur par défaut, finition non modélisée) " +
                    "est marqué « Estimé » et son hypothèse est toujours affichée. Tout ce qui est saisi à la main est marqué « Manuel ». Un prix absent reste " +
                    "« à chiffrer » ou « à renseigner » : l'extension ne fournit aucun prix.", Blue);
                Note(col, "Seul ce qui est dans le modèle",
                    "Les désignations du BOQ, du bordereau des prix et du planning reprennent les familles, types et matériaux de VOTRE modèle Revit, et le BOQ descriptif " +
                    "reprend la Description et les Commentaires de vos types. Charpente métallique, assemblages, plomberie, électricité et climatisation ne sont JAMAIS estimés : " +
                    "seuls les éléments présents dans la maquette entrent au BOQ. Les SEULS ouvrages estimés sont le coffrage et les armatures des éléments porteurs " +
                    "en béton armé (sauf dallages : ni sous-face coffrée ni armatures). Fouilles, béton de propreté, remblai et évacuation des terres ne sont pas estimés par défaut. " +
                    "Enduits, peintures, carrelages, plinthes, hérisson et polyane ne sont comptés QUE s'ils sont modélisés (couches des murs et des sols, plinthes en profils " +
                    "ou familles) : rien n'est estimé à leur place.", Blue);
                Figure(col, WorkflowSvg(), "Le parcours type, du modèle au dossier d'exports (schéma).", 110);
                H2(col, "Ce dont la maquette a besoin");
                Table(col, new[] { "Élément de la maquette", "Pourquoi" },
                    new[] { "Niveaux nommés", "Le BOQ, le planning et la simulation sont organisés par niveau, du plus bas au plus haut." },
                    new[] { "Matériaux renseignés", "Un élément est reconnu en béton par son matériau ; tout béton armé est dosé à 350 kg/m³. Un matériau « Par défaut » est signalé." },
                    new[] { "Couches des murs et des sols", "Chaque matériau de chaque couche est métré : enduit, peinture, carrelage, parement, isolant ; sous les dallages, hérisson et polyane en couches du sol." },
                    new[] { "Plinthes modélisées", "Profils en relief ou familles dont le nom contient « plinthe » : leur longueur est mesurée. Sans cela, pas de plinthes au BOQ." },
                    new[] { "Pièces placées et fermées", "Surfaces et périmètres des pièces (et finitions estimées si vous les réactivez)." },
                    new[] { "Phases (rénovation)", "Choisir la phase des travaux pour ne pas compter l'existant." },
                    new[] { "Armatures (facultatif)", "Si elles sont modélisées, elles sont comptées ; sinon un ratio kg/m³ est appliqué et signalé." });
                H2(col, "Les trois règles d'or");
                Bullets(col,
                    "L'analyse ne modifie jamais la maquette. Seuls « Écrire les codes dans le modèle » et « Nomenclatures BOQ » écrivent dans le projet, après confirmation, et s'annulent en un Ctrl+Z.",
                    "Les réglages propres au projet (prix, sous-détail, planning, réglages du métré) sont enregistrés dans un fichier à côté du fichier Revit : ils vous suivent d'une séance à l'autre.",
                    "Après un changement dans la maquette, relancez Analyser : l'empreinte du métré change et le devis se met à jour.");
            };
            // 2 ------------------------------------------------------------------------------------------------
            yield return col =>
            {
                H1(col, N(), Chapters[1]);
                P(col, "L'extension s'installe pour l'utilisateur courant, sans droits d'administrateur. Revit doit être fermé pendant l'installation.");
                H2(col, "Fichiers à télécharger");
                Table(col, new[] { "Fichier", "Rôle" },
                    new[] { "ETAPE1_…_Revit2026.zip", "L'extension pour votre version de Revit (un fichier par version : 2025, 2026, 2027)." },
                    new[] { "ETAPE2_Composants-PDF_partie1.zip", "Composants de l'export PDF, partie 1 (une seule fois)." },
                    new[] { "ETAPE3_Composants-PDF_partie2.zip", "Composants de l'export PDF, partie 2 (une seule fois)." },
                    new[] { "LISEZ-MOI_INSTALLATION.txt", "Le rappel de ces étapes." });
                H2(col, "Installer en un double-clic");
                Steps(col,
                    "Téléchargez tous les fichiers dans le même dossier (par exemple Téléchargements), sans les ouvrir.",
                    "Fermez Revit (toutes les versions).",
                    "Faites un clic droit sur le fichier ETAPE1 de votre version de Revit > Extraire tout… > Extraire.",
                    "Dans le dossier obtenu, double-cliquez sur Installer.cmd. Une fenêtre noire s'ouvre.",
                    "Lisez le résumé (voir la maquette ci-dessous), puis appuyez sur une touche pour fermer la fenêtre.",
                    "Ouvrez Revit. À la question « Charger l'extension ? », choisissez « Toujours charger ».",
                    "Vérifiez : un onglet DanCI apparaît dans le ruban.");
                Screen(col, GuideMockups.Installer(), "Figure — Fenêtre de l'installateur", 170, null);
                Callouts(col,
                    "Version déjà installée et nouvelle version. Si la nouvelle est PLUS ANCIENNE, l'installateur demande confirmation (O/N) : répondez N et téléchargez le bon fichier.",
                    "Contrôle en vert : la version annoncée est bien en place.",
                    "Composants PDF complets : l'export PDF fonctionnera. Sinon, mettez ETAPE2 et ETAPE3 dans le même dossier et relancez Installer.cmd.");
                Note(col, "Mise à jour", "Seul le nouveau fichier ETAPE1 est nécessaire. Vos prix (config\\prix_unitaires.json), votre logo et les réglages enregistrés dans vos projets sont conservés ; l'ancienne configuration est sauvegardée dans Documents\\DanCI\\BOQ\\sauvegardes.");
                Note(col, "Message « Ce paquet est pour Revit 20xx »", "Le fichier téléchargé ne correspond pas à votre Revit : l'installateur affiche le nom du bon fichier. Téléchargez-le et recommencez.", Blue);
                H2(col, "Le ruban DanCI");
                Screen(col, GuideMockups.Ribbon(), "Figure — L'onglet DanCI du ruban de Revit", 120, null);
                Callouts(col,
                    "L'onglet DanCI, à droite des onglets de Revit.",
                    "Métré & BOQ : la fenêtre principale (analyse, BOQ, prix, planning, exports). C'est le point de départ.",
                    "Paramètres projet : identité, client, entreprise, devis, page de garde, réglages du métré.",
                    "Tableau de bord : synthèse visuelle de la dernière analyse.",
                    "Diagramme 3D : diagramme du métré dessiné dans la vue 3D de Revit.",
                    "Diagnostic métré : analyse complète et fichiers CSV de contrôle (pour l'assistance).",
                    "Autotest : vérifie toute l'installation en une minute et crée un fichier de support à envoyer.",
                    "À propos : version installée et emplacement des fichiers.");
                P(col, "Désinstaller : Revit fermé, double-cliquez sur Desinstaller.cmd dans le dossier de l'ETAPE1.");
                H2(col, "Licence");
                Bullets(col,
                    "Au premier lancement : 15 jours d'essai, toutes fonctions comprises ; les exports portent la mention « version d'évaluation ».",
                    "La fenêtre « Activer DanCI » s'affiche avant DanCI tant qu'il n'est pas activé : saisissez votre nom et votre e-mail (le code du PC s'affiche seul), " +
                    "envoyez la demande avec « Envoyer avec Gmail », « Envoyer par WhatsApp » (éditeur : " + DanCI.BOQ.Core.Licensing.LicenseManager.PublisherWhatsAppDisplay + "), « Autre messagerie » ou « Copier la demande ». Pendant l'essai, « Continuer l'essai » ouvre DanCI.",
                    "À réception de la clé : collez-la entière dans la case 3, ressaisissez EXACTEMENT le même nom et le même e-mail, puis « Activer DanCI ». " +
                    "Aussi depuis Paramètres du projet > Licence > « Activer / renouveler la licence… ».",
                    "Après l'essai, DanCI ne s'ouvre qu'avec une licence activée. La licence est liée au PC (et à vos nom et e-mail) : sur un autre PC elle est refusée.",
                    "Licence annuelle : rappel 30 jours avant la fin, puis 7 jours de grâce où tout fonctionne ; ensuite DanCI ne s'ouvre plus jusqu'au renouvellement. Vos fichiers ne sont jamais perdus.",
                    "Ne reculez pas la date du PC : DanCI le détecte et refuse de s'ouvrir tant que la date n'est pas remise à l'heure exacte.",
                    "Tout fonctionne sans Internet : la clé est signée par l'éditeur ; une clé modifiée, même d'un caractère, est refusée.");
                H2(col, "Déploiement par le service informatique");
                Bullets(col,
                    "Installation pour tous les utilisateurs d'un poste (administrateur) : Installer.ps1 -TousUtilisateurs -Silencieux, " +
                    "avec -Licence (fichier .danci-licence) et -BibliothequeEntreprise (bibliothèque de prix partagée). Détails : DEPLOIEMENT_ENTREPRISE.txt dans le paquet.",
                    "Une seule installation par poste : l'installateur retire la copie personnelle du compte qui lance l'installation et refuse une copie personnelle si l'extension est déjà installée pour tous.",
                    "L'installateur affiche l'état de la signature numérique des fichiers : signée et reconnue, signée par un certificat interne à approuver, ou non signée " +
                    "(Revit demande alors s'il faut charger l'extension).");
            };
            // 3 ------------------------------------------------------------------------------------------------
            yield return col =>
            {
                H1(col, N(), Chapters[2]);
                P(col, "La fenêtre Métré & BOQ reste ouverte à côté de Revit : vous pouvez continuer à travailler dans la maquette pendant qu'elle est affichée. " +
                       "En haut, le bandeau DanCI et les actions principales, puis la barre « Périmètre » (ce qui est métré). À gauche, la navigation par étape du travail " +
                       "et deux cartes (bibliothèque de prix, outils dans Revit) ; au centre, la page choisie ; en bas, les totaux du devis.");
                P(col, "Repères visuels : au premier lancement de la session, un écran d'accueil s'affiche 3 secondes (un clic le ferme). " +
                       "En haut de la page, le grand titre rappelle le groupe et l'onglet ouvert. Dans le menu de gauche, la case « Rechercher… » (raccourci Ctrl+K) " +
                       "filtre les onglets ; Entrée ouvre le premier trouvé, Échap efface. Sur le tableau de bord, la bande « DanCI LIVE » a, à droite, " +
                       "un bouton pause / lecture, un bouton de vitesse (1×, 2×, ½×) et l'heure ; les alertes (⚠) clignotent en orange. " +
                       "Si Windows demande de réduire les animations, elles sont coupées.");
                Screen(col, GuideMockups.MainWindow(), "Figure — La fenêtre Métré & BOQ", 300, "fenetre");
                Callouts(col,
                    "Portée (barre « Périmètre ») : modèle entier, vue active, sélection ou niveaux choisis (liste Niveaux).",
                    "Analyser : lit la maquette et calcule le métré, le BOQ, le planning. La maquette n'est jamais modifiée.",
                    "Aperçu… : montre le PDF et le classeur avant de les enregistrer.",
                    "Exporter Excel / PDF / Word : crée tout le dossier (chapitre 14).",
                    "Écrire les codes dans le modèle (carte « Dans Revit ») : écrit le code d'article et le lot dans chaque élément (paramètres partagés DanCI), après confirmation.",
                    "Phase métrée : la phase des travaux à chiffrer.",
                    "Démolitions : chiffre les démolitions de la phase dans un lot séparé.",
                    "Liens RVT : maquettes liées à métrer (chaque instance de lien compte comme un bâtiment).",
                    "Bibliothèque de prix : Choisir… une autre bibliothèque, ou revenir à celle de l'Installation.",
                    "Saisir les prix… : ouvre le bordereau des prix (chapitre 9). Modèle Excel des prix… : un classeur à remplir hors de Revit.",
                    "Vue 3D colorée : colore la maquette par lot, par statut (mesuré / estimé / sans prix) ou par prix.",
                    "Nomenclatures BOQ : crée le BOQ dans les nomenclatures du projet Revit. Diagramme dans Revit : diagramme en 3D.",
                    "Totaux du devis, en tuiles : travaux HT, total HT après majorations, TVA, TTC.",
                    "La navigation, à gauche : les pages rangées par étape du travail (1 Maquette, 2 Métré, 3 Prix & devis, 4 Planning, 5 Chantier), " +
                    "chacune décrite dans les chapitres suivants. Au-dessus de la page, le fil d'Ariane rappelle l'étape et à quoi sert la page.");
                H2(col, "Le tableau de bord");
                P(col, "Premier onglet : note de santé du devis, répartition par lot, prix à saisir, voyants (problèmes à corriger), Pareto des articles qui font le devis, quantités clés. " +
                       "Chaque tuile est cliquable et mène à l'endroit à corriger.");
                Bullets(col,
                    "Votre bâtiment, niveau par niveau : la VRAIE maquette Revit en 3D, colorée par niveau (du cyan en bas à l'orange en haut). Glissez pour la faire tourner, " +
                    "molette pour zoomer, boutons 3D / Face / Dessus / ⟲ pour changer de vue, légende des niveaux cliquable en haut à gauche. Survolez un niveau : il s'allume et la fiche du niveau, à droite, montre ses principaux ouvrages (quantité nette et origine « modèle » " +
                    "ou « estimé »). Cliquez : l'onglet Niveaux s'ouvre sur ce niveau. " +
                    "Le bâtiment montre ce qui est VISIBLE dans votre vue 3D par défaut « {3D} » (ou une autre vue 3D sans zone de coupe) : les éléments du métré et les autres éléments " +
                    "de construction (escaliers, garde-corps, murs-rideaux, menuiseries…), avec la phase, les filtres et les éléments masqués de cette vue. Pour retirer quelque chose " +
                    "du bâtiment, masquez-le dans cette vue puis relancez l'analyse. Le terrain, la végétation, les pièces et les masses ne sont pas montrés ; un objet oublié très loin " +
                    "du bâtiment est écarté ; une forme illisible n'est pas remplacée par un bloc. Survolez le texte « … éléments de la maquette ⓘ » pour lire ce qui a été montré ou non. " +
                    "La lecture est limitée à 30 s ; " +
                    "pour un IFC ou si la lecture échoue, un dessin des niveaux est affiché à la place.",
                    "Cartes chiffres : béton, armatures et coffrage (seulement s'ils sont dans le devis, avec leur origine) et éléments lus dans la maquette ; une petite barre par niveau.",
                    "Simulation 4D : faites glisser le curseur (ou ▶) pour voir le chantier semaine par semaine d'après le planning : niveau fantôme = pas commencé, contour orange = en chantier. Sans planning, la simulation l'écrit.",
                    "Béton par niveau : barres verticales, m³ NETS mesurés (articles en m³ des lots 02 Fondations et 03 Béton armé), sans pertes.",
                    "Avancement du chantier : courbe prévue semaine par semaine (part du montant), repère « Aujourd'hui » ; le point « Réel » n'apparaît que si l'avancement est saisi dans le suivi de chantier.",
                    "Extrait du BOQ : les premières lignes du bordereau avec leur origine ; « Ouvrir le BOQ » mène au bordereau complet. « Mode présentation » : plein écran sans le menu.",
                    "Santé du devis et de la maquette : prix renseignés, fiabilité (part mesurée), note de santé, score de la charte de modélisation, lignes classées. « — » = information absente.",
                    "Articles par corps d'état : un anneau par corps d'état, longueur = part du montant (sans aucun prix : part du nombre d'articles, et la légende l'indique).",
                    "Courbe en S des dépenses : montant cumulé du planning mois par mois, avec le repère « aujourd'hui ». Sans planning chiffré, le graphique l'écrit au lieu de dessiner.",
                    "Ce qui a changé : chaque analyse de la maquette est mémorisée (fichier « <projet>_DanCI_analyses.json » à côté du fichier projet, jamais dans la maquette). " +
                    "Le panneau compare l'analyse courante à la précédente analyse DIFFÉRENTE du même périmètre : écart TTC, lignes modifiées, ajoutées, supprimées, " +
                    "quantité avant → après. Relancer l'analyse sans rien changer ne fait pas disparaître les changements. Clic sur une ligne : le BOQ s'ouvre sur cet article.",
                    "Devis illustré (bouton de la barre d'outils ou « Générer le PDF ») : un PDF court pour le client — page de garde à votre logo avec le total TTC, " +
                    "le bâtiment étage par étage et le résumé par corps d'état, puis le détail lot par lot avec vos prix unitaires. Un article sans prix est écrit « à chiffrer ». " +
                    "Le dossier complet (méthode, hypothèses, audit, visas) reste le PDF du bouton « Exporter ».");
                Figure(col, dashboardSvg, "Exemple : tableau de bord exporté par l'extension (projet exemple).", 300);
                H2(col, "La planche « Dynamique du devis » est manipulable");
                P(col, "Le bouton « Planche » affiche la même planche que le PDF, mais elle n'est pas une simple image : survolez-la, chaque zone s'éclaire et une bulle donne le chiffre exact.");
                Bullets(col,
                    "Clic sur une barre ou une ligne de lot : le BOQ s'ouvre filtré sur ce lot.",
                    "Clic sur un article du Pareto (A à E) : le BOQ s'ouvre sur cet article et son détail de métré.",
                    "Clic sur un voyant, la santé du devis ou le profil d'audit : ouvre l'endroit à corriger (prix à saisir, onglet Audit…).",
                    "Clic sur une quantité clé, ou clic droit sur un lot ou un article : les éléments sont sélectionnés et zoomés dans Revit.");
                P(col, "Dans Excel, la feuille « Tableau interactif » reprend la planche en version vivante : choisissez un niveau et un lot dans les deux listes déroulantes ; " +
                       "le montant, la part du total, le nombre d'articles, les articles sans prix et les deux graphiques (montant par lot, montant par niveau) se recalculent. " +
                       "Des liens en haut de la feuille « Synthèse visuelle » ouvrent chaque partie.");
            };
            // 4 ------------------------------------------------------------------------------------------------
            yield return col =>
            {
                H1(col, N(), Chapters[3]);
                Steps(col,
                    "Ouvrez le projet Revit. Une vue 3D ouverte est recommandée (pour la vue colorée et le Studio 4D).",
                    "Cliquez sur DanCI > Métré & BOQ.",
                    "Portée : laissez « Modèle entier » pour un devis complet ; choisissez des niveaux pour un devis partiel.",
                    "Phase métrée : choisissez la phase des travaux (par exemple « Nouvelle construction »).",
                    "Rénovation : cochez « Démolitions de la phase » si les démolitions doivent être chiffrées.",
                    "Liens RVT : cochez les maquettes liées à inclure (structure, MEP…).",
                    "Cliquez sur Analyser. Une barre de progression s'affiche ; l'analyse dure de quelques secondes à quelques minutes selon la taille du projet.",
                    "Lisez le tableau de bord, puis l'onglet Audit : corrigez la maquette si nécessaire et relancez Analyser.");
                H2(col, "Métrer une maquette IFC (ArchiCAD, Tekla, Allplan…)");
                P(col, "Le bouton « Analyser un IFC… » métre un fichier IFC (IFC2x3 ou IFC4) sans l'ouvrir dans Revit. DanCI lit les éléments, leurs niveaux, leurs matériaux " +
                       "et les QUANTITÉS DE BASE exportées par le logiciel (volumes, surfaces, longueurs, masses), puis calcule le BOQ avec les prix et paramètres du projet ouvert.");
                Bullets(col,
                    "À l'export IFC, cochez les quantités de base : ArchiCAD « Quantités de base IFC », Tekla « Base quantities », Revit « Exporter les quantités de base ». " +
                    "Un élément sans quantité exportée n'est jamais inventé : il est signalé dans l'onglet Audit (IFC_SANS_QUANTITES).",
                    "Les éléments IFC prennent les mêmes catégories et natures qu'une maquette Revit (murs, dalles, poteaux, poutres, fondations, portes, fenêtres, revêtements, réseaux…) : " +
                    "catalogue, prix, BOQ par niveau, planning, contrôle de la maquette et exports s'appliquent sans changement.",
                    "Béton reconnu par le nom du matériau (motifs de extraction.json) ; acier par le matériau (S235, S355, acier…). Coffrages déduits des surfaces exportées : marqués « estimés ».",
                    "Exporter crée les fichiers à côté du fichier IFC. La sélection et les vues 3D colorées dans Revit ne s'appliquent pas à un IFC.",
                    "Autre possibilité : lier l'IFC dans Revit (Insérer > Lier IFC) puis le cocher dans « Liens RVT » : DanCI le métre alors par sa géométrie, comme un lien Revit.");
                H2(col, "Ce que fait l'analyse");
                Bullets(col,
                    "Dosage : TOUT le béton armé est dosé à 350 kg/m³ de ciment (fondations, poteaux, poutres, dalles, voiles, escaliers…), quelle que soit la classe inscrite dans le matériau (materiaux.json).",
                    "Béton armé : volume par matériau après jointures, pour les poteaux, poutres, dalles, fondations, escaliers, toitures-terrasses, éléments structurels et murs STRUCTURELS (pieds-droits, voiles porteurs).",
                    "Coffrage et armatures (modélisées, sinon ratio estimé) : pour tous ces éléments de structure en béton ; jamais pour un mur non structurel.",
                    "Sols du premier niveau (sur terre-plein) : seules les rives sont coffrées, jamais la sous-face ; pas d'armatures par ratio (réglable dans extraction.json).",
                    "Couches des murs : chaque matériau de chaque couche entre au BOQ (enduits, peintures, carrelages vers leurs articles ; isolants vers 08.07 ; les autres couches " +
                    "vers 08.16, une ligne par matériau et épaisseur). L'âme porteuse (maçonnerie, béton) reste comptée dans le gros œuvre.",
                    "Gros œuvre : terrassement, fondations, murs, poteaux, poutres, dalles et planchers, semelles et tout élément structurel, toiture " +
                    "(charpente bois en m³ d'après les pièces modélisées, couverture en tôles en m², surface réelle). Second œuvre : enduits, peintures, " +
                    "carrelage de sol (pièce par pièce), carrelage mural, plinthes, plafonds, puis MENUISERIES (lot 07 : portes, fenêtres) et HUISSERIES " +
                    "(lot 13 : un cadre par porte modélisée) séparées.",
                    "Carrelage de sol par pièce : le revêtement modélisé dans un sol est réparti sur les pièces posées dessus (surface de chaque pièce, " +
                    "une ligne par pièce et par matériau, article 08.17). Un sol sans pièce garde la surface de sa couche.",
                    "Charpente bois : seulement les pièces modélisées en bois (pannes, chevrons, fermes, poteaux, couches en bois du toit). Sans charpente " +
                    "modélisée, aucune charpente n'est inventée : seuls armatures et coffrages des éléments en béton armé sont estimés.",
                    "Onglet Niveaux > éléments du niveau : chaque élément porte son corps d'état (colonne « Corps d'état ») et la liste suit le classement : " +
                    "gros œuvre d'abord, puis second œuvre (un mur et son enduit : « Gros œuvre + Second œuvre »).",
                    "Murs non structurels (architecturaux) : comptés en m² avec le MATÉRIAU DE LEUR ÂME dans le modèle (blocs de ciment creux de 15 ou 20 cm selon l'épaisseur, " +
                    "autre maçonnerie, ou béton : article 05.04, signalé dans l'Audit) ; ouvertures déduites. Rien n'est réinterprété : mettez le bon matériau dans Revit.",
                    "Terrassement (désactivé par défaut, à activer dans extraction.json) : fouilles en rigole sous les murs du premier niveau, fouilles sous poteaux et sous semelles, " +
                    "excavation des volumes enterrés.",
                    "Gros œuvre détaillé d'après Revit : poteaux (section, hauteur, nombre), poutres (section, longueur totale, nombre), murs par type " +
                    "(épaisseur, longueur totale, hauteur), dalles (épaisseur, surface), fondations (dimensions, nombre).",
                    "Plomberie : tout ce qui est modélisé — canalisations et tuyaux souples par diamètre, calorifuges, appareils sanitaires, raccords, accessoires.",
                    "Estimés (marqués Estimé) : UNIQUEMENT le coffrage et les armatures (ratio kg/m³ quand elles ne sont pas modélisées) des éléments porteurs en béton armé. " +
                    "Désactivés par défaut (rien n'est compté s'il n'est pas modélisé) : enduits, peintures, carrelages, faïence, plafonds et plinthes estimés, hérisson et polyane, " +
                    "fouilles, béton de propreté, volumes enterrés, décapage, remblai et évacuation (réactivables dans extraction.json).",
                    "Terrassements (si activés) : fouilles calculées sous les fondations depuis le terrain naturel, décapage, remblai, évacuation avec foisonnement.",
                    "Menuiseries, charpente métallique, couverture, étanchéité, réseaux : comptés selon les règles du catalogue.",
                    "Chaque quantité est rattachée à un article du catalogue (regles_mapping.json) ; ce qui ne correspond à aucun article va dans « Exclus » avec la raison.");
                Note(col, "Phases et maquettes liées",
                    "Sans phase choisie, toutes les phases sont comptées (existant et démoli compris) : un avertissement le rappelle. Les pièces d'une autre phase sont écartées. " +
                    "Un lien sans phase du même nom est compté toutes phases (erreur dans l'audit). Un lien contenu dans un autre lien n'est pas métré : liez-le directement.");
            };
            // 5 ------------------------------------------------------------------------------------------------
            yield return col =>
            {
                H1(col, N(), Chapters[4]);
                Screen(col, GuideMockups.BoqTab(), "Figure — L'onglet BOQ", 300, "boq");
                Callouts(col,
                    "Présentation : par niveau (chaque niveau puis ses lots) ou par lot. Le PDF et l'Excel suivent le réglage de Paramètres du projet > Devis.",
                    "Afficher tous les lots : retire le filtre posé depuis le tableau de bord.",
                    "Fouilles en 3D : dessine les fouilles calculées dans la vue 3D.",
                    "Qté nette (mesurée) et Quantité valorisée (nette × coefficients de pertes, si le devis est en quantités brutes).",
                    "Statut : Mesuré (vert), Estimé (orange, hypothèse affichée), Manuel, À chiffrer (pas de prix : la ligne n'entre pas dans le total).",
                    "Double-clic sur une ligne : Revit sélectionne et cadre ses éléments. Le détail en dessous liste chaque élément, sa méthode de mesure et son hypothèse.");
                H2(col, "Comment le BOQ est organisé");
                P(col, "Le BOQ garde les noms de métier d'un devis de chantier et range dedans les éléments réels de votre modèle, sur quatre niveaux. " +
                       "La fenêtre, l'Excel et le PDF suivent la même organisation.");
                Figure(col, HierarchySvg(), "Les quatre niveaux du BOQ : corps d'état, lot, catégorie Revit, type Revit (schéma).", 150);
                Table(col, new[] { "Niveau", "Ce qu'il contient", "Exemples" },
                    new[] { "1. Corps d'état", "Les grandes familles de travaux, dans l'ordre du chantier.", "Démolitions, Gros œuvre, Second œuvre, Lots techniques, VRD" },
                    new[] { "2. Lot", "Les lots de métier du catalogue (noms conservés).", "Terrassements, Fondations, Superstructure béton armé, Maçonnerie, Menuiseries – Huisserie, Plomberie – Sanitaire, Électricité" },
                    new[] { "3. Catégorie Revit", "Un intertitre par catégorie du modèle ; pour les travaux déduits, la nature du travail.", "Poteaux, Ossature, Murs, Sols, Portes, Appareils sanitaires, Canalisations — ou Coffrages, Armatures, Fouilles, Béton de propreté" },
                    new[] { "4. Type Revit", "Une ligne par famille et type, avec ses dimensions lues dans Revit.", "Poteau béton : 30x30 — section 30 × 30 cm, hauteur 3,00 m, 12 u" });
                Bullets(col,
                    "Gros œuvre : installation, terrassements, fondations, superstructure en béton armé, charpente métallique, maçonnerie.",
                    "Second œuvre : toiture, menuiseries et huisserie, revêtements, enduits et peinture.",
                    "Lots techniques : plomberie, électricité et climatisation — uniquement ce qui est modélisé (appareils, canalisations, raccords, calorifuges, luminaires, appareillages, chemins de câbles).",
                    "Dans la fenêtre, chaque niveau se replie d'un clic sur son en-tête ; l'intertitre de catégorie indique le nombre de lignes qu'il contient.",
                    "Le récapitulatif reprend les lots dans le même ordre, corps d'état par corps d'état.");
                Note(col, "Les intertitres viennent de Revit",
                    "Les intertitres de catégorie reprennent les noms que Revit affiche dans votre langue (par exemple « Ossature » pour les poutres en Revit français). " +
                    "Un élément mal catégorisé dans la maquette apparaîtra donc sous le mauvais intertitre : c'est un bon moyen de repérer les erreurs de modélisation.", Blue);
                H2(col, "Vérifier une quantité");
                Steps(col,
                    "Cliquez sur la ligne : le détail montre les éléments, leurs quantités et la méthode (« volume Revit après jointures », « ratio 100 kg/m³ »…).",
                    "Double-cliquez : les éléments sont sélectionnés dans Revit ; vérifiez qu'il n'en manque pas et qu'il n'y en a pas en trop.",
                    "Vue 3D colorée > Par statut : en un coup d'œil, ce qui est mesuré, estimé ou sans prix.",
                    "En cas d'erreur dans la maquette (matériau, catégorie, niveau), corrigez-la puis relancez Analyser.");
            };
            // 6 ------------------------------------------------------------------------------------------------
            yield return col =>
            {
                H1(col, N(), Chapters[5]);
                Screen(col, GuideMockups.AuditTab(), "Figure — L'onglet Audit", 250, "audit");
                Callouts(col,
                    "Gravité : Erreur (à corriger avant de remettre le devis), Avertissement (à vérifier), Info.",
                    "Constat : explication en clair et ce qu'il faut faire.",
                    "Sélectionner : sélectionne dans Revit les éléments concernés.");
                Table(col, new[] { "Code fréquent", "Signification et remède" },
                    new[] { "PHASE_NON_CHOISIE", "Aucune phase choisie : choisissez la phase métrée." },
                    new[] { "PIECE_NON_FERMEE / PIECES_ABSENTES", "Pièces non fermées ou absentes : finitions non estimées. Placez des pièces fermées." },
                    new[] { "MATERIAU_PAR_DEFAUT", "Matériau non renseigné : classe du béton inconnue. Renseignez le matériau." },
                    new[] { "LIEN_DECHARGE / LIEN_IMBRIQUE", "Lien déchargé ou lien dans un lien : non métré. Rechargez ou liez directement." },
                    new[] { "PHASE_ABSENTE_DU_LIEN", "Le lien n'a pas la phase choisie : toutes ses phases sont comptées." });
                H2(col, "Contrôle de la maquette selon la charte de modélisation");
                P(col, "En haut de l'onglet Audit, DanCI note la maquette sur 100 selon la charte de modélisation : " + ModelCharter.Rules.Count +
                       " exigences (niveaux, cotes, matériaux, éléments génériques, classe de béton, armatures, profilés, ossature structurelle, pièces, " +
                       "hauteur des murs, doublons, quantités classées, liens chargés, part mesurée).");
                Bullets(col,
                    "Conforme (vert) = tout le poids de l'exigence ; à vérifier (jaune) = la moitié ; à corriger (rose) = rien. 85 et plus : maquette prête pour le métré ; " +
                    "de 60 à 84 : métré possible, points à vérifier ; moins de 60 : maquette à reprendre avant le métré.",
                    "Les points à corriger sont en tête de liste ; « Sélectionner » montre dans Revit les éléments concernés ; le survol d'une ligne rappelle l'exigence et la correction dans Revit.",
                    "« Charte de modélisation (PDF) » ouvre le document complet : chaque exigence, pourquoi elle compte, comment la corriger dans Revit, et le contrôle de votre maquette. " +
                    "Donnez-le aux modeleurs avant le début du projet.",
                    "Le PDF du devis ajoute la page « Contrôle de la maquette » et l'Excel la feuille du même nom.");
                Note(col, "Avant chaque métré",
                    "Analysez, lisez la note, corrigez les points roses dans Revit, puis relancez Analyser. Le contrôle ne vérifie pas la conception ni les dimensions : " +
                    "il dit si DanCI peut lire la maquette correctement.", Blue);
                H2(col, "Exclus");
                P(col, "L'onglet Exclus liste les éléments non métrés et la raison (catégorie hors catalogue, option de conception secondaire, autre phase, hors portée…). " +
                       "Un élément important dans cette liste signale un oubli du catalogue ou une maquette à corriger.");
                H2(col, "Validation et révisions");
                Bullets(col,
                    "Générer le gabarit de métré manuel, puis Comparer au gabarit rempli… : compare le métré de l'extension à un métré fait à la main (objectif : moins de 2 % d'écart sur le béton et l'acier).",
                    "Comparer deux métrés bruts (CSV)… : vérifie que deux analyses (par exemple Revit 2026 et 2027) donnent le même résultat.",
                    "Enregistrer une révision maintenant : fige l'indice du devis (A, B, C…). Chaque export en enregistre une. Comparer la dernière analyse à cette révision : montre ce qui a changé.");
                H2(col, "Rôles et circuit de validation du devis");
                P(col, "En tête de l'onglet Validation : trois étapes, dans l'ordre, chacune visée par une personne de son rôle.");
                Steps(col,
                    "Métré — le métreur atteste les quantités (« Viser cette étape »).",
                    "Prix — l'économiste atteste les prix unitaires, majorations et TVA.",
                    "Validation du devis — le responsable valide : le devis est « bon pour envoi ».");
                Bullets(col,
                    "Chaque visa enregistre le compte Windows, la date, l'indice, le total TTC, l'empreinte du métré et celle des prix. " +
                    "Si les quantités ou les prix changent ensuite, le visa devient « périmé » (jaune) et l'étape est à refaire : un devis modifié n'est jamais présenté comme validé.",
                    "« Demander une correction » renvoie une étape à son auteur ; le commentaire est obligatoire et inscrit au journal.",
                    "Équipe du projet : comptes des métreurs, économistes et responsables. Un rôle laissé vide est ouvert à tous ; une fois l'équipe enregistrée, seuls les responsables la modifient. " +
                    "Règle des quatre yeux (cochée par défaut) : le responsable ne valide pas un devis dont il a visé le métré ou les prix.",
                    "Exports : le PDF porte « Devis VALIDÉ par … » ou « PROJET DE DEVIS — non validé » (page de garde, page des signatures, avec les visas datés) ; " +
                    "l'Excel ajoute la feuille « Circuit de validation » avec le journal complet. Sans circuit utilisé, rien ne change.");
            };
            // 7 ------------------------------------------------------------------------------------------------
            yield return col =>
            {
                H1(col, N(), Chapters[6]);
                P(col, "Onglet Paramètres du projet > Réglages du métré (ou bouton Paramètres projet du ruban). Ces réglages sont propres au projet ; relancez Analyser après modification.");
                Screen(col, GuideMockups.SettingsTab(), "Figure — Paramètres du projet > Réglages du métré", 300, "parametres");
                Callouts(col,
                    "Le sous-onglet Réglages du métré, dans la colonne de gauche.",
                    "Niveau du terrain naturel et décalage (m) : altitude à partir de laquelle les fouilles sont calculées. Exemple : terrain 45 cm sous le RDC = RDC, -0,45.",
                    "Coefficient de foisonnement : volume de terre à évacuer = volume en place × coefficient (1,20 à 1,30 en général).",
                    "Décapage de terre végétale : épaisseur décapée sur l'emprise du bâtiment.",
                    "Épaisseur du hérisson sous les dallages sur terre-plein.",
                    "Estimer les finitions que la maquette ne modélise pas : DÉCOCHÉ par défaut. Cochée, carrelage, faïence, enduits, peinture et plafonds sont calculés à partir des pièces (marqués Estimé), retirés là où la maquette les modélise déjà.",
                    "Hauteur de faïence des pièces humides.",
                    "Enregistrer les paramètres du projet : obligatoire pour que les réglages soient pris en compte.");
                Note(col, "Murs : structurels ou architecturaux", "Un mur est en béton armé (volume, coffrage, armatures) seulement s'il est STRUCTUREL : case « Structurel » cochée dans ses propriétés Revit, " +
                                       "usage porteur, ou type dont le nom contient « pied-droit », « voile » ou « porteur ». Tous les autres murs sont des murs architecturaux : maçonnerie de blocs " +
                                       "de ciment creux de 15 cm (épaisseur jusqu'à 17,5 cm) ou de 20 cm, sans coffrage ni armatures. Réglages : extraction.json, section « murs ».");
                Note(col, "Coffrage et armatures", "Coffrage : poteaux, poutres, dalles, fondations, escaliers, toitures-terrasses, tout élément déclaré structurel et pieds-droits (extraction.json, « categoriesOssature »). " +
                                       "Armatures modélisées (barres, armatures de surface et de chemin, treillis soudés) comptées directement ; sinon ratio kg/m³, marqué Estimé.", Blue);
            };
            // 8 ------------------------------------------------------------------------------------------------
            yield return col =>
            {
                H1(col, N(), Chapters[7]);
                P(col, "Certaines lignes ne se mesurent pas sur la maquette : installation de chantier, études, essais, nettoyage… Elles se saisissent dans l'onglet Forfaits.");
                Screen(col, GuideMockups.ForfaitsTab(), "Figure — L'onglet Forfaits", 200, "forfaits");
                Callouts(col,
                    "Désignation de la ligne, avec son lot, son unité (Ff, U, m²…) et sa quantité.",
                    "Justification : d'où vient la quantité ou le prix (devis, étude, convention). Elle apparaît dans le devis.",
                    "Ajouter / Supprimer une ligne.",
                    "Enregistrer et recalculer : les forfaits sont gardés dans le fichier du projet et le BOQ est recalculé sans réanalyser la maquette.");
            };
            // 9 ------------------------------------------------------------------------------------------------
            yield return col =>
            {
                H1(col, N(), Chapters[8]);
                P(col, "Le bordereau des prix ne liste que les articles réellement présents dans votre maquette. Sous chaque article apparaissent ses variantes " +
                       "(famille, type, matériau du modèle) : une variante peut avoir son propre prix, sinon elle prend le prix de l'article.");
                Screen(col, GuideMockups.BpuTab(), "Figure — L'onglet Bordereau des prix (BPU)", 260, "bpu");
                Callouts(col,
                    "Seulement les lignes à chiffrer : n'affiche que ce qui n'a pas encore de prix.",
                    "Article, puis ses variantes (précédées d'un tiret) avec les noms exacts du modèle.",
                    "PU : tapez le prix unitaire (virgule ou point acceptés). Vide = à chiffrer.",
                    "Enregistrer les prix et recalculer : les prix vont dans la bibliothèque du projet, le BOQ et les totaux sont recalculés.");
                H2(col, "Le BPU niveau par niveau");
                Bullets(col,
                    "Case « Niveau par niveau » cochée : chaque niveau, ses corps d'état et ses lots, puis les articles présents sur le niveau avec la quantité du niveau et leurs variantes (famille, type, matériau).",
                    "Le prix unitaire est le même sur tous les niveaux : un prix saisi sur un niveau se reporte aussitôt sur les autres, et n'est enregistré qu'une fois.",
                    "Case décochée : le BPU par lot, pour tout le bâtiment. L'Excel et le PDF suivent la présentation choisie dans Paramètres du projet > Devis.");
                H2(col, "Autres façons de saisir les prix");
                Bullets(col,
                    "Modèle Excel des prix… : crée un classeur avec les articles du projet ; remplissez-le hors de Revit puis rechargez-le avec Prix : Choisir…",
                    "Prix : Choisir… : utiliser une bibliothèque de prix existante (par ville, par client). Installation : revenir à la bibliothèque commune (celle de l'entreprise si le poste en a une, sinon celle de l'installation).",
                    "Paramètres du projet > Prix unitaires : décomposition matériaux / main-d'œuvre / matériel de chaque prix (leur somme doit égaler le PU).",
                    "Paramètres du projet > Devis : TVA, devise, majorations, taux de change, quantités nettes (pertes dans les prix) ou brutes (pertes dans les quantités).",
                    "Sous-détail des prix (chapitre 10) : calculer les prix à partir du déboursé sec.");
                H2(col, "La bibliothèque de prix de l'entreprise (partagée)");
                P(col, "Une seule bibliothèque pour tous les postes de l'entreprise : un fichier placé sur un dossier commun (serveur, Autodesk Docs, OneDrive…). " +
                       "Ordre des prix : bibliothèque du projet (si elle existe) > bibliothèque de l'entreprise > bibliothèque de l'installation.");
                Steps(col,
                    "Le gestionnaire des prix : Paramètres du projet > Prix unitaires > Bibliothèque de l'entreprise > « Créer… », dans le dossier partagé. " +
                    "Elle part des prix en vigueur sur son poste ; il en devient le gestionnaire.",
                    "Toujours dans ce panneau, « Administration de la bibliothèque » (visible des seuls gestionnaires) : renommer la bibliothèque, ajouter ou retirer des gestionnaires " +
                    "(comptes Windows), créer les régions et leurs coefficients (1 = prix de base, 1,12 = +12 %, de 0,5 à 3), puis « Enregistrer l'administration ». " +
                    "Un gestionnaire ne peut pas se retirer lui-même ; chaque enregistrement est sauvegardé et inscrit au journal, consultable par tous.",
                    "Chaque poste : « Choisir… » le même fichier. DanCI en garde une copie locale : hors réseau, la dernière copie est utilisée et signalée (date affichée).",
                    "Chaque projet : choisissez sa région ; le coefficient de la région s'applique aux prix de l'entreprise.",
                    "Les prix modifiés dans un projet sont enregistrés dans la bibliothèque DU PROJET : la bibliothèque de l'entreprise n'est jamais modifiée par une saisie. " +
                    "La liste « écarts » montre les prix du projet qui diffèrent de ceux de l'entreprise.",
                    "Un gestionnaire peut « Publier les prix du projet » : les prix nouveaux ou modifiés sont ajoutés à la bibliothèque de l'entreprise (ramenés hors coefficient de région), " +
                    "avec sauvegarde datée, version + 1, date, auteur et note dans le journal. Si quelqu'un a publié entre-temps, la publication est refusée : rechargez, vérifiez, publiez.");
                Note(col, "Une seule personne publie",
                    "Les autres utilisateurs lisent la bibliothèque de l'entreprise, ils ne l'écrivent pas. Pour plus de sûreté, donnez aussi au dossier partagé des droits en lecture seule, sauf aux gestionnaires.", Blue);
            };
            // 10 -----------------------------------------------------------------------------------------------
            yield return col =>
            {
                H1(col, N(), Chapters[9]);
                Table(col, new[] { "Poste", "Calcul" },
                    new[] { "Main-d'œuvre / u", "temps unitaire (h.h/u) × taux horaire chargé" },
                    new[] { "Matériaux / u", "quantités par unité (dosages, compositions, pertes comprises) × prix d'achat" },
                    new[] { "Matériel / u", "% de la main-d'œuvre" },
                    new[] { "Déboursé sec / u", "main-d'œuvre + matériaux + matériel" },
                    new[] { "Prix de vente HT / u", "déboursé sec × K ; K = (1 + frais de chantier)(1 + frais généraux)(1 + aléas)(1 + bénéfice)" });
                Screen(col, GuideMockups.SubDetailTab(), "Figure — L'onglet Sous-détail des prix", 330, "sousdetail");
                Callouts(col,
                    "Taux horaire chargé : coût d'une heure d'ouvrier (salaire + charges + primes).",
                    "Matériel en % de la main-d'œuvre, puis les quatre pourcentages du coefficient K.",
                    "K se recalcule à chaque saisie.",
                    "Prix d'achat rendus chantier, HT. Les matériaux utilisés par le modèle sont en tête ; chaque type de porte et chaque carreau du modèle a sa ligne. En orange : prix manquant.",
                    "Enregistrer et recalculer : les hypothèses sont gardées dans le projet ; le PDF et l'Excel les reprennent.",
                    "Donner le prix calculé aux articles sans prix : remplit le bordereau, décomposé matériaux / main-d'œuvre / matériel. Les prix existants ne sont jamais remplacés.",
                    "À renseigner : ce qui manque pour conclure (taux horaire, prix d'achat, composition).",
                    "Écart : différence entre le PU actuel et le prix calculé ; en rouge au-delà de ±15 %.");
                Note(col, "Exemple de lecture", "Béton de poteaux 03.01 : 28,00 de main-d'œuvre + 96,40 de matériaux + 2,24 de matériel = 126,64 de déboursé sec ; × K 1,286 = 162,86 HT. " +
                                               "Le PU actuel de 185,00 est 13,6 % au-dessus : marge supplémentaire ou prix à revoir.", Blue);
                P(col, "Compositions livrées : béton (selon la classe), béton de propreté, acier HA et ligatures, charpente métallique, maçonnerie (blocs + mortier), enduits, coffrage, peinture, " +
                       "portes (bloc-porte du type Revit, quincaillerie, scellement), carrelage, faïence et plinthes (carreau du matériau Revit, mortier-colle, joint). D'autres se déclarent dans config\\sous_detail.json.");
            };
            // 11 -----------------------------------------------------------------------------------------------
            yield return col =>
            {
                H1(col, N(), Chapters[10]);
                H2(col, "BOQ descriptif");
                P(col, "Chaque article y est décrit comme dans un descriptif d'appel d'offres : désignation, description tirée du modèle (Description et Commentaires du type Revit ; " +
                       "en italique si le modèle n'en donne pas), composition réelle tirée de la maquette (types et nombres, matériaux, niveaux), mode de métré et fiabilité, quantité, PU et montant.");
                Bullets(col,
                    "Niveau par niveau (case cochée, présentation par défaut) : chaque niveau, du plus bas au plus haut, puis ses corps d'état, ses lots, ses catégories Revit et ses articles. " +
                        "La composition, la quantité et le montant sont ceux des seuls éléments du niveau ; la part de l'article sur le niveau est indiquée.",
                    "Par lot (case décochée) : corps d'état, lot, catégorie Revit, puis les articles pour tout le bâtiment.",
                    "L'Excel (feuille « BOQ descriptif ») et le PDF suivent la présentation choisie dans Paramètres du projet > Devis (par niveau ou par lot).");
                Shot(col, "descriptif", "Onglet BOQ descriptif");
                H2(col, "Temps unitaires");
                P(col, "Heures-homme par unité = heures par jour × effectif de l'équipe ÷ rendement journalier de l'équipe. Exemple : 8 h × 6 ouvriers ÷ 6 m³/jour = 8 h.h/m³ de béton. " +
                       "L'onglet donne aussi les heures totales, les jours d'équipe par lot et, si les prix sont décomposés, le taux horaire implicite (contrôle de cohérence).");
                Shot(col, "temps", "Onglet Temps unitaires");
                Note(col, "Où changer les rendements", "Fichier config\\planning.json : « rendements » (quantité par jour et par équipe, par article), « effectif » ou « effectifs » (ouvriers par équipe), " +
                                                      "« heuresParJour ». Un article sans rendement prend 10 unités/jour par défaut et il est signalé.", Blue);
            };
            // 12 -----------------------------------------------------------------------------------------------
            yield return col =>
            {
                H1(col, N(), Chapters[11]);
                P(col, "Le planning se calcule à partir des quantités du BOQ : une tâche par lot et par niveau, durée = quantité ÷ rendement de l'équipe, enchaînements de chantier " +
                       "(terrassements, fondations, structure niveau par niveau avec délai de séchage, maçonnerie, toiture, menuiseries, finitions), chemin critique et jalons.");
                Screen(col, GuideMockups.PlanningTab(), "Figure — L'onglet Planning", 330, "planning");
                Callouts(col,
                    "Date : la date d'état. Faites glisser le trait vert ou tapez une date.",
                    "Studio 4D : simulation de la construction dans Revit (chapitre 13).",
                    "Voir dans Revit à cette date : isole dans la vue active ce qui est construit à cette date.",
                    "Réinitialiser le planning : revient aux durées calculées, sans décalage.",
                    "Figer la référence : enregistre le planning actuel comme référence ; les barres montrent ensuite leur glissement.",
                    "Exporter vers MS Project / Primavera… : fichier XML du planning affiché.",
                    "Filtres : un niveau, un lot, le chemin critique seulement.",
                    "Sous-tâches : les ouvrages de chaque tâche (coffrage, ferraillage, béton…) dans l'ordre du chantier.",
                    "Afficher les liens : flèches de précédence, rouges sur le chemin critique.",
                    "Réel % : avancement réel saisi ; une tâche en retard à la date d'état est signalée.",
                    "Durée : tapez une durée en jours ouvrés puis Entrée (vide = durée calculée).",
                    "Début (ou Fin) : tapez une date pour l'imposer (en gras) ; videz la case pour revenir au calcul.",
                    "Trait vert : la date d'état ; barres rouges = chemin critique, vertes = tâches avec marge, bleues = sous-tâches.");
Note(col, "Disposition de l'onglet (version 0.75)",
                    "En haut, les cartes Début, Fin, Durée, Tâches, Critiques et Niveaux résument le planning. Dessous, la barre d'outils est rangée en groupes : " +
                    "AFFICHAGE (niveau par niveau, sous-tâches, liens, critique seulement), FILTRER (niveau, lot), ÉCHELLE ET DATE (zoom, date d'état), " +
                    "SIMULATION ET EXPORT (Studio 4D, voir dans Revit, MS Project) et RÉFÉRENCE (figer, effacer, réinitialiser). Les équipes par lot et le mode " +
                    "d'emploi sont repliés : cliquez sur leur titre pour les ouvrir. Les sous-tâches sont masquées par défaut pour un Gantt plus lisible.", Blue);
                H2(col, "Le planning niveau par niveau");
                Bullets(col,
                    "Case « Niveau par niveau » cochée (par défaut si le devis est présenté par niveau) : l'installation de chantier, puis chaque niveau, du plus bas au plus haut, avec TOUTES ses tâches dans l'ordre chronologique.",
                    "Terrassements, fondations et VRD sont rangés sur le niveau du sol, comme dans le BOQ par niveau.",
                    "L'en-tête de chaque niveau donne sa date de début, sa date de fin, sa durée en jours ouvrés, son nombre de tâches et son montant.",
                    "Case décochée : présentation par phase de chantier (préparation et infrastructure, niveaux, toiture et extérieurs). L'Excel et le PDF suivent Paramètres du projet > Devis.");
                H2(col, "Ajuster le planning à votre chantier");
                Steps(col,
                    "Commencez par les rendements et effectifs de planning.json si ceux livrés ne correspondent pas à vos équipes.",
                    "Dans le Gantt, corrigez les durées et dates qui doivent l'être : tout se recalcule et s'enregistre dans le projet.",
                    "Quand le planning est validé, Figer la référence.",
                    "Pendant le chantier, saisissez l'avancement réel (Réel %) à la date d'état : retards et glissements apparaissent.");
                if (gantt != null && gantt.Count > 0) Figure(col, gantt[0], "Exemple : Gantt du PDF exporté (projet exemple).", 290);
                Note(col, "MS Project et Primavera", "Bouton « Exporter vers MS Project / Primavera… » (onglet Planning ou Studio 4D) : choisissez où enregistrer le fichier XML " +
                                                    "(Exporter Excel / PDF / Word le crée aussi : <projet>_Planning_MSProject.xml). MS Project : Fichier > Ouvrir, type XML. Primavera P6 : Fichier > Importer > " +
                                                    "Microsoft Project XML. Calendrier, lots, tâches, liens avec délais, dates imposées, avancement, référence et jalons sont repris ; les ouvrages sont dans les notes.", Blue);
            };
            // 13 -----------------------------------------------------------------------------------------------
            yield return col =>
            {
                H1(col, N(), Chapters[12]);
                P(col, "Bouton Studio 4D (onglet Planning). L'extension ouvre dans Revit une vue 3D dédiée, « DanCI — Planning 4D », où le bâtiment se construit jour après jour, " +
                       "et une fenêtre de pilotage avec le Gantt qui défile.");
                Screen(col, GuideMockups.Studio(), "Figure — La fenêtre Studio 4D", 300, "studio");
                Callouts(col,
                    "Aller au démarrage du chantier, reculer d'un pas, avancer d'un pas, aller à la fin de la dernière tâche du modèle.",
                    "Lecture / Pause.",
                    "Vitesse : de 1 image par seconde à « au rythme de Revit ».",
                    "Pas : nombre de jours de chantier par image (petit pas = construction fluide).",
                    "Rotation du bâtiment, avec sa vitesse ; -30° / +30° pour tourner à la main.",
                    "Lecture rapide (sans arêtes) : cochée par défaut ; les arêtes reviennent à l'arrêt.",
                    "Environnement de chantier : terrain, fouilles réelles sous le bâtiment, grue, échafaudages, pelle et camion pendant les terrassements.",
                    "Couleurs : matériaux réels, couleurs par état (à faire / en cours / terminé) ou par lot.",
                    "Rangs en volumes réels : les murs montent rang par rang avec leur vraie forme.",
                    "Enregistrer la vidéo : la simulation complète, du démarrage à la vue de face finale, en MP4 (ou AVI).",
                    "Rapport : PDF de la simulation (captures datées, courbe en S, temps par étape). Créé aussi automatiquement à la fin.",
                    "MS Project / Primavera… : export du planning.",
                    "Curseur de date : faites-le glisser, la vue 3D suit.",
                    "Indicateurs : tâches terminées, en cours, avancement en montant.",
                    "Courbe en S (montant cumulé) et montant par semaine.");
                H2(col, "La simulation niveau par niveau");
                Bullets(col,
                    "Panneau « NIVEAU PAR NIVEAU » (à droite, sous les graphiques) : chaque niveau, du plus bas au plus haut, avec sa barre d'avancement (vert = terminé, jaune = en cours) et son pourcentage à la date affichée.",
                    "Liste « Tout le bâtiment » / « Niveau 2 — RDC… » : choisissez un niveau puis Lecture. La simulation part du début de ce niveau (les niveaux inférieurs sont déjà construits) et s'arrête à sa fin, avec une capture pour le rapport.",
                    "Boutons « ◀ Niveau » et « Niveau ▶ » : sautent au début du niveau précédent ou suivant ; en lecture d'un niveau, ils changent le niveau lu.",
                    "Le Gantt du Studio suit la case « Niveau par niveau » de l'onglet Planning ; le rapport de simulation contient un tableau des niveaux (dates, durée, tâches, montant).");
                H2(col, "Faire une belle vidéo pour le client");
                Steps(col,
                    "Réglez la couleur (Matériaux réels), cochez Environnement de chantier et Rotation du bâtiment.",
                    "Agrandissez la vue 3D de Revit ; masquez le Gantt pour gagner de la place.",
                    "Cliquez sur Enregistrer la vidéo, choisissez MP4 et l'emplacement : la simulation repart du début et s'arrête seule à la fin.",
                    "Attendez le message « Vidéo MP4 prête » : la conversion se fait en arrière-plan, Revit reste utilisable.");
                Note(col, "Si la simulation est lente ou si l'environnement n'apparaît pas",
                    "Gardez « Lecture rapide » cochée et réduisez la taille de la vue 3D. La ligne d'état en bas du Studio indique le temps par image et l'état de l'environnement de chantier " +
                    "(« N faces », « NON dessiné : raison » ou « Dessin 3D en échec ») : envoyez-en une capture à l'assistance.");
            };
            // 14 bis : suivi de chantier ------------------------------------------------------------------------
            yield return col =>
            {
                H1(col, N(), Chapters[13]);
                P(col, "Le planning et le devis disent ce qui doit être fait et combien cela coûte. Le suivi de chantier dit ce qui est réellement fait : " +
                       "vous relevez l'état du terrain directement sur les éléments de la maquette, et DanCI le compare au planifié et au budgétisé à la date d'état.");
                H2(col, "Renseigner l'avancement : une ligne par tâche du planning");
                Steps(col,
                    "Onglet « Suivi de chantier » : choisissez la date d'état (la date de votre visite de chantier).",
                    "Le tableau reprend EXACTEMENT les tâches du planning, niveau par niveau, avec leurs dates prévues et l'avancement prévu à la date d'état.",
                    "Pour chaque tâche, dites ce qui est réalisé : tapez un pourcentage (10, 35…) ou cliquez 0, 25, 50, 75 ou « 100 ✓ ». Une case vide = rien n'est fait.",
                    "DanCI analyse le reste : la colonne « État » dit si la tâche est réalisée, en cours, en retard (moins avancée que prévu), pas encore faite (prévue plus tard) " +
                    "ou, à la fin du projet, non réalisée. L'écart en points compare le réalisé au prévu.",
                    "Double-clic sur une tâche : ses éléments sont sélectionnés dans Revit. Chaque saisie est enregistrée dans le projet et reportée dans le Gantt (colonne Réel %).");
                Bullets(col,
                    "Au-dessus du tableau, le petit diagramme « Fait / reste à faire » montre en une barre la part réalisée (vert) et ce qui reste : en cours (jaune), en retard (rose), pas encore fait (gris), non réalisé à la fin du projet (bordeaux), en part du montant du projet.",
                    "Le trait blanc marque ce qui devait être fait à la date d'état : si le vert le dépasse, le chantier est en avance ; s'il s'arrête avant, il est en retard.",
                    "Sur chaque ligne, deux petites barres comparent le prévu (gris) et le réalisé (couleur de l'état).",
                    "Le bandeau du haut est compact : date d'état, boutons de la maquette, indicateurs et diagramme tiennent sur deux lignes ; le bouton « ⓘ Légende et explications » déplie la légende et le détail du calcul.",
                    "Les filtres « Afficher » (Toutes, En retard, En cours, Pas encore fait, Réalisé), avec leur nombre de tâches, ne gardent dans le tableau que les tâches à consulter.");
                H2(col, "Lire la valeur acquise");
                Table(col, new[] { "Indicateur", "Ce qu'il dit" },
                    new[] { "Budget (BAC)", "Montant HT du devis, réparti sur les tâches du planning." },
                    new[] { "Valeur planifiée (PV)", "Ce qui devait être réalisé à la date d'état : montant de chaque tâche × avancement prévu." },
                    new[] { "Valeur acquise (EV)", "Ce qui est réellement réalisé, valorisé au prix du devis : budget de chaque élément relevé (sa part des lignes du BOQ)." },
                    new[] { "Écart de délai (EV − PV)", "Négatif : retard, en valeur. Positif : avance." },
                    new[] { "SPI (EV / PV)", "1 = dans les temps ; 0,80 = 20 % de travaux en moins que prévu. Sert à estimer la fin prévisionnelle." },
                    new[] { "Dépenses réelles, CPI, EAC", "Saisissez la dépense réelle de chaque lot : CPI = EV / dépenses (sous 1 = dépassement), estimation à l'achèvement = budget / CPI." });
                H2(col, "Le diagramme du suivi dans Revit");
                P(col, "Le panneau « Diagramme » de Revit (à côté de la vue 3D, comme pour le métré) a un mode « Suivi ». Il se met à jour à chaque relevé et montre, d'un coup d'œil, comment fonctionne le suivi :");
                Steps(col,
                    "En haut, une barre par état : réalisé (vert), réalisé en avance (bleu), en cours (jaune), en retard (rose), pas encore fait (gris), non réalisé à la fin du projet (bordeaux). Chaque élément de la maquette prend l'état de sa tâche ; le nombre d'éléments est écrit à droite.",
                    "Cliquez une barre : ses éléments sont isolés dans la vue active (« Afficher tout » pour revenir) ; ⊙ les sélectionne dans Revit. Exemple : cliquez « En retard » pour voir sur la maquette ce qui aurait dû être commencé.",
                    "Dessous, une barre par niveau puis par lot : sa longueur est l'avancement RÉEL ; le texte le compare au PRÉVU et donne l'écart en valeur et le SPI. Rouge = en retard, vert = dans les temps ou en avance.",
                    "La ligne du haut résume le projet : réel / prévu, écart, SPI à la date d'état.");
                H2(col, "Voir le chantier en 3D");
                Bullets(col,
                    "« Vue 3D du suivi » crée la vue « DanCI — Suivi de chantier » (après confirmation, annulable par Ctrl+Z) : réalisé en vert, réalisé en avance en bleu, en cours en jaune, en retard en rose, à venir en gris.",
                    "« Sélectionner les retards » sélectionne dans Revit les éléments prévus à la date d'état mais pas commencés : on les voit, on les montre en réunion de chantier.",
                    "Le PDF et l'Excel du devis ajoutent une page et une feuille « Suivi de chantier » dès qu'un relevé existe : indicateurs, avancement par niveau et par lot, tâches en retard.");
                Note(col, "Un suivi honnête",
                    "Le réalisé vient uniquement de vos saisies : une tâche sans saisie compte pour 0 %. Une tâche est « en retard » quand son réalisé est inférieur au prévu " +
                    "de plus de 5 points ; à la date de fin du planning, tout ce qui n'est pas à 100 % est « non réalisé ».", Blue);
                H2(col, "Situations de travaux (décomptes mensuels)");
                P(col, "L'onglet « Situations de travaux » transforme l'avancement saisi dans le Suivi en facture de situation, à la même date d'état.");
                Steps(col,
                    "Dans le Suivi de chantier, choisissez la date d'état (fin du mois) et saisissez le % réalisé de chaque tâche.",
                    "Ouvrez « Situations de travaux » : chaque article du BOQ reçoit l'avancement des tâches qui le portent (lot × niveau), pondéré par les montants. " +
                    "Vous pouvez corriger le « Cumul % » d'un article (un crayon jaune le signale) ; vider la case revient au suivi.",
                    "Renseignez une fois les clauses du marché : retenue de garantie, avance de démarrage et sa plage de remboursement ; chaque mois, le coefficient de révision K et les pénalités.",
                    "Lisez le décompte : travaux cumulés, période, révision, retenue, remboursement de l'avance, pénalités, TVA, déjà payé, MONTANT À PAYER TTC.",
                    "Cliquez « Enregistrer la situation » : elle est figée et sera déduite de la suivante. Le mois suivant, changez la date d'état : la situation n° 2 se prépare toute seule.");
                Bullets(col,
                    "Le PDF du devis ajoute la page « Situation de travaux n° k » (articles par lot, décompte, visas de l'entreprise, du maître d'œuvre et du maître d'ouvrage).",
                    "L'Excel ajoute la feuille « Situation de travaux » : les cellules jaunes (Cumul %, clauses) sont modifiables, quantités, montants et décompte se recalculent par formules.",
                    "Une situation enregistrée peut être corrigée et réenregistrée tant que la suivante n'existe pas ; « Supprimer la dernière » permet de la refaire.");
                Note(col, "Les clauses du marché prévalent",
                    "DanCI applique des règles simples et explicites (retenue en % du cumul révisé, avance remboursée linéairement entre deux % d'exécution, révision par un coefficient K sur les travaux de la période). " +
                    "Vérifiez qu'elles correspondent au CCAP du marché avant d'émettre la situation.", Blue);
                H2(col, "Avenants (écarts avec le marché signé)");
                P(col, "L'onglet « Avenants » compare la maquette actuelle au marché signé et chiffre les écarts aux prix unitaires DU MARCHÉ.");
                Steps(col,
                    "Analysez la maquette telle qu'elle était au moment de la signature, puis cliquez « Figer comme marché signé » : le métré et les prix sont enregistrés " +
                    "dans « <projet>_DanCI_marche.json », à côté du fichier projet. La maquette n'est jamais modifiée.",
                    "Quand la maquette change (mur rallongé, dalle plus épaisse, niveau ajouté…), relancez l'analyse avec la même portée : l'onglet montre l'écart chiffré, " +
                    "les travaux en plus, les travaux en moins et les articles changés.",
                    "Les tableaux « Par lot » et « Par niveau » résument les écarts ; la liste du bas donne chaque élément ajouté, supprimé ou modifié, avec sa valeur avant et maintenant.",
                    "Double-cliquez un article (ou « Voir dans Revit ») pour sélectionner ses éléments actuels dans Revit.");
                Bullets(col,
                    "Un article nouveau (absent du marché) ou sans prix au marché n'est jamais chiffré : il est marqué « PRIX À SAISIR » (prix nouveau à convenir). Le PU du devis actuel est montré pour information seulement.",
                    "Un article dont seul le PU a changé dans le devis actuel n'entre pas dans l'avenant : les prix du marché restent ceux du contrat.",
                    "Figer à nouveau remplace le marché de référence (après confirmation) ; l'ancien fichier est gardé en copie « .ancien.json ».");
                H2(col, "Avenants numérotés, validation et documents");
                Steps(col,
                    "Pour un article sans prix au marché, saisissez le « Prix nouveau convenu » dans la liste des articles, puis cliquez « Enregistrer les prix nouveaux ».",
                    "Donnez un objet (ex. « Extension du R+1 ») et cliquez « Créer l'avenant » : l'avenant n° 1, puis n° 2… reprend seulement les écarts qui ne sont pas déjà dans un avenant proposé ou validé.",
                    "Choisissez l'avenant dans la liste, indiquez qui décide, puis « Valider » (seulement si tous ses prix sont connus) ou « Refuser » (avec le motif). Un avenant refusé ne couvre rien : ses écarts redeviennent à passer.",
                    "« PDF + Excel » crée « <projet>_Avenant_nXX.pdf » (montants du marché, lignes par lot, visas de l'entreprise, du maître d'œuvre et du maître d'ouvrage) et le classeur Excel correspondant, à côté du fichier projet.");
                Bullets(col,
                    "Marché actualisé = marché initial + avenants validés. Il est rappelé dans l'onglet Situations de travaux et dans la bande du tableau de bord (à la prochaine analyse).",
                    "Le registre « <projet>_DanCI_avenants.json » garde les avenants et les prix nouveaux ; seul le dernier avenant encore « Proposé » peut être supprimé.",
                    "La situation de travaux reste calculée sur le BOQ de la dernière analyse : vérifiez qu'il correspond aux avenants validés avant de l'émettre.");
                Note(col, "Montants à lire avec soin",
                    "Les écarts sont des montants HT de travaux, aux prix unitaires du marché, avant frais et marges éventuels du devis. " +
                    "Analysez toujours la même portée que le marché (modèle entier, ou la même vue) : sinon l'onglet le signale.", Blue);
                H2(col, "Trésorerie prévisionnelle");
                P(col, "L'onglet « Trésorerie » prévoit, mois par mois, l'argent qui entre (situations payées, avance, retenue rendue) et l'argent qui sort (dépenses du chantier). Tous les montants sont HT : la TVA encaissée est reversée à l'État.");
                Steps(col,
                    "Lancez l'analyse : les travaux de chaque mois viennent du planning (montant de chaque tâche réparti sur ses jours ouvrés), ramenés au total HT du devis et augmentés des avenants validés.",
                    "Les clauses (retenue de garantie, avance et son remboursement) sont celles de l'onglet Situations de travaux : une situation est supposée émise à chaque fin de mois.",
                    "Saisissez VOS hypothèses : délai de paiement du client, coût de revient en % des travaux, délai de paiement des fournisseurs, trésorerie au départ, et le nombre de mois après la fin où la retenue est rendue.",
                    "Lisez le « Besoin de trésorerie (pic) » : c'est l'argent qu'il faut avancer au pire moment du chantier (découvert, fonds propres…). « Exporter Excel » crée « <projet>_Tresorerie.xlsx » à côté du fichier projet.");
                Bullets(col,
                    "Rien n'est supposé à votre place : sans coût de revient, les dépenses et le solde ne sont pas calculés ; sans délai, la situation est supposée payée le jour même ; sans durée de restitution, la retenue n'est pas rendue dans la période.",
                    "La colonne « Situations réelles » rappelle, pour comparaison, le net HT des situations déjà enregistrées dans l'onglet Situations.",
                    "Les hypothèses sont gardées dans « <projet>_DanCI_tresorerie.json ». La maquette, le devis et les situations ne sont jamais modifiés.");
                Note(col, "Une prévision, pas un engagement",
                    "La trésorerie suit le planning : si le chantier prend du retard ou si le client paie plus tard, elle change. Les clauses du marché et les dates réelles de paiement prévalent.", Blue);
                H2(col, "Approvisionnements");
                P(col, "L'onglet « Approvisionnements » dit quoi commander, combien et quand : chaque article du devis, pour chaque tâche du planning (lot et niveau), avec la date de commande au plus tard.");
                Steps(col,
                    "Lancez l'analyse : les quantités viennent du devis (réparties par niveau) et les dates du planning (début de l'article dans sa tâche).",
                    "Dans la liste des articles, saisissez le délai de livraison en jours (ex. 21 pour un article livré trois semaines après la commande), les pertes en % si vous en prévoyez, et le fournisseur.",
                    "Réglez si besoin la marge de sécurité : la livraison est voulue N jours avant le début des travaux.",
                    "Suivez la liste des commandes, triée par date : « À commander cette semaine », « EN RETARD de commande », « Commandé », « Livraison EN RETARD », « Livré ». Choisissez une ligne puis « Commandé » ou « Livré » (à la date indiquée, aujourd'hui par défaut).",
                    "« Exporter Excel » crée « <projet>_Approvisionnements.xlsx » (feuille des commandes et feuille par article) à côté du fichier projet.");
                Bullets(col,
                    "Rien n'est supposé : sans délai saisi, la date de commande n'est pas calculée (« Délai à saisir ») ; sans pertes, la quantité à commander est celle du métré.",
                    "Ce sont les articles du devis (ouvrages : béton, maçonnerie, carrelage…), pas une liste de matériaux élémentaires (ciment, sable, fer) : adaptez l'unité de commande avec votre fournisseur.",
                    "Les délais, pertes, fournisseurs et pointages sont gardés dans « <projet>_DanCI_approvisionnements.json ». Le planning, le devis et la maquette ne sont jamais modifiés.",
                    "Double-cliquez une commande (ou « Voir dans Revit ») pour sélectionner ses éléments dans Revit.");
                H2(col, "Journal de chantier");
                P(col, "L'onglet « Journal de chantier » garde une page par jour, remplie par vous. C'est la mémoire du chantier : utile pour justifier les intempéries, les arrêts et les instructions reçues.");
                Steps(col,
                    "Écrivez la date (ou cliquez « Aujourd'hui ») puis « Ouvrir » : la page du jour est créée. Cochez la case pour reprendre l'effectif de la page précédente.",
                    "Remplissez la météo, la température, les heures perdues et leur cause, les équipes présentes (entreprise, métier, nombre), les travaux réalisés, le matériel, les livraisons, les événements, les visites et les instructions. Chaque champ est enregistré quand vous passez au suivant.",
                    "À droite, l'onglet rappelle les tâches prévues au planning ce jour-là et les livraisons pointées dans « Approvisionnements » : c'est une aide, rien n'est recopié à votre place.",
                    "Indiquez le nom de la personne qui vise, puis « Viser la page » : la page visée n'est plus modifiable ni supprimable.",
                    "« PDF + Excel » crée « <projet>_Journal_de_chantier.pdf » (un récapitulatif puis une page par jour, avec les cadres de signature) et le classeur Excel correspondant.");
                Bullets(col,
                    "Le récapitulatif compte les heures perdues (et les journées perdues, selon les heures par jour réglées, 8 par défaut), les jours avec arrêt, l'effectif moyen et maximum, et les jours ouvrés du planning sans page.",
                    "Le journal est gardé dans « <projet>_DanCI_journal.json » à côté du fichier projet. La maquette, le planning et le devis ne sont jamais modifiés.");
                H2(col, "Réserves");
                P(col, "L'onglet « Réserves » tient la liste des défauts à corriger, de la visite de chantier jusqu'à la garantie de parfait achèvement.");
                Steps(col,
                    "Cliquez « Nouvelle réserve » : elle reçoit un numéro (R001, R002…). Décrivez le défaut, choisissez le niveau, la localisation, le lot, l'entreprise responsable, la gravité (mineure, majeure, bloquante) et la date limite.",
                    "« Ajouter… » copie une ou plusieurs photos dans le dossier « <projet>_DanCI_reserves_photos ». « Lier la sélection Revit » rattache les éléments sélectionnés dans Revit ; « Voir dans Revit » (ou double-clic) les sélectionne.",
                    "Quand l'entreprise dit avoir corrigé : « Levée par l'entreprise » (avec une note). Au contrôle : « Accepter la levée » (avec votre nom) ou « Refuser la levée » (avec le motif : la réserve redevient « À lever »).",
                    "Filtrez par statut ou par entreprise. « PDF + Excel (entreprise filtrée) » prépare la liste à envoyer à une seule entreprise ; « PDF + Excel (toutes) » la liste complète, avec photos et cadres de signature.");
                Bullets(col,
                    "Une réserve est « EN RETARD » quand elle est encore à lever après sa date limite. Les réserves bloquantes non levées sont comptées à part : elles empêchent en principe la réception.",
                    "Une réserve acceptée n'est plus modifiable ni supprimable. Les refus successifs restent inscrits dans son historique.",
                    "Les réserves sont gardées dans « <projet>_DanCI_reserves.json ». La maquette n'est jamais modifiée.");
                H2(col, "Sous-traitants");
                P(col, "L'onglet « Sous-traitants » suit chaque contrat de sous-traitance : papiers, décomptes mensuels, paiements et retenues de garantie.");
                Steps(col,
                    "Cliquez « Nouveau sous-traitant » (ST01, ST02…). Saisissez l'entreprise, le métier, le contact, les lots du devis confiés (choisissez un lot puis « Ajouter ce lot ») et l'objet du contrat.",
                    "Saisissez le montant HT signé, les avenants, la retenue de garantie (%), l'avance versée, le délai de paiement (jours), les dates de signature, de début et de fin, la date de fin de l'attestation d'assurance et la date d'agrément par le maître d'ouvrage. Passez le statut à « En cours » au démarrage.",
                    "Chaque mois, écrivez la date et le montant HT CUMULÉ exécuté depuis le début, puis « Ajouter le décompte ». Le logiciel calcule la retenue cumulée, le remboursement de l'avance (au prorata de l'exécution) et le net à payer du mois.",
                    "Quand vous payez : choisissez le décompte, indiquez la date et le montant réellement payé, puis « Pointer payé ».",
                    "« PDF + Excel » crée « <projet>_Sous-traitants.pdf » (synthèse, alertes, fiche et décomptes de chaque contrat) et le classeur Excel (feuilles « Contrats » et « Décomptes »).");
                Bullets(col,
                    "Alertes : montant à saisir, assurance non renseignée, expirée ou qui expire dans 30 jours, contrat « En cours » sans agrément, décompte non payé après son échéance (date + délai).",
                    "Un décompte est refusé si le montant du contrat n'est pas saisi, si la date est antérieure au précédent, si le cumul baisse ou s'il dépasse le montant du contrat (passez d'abord un avenant).",
                    "À droite, un rappel en lecture seule : dates du planning et avancement réel saisi des lots confiés, nombre de réserves non closes de l'entreprise. Rien n'est recopié dans les décomptes.",
                    "Tous les montants sont saisis par vous : rien n'est déduit du devis. Les contrats sont gardés dans « <projet>_DanCI_soustraitants.json ». La maquette n'est jamais modifiée.");
                H2(col, "Risques et réunions");
                P(col, "L'onglet « Risques et réunions » a trois parties, choisies en haut : « Réunions et comptes rendus », « Actions à suivre » et « Registre des risques ».");
                Steps(col,
                    "Réunion : écrivez la date puis « Nouvelle réunion » (R01, R02…). Avec « Reprendre les participants », la liste de la réunion précédente est recopiée : décochez les absents. Choisissez le type, le lieu, puis écrivez les points abordés et la date de la prochaine réunion.",
                    "Dans la réunion, écrivez une action puis « Ajouter l'action » (A001, A002…). Le compte rendu reprend aussi, automatiquement, les actions des réunions précédentes encore à faire à cette date.",
                    "« Compte rendu PDF » crée « <projet>_Compte_rendu_NN.pdf » : participants, points abordés, actions, risques élevés et critiques, prochaine réunion. Tant qu'il n'est pas diffusé, il porte la mention « PROJET ». « Diffuser (figer) », avec votre nom, le rend non modifiable.",
                    "Actions à suivre : filtrez (à faire, en retard, faites, toutes), choisissez une action, puis indiquez le responsable, l'entreprise, l'échéance et une note. « Faite », « Annuler » ou « Rouvrir » à la date indiquée.",
                    "Registre des risques : « Nouveau risque » (K01, K02…). Donnez un titre, la catégorie, le lot, la probabilité et la gravité de 1 à 4, les mesures, le responsable, l'échéance et, si vous le savez, le coût et le retard possibles. « Créer l'action » ajoute une action liée au risque.",
                    "« Registre PDF + Excel » crée « <projet>_Risques_et_actions.pdf » (matrice probabilité × gravité, fiches des risques, actions à faire, liste des réunions) et le classeur Excel (feuilles Risques, Actions, Réunions).");
                Bullets(col,
                    "Note du risque = probabilité × gravité : 1 à 3 faible, 4 à 6 moyen, 8 et 9 élevé, 12 à 16 critique. Les notes, coûts et retards sont VOS estimations : rien n'est calculé à votre place ; un coût non saisi est compté « non estimé ».",
                    "Une action est « EN RETARD » si elle est encore à faire après son échéance. Une action sans échéance n'est jamais en retard.",
                    "Un compte rendu diffusé ne peut plus être modifié ni supprimé ; ses actions peuvent toujours être suivies (faite, annulée). Un risque lié à des actions ne peut pas être supprimé : passez-le « Clos ».",
                    "Tout est gardé dans « <projet>_DanCI_risques_reunions.json ». La maquette n'est jamais modifiée.");
                H2(col, "Rapport de chantier");
                P(col, "L'onglet « Rapport de chantier » fait le point d'une période en un seul PDF, en relisant les autres onglets du chantier. Il ne modifie rien.");
                Steps(col,
                    "Choisissez la période : écrivez les dates « du » et « au » (par exemple 01/03/2027), ou cliquez « 7 derniers jours » ou « Ce mois ».",
                    "Si vous voulez, écrivez votre nom (« Rédigé par ») et un commentaire : ils sont repris au début du rapport.",
                    "Regardez l'aperçu : les points d'attention en haut, puis une partie par onglet. Après une saisie dans un autre onglet, cliquez « Actualiser l'aperçu ».",
                    "« Créer le PDF » écrit « <projet>_Rapport_chantier_AAAA-MM-JJ.pdf » (date de fin de la période) à côté du fichier projet, puis ouvre le dossier.");
                Bullets(col,
                    "Planning : avancement prévu à la fin de la période, avancement réel saisi, tâches en retard (réel inférieur de plus de 5 points au prévu), tâches de la période et celles qui démarrent dans les 2 semaines suivantes.",
                    "Journal : pages de la période, pages visées, heures perdues et causes, effectif, événements, instructions et visites. Approvisionnements : commandes et livraisons en retard, commandes à passer dans les 7 jours.",
                    "Réserves : nouvelles, levées et acceptées sur la période, non closes, en retard, bloquantes. Sous-traitants : décomptes et paiements de la période, reste à payer, alertes. Réunions : réunions de la période, actions en retard, risques élevés et critiques.",
                    "Rien n'est inventé : une partie sans données l'écrit (« Onglet pas encore utilisé », « Aucune page du journal sur la période »…). Un fichier illisible est signalé et n'est jamais réécrit.");
                H2(col, "Météo du site et chantier du tableau de bord");
                P(col, "Pendant la simulation semaine par semaine du tableau de bord, le bâtiment est posé sur un vrai chantier : terrain, palissade, bungalows, grue dont la flèche tourne (montée au début du gros œuvre, démontée à la fin) et échafaudages qui montent avec le bâtiment.");
                Bullets(col,
                    "En haut de la vue 3D, la météo de la semaine affichée vient du JOURNAL DE CHANTIER : le temps le plus fréquent de la semaine (à égalité, le plus gênant), avec le détail des jours et des heures perdues dans l'infobulle. Ciel, pluie, orage ou poussière sont dessinés en conséquence.",
                    "Une semaine sans météo notée affiche « Météo non saisie » ; une semaine future affiche « Semaine à venir ». Aucun effet n'est alors dessiné : rien n'est inventé.",
                    "« Météo en direct » demande le temps actuel au service gratuit Open-Meteo (internet), pour l'emplacement du projet dans Revit (Gérer > Emplacement). Seules ces coordonnées sont envoyées. Vérifiez cet emplacement : un gabarit Revit garde souvent une ville par défaut. Sans internet, un message le dit.",
                    "Studio 4D (0.142.0) : l'environnement de chantier est séparé en une partie fixe (terrain, palissade, échafaudages), redessinée seulement quand elle change, et une petite partie animée (grue, pelle, camion). La lecture ne ralentit plus au fil du chantier. Sur un très gros modèle, décocher « Rotation du bâtiment » accélère encore la lecture. Depuis la 0.146.0, si Revit met plus de 0,28 s par image, la rotation se coupe d'elle-même (la vue reste en 3/4) ; recochez la case pour la remettre.",
                    "Vue 3D (0.145.0) : la barre en bas à droite donne les vues 3D, Face et Dessus, « ⟲ » pour recentrer, et « ⏸ / ▶ » pour arrêter ou relancer la rotation automatique. La caméra glisse vers la vue choisie.");
                Bullets(col, "BOQ et BOQ descriptif (0.147.0) : en haut, des tuiles résument le total, le HT, le TTC, le nombre d'articles, de lots et de lignes sans prix ; le choix « Par niveau / Par lot » se fait dans une pilule ; chaque article du BOQ descriptif est une carte (code, désignation, description, composition, métré, chiffres à droite). Rien n'est recalculé : c'est seulement la présentation.");
                Bullets(col, "Planning et Suivi (0.148.0) : « Par niveau / Par phase » se choisit dans une pilule ; sous-tâches, liens et critique seulement sont des pastilles à allumer ; une légende au-dessus du Gantt explique les barres (bord rouge = critique, partie assombrie = % réel, trait gris = référence, trait vert = date choisie, losange = réception). Dans le Suivi, les boutons 0 / 25 / 50 / 75 / 100 sont de petites pilules. Rien n'est recalculé.");
                Bullets(col, "Situations et tableau de bord (0.149.0) : clauses du marché rangées en pastilles, lignes importantes du décompte surlignées, chaque situation enregistrée en petite carte ; tuiles du tableau de bord colorées qui se soulèvent au survol. Rien n'est recalculé.");
                Bullets(col, "Avenants et Trésorerie (0.150.0) : zones rangées dans des cartes titrées, statut des avenants en pastille colorée, hypothèses de trésorerie en pastilles, légende des barres du tableau mois par mois. Rien n'est recalculé.");
                Bullets(col, "Tableau de bord (0.151.0) : les chiffres clés sont réunis dans un cartouche, comme sur un plan ; nombre en grand, unité en petit, pastille d'état, jauge graduée. Un clic sur une case ouvre le détail.");
                Bullets(col, "Cartouches (0.152.0) : dans chaque onglet, les chiffres clés sont réunis dans un cartouche. Planning : une seule barre de commandes en deux lignes (ce qu'on regarde, puis ce qu'on fait) ; bandeau des retards vert si tout va bien, orange s'il y a du retard.");
                Bullets(col, "Studio 4D (0.153.0) : réglages de départ plus rapides (au rythme de Revit, 3 jours par image, montée rapide, sans rotation). Le bouton « ⚡ Lecture express » règle tout en un clic pour aller encore plus vite (1 semaine par image). Cochez « Rotation du bâtiment » pour la remettre.", "Approvisionnements et Journal de chantier (0.153.0) : présentés en cartes ; une poignée glissante partage articles et commandes ; la page du journal se lit comme une feuille de cahier.");
                Bullets(col, "Réserves et Sous-traitants (0.154.0) : liste et fiche dans des cartes, statuts avec pastille de couleur, saisies en pastilles. Les alertes des sous-traitants sont regroupées dans un encadré ambre ; les décomptes du contrat choisi ont leur propre carte.");
                Bullets(col, "Écran d'ouverture (0.155.0) : grille lumineuse, balayage de scanner, particules, anneaux qui tournent, lettres qui se décodent, onde de choc. Environ 3 secondes ; un clic le passe.");
                Bullets(col, "Nouvel aspect (0.156.0) : Risques et réunions (sélecteur en pilule, cartes, pastilles, carrés de couleur pour les états) et Rapport de chantier (période dans une carte, points d'attention encadrés, chiffres en tuiles). Rien d'autre ne change.");
                Bullets(col, "Nouvel aspect (0.157.0) : onglet BOQ (bordereau et détail du métré en cartes, filtre de lot encadré, carrés de couleur devant les statuts) et police harmonisée sur le tableau de bord. Rien d'autre ne change.");
                Bullets(col, "Nouvel aspect (0.158.0) : Planning (légende, en-têtes, jalons et trésorerie harmonisés) et Suivi de chantier (date d'état en pastille, titres en minuscules, tableau en carte). Rien d'autre ne change.");
                Bullets(col, "Nouvel aspect (0.159.0) : Situations de travaux (titres en minuscules, tableau en carte) et Paramètres du projet (chaque bloc de réglages en carte, titres harmonisés). Rien d'autre ne change.");
                Bullets(col, "Nouvel aspect (0.160.0) : Plans et documents (registre et fiche en cartes, pastilles, carré de couleur devant le visa) et Audit (contrôle et constats en cartes, carré de couleur devant la gravité). Rien d'autre ne change.");
                Bullets(col, "Version 0.161.0 : nouvel aspect du Bordereau des prix (résumé en carte, options en puces à cocher, tableau « Prix unitaires ») et du Sous-détail des prix (hypothèses en carte, coefficient K mis en valeur, tableau « Sous-détail par article »). Les calculs ne changent pas.");
                Bullets(col, "Version 0.162.0 : nouvel aspect des Forfaits (boutons en barre, tableau « Lignes forfaitaires ») et de la Validation (empreinte du métré mise en valeur, une carte par étape). Les calculs ne changent pas.");
                Bullets(col, "Version 0.163.0 : nouvel aspect des onglets Exclus et Matériaux (en-têtes et tableaux en cartes, résumé des éléments génériques en cadre ambre). Les calculs ne changent pas.");
                Bullets(col, "Version 0.164.0 : nouvel aspect des onglets Niveaux, BOQ descriptif et Temps unitaires ; tous les onglets ont maintenant le même style. Les calculs ne changent pas.");
                Bullets(col, "Version 0.165.0 : l'écran d'ouverture n'a plus de quadrillage derrière l'animation ; le style clair est plus contrasté (fond gris-bleu, cartes blanches, textes plus foncés, couleurs plus vives). Le style sombre et les calculs ne changent pas.");
                Bullets(col, "Version 0.166.0 : l'écran d'ouverture montre ce que fait DanCI (bâtiment qui se construit par niveau, bordereau qui se remplit, étapes Maquette › Métré › Prix › Devis › Planning 4D › Suivi). Un clic le passe toujours.");
                Bullets(col, "Version 0.167.0 : cadre « Météo du chantier » au tableau de bord : temps actuel, prévisions des 7 prochains jours et conseil travaux par jour (repères indicatifs à confirmer). Internet seulement sur clic « Météo en direct ».");
                Bullets(col, "Version 0.168.0 : onglet « Appel d'offres » (Prix & devis). Maître d'ouvrage : « Créer le dossier (DAO) » écrit le Word du dossier (avis, instructions, DPAO, CCAP, CCTP, BPU et DQE à prix vides, formulaires, pièces à fournir) et l'Excel BPU / DQE. Entreprise : « Créer l'offre chiffrée » écrit la lettre de soumission, le BPU et le DQE aux prix du BOQ et la trame du mémoire technique. Compte à rebours, pièces périmées et contrôles bloquants. Le cadre juridique reste « à compléter » tant qu'il n'est pas saisi.");
                Bullets(col, "Version 0.169.0 : écran d'ouverture affiné (aurore lumineuse au fond, lettres DanCI qui se rassemblent, reflet de lumière sur le mot, tracé du plan avant les étages, sortie en zoom doux). Un clic le passe toujours.");
                Bullets(col, "Version 0.170.0 : nouveaux effets à l'ouverture : rayons de lumière derrière l'emblème, points en orbite, sous-titre écrit lettre par lettre, grue à tour à côté du bâtiment, éclat de lumière à la fin du chargement.");
                Bullets(col, "Version 0.171.0 : sur le ruban Revit, onglet DanCI, quatre nouveaux panneaux (Maquette, Prix & devis, Planning 4D, Chantier) avec un bouton par onglet principal de la fenêtre et la même icône que dans le menu. Un clic ouvre la fenêtre directement sur l'onglet voulu.");
                Bullets(col, "Version 0.172.0 : bouton « BOQ descriptif » sur le ruban, dans le panneau « Maquette & métré ».");
                Bullets(col, "Version 0.173.0 : le grand bouton « Tableau de bord » est le premier du ruban DanCI, avec l'icône du menu de la fenêtre.");
                Bullets(col, "Version 0.174.0 : le grand bouton « Métré & BOQ » du ruban prend l'icône du BOQ du menu de la fenêtre (pastille verte).");
                Bullets(col, "Version 0.175.0 : nouvelle icône du bouton « Diagramme 3D » du ruban (barres en relief, pastille violette).");
                Bullets(col, "Version 0.176.0 : tous les boutons DanCI du ruban ont le même style d'icône (pictogramme blanc sur pastille de couleur), y compris Paramètres projet, Diagnostic métré, Autotest et À propos.");
                Bullets(col, "Version 0.177.0 : les exports (Excel / PDF, Devis Word, Devis illustré, Aperçu), le Studio 4D et l'export MS Project / P6 se lancent directement depuis le ruban. Si le BOQ n'est pas encore calculé, l'analyse est faite d'abord, puis l'action suit.");
                Bullets(col, "Version 0.178.0 : bouton « Nomenclatures BOQ » sur le ruban (panneau Exports). Il crée ou met à jour les deux nomenclatures DanCI dans le projet : cela modifie le modèle, Revit demande confirmation, annulable par Ctrl+Z.");
                Bullets(col, "Version 0.179.0 : bouton « Écrire les codes » sur le ruban (panneau Exports). Il écrit DanCI_BOQ_Code et DanCI_BOQ_Lot sur les éléments métrés : cela modifie le modèle, Revit demande confirmation, annulable par Ctrl+Z.");
                Bullets(col, "Version 0.180.0 : bouton « Guide illustré » sur le ruban (panneau Métré & BOQ). Il crée ce guide, illustré par les captures des onglets, sans modifier le modèle.");
                Bullets(col, "Version 0.181.0 : cadre Météo du tableau de bord redessiné : icônes dessinées, température en grand, cartes des 7 jours avec barre de température, jauge de pluie et étiquette du conseil travaux.");
                Bullets(col, "Version 0.182.0 : tous les cadres du tableau de bord prennent le style de la météo (pastilles, cartes, icônes dessinées). Seul l'affichage change.");
                Bullets(col, "0.183.0 : graphiques en direct au style épuré (valeurs en pastilles, légende Prévu / Réel) et page Réglages › Interface avec aperçu de chaque style et de chaque teinte ; le choix actif est coché.");
                Bullets(col, "0.184.0 : tous les onglets harmonisés avec le tableau de bord (titres, cartes, tableaux, cadres de groupe, boutons) ; affichage seulement.");
                Bullets(col, "0.185.0 : Studio 4D réorganisé : lecteur et indicateurs en haut, réglages libellés et options en pastilles en bas ; graphiques et Gantt au style épuré.");
                Bullets(col, "0.186.0 : panneau Diagramme au style épuré : modes en pastilles, une carte par ligne avec part en % et barre fine.");
                Bullets(col, "0.187.0 : fenêtre d'activation redessinée : une carte numérotée par étape, état de la licence bien visible ; même fonctionnement.");
                Bullets(col, "0.188.0 : les graphiques du tableau de bord suivent le niveau choisi (clic sur une barre de béton pour changer de niveau, bouton « Tout le bâtiment » pour revenir) ; zones de prix redessinées ; calculs inchangés.");
                Bullets(col, "0.189.0 : dans le tableau de bord, les chiffres roulent jusqu'à leur valeur et les jauges se remplissent à l'ouverture et à chaque changement de niveau ; calculs inchangés.");
                Bullets(col, "0.190.0 : bouton « Visite guidée » dans le tableau de bord : chaque niveau est présenté à tour de rôle avec sa phrase résumé, le bâtiment et les graphiques suivent ; calculs inchangés.");
                Bullets(col, "0.191.0 : tableau de bord au style futuriste « cockpit » (cadres à coins coupés, équerres lumineuses, halo néon des graphiques) ; calculs inchangés.");
                Bullets(col, "0.192.0 : tableau de bord encore plus futuriste (tous les panneaux en cadres cockpit, fond salle de contrôle, chiffres holographiques, faisceau de balayage des graphiques) ; calculs inchangés.");
                Bullets(col, "0.193.0 : tableau de bord sans quadrillage, avec aurores lumineuses, particules de lumière qui montent et allumage des cadres à l'ouverture de l'onglet (style futuriste seulement ; affichage seulement).");
                Bullets(col, "0.194.0 : écran d'ouverture réorganisé en une seule séquence : ligne d'horizon, cadre cockpit qui s'ouvre, emblème et nom DanCI, puis les six étapes qui s'allument dans l'ordre (un clic passe l'écran).");
                Bullets(col, "0.195.0 : PDF, Word et Excel au style futuriste : page de garde lumineuse sans quadrillage, bandeau sombre en tête des pages du devis, tableaux soulignés de cyan (habillage seulement, aucun montant ne change).");
                Bullets(col, "Version 0.196.0 : dans le tableau de bord, une lumière suit la souris, le bord des cadres s'éclaire près de la souris et une comète de lumière fait le tour des cadres. À l'ouverture, quatre équerres se verrouillent autour du cadre, un faisceau le balaie et les lettres clignotent en couleurs pendant le décodage. Affichage seulement : les calculs ne changent pas.");
                Bullets(col, "Version 0.197.0 : la page HTML de la maquette 3D devient futuriste et a un onglet « Tableau de bord » : totaux, articles, éléments 3D, prix saisis, part mesurée, répartition par lot, éléments par niveau et articles les plus importants. Un clic sur un lot, un niveau ou un article le montre dans la 3D. Les chiffres viennent du BOQ exporté.");
                Bullets(col, "Version 0.198.0 : l'onglet BOQ devient hyper futuriste, comme le tableau de bord : fond animé, cadres lumineux, chiffres en hologramme, en-têtes et lignes du tableau en néon, bandeaux de niveau et de lot lumineux. Affichage seulement : les calculs ne changent pas.");
                Bullets(col, "Version 0.199.0 : les cartes chiffres du tableau de bord suivent les matériaux de votre maquette : béton, armatures, coffrage, acier, assemblages, bois, maçonnerie, couverture, étanchéité, isolation. Un matériau absent de la maquette n'a pas de carte. Chaque carte montre aussi les noms des matériaux Revit.");
                Bullets(col, "Tableau de bord : les cartes matériaux couvrent toutes les disciplines présentes (structure, architecture, plomberie, électricité, CVC). Cliquez un bouton de discipline pour filtrer ; « Tout » les montre toutes. Les quantités ne changent pas.");
                Bullets(col, "Onglet BOQ : glissez la barre entre « Bordereau » et « Détail du métré » pour agrandir l'un ou l'autre ; les bords des colonnes se glissent aussi pour les élargir.");
                Bullets(col, "Style futuriste : le tableau de bord a un en-tête holographique et des titres de section animés. Paramètres › Interface › style classique pour un affichage sobre.");
                Bullets(col, "Style futuriste : tous les onglets ont le même habillage (cadres lumineux à la couleur de l'onglet, titres holographiques, tableaux néon).");
                Bullets(col, "Paramètres › Interface : thèmes complets en un clic, couleur d'accent, police de l'interface (aperçu immédiat, enregistré sur ce PC). Paramètres › Devis : toutes les devises du monde et un taux « 1 [devise] = [taux] [devise] » daté.");
                H2(col, "Plans et documents");
                P(col, "L'onglet « Plans et documents » (menu Chantier) tient le registre des plans, notes de calcul, fiches techniques, échantillons, méthodes et procès-verbaux envoyés pour visa, indice par indice. Tout est saisi par vous ; la maquette n'est jamais modifiée.");
                Steps(col,
                    "Écrivez la date d'envoi, puis cliquez « Nouveau document » : il reçoit un numéro (D001, D002…) et l'indice A, en attente de visa.",
                    "À droite, donnez son code (par exemple GO-PL-101), son titre, son type, son lot, son niveau, l'auteur et le viseur (bureau de contrôle, maître d'œuvre…).",
                    "Quand le visa arrive, choisissez VSO (bon pour exécution), VAO (bon avec observations), Refusé ou Pour information, indiquez qui a visé et la date, puis « Enregistrer le visa ». Les observations sont obligatoires pour VAO et Refusé.",
                    "Document corrigé et renvoyé : écrivez la date et l'objet, puis « Envoyer l'indice suivant » (A, B, C… puis AA après Z). L'historique garde chaque indice et son visa.",
                    "« Registre PDF + Excel » crée « <projet>_Registre_documents.pdf » (résumé, visas en retard, liste) et le classeur Excel (feuilles Documents et Indices) à côté du fichier projet.");
                Bullets(col,
                    "Délai de visa : écrivez le nombre de jours prévu au marché. Un indice en attente au-delà de ce délai est « EN RETARD ». Laissé vide, aucun retard n'est calculé.",
                    "Un nouvel indice n'est possible qu'après le visa du précédent et à une date qui n'est pas antérieure. « Supprimer le dernier indice » corrige une erreur de saisie.",
                    "Un document déjà visé ne peut pas être supprimé : son historique reste la trace des échanges.",
                    "Filtre « Afficher » : tous, en attente de visa, visas en retard, refusés, bons pour exécution (VSO ou VAO).",
                    "Le rapport de chantier reprend une partie « Plans et documents » : documents envoyés et visés sur la période, visas en retard, refus.",
                    "Tout est gardé dans « <projet>_DanCI_documents.json ».");
            };
            // 14 -----------------------------------------------------------------------------------------------
            yield return col =>
            {
                H1(col, N(), Chapters[14]);
                P(col, "Bouton Exporter Excel / PDF / Word (Aperçu… pour voir le PDF avant). Les fichiers sont créés dans le dossier du projet, puis le dossier s'ouvre. " +
                       "Le bouton « Devis Word », à côté (et dans l'aperçu), crée seulement le devis Word et l'ouvre aussitôt dans Word.");
                Table(col, new[] { "Fichier", "Contenu" },
                    new[] { "<projet>_BOQ.xlsx", "Classeur complet, formules actives (voir la liste des feuilles ci-dessous)." },
                    new[] { "<projet>_BOQ.pdf", "Devis signé : page de garde, BOQ, BPU, descriptif, temps unitaires, sous-détail, hypothèses à valider, récapitulatifs, signatures, code de vérification, Gantt, suivi et situation de travaux." },
                    new[] { "<projet>_Devis.docx", "Devis Word modifiable : page de garde, note de méthode, BOQ, BPU, hypothèses à valider, récapitulatifs, totaux et montant en lettres, conditions de l'offre, visas et signatures." },
                    new[] { "<projet>_Planning_MSProject.xml", "Planning pour MS Project et Primavera P6." },
                    new[] { "<projet>_PowerBI.xlsx", "Données pour Power BI : un tableau par feuille (lots, articles, niveaux, montants par niveau, éléments, pied de devis, anomalies). " +
                            "Power BI Desktop : Accueil > Obtenir les données > Classeur Excel, cochez les tableaux « T_ », puis Charger. La feuille « Lisez-moi » donne les liens entre tableaux." },
                    new[] { "<projet>_BOQ_3D.html", "Maquette 3D interactive : s'ouvre d'un double-clic dans Chrome ou Edge, sans Internet ni Revit (voir ci-dessous)." },
                    new[] { "CSV bruts", "Lignes du BOQ et métré élément par élément, pour d'autres outils." });
                H2(col, "La maquette 3D interactive");
                P(col, "À gauche, le bâtiment en 3D ; à droite, le BOQ. Clic gauche + glisser : tourner ; clic droit (ou Maj) + glisser : déplacer ; molette : zoom. " +
                       "Cliquez une ligne du BOQ (ou un lot) : ses éléments s'allument en orange, les autres passent en transparence (bouton « Transparence » pour les masquer). " +
                       "Cliquez un élément du bâtiment : sa fiche (catégorie, type, niveau, identifiant Revit) et ses lignes du BOQ s'affichent. La liste « Tous les niveaux » isole un niveau.");
                P(col, "Dans le classeur Excel, feuille BOQ, la colonne « Maquette 3D » porte un lien « Voir en 3D » sur chaque ligne dessinée : il ouvre la maquette sur cette ligne " +
                       "(et sur son niveau en BOQ par niveau). Gardez le fichier HTML dans le même dossier que le classeur. Selon la version d'Excel, le lien peut ouvrir la maquette " +
                       "sans aller sur la ligne : cherchez alors le n° de l'article dans la zone de recherche.");
                P(col, "La maquette est un support visuel : les quantités viennent du BOQ, jamais de cette vue. Les familles très détaillées sont montrées en volume simplifié, " +
                       "les pièces seulement quand on les sélectionne ; les forfaits et lignes estimées sans élément n'ont pas de lien.");
                H2(col, "Les feuilles du classeur Excel");
                Table(col, new[] { "Feuille", "Contenu" },
                    new[] { "Page de garde, Synthèse visuelle, Tableau interactif, Tableau de bord", "Présentation du devis et indicateurs ; le tableau interactif se pilote par niveau et par lot (listes déroulantes)." },
                    new[] { "BOQ, Récapitulatif", "Le bordereau et les totaux par lot (formules)." },
                    new[] { "Hypothèses à valider", "Tout ce qui est estimé, avec colonnes de visa (chapitre 15)." },
                    new[] { "Bordereau des prix (BPU), BOQ descriptif", "Prix unitaires et descriptions." },
                    new[] { "Temps unitaires, Sous-détail des prix", "Heures-homme et déboursé sec ; les cellules d'hypothèses sont modifiables, les formules se recalculent." },
                    new[] { "Matériaux, BOQ par niveau, Planning", "Approvisionnements, quantités par niveau, Gantt." },
                    new[] { "Détail du métré, Audit, Hypothèses, Exclus", "La traçabilité complète : chaque élément, chaque contrôle, chaque convention." });
                Bullets(col,
                    "Nomenclatures BOQ : le BOQ dans les nomenclatures du projet Revit (pour vos feuilles de plan).",
                    "Écrire les codes dans le modèle : code d'article et lot dans chaque élément, utile pour filtrer ou coloriser dans Revit.");
                Note(col, "Code de vérification", "Le PDF porte un code QR contenant l'émetteur, le projet, l'indice, la date, le montant TTC et l'empreinte du métré. Une nouvelle analyse du même modèle " +
                                                 "doit donner la même empreinte : tout écart signale un devis modifié ou une maquette changée.", Blue);
            };
            // 15 -----------------------------------------------------------------------------------------------
            yield return col =>
            {
                H1(col, N(), Chapters[15]);
                P(col, "Feuille « Hypothèses à valider » de l'Excel et page du PDF : tout ce que le devis estime, en un seul endroit, pour le maître d'ouvrage, le contrôleur ou votre direction.");
                Table(col, new[] { "Colonne", "Contenu" },
                    new[] { "Domaine", "Métré, Planning, Matériaux, Prix, Descriptif." },
                    new[] { "Hypothèse / Valeur retenue", "Par exemple : ratio d'armatures 100 kg/m³ ; rendement maçonnerie 10 m²/jour, équipe de 3." },
                    new[] { "Où elle intervient", "Les articles, éléments ou heures concernés." },
                    new[] { "Montant exposé", "Montant HT des articles qui dépendent de cette hypothèse." },
                    new[] { "Où la modifier", "Le fichier ou l'onglet à utiliser." },
                    new[] { "Statut", "À VALIDER, À RENSEIGNER (valeur manquante) ou Validé." },
                    new[] { "Visa / Commentaire (Excel)", "À remplir par la personne qui valide." });
                H2(col, "Note de méthode et recoupement avec Revit");
                P(col, "La première page du PDF (et la feuille « Note de méthode » de l'Excel) explique comment le devis a été établi : source des quantités, " +
                       "ce qui est mesuré, ce qui est estimé et selon quelles valeurs du projet (ratios, terrain naturel, profondeurs, dosage), conventions et lecture du document.");
                P(col, "La page « Recoupement avec Revit » compare les totaux du BOQ aux valeurs que Revit calcule lui-même : volumes de béton par famille (paramètre Volume), " +
                       "surface des murs (paramètre Surface), nombres de portes, fenêtres, poteaux, poutres, fondations et appareils sanitaires, longueur des canalisations. " +
                       "Chaque écart est « Conforme », « Écart expliqué » (par exemple une porte exclue ou non classée) ou « À vérifier ».");
                H2(col, "Contrôles de vraisemblance");
                P(col, "Feuille « Contrôles de vraisemblance » et page du PDF : les ratios du projet comparés aux fourchettes usuelles du bâtiment courant — armatures / béton " +
                       "(ensemble, fondations, poteaux, poutres, dalles, voiles), coffrage / béton, fouilles / béton des fondations, béton de propreté, bilan des terres " +
                       "(déblais, remblai, évacuation), part du montant mesurée, lignes sans prix, éléments non classés. Chaque contrôle est « Conforme », « À vérifier » " +
                       "ou « Information », avec ce qu'il faut regarder. Un ratio hors fourchette n'est pas une erreur : c'est le premier endroit à vérifier.");
                Steps(col,
                    "Exportez le dossier, ouvrez la feuille Hypothèses à valider.",
                    "Traitez d'abord les lignes À RENSEIGNER (prix manquants, taux horaire), puis celles au montant exposé le plus élevé.",
                    "Faites viser les hypothèses ; corrigez celles qui sont refusées (fichier indiqué), relancez l'analyse et exportez de nouveau.");
            };
            // 16 -----------------------------------------------------------------------------------------------
            yield return col =>
            {
                H1(col, N(), Chapters[16]);
                Table(col, new[] { "Sous-onglet", "Contenu" },
                    new[] { "Identité du projet", "Nom, numéro, lieu, indice, maître d'ouvrage, auteur, vérificateur, validité de l'offre, délais, conditions de paiement." },
                    new[] { "Modèles de devis", "Enregistrer un jeu de paramètres et l'appliquer à un autre projet." },
                    new[] { "Client / Notre entreprise", "Coordonnées, logo, RCCM, Id. Nat., NIF, banque : repris sur la page de garde et les signatures." },
                    new[] { "Devis : TVA, devise", "Devise, TVA, majorations, taux de change, quantités nettes ou brutes, présentation du BOQ, arrondis." },
                    new[] { "Prix unitaires", "Bibliothèque du projet et décomposition des prix." },
                    new[] { "Réglages du métré", "Chapitre 7." },
                    new[] { "Échéancier", "Planning financier des situations de travaux." },
                    new[] { "Page de garde", "Image, titre, mentions." },
                    new[] { "Interface", "Thème de la fenêtre : futuriste (sombre) ou classique (clair). En classique, tous les onglets passent en clair (bandeaux, cartes, en-têtes de niveau, textes) ; seuls le tableau de bord, le panneau Diagramme et le Studio 4D restent sombres." });
                P(col, "Cliquez sur Enregistrer les paramètres du projet : ils sont gardés dans le fichier du projet (à côté du fichier Revit) et repris à chaque ouverture. " +
                       "Revenir aux réglages de l'installation annule les réglages propres au projet.");
            };
            // 17 -----------------------------------------------------------------------------------------------
            yield return col =>
            {
                H1(col, N(), Chapters[17]);
                P(col, "Le dossier config de l'installation (À propos indique son emplacement) contient les règles communes à tous les projets. Fichiers texte (JSON), commentés en français. " +
                       "Revit fermé, ouvrez-les avec le Bloc-notes ; en cas d'erreur de saisie, l'extension le signale à l'ouverture et l'installateur garde une sauvegarde.");
                Table(col, new[] { "Fichier", "Contenu" },
                    new[] { "regles_mapping.json", "Le catalogue : lots, articles, descriptions, et les règles qui rattachent chaque élément à un article." },
                    new[] { "extraction.json", "Conventions de mesure : matériaux béton, déduction des ouvertures, coffrage, ratios d'armatures." },
                    new[] { "coefficients.json", "Coefficients de pertes et de foisonnement, avec leur statut « à valider »." },
                    new[] { "prix_unitaires.json", "Votre bibliothèque de prix (vide à la livraison)." },
                    new[] { "parametres_devis.json", "Devise, TVA, majorations et arrondis par défaut." },
                    new[] { "planning.json", "Rendements, effectifs, heures par jour, délais, jours fériés." },
                    new[] { "materiaux.json", "Dosages des bétons et mortiers, blocs au m², peinture : approvisionnements et sous-détail." },
                    new[] { "sous_detail.json", "Taux horaire, K, prix d'achat et compositions par défaut (vides à la livraison)." },
                    new[] { "profils_acier.json", "Poids des profilés métalliques." });
            };
            // 18 -----------------------------------------------------------------------------------------------
            yield return col =>
            {
                H1(col, N(), Chapters[18]);
                H2(col, "Assistance");
                Steps(col,
                    "Cliquez sur Autotest (onglet DanCI). En une minute, l'extension vérifie l'installation et votre projet.",
                    "Elle crée Documents\\DanCI\\BOQ\\DanCI-BOQ-support_<date>.zip. Envoyez ce fichier tel quel : il ne modifie pas votre projet.",
                    "Joignez une capture de la fenêtre ou du message d'erreur.");
                Table(col, new[] { "Problème", "Que faire" },
                    new[] { "L'onglet DanCI n'apparaît pas", "Relancez Installer.cmd Revit fermé ; au démarrage de Revit, choisissez « Toujours charger »." },
                    new[] { "« Ce paquet est pour Revit 20xx »", "Téléchargez le fichier ETAPE1 de votre version de Revit." },
                    new[] { "Le PDF ne se crée pas", "Composants PDF absents : ETAPE2 et ETAPE3 dans le même dossier que ETAPE1, puis Installer.cmd." },
                    new[] { "Quantités doublées", "Vérifiez la phase métrée et les liens cochés (deux instances d'un lien = deux bâtiments)." },
                    new[] { "Pièces sans finitions", "Placez des pièces fermées (Architecture > Pièce), puis relancez Analyser." },
                    new[] { "Béton non reconnu", "Donnez à l'élément un matériau dont le nom contient « béton » (ou de classe structurelle Béton) ; il sera dosé à 350 kg/m³." },
                    new[] { "Beaucoup de lignes À chiffrer", "Onglet BPU, « Seulement les lignes à chiffrer », ou Modèle Excel des prix." },
                    new[] { "Simulation 4D lente", "Lecture rapide cochée, vue 3D plus petite, vitesse « Normale » ; envoyez le rapport de simulation." },
                    new[] { "Environnement de chantier absent", "Case Environnement de chantier cochée ; lisez la ligne d'état du Studio et envoyez-en une capture." },
                    new[] { "Vidéo restée en AVI", "La conversion MP4 a échoué : la vidéo AVI se lit avec VLC ; envoyez le fichier d'Autotest." });
                H2(col, "Questions fréquentes");
                Bullets(col,
                    "L'extension modifie-t-elle ma maquette ? Non, sauf « Écrire les codes dans le modèle » et « Nomenclatures BOQ », après confirmation, annulables par Ctrl+Z.",
                    "Les prix sont-ils fournis ? Non : l'extension n'invente aucun prix. Saisissez-les, importez une bibliothèque ou calculez-les par le sous-détail.",
                    "Puis-je travailler à plusieurs ? Oui : les réglages du projet sont dans un fichier à côté du fichier Revit ; partagez-le avec le projet.",
                    "Les résultats sont-ils identiques entre Revit 2026 et 2027 ? Ils doivent l'être : l'empreinte du métré et la comparaison des CSV (onglet Validation) le vérifient.");
            };
        }

        /// <summary>Schema de l'organisation du BOQ en quatre niveaux.</summary>
        private static string HierarchySvg()
        {
            var levels = new[]
            {
                ("1  CORPS D'ÉTAT", "GROS ŒUVRE", "#0B1F3A", 10),
                ("2  LOT", "Lot 03 — Superstructure béton armé", Blue, 60),
                ("3  CATÉGORIE REVIT", "Poteaux  ·  Ossature  ·  Murs  ·  Coffrages  ·  Armatures", "#2E75B6", 110),
                ("4  TYPE REVIT", "Poteau béton : 30x30 — section 30 × 30 cm, hauteur 3,00 m, 12 u", "#5B9BD5", 160)
            };
            var sb = new System.Text.StringBuilder("<svg xmlns='http://www.w3.org/2000/svg' width='760' height='200' viewBox='0 0 760 200'>");
            for (int i = 0; i < levels.Length; i++)
            {
                var (title, example, color, x) = levels[i];
                double y = 8 + i * 47;
                sb.Append("<rect x='" + x + "' y='" + y + "' width='" + (740 - x) + "' height='38' rx='7' fill='" + color + "'/>");
                sb.Append("<text x='" + (x + 12) + "' y='" + (y + 16) + "' font-family='Lato' font-size='10' fill='#FFD8B0' font-weight='bold'>" + System.Security.SecurityElement.Escape(title) + "</text>");
                sb.Append("<text x='" + (x + 12) + "' y='" + (y + 31) + "' font-family='Lato' font-size='12' fill='white'>" + System.Security.SecurityElement.Escape(example) + "</text>");
                if (i > 0) sb.Append("<path d='M" + (x - 30) + " " + (y - 9) + " L" + (x - 30) + " " + (y + 19) + " L" + (x - 4) + " " + (y + 19) + "' stroke='" + Accent + "' stroke-width='2.5' fill='none'/>");
            }
            sb.Append("</svg>");
            return sb.ToString();
        }

        /// <summary>Schema du parcours type.</summary>
        private static string WorkflowSvg()
        {
            string[] steps = { "Analyser le modèle", "Saisir les prix", "Sous-détail", "Planning / Gantt", "Studio 4D", "Exporter" };
            var sb = new System.Text.StringBuilder("<svg xmlns='http://www.w3.org/2000/svg' width='760' height='120' viewBox='0 0 760 120'>");
            for (int i = 0; i < steps.Length; i++)
            {
                double x = 8 + i * 125;
                sb.Append("<rect x='" + x + "' y='30' width='108' height='56' rx='12' fill='" + (i == 0 ? Cyan : "#1B3A66") + "'/>");
                sb.Append("<text x='" + (x + 54) + "' y='52' text-anchor='middle' font-family='Lato' font-size='12' fill='white' font-weight='bold'>" + (i + 1) + "</text>");
                sb.Append("<text x='" + (x + 54) + "' y='72' text-anchor='middle' font-family='Lato' font-size='11' fill='white'>" + System.Security.SecurityElement.Escape(steps[i]) + "</text>");
                if (i < steps.Length - 1) sb.Append("<path d='M" + (x + 110) + " 58 L" + (x + 123) + " 58' stroke='" + Accent + "' stroke-width='3' marker-end='url(#a)'/>");
            }
            sb.Append("<defs><marker id='a' markerWidth='6' markerHeight='6' refX='3' refY='3' orient='auto'><path d='M0,0 L6,3 L0,6 z' fill='" + Accent + "'/></marker></defs>");
            sb.Append("<text x='380' y='112' text-anchor='middle' font-family='Lato' font-size='10' fill='#666'>Les hypothèses à valider accompagnent chaque étape</text></svg>");
            return sb.ToString();
        }
    }
}

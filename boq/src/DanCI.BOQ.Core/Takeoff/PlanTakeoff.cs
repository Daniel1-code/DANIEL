using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using DanCI.BOQ.Core.Configuration;
using DanCI.BOQ.Core.Model;
using DanCI.BOQ.Core.Pricing;

namespace DanCI.BOQ.Core.Takeoff
{
    /// <summary>Article proposé dans la page de métré (catalogue de l'installation, avec son prix s'il existe).</summary>
    public sealed class PlanArticle
    {
        [JsonPropertyName("code")] public string Code { get; set; }
        [JsonPropertyName("lot")] public string Lot { get; set; }
        [JsonPropertyName("lotNom")] public string LotName { get; set; }
        [JsonPropertyName("des")] public string Designation { get; set; }
        [JsonPropertyName("u")] public string Unit { get; set; }
        [JsonPropertyName("pu")] public decimal? UnitPrice { get; set; }
    }

    /// <summary>Polyligne d'un dessin DWG/DXF, en metres (x, y alternes).</summary>
    public sealed class PlanPolyline
    {
        [JsonPropertyName("l")] public int Layer { get; set; }
        [JsonPropertyName("c")] public bool Closed { get; set; }
        [JsonPropertyName("p")] public List<double> Points { get; set; } = new List<double>();

        public double Length()
        {
            double s = 0;
            int n = Points.Count / 2;
            for (int i = 1; i < n; i++) s += Dist(i - 1, i);
            if (Closed && n > 2) s += Dist(n - 1, 0);
            return s;
        }

        /// <summary>Surface (formule du lacet) : seulement pour une polyligne fermee.</summary>
        public double Area()
        {
            int n = Points.Count / 2;
            if (!Closed || n < 3) return 0;
            double a = 0;
            for (int i = 0; i < n; i++)
            {
                int j = (i + 1) % n;
                a += Points[2 * i] * Points[2 * j + 1] - Points[2 * j] * Points[2 * i + 1];
            }
            return Math.Abs(a) / 2;
        }

        private double Dist(int i, int j)
        {
            double dx = Points[2 * j] - Points[2 * i], dy = Points[2 * j + 1] - Points[2 * i + 1];
            return Math.Sqrt(dx * dx + dy * dy);
        }
    }

    /// <summary>Bloc (symbole) insere dans le dessin : porte, appareil, poteau...</summary>
    public sealed class PlanBlock
    {
        [JsonPropertyName("l")] public int Layer { get; set; }
        [JsonPropertyName("n")] public string Name { get; set; }
        [JsonPropertyName("x")] public double X { get; set; }
        [JsonPropertyName("y")] public double Y { get; set; }
    }

    /// <summary>Dessin DWG/DXF lu par Revit (import ou lien CAO), deja a l'echelle, en metres.</summary>
    public sealed class PlanDrawing
    {
        [JsonPropertyName("nom")] public string Name { get; set; }
        [JsonPropertyName("calques")] public List<string> Layers { get; set; } = new List<string>();
        [JsonPropertyName("polylignes")] public List<PlanPolyline> Polylines { get; set; } = new List<PlanPolyline>();
        [JsonPropertyName("blocs")] public List<PlanBlock> Blocks { get; set; } = new List<PlanBlock>();
        [JsonPropertyName("tronque")] public bool Truncated { get; set; }

        public int LayerIndex(string name)
        {
            name = string.IsNullOrWhiteSpace(name) ? "0" : name.Trim();
            int i = Layers.IndexOf(name);
            if (i >= 0) return i;
            Layers.Add(name);
            return Layers.Count - 1;
        }

        /// <summary>Totaux par calque : longueur de toutes les lignes, surface des contours fermes, nombre de blocs.</summary>
        public List<PlanLayerTotal> Totals() =>
            Layers.Select((n, i) => new PlanLayerTotal
            {
                Layer = n,
                LengthM = Polylines.Where(p => p.Layer == i).Sum(p => p.Length()),
                AreaM2 = Polylines.Where(p => p.Layer == i).Sum(p => p.Area()),
                ClosedShapes = Polylines.Count(p => p.Layer == i && p.Closed && p.Points.Count >= 6),
                Blocks = Blocks.Count(b => b.Layer == i)
            }).ToList();
    }

    public sealed class PlanLayerTotal
    {
        public string Layer { get; set; }
        public double LengthM { get; set; }
        public double AreaM2 { get; set; }
        public int ClosedShapes { get; set; }
        public int Blocks { get; set; }
    }

    /// <summary>Contenu injecte dans la page de metre (catalogue, devise, dessin DWG eventuel).</summary>
    public sealed class PlanTakeoffPackage
    {
        [JsonPropertyName("format")] public string Format { get; set; } = PlanTakeoff.PageFormat;
        [JsonPropertyName("v")] public int Version { get; set; } = 1;
        [JsonPropertyName("projet")] public string Project { get; set; }
        [JsonPropertyName("devise")] public string Currency { get; set; }
        [JsonPropertyName("logiciel")] public string Software { get; set; }
        [JsonPropertyName("prepareLe")] public string PreparedAt { get; set; }
        [JsonPropertyName("articles")] public List<PlanArticle> Articles { get; set; } = new List<PlanArticle>();
        [JsonPropertyName("dessin")] public PlanDrawing Drawing { get; set; }
    }

    /// <summary>Un ouvrage metre sur le plan, tel que renvoye par la page.</summary>
    public sealed class PlanTakeoffItem
    {
        [JsonPropertyName("code")] public string ArticleCode { get; set; }
        [JsonPropertyName("lot")] public string Lot { get; set; }
        [JsonPropertyName("des")] public string Designation { get; set; }
        [JsonPropertyName("u")] public string Unit { get; set; }
        [JsonPropertyName("q")] public decimal Quantity { get; set; }
        [JsonPropertyName("pu")] public decimal? UnitPrice { get; set; }
        [JsonPropertyName("detail")] public string Detail { get; set; }
    }

    /// <summary>Fichier renvoye par la page de metre (« Envoyer à DanCI »).</summary>
    public sealed class PlanTakeoffReturn
    {
        [JsonPropertyName("format")] public string Format { get; set; }
        [JsonPropertyName("v")] public int Version { get; set; }
        [JsonPropertyName("plan")] public string Plan { get; set; }
        [JsonPropertyName("projet")] public string Project { get; set; }
        [JsonPropertyName("date")] public string Date { get; set; }
        [JsonPropertyName("ouvrages")] public List<PlanTakeoffItem> Items { get; set; } = new List<PlanTakeoffItem>();
    }

    public sealed class PlanImportResult
    {
        public List<ManualLine> Lines { get; } = new List<ManualLine>();
        public List<string> Warnings { get; } = new List<string>();
        public string Plan { get; set; }
    }

    /// <summary>
    /// METRE SUR PLANS PDF OU DWG (0.237.0). Une page HTML autonome (sans internet) mesure longueurs,
    /// surfaces et nombres sur un plan PDF (apres calage de l'echelle) ou sur un dessin DWG lu par Revit
    /// (deja a l'echelle). Chaque ouvrage est rattache a un article du catalogue. Au retour, les ouvrages
    /// deviennent des lignes saisies du BOQ (onglet Forfaits), au prix de l'article.
    /// </summary>
    public static class PlanTakeoff
    {
        public const string PageFormat = "danci-metre-plan-page";
        public const string ReturnFormat = "danci-metre-plan";
        /// <summary>Debut de la justification des lignes importees : sert a remplacer un import precedent du meme plan.</summary>
        public const string JustificationPrefix = "Métré sur plan « ";
        public const int MaxVertices = 250000;

        private static readonly JsonSerializerOptions Json = new JsonSerializerOptions
        {
            DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
            PropertyNameCaseInsensitive = true
        };

        /// <summary>Catalogue des articles, avec le prix generique (sans critere de type) de chaque article.</summary>
        public static List<PlanArticle> Articles(BoqConfiguration configuration)
        {
            var list = new List<PlanArticle>();
            if (configuration?.Mapping == null) return list;
            var lots = (configuration.Mapping.Lots ?? new List<Lot>()).GroupBy(l => l.Code).ToDictionary(g => g.Key, g => g.First().Designation);
            var prices = (configuration.Prices?.Prices ?? new List<PriceEntry>()).Where(p => !p.IsTypeSpecific)
                .GroupBy(p => p.Code).ToDictionary(g => g.Key, g => g.First());
            foreach (Article a in configuration.Mapping.Articles ?? new List<Article>())
            {
                if (string.IsNullOrWhiteSpace(a.Code)) continue;
                prices.TryGetValue(a.Code, out PriceEntry pe);
                list.Add(new PlanArticle
                {
                    Code = a.Code, Lot = a.Lot, LotName = a.Lot != null && lots.TryGetValue(a.Lot, out string ln) ? ln : null,
                    Designation = a.Designation, Unit = a.Unit.Symbol(), UnitPrice = pe?.UnitPrice
                });
            }
            return list.OrderBy(x => x.Lot, StringComparer.Ordinal).ThenBy(x => x.Code, StringComparer.Ordinal).ToList();
        }

        public static PlanTakeoffPackage Package(BoqConfiguration configuration, string project, string currency, string software, PlanDrawing drawing = null) =>
            new PlanTakeoffPackage
            {
                Project = string.IsNullOrWhiteSpace(project) ? "Projet" : project,
                Currency = currency,
                Software = software,
                PreparedAt = DateTime.Now.ToString("yyyy-MM-dd HH:mm", CultureInfo.InvariantCulture),
                Articles = Articles(configuration),
                Drawing = drawing
            };

        public static string ToJson(object o) => JsonSerializer.Serialize(o, Json);

        /// <summary>Lit le fichier renvoye par la page ; null si ce n'est pas un metre sur plan de DanCI.</summary>
        public static PlanTakeoffReturn Read(string json, out string problem)
        {
            problem = null;
            PlanTakeoffReturn r;
            try { r = JsonSerializer.Deserialize<PlanTakeoffReturn>(json, Json); }
            catch (JsonException ex) { problem = "Fichier illisible : " + ex.Message; return null; }
            if (r == null || r.Format != ReturnFormat)
            {
                problem = "Ce fichier n'est pas un métré sur plan de DanCI (bouton « Envoyer à DanCI » de la page de métré).";
                return null;
            }
            return r;
        }

        /// <summary>
        /// Transforme les ouvrages en lignes saisies du BOQ : lot, designation et prix de l'article choisi,
        /// quantite mesuree, justification qui dit d'ou vient la quantite. Rien n'est invente : un ouvrage
        /// sans prix reste sans prix (« À CHIFFRER »).
        /// </summary>
        public static PlanImportResult ToManualLines(PlanTakeoffReturn r, IEnumerable<PlanArticle> catalog, Currency currency)
        {
            var result = new PlanImportResult { Plan = string.IsNullOrWhiteSpace(r?.Plan) ? "plan" : r.Plan.Trim() };
            if (r == null) return result;
            var byCode = (catalog ?? Enumerable.Empty<PlanArticle>()).Where(a => a.Code != null).GroupBy(a => a.Code).ToDictionary(g => g.Key, g => g.First());
            foreach (PlanTakeoffItem item in r.Items ?? new List<PlanTakeoffItem>())
            {
                if (item == null || item.Quantity <= 0m) continue;
                PlanArticle art = null;
                if (!string.IsNullOrWhiteSpace(item.ArticleCode) && !byCode.TryGetValue(item.ArticleCode, out art))
                    result.Warnings.Add("Article " + item.ArticleCode + " inconnu dans votre catalogue : « " + item.Designation + " » importé comme ouvrage libre.");
                string unitText = art?.Unit ?? item.Unit;
                if (!BoqUnits.TryParse(unitText, out BoqUnit unit))
                {
                    result.Warnings.Add("« " + item.Designation + " » : unité « " + unitText + " » inconnue, ouvrage ignoré.");
                    continue;
                }
                string lot = art?.Lot ?? (string.IsNullOrWhiteSpace(item.Lot) ? "00" : item.Lot.Trim());
                result.Lines.Add(new ManualLine
                {
                    Lot = lot,
                    Code = null,
                    Designation = (art?.Designation ?? item.Designation ?? "Ouvrage") + " (sur plan)",
                    Unit = unit,
                    Quantity = Math.Round(item.Quantity, 3, MidpointRounding.AwayFromZero),
                    UnitPrice = art?.UnitPrice ?? item.UnitPrice,
                    Currency = currency,
                    Justification = JustificationPrefix + result.Plan + " »" + (art != null ? ", article " + art.Code : string.Empty) +
                                    (string.IsNullOrWhiteSpace(item.Detail) ? string.Empty : " : " + item.Detail.Trim())
                });
            }
            return result;
        }

        /// <summary>Vrai si la ligne saisie vient d'un import precedent de ce plan (remplacee au nouvel import).</summary>
        public static bool FromPlan(ManualLine m, string plan) =>
            m?.Justification != null && m.Justification.StartsWith(JustificationPrefix + plan + " »", StringComparison.Ordinal);
    }

    /// <summary>Ecrit la page de metre : modele HTML embarque + pdf.js (Apache 2.0) + donnees du projet.</summary>
    public static class PlanTakeoffPage
    {
        private const string Marker = "/*__DANCI_DATA__*/null";

        public static string Build(PlanTakeoffPackage pkg)
        {
            string html = Resource("DanCI.BOQ.Core.metre_plan.html");
            if (!html.Contains(Marker)) throw new InvalidOperationException("Modèle de la page de métré invalide.");
            string data = PlanTakeoff.ToJson(pkg).Replace("</", "<\\/");
            html = html.Replace(Marker, data);
            html = html.Replace("__PDFJS_B64__", Convert.ToBase64String(Bytes("DanCI.BOQ.Core.pdfjs.pdf.min.js")));
            html = html.Replace("__PDFJS_WORKER_B64__", Convert.ToBase64String(Bytes("DanCI.BOQ.Core.pdfjs.pdf.worker.min.js")));
            return html;
        }

        public static void Write(PlanTakeoffPackage pkg, string path) => File.WriteAllText(path, Build(pkg), new UTF8Encoding(false));

        private static byte[] Bytes(string name)
        {
            using (Stream s = typeof(PlanTakeoffPage).Assembly.GetManifestResourceStream(name))
            {
                if (s == null) throw new InvalidOperationException("Ressource absente : " + name);
                using (var m = new MemoryStream()) { s.CopyTo(m); return m.ToArray(); }
            }
        }

        private static string Resource(string name) => Encoding.UTF8.GetString(Bytes(name));
    }
}

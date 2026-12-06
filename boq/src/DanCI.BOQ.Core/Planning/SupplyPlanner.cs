using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using DanCI.BOQ.Core.Configuration;
using DanCI.BOQ.Core.Model;

namespace DanCI.BOQ.Core.Planning
{
    /// <summary>Reglages d'approvisionnement d'un article du BOQ, saisis par l'utilisateur (0.135.0).</summary>
    public sealed class SupplyItem
    {
        [JsonPropertyName("code")] public string Code { get; set; }
        /// <summary>Delai de livraison (jours calendaires entre la commande et la livraison). Null : a saisir.</summary>
        [JsonPropertyName("delaiLivraisonJours")] public int? LeadDays { get; set; }
        /// <summary>Pertes / chutes en % ajoutees a la quantite du metre. Null : aucune.</summary>
        [JsonPropertyName("pertesPct")] public decimal? WastePercent { get; set; }
        [JsonPropertyName("fournisseur")] public string Supplier { get; set; }
    }

    /// <summary>Suivi d'une commande (un article sur une tache du planning).</summary>
    public sealed class SupplyOrder
    {
        [JsonPropertyName("cle")] public string Key { get; set; }
        [JsonPropertyName("commandeLe")] public DateTime? OrderedOn { get; set; }
        [JsonPropertyName("livreLe")] public DateTime? DeliveredOn { get; set; }
        [JsonPropertyName("note")] public string Note { get; set; }
    }

    /// <summary>Fichier « &lt;projet&gt;_DanCI_approvisionnements.json ».</summary>
    public sealed class SupplyBook
    {
        [JsonPropertyName("schemaVersion")] public int SchemaVersion { get; set; } = 1;
        /// <summary>Marge de securite : livraison voulue N jours calendaires avant le debut des travaux.</summary>
        [JsonPropertyName("margeJours")] public int SafetyDays { get; set; }
        [JsonPropertyName("articles")] public List<SupplyItem> Items { get; set; } = new List<SupplyItem>();
        [JsonPropertyName("commandes")] public List<SupplyOrder> Orders { get; set; } = new List<SupplyOrder>();

        public SupplyItem Item(string code) => Items?.FirstOrDefault(i => string.Equals(i.Code, code, StringComparison.Ordinal));

        public SupplyItem ItemOrNew(string code)
        {
            SupplyItem i = Item(code);
            if (i == null) Items.Add(i = new SupplyItem { Code = code });
            return i;
        }

        public SupplyOrder Order(string key) => Orders?.FirstOrDefault(o => string.Equals(o.Key, key, StringComparison.Ordinal));

        public SupplyOrder OrderOrNew(string key)
        {
            SupplyOrder o = Order(key);
            if (o == null) Orders.Add(o = new SupplyOrder { Key = key });
            return o;
        }
    }

    public static class SupplyBookStore
    {
        public const string Suffix = "_DanCI_approvisionnements.json";

        public static string PathFor(string projectFilePath)
        {
            string stem = Path.GetFileName(projectFilePath ?? "projet");
            if (stem.EndsWith(ProjectFile.Extension, StringComparison.OrdinalIgnoreCase)) stem = stem.Substring(0, stem.Length - ProjectFile.Extension.Length);
            return Path.Combine(Path.GetDirectoryName(projectFilePath ?? string.Empty) ?? string.Empty, stem + Suffix);
        }

        /// <summary>Absent : carnet vide. Illisible : null et un message.</summary>
        public static SupplyBook Load(string path, List<BoqIssue> issues)
        {
            if (string.IsNullOrEmpty(path) || !File.Exists(path)) return new SupplyBook();
            SupplyBook b = ConfigurationLoader.ReadText<SupplyBook>(File.ReadAllText(path), Path.GetFileName(path), issues);
            if (b != null)
            {
                b.Items = b.Items ?? new List<SupplyItem>();
                b.Orders = b.Orders ?? new List<SupplyOrder>();
            }
            return b;
        }

        public static void Save(string path, SupplyBook book)
        {
            if (book == null) throw new ArgumentNullException(nameof(book));
            Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(path)));
            string temp = path + ".tmp";
            File.WriteAllText(temp, JsonSerializer.Serialize(book, BoqJson.Options), new UTF8Encoding(false));
            if (File.Exists(path)) File.Replace(temp, path, null);
            else File.Move(temp, path);
        }
    }

    public enum SupplyStatus
    {
        /// <summary>Delai de livraison non saisi : date de commande inconnue.</summary>
        NoLeadTime,
        /// <summary>A commander plus tard.</summary>
        ToOrder,
        /// <summary>A commander dans les 7 jours.</summary>
        OrderSoon,
        /// <summary>Date de commande depassee et pas commande.</summary>
        Late,
        /// <summary>Commande, pas encore livre, dans les temps.</summary>
        Ordered,
        /// <summary>Commande, pas livre, et les travaux devaient commencer.</summary>
        DeliveryLate,
        Delivered
    }

    /// <summary>Un besoin d'approvisionnement : un article du BOQ pour une tache du planning.</summary>
    public sealed class SupplyLine
    {
        public string Key { get; set; }
        public string Code { get; set; }
        public string Designation { get; set; }
        public BoqUnit Unit { get; set; }
        public string Lot { get; set; }
        public string Level { get; set; }
        public string TaskId { get; set; }
        public string TaskName { get; set; }
        /// <summary>Quantite du metre (devis) pour cette tache.</summary>
        public decimal Quantity { get; set; }
        public decimal? WastePercent { get; set; }
        /// <summary>Quantite a commander = quantite × (1 + pertes).</summary>
        public decimal OrderQuantity { get; set; }
        /// <summary>Debut des travaux de l'article (sous-tache, sinon tache).</summary>
        public DateTime WorkStart { get; set; }
        /// <summary>Livraison voulue = debut des travaux − marge.</summary>
        public DateTime NeedDate { get; set; }
        public int? LeadDays { get; set; }
        /// <summary>Date de commande au plus tard = livraison voulue − delai de livraison.</summary>
        public DateTime? OrderBy { get; set; }
        public string Supplier { get; set; }
        public DateTime? OrderedOn { get; set; }
        public DateTime? DeliveredOn { get; set; }
        public string Note { get; set; }
        public SupplyStatus Status { get; set; }

        public string StatusText
        {
            get
            {
                switch (Status)
                {
                    case SupplyStatus.NoLeadTime: return "Délai à saisir";
                    case SupplyStatus.ToOrder: return "À commander";
                    case SupplyStatus.OrderSoon: return "À commander cette semaine";
                    case SupplyStatus.Late: return "EN RETARD de commande";
                    case SupplyStatus.Ordered: return "Commandé";
                    case SupplyStatus.DeliveryLate: return "Livraison EN RETARD";
                    default: return "Livré";
                }
            }
        }
    }

    /// <summary>Un article regroupe (toutes ses taches).</summary>
    public sealed class SupplyArticle
    {
        public string Code { get; set; }
        public string Designation { get; set; }
        public BoqUnit Unit { get; set; }
        public decimal Quantity { get; set; }
        public decimal OrderQuantity { get; set; }
        public int Deliveries { get; set; }
        public DateTime FirstNeed { get; set; }
        public DateTime? FirstOrderBy { get; set; }
        public int? LeadDays { get; set; }
        public decimal? WastePercent { get; set; }
        public string Supplier { get; set; }
    }

    public sealed class SupplyPlan
    {
        public List<SupplyLine> Lines { get; } = new List<SupplyLine>();
        public List<SupplyArticle> Articles { get; } = new List<SupplyArticle>();
        public List<string> Notes { get; } = new List<string>();
        public int Count(SupplyStatus s) => Lines.Count(l => l.Status == s);
        public int LateCount => Count(SupplyStatus.Late) + Count(SupplyStatus.DeliveryLate);
    }

    /// <summary>
    /// Approvisionnements (0.135.0) : pour chaque article du BOQ et chaque tache du planning, la quantite a commander
    /// (quantite du metre + pertes saisies) et la date de commande au plus tard (debut des travaux − marge − delai de
    /// livraison saisi). Lecture seule sur le planning et le devis. Aucun delai ni aucune perte n'est suppose.
    /// </summary>
    public static class SupplyPlanner
    {
        public const int SoonDays = 7;

        public static string KeyOf(string taskId, string code) => (taskId ?? string.Empty) + "|" + (code ?? string.Empty);

        public static SupplyPlan Build(WorkPlan plan, SupplyBook book, DateTime today)
        {
            var r = new SupplyPlan();
            book = book ?? new SupplyBook();
            today = today.Date;
            if (plan == null || plan.Tasks.Count == 0)
            {
                r.Notes.Add("Pas de planning : lancez l'analyse (les dates viennent de l'onglet Planning).");
                return r;
            }
            int safety = Math.Max(0, book.SafetyDays);
            foreach (PlanTask t in plan.Tasks.OrderBy(x => x.Start).ThenBy(x => x.Id, StringComparer.Ordinal))
            {
                foreach (var g in t.Needs.Where(n => n.Quantity > 0m && !string.IsNullOrEmpty(n.Code)).GroupBy(n => n.Code, StringComparer.Ordinal))
                {
                    PlanNeed n = g.First();
                    decimal qty = g.Sum(x => x.Quantity);
                    PlanSubTask sub = t.SubTasks.Where(s => s.Code == n.Code && s.Start != default(DateTime)).OrderBy(s => s.Start).FirstOrDefault();
                    DateTime start = (sub?.Start ?? t.Start).Date;
                    SupplyItem item = book.Item(n.Code);
                    string key = KeyOf(t.Id, n.Code);
                    SupplyOrder o = book.Order(key);
                    var l = new SupplyLine
                    {
                        Key = key, Code = n.Code, Designation = n.Designation, Unit = n.Unit, Lot = t.Lot, Level = t.Level, TaskId = t.Id, TaskName = t.Name,
                        Quantity = qty, WastePercent = item?.WastePercent,
                        OrderQuantity = Math.Round(qty * (1m + (item?.WastePercent ?? 0m) / 100m), 3),
                        WorkStart = start, NeedDate = start.AddDays(-safety), LeadDays = item?.LeadDays, Supplier = item?.Supplier,
                        OrderedOn = o?.OrderedOn, DeliveredOn = o?.DeliveredOn, Note = o?.Note
                    };
                    if (l.LeadDays.HasValue) l.OrderBy = l.NeedDate.AddDays(-Math.Max(0, l.LeadDays.Value));
                    l.Status = StatusOf(l, today);
                    r.Lines.Add(l);
                }
            }
            foreach (var g in r.Lines.GroupBy(l => l.Code, StringComparer.Ordinal).OrderBy(g => g.Min(l => l.NeedDate)).ThenBy(g => g.Key, StringComparer.Ordinal))
            {
                SupplyLine f = g.OrderBy(l => l.NeedDate).First();
                r.Articles.Add(new SupplyArticle
                {
                    Code = g.Key, Designation = f.Designation, Unit = f.Unit, Quantity = g.Sum(l => l.Quantity), OrderQuantity = g.Sum(l => l.OrderQuantity),
                    Deliveries = g.Count(), FirstNeed = f.NeedDate, FirstOrderBy = g.Where(l => l.OrderBy.HasValue).Select(l => l.OrderBy).Min(),
                    LeadDays = f.LeadDays, WastePercent = f.WastePercent, Supplier = f.Supplier
                });
            }
            r.Lines.Sort((a, b) =>
            {
                int c = (a.OrderBy ?? a.NeedDate).CompareTo(b.OrderBy ?? b.NeedDate);
                return c != 0 ? c : string.CompareOrdinal(a.Key, b.Key);
            });
            int noLead = r.Articles.Count(a => !a.LeadDays.HasValue);
            r.Notes.Add("Quantités = métré du devis réparti par niveau et par tâche du planning" +
                        (r.Articles.Any(a => a.WastePercent.HasValue) ? ", plus les pertes saisies par article." : " (aucune perte ajoutée tant que vous n'en saisissez pas)."));
            r.Notes.Add("Date de commande au plus tard = début des travaux de l'article" + (safety > 0 ? " − marge de " + safety + " j" : string.Empty) +
                        " − délai de livraison (jours calendaires).");
            if (noLead > 0)
                r.Notes.Add(noLead + " article(s) sans délai de livraison : leur date de commande n'est pas calculée (« Délai à saisir »).");
            r.Notes.Add("Ce sont des articles du devis (ouvrages), pas une liste de matériaux élémentaires : adaptez l'unité de commande avec votre fournisseur.");
            r.Notes.Add("Les dates suivent le planning : si le planning change, les dates de commande changent.");
            return r;
        }

        public static SupplyStatus StatusOf(SupplyLine l, DateTime today)
        {
            if (l.DeliveredOn.HasValue) return SupplyStatus.Delivered;
            if (l.OrderedOn.HasValue) return today > l.NeedDate ? SupplyStatus.DeliveryLate : SupplyStatus.Ordered;
            if (!l.OrderBy.HasValue) return today > l.NeedDate ? SupplyStatus.Late : SupplyStatus.NoLeadTime;
            if (today > l.OrderBy.Value) return SupplyStatus.Late;
            if ((l.OrderBy.Value - today).TotalDays <= SoonDays) return SupplyStatus.OrderSoon;
            return SupplyStatus.ToOrder;
        }
    }

    /// <summary>Demande d'export Excel des approvisionnements.</summary>
    public sealed class SupplyExportRequest
    {
        public string ProjectFilePath { get; set; }
        public string ProjectTitle { get; set; }
        public DateTime Today { get; set; }
        public SupplyPlan Plan { get; set; }

        public string FileStem
        {
            get
            {
                string stem = Path.GetFileName(ProjectFilePath ?? "projet");
                if (stem.EndsWith(ProjectFile.Extension, StringComparison.OrdinalIgnoreCase)) stem = stem.Substring(0, stem.Length - ProjectFile.Extension.Length);
                return stem + "_Approvisionnements";
            }
        }
    }
}

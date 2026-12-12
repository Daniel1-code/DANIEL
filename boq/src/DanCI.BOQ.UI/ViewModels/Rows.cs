using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using DanCI.BOQ.Core.Audit;
using DanCI.BOQ.Core.Model;

namespace DanCI.BOQ.UI.ViewModels
{
    /// <summary>Ligne du BOQ affichee (lecture seule).</summary>
    public sealed class LineRow
    {
        public LineRow(BoqLotResult lot, BoqLine line, string currency)
        {
            Line = line;
            var fr = CultureInfo.GetCultureInfo("fr-FR");
            LotHeader = "LOT " + lot.Code + " – " + lot.Designation + "   |   " + lot.Total.ToString("N2", fr) + " " + currency +
                        (lot.IsComplete ? string.Empty : "   (incomplet : lignes sans prix)");
            TradeHeader = (lot.Trade ?? Trades.Of(lot.Code)).ToUpperInvariant();
            GroupHeader = string.IsNullOrWhiteSpace(line.Group) ? "Autres ouvrages" : line.Group;
            Contributions = line.Contributions.Select(c => new ContributionRow(c)).ToList();
        }

        public BoqLine Line { get; }
        /// <summary>Corps d'etat (GROS ŒUVRE, SECOND ŒUVRE…) : 1er niveau de regroupement.</summary>
        public string TradeHeader { get; }
        /// <summary>Categorie Revit ou nature du travail : 3e niveau de regroupement, sous le lot.</summary>
        public string GroupHeader { get; }
        public string LotHeader { get; }
        public string Code => Line.Code;
        public string Designation => Line.DesignationWithDerived;
        public string Unit => Line.Unit.Symbol();
        public decimal NetQuantity => Line.NetQuantity;
        public decimal CoefficientFactor => Line.CoefficientFactor;
        public string Coefficients => Line.Coefficients.Count == 0 ? string.Empty : string.Join(" · ", Line.Coefficients.Select(c => c.Code));
        public decimal Quantity => Line.Quantity;
        public decimal? UnitPrice => Line.UnitPrice;
        public decimal? Amount => Line.Amount;
        public string Status => Line.Reliability.Label();
        public string StatusColor => DanCI.BOQ.Core.Dashboard.Palette.ForReliability(Line.Reliability);
        public int ElementCount => Line.Contributions.Count;
        public string Assumptions => string.Join(" / ", Line.Assumptions);
        public bool IsUnclassified => Line.IsUnclassified;
        public bool HasNoPrice => !Line.Amount.HasValue;
        public IReadOnlyList<ContributionRow> Contributions { get; }
        public IReadOnlyCollection<ElementRef> ElementRefs => Line.ElementRefs;
    }

    /// <summary>Contribution d'un element a la ligne selectionnee (detail du metre).</summary>
    /// <summary>Ligne du BOQ par NIVEAU (onglet BOQ, presentation par niveau) : un article sur un niveau.</summary>
    public sealed class LevelBoqRow
    {
        public LevelBoqRow(string levelHeader, DanCI.BOQ.Core.Engine.LevelLot lot, DanCI.BOQ.Core.Engine.LevelArticle a, string currency)
        {
            A = a;
            var fr = CultureInfo.GetCultureInfo("fr-FR");
            LevelHeader = levelHeader;
            LotHeader = (lot.Trade ?? Trades.Of(lot.Code)).ToUpperInvariant() + "  ›  Lot " + lot.Code + " – " + lot.Designation + "   |   " +
                        lot.Total.ToString("N2", fr) + " " + currency + (lot.IsComplete ? string.Empty : "   (incomplet)");
            GroupHeader = string.IsNullOrWhiteSpace(a.Line.Group) ? "Autres ouvrages" : a.Line.Group;
            var mine = new HashSet<ElementQuantity>(a.Elements);
            Contributions = a.Line.Contributions.Where(c => mine.Contains(c.Element)).Select(c => new ContributionRow(c)).ToList();
        }

        public DanCI.BOQ.Core.Engine.LevelArticle A { get; }
        public string LevelHeader { get; }
        public string LotHeader { get; }
        public string GroupHeader { get; }
        public string Code => A.Code;
        public string Designation => A.Line.DesignationWithDerived + (A.Share < 1m ? "  [" + (A.Share * 100m).ToString("0.#", CultureInfo.GetCultureInfo("fr-FR")) + " % de l'article]" : string.Empty);
        public string Unit => A.Unit.Symbol();
        public decimal NetQuantity => A.NetQuantity;
        public decimal Quantity => A.Quantity;
        public decimal? UnitPrice => A.UnitPrice;
        public decimal? Amount => A.Amount;
        public string Status => A.Reliability.Label();
        public string StatusColor => DanCI.BOQ.Core.Dashboard.Palette.ForReliability(A.Reliability);
        public int ElementCount => A.ElementCount;
        public bool IsUnclassified => A.Line.IsUnclassified;
        public IReadOnlyList<ContributionRow> Contributions { get; }
        public IReadOnlyCollection<ElementRef> ElementRefs => A.Elements.Select(ElementRef.Of).Distinct().ToList();
    }

    public sealed class ContributionRow
    {
        public ContributionRow(LineContribution c)
        {
            Q = c.Element;
            RuleId = c.RuleId;
        }

        public ElementQuantity Q { get; }
        public string RuleId { get; }
        public long ElementId => Q.ElementId;
        public ElementRef Ref => ElementRef.Of(Q);
        public string Source => string.IsNullOrEmpty(Q.SourceDocument) ? string.Empty : Q.SourceDocument;
        public string Category => Q.CategoryLabel ?? Q.Category;
        public string TypeName => Q.TypeName;
        public string Material => Q.Material;
        public string Level => Q.Level;
        public double Value => Q.Value;
        public string Unit => Q.Unit.Symbol();
        public string Method => Q.MethodDescription;
        public string Status => Q.Reliability.Label();
        public string StatusColor => DanCI.BOQ.Core.Dashboard.Palette.ForReliability(Q.Reliability);
        public string Assumption => Q.Assumption;
    }

    /// <summary>Constat d'audit affiche, avec ses elements a selectionner.</summary>
    public sealed class FindingRow
    {
        public FindingRow(AuditFinding f)
        {
            Finding = f;
        }

        public AuditFinding Finding { get; }
        public string SectionTitle => ((int)Finding.Section) + ". " + AuditReport.Title(Finding.Section);
        public string Severity => Finding.Severity == IssueSeverity.Error ? "❌ Erreur" : Finding.Severity == IssueSeverity.Warning ? "⚠️ Avertissement" : "ℹ️ Info";
        public string SeverityColor => DanCI.BOQ.Core.Dashboard.Palette.ForSeverity(Finding.Severity);
        public string Code => Finding.Code;
        public string Message => Finding.Message;
        public int ElementCount => Finding.ElementIds.Count;
        public bool CanSelect => Finding.ElementIds.Count > 0;
        public IReadOnlyCollection<ElementRef> ElementRefs => Finding.ElementRefs;
    }

    public sealed class ExcludedRow
    {
        public ExcludedRow(ExcludedQuantity x)
        {
            X = x;
        }

        public ExcludedQuantity X { get; }
        public long ElementId => X.Element.ElementId;
        public ElementRef Ref => ElementRef.Of(X.Element);
        public string Category => X.Element.CategoryLabel ?? X.Element.Category;
        public string TypeName => X.Element.TypeName;
        public string Kind => X.Element.Kind;
        public string Value => X.Element.Value.ToString("0.###", CultureInfo.GetCultureInfo("fr-FR")) + " " + X.Element.Unit.Symbol();
        public string Reason => X.Reason + (X.RuleId != null ? " (règle " + X.RuleId + ")" : string.Empty);
    }

    /// <summary>Recapitulatif d'un materiau dans une fonction de couche (onglet Couches).</summary>
    public sealed class LayerGroupRow
    {
        private static readonly CultureInfo Fr = CultureInfo.GetCultureInfo("fr-FR");

        public LayerGroupRow(DanCI.BOQ.Core.Extraction.LayerSummaryRow row)
        {
            Row = row;
        }

        public DanCI.BOQ.Core.Extraction.LayerSummaryRow Row { get; }
        public string Function => Row.Function;
        public string Material => Row.Material;
        public string Categories => Row.Categories;
        public string Thicknesses => Row.Thicknesses;
        public double Area => Row.AreaM2;
        public double Volume => Row.VolumeM3;
        public int Elements => Row.ElementCount;
        public string Status => Row.Reliability.Label();
        public string StatusColor => Row.Reliability == Reliability.Measured ? "#FF21E6A1" : "#FFFFC233";
        public IReadOnlyCollection<ElementRef> Refs => Row.Items.Select(ElementRef.Of).Distinct().ToList();
    }

    /// <summary>Une couche d'un element (detail de l'onglet Couches).</summary>
    public sealed class LayerItemRow
    {
        public LayerItemRow(ElementQuantity q)
        {
            Q = q;
        }

        public ElementQuantity Q { get; }
        public long ElementId => Q.ElementId;
        public ElementRef Ref => ElementRef.Of(Q);
        public string Source => string.IsNullOrEmpty(Q.SourceDocument) ? string.Empty : Q.SourceDocument;
        public string Category => DanCI.BOQ.Core.Extraction.LayerSummary.CategoryLabel(Q.Category);
        public string TypeName => Q.TypeName;
        public string Level => Q.Level;
        public string Layer => Get(DanCI.BOQ.Core.Extraction.LayerSummary.Index);
        public double Thickness => Num(Get(DanCI.BOQ.Core.Extraction.LayerSummary.Thickness));
        public double Area => Num(Get(DanCI.BOQ.Core.Extraction.LayerSummary.Area));
        public double Volume => Q.Value;
        public string Status => Q.Reliability.Label();
        public string StatusColor => Q.Reliability == Reliability.Measured ? "#FF21E6A1" : "#FFFFC233";
        public string Method => Q.MethodDescription + (string.IsNullOrEmpty(Q.Assumption) ? string.Empty : " — " + Q.Assumption);

        private string Get(string key) => Q.Parameters != null && Q.Parameters.TryGetValue(key, out string v) ? v : string.Empty;

        private static double Num(string s) =>
            double.TryParse(s, NumberStyles.Float, CultureInfo.InvariantCulture, out double d) ? d : 0;
    }

    /// <summary>Un niveau dans la liste de l'onglet « Par niveau ».</summary>
    public sealed class LevelBlockRow
    {
        private static readonly CultureInfo Fr = CultureInfo.GetCultureInfo("fr-FR");
        private readonly string currency;

        public LevelBlockRow(DanCI.BOQ.Core.Engine.LevelBlock block, string currency)
        {
            Block = block;
            this.currency = currency;
        }

        public DanCI.BOQ.Core.Engine.LevelBlock Block { get; }
        public string Name => Block.Level;
        public string TotalText => Block.Total.ToString("N2", Fr) + " " + currency + (Block.IsComplete ? string.Empty : " *");
        public int Elements => Block.ElementCount;
        public string Detail => Block.Lots.Count + " lot(s) · " + Block.ArticleCount + " article(s) · " + Block.ElementCount + " élément(s)";
        public string Lots => string.Join("  ", Block.Lots.Select(l => l.Code));
        public string Summary => "NIVEAU « " + Block.Level + " » — " + Detail + " — " + TotalText.Replace(" *", string.Empty) + " HT" +
                                 (Block.IsComplete ? string.Empty : " (incomplet : lignes sans prix, montant minorant)");
        public IReadOnlyCollection<ElementRef> Refs => Block.Lots.SelectMany(l => l.Articles).SelectMany(a => a.Elements).Select(ElementRef.Of).Distinct().ToList();
    }

    /// <summary>Un article du BOQ sur un niveau.</summary>
    public sealed class LevelArticleRow
    {
        private readonly string currency;

        public LevelArticleRow(DanCI.BOQ.Core.Engine.LevelLot lot, DanCI.BOQ.Core.Engine.LevelArticle a, string currency)
        {
            Lot = lot;
            A = a;
            this.currency = currency;
        }

        public DanCI.BOQ.Core.Engine.LevelLot Lot { get; }
        public DanCI.BOQ.Core.Engine.LevelArticle A { get; }
        public string LotHeader => "LOT " + Lot.Code + " – " + Lot.Designation + "  |  " + Lot.Total.ToString("N2", CultureInfo.GetCultureInfo("fr-FR")) + " " + currency +
                                   (Lot.IsComplete ? string.Empty : "  (incomplet)");
        public string Code => A.Code;
        public string Designation => A.Designation;
        public string Unit => A.Unit.Symbol();
        public decimal NetQuantity => A.NetQuantity;
        public decimal Quantity => A.Quantity;
        public decimal? UnitPrice => A.UnitPrice;
        public decimal? Amount => A.Amount;
        public int ElementCount => A.ElementCount;
        public string Status => A.Reliability.Label();
        public string StatusColor => A.Reliability == Reliability.Measured ? "#FF21E6A1" : A.Reliability == Reliability.Manual ? "#FFB388FF" : "#FFFFC233";
        public IReadOnlyCollection<ElementRef> Refs => A.Elements.Select(ElementRef.Of).Distinct().ToList();
    }

    /// <summary>Un materiau de l'inventaire (tous les elements modelises qui le portent).</summary>
    public sealed class InventoryGroupRow
    {
        public InventoryGroupRow(DanCI.BOQ.Core.Extraction.MaterialInventoryRow row)
        {
            Row = row;
        }

        public DanCI.BOQ.Core.Extraction.MaterialInventoryRow Row { get; }
        public string Material => Row.Material;
        public string Categories => Row.Categories;
        public string Levels => Row.Levels;
        public double Area => Row.AreaM2;
        public double Volume => Row.VolumeM3;
        public int Elements => Row.ElementCount;
        public string Flag => Row.IsGeneric ? "⚠ générique" : string.Empty;
        public string StatusColor => Row.IsGeneric ? "#FFFFC233" : "#FF21E6A1";
        public string Status => Row.IsGeneric ? "⚠ à préciser" : "✅ défini";
        public IReadOnlyCollection<ElementRef> Refs => Row.Items.Select(ElementRef.Of).Distinct().ToList();
    }

    /// <summary>Un element dans l'inventaire (un materiau d'un element).</summary>
    public sealed class InventoryItemRow
    {
        public InventoryItemRow(ElementQuantity q)
        {
            Q = q;
        }

        public ElementQuantity Q { get; }
        public long ElementId => Q.ElementId;
        public ElementRef Ref => ElementRef.Of(Q);
        public string Source => Q.SourceDocument ?? string.Empty;
        public string Category => DanCI.BOQ.Core.Extraction.MaterialInventory.CategoryLabel(Q);
        public string Family => Q.Family;
        public string TypeName => Q.TypeName;
        public string Level => Q.Level;
        public double Area => Q.Parameters != null && Q.Parameters.TryGetValue(DanCI.BOQ.Core.Extraction.MaterialInventory.Area, out string v) &&
                              double.TryParse(v, NumberStyles.Float, CultureInfo.InvariantCulture, out double d) ? d : 0;
        public double Volume => Q.Value;
        public string Method => Q.MethodDescription;
    }

    /// <summary>Un element generique a verifier.</summary>
    public sealed class GenericRow
    {
        public GenericRow(DanCI.BOQ.Core.Extraction.GenericFinding f)
        {
            F = f;
        }

        public DanCI.BOQ.Core.Extraction.GenericFinding F { get; }
        public long ElementId => F.Element.ElementId;
        public ElementRef Ref => ElementRef.Of(F.Element);
        public string Source => F.Element.SourceDocument ?? string.Empty;
        public string Category => DanCI.BOQ.Core.Extraction.MaterialInventory.CategoryLabel(F.Element);
        public string Family => F.Element.Family;
        public string TypeName => F.Element.TypeName;
        public string Material => F.Element.Material;
        public string Level => F.Element.Level;
        public string Problem
        {
            get
            {
                switch (F.Code)
                {
                    case "MODELE_GENERIQUE": return "Modèle générique";
                    case "TYPE_GENERIQUE": return "Type / famille générique";
                    case "SANS_MATERIAU": return "Aucun matériau";
                    case "MATERIAU_PAR_CATEGORIE": return "Matériau « par catégorie »";
                    default: return "Matériau générique";
                }
            }
        }
        public string Reason => F.Reason;
    }

    /// <summary>Un element d'un niveau (navigateur element par element).</summary>
    public sealed class LevelElementRow
    {
        private static readonly CultureInfo Fr = CultureInfo.GetCultureInfo("fr-FR");

        public LevelElementRow(DanCI.BOQ.Core.Engine.LevelElement e, int position)
        {
            E = e;
            Position = position;
        }

        public DanCI.BOQ.Core.Engine.LevelElement E { get; }
        public int Position { get; }
        public ElementRef Ref => E.Ref;
        public long ElementId => E.Ref.ElementId;
        public string Source => E.Sample.SourceDocument ?? string.Empty;
        /// <summary>Corps d'etat : « Gros œuvre », « Second œuvre », « Gros œuvre + Second œuvre » (mur et son enduit), « Hors BOQ ».</summary>
        public string Trade => E.Trades.Count <= 1 ? E.Trade : string.Join(" + ", E.Trades.OrderBy(Trades.Order));
        public string Category => DanCI.BOQ.Core.Extraction.MaterialInventory.CategoryLabel(E.Sample);
        public string Family => E.Sample.Family;
        public string TypeName => E.Sample.TypeName;
        public string Articles => E.InBoq ? string.Join(", ", E.Articles) : "— (hors BOQ)";
        public string Quantities => string.Join("  ·  ", E.Quantities.Select(q => q.Value.ToString(q.Unit == BoqUnit.Kilogram || q.Unit == BoqUnit.Each ? "N0" : "N3", Fr) + " " + q.Unit.Symbol()));
        public string Materials => string.Join(", ", E.Materials);
        public string Status => E.InBoq ? E.Reliability.Label() : "inventaire";
        public string StatusColor => !E.InBoq ? "#FF8AA4C8" : E.Reliability == Reliability.Measured ? "#FF21E6A1" : E.Reliability == Reliability.Manual ? "#FFB388FF" : "#FFFFC233";
        public string Label => Category + " « " + TypeName + " » (" + ElementId + ")";
    }

    /// <summary>Ligne du Gantt de la fenetre (en-tete de niveau ou tache), geometrie deja calculee.</summary>
    public sealed class GanttRowView : DanCI.BOQ.UI.Mvvm.ObservableObject
    {
        /// <summary>Appele quand l'utilisateur saisit une duree (null ou vide = duree calculee).</summary>
        public Action<GanttRowView, string> DurationChanged { get; set; }
        private string durationInput;

        /// <summary>Duree saisie dans la colonne « Durée » (jours ouvres).</summary>
        public string DurationInput
        {
            get => durationInput;
            set
            {
                if (value == durationInput) return;
                durationInput = value;
                DurationChanged?.Invoke(this, value);
            }
        }

        public bool IsImposed { get; set; }
        public string DelayText { get; set; }

        /// <summary>Appeles quand l'utilisateur saisit une date de debut / de fin (vide = date calculee).</summary>
        public Action<GanttRowView, string> StartChanged { get; set; }
        public Action<GanttRowView, string> FinishChanged { get; set; }
        private string startInput, finishInput;

        public string StartInput
        {
            get => startInput;
            set
            {
                if (value == startInput) return;
                startInput = value;
                StartChanged?.Invoke(this, value);
            }
        }

        public string FinishInput
        {
            get => finishInput;
            set
            {
                if (value == finishInput) return;
                finishInput = value;
                FinishChanged?.Invoke(this, value);
            }
        }

        public bool IsStartImposed { get; set; }
        public bool IsFinishImposed { get; set; }
        public bool HasConflict { get; set; }
        public System.Windows.FontWeight StartWeight => IsStartImposed ? System.Windows.FontWeights.Bold : System.Windows.FontWeights.Normal;
        public System.Windows.FontWeight FinishWeight => IsFinishImposed ? System.Windows.FontWeights.Bold : System.Windows.FontWeights.Normal;

        /// <summary>Appele quand l'utilisateur saisit un avancement reel (%).</summary>
        public Action<GanttRowView, string> ProgressChanged { get; set; }
        private string progressInput;

        public string ProgressInput
        {
            get => progressInput;
            set
            {
                if (value == progressInput) return;
                progressInput = value;
                ProgressChanged?.Invoke(this, value);
            }
        }

        /// <summary>Partie realisee de la barre (avancement reel saisi).</summary>
        public double ProgressWidth { get; set; }
        public bool HasBaseline { get; set; }
        public double BaselineLeft { get; set; }
        public double BaselineWidth { get; set; }
        public string SlipText { get; set; }
        public double SlipLeft => BarLeft + BarWidth + 4;
        private bool isLate;

        /// <summary>En retard a la date du curseur (reel saisi &lt; prevu).</summary>
        public bool IsLate
        {
            get => isLate;
            set => Set(ref isLate, value);
        }
        private bool isRunning, isDone;
        /// <summary>Etat a la date du curseur (simulation 4D).</summary>
        public bool IsRunning { get => isRunning; set { if (Set(ref isRunning, value)) Raise(nameof(StateIcon)); } }
        public bool IsDone { get => isDone; set { if (Set(ref isDone, value)) Raise(nameof(StateIcon)); } }
        public string StateIcon => isRunning ? "▶" : isDone ? "✓" : "·";
        public bool IsHeader { get; set; }
        /// <summary>Sous-tache (ouvrage) : ligne en retrait, non modifiable, sous sa tache.</summary>
        public bool IsSubTask { get; set; }
        public bool IsTask => !IsHeader && !IsSubTask;
        /// <summary>Elements Revit de la sous-tache (clic : selection dans Revit).</summary>
        public System.Collections.Generic.List<DanCI.BOQ.Core.Model.ElementRef> SubElements { get; set; }
        public string Title { get; set; }
        public string Duration { get; set; }
        public string Start { get; set; }
        public string Finish { get; set; }
        public string Float { get; set; }
        public double BarLeft { get; set; }
        public double BarWidth { get; set; }
        public string Color { get; set; }
        public bool IsCritical { get; set; }
        public string TitleColor => IsCritical ? "#FFFF4D6D" : null;
        public string Tooltip { get; set; }
        public DanCI.BOQ.Core.Planning.PlanTask Task { get; set; }
    }

    /// <summary>Un mois du plan de tresorerie (barre du mois + courbe en S).</summary>
    public sealed class CashMonthRow
    {
        public string Month { get; set; }
        public string Amount { get; set; }
        public string Cumulative { get; set; }
        public string Share { get; set; }
        public double BarHeight { get; set; }
    }

    /// <summary>Equipes d'un lot (editeur du Gantt).</summary>
    public sealed class CrewRow
    {
        public Action<CrewRow, int> Changed { get; set; }
        public string Lot { get; set; }
        public string Label { get; set; }
        public string Color { get; set; }
        private int crews;

        public int Crews
        {
            get => crews;
            set
            {
                if (value == crews || value < 1) return;
                crews = value;
                Changed?.Invoke(this, value);
            }
        }

        public void Init(int value) => crews = value;
        public static int[] Choices { get; } = { 1, 2, 3, 4, 5, 6, 8, 10 };
    }

    /// <summary>Lien de precedence du Gantt (fin de la tache precedente -> debut de la suivante).</summary>
    public sealed class GanttLinkView : DanCI.BOQ.UI.Mvvm.ObservableObject
    {
        public string FromId { get; set; }
        public string ToId { get; set; }
        private bool isActive, isDone;
        /// <summary>Lien « traverse » a la date du curseur (une des deux taches en cours) : trait anime.</summary>
        public bool IsActive { get => isActive; set { if (Set(ref isActive, value)) Raise(nameof(Opacity)); } }
        public bool IsDone { get => isDone; set { if (Set(ref isDone, value)) Raise(nameof(Opacity)); } }
        public double Opacity => isActive ? 1.0 : isDone ? 0.3 : 0.75;
        public string Data { get; set; }
        public string Arrow { get; set; }
        public string Color { get; set; }
        public double Thickness { get; set; } = 1;
    }

    /// <summary>Jalon du Gantt (losange).</summary>
    public sealed class GanttMilestoneView
    {
        public double Left { get; set; }
        public double Top { get; set; }
        public string Label { get; set; }
        public string Tooltip { get; set; }
    }

    /// <summary>Graduation de l'echelle de temps du Gantt.</summary>
    public sealed class GanttTick
    {
        public double Left { get; set; }
        public double Width { get; set; }
        public string Label { get; set; }
    }

    public sealed class ScopeOption
    {
        public DanCI.BOQ.Core.Extraction.ScopeMode Mode { get; set; }
        public string Label { get; set; }
    }

    public sealed class LevelItem : Mvvm.ObservableObject
    {
        private bool isChecked;

        public string Name { get; set; }

        public bool IsChecked
        {
            get => isChecked;
            set => Set(ref isChecked, value);
        }
    }
}


namespace DanCI.BOQ.UI.ViewModels
{
    /// <summary>Forfait editable dans l'onglet Forfaits.</summary>
    public sealed class ManualLineRow : Mvvm.ObservableObject
    {
        public static readonly string[] UnitChoices = { "Ff", "U", "ml", "m²", "m³", "kg", "t" };
        public static readonly string[] CurrencyChoices = DanCI.BOQ.Core.Pricing.CurrencyCatalog.All.Select(c => c.Code.ToString()).ToArray();

        public string Lot { get; set; } = "00";
        public string Code { get; set; }
        public string Designation { get; set; } = "Nouveau forfait";
        public string Unit { get; set; } = "Ff";
        public decimal Quantity { get; set; } = 1m;
        public decimal? UnitPrice { get; set; }
        public string Currency { get; set; } = "USD";
        public string Justification { get; set; }

        public static ManualLineRow From(ManualLine m) => new ManualLineRow
        {
            Lot = m.Lot,
            Code = m.Code,
            Designation = m.Designation,
            Unit = m.Unit.Symbol(),
            Quantity = m.Quantity,
            UnitPrice = m.UnitPrice,
            Currency = m.Currency.ToString(),
            Justification = m.Justification
        };

        public ManualLine ToManualLine() => new ManualLine
        {
            Lot = Lot?.Trim(),
            Code = string.IsNullOrWhiteSpace(Code) ? null : Code.Trim(),
            Designation = Designation,
            Unit = BoqUnits.TryParse(Unit, out BoqUnit u) ? u : BoqUnit.LumpSum,
            Quantity = Quantity,
            UnitPrice = UnitPrice,
            Currency = DanCI.BOQ.Core.Pricing.CurrencyCatalog.TryParse(Currency, out DanCI.BOQ.Core.Pricing.Currency cur) ? cur : DanCI.BOQ.Core.Pricing.Currency.USD,
            Justification = Justification
        };
    }

    /// <summary>Ligne du bordereau des prix (onglet BPU) : PU modifiable, en chiffres et en lettres.</summary>
    public sealed class BpuRowView : DanCI.BOQ.UI.Mvvm.ObservableObject
    {
        public BpuRowView(DanCI.BOQ.Core.Pricing.BpuRow row, string currency)
        {
            Row = row;
            Currency = currency;
            priceInput = row.UnitPrice.HasValue ? row.UnitPrice.Value.ToString("0.##", CultureInfo.GetCultureInfo("fr-FR")) : string.Empty;
        }

        public DanCI.BOQ.Core.Pricing.BpuRow Row { get; }
        public string Currency { get; }
        public string LotHeader => "LOT " + Row.LotCode + " — " + Row.LotDesignation;
        public string LevelHeader => Row.LevelHeader ?? "SANS NIVEAU";
        public string TradeHeader => (Row.Trade ?? Trades.Of(Row.LotCode)).ToUpperInvariant();
        /// <summary>Memes prix sur d'autres niveaux : la saisie leur est reportee.</summary>
        public List<BpuRowView> Peers { get; set; }
        public string Code => Row.IsVariant ? string.Empty : Row.Code;
        public string Designation => Row.Designation;
        public string Unit => Row.Unit.Symbol();
        public decimal Quantity => Row.Quantity;
        public string Words => Row.UnitPriceInWords;
        public string Source => Row.Source;
        public bool IsVariant => Row.IsVariant;
        public bool IsArticle => !Row.IsVariant;
        public bool HasNoPrice => !Row.UnitPrice.HasValue && !IsChanged;
        public int ElementCount => Row.ElementCount;

        /// <summary>Ligne d'article ventilee par type : son prix se saisit sur sa variante.</summary>
        public bool IsEditable => Row.IsVariant || Row.Code == Row.ArticleCode;

        private string priceInput;
        private bool isChanged;

        public string PriceInput
        {
            get => priceInput;
            set
            {
                if (!IsEditable || !Set(ref priceInput, value)) return;
                IsChanged = true;
                if (Peers == null) return;
                foreach (var p in Peers)
                {
                    if (!ReferenceEquals(p, this) && p.priceInput != value)
                    {
                        p.priceInput = value;
                        p.Raise(nameof(PriceInput));
                        p.IsChanged = true;
                    }
                }
            }
        }

        public bool IsChanged
        {
            get => isChanged;
            private set { if (Set(ref isChanged, value)) Raise(nameof(HasNoPrice)); }
        }

        /// <summary>Saisie -> prix de la bibliotheque (variante : noms exacts du modele ; article : prix general).</summary>
        public DanCI.BOQ.Core.Pricing.PriceEdit ToEdit(DanCI.BOQ.Core.Pricing.Currency currency, List<string> errors)
        {
            string t = (priceInput ?? string.Empty).Replace(" ", string.Empty).Replace('\u00a0'.ToString(), string.Empty).Replace(',', '.').Trim();
            decimal? pu = null;
            if (t.Length > 0)
            {
                if (!decimal.TryParse(t, NumberStyles.Number, CultureInfo.InvariantCulture, out decimal v) || v < 0m)
                {
                    errors.Add(Row.Code + " " + Row.Designation.Trim() + " : prix « " + priceInput + " » invalide");
                    return null;
                }
                pu = v;
            }
            return new DanCI.BOQ.Core.Pricing.PriceEdit
            {
                Code = Row.ArticleCode ?? Row.Code,
                LotCode = Row.LotCode,
                Designation = Row.Designation.Trim().TrimStart('–').Trim(),
                Unit = Row.Unit,
                UnitPrice = pu,
                Currency = currency,
                Date = System.DateTime.Today,
                Source = "Saisie DanCI — bordereau des prix",
                Family = Row.IsVariant ? NullIfEmpty(Row.Family) : null,
                TypeName = Row.IsVariant ? NullIfEmpty(Row.TypeName) : null,
                Material = Row.IsVariant ? NullIfEmpty(Row.Material) : null
            };
        }

        private static string NullIfEmpty(string s) => string.IsNullOrWhiteSpace(s) ? null : s;
    }
}

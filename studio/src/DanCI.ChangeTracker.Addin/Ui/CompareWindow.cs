using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using UIDocument = Autodesk.Revit.UI.UIDocument;
using DanCI.BOQ.Core.Model;
using DanCI.ChangeTracker.Addin.Revit;
using DanCI.ChangeTracker.Core;
using DanCI.ChangeTracker.Export;
using DanCI.Studio.Common;

using DanCI.Studio.RevitCommon.Ui;

namespace DanCI.ChangeTracker.Addin.Ui
{
    /// <summary>
    /// « Comparer deux versions » : A = un instantane ; B = la maquette ouverte (etat actuel) ou un autre instantane.
    /// Fenetre MODALE ouverte par la commande : ses boutons appellent l'API Revit directement (selection, couleurs).
    /// </summary>
    internal sealed class CompareWindow : Window
    {
        private readonly UIDocument uidoc;
        private readonly Localizer tr;
        private readonly StudioProjectSettings settings;
        private readonly Host.Preferences prefs;
        private readonly string snapshotFolder;

        private readonly ComboBox aBox = new ComboBox { MinWidth = 420, MinHeight = 26 };
        private readonly ComboBox bBox = new ComboBox { MinWidth = 420, MinHeight = 26 };
        private readonly CheckBox withCost = new CheckBox();
        private readonly TextBlock priceText;
        private readonly StackPanel summary = new StackPanel();
        private readonly WrapPanel tiles = new WrapPanel();
        private readonly ComboBox kindFilter = new ComboBox { MinWidth = 140 };
        private readonly ComboBox categoryFilter = new ComboBox { MinWidth = 180 };
        private readonly TextBox search = new TextBox { MinWidth = 200 };
        private readonly DataGrid grid = new DataGrid();
        private readonly DataGrid details = new DataGrid();
        private readonly TextBlock status;
        private readonly Grid results = new Grid();

        private ComparisonResult result;
        private List<Row> rows = new List<Row>();
        private ICollectionView view;

        private static readonly object LiveModel = new object();

        public CompareWindow(UIDocument uidoc, Localizer tr, StudioProjectSettings settings)
        {
            this.uidoc = uidoc;
            this.tr = tr;
            this.settings = settings;
            prefs = Host.LoadPreferences();
            snapshotFolder = SnapshotStore.FolderFor(uidoc.Document.PathName);
            Title = "DanCI Studio — " + tr.T("compare.title");
            Width = 1180;
            Height = 820;
            MinWidth = 900;
            MinHeight = 600;
            UiKit.Themed(this);

            var root = new DockPanel { Margin = new Thickness(18) };

            // --- En-tete : versions A et B
            var head = new StackPanel();
            head.Children.Add(UiKit.Title(tr.T("compare.title")));
            head.Children.Add(UiKit.Label(tr.T("compare.intro"), true));
            head.Children.Add(Pick("A — " + tr.T("compare.before"), aBox, (s, e) => Browse(aBox)));
            head.Children.Add(Pick("B — " + tr.T("compare.after"), bBox, (s, e) => Browse(bBox)));
            withCost.Content = tr.T("compare.with_cost");
            withCost.IsChecked = prefs.WithQuantities;
            withCost.SetResourceReference(ForegroundProperty, "Fx.Text");
            withCost.Margin = new Thickness(0, 6, 0, 0);
            head.Children.Add(withCost);
            priceText = UiKit.Label(string.Empty, true);
            head.Children.Add(UiKit.Row(priceText, UiKit.Button(tr.T("compare.price_choose"), (s, e) => ChoosePrices()), UiKit.Button(tr.T("compare.price_default"), (s, e) => { prefs.PriceLibrary = null; Host.SavePreferences(prefs); ShowPriceSource(); })));
            head.Children.Add(UiKit.Row(UiKit.Button(tr.T("compare.run"), (s, e) => Run(), true)));
            DockPanel.SetDock(head, Dock.Top);
            root.Children.Add(head);

            // --- Pied : statut, licence, avertissement
            status = UiKit.Label(string.Empty, true);
            var foot = new StackPanel { Margin = new Thickness(0, 8, 0, 0) };
            foot.Children.Add(status);
            string notice = LicenseGate.ExportNotice;
            if (notice != null) foot.Children.Add(UiKit.Ink(new TextBlock { Text = notice, TextWrapping = TextWrapping.Wrap }, "Fx.Ink.Amber"));
            DockPanel.SetDock(foot, Dock.Bottom);
            root.Children.Add(foot);

            // --- Resultats
            BuildResults();
            root.Children.Add(results);
            results.Visibility = Visibility.Collapsed;
            Content = root;

            FillSnapshots();
            ShowPriceSource();
        }

        // ================================================================== choix des versions

        private UIElement Pick(string label, ComboBox box, RoutedEventHandler browse)
        {
            var g = new Grid { Margin = new Thickness(0, 4, 0, 0) };
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(170) });
            g.ColumnDefinitions.Add(new ColumnDefinition());
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            TextBlock l = UiKit.Label(label);
            l.VerticalAlignment = VerticalAlignment.Center;
            g.Children.Add(l);
            box.DisplayMemberPath = "Text";
            Grid.SetColumn(box, 1);
            g.Children.Add(box);
            Button b = UiKit.Button(tr.T("compare.browse"), browse);
            b.Margin = new Thickness(8, 0, 0, 0);
            Grid.SetColumn(b, 2);
            g.Children.Add(b);
            return g;
        }

        private sealed class Choice
        {
            public string Text { get; set; }
            public string Path { get; set; }
            public object Tag { get; set; }
        }

        private void FillSnapshots()
        {
            var problems = new List<string>();
            List<ModelSnapshot> list = SnapshotStore.List(snapshotFolder, problems);
            foreach (string p in problems) Host.Log.Warn(p);
            List<Choice> choices = list.Select(s => new Choice { Text = s.Caption + (s.HasQuantities ? string.Empty : "  · " + tr.T("compare.no_quantities_short")), Path = s.FilePath }).ToList();
            aBox.ItemsSource = choices.ToList();
            var b = new List<Choice> { new Choice { Text = tr.T("compare.live"), Tag = LiveModel } };
            b.AddRange(choices);
            bBox.ItemsSource = b;
            aBox.SelectedIndex = choices.Count > 0 ? 0 : -1;
            bBox.SelectedIndex = 0;
            if (choices.Count == 0)
                status.Text = snapshotFolder == null ? tr.T("compare.no_folder") : tr.T("compare.no_snapshot", snapshotFolder);
        }

        private void Browse(ComboBox box)
        {
            var dlg = new Microsoft.Win32.OpenFileDialog
            {
                Title = tr.T("compare.browse"),
                Filter = tr.T("snap.filter") + " (*" + ModelSnapshot.Extension + ")|*" + ModelSnapshot.Extension,
                InitialDirectory = snapshotFolder != null && Directory.Exists(snapshotFolder) ? snapshotFolder : null
            };
            if (dlg.ShowDialog(this) != true) return;
            try
            {
                ModelSnapshot s = SnapshotStore.Load(dlg.FileName);
                var c = new Choice { Text = s.Caption + " — " + Path.GetFileName(dlg.FileName), Path = dlg.FileName };
                var items = ((IEnumerable<Choice>)box.ItemsSource).ToList();
                items.Add(c);
                box.ItemsSource = items;
                box.SelectedItem = c;
            }
            catch (InvalidDataException ex)
            {
                UiKit.Message(Title, ex.Message, true);
            }
        }

        private void ChoosePrices()
        {
            var dlg = new Microsoft.Win32.OpenFileDialog { Title = tr.T("compare.price_choose"), Filter = "JSON (*.json)|*.json" };
            if (dlg.ShowDialog(this) != true) return;
            prefs.PriceLibrary = dlg.FileName;
            Host.SavePreferences(prefs);
            ShowPriceSource();
        }

        private void ShowPriceSource()
        {
            string company = null;
            try { company = DanCI.BOQ.Core.Pricing.SharedPriceLibrary.LoadSettings().Path; } catch (Exception) { }
            priceText.Text = tr.T("cost.source",
                !string.IsNullOrWhiteSpace(prefs.PriceLibrary) ? prefs.PriceLibrary
                : !string.IsNullOrWhiteSpace(company) ? tr.T("compare.price_company", company)
                : tr.T("cost.source.installation"));
        }

        // ================================================================== comparaison

        private void Run()
        {
            if (!(aBox.SelectedItem is Choice a) || a.Path == null)
            {
                UiKit.Message(Title, tr.T("compare.pick_a"), true);
                return;
            }
            if (!(bBox.SelectedItem is Choice b))
            {
                UiKit.Message(Title, tr.T("compare.pick_b"), true);
                return;
            }
            if (b.Path != null && string.Equals(a.Path, b.Path, StringComparison.OrdinalIgnoreCase))
            {
                UiKit.Message(Title, tr.T("compare.same"), true);
                return;
            }
            bool cost = withCost.IsChecked == true;
            prefs.WithQuantities = cost;
            Host.SavePreferences(prefs);
            Core.CompareOptions options = Host.CompareOptions();
            try
            {
                Cursor = System.Windows.Input.Cursors.Wait;
                ModelSnapshot sa = SnapshotStore.Load(a.Path);
                ModelSnapshot sb;
                if (b.Tag == LiveModel)
                {
                    using (var progress = DanCI.BOQ.UI.Progress.ProgressDialog.Start("DanCI Change Tracker"))
                        sb = SnapshotReader.Read(uidoc.Document, tr.T("compare.live_label"), cost, progress, options);
                }
                else
                {
                    sb = SnapshotStore.Load(b.Path);
                }
                ComparisonResult r = ModelComparer.Compare(sa, sb, options);
                if (cost)
                {
                    CostConfiguration cfg = CostConfiguration.Load(Host.BoqConfigFolder, prefs.PriceLibrary);
                    r.Cost = ChangeCosting.Compute(r, cfg);
                }
                result = r;
                Host.Log.Info("Comparaison : « " + sa.Caption + " » → « " + sb.Caption + " » : " + r.Modified + " modifié(s), " + r.Added + " ajouté(s), " + r.Removed +
                              " supprimé(s)" + (r.Cost?.Available == true ? ", écart chiffré " + r.Cost.PricedDelta.ToString("0.00", CultureInfo.InvariantCulture) + " " + r.Cost.Currency : string.Empty) + ".");
                Show(r);
            }
            catch (OperationCanceledException)
            {
                status.Text = tr.T("compare.cancelled");
            }
            catch (InvalidDataException ex)
            {
                UiKit.Message(Title, ex.Message, true);
            }
            catch (Exception ex)
            {
                Host.Log.Error("Comparaison impossible.", ex);
                UiKit.Message(Title, tr.T("compare.failed", ex.Message, Host.Log.CurrentFile), true);
            }
            finally
            {
                Cursor = null;
            }
        }

        // ================================================================== resultats

        private void BuildResults()
        {
            results.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            results.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            results.RowDefinitions.Add(new RowDefinition { Height = new GridLength(3, GridUnitType.Star) });
            results.RowDefinitions.Add(new RowDefinition { Height = new GridLength(2, GridUnitType.Star) });
            results.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            results.Margin = new Thickness(0, 10, 0, 0);

            var top = new StackPanel();
            top.Children.Add(tiles);
            top.Children.Add(summary);
            results.Children.Add(top);

            kindFilter.ItemsSource = new[] { tr.T("compare.filter.all"), tr.T("kind.modified"), tr.T("kind.added"), tr.T("kind.removed") };
            kindFilter.SelectedIndex = 0;
            kindFilter.SelectionChanged += (s, e) => view?.Refresh();
            categoryFilter.SelectionChanged += (s, e) => view?.Refresh();
            search.TextChanged += (s, e) => view?.Refresh();
            var filters = UiKit.Row(UiKit.Label(tr.T("compare.filter") + "  "), kindFilter, new TextBlock { Width = 8 }, categoryFilter, new TextBlock { Width = 8 },
                UiKit.Label(tr.T("compare.search") + "  "), search);
            Grid.SetRow(filters, 1);
            results.Children.Add(filters);

            grid.AutoGenerateColumns = false;
            grid.IsReadOnly = true;
            grid.SelectionMode = DataGridSelectionMode.Extended;
            grid.HeadersVisibility = DataGridHeadersVisibility.Column;
            grid.Margin = new Thickness(0, 4, 0, 4);
            foreach (var (key, path) in new[] { ("col.change", "KindText"), ("col.category", "Category"), ("col.family", "Family"), ("col.type", "Type"), ("col.level", "Level"),
                                                ("col.what", "What"), ("col.cost_delta", "CostText"), ("col.id_b", "Id") })
                grid.Columns.Add(new DataGridTextColumn { Header = tr.T(key), Binding = new Binding(path) });
            grid.SelectionChanged += (s, e) => ShowDetails();
            Grid.SetRow(grid, 2);
            results.Children.Add(grid);

            details.AutoGenerateColumns = false;
            details.IsReadOnly = true;
            details.HeadersVisibility = DataGridHeadersVisibility.Column;
            foreach (var (key, path) in new[] { ("col.property", "Name"), ("col.before", "Before"), ("col.after", "After") })
                details.Columns.Add(new DataGridTextColumn { Header = tr.T(key), Binding = new Binding(path), Width = new DataGridLength(1, DataGridLengthUnitType.Star) });
            Grid.SetRow(details, 3);
            results.Children.Add(details);

            var actions = UiKit.Row(
                UiKit.Button(tr.T("compare.select"), (s, e) => SelectInRevit()),
                UiKit.Button(tr.T("compare.color"), (s, e) => ColorInView()),
                UiKit.Button(tr.T("compare.clear_colors"), (s, e) => ClearColors()),
                UiKit.Button(tr.T("compare.excel"), (s, e) => Export(true), true),
                UiKit.Button(tr.T("compare.csv"), (s, e) => Export(false)));
            Grid.SetRow(actions, 4);
            results.Children.Add(actions);
        }

        private sealed class Row
        {
            public ElementChange Change { get; set; }
            public string KindText { get; set; }
            public string Category { get; set; }
            public string Family { get; set; }
            public string Type { get; set; }
            public string Level { get; set; }
            public string What { get; set; }
            public string CostText { get; set; }
            public string Id { get; set; }
            public string Search { get; set; }
        }

        private sealed class DetailRow
        {
            public string Name { get; set; }
            public string Before { get; set; }
            public string After { get; set; }
        }

        private string Money(decimal v, string currency)
        {
            int dec = Host.Market.Currency(currency)?.Decimals ?? 2;
            return v.ToString("N" + dec, tr.Culture);
        }

        private void Show(ComparisonResult r)
        {
            tiles.Children.Clear();
            tiles.Children.Add(UiKit.Tile(r.Modified.ToString(tr.Culture), tr.T("report.count.modified"), "Fx.Ink.Orange"));
            tiles.Children.Add(UiKit.Tile(r.Added.ToString(tr.Culture), tr.T("report.count.added"), "Fx.Ink.Green"));
            tiles.Children.Add(UiKit.Tile(r.Removed.ToString(tr.Culture), tr.T("report.count.removed"), "Fx.Ink.Red"));
            tiles.Children.Add(UiKit.Tile(r.Unchanged.ToString(tr.Culture), tr.T("report.count.unchanged"), "Fx.Muted"));
            CostImpact cost = r.Cost;
            if (cost != null && cost.Available)
            {
                string sign = cost.PricedDelta > 0 ? "+" : string.Empty;
                tiles.Children.Add(UiKit.Tile(sign + Money(cost.PricedDelta, cost.Currency) + " " + cost.Currency, tr.T("cost.priced_delta"), "Fx.Ink.Cyan"));
            }

            summary.Children.Clear();
            summary.Children.Add(UiKit.Label("A : " + r.A.Caption + "     B : " + r.B.Caption, true));
            foreach (Notice w in r.Warnings) summary.Children.Add(UiKit.Banner(ChangeReport.Text(w, tr)));
            if (cost != null)
            {
                if (!cost.Available) summary.Children.Add(UiKit.Banner(ChangeReport.Text(cost.Reason, tr)));
                foreach (Notice n in cost.Notes) summary.Children.Add(UiKit.Banner(ChangeReport.Text(n, tr)));
                Notice cur = ChangeCosting.CurrencyWarning(cost, settings.Currency);
                if (cur != null) summary.Children.Add(UiKit.Banner(ChangeReport.Text(cur, tr)));
                foreach (BoqIssue i in cost.Issues.Where(i => i.Severity == IssueSeverity.Error).Take(3)) summary.Children.Add(UiKit.Banner(i.Message));
                if (cost.Available) summary.Children.Add(UiKit.Banner(tr.T("cost.estimate_note"), false));
            }

            rows = r.Changes.Select(c => new Row
            {
                Change = c,
                KindText = ChangeReport.KindLabel(c.Kind, tr) + (c.Current?.Kind == TrackedKinds.Type ? " (" + tr.T("nature.type") + ")" : string.Empty),
                Category = c.Category,
                Family = c.Current?.Family,
                Type = c.Current?.Type,
                Level = c.Current?.Level,
                What = c.Kind == ChangeKind.Modified ? ChangeReport.Aspects(c, tr) : string.Empty,
                CostText = c.CostDelta.HasValue ? (c.CostDelta > 0 ? "+" : string.Empty) + Money(c.CostDelta.Value, cost?.Currency) + (c.CostIncomplete ? " *" : string.Empty)
                         : c.CostIncomplete ? tr.T("cost.not_priced") : string.Empty,
                Id = (c.IdAfter ?? c.IdBefore)?.ToString(CultureInfo.InvariantCulture),
                Search = string.Join(" ", c.Category, c.Current?.Family, c.Current?.Type, c.Current?.Level, c.UniqueId, c.IdAfter, c.IdBefore).ToLowerInvariant()
            }).ToList();
            var cats = new List<string> { tr.T("compare.filter.all_categories") };
            cats.AddRange(rows.Select(x => x.Category).Where(x => x != null).Distinct().OrderBy(x => x, StringComparer.CurrentCulture));
            categoryFilter.ItemsSource = cats;
            categoryFilter.SelectedIndex = 0;
            view = CollectionViewSource.GetDefaultView(rows);
            view.Filter = Keep;
            grid.ItemsSource = view;
            details.ItemsSource = null;
            results.Visibility = Visibility.Visible;
            status.Text = r.Changes.Count == 0 ? tr.T("compare.nothing") : tr.T("compare.done", r.Changes.Count);
        }

        private bool Keep(object o)
        {
            var row = (Row)o;
            int k = kindFilter.SelectedIndex;
            if (k == 1 && row.Change.Kind != ChangeKind.Modified) return false;
            if (k == 2 && row.Change.Kind != ChangeKind.Added) return false;
            if (k == 3 && row.Change.Kind != ChangeKind.Removed) return false;
            if (categoryFilter.SelectedIndex > 0 && !string.Equals(row.Category, categoryFilter.SelectedItem as string, StringComparison.Ordinal)) return false;
            string q = search.Text?.Trim().ToLowerInvariant();
            return string.IsNullOrEmpty(q) || row.Search.Contains(q);
        }

        private IEnumerable<ElementChange> SelectedOrVisible()
        {
            List<ElementChange> sel = grid.SelectedItems.Cast<Row>().Select(r => r.Change).ToList();
            return sel.Count > 0 ? sel : view?.Cast<Row>().Select(r => r.Change) ?? Enumerable.Empty<ElementChange>();
        }

        private void ShowDetails()
        {
            if (!(grid.SelectedItem is Row row)) { details.ItemsSource = null; return; }
            ElementChange c = row.Change;
            var list = c.Details.Select(d => new DetailRow { Name = d.DisplayName(tr), Before = d.Before, After = d.After }).ToList();
            if (c.Kind != ChangeKind.Modified)
            {
                TrackedElement e = c.Current;
                list.Add(new DetailRow { Name = tr.T("col.uniqueid"), Before = c.Before?.UniqueId, After = c.After?.UniqueId });
                foreach (var p in e.Parameters.Where(p => !string.IsNullOrWhiteSpace(p.Value)).Take(40))
                    list.Add(new DetailRow { Name = p.Key, Before = c.Kind == ChangeKind.Removed ? p.Value : null, After = c.Kind == ChangeKind.Added ? p.Value : null });
            }
            details.ItemsSource = list;
        }

        // ================================================================== actions Revit

        /// <summary>Les modifications ne peuvent etre montrees que si la version B est la maquette ouverte (ou une version de celle-ci).</summary>
        private bool CheckSameModel()
        {
            if (result == null) return false;
            string open = uidoc.Document.ProjectInformation?.UniqueId;
            if (!string.IsNullOrWhiteSpace(result.B.ProjectUniqueId) && open != null && open != result.B.ProjectUniqueId)
            {
                UiKit.Message(Title, tr.T("compare.other_model"), true);
                return false;
            }
            return true;
        }

        private void SelectInRevit()
        {
            if (!CheckSameModel()) return;
            List<ElementChange> list = SelectedOrVisible().Where(c => c.Kind != ChangeKind.Removed).ToList();
            int n = ModelHighlighter.Select(uidoc, list.Select(c => c.UniqueId));
            int removed = SelectedOrVisible().Count(c => c.Kind == ChangeKind.Removed);
            status.Text = tr.T("compare.selected", n) + (removed > 0 ? "  " + tr.T("compare.removed_not_shown", removed) : string.Empty);
        }

        private void ColorInView()
        {
            if (!CheckSameModel()) return;
            List<ElementChange> list = SelectedOrVisible().ToList();
            try
            {
                int n = ModelHighlighter.Color(uidoc, list.Where(c => c.Kind == ChangeKind.Added).Select(c => c.UniqueId),
                    list.Where(c => c.Kind == ChangeKind.Modified && c.Current?.Kind == TrackedKinds.Instance).Select(c => c.UniqueId));
                status.Text = tr.T("compare.colored", n, uidoc.Document.ActiveView?.Name);
            }
            catch (InvalidOperationException ex) when (ex.Message == "view")
            {
                UiKit.Message(Title, tr.T("compare.color_view"), true);
            }
            catch (Exception ex)
            {
                Host.Log.Error("Couleurs impossibles.", ex);
                UiKit.Message(Title, tr.T("compare.color_failed", ex.Message), true);
            }
        }

        private void ClearColors()
        {
            try
            {
                status.Text = tr.T("compare.cleared", ModelHighlighter.Clear(uidoc));
            }
            catch (Exception ex)
            {
                Host.Log.Error("Effacement des couleurs impossible.", ex);
                UiKit.Message(Title, tr.T("compare.color_failed", ex.Message), true);
            }
        }

        private void Export(bool excel)
        {
            if (result == null) return;
            string ext = excel ? ".xlsx" : ".csv";
            var dlg = new Microsoft.Win32.SaveFileDialog
            {
                Title = excel ? tr.T("compare.excel") : tr.T("compare.csv"),
                FileName = "ChangeTracker_" + Safe(result.A.Label) + "_" + Safe(result.B.Label) + ext,
                Filter = (excel ? "Excel (*.xlsx)|*.xlsx" : "CSV (*.csv)|*.csv"),
                InitialDirectory = snapshotFolder != null && Directory.Exists(snapshotFolder) ? snapshotFolder : null
            };
            if (dlg.ShowDialog(this) != true) return;
            try
            {
                if (excel)
                {
                    ChangeReport.WriteExcel(dlg.FileName, result, new ReportContext
                    {
                        Tr = tr, LicenseNotice = LicenseGate.ExportNotice, Licensee = LicenseGate.Licensee, ToolVersion = Host.Version,
                        CountryName = Host.Market.Country(settings.Country)?.Name(tr.Language), ProjectCurrency = settings.Currency
                    });
                }
                else
                {
                    ChangeReport.WriteCsv(dlg.FileName, result, tr);
                }
                Host.Log.Info("Export : " + dlg.FileName);
                status.Text = tr.T("compare.exported", dlg.FileName);
                try { System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(dlg.FileName) { UseShellExecute = true }); } catch (Exception) { }
            }
            catch (Exception ex)
            {
                Host.Log.Error("Export impossible.", ex);
                UiKit.Message(Title, tr.T("compare.export_failed", ex.Message), true);
            }
        }

        private static string Safe(string s)
        {
            s = string.IsNullOrWhiteSpace(s) ? "version" : s.Trim();
            foreach (char c in Path.GetInvalidFileNameChars().Concat(new[] { ' ' })) s = s.Replace(c, '-');
            return s.Length > 30 ? s.Substring(0, 30) : s;
        }
    }
}

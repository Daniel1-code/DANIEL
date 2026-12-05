using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Media;
using DanCI.BimDoctor.Addin.Revit;
using DanCI.BimDoctor.Core;
using DanCI.BimDoctor.Export;
using DanCI.Studio.Common;
using DanCI.Studio.RevitCommon.Ui;
using UIDocument = Autodesk.Revit.UI.UIDocument;

namespace DanCI.BimDoctor.Addin.Ui
{
    /// <summary>
    /// Fenetre du diagnostic : note, verdict, evolution depuis le diagnostic precedent, liste des controles,
    /// detail (pourquoi, comment corriger), selection dans Revit, « Epingler », rapports Excel et CSV.
    /// </summary>
    internal sealed class DoctorWindow : Window
    {
        private readonly UIDocument uidoc;
        private readonly Localizer tr;
        private readonly StudioProjectSettings settings;
        private readonly StackPanel header = new StackPanel();
        private readonly WrapPanel tiles = new WrapPanel();
        private readonly DataGrid grid = new DataGrid();
        private readonly StackPanel detail = new StackPanel { Margin = new Thickness(12, 0, 0, 0) };
        private readonly ComboBox filter = new ComboBox { MinWidth = 220, Margin = new Thickness(0, 0, 8, 0) };
        private readonly TextBlock status;

        private ModelFacts facts;
        private HealthReport report;
        private HealthHistory history;

        public DoctorWindow(UIDocument uidoc, Localizer tr, StudioProjectSettings settings)
        {
            this.uidoc = uidoc;
            this.tr = tr;
            this.settings = settings;
            Title = tr.T("bd.window.title") + " — " + uidoc.Document.Title;
            Width = 1180;
            Height = 780;
            UiKit.Themed(this);
            status = UiKit.Label(string.Empty, true);

            var root = new DockPanel { Margin = new Thickness(18) };
            var top = new StackPanel();
            top.Children.Add(UiKit.Title(tr.T("bd.window.title")));
            top.Children.Add(UiKit.Label(tr.T("bd.window.intro"), true));
            top.Children.Add(UiKit.Banner(tr.T("bd.thresholds_note"), false));
            top.Children.Add(header);
            top.Children.Add(tiles);
            filter.Items.Add(tr.T("bd.window.filter_all"));
            filter.Items.Add(tr.T("bd.window.filter_problems"));
            filter.SelectedIndex = 0;
            filter.SelectionChanged += (s, e) => Fill();
            top.Children.Add(UiKit.Row(UiKit.Button(tr.T("bd.window.rerun"), (s, e) => Run(), true), filter));
            DockPanel.SetDock(top, Dock.Top);
            root.Children.Add(top);

            var bottom = new StackPanel();
            bottom.Children.Add(UiKit.Row(
                UiKit.Button(tr.T("bd.window.select"), (s, e) => SelectInRevit()),
                UiKit.Button(tr.T("bd.window.pin"), (s, e) => Pin()),
                UiKit.Button(tr.T("bd.window.excel"), (s, e) => Export(true)),
                UiKit.Button(tr.T("bd.window.csv"), (s, e) => Export(false)),
                UiKit.Button(tr.T("bd.window.close"), (s, e) => Close())));
            bottom.Children.Add(status);
            DockPanel.SetDock(bottom, Dock.Bottom);
            root.Children.Add(bottom);

            var body = new Grid();
            body.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(3, GridUnitType.Star) });
            body.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(2, GridUnitType.Star) });
            SetupGrid();
            body.Children.Add(grid);
            var scroll = new ScrollViewer { Content = detail, VerticalScrollBarVisibility = ScrollBarVisibility.Auto };
            Grid.SetColumn(scroll, 1);
            body.Children.Add(scroll);
            root.Children.Add(body);
            Content = root;
            Loaded += (s, e) => Run();
        }

        private sealed class Row
        {
            public HealthCheck Check { get; set; }
            public string Theme { get; set; }
            public string Title { get; set; }
            public string Status { get; set; }
            public string Measure { get; set; }
            public string Trend { get; set; }
        }

        private void SetupGrid()
        {
            grid.AutoGenerateColumns = false;
            grid.IsReadOnly = true;
            grid.SelectionMode = DataGridSelectionMode.Single;
            grid.HeadersVisibility = DataGridHeadersVisibility.Column;
            grid.CanUserAddRows = false;
            foreach (var (key, path, star) in new[] { ("bd.col.theme", "Theme", false), ("bd.col.check", "Title", false), ("bd.col.status", "Status", false),
                                                     ("bd.col.measure", "Measure", true), ("bd.col.trend", "Trend", false) })
                grid.Columns.Add(new DataGridTextColumn
                {
                    Header = tr.T(key),
                    Binding = new Binding(path),
                    Width = star ? new DataGridLength(1, DataGridLengthUnitType.Star) : DataGridLength.Auto
                });
            grid.LoadingRow += (s, e) =>
            {
                if (e.Row.Item is Row r) e.Row.Background = Brush(r.Check.Status);
            };
            grid.SelectionChanged += (s, e) => ShowDetail();
        }

        private static Brush Brush(HealthStatus s)
        {
            Color c = s == HealthStatus.Ok ? Color.FromArgb(40, 46, 189, 107) : s == HealthStatus.Warning ? Color.FromArgb(50, 255, 194, 26)
                    : s == HealthStatus.Failed ? Color.FromArgb(55, 240, 48, 110) : Color.FromArgb(25, 128, 128, 128);
            var b = new SolidColorBrush(c);
            b.Freeze();
            return b;
        }

        private void Run()
        {
            try
            {
                using (var progress = DanCI.BOQ.UI.Progress.ProgressDialog.Start("DanCI BIM Doctor"))
                    facts = FactCollector.Read(uidoc.Document, progress);
                report = HealthChecker.Check(facts, Host.Config());
                string historyPath = HealthHistory.PathFor(uidoc.Document.PathName);
                var problems = new List<string>();
                history = HealthHistory.Load(historyPath, problems);
                foreach (string p in problems) Host.Log.Warn("Historique : " + p);
                HistoryEntry before = history.Before(report.Date);
                ShowHeader(before);
                history.Add(report);
                if (historyPath != null)
                {
                    try
                    {
                        history.Save(historyPath);
                        status.Text = tr.T("bd.window.history_saved", historyPath);
                    }
                    catch (Exception ex)
                    {
                        Host.Log.Warn("Historique non enregistré : " + ex.Message);
                        status.Text = ex.Message;
                    }
                }
                else
                {
                    status.Text = tr.T("bd.window.history_unsaved");
                }
                Host.Log.Info("Diagnostic : note " + (report.Score?.ToString(CultureInfo.InvariantCulture) ?? "—") + ", " + facts.ElementCount + " éléments, " +
                              report.Count(HealthStatus.Failed) + " à corriger, " + report.Count(HealthStatus.Warning) + " à vérifier.");
                Fill();
            }
            catch (OperationCanceledException)
            {
                status.Text = string.Empty;
            }
            catch (Exception ex)
            {
                Host.Log.Error("Diagnostic.", ex);
                UiKit.Message(Title, tr.T("bd.window.failed", ex.Message, Host.Log.CurrentFile), true);
            }
        }

        private void ShowHeader(HistoryEntry before)
        {
            header.Children.Clear();
            tiles.Children.Clear();
            string ink = report.Verdict == "good" ? "Fx.Ink.Green" : report.Verdict == "fair" ? "Fx.Ink.Amber" : "Fx.Ink.Red";
            tiles.Children.Add(UiKit.Tile(report.Score.HasValue ? report.Score.Value + " / 100" : "—", HealthText.Verdict(report, tr), ink));
            tiles.Children.Add(UiKit.Tile(report.Count(HealthStatus.Failed).ToString(CultureInfo.InvariantCulture), tr.T("bd.status.failed"), "Fx.Ink.Red"));
            tiles.Children.Add(UiKit.Tile(report.Count(HealthStatus.Warning).ToString(CultureInfo.InvariantCulture), tr.T("bd.status.warning"), "Fx.Ink.Amber"));
            tiles.Children.Add(UiKit.Tile(report.Count(HealthStatus.Ok).ToString(CultureInfo.InvariantCulture), tr.T("bd.status.ok"), "Fx.Ink.Green"));
            tiles.Children.Add(UiKit.Tile(facts.ElementCount.ToString("N0", tr.Culture), tr.T("bd.report.elements"), "Fx.Ink.Cyan"));
            header.Children.Add(UiKit.Label(before == null ? tr.T("bd.window.no_previous")
                : tr.T("bd.window.previous", before.Score.HasValue ? before.Score.Value + " / 100" : "—", before.Date.ToString("dd/MM/yyyy HH:mm", CultureInfo.InvariantCulture)), true));
            foreach (string n in report.Notes) header.Children.Add(UiKit.Banner(n));
        }

        private void Fill()
        {
            if (report == null) return;
            HistoryEntry before = history?.Before(report.Date);
            bool problemsOnly = filter.SelectedIndex == 1;
            grid.ItemsSource = report.Checks
                .Where(c => !problemsOnly || c.Status == HealthStatus.Failed || c.Status == HealthStatus.Warning)
                .OrderBy(c => c.Status == HealthStatus.Failed ? 0 : c.Status == HealthStatus.Warning ? 1 : c.Status == HealthStatus.Ok ? 2 : 3)
                .Select(c =>
                {
                    double? prev = null;
                    if (before != null && before.Values.TryGetValue(c.Id, out double? p)) prev = p;
                    return new Row
                    {
                        Check = c,
                        Theme = HealthText.Theme(c.Theme, tr),
                        Title = HealthText.Title(c.Id, tr),
                        Status = HealthText.Status(c.Status, tr),
                        Measure = HealthText.Render(c.Measure, tr),
                        Trend = HealthText.Trend(prev, c.Value, tr)
                    };
                }).ToList();
            if (grid.Items.Count > 0) grid.SelectedIndex = 0;
            else detail.Children.Clear();
        }

        private HealthCheck Selected => (grid.SelectedItem as Row)?.Check;

        private void ShowDetail()
        {
            detail.Children.Clear();
            HealthCheck c = Selected;
            if (c == null) return;
            detail.Children.Add(UiKit.Title(HealthText.Title(c.Id, tr), 16));
            detail.Children.Add(UiKit.Label(HealthText.Status(c.Status, tr) + " — " + HealthText.Render(c.Measure, tr)));
            string thresholds = HealthText.Thresholds(c.Threshold, tr);
            if (thresholds.Length > 0) detail.Children.Add(UiKit.Label(thresholds, true));
            detail.Children.Add(UiKit.Ink(new TextBlock { Text = tr.T("bd.window.why"), FontWeight = FontWeights.SemiBold, Margin = new Thickness(0, 10, 0, 0) }, "Fx.Ink.Strong"));
            detail.Children.Add(UiKit.Label(HealthText.Why(c.Id, tr)));
            detail.Children.Add(UiKit.Ink(new TextBlock { Text = tr.T("bd.window.fix"), FontWeight = FontWeights.SemiBold, Margin = new Thickness(0, 10, 0, 0) }, "Fx.Ink.Strong"));
            detail.Children.Add(UiKit.Label(HealthText.Fix(c.Id, tr)));
            if (c.Elements.Count > 0)
                detail.Children.Add(UiKit.Label(tr.T("bd.window.elements", c.Elements.Count), true));
            if (c.Details.Count > 0)
            {
                detail.Children.Add(UiKit.Ink(new TextBlock { Text = tr.T("bd.window.details"), FontWeight = FontWeights.SemiBold, Margin = new Thickness(0, 10, 0, 0) }, "Fx.Ink.Strong"));
                foreach (LocalText d in c.Details.Take(60)) detail.Children.Add(UiKit.Label("• " + HealthText.Render(d, tr)));
            }
        }

        private void SelectInRevit()
        {
            HealthCheck c = Selected;
            if (c == null || c.Elements.Count == 0)
            {
                status.Text = tr.T("bd.window.nothing_to_select");
                return;
            }
            try
            {
                int n = ModelActions.Select(uidoc, c.Elements);
                status.Text = tr.T("bd.window.selected", n);
            }
            catch (Exception ex)
            {
                Host.Log.Warn("Sélection : " + ex.Message);
                status.Text = ex.Message;
            }
        }

        private void Pin()
        {
            if (Selected?.Id != HealthChecks.Pinned)
            {
                status.Text = tr.T("bd.window.pin_only");
                return;
            }
            try
            {
                int n = ModelActions.PinDatumsAndLinks(uidoc.Document);
                Host.Log.Info("Épinglés : " + n);
                status.Text = tr.T("bd.window.pinned", n);
                if (n > 0) Run();
            }
            catch (Exception ex)
            {
                Host.Log.Error("Épingler.", ex);
                UiKit.Message(Title, ex.Message, true);
            }
        }

        private void Export(bool excel)
        {
            if (report == null) return;
            string name = Path.GetFileNameWithoutExtension(uidoc.Document.Title) + "_BIM-Doctor_" + DateTime.Now.ToString("yyyyMMdd-HHmm", CultureInfo.InvariantCulture);
            var dlg = new Microsoft.Win32.SaveFileDialog
            {
                FileName = name + (excel ? ".xlsx" : ".csv"),
                Filter = excel ? "Excel (*.xlsx)|*.xlsx" : "CSV (*.csv)|*.csv",
                InitialDirectory = HealthHistory.FolderFor(uidoc.Document.PathName) is string folder && Directory.Exists(folder) ? folder : null
            };
            if (dlg.ShowDialog(this) != true) return;
            try
            {
                if (excel)
                {
                    var ctx = new ReportContext
                    {
                        Tr = tr,
                        LicenseNotice = Host.Shared.Gate.ExportNotice,
                        Licensee = Host.Shared.Gate.Licensee,
                        ToolVersion = "BIM Doctor " + Host.Shared.Version,
                        CountryName = Host.Shared.Market.Country(settings?.Country)?.Name(tr.Language),
                        ProjectCurrency = settings?.Currency
                    };
                    HealthWorkbook.WriteExcel(dlg.FileName, report, facts, history, ctx);
                }
                else
                {
                    HealthWorkbook.WriteCsv(dlg.FileName, report, tr);
                }
                Host.Log.Info("Rapport : " + dlg.FileName);
                status.Text = tr.T("bd.window.saved", dlg.FileName);
            }
            catch (Exception ex)
            {
                Host.Log.Error("Rapport.", ex);
                UiKit.Message(Title, tr.T("bd.window.save_failed", ex.Message), true);
            }
        }
    }
}

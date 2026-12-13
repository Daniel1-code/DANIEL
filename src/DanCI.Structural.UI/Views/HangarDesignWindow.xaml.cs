using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Shapes;
using DanCI.Structural.Core.Results;
using DanCI.Structural.Core.Steel;
using DanCI.Structural.Documentation.Reports;
using DanCI.Structural.Engine.Analysis;
using DanCI.Structural.Engine.Steel;
using DanCI.Structural.Eurocodes.EC3;

namespace DanCI.Structural.UI.Views
{
    /// <summary>Ligne du tableau des verifications.</summary>
    public sealed class HangarCheckRow
    {
        public string Barre { get; set; }
        public string Verification { get; set; }
        public string Article { get; set; }
        public string Sollicitation { get; set; }
        public string Resistance { get; set; }
        public string Taux { get; set; }
        public string Etat { get; set; }
        public CheckResult Check { get; set; }
    }

    /// <summary>
    /// DanCI Steel Hangar : saisie des parametres, calcul EN 1993-1-1, optimisation des
    /// profiles, note de calcul, puis choix de ce qui sera genere dans Revit. La fenetre
    /// ne connait pas Revit : elle rend des reglages, le resultat et les options.
    /// </summary>
    public partial class HangarDesignWindow : Window
    {
        private static readonly CultureInfo Fr = CultureInfo.GetCultureInfo("fr-FR");
        private readonly Dictionary<string, Control> _fields = new Dictionary<string, Control>();

        public HangarSettings Settings { get; private set; }
        public HangarGenerationOptions Options { get; private set; }
        public HangarDesignResult Result { get; private set; }

        public HangarDesignWindow(HangarSettings settings, HangarGenerationOptions options,
                                  IList<string> footingTypes)
        {
            InitializeComponent();
            Settings = settings.Clone();
            Options = options.Clone();
            BuildFields();
            cmbFooting.ItemsSource = footingTypes ?? new List<string>();
            WriteToUi(Settings, Options);
            if (footingTypes == null || footingTypes.Count == 0)
            {
                chkFootings.IsChecked = false;
                chkFootings.IsEnabled = false;
                chkFootings.Content = "Semelles isolees : aucun type de fondation dans le projet";
            }
            cnvFrame.SizeChanged += (sender, e) => { if (Result != null) DrawFrame(); };
            Calculate(false);
        }

        // ----------------------------------------------------------------- champs

        private void BuildFields()
        {
            var sections = SectionCatalog.Sections.Select(s => s.Name).ToList();
            var ipe = SectionCatalog.OfFamily(SectionFamily.IPE).Select(s => s.Name).ToList();

            Text(grdGeometry, "span", "Portee entre axes (m)");
            Text(grdGeometry, "bays", "Nombre de travees");
            Text(grdGeometry, "bay", "Entraxe des portiques (m)");
            Text(grdGeometry, "height", "Hauteur des poteaux (m)");
            Text(grdGeometry, "pitch", "Pente de toiture (degres)");
            Combo(grdGeometry, "base", "Pieds de poteaux", new[] { "Articules", "Encastres" });

            Combo(grdSections, "grade", "Nuance d'acier", Enum.GetNames(typeof(SteelGrade)));
            Combo(grdSections, "column", "Poteaux", sections);
            Combo(grdSections, "rafter", "Traverses", ipe);
            Combo(grdSections, "purlin", "Pannes", ipe);
            Combo(grdSections, "eaves", "Sablieres", ipe);
            Combo(grdSections, "rail", "Lisses de bardage", ipe);
            Combo(grdSections, "post", "Potelets de pignon", sections);
            Text(grdSections, "rod", "Tirants de contreventement (mm)");
            Combo(grdSections, "anchor", "Classe des tiges d'ancrage", AnchorGrades);
            Text(grdSections, "fck", "Beton de fondation f_ck (MPa)");
            Combo(grdSections, "bolts", "Classe des boulons des jarrets", new[] { "8.8", "10.9" });
            Text(grdLayout, "haunchDepth", "Hauteur de jarret (mm, 0 = traverse)");
            Text(grdLayout, "apexHaunch", "Jarret de faitage (mm, 0 = aucun)");

            Text(grdLoads, "g", "Couverture et pannes G");
            Text(grdLoads, "sk", "Neige au sol s_k");
            Text(grdLoads, "qp", "Pression de pointe q_p");
            Text(grdLoads, "cpeD", "c_pe long-pan au vent (D)");
            Text(grdLoads, "cpeE", "c_pe long-pan sous le vent (E)");
            Text(grdLoads, "cpeRoof", "c_pe toiture");
            Text(grdLoads, "cpiPos", "c_pi surpression");
            Text(grdLoads, "cpiNeg", "c_pi depression");

            Text(grdLayout, "purlinMax", "Entraxe maxi des pannes (mm)");
            Text(grdLayout, "railMax", "Entraxe maxi des lisses (mm)");
            Text(grdLayout, "postMax", "Entraxe maxi des potelets (mm)");
            Text(grdLayout, "fly", "Bracons de traverse (mm, 0 = 2 pannes)");
            Text(grdLayout, "colInner", "Maintien interieur poteau (mm, 0 = aucun)");
            Text(grdLayout, "haunch", "Longueur de jarret (% portee)");
        }

        private static readonly string[] AnchorGrades = { "4.6", "5.6", "8.8" };

        private void Text(Grid grid, string key, string label) => AddRow(grid, key, label, new TextBox());

        private void Combo(Grid grid, string key, string label, IEnumerable<string> items)
        {
            AddRow(grid, key, label, new ComboBox { ItemsSource = items.ToList() });
        }

        private void AddRow(Grid grid, string key, string label, Control control)
        {
            int row = grid.RowDefinitions.Count;
            grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            var text = new TextBlock { Text = label, Style = (Style)FindResource("FieldLabel") };
            Grid.SetRow(text, row);
            Grid.SetRow(control, row);
            Grid.SetColumn(control, 1);
            grid.Children.Add(text);
            grid.Children.Add(control);
            _fields[key] = control;
        }

        private void Set(string key, double value) => ((TextBox)_fields[key]).Text = value.ToString("0.###", Fr);
        private void Set(string key, string value) => ((ComboBox)_fields[key]).SelectedItem = value;

        private void WriteToUi(HangarSettings s, HangarGenerationOptions o)
        {
            Set("span", s.SpanMm / 1000);
            Set("bays", s.BayCount);
            Set("bay", s.BaySpacingMm / 1000);
            Set("height", s.EavesHeightMm / 1000);
            Set("pitch", s.RoofPitchDeg);
            ((ComboBox)_fields["base"]).SelectedIndex = s.BaseKind == SupportKind.Fixed ? 1 : 0;
            Set("grade", s.Grade.ToString());
            Set("column", s.ColumnSection);
            Set("rafter", s.RafterSection);
            Set("purlin", s.PurlinSection);
            Set("eaves", s.EavesBeamSection);
            Set("rail", s.SideRailSection);
            Set("post", s.GablePostSection);
            Set("rod", s.BracingRodDiameterMm);
            ((ComboBox)_fields["anchor"]).SelectedIndex = (int)s.AnchorGrade;
            Set("fck", s.FoundationConcreteFckMPa);
            ((ComboBox)_fields["bolts"]).SelectedIndex = (int)s.JointBoltGrade;
            Set("haunchDepth", s.HaunchDepthMm);
            Set("apexHaunch", s.ApexHaunchDepthMm);
            Set("g", s.RoofDeadLoadKNm2);
            Set("sk", s.SnowGroundKNm2);
            Set("qp", s.WindPeakPressureKNm2);
            Set("cpeD", s.CpeWindwardWall);
            Set("cpeE", s.CpeLeewardWall);
            Set("cpeRoof", s.CpeRoof);
            Set("cpiPos", s.CpiPositive);
            Set("cpiNeg", s.CpiNegative);
            Set("purlinMax", s.PurlinSpacingMaxMm);
            Set("railMax", s.SideRailSpacingMaxMm);
            Set("postMax", s.GablePostSpacingMaxMm);
            Set("fly", s.FlyBraceSpacingMm);
            Set("colInner", s.ColumnInnerFlangeRestraintMm);
            Set("haunch", s.HaunchLengthRatio * 100);

            chkGrids.IsChecked = o.CreateGrids;
            chkFrames.IsChecked = o.CreateFrames;
            chkPurlins.IsChecked = o.CreatePurlins;
            chkRails.IsChecked = o.CreateSideRails;
            chkPosts.IsChecked = o.CreateGablePosts;
            chkBracing.IsChecked = o.CreateBracing;
            chkFootings.IsChecked = o.CreateFootings;
            chkBases.IsChecked = o.CreateColumnBases;
            chkJoints.IsChecked = o.CreateEavesJoints;
            chkApex.IsChecked = o.CreateApexJoints;
            chkCleats.IsChecked = o.CreatePurlinCleats;
            txtFootingDepth.Text = o.FootingTopDepthMm.ToString("0", Fr);
            if (o.FootingType != null) cmbFooting.SelectedItem = o.FootingType;
            if (cmbFooting.SelectedItem == null && cmbFooting.Items.Count > 0) cmbFooting.SelectedIndex = 0;
        }

        private bool ReadFromUi(out HangarSettings s, out HangarGenerationOptions o, List<string> errors)
        {
            s = Settings.Clone();
            o = Options.Clone();
            s.SpanMm = Number("span", "Portee", errors) * 1000;
            s.BayCount = (int)Math.Round(Number("bays", "Nombre de travees", errors));
            s.BaySpacingMm = Number("bay", "Entraxe", errors) * 1000;
            s.EavesHeightMm = Number("height", "Hauteur", errors) * 1000;
            s.RoofPitchDeg = Number("pitch", "Pente", errors);
            s.BaseKind = ((ComboBox)_fields["base"]).SelectedIndex == 1 ? SupportKind.Fixed : SupportKind.Pinned;
            if (Enum.TryParse(Choice("grade"), out SteelGrade grade)) s.Grade = grade;
            s.ColumnSection = Choice("column");
            s.RafterSection = Choice("rafter");
            s.PurlinSection = Choice("purlin");
            s.EavesBeamSection = Choice("eaves");
            s.SideRailSection = Choice("rail");
            s.GablePostSection = Choice("post");
            s.BracingRodDiameterMm = Number("rod", "Tirants", errors);
            s.AnchorGrade = (AnchorBoltGrade)Math.Max(0, ((ComboBox)_fields["anchor"]).SelectedIndex);
            s.FoundationConcreteFckMPa = Number("fck", "Beton de fondation", errors);
            s.JointBoltGrade = (BoltGrade)Math.Max(0, ((ComboBox)_fields["bolts"]).SelectedIndex);
            s.HaunchDepthMm = Number("haunchDepth", "Hauteur de jarret", errors);
            s.ApexHaunchDepthMm = Number("apexHaunch", "Jarret de faitage", errors);
            s.RoofDeadLoadKNm2 = Number("g", "G", errors);
            s.SnowGroundKNm2 = Number("sk", "s_k", errors);
            s.WindPeakPressureKNm2 = Number("qp", "q_p", errors);
            s.CpeWindwardWall = Number("cpeD", "c_pe D", errors);
            s.CpeLeewardWall = Number("cpeE", "c_pe E", errors);
            s.CpeRoof = Number("cpeRoof", "c_pe toiture", errors);
            s.CpiPositive = Number("cpiPos", "c_pi surpression", errors);
            s.CpiNegative = Number("cpiNeg", "c_pi depression", errors);
            s.PurlinSpacingMaxMm = Number("purlinMax", "Entraxe des pannes", errors);
            s.SideRailSpacingMaxMm = Number("railMax", "Entraxe des lisses", errors);
            s.GablePostSpacingMaxMm = Number("postMax", "Entraxe des potelets", errors);
            s.FlyBraceSpacingMm = Number("fly", "Bracons", errors);
            s.ColumnInnerFlangeRestraintMm = Number("colInner", "Maintien interieur", errors);
            s.HaunchLengthRatio = Number("haunch", "Jarret", errors) / 100;

            o.CreateGrids = chkGrids.IsChecked == true;
            o.CreateFrames = chkFrames.IsChecked == true;
            o.CreatePurlins = chkPurlins.IsChecked == true;
            o.CreateSideRails = chkRails.IsChecked == true;
            o.CreateGablePosts = chkPosts.IsChecked == true;
            o.CreateBracing = chkBracing.IsChecked == true;
            o.CreateFootings = chkFootings.IsChecked == true && cmbFooting.SelectedItem != null;
            o.CreateColumnBases = chkBases.IsChecked == true;
            o.CreateEavesJoints = chkJoints.IsChecked == true;
            o.CreateApexJoints = chkApex.IsChecked == true;
            o.CreatePurlinCleats = chkCleats.IsChecked == true;
            o.FootingType = cmbFooting.SelectedItem as string;
            o.FootingTopDepthMm = ParseNumber(txtFootingDepth.Text, "Arase des semelles", errors);

            if (errors.Count == 0)
            {
                string invalid = s.Validate();
                if (invalid != null) errors.Add(invalid);
            }
            return errors.Count == 0;
        }

        private string Choice(string key) => ((ComboBox)_fields[key]).SelectedItem as string;

        private double Number(string key, string label, List<string> errors) =>
            ParseNumber(((TextBox)_fields[key]).Text, label, errors);

        private static double ParseNumber(string text, string label, List<string> errors)
        {
            string normalized = (text ?? string.Empty).Trim().Replace(" ", string.Empty).Replace(',', '.');
            if (double.TryParse(normalized, NumberStyles.Float, CultureInfo.InvariantCulture, out double value)) return value;
            errors.Add(label + " : nombre attendu.");
            return 0;
        }

        // ------------------------------------------------------------------ calcul

        private bool Calculate(bool reportErrors, bool optimize = false)
        {
            var errors = new List<string>();
            if (!ReadFromUi(out HangarSettings s, out HangarGenerationOptions o, errors))
            {
                txtStatus.Text = string.Join(" ", errors);
                txtStatus.Foreground = Brushes.Firebrick;
                if (reportErrors) MessageBox.Show(this, string.Join(Environment.NewLine, errors), "Saisie incomplete",
                                                  MessageBoxButton.OK, MessageBoxImage.Warning);
                return false;
            }
            try
            {
                Mouse_Wait(true);
                Result = optimize ? HangarDesignModule.Optimize(s) : HangarDesignModule.Design(s);
            }
            catch (Exception ex)
            {
                txtStatus.Text = "Calcul impossible : " + ex.Message;
                txtStatus.Foreground = Brushes.Firebrick;
                return false;
            }
            finally
            {
                Mouse_Wait(false);
            }
            Settings = Result.Settings;
            Options = o;
            if (optimize) WriteToUi(Settings, Options);
            ShowResult();
            return true;
        }

        private void Mouse_Wait(bool wait)
        {
            Cursor = wait ? System.Windows.Input.Cursors.Wait : null;
        }

        private void ShowResult()
        {
            var rows = new List<HangarCheckRow>();
            AddRows(rows, "Portique", Result.FrameChecks);
            AddRows(rows, "Poteaux", Result.Columns.Checks);
            AddRows(rows, "Traverses", Result.Rafters.Checks);
            AddRows(rows, "Pannes", Result.Purlins.Checks);
            foreach (var m in Result.SecondaryMembers) AddRows(rows, m.Role, m.Checks);
            if (Result.ColumnBase != null) AddRows(rows, "Pied de poteau", Result.ColumnBase.Checks);
            if (Result.EavesJoint != null) AddRows(rows, "Jarret", Result.EavesJoint.Checks);
            if (Result.ApexJoint != null) AddRows(rows, "Faitage", Result.ApexJoint.Checks);
            if (Result.PurlinCleat != null) AddRows(rows, "Echantignolle", Result.PurlinCleat.Checks);
            grdChecks.ItemsSource = rows;

            var sb = new StringBuilder();
            sb.AppendLine(string.Format(Fr, "Poteaux {0} : taux {1:N2}", Result.Columns.Section, Result.Columns.MaxUtilization));
            sb.AppendLine(string.Format(Fr, "Traverses {0} : taux {1:N2}", Result.Rafters.Section, Result.Rafters.MaxUtilization));
            sb.AppendLine(string.Format(Fr, "Pannes {0} : taux {1:N2}", Result.Purlins.Section, Result.Purlins.MaxUtilization));
            foreach (var m in Result.SecondaryMembers)
                sb.AppendLine(string.Format(Fr, "{0} {1} : taux {2:N2}", m.Role, m.Section, m.MaxUtilization));
            if (Result.ColumnBase != null)
                sb.AppendLine("Pied : " + Result.ColumnBase.Geometry.Description);
            if (Result.EavesJoint != null)
                sb.AppendLine(string.Format(Fr, "Jarret : {0} ; M_j,Rd = {1:N0} kN.m", Result.EavesJoint.Geometry.Description, Result.EavesJoint.MjRdHoggingKNm));
            if (Result.ApexJoint != null)
                sb.AppendLine(string.Format(Fr, "Faitage : {0} ; M_j,Rd = {1:N0} kN.m", Result.ApexJoint.Geometry.Description, Result.ApexJoint.MjRdGravityKNm));
            if (Result.PurlinCleat != null)
                sb.AppendLine("Echantignolle : " + Result.PurlinCleat.Geometry.Description);
            sb.AppendLine(string.Format(Fr, "alpha_cr = {0:N1}", Result.AlphaCr));
            sb.AppendLine(string.Format(Fr, "Acier portiques + pannes : {0:N0} kg ({1:N1} kg/m2)",
                Result.SteelMassKg, Result.SteelMassKg / (Settings.SpanMm * Settings.LengthMm / 1e6)));
            sb.AppendLine(string.Format(Fr, "{0} barres, {1} semelles, {2} noeuds d'assemblage",
                Result.Layout.Members.Count, Result.Layout.Footings.Count, Result.Layout.Connections.Count));
            txtSummary.Text = sb.ToString();

            bool ok = Result.IsValid;
            txtStatus.Text = ok
                ? "Toutes les verifications sont satisfaites."
                : "Des verifications ne sont pas satisfaites : changer les profiles ou utiliser « Optimiser les profiles ».";
            txtStatus.Foreground = ok ? Brushes.DarkGreen : Brushes.Firebrick;
            DrawFrame();
        }

        private static void AddRows(List<HangarCheckRow> rows, string member, IEnumerable<CheckResult> checks)
        {
            foreach (CheckResult c in checks)
            {
                bool info = c.Status == CheckStatus.NotApplicable;
                rows.Add(new HangarCheckRow
                {
                    Barre = member,
                    Verification = c.Description,
                    Article = c.Clause,
                    Sollicitation = info ? string.Empty : c.Demand.ToString(),
                    Resistance = info ? string.Empty : c.Resistance.ToString(),
                    Taux = info || c.Clause.StartsWith("5.5.2") ? string.Empty : c.Utilization.ToString("0.00", Fr),
                    Etat = c.StatusLabel,
                    Check = c
                });
            }
        }

        private void OnCheckSelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            var row = grdChecks.SelectedItem as HangarCheckRow;
            if (row == null) return;
            CheckResult c = row.Check;
            var sb = new StringBuilder();
            sb.AppendLine(c.Description);
            sb.AppendLine(c.Code + " art. " + c.Clause);
            if (!string.IsNullOrEmpty(c.Equation)) sb.AppendLine(c.Equation);
            if (!string.IsNullOrEmpty(c.GoverningCombination)) sb.AppendLine("Combinaison : " + c.GoverningCombination);
            if (!string.IsNullOrEmpty(c.Comment)) sb.AppendLine(c.Comment);
            foreach (var input in c.Inputs) sb.AppendLine("  " + input.Key + " = " + input.Value);
            txtDetail.Text = sb.ToString();
        }

        // ----------------------------------------------------------------- dessin

        private void DrawFrame()
        {
            cnvFrame.Children.Clear();
            HangarSettings s = Settings;
            double w = cnvFrame.ActualWidth > 0 ? cnvFrame.ActualWidth : 370;
            double h = cnvFrame.ActualHeight > 0 ? cnvFrame.ActualHeight : 300;
            double margin = 30;
            double scale = Math.Min((w - 2 * margin) / s.SpanMm, (h - 2 * margin) / s.RidgeHeightMm);
            Func<double, double, Point> P = (x, y) => new Point(margin + x * scale, h - margin - y * scale);

            Brush colBrush = UtilisationBrush(Result.Columns);
            Brush rafBrush = UtilisationBrush(Result.Rafters);
            Line(P(0, 0), P(0, s.EavesHeightMm), colBrush, 4);
            Line(P(s.SpanMm, 0), P(s.SpanMm, s.EavesHeightMm), colBrush, 4);
            Line(P(0, s.EavesHeightMm), P(s.SpanMm / 2, s.RidgeHeightMm), rafBrush, 4);
            Line(P(s.SpanMm / 2, s.RidgeHeightMm), P(s.SpanMm, s.EavesHeightMm), rafBrush, 4);

            // Jarrets.
            double hl = s.HaunchLengthRatio * s.SpanMm;
            double hd = Math.Max(SectionCatalog.Get(s.RafterSection).HeightMm, 300);
            foreach (int side in new[] { 0, 1 })
            {
                double x0 = side == 0 ? 0 : s.SpanMm;
                double dir = side == 0 ? 1 : -1;
                var poly = new Polygon
                {
                    Fill = new SolidColorBrush(Color.FromArgb(80, 120, 120, 120)),
                    Points = new PointCollection
                    {
                        P(x0, s.EavesHeightMm),
                        P(x0 + dir * hl, s.EavesHeightMm + hl * Math.Tan(s.PitchRad)),
                        P(x0, s.EavesHeightMm - hd)
                    }
                };
                cnvFrame.Children.Add(poly);
            }

            // Pannes.
            foreach (double t in Result.Layout.PurlinStations)
            {
                foreach (int side in new[] { 0, 1 })
                {
                    double x = side == 0 ? t * s.SpanMm / 2 : s.SpanMm - t * s.SpanMm / 2;
                    double y = s.EavesHeightMm + t * s.RiseMm;
                    Point pt = P(x, y);
                    var r = new Rectangle { Width = 5, Height = 5, Fill = Brushes.SteelBlue };
                    Canvas.SetLeft(r, pt.X - 2.5);
                    Canvas.SetTop(r, pt.Y - 6);
                    cnvFrame.Children.Add(r);
                }
            }

            // Appuis.
            foreach (double x in new[] { 0.0, s.SpanMm })
            {
                Point b = P(x, 0);
                var tri = new Polygon
                {
                    Fill = s.BaseKind == SupportKind.Fixed ? Brushes.DimGray : Brushes.White,
                    Stroke = Brushes.DimGray,
                    Points = new PointCollection { b, new Point(b.X - 7, b.Y + 10), new Point(b.X + 7, b.Y + 10) }
                };
                cnvFrame.Children.Add(tri);
            }

            Label(P(s.SpanMm / 2, 0), string.Format(Fr, "{0:N2} m", s.SpanMm / 1000), 0, 4);
            Label(P(0, s.EavesHeightMm / 2), string.Format(Fr, "{0:N2} m", s.EavesHeightMm / 1000), 6, 0);
            Label(P(s.SpanMm / 2, s.RidgeHeightMm), string.Format(Fr, "{0:N1} deg", s.RoofPitchDeg), -20, -22);
            Label(P(s.SpanMm * 0.75, s.EavesHeightMm / 2), Result.Columns.Section + " / " + Result.Rafters.Section, -70, 0);
        }

        private static Brush UtilisationBrush(MemberDesign m)
        {
            if (!m.IsValid) return Brushes.Firebrick;
            return m.MaxUtilization > 0.9 ? Brushes.DarkOrange : Brushes.SeaGreen;
        }

        private void Line(Point a, Point b, Brush brush, double thickness)
        {
            cnvFrame.Children.Add(new System.Windows.Shapes.Line
            {
                X1 = a.X, Y1 = a.Y, X2 = b.X, Y2 = b.Y, Stroke = brush, StrokeThickness = thickness,
                StrokeStartLineCap = PenLineCap.Round, StrokeEndLineCap = PenLineCap.Round
            });
        }

        private void Label(Point at, string text, double dx, double dy)
        {
            var t = new TextBlock { Text = text, FontSize = 11, Foreground = Brushes.Black };
            Canvas.SetLeft(t, at.X + dx);
            Canvas.SetTop(t, at.Y + dy);
            cnvFrame.Children.Add(t);
        }

        // ---------------------------------------------------------------- boutons

        private void OnCalculateClick(object sender, RoutedEventArgs e) => Calculate(true);

        private void OnOptimizeClick(object sender, RoutedEventArgs e) => Calculate(true, optimize: true);

        private void OnGenerateClick(object sender, RoutedEventArgs e)
        {
            if (!Calculate(true)) return;
            if (!Result.IsValid)
            {
                MessageBoxResult answer = MessageBox.Show(this,
                    "Certaines verifications ne sont pas satisfaites." + Environment.NewLine +
                    "Generer quand meme le modele (par exemple pour une esquisse) ?",
                    "Hangar non conforme", MessageBoxButton.YesNo, MessageBoxImage.Warning);
                if (answer != MessageBoxResult.Yes) return;
            }
            DialogResult = true;
            Close();
        }

        private void OnExportClick(object sender, RoutedEventArgs e)
        {
            if (Result == null && !Calculate(true)) return;
            var dialog = new Microsoft.Win32.SaveFileDialog
            {
                Title = "Exporter la note de calcul",
                FileName = "note-de-calcul-hangar-DanCI.txt",
                DefaultExt = ".txt",
                Filter = "Fichier texte (*.txt)|*.txt"
            };
            if (dialog.ShowDialog(this) != true) return;
            try
            {
                var header = new ReportHeader
                {
                    StructuralCode = "EN 1993-1-1:2005, EN 1990, EN 1991-1-3, EN 1991-1-4",
                    NationalAnnex = "Annexes Nationales francaises (coefficients partiels)"
                };
                System.IO.File.WriteAllText(dialog.FileName, HangarReport.Build(header, Result), new UTF8Encoding(true));
                MessageBox.Show(this, "Fichier enregistre :" + Environment.NewLine + dialog.FileName,
                                "Export", MessageBoxButton.OK, MessageBoxImage.Information);
            }
            catch (Exception ex)
            {
                MessageBox.Show(this, ex.Message, "Enregistrement impossible", MessageBoxButton.OK, MessageBoxImage.Error);
            }
        }

        private void OnCloseClick(object sender, RoutedEventArgs e)
        {
            DialogResult = false;
            Close();
        }
    }
}

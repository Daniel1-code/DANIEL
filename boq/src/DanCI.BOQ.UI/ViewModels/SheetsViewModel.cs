using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Globalization;
using System.Linq;
using System.Windows;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using DanCI.BOQ.Core.Model;
using DanCI.BOQ.Core.Sheets;
using DanCI.BOQ.UI.Mvvm;

namespace DanCI.BOQ.UI.ViewModels
{
    /// <summary>Une ligne de l'apercu du cartouche.</summary>
    public sealed class TitleFieldRow
    {
        public string Field { get; set; }
        public string Value { get; set; }
        public bool IsEmpty => Value == SheetDesign.Empty;
        public string ValueColor => IsEmpty ? "#FFFFC233" : "#FFE8F1FF";
    }

    /// <summary>Un modele de feuille propose.</summary>
    public sealed class SheetModelChoice
    {
        public SheetModel Model { get; set; }
        public string Name { get; set; }
        public string Description { get; set; }
        public string Accent { get; set; }
        public override string ToString() => Name;
    }

    /// <summary>Une couleur proposee (0.249.0) ; Hex vide = couleur du modele.</summary>
    public sealed class SheetColorChoice
    {
        public string Name { get; set; }
        public string Hex { get; set; }
        public string Swatch => string.IsNullOrEmpty(Hex) ? "#00000000" : Hex;
        public override string ToString() => Name;
    }

    /// <summary>
    /// Onglet « Mise en feuille » (0.247.0, modeles 0.248.0) : plans, coupes, elevations et vue 3D mis en feuille,
    /// a l'echelle et centres, avec le cartouche DanCI en bande a droite ; apercu dessine de la feuille.
    /// </summary>
    public sealed class SheetsViewModel : ObservableObject
    {
        private readonly Func<ProjectInfo> info;
        private string format = "A3";
        private string scale = Auto;
        private SheetModelChoice model;
        private bool plans = true, sections = true, createSections = true, elevations = true, view3D = true, allViews = true, mixKinds;
        private string resultTitle = string.Empty, problems = string.Empty, missing = string.Empty;
        private ImageSource previewImage;
        public const string Auto = "Auto";

        // 0.249.0 : couleurs, degrades, vignette 3D, vues DanCI, nomenclatures, ferraillage.
        private SheetColorChoice accentChoice, darkChoice;
        private string accentHex = string.Empty, darkHex = string.Empty;
        private bool gradient = true, titleView3D = true, danciViews, schedules, barTable;

        public IReadOnlyList<SheetColorChoice> AccentChoices { get; } = new[]
        {
            new SheetColorChoice { Name = "Couleur du modèle" },
            new SheetColorChoice { Name = "Cyan", Hex = "#00B4D8" }, new SheetColorChoice { Name = "Bleu électrique", Hex = "#2F6FED" },
            new SheetColorChoice { Name = "Turquoise", Hex = "#0FA3A3" }, new SheetColorChoice { Name = "Vert néon", Hex = "#21C47B" },
            new SheetColorChoice { Name = "Violet", Hex = "#7B5CFF" }, new SheetColorChoice { Name = "Magenta", Hex = "#E0399B" },
            new SheetColorChoice { Name = "Orange", Hex = "#FF6A13" }, new SheetColorChoice { Name = "Rouge", Hex = "#E63946" },
            new SheetColorChoice { Name = "Or", Hex = "#C9A227" }
        };

        public IReadOnlyList<SheetColorChoice> DarkChoices { get; } = new[]
        {
            new SheetColorChoice { Name = "Couleur du modèle" },
            new SheetColorChoice { Name = "Bleu nuit", Hex = "#0E2236" }, new SheetColorChoice { Name = "Anthracite", Hex = "#1E1F24" },
            new SheetColorChoice { Name = "Ardoise", Hex = "#2B3440" }, new SheetColorChoice { Name = "Vert forêt", Hex = "#10302A" },
            new SheetColorChoice { Name = "Violet nuit", Hex = "#1F1640" }, new SheetColorChoice { Name = "Bordeaux", Hex = "#3A1220" },
            new SheetColorChoice { Name = "Noir", Hex = "#000000" }
        };

        public SheetColorChoice AccentChoice
        {
            get => accentChoice;
            set { if (value != null && Set(ref accentChoice, value)) AccentHex = value.Hex ?? string.Empty; }
        }

        public SheetColorChoice DarkChoice
        {
            get => darkChoice;
            set { if (value != null && Set(ref darkChoice, value)) DarkHex = value.Hex ?? string.Empty; }
        }

        /// <summary>Accent libre « #RRGGBB » (vide = modele).</summary>
        public string AccentHex { get => accentHex; set { if (Set(ref accentHex, value ?? string.Empty)) { RefreshPreview(); Raise(nameof(ColorHint)); } } }
        public string DarkHex { get => darkHex; set { if (Set(ref darkHex, value ?? string.Empty)) { RefreshPreview(); Raise(nameof(ColorHint)); } } }

        public string ColorHint
        {
            get
            {
                var bad = new List<string>();
                if (!string.IsNullOrWhiteSpace(accentHex) && SheetDesign.NormalizeHex(accentHex) == null) bad.Add("accent");
                if (!string.IsNullOrWhiteSpace(darkHex) && SheetDesign.NormalizeHex(darkHex) == null) bad.Add("foncée");
                return bad.Count == 0 ? string.Empty : "Couleur " + string.Join(" et ", bad) + " illisible : écrivez-la sous la forme #RRGGBB (ex. #00B4D8). Couleur du modèle utilisée.";
            }
        }

        public bool Gradient { get => gradient; set { if (Set(ref gradient, value)) RefreshPreview(); } }
        public bool TitleView3D { get => titleView3D; set { if (Set(ref titleView3D, value)) RefreshPreview(); } }
        public bool DanciViews { get => danciViews; set => Set(ref danciViews, value); }
        public bool Schedules { get => schedules; set => Set(ref schedules, value); }
        public bool BarTable { get => barTable; set => Set(ref barTable, value); }

        public SheetsViewModel(Func<ProjectInfo> info, Action<SheetOptions, ProjectInfo> create, Action<ProjectInfo, SheetOptions> update)
        {
            this.info = info;
            Models = SheetDesign.Palettes.Select(kv => new SheetModelChoice { Model = kv.Key, Name = kv.Value.Name, Description = kv.Value.Description, Accent = kv.Value.Accent }).ToList();
            model = Models[0];
            accentChoice = AccentChoices[0];
            darkChoice = DarkChoices[0];
            CreateCommand = new RelayCommand(_ => { RefreshPreview(); create?.Invoke(Options(), Info()); }, _ => plans || sections || elevations || view3D || allViews || danciViews || schedules || barTable);
            UpdateCommand = new RelayCommand(_ => { RefreshPreview(); update?.Invoke(Info(), Options()); });
            RefreshCommand = new RelayCommand(_ => RefreshPreview());
            RefreshPreview();
        }

        public ICommand CreateCommand { get; }
        public ICommand UpdateCommand { get; }
        public ICommand RefreshCommand { get; }

        public IReadOnlyList<string> Formats { get; } = PaperFormat.All.Select(f => f.Name).ToList();
        public IReadOnlyList<string> Scales { get; } = new[] { Auto, "1:20", "1:50", "1:75", "1:100", "1:200", "1:500" };
        public IReadOnlyList<SheetModelChoice> Models { get; }
        /// <summary>0.248.0 : vues seules ou plusieurs par feuille.</summary>
        public IReadOnlyList<string> Layouts { get; } = new[] { LayoutAuto, LayoutGrouped, LayoutSingle };
        public const string LayoutAuto = "Auto : plans et 3D seuls, coupes et élévations regroupées";
        public const string LayoutGrouped = "Plusieurs vues par feuille (toutes les familles)";
        public const string LayoutSingle = "Une vue seule par feuille";
        private string layout = LayoutAuto;
        public string Layout { get => layout; set => Set(ref layout, value); }

        public string Format { get => format; set { if (Set(ref format, value)) { RefreshPreview(); Raise(nameof(FormatHint)); } } }
        public string Scale { get => scale; set => Set(ref scale, value); }
        public SheetModelChoice Model { get => model; set { if (value != null && Set(ref model, value)) RefreshPreview(); } }
        public bool Plans { get => plans; set => Set(ref plans, value); }
        public bool Sections { get => sections; set => Set(ref sections, value); }
        public bool CreateSections { get => createSections; set => Set(ref createSections, value); }
        public bool Elevations { get => elevations; set => Set(ref elevations, value); }
        public bool View3D { get => view3D; set => Set(ref view3D, value); }
        /// <summary>0.250.0 : toutes les vues du modele, rien n'est laisse.</summary>
        public bool AllViews { get => allViews; set => Set(ref allViews, value); }
        /// <summary>0.250.0 : types de vues melanges sur une meme feuille.</summary>
        public bool MixKinds { get => mixKinds; set => Set(ref mixKinds, value); }

        public string FormatHint
        {
            get
            {
                PaperFormat f = PaperFormat.Find(format);
                return f.WidthMm.ToString("0") + " × " + f.HeightMm.ToString("0") + " mm, paysage. Cartouche en bande à droite, du haut au bas du cadre (" +
                       SheetPlanner.StripWidth(f).ToString("0") + " mm de large). Marge de reliure 20 mm à gauche.";
            }
        }

        /// <summary>Apercu dessine de la feuille (modele, format, cartouche rempli).</summary>
        public ImageSource PreviewImage { get => previewImage; private set => Set(ref previewImage, value); }
        public ObservableCollection<TitleFieldRow> Preview { get; } = new ObservableCollection<TitleFieldRow>();
        public ObservableCollection<string> Results { get; } = new ObservableCollection<string>();
        public string ResultTitle { get => resultTitle; private set => Set(ref resultTitle, value); }
        public string Problems { get => problems; private set { if (Set(ref problems, value)) Raise(nameof(HasProblems)); } }
        public bool HasProblems => !string.IsNullOrEmpty(problems);
        public string Missing { get => missing; private set { if (Set(ref missing, value)) Raise(nameof(HasMissing)); } }
        public bool HasMissing => !string.IsNullOrEmpty(missing);
        public string LogosText { get; private set; } = string.Empty;

        public SheetOptions Options()
        {
            int? s = null;
            if (scale != null && scale.StartsWith("1:", StringComparison.Ordinal) && int.TryParse(scale.Substring(2), out int d) && d > 0) s = d;
            return new SheetOptions { Format = format, Scale = s, Plans = plans, Sections = sections, CreateSections = createSections, Elevations = elevations, View3D = view3D, Model = model.Model,
                                     Accent = SheetDesign.NormalizeHex(accentHex), Dark = SheetDesign.NormalizeHex(darkHex), Gradient = gradient, TitleView3D = titleView3D,
                                     DanciViews = danciViews, Schedules = schedules, BarTable = barTable, AllViews = allViews, MixKinds = mixKinds,
                                     Layout = layout == LayoutGrouped ? SheetLayout.Grouped : layout == LayoutSingle ? SheetLayout.Single : SheetLayout.Auto };
        }

        private ProjectInfo Info()
        {
            try { return info?.Invoke() ?? new ProjectInfo(); }
            catch (Exception) { return new ProjectInfo(); }
        }

        /// <summary>Apercu de ce que DanCI dessinera (feuille type « P01 »).</summary>
        public void RefreshPreview()
        {
            ProjectInfo i = Info();
            SheetLook look = model == null ? new SheetLook() : Options().Look;
            SheetDrawing d = SheetDesign.Build(i, "P01", "Plan du rez-de-chaussée", "1:100", PaperFormat.Find(format), look, DateTime.Today);
            Preview.Clear();
            foreach (var (field, value) in d.Fields) Preview.Add(new TitleFieldRow { Field = field, Value = value });
            Missing = d.Missing.Count == 0 ? string.Empty : "Vides (affichés « — ») : " + string.Join(", ", d.Missing) + ". Complétez-les dans Paramètres › Identité du projet et fiches.";
            var logos = new List<string>
            {
                string.IsNullOrWhiteSpace(i.Company?.Logo) ? "logo du bureau d'études / de l'entreprise : aucun (Paramètres › fiche entreprise)" : "logo du bureau d'études / de l'entreprise : " + System.IO.Path.GetFileName(i.Company.Logo) + (System.IO.File.Exists(i.Company.Logo) ? string.Empty : " (INTROUVABLE)")
            };
            if (d.Dropped.Count > 0) logos.Add("omis faute de place en " + format + " : " + string.Join(", ", d.Dropped));
            LogosText = string.Join(" · ", logos);
            Raise(nameof(LogosText));
            try { PreviewImage = Render(d); }
            catch (Exception) { PreviewImage = null; }
        }

        private static Brush BrushOf(string hex)
        {
            try { var b = new SolidColorBrush((Color)ColorConverter.ConvertFromString(hex)); b.Freeze(); return b; }
            catch (FormatException) { return Brushes.Black; }
        }

        /// <summary>Dessine la feuille (papier blanc, 1 unite = 1 mm, axe Y retourne) pour la fenetre.</summary>
        private static ImageSource Render(SheetDrawing d)
        {
            double w = d.Format.WidthMm, h = d.Format.HeightMm;
            var group = new DrawingGroup();
            using (DrawingContext dc = group.Open())
            {
                dc.DrawRectangle(Brushes.White, null, new Rect(0, 0, w, h));
                // Zone des vues : un batiment schematique pour juger l'equilibre de la feuille.
                PaperRect area = SheetPlanner.DrawingAreas(d.Format).OrderByDescending(a => a.W * a.H).FirstOrDefault();
                if (area.W > 0)
                {
                    var ghost = new Pen(BrushOf("#B8C4D0"), 0.6) { DashStyle = new DashStyle(new double[] { 4, 3 }, 0) };
                    double bw = area.W * 0.55, bh = area.H * 0.5, bx = area.X + (area.W - bw) / 2, by = area.Y + (area.H - bh) / 2;
                    dc.DrawRectangle(null, ghost, new Rect(bx, h - by - bh, bw, bh));
                    dc.DrawLine(ghost, new Point(bx + bw * 0.4, h - by), new Point(bx + bw * 0.4, h - by - bh));
                    dc.DrawLine(ghost, new Point(bx, h - by - bh * 0.55), new Point(bx + bw, h - by - bh * 0.55));
                }
                foreach (DrawFill f in d.Fills)
                {
                    if (f.Points.Count < 3) continue;
                    var geo = new StreamGeometry();
                    using (StreamGeometryContext g = geo.Open())
                    {
                        g.BeginFigure(new Point(f.Points[0].X, h - f.Points[0].Y), true, true);
                        g.PolyLineTo(f.Points.Skip(1).Select(p => new Point(p.X, h - p.Y)).ToList(), false, false);
                    }
                    geo.Freeze();
                    dc.DrawGeometry(BrushOf(f.Color), null, geo);
                }
                foreach (DrawLine l in d.Lines)
                {
                    var pen = new Pen(BrushOf(l.Color), l.PaperEdge ? 0.3 : 0.12 + 0.13 * l.Weight);
                    dc.DrawLine(pen, new Point(l.X1, h - l.Y1), new Point(l.X2, h - l.Y2));
                }
                foreach (LogoSlot s in d.Logos)
                {
                    BitmapImage img = null;
                    try
                    {
                        if (System.IO.File.Exists(s.Path))
                        {
                            img = new BitmapImage();
                            img.BeginInit();
                            img.CacheOption = BitmapCacheOption.OnLoad;
                            img.UriSource = new Uri(s.Path, UriKind.Absolute);
                            img.EndInit();
                            img.Freeze();
                        }
                    }
                    catch (Exception) { img = null; }
                    if (img != null && img.PixelWidth > 0 && img.PixelHeight > 0)
                    {
                        double k = Math.Min(s.W / img.PixelWidth, s.H / img.PixelHeight);
                        double iw = img.PixelWidth * k, ih = img.PixelHeight * k;
                        dc.DrawImage(img, new Rect(s.X + (s.W - iw) / 2, h - s.Y - s.H + (s.H - ih) / 2, iw, ih));
                    }
                    else dc.DrawRectangle(null, new Pen(BrushOf("#B8C4D0"), 0.3), new Rect(s.X, h - s.Y - s.H, s.W, s.H));
                }
                // Case « Vue 3D » : un batiment isometrique schematique (DanCI y placera la vraie vue 3D).
                if (d.View3DSlot.HasValue)
                {
                    PaperRect r = d.View3DSlot.Value;
                    var pen = new Pen(BrushOf(d.Palette?.Line ?? "#2B3440"), 0.35);
                    double u = Math.Min(r.W / 5.2, r.H / 5.4), cx = r.X + r.W / 2, cy = h - (r.Y + r.H / 2);
                    // Plus x + y est grand, plus le point est proche (bas de l'image) : faces visibles x = 2, y = 2,4 et le toit.
                    Point P(double x, double y, double z) => new Point(cx + ((x - y) * 0.87 + 0.17) * u, cy + ((x + y) * 0.5 - z - 0.1) * u);
                    var faces = new[]
                    {
                        new[] { P(0, 2.4, 0), P(2, 2.4, 0), P(2, 2.4, 2), P(0, 2.4, 2) }, new[] { P(2, 0, 0), P(2, 2.4, 0), P(2, 2.4, 2), P(2, 0, 2) },
                        new[] { P(0, 0, 2), P(2, 0, 2), P(2, 2.4, 2), P(0, 2.4, 2) }
                    };
                    string[] shades = { "#C9D6E2", "#9FB3C6", "#E6EEF5" };
                    for (int fi = 0; fi < faces.Length; fi++)
                    {
                        var geo = new StreamGeometry();
                        using (StreamGeometryContext g = geo.Open()) { g.BeginFigure(faces[fi][0], true, true); g.PolyLineTo(faces[fi].Skip(1).ToList(), true, false); }
                        geo.Freeze();
                        dc.DrawGeometry(BrushOf(shades[fi]), pen, geo);
                    }
                }
                var arial = new Typeface(new FontFamily("Arial"), FontStyles.Normal, FontWeights.Normal, FontStretches.Normal);
                var arialBold = new Typeface(new FontFamily("Arial"), FontStyles.Normal, FontWeights.Bold, FontStretches.Normal);
                foreach (DrawText t in d.Texts)
                {
                    // Hauteur de texte Revit = hauteur des majuscules ; em ≈ 1,4 × cette hauteur.
                    var ft = new FormattedText(t.Text, CultureInfo.GetCultureInfo("fr-FR"), FlowDirection.LeftToRight, t.Bold ? arialBold : arial, t.SizeMm * 1.4, BrushOf(t.Color), 1.0);
                    dc.DrawText(ft, new Point(t.X, h - t.YTop - t.SizeMm * 0.25));
                }
            }
            group.Freeze();
            var image = new DrawingImage(group);
            image.Freeze();
            return image;
        }

        /// <summary>Compte rendu de l'hote apres creation ou mise a jour.</summary>
        public void SetResult(string title, IEnumerable<string> sheets, IEnumerable<string> problemList, IEnumerable<string> missingList)
        {
            ResultTitle = title ?? string.Empty;
            Results.Clear();
            foreach (string s in sheets ?? Enumerable.Empty<string>()) Results.Add(s);
            List<string> p = (problemList ?? Enumerable.Empty<string>()).ToList();
            Problems = p.Count == 0 ? string.Empty : "• " + string.Join(Environment.NewLine + "• ", p);
            List<string> m = (missingList ?? Enumerable.Empty<string>()).ToList();
            if (m.Count > 0) Missing = "Vides (affichés « — ») : " + string.Join(", ", m) + ". Complétez-les dans Paramètres › Identité du projet et fiches.";
        }
    }
}

using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Windows.Input;
using DanCI.BOQ.Core.Model;
using DanCI.BOQ.UI.Mvvm;
using DanCI.BOQ.UI.Themes;

namespace DanCI.BOQ.UI.ViewModels
{
    public sealed class BackgroundSwatch : ObservableObject
    {
        private bool isSelected;
        public string Name { get; set; }
        public string Color { get; set; }
        public string Brush => "#FF" + Color.TrimStart('#');

        /// <summary>Teinte des panneaux de l'apercu (0.183.0) : le fond eclairci, comme dans la fenetre.</summary>
        public string PanelBrush => Shade(0.10);

        /// <summary>Teinte de la barre de titre de l'apercu : le fond assombri.</summary>
        public string BarBrush => Shade(-0.35);

        /// <summary>Vrai quand cette teinte est la couleur choisie.</summary>
        public bool IsSelected
        {
            get => isSelected;
            set => Set(ref isSelected, value);
        }

        private string Shade(double k)
        {
            try
            {
                string h = Color.TrimStart('#');
                int r = Convert.ToInt32(h.Substring(0, 2), 16), g = Convert.ToInt32(h.Substring(2, 2), 16), b = Convert.ToInt32(h.Substring(4, 2), 16);
                int F(int c) => (int)Math.Round(k >= 0 ? c + (255 - c) * k : c * (1 + k));
                return "#FF" + F(r).ToString("X2") + F(g).ToString("X2") + F(b).ToString("X2");
            }
            catch (Exception)
            {
                return Brush;
            }
        }
    }

    /// <summary>Couleur d'accent proposee (0.207.0).</summary>
    public sealed class AccentSwatch : ObservableObject
    {
        private bool isSelected;
        public string Name { get; set; }
        public string Color { get; set; }
        public string Brush => "#FF" + Color.TrimStart('#');

        public bool IsSelected
        {
            get => isSelected;
            set => Set(ref isSelected, value);
        }
    }

    /// <summary>Theme complet (fond + accent) en une carte (0.207.0).</summary>
    public sealed class ThemeCard : ObservableObject
    {
        private bool isSelected;
        public string Name { get; set; }
        public string Description { get; set; }
        public string Background { get; set; }
        public string Accent { get; set; }
        public string BackgroundBrush => "#FF" + Background.TrimStart('#');
        public string PanelBrush => "#FF" + BackgroundShades.Derive(Background).Panel2.TrimStart('#');
        public string AccentBrush => "#FF" + Accent.TrimStart('#');

        public bool IsSelected
        {
            get => isSelected;
            set => Set(ref isSelected, value);
        }
    }

    /// <summary>
    /// Parametres > Interface : couleur de fond du logiciel (preference de l'utilisateur, tous projets).
    /// Changement visible tout de suite ; « Enregistrer » le garde pour les prochaines ouvertures.
    /// </summary>
    /// <summary>Pastille d'une couleur libre proposee.</summary>
    public sealed class ColorChip
    {
        public string Name { get; set; }
        public string Color { get; set; }
        public string Brush => "#FF" + Color.TrimStart('#');
    }

    /// <summary>
    /// 0.233.0 : une couleur libre de l'interface (icones, pictogrammes du ruban, texte, titres) : n'importe quel
    /// code #RRGGBB, ou vide pour les couleurs d'origine. Chaque choix s'applique et s'enregistre tout de suite.
    /// </summary>
    public sealed class ColorChoice : ObservableObject
    {
        private readonly Action changed;
        private string value;

        public ColorChoice(string title, string hint, string original, string value, Action changed)
        {
            Title = title;
            Hint = hint;
            Original = original;
            this.value = value ?? string.Empty;
            this.changed = changed;
            Chips = CustomColors.Presets.Select(p => new ColorChip { Name = p.Name, Color = p.Color }).ToList();
            PickCommand = new RelayCommand(p =>
            {
                if (p is ColorChip c)
                {
                    Value = c.Color;
                    changed();
                }
            });
            ApplyCommand = new RelayCommand(_ => changed());
            ResetCommand = new RelayCommand(_ =>
            {
                Value = string.Empty;
                changed();
            });
        }

        public string Title { get; }
        public string Hint { get; }
        /// <summary>Ce que donne « couleurs d'origine ».</summary>
        public string Original { get; }
        public IReadOnlyList<ColorChip> Chips { get; }
        public ICommand PickCommand { get; }
        public ICommand ApplyCommand { get; }
        public ICommand ResetCommand { get; }

        /// <summary>Code saisi (#RRGGBB) ; vide = couleurs d'origine.</summary>
        public string Value
        {
            get => value;
            set
            {
                if (Set(ref this.value, value ?? string.Empty))
                {
                    Raise(nameof(SampleBrush));
                    Raise(nameof(IsOriginal));
                    Raise(nameof(State));
                }
            }
        }

        public bool IsOriginal => string.IsNullOrWhiteSpace(value);

        public string State => IsOriginal ? Original : "Choisie : " + value;

        /// <summary>Echantillon (transparent = couleurs d'origine ; gris si le code est illisible).</summary>
        public string SampleBrush
        {
            get
            {
                if (IsOriginal) return "#00000000";
                return CustomColors.TryClean(value, out string c) ? "#FF" + c.TrimStart('#') : "#FF3A3A3A";
            }
        }
    }

    public sealed class InterfaceViewModel : ObservableObject
    {
        private string background;
        private string style;
        private string accent;
        private string font;
        private string message = string.Empty;
        private bool isError;

        public InterfaceViewModel()
        {
            background = ThemeColors.Settings.Background;
            accent = ThemeColors.Settings.Accent ?? InterfaceSettings.DefaultAccent;
            font = ThemeColors.Settings.Font ?? InterfaceSettings.DefaultFont;
            InterfaceSettings now = ThemeColors.Settings;
            IconColor = new ColorChoice("Icônes",
                "Pictogrammes du menu de gauche, tuile de la page ouverte et pastilles des boutons DanCI du ruban de Revit.",
                "Couleurs d'origine : une couleur par page", now.IconColor, Save);
            GlyphColor = new ColorChoice("Pictogrammes du ruban",
                "Le dessin blanc posé sur chaque pastille du ruban DanCI de Revit.",
                "Origine : blanc (foncé sur une pastille très claire)", now.GlyphColor, Save);
            TextColor = new ColorChoice("Écritures",
                "Texte courant de toutes les fenêtres DanCI. Les sous-titres et les notes prennent la même teinte, un peu fondue.",
                "Origine : texte du style choisi", now.TextColor, Save);
            TitleColor = new ColorChoice("Titres",
                "Titres des pages, des cartes et des niveaux.",
                "Origine : titres du style choisi", now.TitleColor, Save);
            CustomColorChoices = new[] { IconColor, GlyphColor, TextColor, TitleColor };
            // 0.235.0 : theme du ruban de Revit lui-meme.
            revitThemeOn = now.RevitThemeOn;
            revitFont = string.IsNullOrEmpty(now.RevitFont) ? RevitFontOriginal : now.RevitFont;
            RevitBackground = new ColorChoice("Fond du ruban", "Fond des onglets et des panneaux du ruban de Revit.", "Origine : fond du thème de Revit", now.RevitBackground, Save);
            RevitText = new ColorChoice("Écritures du ruban", "Noms des boutons, des onglets et des panneaux de Revit.", "Origine : texte du thème de Revit", now.RevitText, Save);
            RevitAccent = new ColorChoice("Onglet actif", "Onglet ouvert et titres des panneaux.", "Origine : couleur de Revit", now.RevitAccent, Save);
            RevitIcons = new ColorChoice("Icônes de Revit", "Toutes les icônes de Revit dans une seule couleur (dessin d'origine, nouvelle teinte). L'onglet DanCI garde ses propres couleurs.", "Origine : icônes de Revit en couleurs", now.RevitIcons, Save);
            RevitColorChoices = new[] { RevitBackground, RevitText, RevitAccent, RevitIcons };
            if (FontChoices == null) FontChoices = BuildFontChoices();
            RevitFontChoices = new[] { RevitFontOriginal }.Concat(FontChoices).ToList();
            ApplyDanciToRevitCommand = new RelayCommand(_ =>
            {
                RevitBackground.Value = "#0B1426";
                RevitText.Value = "#E6F1FF";
                RevitAccent.Value = BackgroundShades.Normalize(accent) ?? InterfaceSettings.DefaultAccent;
                RevitIcons.Value = "#BFEFFF";
                revitThemeOn = true;
                Raise(nameof(RevitThemeOn));
                Save();
            });
            ResetRevitCommand = new RelayCommand(_ =>
            {
                revitThemeOn = false;
                Raise(nameof(RevitThemeOn));
                Save();
            });
            ResetColorsCommand = new RelayCommand(_ =>
            {
                foreach (ColorChoice c in CustomColorChoices) c.Value = string.Empty;
                Save();
            });
            AccentSwatches = AccentShades.Presets.Select(p => new AccentSwatch { Name = p.Name, Color = p.Color }).ToList();
            ThemeCards = AccentShades.Themes.Select(t => new ThemeCard { Name = t.Name, Description = t.Description, Background = t.Background, Accent = t.Accent }).ToList();
            if (FontChoices == null) FontChoices = BuildFontChoices();
            PickAccentCommand = new RelayCommand(p =>
            {
                if (p is AccentSwatch a)
                {
                    Accent = a.Color;
                    Save();
                }
            });
            PickThemeCommand = new RelayCommand(p =>
            {
                if (p is ThemeCard t)
                {
                    Background = t.Background;
                    Accent = t.Accent;
                    Style = InterfaceSettings.Futuristic;
                    Save();
                }
            });
            ResetFontCommand = new RelayCommand(_ => Font = InterfaceSettings.DefaultFont);
            style = ThemeColors.Settings.IsClassic ? InterfaceSettings.Classic : InterfaceSettings.Futuristic;
            SetStyleCommand = new RelayCommand(p =>
            {
                Style = p as string == InterfaceSettings.Classic ? InterfaceSettings.Classic : InterfaceSettings.Futuristic;
                Save();
            });
            Swatches = BackgroundShades.Presets.Select(p => new BackgroundSwatch { Name = p.Name, Color = p.Color }).ToList();
            MarkSelected();
            PickCommand = new RelayCommand(p =>
            {
                if (p is BackgroundSwatch s)
                {
                    Background = s.Color;
                    Preview();
                }
            });
            SetLanguageCommand = new RelayCommand(p => SetLanguage(p as string));
            PreviewCommand = new RelayCommand(_ => Preview());
            SaveCommand = new RelayCommand(_ => Save());
            ResetCommand = new RelayCommand(_ =>
            {
                Background = InterfaceSettings.DefaultBackground;
                Accent = InterfaceSettings.DefaultAccent;
                Style = InterfaceSettings.Futuristic;
                Save();
            });
        }

        public ColorChoice IconColor { get; }
        public ColorChoice GlyphColor { get; }
        public ColorChoice TextColor { get; }
        public ColorChoice TitleColor { get; }

        /// <summary>0.233.0 : les quatre couleurs libres, dans l'ordre de la page.</summary>
        public IReadOnlyList<ColorChoice> CustomColorChoices { get; }

        public const string RevitFontOriginal = "Police de Revit (origine)";
        private bool revitThemeOn;
        private string revitFont;

        public ColorChoice RevitBackground { get; }
        public ColorChoice RevitText { get; }
        public ColorChoice RevitAccent { get; }
        public ColorChoice RevitIcons { get; }
        public IReadOnlyList<ColorChoice> RevitColorChoices { get; }
        public IReadOnlyList<string> RevitFontChoices { get; }
        public ICommand ApplyDanciToRevitCommand { get; }
        public ICommand ResetRevitCommand { get; }

        /// <summary>0.235.0 : applique le theme choisi au ruban de Revit lui-meme (decoche = Revit d'origine).</summary>
        public bool RevitThemeOn
        {
            get => revitThemeOn;
            set
            {
                if (Set(ref revitThemeOn, value)) Save();
            }
        }

        /// <summary>Police du ruban de Revit (« Police de Revit (origine) » = inchangee).</summary>
        public string RevitFont
        {
            get => revitFont;
            set
            {
                if (string.IsNullOrEmpty(value)) return;
                if (Set(ref revitFont, value)) Save();
            }
        }

        /// <summary>Remet icones, pictogrammes, texte et titres aux couleurs d'origine.</summary>
        public ICommand ResetColorsCommand { get; }

        public IReadOnlyList<BackgroundSwatch> Swatches { get; }
        public IReadOnlyList<AccentSwatch> AccentSwatches { get; }
        public IReadOnlyList<ThemeCard> ThemeCards { get; }

        /// <summary>Polices recommandees puis toutes les polices installees sur ce PC.</summary>
        public IReadOnlyList<string> FontChoices { get; }

        public ICommand PickAccentCommand { get; }
        public ICommand PickThemeCommand { get; }
        public ICommand ResetFontCommand { get; }

        /// <summary>Couleur d'accent saisie (#RRGGBB).</summary>
        public string Accent
        {
            get => accent;
            set
            {
                if (Set(ref accent, value))
                {
                    Raise(nameof(AccentSampleBrush));
                    MarkSelected();
                }
            }
        }

        public string AccentSampleBrush
        {
            get
            {
                string n = BackgroundShades.Normalize(accent);
                return n == null ? "#FF3A3A3A" : "#FF" + n.TrimStart('#');
            }
        }

        /// <summary>Police choisie : appliquee et enregistree des le choix dans la liste.</summary>
        public string Font
        {
            get => font;
            set
            {
                // Liste vide ou police absente : la liste peut renvoyer null, on garde le choix.
                string f = FontSet.Clean(value);
                if (f == null) return;
                if (Set(ref font, f))
                {
                    Raise(nameof(FontPreview));
                    Save();
                }
            }
        }

        /// <summary>Famille d'apercu de la police choisie.</summary>
        public System.Windows.Media.FontFamily FontPreview => new System.Windows.Media.FontFamily(FontSet.For(font).Body);

        private static IReadOnlyList<string> BuildFontChoices()
        {
            var list = new List<string>();
            var installed = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            try
            {
                foreach (System.Windows.Media.FontFamily f in System.Windows.Media.Fonts.SystemFontFamilies)
                {
                    string n = f.Source;
                    if (!string.IsNullOrWhiteSpace(n) && !n.Contains("#")) installed.Add(n);
                }
            }
            catch (Exception)
            {
                // Liste des polices illisible : on garde les recommandees.
            }
            foreach (string r in FontSet.Recommended)
            {
                if (installed.Count == 0 || installed.Contains(r) || r == InterfaceSettings.DefaultFont || r == "Bahnschrift Condensed") list.Add(r);
            }
            foreach (string n in installed.OrderBy(n => n, StringComparer.CurrentCultureIgnoreCase))
            {
                if (!list.Contains(n, StringComparer.OrdinalIgnoreCase)) list.Add(n);
            }
            return list;
        }

        /// <summary>Allume la teinte proposee qui correspond a la couleur saisie (aucune si personnalisee).</summary>
        private void MarkSelected()
        {
            if (Swatches == null) return;
            string n = (BackgroundShades.Normalize(background) ?? background ?? string.Empty).TrimStart('#');
            foreach (BackgroundSwatch sw in Swatches)
                sw.IsSelected = string.Equals((sw.Color ?? string.Empty).TrimStart('#'), n, StringComparison.OrdinalIgnoreCase);
            string a = (BackgroundShades.Normalize(accent) ?? accent ?? string.Empty).TrimStart('#');
            if (AccentSwatches != null)
                foreach (AccentSwatch sw in AccentSwatches)
                    sw.IsSelected = string.Equals(sw.Color.TrimStart('#'), a, StringComparison.OrdinalIgnoreCase);
            if (ThemeCards != null)
                foreach (ThemeCard t in ThemeCards)
                    t.IsSelected = string.Equals(t.Background.TrimStart('#'), n, StringComparison.OrdinalIgnoreCase) &&
                                   string.Equals(t.Accent.TrimStart('#'), a, StringComparison.OrdinalIgnoreCase);
        }
        public ICommand PickCommand { get; }
        public ICommand PreviewCommand { get; }

        /// <summary>0.239.0 : langue de l'interface (affichage seulement).</summary>
        public ICommand SetLanguageCommand { get; }
        // Pastilles « Français » / « English » : cocher l'une choisit la langue ; decocher la langue en cours la laisse cochee.
        public bool IsEnglish
        {
            get => ThemeColors.Settings.IsEnglish;
            set { if (value) SetLanguage(InterfaceSettings.English); else { Raise(nameof(IsEnglish)); Raise(nameof(IsFrench)); } }
        }

        public bool IsFrench
        {
            get => !ThemeColors.Settings.IsEnglish;
            set { if (value) SetLanguage(InterfaceSettings.French); else { Raise(nameof(IsEnglish)); Raise(nameof(IsFrench)); } }
        }

        private void SetLanguage(string code)
        {
            bool english = string.Equals(code, InterfaceSettings.English, StringComparison.OrdinalIgnoreCase);
            if (english == IsEnglish)
            {
                Report(english ? "L'interface est déjà en anglais." : "L'interface est déjà en français.", false);
                return;
            }
            try
            {
                InterfaceSettings s = ThemeColors.Settings.Clone();
                s.Language = english ? InterfaceSettings.English : InterfaceSettings.French;
                ThemeColors.Save(s);
            }
            catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException)
            {
                Report("Langue NON enregistrée : " + ex.Message, true);
                return;
            }
            Raise(nameof(IsEnglish));
            Raise(nameof(IsFrench));
            if (english)
            {
                DanCI.BOQ.UI.Localization.UiLanguage.TranslateAll();
                Report("Interface en anglais. Les fichiers, les calculs et les exports français ne changent pas. Ruban de Revit : en anglais au prochain démarrage de Revit.", false);
            }
            else
            {
                Report("Interface remise en français : fermez puis rouvrez la fenêtre DanCI. Ruban de Revit : en français au prochain démarrage de Revit.", false);
            }
        }
        public ICommand SaveCommand { get; }
        public ICommand ResetCommand { get; }
        public ICommand SetStyleCommand { get; }

        /// <summary>« futuriste » ou « classique ».</summary>
        public string Style
        {
            get => style;
            private set
            {
                if (Set(ref style, value))
                {
                    Raise(nameof(IsClassic));
                    Raise(nameof(IsFuturistic));
                }
            }
        }

        public bool IsClassic => style == InterfaceSettings.Classic;
        public bool IsFuturistic => !IsClassic;

        /// <summary>Couleur saisie (#RRGGBB).</summary>
        public string Background
        {
            get => background;
            set
            {
                if (Set(ref background, value))
                {
                    Raise(nameof(SampleBrush));
                    MarkSelected();
                }
            }
        }

        /// <summary>Echantillon de la couleur saisie (gris si elle n'est pas lisible).</summary>
        public string SampleBrush
        {
            get
            {
                string n = BackgroundShades.Normalize(background);
                return n == null ? "#FF3A3A3A" : "#FF" + n.TrimStart('#');
            }
        }

        public string Message
        {
            get => message;
            private set => Set(ref message, value);
        }

        public string MessageColor => isError ? "#FFFF4D6D" : "#FF21E6A1";

        public string FilePath => InterfaceSettingsStore.DefaultPath;

        private bool Preview()
        {
            string problem = BackgroundShades.Validate(background);
            if (problem != null)
            {
                Report(problem, true);
                return false;
            }
            string accentProblem = AccentShades.Validate(accent);
            if (accentProblem != null)
            {
                Report(accentProblem, true);
                return false;
            }
            if (CustomColorChoices != null)
            {
                foreach (ColorChoice c in CustomColorChoices.Concat(RevitColorChoices ?? new ColorChoice[0]))
                {
                    if (!CustomColors.TryClean(c.Value, out string clean))
                    {
                        Report(c.Title + " : « " + c.Value + " » n'est pas un code couleur. Format #RRGGBB, ex. #FF8A00 (ou laissez vide pour les couleurs d'origine).", true);
                        return false;
                    }
                    c.Value = clean;
                }
            }
            Background = BackgroundShades.Normalize(background);
            Accent = BackgroundShades.Normalize(accent);
            ThemeColors.Preview(Wanted());
            Report(IsClassic
                ? "Style classique appliqué (fond clair, contrôles Windows). Le tableau de bord et le panneau Diagramme restent sombres."
                : "Aperçu appliqué. Cliquez « Enregistrer » pour garder ce fond aux prochaines ouvertures.", false);
            return true;
        }

        /// <summary>Reglages tels que saisis sur la page.</summary>
        private InterfaceSettings Wanted()
        {
            InterfaceSettings s = ThemeColors.Settings.Clone();
            s.Background = background;
            s.Style = style;
            s.Accent = accent;
            s.Font = font;
            if (CustomColorChoices != null)
            {
                s.IconColor = IconColor.Value;
                s.GlyphColor = GlyphColor.Value;
                s.TextColor = TextColor.Value;
                s.TitleColor = TitleColor.Value;
            }
            if (RevitColorChoices != null)
            {
                s.RevitThemeOn = revitThemeOn;
                s.RevitBackground = RevitBackground.Value;
                s.RevitText = RevitText.Value;
                s.RevitAccent = RevitAccent.Value;
                s.RevitIcons = RevitIcons.Value;
                s.RevitFont = revitFont == RevitFontOriginal ? string.Empty : revitFont;
            }
            return s;
        }

        /// <summary>Avertissements de lisibilite des couleurs libres (texte, titres) sur le fond en cours.</summary>
        private string ReadabilityWarnings()
        {
            if (CustomColorChoices == null) return string.Empty;
            string night = ThemeColors.Shades.Night;
            var notes = new List<string>();
            string a = CustomColors.Readability("La couleur des écritures", TextColor.Value, night);
            string b = CustomColors.Readability("La couleur des titres", TitleColor.Value, night);
            if (a != null) notes.Add(a);
            if (b != null) notes.Add(b);
            return notes.Count == 0 ? string.Empty : " ATTENTION : " + string.Join(" ", notes);
        }

        private string ColorsSummary()
        {
            string revit = RevitColorChoices == null ? string.Empty
                : revitThemeOn ? " Thème de Revit ACTIVÉ : le ruban de Revit est recoloré (si rien ne change, redémarrez Revit)."
                               : string.Empty;
            return ColorsSummaryDanci() + revit;
        }

        private string ColorsSummaryDanci()
        {
            if (CustomColorChoices == null || CustomColorChoices.All(c => c.IsOriginal)) return string.Empty;
            return " Couleurs libres : " + string.Join(", ", CustomColorChoices.Where(c => !c.IsOriginal).Select(c => c.Title.ToLowerInvariant() + " " + c.Value)) +
                   (IconColor.IsOriginal && GlyphColor.IsOriginal ? "." : ". Ruban de Revit : les boutons DanCI sont redessinés tout de suite ; s'ils ne changent pas, redémarrez Revit.");
        }

        private void Save()
        {
            if (!Preview()) return;
            try
            {
                ThemeColors.Save(Wanted());
                string warn = ReadabilityWarnings();
                Report((IsClassic
                    ? "Style classique enregistré (fond clair, comme les premières versions) : toutes les fenêtres DanCI BOQ, tous vos projets. Le tableau de bord et le panneau Diagramme restent sombres. Les couleurs des statuts et des lots déjà affichés s'ajustent à la prochaine ouverture de la fenêtre."
                    : "Style futuriste enregistré : fond " + background + ", accent " + accent + ", police " + font + ". Toutes les fenêtres DanCI BOQ, tous vos projets.") + ColorsSummary() + warn, warn.Length > 0);
            }
            catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException)
            {
                Report("Fond appliqué mais NON enregistré : " + ex.Message, true);
            }
        }

        private void Report(string text, bool error)
        {
            isError = error;
            Message = text;
            Raise(nameof(MessageColor));
        }
    }
}

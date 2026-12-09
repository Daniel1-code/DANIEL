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
            AccentSwatches = AccentShades.Presets.Select(p => new AccentSwatch { Name = p.Name, Color = p.Color }).ToList();
            ThemeCards = AccentShades.Themes.Select(t => new ThemeCard { Name = t.Name, Description = t.Description, Background = t.Background, Accent = t.Accent }).ToList();
            FontChoices = BuildFontChoices();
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
            Background = BackgroundShades.Normalize(background);
            Accent = BackgroundShades.Normalize(accent);
            ThemeColors.Preview(background, style, accent, font);
            Report(IsClassic
                ? "Style classique appliqué (fond clair, contrôles Windows). Le tableau de bord et le panneau Diagramme restent sombres."
                : "Aperçu appliqué. Cliquez « Enregistrer » pour garder ce fond aux prochaines ouvertures.", false);
            return true;
        }

        private void Save()
        {
            if (!Preview()) return;
            try
            {
                ThemeColors.Save(background, style, accent, font);
                Report(IsClassic
                    ? "Style classique enregistré (fond clair, comme les premières versions) : toutes les fenêtres DanCI BOQ, tous vos projets. Le tableau de bord et le panneau Diagramme restent sombres. Les couleurs des statuts et des lots déjà affichés s'ajustent à la prochaine ouverture de la fenêtre."
                    : "Style futuriste enregistré : fond " + background + ", accent " + accent + ", police " + font + ". Toutes les fenêtres DanCI BOQ, tous vos projets.", false);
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

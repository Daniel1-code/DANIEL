using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using System.Text.Json;
using DanCI.BOQ.Core.Configuration;

namespace DanCI.BOQ.Core.Model
{
    /// <summary>
    /// Preferences d'affichage de l'utilisateur (toutes les fenetres DanCI BOQ, tous les projets) :
    /// %AppData%\DanCI\BOQ\interface.json. N'a aucun effet sur le BOQ, le PDF ou Excel.
    /// </summary>
    public sealed class InterfaceSettings
    {
        public const string DefaultBackground = "#070D1A";

        public const string Futuristic = "futuriste";
        public const string Classic = "classique";

        /// <summary>Couleur de fond #RRGGBB (style futuriste).</summary>
        public string Background { get; set; } = DefaultBackground;

        /// <summary>« futuriste » (sombre, par defaut) ou « classique » (clair, controles Windows, comme les premieres versions).</summary>
        public string Style { get; set; } = Futuristic;

        public bool IsClassic => string.Equals(Style, Classic, StringComparison.OrdinalIgnoreCase);

        public const string DefaultAccent = "#00E5FF";
        public const string DefaultFont = "Bahnschrift";

        /// <summary>0.207.0 : couleur d'accent #RRGGBB (titres, libelles, chiffres lumineux). Defaut : cyan neon.</summary>
        public string Accent { get; set; } = DefaultAccent;

        /// <summary>0.207.0 : police de l'interface (nom d'une police installee). Defaut : Bahnschrift.</summary>
        public string Font { get; set; } = DefaultFont;

        public static InterfaceSettings Default() => new InterfaceSettings();
    }

    /// <summary>Fond propose dans les parametres (tous sombres : le texte de l'interface est clair).</summary>
    public sealed class BackgroundPreset
    {
        public BackgroundPreset(string name, string color)
        {
            Name = name;
            Color = color;
        }

        public string Name { get; }
        public string Color { get; }
    }

    /// <summary>
    /// Nuances derivees d'une couleur de fond : fond de fenetre, panneaux, champs, filets.
    /// Calcul pur (texte #RRGGBB) ; le fond par defaut redonne exactement le theme d'origine.
    /// </summary>
    public sealed class BackgroundShades
    {
        public string Night { get; private set; }
        public string Strip { get; private set; }
        public string Field { get; private set; }
        public string Panel { get; private set; }
        public string Alternate { get; private set; }
        public string Panel2 { get; private set; }
        public string Select { get; private set; }
        public string Line { get; private set; }
        /// <summary>Haut du degrade du tableau de bord.</summary>
        public string Glow { get; private set; }

        /// <summary>Style classique : fond clair, comme les premieres versions (controles Windows).</summary>
        public static BackgroundShades Classic { get; } = new BackgroundShades
        {
            // 0.165.0 : fond gris-bleu plus marque pour que les cartes blanches ressortent (moins fade).
            // 0.210.0 : filets un peu plus soutenus (contours plus nets).
            Night = "#E6ECF4", Strip = "#DCE5EF", Field = "#FFFFFF", Panel = "#FFFFFF", Alternate = "#F3F7FC",
            Panel2 = "#E2EAF4", Select = "#C4DEF6", Line = "#A7B6CA", Glow = "#E6ECF4"
        };

        /// <summary>Luminance relative maximale acceptee (au-dela, le texte clair devient illisible).</summary>
        public const double MaxLuminance = 0.06;

        public static IReadOnlyList<BackgroundPreset> Presets { get; } = new[]
        {
            new BackgroundPreset("Nuit (par défaut)", InterfaceSettings.DefaultBackground),
            new BackgroundPreset("Bleu marine", "#0A1F3D"),
            new BackgroundPreset("Ardoise", "#1A2430"),
            new BackgroundPreset("Anthracite", "#16181D"),
            new BackgroundPreset("Noir", "#000000"),
            new BackgroundPreset("Violet nuit", "#160C2A"),
            new BackgroundPreset("Vert forêt", "#0A2018"),
            new BackgroundPreset("Bordeaux", "#260B14"),
            // 0.207.0 : nouvelles teintes.
            new BackgroundPreset("Bleu pétrole", "#06202A"),
            new BackgroundPreset("Sarcelle", "#062421"),
            new BackgroundPreset("Indigo", "#0E0F33"),
            new BackgroundPreset("Prune", "#200A22"),
            new BackgroundPreset("Graphite", "#121417"),
            new BackgroundPreset("Bleu acier", "#0F1C2B"),
            new BackgroundPreset("Olive nuit", "#151A0B"),
            new BackgroundPreset("Chocolat", "#1F130B"),
        };

        public static BackgroundShades Default { get; } = Derive(InterfaceSettings.DefaultBackground);

        /// <summary>Nuances d'un fond valide (sinon celles du fond par defaut).</summary>
        public static BackgroundShades Derive(string background)
        {
            if (!TryParse(background, out byte r, out byte g, out byte b) || Validate(background) != null)
            {
                TryParse(InterfaceSettings.DefaultBackground, out r, out g, out b);
            }
            if (Hex(r, g, b) == InterfaceSettings.DefaultBackground)
            {
                // Theme d'origine a l'identique.
                return new BackgroundShades
                {
                    Night = "#070D1A", Strip = "#0B1426", Field = "#0A1426", Panel = "#0F1A2E", Alternate = "#122038",
                    Panel2 = "#13233D", Select = "#1B4A73", Line = "#1E3A5F", Glow = "#0F2140"
                };
            }
            return new BackgroundShades
            {
                Night = Hex(r, g, b),
                Strip = Lighten(r, g, b, 0.025),
                Field = Lighten(r, g, b, 0.02),
                Panel = Lighten(r, g, b, 0.04),
                Alternate = Lighten(r, g, b, 0.065),
                Panel2 = Lighten(r, g, b, 0.08),
                Select = Lighten(r, g, b, 0.22),
                Line = Lighten(r, g, b, 0.15),
                Glow = Lighten(r, g, b, 0.06)
            };
        }

        /// <summary>Null si la couleur convient ; sinon la raison, en francais.</summary>
        public static string Validate(string background)
        {
            if (!TryParse(background, out byte r, out byte g, out byte b))
            {
                return "Couleur non reconnue : saisissez-la au format #RRGGBB (exemple : #0A1F3D).";
            }
            double l = Luminance(r, g, b);
            if (l > MaxLuminance)
            {
                return "Couleur trop claire (luminance " + (l * 100).ToString("0", CultureInfo.GetCultureInfo("fr-FR")) +
                       " %, maximum " + (MaxLuminance * 100).ToString("0", CultureInfo.InvariantCulture) +
                       " %) : le texte clair de l'interface deviendrait illisible. Choisissez une teinte plus sombre.";
            }
            return null;
        }

        /// <summary>#RRGGBB, RRGGBB ou #AARRGGBB (l'opacite est ignoree) ; renvoie la forme #RRGGBB.</summary>
        public static string Normalize(string color) =>
            TryParse(color, out byte r, out byte g, out byte b) ? Hex(r, g, b) : null;

        public static bool TryParse(string color, out byte r, out byte g, out byte b)
        {
            r = g = b = 0;
            string h = (color ?? string.Empty).Trim().TrimStart('#');
            if (h.Length == 8) h = h.Substring(2);
            if (h.Length != 6) return false;
            return byte.TryParse(h.Substring(0, 2), NumberStyles.HexNumber, CultureInfo.InvariantCulture, out r)
                && byte.TryParse(h.Substring(2, 2), NumberStyles.HexNumber, CultureInfo.InvariantCulture, out g)
                && byte.TryParse(h.Substring(4, 2), NumberStyles.HexNumber, CultureInfo.InvariantCulture, out b);
        }

        /// <summary>Luminance relative WCAG (0 = noir, 1 = blanc).</summary>
        public static double Luminance(byte r, byte g, byte b)
        {
            double Lin(byte c)
            {
                double s = c / 255.0;
                return s <= 0.03928 ? s / 12.92 : Math.Pow((s + 0.055) / 1.055, 2.4);
            }
            return 0.2126 * Lin(r) + 0.7152 * Lin(g) + 0.0722 * Lin(b);
        }

        private static string Lighten(byte r, byte g, byte b, double f) =>
            Hex((byte)Math.Round(r + (255 - r) * f), (byte)Math.Round(g + (255 - g) * f), (byte)Math.Round(b + (255 - b) * f));

        private static string Hex(byte r, byte g, byte b) => "#" + r.ToString("X2") + g.ToString("X2") + b.ToString("X2");
    }

    /// <summary>Couleurs de texte : claires sur fond sombre, foncees sur fond clair (meme sens, lisibles).</summary>
    public sealed class InkSet
    {
        public string Text { get; private set; }
        public string Muted { get; private set; }
        public string Strong { get; private set; }
        public string Cyan { get; private set; }
        public string Green { get; private set; }
        public string Orange { get; private set; }
        public string Amber { get; private set; }
        public string Red { get; private set; }
        public string Violet { get; private set; }
        public string Blue { get; private set; }
        /// <summary>Fond des lignes non classees du BOQ.</summary>
        public string Unclassified { get; private set; }

        public static InkSet Dark { get; } = new InkSet
        {
            Text = "#E6F1FF", Muted = "#8AA4C8", Strong = "#FFFFFF", Cyan = "#00E5FF", Green = "#21E6A1", Orange = "#FF8A00",
            Amber = "#FFC233", Red = "#FF4D6D", Violet = "#B388FF", Blue = "#4DA3FF", Unclassified = "#3A2A12"
        };

        /// <summary>0.210.0 : textes un peu plus fonces pour un contraste plus net sur fond blanc.</summary>
        public static InkSet Light { get; } = new InkSet
        {
            Text = "#0F1722", Muted = "#3F4F63", Strong = "#000000", Cyan = "#0072A8", Green = "#06855A", Orange = "#C25A00",
            Amber = "#966700", Red = "#CC1F3D", Violet = "#6A36CC", Blue = "#1A5FD0", Unclassified = "#FFF1D6"
        };

        /// <summary>Couleur vive (#RRGGBB ou #AARRGGBB) rendue lisible sur fond clair : assombrie jusqu'a une luminance de 0,18.</summary>
        public static string Darken(string color)
        {
            if (!BackgroundShades.TryParse(color, out byte r, out byte g, out byte b)) return color;
            double f = 1.0;
            while (BackgroundShades.Luminance((byte)(r * f), (byte)(g * f), (byte)(b * f)) > 0.18 && f > 0.2) f -= 0.05;
            return "#" + ((byte)(r * f)).ToString("X2") + ((byte)(g * f)).ToString("X2") + ((byte)(b * f)).ToString("X2");
        }
    }

    /// <summary>Couleur d'accent proposee (toujours vive : lisible sur fond sombre).</summary>
    public sealed class AccentPreset
    {
        public AccentPreset(string name, string color)
        {
            Name = name;
            Color = color;
        }

        public string Name { get; }
        public string Color { get; }
    }

    /// <summary>Theme complet en un clic : fond + accent.</summary>
    public sealed class ThemePreset
    {
        public ThemePreset(string name, string description, string background, string accent)
        {
            Name = name;
            Description = description;
            Background = background;
            Accent = accent;
        }

        public string Name { get; }
        public string Description { get; }
        public string Background { get; }
        public string Accent { get; }
    }

    /// <summary>
    /// Nuances d'une couleur d'accent (0.207.0) : couleur vive, libelles, texte doux, degrade des chiffres
    /// lumineux. L'accent par defaut redonne exactement les couleurs d'origine.
    /// </summary>
    public sealed class AccentShades
    {
        /// <summary>Luminance minimale : en dessous, l'accent ne se lit plus sur fond sombre.</summary>
        public const double MinLuminance = 0.12;

        public string Main { get; private set; }
        public string Label { get; private set; }
        public string Soft { get; private set; }
        public string HoloMid { get; private set; }
        public bool IsDefault { get; private set; }

        public static IReadOnlyList<AccentPreset> Presets { get; } = new[]
        {
            new AccentPreset("Cyan néon (défaut)", InterfaceSettings.DefaultAccent),
            new AccentPreset("Bleu électrique", "#4DA3FF"),
            new AccentPreset("Bleu glacier", "#BFE3FF"),
            new AccentPreset("Turquoise", "#2DD4BF"),
            new AccentPreset("Vert émeraude", "#21E6A1"),
            new AccentPreset("Vert lime", "#A6FF3D"),
            new AccentPreset("Or", "#FFC233"),
            new AccentPreset("Orange", "#FF8A00"),
            new AccentPreset("Corail", "#FF6B8B"),
            new AccentPreset("Magenta", "#FF4FD8"),
            new AccentPreset("Violet", "#B388FF"),
            new AccentPreset("Argent", "#D6DEE8"),
        };

        public static IReadOnlyList<ThemePreset> Themes { get; } = new[]
        {
            new ThemePreset("Nuit néon", "Le thème d'origine", InterfaceSettings.DefaultBackground, InterfaceSettings.DefaultAccent),
            new ThemePreset("Cyberpunk", "Indigo et magenta", "#0E0F33", "#FF4FD8"),
            new ThemePreset("Matrice", "Noir et vert lime", "#000000", "#A6FF3D"),
            new ThemePreset("Océan", "Bleu pétrole et turquoise", "#06202A", "#2DD4BF"),
            new ThemePreset("Ébène et or", "Anthracite et or", "#16181D", "#FFC233"),
            new ThemePreset("Braise", "Bordeaux et orange", "#260B14", "#FF8A00"),
            new ThemePreset("Glacier", "Bleu marine et bleu glacier", "#0A1F3D", "#BFE3FF"),
            new ThemePreset("Améthyste", "Violet nuit et violet", "#160C2A", "#B388FF"),
            new ThemePreset("Forêt", "Vert forêt et émeraude", "#0A2018", "#21E6A1"),
            new ThemePreset("Acier", "Graphite et argent", "#121417", "#D6DEE8"),
            new ThemePreset("Rose nuit", "Prune et corail", "#200A22", "#FF6B8B"),
            new ThemePreset("Électrique", "Ardoise et bleu électrique", "#1A2430", "#4DA3FF"),
        };

        public static AccentShades Default { get; } = Derive(InterfaceSettings.DefaultAccent);

        public static AccentShades Derive(string accent)
        {
            string n = BackgroundShades.Normalize(accent);
            if (n == null || Validate(n) != null || n == InterfaceSettings.DefaultAccent)
            {
                return new AccentShades { Main = "#00E5FF", Label = "#6FD3E6", Soft = "#BFEFFF", HoloMid = "#BDF6FF", IsDefault = true };
            }
            BackgroundShades.TryParse(n, out byte r, out byte g, out byte b);
            return new AccentShades
            {
                Main = n,
                Label = Mix(r, g, b, 0.30),
                Soft = Mix(r, g, b, 0.72),
                HoloMid = Mix(r, g, b, 0.70)
            };
        }

        /// <summary>Null si l'accent convient ; sinon la raison, en francais.</summary>
        public static string Validate(string accent)
        {
            if (!BackgroundShades.TryParse(accent, out byte r, out byte g, out byte b))
            {
                return "Couleur d'accent non reconnue : saisissez-la au format #RRGGBB (exemple : #FFC233).";
            }
            if (BackgroundShades.Luminance(r, g, b) < MinLuminance)
            {
                return "Couleur d'accent trop sombre : elle ne se lirait pas sur le fond. Choisissez une teinte plus vive.";
            }
            return null;
        }

        private static string Mix(byte r, byte g, byte b, double f) =>
            "#" + ((byte)Math.Round(r + (255 - r) * f)).ToString("X2") + ((byte)Math.Round(g + (255 - g) * f)).ToString("X2") +
            ((byte)Math.Round(b + (255 - b) * f)).ToString("X2");
    }

    /// <summary>
    /// Familles de polices de l'interface (0.207.0) : titres, textes legers, texte courant, texte de base.
    /// Chaque famille finit par « Segoe UI » : une police absente ne casse rien.
    /// </summary>
    public sealed class FontSet
    {
        public string Title { get; private set; }
        public string Light { get; private set; }
        public string Body { get; private set; }

        /// <summary>Texte non style (champs, listes) ; null = police de Windows, comme avant.</summary>
        public string Base { get; private set; }

        /// <summary>Polices proposees en premier (presentes sur Windows 10/11 ou avec Office).</summary>
        public static IReadOnlyList<string> Recommended { get; } = new[]
        {
            "Bahnschrift", "Bahnschrift Condensed", "Segoe UI", "Segoe UI Variable Display", "Calibri", "Candara", "Corbel",
            "Century Gothic", "Franklin Gothic Medium", "Trebuchet MS", "Verdana", "Tahoma", "Arial", "Arial Nova",
            "Georgia", "Cambria", "Constantia", "Palatino Linotype", "Consolas", "Cascadia Code", "Agency FB", "OCR A Extended"
        };

        public static FontSet For(string font)
        {
            string f = Clean(font);
            if (f == null || string.Equals(f, InterfaceSettings.DefaultFont, StringComparison.OrdinalIgnoreCase))
            {
                return new FontSet
                {
                    Title = "Bahnschrift SemiBold, Bahnschrift, Segoe UI",
                    Light = "Bahnschrift Light, Bahnschrift, Segoe UI Light",
                    Body = "Bahnschrift, Segoe UI",
                    Base = null
                };
            }
            if (string.Equals(f, "Bahnschrift Condensed", StringComparison.OrdinalIgnoreCase))
            {
                return new FontSet
                {
                    Title = "Bahnschrift SemiBold Condensed, Bahnschrift Condensed, Segoe UI",
                    Light = "Bahnschrift Light Condensed, Bahnschrift Condensed, Segoe UI Light",
                    Body = "Bahnschrift Condensed, Segoe UI",
                    Base = "Bahnschrift Condensed, Segoe UI"
                };
            }
            return new FontSet
            {
                Title = f + " SemiBold, " + f + " Semibold, " + f + ", Segoe UI",
                Light = f + " Light, " + f + ", Segoe UI Light",
                Body = f + ", Segoe UI",
                Base = f + ", Segoe UI"
            };
        }

        /// <summary>Nom de police sans virgule ni caractere de controle ; null si vide.</summary>
        public static string Clean(string font)
        {
            if (string.IsNullOrWhiteSpace(font)) return null;
            var sb = new StringBuilder();
            foreach (char ch in font.Trim())
            {
                if (ch == ',' || ch == ';' || char.IsControl(ch)) continue;
                sb.Append(ch);
            }
            string t = sb.ToString().Trim();
            return t.Length == 0 || t.Length > 80 ? null : t;
        }
    }

    public static class InterfaceSettingsStore
    {
        public const string FileName = "interface.json";

        public static string DefaultPath =>
            Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "DanCI", "BOQ", FileName);

        /// <summary>Fichier absent ou illisible : reglages par defaut (une couleur invalide est ignoree).</summary>
        public static InterfaceSettings Load(string path, List<BoqIssue> issues)
        {
            if (string.IsNullOrEmpty(path) || !File.Exists(path)) return InterfaceSettings.Default();
            InterfaceSettings s;
            try
            {
                s = ConfigurationLoader.ReadText<InterfaceSettings>(File.ReadAllText(path), FileName, issues);
            }
            catch (IOException)
            {
                return InterfaceSettings.Default();
            }
            if (s == null) return InterfaceSettings.Default();
            if (BackgroundShades.Validate(s.Background) != null) s.Background = InterfaceSettings.DefaultBackground;
            s.Style = s.IsClassic ? InterfaceSettings.Classic : InterfaceSettings.Futuristic;
            s.Background = BackgroundShades.Normalize(s.Background);
            s.Accent = AccentShades.Validate(s.Accent) == null ? BackgroundShades.Normalize(s.Accent) : InterfaceSettings.DefaultAccent;
            s.Font = FontSet.Clean(s.Font) ?? InterfaceSettings.DefaultFont;
            return s;
        }

        public static void Save(string path, InterfaceSettings settings)
        {
            Directory.CreateDirectory(Path.GetDirectoryName(path));
            string temp = path + ".tmp";
            File.WriteAllText(temp, JsonSerializer.Serialize(settings, BoqJson.Options), new UTF8Encoding(false));
            if (File.Exists(path)) File.Replace(temp, path, path + ".bak");
            else File.Move(temp, path);
        }
    }
}

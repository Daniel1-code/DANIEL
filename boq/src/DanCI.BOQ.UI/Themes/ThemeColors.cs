using System;
using System.Collections.Generic;
using System.Globalization;
using System.Windows;
using System.Windows.Data;
using System.Windows.Media;
using DanCI.BOQ.Core.Model;

namespace DanCI.BOQ.UI.Themes
{
    /// <summary>
    /// Apparence choisie par l'utilisateur (Parametres > Interface) : style futuriste (sombre, fond au
    /// choix) ou classique (clair, controles Windows, comme les premieres versions). Appliquee en direct
    /// a toutes les fenetres DanCI BOQ par des ressources dynamiques Fx.*.
    /// </summary>
    public static class ThemeColors
    {
        private static InterfaceSettings settings;
        private static readonly List<(WeakReference<ResourceDictionary> Target, bool DarkOnly)> targets =
            new List<(WeakReference<ResourceDictionary>, bool)>();

        /// <summary>Le style (futuriste / classique) a change : les fenetres ajoutent ou retirent le theme des controles.</summary>
        public static event EventHandler StyleChanged;

        public static InterfaceSettings Settings
        {
            get
            {
                if (settings == null)
                {
                    try
                    {
                        settings = InterfaceSettingsStore.Load(InterfaceSettingsStore.DefaultPath, new List<BoqIssue>());
                    }
                    catch (Exception)
                    {
                        settings = InterfaceSettings.Default();
                    }
                    IconTint.Current.Color = settings.IconColor;
                }
                return settings;
            }
        }

        public static bool IsClassic => Settings.IsClassic;

        /// <summary>Nuances du fond des fenetres (claires en style classique).</summary>
        public static BackgroundShades Shades => IsClassic ? BackgroundShades.Classic : BackgroundShades.Derive(Settings.Background);

        /// <summary>Nuances des zones toujours sombres (tableau de bord, panneau Diagramme).</summary>
        public static BackgroundShades DarkShades => IsClassic ? BackgroundShades.Default : BackgroundShades.Derive(Settings.Background);

        public static InkSet Ink => IsClassic ? InkSet.Light : InkSet.Dark;

        /// <summary>Accent choisi (0.207.0) ; l'accent par defaut redonne les couleurs d'origine.</summary>
        public static AccentShades Accent => AccentShades.Derive(Settings.Accent);

        /// <summary>Polices choisies (0.207.0).</summary>
        public static FontSet Fonts => FontSet.For(Settings.Font);

        /// <summary>Police du texte courant (graphiques dessines en code).</summary>
        public static FontFamily BodyFont => new FontFamily(Fonts.Body);

        /// <summary>Applique sans enregistrer (accent et police inchanges).</summary>
        public static void Preview(string background, string style) => Preview(background, style, Settings.Accent, Settings.Font);

        /// <summary>Applique sans enregistrer : fond, style, accent, police (couleurs libres inchangees).</summary>
        public static void Preview(string background, string style, string accent, string font)
        {
            InterfaceSettings s = Settings.Clone();
            s.Background = background;
            s.Style = style;
            s.Accent = accent;
            s.Font = font;
            Preview(s);
        }

        /// <summary>0.233.0 : la couleur des icones a change (ruban DanCI a redessiner).</summary>
        public static event EventHandler IconsChanged;

        /// <summary>Applique sans enregistrer tous les reglages (fond, style, accent, police, couleurs libres).</summary>
        public static void Preview(InterfaceSettings wanted)
        {
            bool wasClassic = IsClassic;
            string oldIcons = settings == null ? null : settings.IconColor + "|" + settings.GlyphColor;
            string oldRevit = settings == null ? null : RevitKey(settings);
            settings = new InterfaceSettings
            {
                Background = BackgroundShades.Normalize(wanted.Background) ?? InterfaceSettings.DefaultBackground,
                Style = string.Equals(wanted.Style, InterfaceSettings.Classic, StringComparison.OrdinalIgnoreCase) ? InterfaceSettings.Classic : InterfaceSettings.Futuristic,
                Accent = AccentShades.Validate(wanted.Accent) == null ? BackgroundShades.Normalize(wanted.Accent) : InterfaceSettings.DefaultAccent,
                Font = FontSet.Clean(wanted.Font) ?? InterfaceSettings.DefaultFont,
                IconColor = CustomColors.Clean(wanted.IconColor),
                GlyphColor = CustomColors.Clean(wanted.GlyphColor),
                TextColor = CustomColors.Clean(wanted.TextColor),
                TitleColor = CustomColors.Clean(wanted.TitleColor),
                RevitThemeOn = wanted.RevitThemeOn,
                RevitBackground = CustomColors.Clean(wanted.RevitBackground),
                RevitText = CustomColors.Clean(wanted.RevitText),
                RevitAccent = CustomColors.Clean(wanted.RevitAccent),
                RevitIcons = CustomColors.Clean(wanted.RevitIcons),
                RevitFont = FontSet.Clean(wanted.RevitFont) ?? string.Empty,
                Language = wanted.IsEnglish ? InterfaceSettings.English : InterfaceSettings.French
            };
            IconTint.Current.Color = settings.IconColor;
            lock (targets)
            {
                targets.RemoveAll(t => !t.Target.TryGetTarget(out _));
                foreach (var t in targets)
                {
                    // Fenetres DanCI BOQ : toutes sur le fil d'interface de Revit.
                    if (t.Target.TryGetTarget(out ResourceDictionary rd)) Write(rd, t.DarkOnly);
                }
            }
            if (wasClassic != IsClassic) StyleChanged?.Invoke(null, EventArgs.Empty);
            if (oldIcons != settings.IconColor + "|" + settings.GlyphColor) IconsChanged?.Invoke(null, EventArgs.Empty);
            if (oldRevit != RevitKey(settings)) RevitThemeChanged?.Invoke(null, EventArgs.Empty);
        }

        /// <summary>0.235.0 : le theme du ruban de Revit a change (a appliquer ou a retirer dans Revit).</summary>
        public static event EventHandler RevitThemeChanged;

        private static string RevitKey(InterfaceSettings s) =>
            s.RevitThemeOn + "|" + s.RevitBackground + "|" + s.RevitText + "|" + s.RevitAccent + "|" + s.RevitIcons + "|" + s.RevitFont;

        /// <summary>Enregistre (interface.json) et applique partout.</summary>
        public static void Save(string background, string style) => Save(background, style, Settings.Accent, Settings.Font);

        /// <summary>Enregistre (interface.json) et applique partout : fond, style, accent, police.</summary>
        public static void Save(string background, string style, string accent, string font)
        {
            Preview(background, style, accent, font);
            InterfaceSettingsStore.Save(InterfaceSettingsStore.DefaultPath, settings);
        }

        /// <summary>Enregistre (interface.json) et applique partout tous les reglages.</summary>
        public static void Save(InterfaceSettings wanted)
        {
            Preview(wanted);
            InterfaceSettingsStore.Save(InterfaceSettingsStore.DefaultPath, settings);
        }

        /// <summary>Pose les pinceaux Fx.* dans ces ressources et les tient a jour.</summary>
        /// <param name="darkOnly">Zone toujours sombre (tableau de bord, panneau Diagramme), meme en style classique.</param>
        public static void Attach(ResourceDictionary resources, bool darkOnly = false)
        {
            Write(resources, darkOnly);
            lock (targets)
            {
                targets.Add((new WeakReference<ResourceDictionary>(resources), darkOnly));
            }
        }

        /// <summary>Pose les pinceaux une fois (fenetre d'un autre fil, ex. progression), sans suivi.</summary>
        public static void ApplyOnce(ResourceDictionary resources) => Write(resources, false);

        public static Brush Brush(string hex)
        {
            var b = new SolidColorBrush(Color(hex));
            b.Freeze();
            return b;
        }

        public static Color Color(string hex)
        {
            BackgroundShades.TryParse(hex, out byte r, out byte g, out byte b);
            return System.Windows.Media.Color.FromRgb(r, g, b);
        }

        private static void Write(ResourceDictionary rd, bool darkOnly)
        {
            BackgroundShades s = darkOnly ? DarkShades : Shades;
            InkSet ink = darkOnly ? InkSet.Dark : Ink;
            AccentShades accent = Accent;
            bool lightInk = !darkOnly && IsClassic;
            rd["Fx.Night"] = Brush(s.Night);
            rd["Fx.Strip"] = Brush(s.Strip);
            rd["Fx.Field"] = Brush(s.Field);
            rd["Fx.Panel"] = Brush(s.Panel);
            rd["Fx.Alt"] = Brush(s.Alternate);
            rd["Fx.Panel2"] = Brush(s.Panel2);
            rd["Fx.Select"] = Brush(s.Select);
            rd["Fx.Line"] = Brush(s.Line);
            rd["Fx.NightColor"] = Color(s.Night);
            rd["Fx.GlowColor"] = Color(s.Glow);
            rd["Fx.Text"] = Brush(ink.Text);
            rd["Fx.Muted"] = Brush(ink.Muted);
            rd["Fx.Ink.Strong"] = Brush(ink.Strong);
            // 0.207.0 : le cyan suit la couleur d'accent choisie (assombrie en style classique pour rester lisible).
            rd["Fx.Ink.Cyan"] = Brush(accent.IsDefault ? ink.Cyan : lightInk ? InkSet.Darken(accent.Main) : accent.Main);
            rd["Fx.Accent"] = Brush(accent.Main);
            rd["Fx.AccentColor"] = Color(accent.Main);
            FontSet fonts = Fonts;
            rd["Fx.Font.Title"] = new FontFamily(fonts.Title);
            // 0.210.0 : sur fond blanc, la graisse « Light » parait grise et floue : texte normal a la place.
            rd["Fx.Font.Light"] = new FontFamily(lightInk ? fonts.Body : fonts.Light);
            rd["Fx.Font.Body"] = new FontFamily(fonts.Body);
            rd["Fx.Font.Base"] = fonts.Base == null ? SystemFonts.MessageFontFamily : new FontFamily(fonts.Base);
            rd["Fx.Ink.Green"] = Brush(ink.Green);
            rd["Fx.Ink.Orange"] = Brush(ink.Orange);
            rd["Fx.Ink.Amber"] = Brush(ink.Amber);
            rd["Fx.Ink.Red"] = Brush(ink.Red);
            rd["Fx.Ink.Violet"] = Brush(ink.Violet);
            rd["Fx.Ink.Blue"] = Brush(ink.Blue);
            rd["Fx.Unclassified"] = Brush(ink.Unclassified);
            rd["Fx.Border"] = Brush(s.Line);
            WriteChic(rd, light: lightInk, accent);
            WriteCustom(rd, s.Night);
        }

        /// <summary>
        /// 0.233.0 : couleurs libres du texte et des titres, posees par-dessus le style. Les textes secondaires
        /// (sous-titres, notes) sont la meme couleur, un peu fondue dans le fond.
        /// </summary>
        private static void WriteCustom(ResourceDictionary rd, string night)
        {
            string text = Settings.TextColor, title = Settings.TitleColor;
            if (!string.IsNullOrEmpty(text))
            {
                rd["Fx.Text"] = Brush(text);
                rd["Fx.Chic.Text"] = Brush(text);
                rd["Fx.Muted"] = Brush(CustomColors.Mix(text, night, 0.32));
                rd["Fx.Chic.Sub"] = Brush(CustomColors.Mix(text, night, 0.32));
                rd["Fx.Chic.Note"] = Brush(CustomColors.Mix(text, night, 0.45));
            }
            if (!string.IsNullOrEmpty(title))
            {
                rd["Fx.Chic.Title"] = Brush(title);
                rd["Fx.Chic.LevelText"] = Brush(title);
                rd["Fx.Ink.Strong"] = Brush(title);
            }
        }

        /// <summary>
        /// Habillage « chic » des onglets (bandeaux, cartes, en-tetes de niveau, textes) : nuit en style
        /// futuriste, clair (blanc, bleu tres pale, texte fonce) en style classique.
        /// </summary>
        private static void WriteChic(ResourceDictionary rd, bool light, AccentShades accent)
        {
            string A(string hex) => hex.TrimStart('#');
            rd["Fx.Chic.Hero"] = light ? Gradient(new Point(0, 0), new Point(1, 1), "#FFFFFFFF", "#FFDCEBFB", "#FFF3F8FE")
                                       : Gradient(new Point(0, 0), new Point(1, 1), "#FF0B1730", "#FF102446", "#FF0B1730");
            rd["Fx.Chic.Panel"] = light ? Gradient(new Point(0, 0), new Point(0, 1), "#FFFFFFFF", "#FFF1F6FB")
                                        : Gradient(new Point(0, 0), new Point(0, 1), "#FF152948", "#FF0D1A31");
            rd["Fx.Chic.Card"] = light ? Gradient(new Point(0, 0), new Point(0, 1), "#FFFFFFFF", "#FFEEF4FB")
                                       : Gradient(new Point(0, 0), new Point(0, 1), "#FF1A2E50", "#FF0E1B33");
            rd["Fx.Chic.Level"] = light ? Gradient(new Point(0, 0), new Point(1, 0), "#FFC6DDF7", "#FFE3EEFB", "#FFF7FAFD")
                                        : Gradient(new Point(0, 0), new Point(1, 0), "#FF1B3560", "#FF0E1D38", "#FF0B1730");
            rd["Fx.Chic.Group"] = light ? Gradient(new Point(0, 0), new Point(1, 0), "#FFECF2FA", "#FFF9FBFD")
                                        : Gradient(new Point(0, 0), new Point(1, 0), "#FF162B4C", "#FF0F1E38");
            rd["Fx.Chic.Title"] = Brush(light ? "#0E2A55" : "#F2F6FF");
            rd["Fx.Chic.Text"] = Brush(light ? "#121B26" : "#E6EDF8");
            rd["Fx.Chic.Sub"] = Brush(light ? "#3B4C61" : "#8FA6C8");
            rd["Fx.Chic.Note"] = Brush(light ? "#536377" : "#6F82A6");
            rd["Fx.Chic.Label"] = Brush(accent.IsDefault ? (light ? "#007FA3" : "#6FD3E6") : light ? InkSet.Darken(accent.Main) : accent.Label);
            rd["Fx.Chic.Accent"] = Brush(accent.IsDefault ? (light ? "#0B5F8A" : "#BFEFFF") : light ? InkSet.Darken(accent.Main) : accent.Soft);
            rd["Fx.Chic.LevelText"] = Brush(light ? "#0D2A52" : "#EAF6FF");
            rd["Fx.Chic.Track"] = Brush(light ? "#D2DCE8" : "#1E2B45");
            rd["Fx.Chic.Overlay"] = Brush(light ? "#FFFFFF" : "#0F1C35");
            rd["Fx.Chic.Chip"] = Brush(light ? "#FFFFFF" : "#14223F");
            rd["Fx.Chic.Bad"] = Brush(light ? "#FBE1E5" : "#4A1F2A");
            rd["Fx.Chic.Good"] = Brush(light ? "#DFF4E4" : "#1F4A2A");
            rd["Fx.Chic.ChipOn"] = Brush(light ? "#C9E2FA" : "#1F4170");
            // 0.192.0 : chiffres « holographiques » du tableau de bord (degrade blanc -> cyan) ; encre simple en clair.
            rd["Fx.Holo"] = light ? (System.Windows.Media.Brush)Brush("#0E2A55")
                                  : accent.IsDefault ? Gradient(new Point(0, 0), new Point(0, 1), "#FFFFFFFF", "#FFBDF6FF", "#FF22E4FF")
                                                     : Gradient(new Point(0, 0), new Point(0, 1), "#FFFFFFFF", "#FF" + A(accent.HoloMid), "#FF" + A(accent.Main));
            // Bandeau d'information du tableau de bord (0.131.0) : fond, cote des commandes, fondus aux bords.
            rd["Fx.Chic.Band"] = light ? Gradient(new Point(0, 0), new Point(0, 1), "#FFFFFFFF", "#FFEAF2FB", "#FFFFFFFF")
                                       : Gradient(new Point(0, 0), new Point(0, 1), "#FF0A1A3A", "#FF071229", "#FF0A1A3A");
            string side = light ? "F1F6FB" : "081530";
            rd["Fx.Chic.BandSide"] = Brush("#FF" + side);
            rd["Fx.Chic.BandFadeL"] = Gradient(new Point(0, 0), new Point(1, 0), "#FF" + side, "#00" + side);
            rd["Fx.Chic.BandFadeR"] = Gradient(new Point(0, 0), new Point(1, 0), "#00" + side, "#FF" + side);
            Color ac = Color(accent.Main);
            var edge = new SolidColorBrush(light ? System.Windows.Media.Color.FromArgb(0x8C, 0x2A, 0x5C, 0x8A) : System.Windows.Media.Color.FromArgb(0x2A, ac.R, ac.G, ac.B));
            edge.Freeze();
            rd["Fx.Chic.Edge"] = edge;
        }

        private static LinearGradientBrush Gradient(Point start, Point end, params string[] stops)
        {
            var g = new LinearGradientBrush { StartPoint = start, EndPoint = end };
            for (int i = 0; i < stops.Length; i++)
            {
                g.GradientStops.Add(new GradientStop((System.Windows.Media.Color)ColorConverter.ConvertFromString(stops[i]), stops.Length == 1 ? 0 : (double)i / (stops.Length - 1)));
            }
            g.Freeze();
            return g;
        }
    }

    /// <summary>
    /// 0.233.0 : couleur choisie pour les icones du menu, observable (les icones se recolorent tout de suite).
    /// Vide : chaque page garde sa couleur d'origine.
    /// </summary>
    public sealed class IconTint : System.ComponentModel.INotifyPropertyChanged
    {
        private string color = string.Empty;

        public static IconTint Current { get; } = new IconTint();

        public event System.ComponentModel.PropertyChangedEventHandler PropertyChanged;

        public string Color
        {
            get => color;
            set
            {
                string v = value ?? string.Empty;
                if (v == color) return;
                color = v;
                PropertyChanged?.Invoke(this, new System.ComponentModel.PropertyChangedEventArgs(nameof(Color)));
            }
        }
    }

    /// <summary>Couleur d'une icone : celle choisie par l'utilisateur, sinon celle de la page (Tag), sinon cyan.</summary>
    public sealed class IconTintConverter : IMultiValueConverter
    {
        public object Convert(object[] values, Type targetType, object parameter, CultureInfo culture)
        {
            string chosen = values.Length > 1 ? values[1] as string : null;
            if (!string.IsNullOrEmpty(chosen)) return "#FF" + chosen.TrimStart('#');
            object own = values.Length > 0 ? values[0] : null;
            return own == null || own == DependencyProperty.UnsetValue ? "#FF00E5FF" : own;
        }

        public object[] ConvertBack(object value, Type[] targetTypes, object parameter, CultureInfo culture) => throw new NotSupportedException();
    }

    /// <summary>
    /// Couleur vive calculee (statut, lot, gravite) : telle quelle en style futuriste, assombrie en
    /// style classique pour rester lisible sur fond clair (evaluee a l'affichage de la ligne).
    /// </summary>
    public sealed class InkConverter : IValueConverter
    {
        public object Convert(object value, Type targetType, object parameter, CultureInfo culture)
        {
            string c = value as string ?? (value as SolidColorBrush)?.Color.ToString();
            if (string.IsNullOrEmpty(c)) return value;
            return ThemeColors.Brush(ThemeColors.IsClassic ? InkSet.Darken(c) : c);
        }

        public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture) => throw new NotSupportedException();
    }
}

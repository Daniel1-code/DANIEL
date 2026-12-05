using System;
using System.Diagnostics;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Effects;
using System.Windows.Shapes;
using DanCI.BOQ.Core.Licensing;

namespace DanCI.BOQ.UI.Views
{
    /// <summary>
    /// « Activer DanCI » : s'affiche AVANT la fenetre Metre &amp; BOQ tant que DanCI n'est pas active.
    /// 1) le client saisit son nom et son e-mail, le code du PC est lu automatiquement ;
    /// 2) « Envoyer ma demande » prepare l'e-mail (ou copie le texte pour WhatsApp) ;
    /// 3) il colle la cle recue, ressaisit le meme nom et le meme e-mail, et clique « Activer ».
    /// Pendant l'essai, « Continuer l'essai » ouvre DanCI ; apres, seule l'activation l'ouvre.
    /// Fenetre construite en code (pas de XAML), sans Internet.
    /// </summary>
    public sealed class ActivationWindow : Window
    {
        private static readonly Brush Night = Hex("#FF0B1730");
        private static readonly Brush Card = Hex("#FF13233C");
        private static readonly Brush Ink = Hex("#FFE6EDF8");
        private static readonly Brush Sub = Hex("#FF8FA6C8");
        private static readonly Brush Label = Hex("#FF6FD3E6");

        private readonly Func<string, string, string, LicenseStatus> activate;
        private readonly string machineCode;
        private readonly TextBox nameBox = new TextBox(), emailBox = new TextBox(), keyBox = new TextBox();
        private readonly TextBlock message = new TextBlock { TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 10, 0, 0), FontSize = 13 };

        /// <summary>Vrai si DanCI peut s'ouvrir en sortie (licence activee, ou essai poursuivi).</summary>
        public bool CanOpen { get; private set; }

        private readonly string product, tagline, version;

        /// <param name="status">Etat actuel de la licence (titre, detail, essai restant, blocage).</param>
        /// <param name="activate">Activation : (cle, nom, e-mail) vers l'etat obtenu ; la licence est enregistree si elle est valide.</param>
        public ActivationWindow(LicenseStatus status, string machineCode, Func<string, string, string, LicenseStatus> activate)
            : this(status, machineCode, activate, null, null, null)
        {
        }

        /// <summary>
        /// Fenetre d'activation d'un autre produit DanCI (extensions du Studio, 0.132.0) : product = nom signe
        /// (ex. « DanCI Studio — 06 Change Tracker »), tagline = bandeau sous le titre, version = version du produit.
        /// </summary>
        public ActivationWindow(LicenseStatus status, string machineCode, Func<string, string, string, LicenseStatus> activate,
            string product, string tagline, string version)
        {
            this.activate = activate;
            this.machineCode = machineCode;
            this.product = product;
            this.tagline = tagline;
            this.version = version;
            Title = "Activer " + (product ?? "DanCI — Métré & BOQ");
            Width = 760;
            SizeToContent = SizeToContent.Height;
            ResizeMode = ResizeMode.NoResize;
            WindowStartupLocation = WindowStartupLocation.CenterScreen;
            Background = Night;
            Foreground = Ink;
            FontSize = 12.5;
            try
            {
                // Theme des boutons et des champs ; couleurs du style sombre (fenetre de marque).
                Resources.MergedDictionaries.Add(new DanCI.BOQ.UI.Themes.FuturisticTheme());
                DanCI.BOQ.UI.Themes.ThemeColors.Attach(Resources, darkOnly: true);
            }
            catch (Exception) { }

            var root = new StackPanel();
            root.Children.Add(Header());
            var body = new StackPanel { Margin = new Thickness(26, 18, 26, 22) };
            root.Children.Add(body);

            // Etat de la licence
            var state = new Border
            {
                Background = Card, CornerRadius = new CornerRadius(10), Padding = new Thickness(14, 10, 14, 10),
                BorderThickness = new Thickness(4, 0, 0, 0), BorderBrush = Hex(status?.IsBlocked == true ? "#FFF0306E" : "#FFFFC21A")
            };
            var st = new StackPanel();
            st.Children.Add(new TextBlock { Text = status?.Title ?? "DanCI n'est pas encore activé", FontSize = 17, Foreground = Ink, TextWrapping = TextWrapping.Wrap });
            st.Children.Add(new TextBlock { Text = status?.Detail ?? string.Empty, Foreground = Sub, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 4, 0, 0) });
            state.Child = st;
            body.Children.Add(state);

            // Etape 1 : identite et code du PC
            body.Children.Add(Step("1", "VOS COORDONNÉES", "Saisissez votre nom (ou celui de votre entreprise) et votre e-mail. Retenez-les : vous devrez les ressaisir EXACTEMENT à l'activation."));
            body.Children.Add(Field("Nom ou entreprise", nameBox));
            body.Children.Add(Field("E-mail", emailBox));
            var codeRow = new DockPanel { Margin = new Thickness(0, 6, 0, 0) };
            codeRow.Children.Add(new TextBlock { Text = "Code de ce PC", Width = 150, VerticalAlignment = VerticalAlignment.Center, Foreground = Sub });
            var copy = new Button { Content = "Copier", Margin = new Thickness(8, 0, 0, 0) };
            copy.Click += (s, e) => Copy(machineCode, "Code du PC copié.");
            DockPanel.SetDock(copy, Dock.Right);
            codeRow.Children.Add(copy);
            codeRow.Children.Add(new TextBox { Text = machineCode, IsReadOnly = true, FontFamily = new FontFamily("Consolas"), FontSize = 16 });
            body.Children.Add(codeRow);

            // Etape 2 : demande
            body.Children.Add(Step("2", "ENVOYEZ VOTRE DEMANDE", "Choisissez UN moyen. L'éditeur vous renvoie une clé liée à votre nom, votre e-mail et ce PC. " +
                "Éditeur : " + LicenseManager.PublisherEmail + "  ·  WhatsApp " + LicenseManager.PublisherWhatsAppDisplay));
            var req = new WrapPanel();
            Button Send(string label, string tag, Action click)
            {
                var b = new Button { Content = label, Tag = tag, Margin = new Thickness(0, 0, 8, 6) };
                b.Click += (s, e) => click();
                req.Children.Add(b);
                return b;
            }
            Send("Envoyer avec Gmail", "primary", () => Open(LicenseManager.GmailLink(Subject(), Request()),
                "Gmail s'ouvre dans votre navigateur avec la demande : cliquez « Envoyer ». (Connectez-vous à Gmail si besoin.)"));
            Send("Envoyer par WhatsApp", "green", () => Open(LicenseManager.WhatsAppLink(Request()),
                "WhatsApp s'ouvre sur la conversation avec l'éditeur, message déjà écrit : appuyez sur Envoyer."));
            Send("Autre messagerie (Outlook…)", null, () => Open(LicenseManager.MailtoLink(Subject(), Request()),
                "Votre logiciel de messagerie s'ouvre avec la demande : envoyez-la."));
            Send("Copier la demande", "violet", () =>
            {
                if (!CheckIdentity()) return;
                Copy(Request(), "Demande copiée : collez-la dans un e-mail à " + LicenseManager.PublisherEmail + " ou un WhatsApp au " + LicenseManager.PublisherWhatsAppDisplay + ".");
            });
            body.Children.Add(req);

            // Etape 3 : cle
            body.Children.Add(Step("3", "COLLEZ LA CLÉ REÇUE", "Collez toute la clé (de « " + LicenseManager.KeyPrefix + " » à la dernière ligne), vérifiez nom et e-mail ci-dessus, puis Activer."));
            keyBox.AcceptsReturn = true;
            keyBox.TextWrapping = TextWrapping.Wrap;
            keyBox.Height = 96;
            keyBox.FontFamily = new FontFamily("Consolas");
            keyBox.VerticalScrollBarVisibility = ScrollBarVisibility.Auto;
            body.Children.Add(keyBox);
            body.Children.Add(message);

            // Boutons
            var buttons = new DockPanel { Margin = new Thickness(0, 16, 0, 0), LastChildFill = false };
            var activateButton = new Button { Content = "Activer DanCI", Tag = "green", FontWeight = FontWeights.SemiBold, MinWidth = 150 };
            activateButton.Click += (s, e) => DoActivate();
            var close = new Button { Content = status?.IsBlocked == true ? "Fermer" : "Plus tard", IsCancel = true, Margin = new Thickness(8, 0, 0, 0) };
            close.Click += (s, e) => Close();
            DockPanel.SetDock(close, Dock.Right);
            DockPanel.SetDock(activateButton, Dock.Right);
            buttons.Children.Add(close);
            buttons.Children.Add(activateButton);
            if (status != null && !status.IsBlocked)
            {
                var trial = new Button { Content = "Continuer l'essai" + (status.State == LicenseState.Trial ? " (" + status.DaysLeft + " j)" : string.Empty), Tag = "amber" };
                trial.Click += (s, e) => { CanOpen = true; Close(); };
                DockPanel.SetDock(trial, Dock.Left);
                buttons.Children.Add(trial);
            }
            body.Children.Add(buttons);
            Content = root;
        }

        private UIElement Header()
        {
            var band = new Border { Padding = new Thickness(26, 16, 26, 16) };
            band.Background = new LinearGradientBrush((Color)ColorConverter.ConvertFromString("#FF1B3A6B"), (Color)ColorConverter.ConvertFromString("#FF0E1F42"), 90);
            var row = new StackPanel { Orientation = Orientation.Horizontal };
            var tile = new Grid { Width = 44, Height = 44, Margin = new Thickness(0, 0, 14, 0) };
            tile.Children.Add(new Border
            {
                CornerRadius = new CornerRadius(12),
                Background = new LinearGradientBrush((Color)ColorConverter.ConvertFromString("#FF00E5FF"), (Color)ColorConverter.ConvertFromString("#FF7C5CFF"), 45),
                Effect = new DropShadowEffect { Color = (Color)ColorConverter.ConvertFromString("#FF00E5FF"), BlurRadius = 16, ShadowDepth = 0, Opacity = 0.45 }
            });
            tile.Children.Add(new Path { Width = 22, Height = 22, Stretch = Stretch.Uniform, Fill = Night, Data = DanCI.BOQ.UI.ViewModels.NavIcons.Levels });
            row.Children.Add(tile);
            var text = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
            text.Children.Add(new TextBlock { Text = "Activer DanCI", FontSize = 24, FontWeight = FontWeights.Light, Foreground = Brushes.White });
            text.Children.Add(new TextBlock { Text = (tagline ?? "MÉTRÉ & BOQ") + "  ·  Dan Consult Intelligence  ·  activation sans Internet", FontSize = 11, Foreground = Label, FontWeight = FontWeights.SemiBold });
            row.Children.Add(text);
            band.Child = row;
            return band;
        }

        private static UIElement Step(string n, string title, string hint)
        {
            var p = new StackPanel { Margin = new Thickness(0, 16, 0, 6) };
            var head = new StackPanel { Orientation = Orientation.Horizontal };
            var badge = new Border
            {
                Width = 22, Height = 22, CornerRadius = new CornerRadius(11), Margin = new Thickness(0, 0, 8, 0),
                Background = new LinearGradientBrush((Color)ColorConverter.ConvertFromString("#FF00E5FF"), (Color)ColorConverter.ConvertFromString("#FF7C5CFF"), 45),
                Child = new TextBlock { Text = n, Foreground = Night, FontWeight = FontWeights.Bold, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center }
            };
            head.Children.Add(badge);
            head.Children.Add(new TextBlock { Text = title, FontWeight = FontWeights.Bold, Foreground = Label, VerticalAlignment = VerticalAlignment.Center });
            p.Children.Add(head);
            p.Children.Add(new TextBlock { Text = hint, Foreground = Sub, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(30, 2, 0, 0) });
            return p;
        }

        private static UIElement Field(string label, TextBox box)
        {
            var row = new DockPanel { Margin = new Thickness(0, 6, 0, 0) };
            row.Children.Add(new TextBlock { Text = label, Width = 150, VerticalAlignment = VerticalAlignment.Center, Foreground = Sub });
            box.FontSize = 14;
            row.Children.Add(box);
            return row;
        }

        private bool CheckIdentity()
        {
            if (string.IsNullOrWhiteSpace(nameBox.Text) || string.IsNullOrWhiteSpace(emailBox.Text) || !emailBox.Text.Contains("@"))
            {
                Say("Saisissez d'abord votre nom et un e-mail valide.", "#FFF0306E");
                return false;
            }
            return true;
        }

        private string Subject() => "Demande d'activation " + (product ?? "DanCI") + " — " + nameBox.Text.Trim();

        private string Request() => LicenseManager.RequestText(nameBox.Text, emailBox.Text, machineCode, product, version);

        /// <summary>Ouvre le lien (Gmail, WhatsApp, messagerie) ; a defaut, la demande est copiee.</summary>
        private void Open(string uri, string ok)
        {
            if (!CheckIdentity()) return;
            try
            {
                Process.Start(new ProcessStartInfo(uri) { UseShellExecute = true });
                Say(ok + " Ensuite, revenez ici pour coller la clé reçue.", "#FF21E6A1");
            }
            catch (Exception)
            {
                Copy(Request(), "Impossible d'ouvrir ce moyen sur ce PC : la demande est copiée, collez-la dans un e-mail à " + LicenseManager.PublisherEmail +
                                " ou un WhatsApp au " + LicenseManager.PublisherWhatsAppDisplay + ".");
            }
        }

        private void DoActivate()
        {
            if (!CheckIdentity()) return;
            if (string.IsNullOrWhiteSpace(keyBox.Text)) { Say("Collez d'abord la clé reçue.", "#FFF0306E"); return; }
            LicenseStatus s;
            try { s = activate(keyBox.Text, nameBox.Text, emailBox.Text); }
            catch (Exception ex) { Say("Activation impossible : " + ex.Message, "#FFF0306E"); return; }
            if (s != null && (s.State == LicenseState.Licensed || s.State == LicenseState.Grace))
            {
                MessageBox.Show(this, s.Title + "\n\n" + s.Detail, "DanCI activé", MessageBoxButton.OK, MessageBoxImage.Information);
                CanOpen = true;
                Close();
                return;
            }
            Say((s?.Title ?? "Clé refusée") + " — " + (s?.Detail ?? string.Empty), "#FFF0306E");
        }

        private void Copy(string text, string ok)
        {
            try { Clipboard.SetText(text); Say(ok, "#FF21E6A1"); }
            catch (Exception) { Say(text, "#FFE6EDF8"); }
        }

        private void Say(string text, string color)
        {
            message.Text = text;
            message.Foreground = Hex(color);
        }

        private static Brush Hex(string c)
        {
            var b = new SolidColorBrush((Color)ColorConverter.ConvertFromString(c));
            b.Freeze();
            return b;
        }
    }
}

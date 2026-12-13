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
        // 0.187.0 : style epure (cartes d'etape, titres Bahnschrift, sans halo).
        private static readonly Brush StepCard = Hex("#FF101E38");
        private static readonly Brush Edge = Hex("#FF22355A");
        private static readonly Brush TitleInk = Hex("#FFF2F6FF");
        private static readonly Brush Cyan = Hex("#FF00E5FF");
        private static readonly FontFamily Display = new FontFamily("Bahnschrift SemiBold, Bahnschrift, Segoe UI");
        private static readonly FontFamily TextFont = new FontFamily("Bahnschrift, Segoe UI");

        private readonly Func<string, string, string, LicenseStatus> activate;
        private readonly string machineCode;
        private readonly TextBox nameBox = new TextBox(), emailBox = new TextBox(), keyBox = new TextBox();
        private readonly TextBlock message = new TextBlock { TextWrapping = TextWrapping.Wrap, Margin = new Thickness(4, 12, 4, 0), FontSize = 13 };

        /// <summary>Vrai si DanCI peut s'ouvrir en sortie (licence activee, ou essai poursuivi).</summary>
        public bool CanOpen { get; private set; }

        /// <param name="status">Etat actuel de la licence (titre, detail, essai restant, blocage).</param>
        /// <param name="activate">Activation : (cle, nom, e-mail) vers l'etat obtenu ; la licence est enregistree si elle est valide.</param>
        public ActivationWindow(LicenseStatus status, string machineCode, Func<string, string, string, LicenseStatus> activate)
        {
            this.activate = activate;
            this.machineCode = machineCode;
            Title = "Activer DanCI — Métré & BOQ";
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
            bool blocked = status?.IsBlocked == true;
            string tone = blocked ? "#FFF0306E" : "#FFFFC21A";
            var state = new Border
            {
                Background = Hex(blocked ? "#FF2A1424" : "#FF241F12"), CornerRadius = new CornerRadius(12), Padding = new Thickness(16, 12, 16, 12),
                BorderThickness = new Thickness(1), BorderBrush = Hex(blocked ? "#66F0306E" : "#55FFC21A")
            };
            var stRow = new DockPanel();
            var dot = new Border { Width = 10, Height = 10, CornerRadius = new CornerRadius(5), Background = Hex(tone), Margin = new Thickness(0, 7, 12, 0), VerticalAlignment = VerticalAlignment.Top };
            DockPanel.SetDock(dot, Dock.Left);
            stRow.Children.Add(dot);
            var st = new StackPanel();
            st.Children.Add(new TextBlock { Text = status?.Title ?? "DanCI n'est pas encore activé", FontFamily = Display, FontSize = 16.5, Foreground = TitleInk, TextWrapping = TextWrapping.Wrap });
            st.Children.Add(new TextBlock { Text = status?.Detail ?? string.Empty, Foreground = Sub, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 3, 0, 0), LineHeight = 18 });
            stRow.Children.Add(st);
            state.Child = stRow;
            body.Children.Add(state);

            // Etape 1 : identite et code du PC
            var step1 = Step("1", "Vos coordonnées", "Saisissez votre nom (ou celui de votre entreprise) et votre e-mail. Retenez-les : vous devrez les ressaisir exactement à l'activation.");
            step1.Add(Field("Nom ou entreprise", nameBox));
            step1.Add(Field("E-mail", emailBox));
            var codeRow = new DockPanel { Margin = new Thickness(0, 8, 0, 0) };
            codeRow.Children.Add(new TextBlock { Text = "Code de ce PC", Width = 150, VerticalAlignment = VerticalAlignment.Center, Foreground = Sub, FontFamily = TextFont });
            var copy = new Button { Content = "Copier", Margin = new Thickness(8, 0, 0, 0) };
            copy.Click += (s, e) => Copy(machineCode, "Code du PC copié.");
            DockPanel.SetDock(copy, Dock.Right);
            codeRow.Children.Add(copy);
            codeRow.Children.Add(new TextBox { Text = machineCode, IsReadOnly = true, FontFamily = new FontFamily("Consolas"), FontSize = 16, Foreground = Cyan });
            step1.Add(codeRow);
            body.Children.Add(step1.Card);

            // Etape 2 : demande
            var step2 = Step("2", "Envoyez votre demande", "Choisissez un seul moyen. L'éditeur vous renvoie une clé liée à votre nom, votre e-mail et ce PC. " +
                "Éditeur : " + LicenseManager.PublisherEmail + "  ·  WhatsApp " + LicenseManager.PublisherWhatsAppDisplay);
            var req = new WrapPanel { Margin = new Thickness(0, 4, 0, -6) };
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
            step2.Add(req);
            body.Children.Add(step2.Card);

            // Etape 3 : cle
            var step3 = Step("3", "Collez la clé reçue", "Collez toute la clé (de « " + LicenseManager.KeyPrefix + " » à la dernière ligne), vérifiez nom et e-mail ci-dessus, puis cliquez « Activer DanCI ».");
            keyBox.AcceptsReturn = true;
            keyBox.TextWrapping = TextWrapping.Wrap;
            keyBox.Height = 96;
            keyBox.FontFamily = new FontFamily("Consolas");
            keyBox.VerticalScrollBarVisibility = ScrollBarVisibility.Auto;
            keyBox.Margin = new Thickness(0, 4, 0, 0);
            step3.Add(keyBox);
            body.Children.Add(step3.Card);
            body.Children.Add(message);

            // Boutons
            body.Children.Add(new Border { Height = 1, Background = Edge, Margin = new Thickness(0, 16, 0, 0) });
            var buttons = new DockPanel { Margin = new Thickness(0, 14, 0, 0), LastChildFill = false };
            var activateButton = new Button { Content = "Activer DanCI", Tag = "primary", FontWeight = FontWeights.SemiBold, MinWidth = 160, Padding = new Thickness(16, 7, 16, 7) };
            activateButton.Click += (s, e) => DoActivate();
            var close = new Button { Content = status?.IsBlocked == true ? "Fermer" : "Plus tard", IsCancel = true, Margin = new Thickness(8, 0, 0, 0), Padding = new Thickness(14, 7, 14, 7) };
            close.Click += (s, e) => Close();
            DockPanel.SetDock(close, Dock.Right);
            DockPanel.SetDock(activateButton, Dock.Right);
            buttons.Children.Add(close);
            buttons.Children.Add(activateButton);
            if (status != null && !status.IsBlocked)
            {
                var trial = new Button { Content = "Continuer l'essai" + (status.State == LicenseState.Trial ? " (" + status.DaysLeft + " j)" : string.Empty), Tag = "amber", Padding = new Thickness(14, 7, 14, 7) };
                trial.Click += (s, e) => { CanOpen = true; Close(); };
                DockPanel.SetDock(trial, Dock.Left);
                buttons.Children.Add(trial);
            }
            body.Children.Add(buttons);
            Content = root;
            DanCI.BOQ.UI.Localization.UiLanguage.Attach(this);
        }

        private static UIElement Header()
        {
            var band = new Border { Padding = new Thickness(26, 18, 26, 18), Background = Hex("#FF0D1A33"), BorderBrush = Edge, BorderThickness = new Thickness(0, 0, 0, 1) };
            var row = new StackPanel { Orientation = Orientation.Horizontal };
            var tile = new Grid { Width = 46, Height = 46, Margin = new Thickness(0, 0, 16, 0) };
            tile.Children.Add(new Border { CornerRadius = new CornerRadius(13), Background = Hex("#FF13254A"), BorderBrush = Hex("#6600E5FF"), BorderThickness = new Thickness(1) });
            tile.Children.Add(new Path { Width = 22, Height = 22, Stretch = Stretch.Uniform, Fill = Cyan, Data = DanCI.BOQ.UI.ViewModels.NavIcons.Levels });
            row.Children.Add(tile);
            var text = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
            text.Children.Add(new TextBlock { Text = "Activer DanCI", FontFamily = Display, FontSize = 23, Foreground = TitleInk });
            text.Children.Add(new TextBlock { Text = "Métré & BOQ · Dan Consult Intelligence · activation sans Internet", FontFamily = TextFont, FontSize = 12, Foreground = Sub, Margin = new Thickness(0, 1, 0, 0) });
            row.Children.Add(text);
            band.Child = row;
            return band;
        }

        /// <summary>Carte d'une etape : pastille numerotee, titre, explication, puis son contenu (Add).</summary>
        private sealed class StepBox
        {
            public Border Card;
            public StackPanel Content;
            public void Add(UIElement e) => Content.Children.Add(e);
        }

        private static StepBox Step(string n, string title, string hint)
        {
            var content = new StackPanel { Margin = new Thickness(34, 0, 0, 0) };
            var card = new Border
            {
                Background = StepCard, BorderBrush = Edge, BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(12),
                Padding = new Thickness(16, 13, 16, 14), Margin = new Thickness(0, 12, 0, 0)
            };
            var p = new StackPanel();
            var head = new StackPanel { Orientation = Orientation.Horizontal };
            head.Children.Add(new Border
            {
                Width = 24, Height = 24, CornerRadius = new CornerRadius(12), Margin = new Thickness(0, 0, 10, 0),
                Background = Hex("#2200E5FF"), BorderBrush = Cyan, BorderThickness = new Thickness(1.2),
                Child = new TextBlock { Text = n, Foreground = Cyan, FontFamily = Display, FontSize = 12.5, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center }
            });
            head.Children.Add(new TextBlock { Text = title, FontFamily = Display, FontSize = 14.5, Foreground = TitleInk, VerticalAlignment = VerticalAlignment.Center });
            p.Children.Add(head);
            p.Children.Add(new TextBlock { Text = hint, Foreground = Sub, TextWrapping = TextWrapping.Wrap, FontSize = 12, LineHeight = 17, Margin = new Thickness(34, 3, 0, 8) });
            p.Children.Add(content);
            card.Child = p;
            return new StepBox { Card = card, Content = content };
        }

        private static UIElement Field(string label, TextBox box)
        {
            var row = new DockPanel { Margin = new Thickness(0, 6, 0, 0) };
            row.Children.Add(new TextBlock { Text = label, Width = 150, VerticalAlignment = VerticalAlignment.Center, Foreground = Sub, FontFamily = TextFont });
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

        private string Subject() => "Demande d'activation DanCI — " + nameBox.Text.Trim();

        private string Request() => LicenseManager.RequestText(nameBox.Text, emailBox.Text, machineCode);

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
                MessageBox.Show(this, DanCI.BOQ.UI.Localization.UiLanguage.T(s.Title + "\n\n" + s.Detail), DanCI.BOQ.UI.Localization.UiLanguage.T("DanCI activé"), MessageBoxButton.OK, MessageBoxImage.Information);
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

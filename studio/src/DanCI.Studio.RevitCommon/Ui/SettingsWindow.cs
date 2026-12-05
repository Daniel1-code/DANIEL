using System;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using DanCI.Studio.Common;

namespace DanCI.Studio.RevitCommon.Ui
{
    /// <summary>
    /// Reglages du projet communs au Studio : pays, langue, monnaie, reference normative. Rien n'est impose ;
    /// enregistres a cote de la maquette et comme valeurs par defaut de l'utilisateur.
    /// </summary>
    public sealed class SettingsWindow : Window
    {
        private readonly StudioProjectSettings settings;
        private readonly string projectPath;
        private readonly Localizer tr;
        private readonly ModuleHost host;
        private readonly ComboBox country = new ComboBox(), language = new ComboBox(), currency = new ComboBox(), standards = new ComboBox();
        private readonly TextBox detail = new TextBox();

        public bool Saved { get; private set; }

        public SettingsWindow(ModuleHost host, StudioProjectSettings settings, string projectPath, Localizer tr)
        {
            this.host = host;
            this.settings = settings;
            this.projectPath = projectPath;
            this.tr = tr;
            Title = tr.T("settings.title");
            Width = 620;
            SizeToContent = SizeToContent.Height;
            ResizeMode = ResizeMode.NoResize;
            UiKit.Themed(this);
            MarketCatalog m = host.Market;

            var root = new StackPanel { Margin = new Thickness(22) };
            root.Children.Add(UiKit.Title(tr.T("settings.title")));
            root.Children.Add(UiKit.Label(tr.T("settings.intro"), true));
            foreach (string p in m.Problems) root.Children.Add(UiKit.Banner(p));

            country.ItemsSource = m.Countries.Select(c => new Item(c.Code, c.Name(tr.Language) + " (" + c.Code + ")")).ToList();
            country.DisplayMemberPath = "Text";
            country.SelectedItem = ((System.Collections.IEnumerable)country.ItemsSource).Cast<Item>().FirstOrDefault(i => i.Code == settings.Country);
            country.SelectionChanged += (s, e) =>
            {
                // Pays choisi : sa monnaie est proposee si aucune n'est encore choisie (jamais de conversion).
                if (country.SelectedItem is Item it && currency.SelectedItem == null)
                    currency.SelectedItem = ((System.Collections.IEnumerable)currency.ItemsSource).Cast<Item>().FirstOrDefault(c => c.Code == m.Country(it.Code)?.Currency);
            };
            language.ItemsSource = Localizer.Languages.Select(l => new Item(l.Code, l.Name + (l.Planned ? " — " + tr.T("settings.planned") : string.Empty), !l.Planned)).ToList();
            language.DisplayMemberPath = "Text";
            language.SelectedItem = ((System.Collections.IEnumerable)language.ItemsSource).Cast<Item>().FirstOrDefault(i => i.Code == settings.Language);
            currency.ItemsSource = m.Currencies.Select(c => new Item(c.Code, c.Code + " — " + c.Name(tr.Language))).ToList();
            currency.DisplayMemberPath = "Text";
            currency.SelectedItem = ((System.Collections.IEnumerable)currency.ItemsSource).Cast<Item>().FirstOrDefault(i => i.Code == settings.Currency);
            standards.ItemsSource = m.Standards.Select(s => new Item(s.Code, s.Label(tr.Language))).ToList();
            standards.DisplayMemberPath = "Text";
            standards.SelectedItem = ((System.Collections.IEnumerable)standards.ItemsSource).Cast<Item>().FirstOrDefault(i => i.Code == settings.Standards);
            detail.Text = settings.StandardsDetail ?? string.Empty;
            language.SelectionChanged += (s, e) =>
            {
                if (language.SelectedItem is Item it && !it.Enabled)
                {
                    UiKit.Message(Title, tr.T("settings.language_planned"));
                    language.SelectedItem = ((System.Collections.IEnumerable)language.ItemsSource).Cast<Item>().First(i => i.Code == Localizer.Reference);
                }
            };

            root.Children.Add(Field(tr.T("settings.country"), country));
            root.Children.Add(Field(tr.T("settings.language"), language));
            root.Children.Add(Field(tr.T("settings.currency"), currency));
            root.Children.Add(UiKit.Label(tr.T("settings.currency_note"), true));
            root.Children.Add(Field(tr.T("settings.standards"), standards));
            root.Children.Add(Field(tr.T("settings.standards_detail"), detail));
            root.Children.Add(UiKit.Label(tr.T("settings.rules_note", RuleBook.UserDirectory), true));
            root.Children.Add(UiKit.Label(projectPath == null ? tr.T("settings.where_user") : tr.T("settings.where_project", Path.GetFileName(projectPath)), true));

            var buttons = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(0, 14, 0, 0) };
            buttons.Children.Add(UiKit.Button(tr.T("common.save"), (s, e) => Save(), true));
            buttons.Children.Add(UiKit.Button(tr.T("common.cancel"), (s, e) => Close()));
            root.Children.Add(buttons);
            Content = root;
        }

        private static UIElement Field(string label, Control input)
        {
            var g = new Grid { Margin = new Thickness(0, 6, 0, 0) };
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(200) });
            g.ColumnDefinitions.Add(new ColumnDefinition());
            TextBlock l = UiKit.Label(label);
            l.VerticalAlignment = VerticalAlignment.Center;
            g.Children.Add(l);
            Grid.SetColumn(input, 1);
            input.MinHeight = 26;
            g.Children.Add(input);
            return g;
        }

        private void Save()
        {
            settings.Country = (country.SelectedItem as Item)?.Code;
            settings.Language = (language.SelectedItem as Item)?.Code ?? Localizer.Reference;
            settings.Currency = (currency.SelectedItem as Item)?.Code;
            settings.Standards = (standards.SelectedItem as Item)?.Code;
            settings.StandardsDetail = string.IsNullOrWhiteSpace(detail.Text) ? null : detail.Text.Trim();
            try
            {
                settings.Save(projectPath, StudioProjectSettings.UserDefaultPath);
                host.Log.Info("Réglages enregistrés : pays " + settings.Country + ", langue " + settings.Language + ", monnaie " + settings.Currency + ", référence " + settings.Standards + ".");
                Saved = true;
                Close();
            }
            catch (Exception ex)
            {
                host.Log.Error("Réglages non enregistrés.", ex);
                UiKit.Message(Title, tr.T("settings.save_failed", ex.Message), true);
            }
        }

        private sealed class Item
        {
            public Item(string code, string text, bool enabled = true)
            {
                Code = code;
                Text = text;
                Enabled = enabled;
            }

            public string Code { get; }
            public string Text { get; }
            public bool Enabled { get; }
        }
    }
}

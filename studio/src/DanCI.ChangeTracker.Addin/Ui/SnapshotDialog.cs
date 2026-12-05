using System;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using DanCI.ChangeTracker.Core;
using DanCI.Studio.Common;

using DanCI.Studio.RevitCommon.Ui;

namespace DanCI.ChangeTracker.Addin.Ui
{
    /// <summary>« Prendre un instantane » : libelle, metre du BOQ ou non, fichier.</summary>
    internal sealed class SnapshotDialog : Window
    {
        private readonly TextBox label = new TextBox();
        private readonly CheckBox withQuantities = new CheckBox();
        private readonly TextBlock pathText;
        private readonly Localizer tr;
        private readonly string modelTitle;

        public string Label => label.Text.Trim();
        public bool WithQuantities => withQuantities.IsChecked == true;
        public string FilePath { get; private set; }
        public bool Accepted { get; private set; }

        public SnapshotDialog(string modelPath, string modelTitle, bool withQuantitiesDefault, Localizer tr)
        {
            this.tr = tr;
            this.modelTitle = modelTitle;
            Title = tr.T("snap.title");
            Width = 640;
            SizeToContent = SizeToContent.Height;
            ResizeMode = ResizeMode.NoResize;
            UiKit.Themed(this);

            var root = new StackPanel { Margin = new Thickness(22) };
            root.Children.Add(UiKit.Title(tr.T("snap.title")));
            root.Children.Add(UiKit.Label(tr.T("snap.intro"), true));
            root.Children.Add(UiKit.Label(tr.T("snap.label")));
            label.Text = tr.T("snap.label_default");
            label.Margin = new Thickness(0, 2, 0, 8);
            label.MinHeight = 26;
            root.Children.Add(label);
            withQuantities.Content = tr.T("snap.with_quantities");
            withQuantities.IsChecked = withQuantitiesDefault;
            withQuantities.SetResourceReference(ForegroundProperty, "Fx.Text");
            root.Children.Add(withQuantities);
            root.Children.Add(UiKit.Label(tr.T("snap.with_quantities_note"), true));

            string folder = SnapshotStore.FolderFor(modelPath);
            FilePath = folder == null ? null : Path.Combine(folder, "?");
            pathText = UiKit.Label(folder == null ? tr.T("snap.no_folder") : tr.T("snap.folder", folder), true);
            root.Children.Add(pathText);

            var buttons = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(0, 14, 0, 0) };
            buttons.Children.Add(UiKit.Button(tr.T("snap.take"), (s, e) => Accept(folder), true));
            buttons.Children.Add(UiKit.Button(tr.T("snap.choose_file"), (s, e) => Accept(null)));
            buttons.Children.Add(UiKit.Button(tr.T("common.cancel"), (s, e) => Close()));
            root.Children.Add(buttons);
            Content = root;
        }

        private void Accept(string folder)
        {
            string name = SnapshotStore.FileName(new ModelSnapshot { Label = Label, CreatedAt = DateTime.Now });
            if (folder == null)
            {
                var dlg = new Microsoft.Win32.SaveFileDialog
                {
                    Title = tr.T("snap.title"), FileName = (modelTitle ?? "maquette") + "_" + name,
                    Filter = tr.T("snap.filter") + " (*" + ModelSnapshot.Extension + ")|*" + ModelSnapshot.Extension, AddExtension = true
                };
                if (dlg.ShowDialog(this) != true) return;
                FilePath = dlg.FileName;
            }
            else
            {
                FilePath = Path.Combine(folder, name);
            }
            Accepted = true;
            Close();
        }
    }
}

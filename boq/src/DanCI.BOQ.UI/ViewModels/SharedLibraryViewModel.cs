using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Globalization;
using System.Linq;
using System.Windows.Input;
using DanCI.BOQ.Core.Pricing;
using DanCI.BOQ.UI.Mvvm;

namespace DanCI.BOQ.UI.ViewModels
{
    /// <summary>Ecart entre un prix du projet et celui de l'entreprise.</summary>
    public sealed class PriceGapRow
    {
        private static readonly CultureInfo Fr = CultureInfo.GetCultureInfo("fr-FR");
        public PriceGapRow(PriceGap g) { Gap = g; }
        public PriceGap Gap { get; }
        public string Code => Gap.Code;
        public string Designation => Gap.Designation;
        public string Project => Gap.ProjectPrice.ToString("N2", Fr);
        public string Company => Gap.CompanyPrice.ToString("N2", Fr);
        public string Percent => (Gap.Gap >= 0 ? "+" : string.Empty) + (Gap.Gap * 100m).ToString("0.#", Fr) + " %";
        public string Color => Math.Abs(Gap.Gap) >= 0.15m ? "#FFF0306E" : Math.Abs(Gap.Gap) >= 0.05m ? "#FFFFC21A" : "#FF8FA6C8";
    }

    public partial class BoqWindowViewModel
    {
        private string sharedLibraryPath, sharedLibraryInfo = "Aucune bibliothèque de l'entreprise configurée sur ce poste.", priceRegion, publishNote;
        private bool canPublishPrices;
        private ICommand chooseSharedCommand, createSharedCommand, removeSharedCommand, publishPricesCommand;

        public ObservableCollection<string> RegionChoices { get; } = new ObservableCollection<string>();
        public ObservableCollection<PriceGapRow> PriceGaps { get; } = new ObservableCollection<PriceGapRow>();

        public string SharedLibraryPath { get => sharedLibraryPath; private set { if (Set(ref sharedLibraryPath, value)) { Raise(nameof(HasSharedLibrary)); Raise(nameof(PriceLibraryLabel)); } } }
        public bool HasSharedLibrary => !string.IsNullOrWhiteSpace(sharedLibraryPath);
        public string SharedLibraryInfo { get => sharedLibraryInfo; private set => Set(ref sharedLibraryInfo, value); }
        public bool CanPublishPrices { get => canPublishPrices; private set => Set(ref canPublishPrices, value); }
        public string SharedRoleText { get; private set; } = string.Empty;
        public string PriceGapsSummary { get; private set; } = string.Empty;
        public bool HasRegions => RegionChoices.Count > 1;
        public string PublishNote { get => publishNote; set => Set(ref publishNote, value); }

        /// <summary>Region du projet : le coefficient de la bibliotheque de l'entreprise s'applique a ses prix.</summary>
        public string PriceRegion
        {
            get => priceRegion ?? NoRegion;
            set
            {
                string v = string.IsNullOrWhiteSpace(value) || value == NoRegion ? null : value;
                if (priceRegion == v) return;
                priceRegion = v;
                Raise(nameof(PriceRegion));
                host.RequestPriceRegion(v);
            }
        }

        public const string NoRegion = "(aucune région)";

        /// <summary>Region enregistree dans le fichier projet (chargement, sans relancer de calcul).</summary>
        public void LoadPriceRegion(string region)
        {
            priceRegion = string.IsNullOrWhiteSpace(region) ? null : region;
            Raise(nameof(PriceRegion));
        }

        public ICommand ChooseSharedCommand => chooseSharedCommand ?? (chooseSharedCommand = new RelayCommand(_ =>
        {
            var dialog = new Microsoft.Win32.OpenFileDialog
            {
                Title = "Bibliothèque de prix de l'entreprise (fichier partagé)",
                Filter = "Bibliothèque DanCI (*.json)|*.json"
            };
            if (dialog.ShowDialog() == true) host.RequestSharedLibrary(dialog.FileName, create: false);
        }, _ => !IsBusy));

        public ICommand CreateSharedCommand => createSharedCommand ?? (createSharedCommand = new RelayCommand(_ =>
        {
            var dialog = new Microsoft.Win32.SaveFileDialog
            {
                Title = "Créer la bibliothèque de prix de l'entreprise (dans un dossier partagé)",
                Filter = "Bibliothèque DanCI (*.json)|*.json",
                FileName = "bibliotheque_prix_entreprise.json"
            };
            if (dialog.ShowDialog() == true) host.RequestSharedLibrary(dialog.FileName, create: true);
        }, _ => !IsBusy));

        public ICommand RemoveSharedCommand => removeSharedCommand ?? (removeSharedCommand = new RelayCommand(_ => host.RequestSharedLibrary(null, false), _ => !IsBusy && HasSharedLibrary));

        public ICommand PublishPricesCommand => publishPricesCommand ?? (publishPricesCommand = new RelayCommand(_ =>
        {
            Status = "Publication des prix du projet dans la bibliothèque de l'entreprise…";
            host.RequestPublishPrices(PublishNote);
        }, _ => !IsBusy && CanPublishPrices));

        /// <summary>Etat de la bibliotheque de l'entreprise, ecarts du projet, droits de publication (appele par l'hote).</summary>
        public void SetSharedLibrary(SharedLibraryState state, bool canPublish, bool isManager, IEnumerable<PriceGap> gaps)
        {
            SharedLibraryPath = state?.Path;
            SharedLibraryInfo = SharedPriceLibrary.Describe(state);
            CanPublishPrices = canPublish;
            SharedRoleText = state?.Library == null ? string.Empty
                : isManager ? "Vous êtes gestionnaire : vous pouvez publier les prix de ce projet dans la bibliothèque de l'entreprise."
                : "Lecture seule : vos prix modifiés sont enregistrés dans la bibliothèque du PROJET ; seuls les gestionnaires (" +
                  string.Join(", ", state.Library.Managers ?? new List<string>()) + ") publient dans celle de l'entreprise.";
            RegionChoices.Clear();
            RegionChoices.Add(NoRegion);
            foreach (string r in (state?.Library?.Regions?.Keys ?? Enumerable.Empty<string>()).OrderBy(r => r, StringComparer.CurrentCulture))
                RegionChoices.Add(r);
            PriceGaps.Clear();
            var list = (gaps ?? Enumerable.Empty<PriceGap>()).ToList();
            foreach (PriceGap g in list.Take(50)) PriceGaps.Add(new PriceGapRow(g));
            PriceGapsSummary = state?.Library == null ? string.Empty
                : list.Count == 0 ? "Aucun écart : les prix du projet sont ceux de l'entreprise."
                : list.Count + " prix du projet diffèrent de la bibliothèque de l'entreprise (les plus grands écarts d'abord).";
            foreach (string n in new[] { nameof(SharedRoleText), nameof(PriceGapsSummary), nameof(HasRegions), nameof(PriceRegion) }) Raise(n);
        }
    }
}

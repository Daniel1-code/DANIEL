using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Windows.Input;
using DanCI.BOQ.Core;
using DanCI.BOQ.Core.Pricing;
using DanCI.BOQ.UI.Mvvm;

namespace DanCI.BOQ.UI.ViewModels
{
    /// <summary>Un prix trouve dans la mercuriale pour un article ou un materiau (liste deroulante de la revue).</summary>
    public sealed class MercurialeChoice
    {
        public MercurialeChoice(MercurialeCandidate c, string currencyCode)
        {
            Candidate = c;
            string price = c.Price.HasValue ? c.Price.Value.ToString("N2", CultureInfo.GetCultureInfo("fr-FR")) + " " + currencyCode : "pas de prix dans cette colonne";
            Label = (c.Line.Code != null ? c.Line.Code + " — " : string.Empty) + c.Line.Designation + " (" + (c.Line.Unit ?? "unité ?") + ") → " + price +
                    (c.UnitNote != null && c.Factor != 1m ? " [" + c.UnitNote + "]" : string.Empty) +
                    "  · ressemblance " + Math.Round(c.Score * 100) + " %";
        }

        public MercurialeCandidate Candidate { get; }
        public string Label { get; }
        public override string ToString() => Label;
    }

    /// <summary>Ligne de la revue : rien n'est applique tant que la case n'est pas cochee.</summary>
    public sealed class MercurialeReviewRow : ObservableObject
    {
        private bool apply;
        private MercurialeChoice selected;

        public MercurialeReviewRow(MercurialeProposal p, string currencyCode)
        {
            Proposal = p;
            Choices = p.Candidates.Select(c => new MercurialeChoice(c, currencyCode)).ToList();
            selected = Choices.FirstOrDefault();
            apply = p.Confident;
        }

        public MercurialeProposal Proposal { get; }
        public MercurialeTarget Target => Proposal.Target;
        public string KindText => Target.Kind == MercurialeTargetKind.Article ? "Article " + Target.Key : "Matériau";
        public string Designation => Target.Designation;
        public string Unit => Target.Unit;
        public string CurrentText => Target.CurrentPrice.HasValue ? Target.CurrentPrice.Value.ToString("N2", CultureInfo.GetCultureInfo("fr-FR")) : "—";
        public IReadOnlyList<MercurialeChoice> Choices { get; }
        public bool HasChoices => Choices.Count > 0;
        public string ConfidenceText => !HasChoices ? "rien de ressemblant" : Proposal.Confident ? "sûr" : "à vérifier";

        public MercurialeChoice Selected
        {
            get => selected;
            set { if (Set(ref selected, value)) Raise(nameof(NewPriceText)); }
        }

        public decimal? NewPrice => selected?.Candidate.Price;
        public string NewPriceText => NewPrice.HasValue ? NewPrice.Value.ToString("N2", CultureInfo.GetCultureInfo("fr-FR")) : "—";

        public bool Apply
        {
            get => apply;
            set => Set(ref apply, value && NewPrice.HasValue);
        }
    }

    /// <summary>
    /// 0.238.0 : import d'une mercuriale officielle (CSV / Excel) et BOQ en anglais.
    /// La mercuriale propose des prix ; l'utilisateur coche ce qu'il garde, puis enregistre comme d'habitude.
    /// </summary>
    public sealed partial class BoqWindowViewModel
    {
        private MercurialeTable mercuriale;
        private string mercurialeColumn;
        private Currency mercurialeCurrency;
        private bool mercurialeCurrencySet;
        private string mercurialeInfo = "Aucune mercuriale chargée. Importez la liste de prix officielle (Excel ou CSV) : DanCI propose un prix pour chaque article et chaque matériau, vous cochez ce que vous gardez.";
        private ICommand importMercurialeCommand, applyMercurialeCommand, closeMercurialeCommand, checkConfidentCommand, uncheckAllCommand;
        private ICommand exportEnglishCommand, englishGlossaryCommand;

        public ObservableCollection<MercurialeReviewRow> MercurialeRows { get; } = new ObservableCollection<MercurialeReviewRow>();
        public bool HasMercuriale => mercuriale != null;
        public string MercurialeInfo { get => mercurialeInfo; private set => Set(ref mercurialeInfo, value); }
        public IReadOnlyList<string> MercurialeColumns => mercuriale?.PriceColumns ?? new List<string>();

        /// <summary>Colonne de prix choisie (ex. « Kinshasa », « Prix HT ») : la revue se refait aussitot.</summary>
        public string MercurialeColumn
        {
            get => mercurialeColumn;
            set { if (Set(ref mercurialeColumn, value)) BuildMercurialeReview(); }
        }

        /// <summary>Devise des prix de la mercuriale (par defaut celle du devis).</summary>
        public Currency MercurialeCurrency
        {
            get => mercurialeCurrencySet ? mercurialeCurrency : Settings.Currency;
            set
            {
                mercurialeCurrencySet = true;
                if (Set(ref mercurialeCurrency, value)) BuildMercurialeReview();
            }
        }

        public ICommand ImportMercurialeCommand => importMercurialeCommand ?? (importMercurialeCommand = new RelayCommand(_ =>
        {
            var dlg = new Microsoft.Win32.OpenFileDialog
            {
                Title = "Importer une mercuriale de prix (liste officielle publiée par le ministère, la province…)",
                Filter = "Mercuriale (*.xlsx;*.xlsm;*.csv;*.txt)|*.xlsx;*.xlsm;*.csv;*.txt|Tous les fichiers (*.*)|*.*"
            };
            if (dlg.ShowDialog() != true) return;
            Status = "Lecture de la mercuriale…";
            host.RequestMercuriale(dlg.FileName, (table, problem) =>
            {
                if (table == null)
                {
                    Status = "Mercuriale non lue : " + problem;
                    return;
                }
                mercuriale = table;
                mercurialeColumn = table.PriceColumns.FirstOrDefault();
                Raise(nameof(HasMercuriale));
                Raise(nameof(MercurialeColumns));
                Raise(nameof(MercurialeColumn));
                Raise(nameof(MercurialeCurrency));
                BuildMercurialeReview();
                Status = "Mercuriale « " + table.Name + " » lue : " + table.Lines.Count + " ligne(s) de prix. Vérifiez les propositions dans l'onglet « Prix unitaires ».";
            });
        }, _ => !IsBusy));

        /// <summary>Rapproche la mercuriale des articles (onglet Prix unitaires) et des materiaux (sous-detail).</summary>
        private void BuildMercurialeReview()
        {
            MercurialeRows.Clear();
            if (mercuriale == null) return;
            var targets = new List<MercurialeTarget>();
            foreach (PriceRow p in Settings.Prices.Where(p => p.IsArticle))
            {
                NumberInput.TryParse(p.UnitPrice, out decimal? current);
                targets.Add(new MercurialeTarget { Kind = MercurialeTargetKind.Article, Key = p.Code, Designation = p.Designation, Unit = p.UnitSymbol, CurrentPrice = current });
            }
            bool sameCurrency = MercurialeCurrency == Settings.Currency;
            if (sameCurrency)
                foreach (MaterialPriceRow m in SubDetailMaterials)
                {
                    NumberInput.TryParse(m.PriceInput, out decimal? current);
                    targets.Add(new MercurialeTarget { Kind = MercurialeTargetKind.Material, Key = m.Material, Designation = m.Material, Unit = m.Unit, CurrentPrice = current });
                }
            string code = MercurialeCurrency.ToString();
            List<MercurialeProposal> proposals = Mercuriale.Match(mercuriale, mercurialeColumn, targets);
            // Les propositions trouvees d'abord (sures puis a verifier), puis les articles sans correspondance.
            foreach (MercurialeProposal p in proposals.OrderByDescending(p => p.Candidates.Count > 0).ThenByDescending(p => p.Confident)
                         .ThenByDescending(p => p.Best?.Score ?? 0).ThenBy(p => p.Target.Designation, StringComparer.CurrentCulture))
                MercurialeRows.Add(new MercurialeReviewRow(p, code));
            int found = proposals.Count(p => p.Candidates.Count > 0), sure = proposals.Count(p => p.Confident);
            MercurialeInfo = "Mercuriale « " + mercuriale.Name + " »" + (mercurialeColumn != null ? ", colonne « " + mercurialeColumn + " »" : string.Empty) + " : " +
                             found + " rapprochement(s) sur " + proposals.Count + " prix du projet, dont " + sure + " sûr(s) (déjà cochés). " +
                             "Les autres sont à vérifier : choisissez la bonne ligne puis cochez. Rien n'est modifié avant « Appliquer les prix cochés »." +
                             (sameCurrency ? string.Empty : " Les prix des matériaux du sous-détail ne sont pas proposés : la mercuriale n'est pas dans la devise du devis.") +
                             (mercuriale.Notes.Count > 0 ? " Remarque : " + string.Join(" ; ", mercuriale.Notes) : string.Empty);
        }

        public ICommand CheckConfidentCommand => checkConfidentCommand ?? (checkConfidentCommand = new RelayCommand(_ =>
        {
            foreach (MercurialeReviewRow r in MercurialeRows) r.Apply = r.Proposal.Confident;
        }, _ => MercurialeRows.Count > 0));

        public ICommand UncheckAllCommand => uncheckAllCommand ?? (uncheckAllCommand = new RelayCommand(_ =>
        {
            foreach (MercurialeReviewRow r in MercurialeRows) r.Apply = false;
        }, _ => MercurialeRows.Count > 0));

        /// <summary>Recopie les prix coches dans les grilles ; l'enregistrement reste celui de l'utilisateur.</summary>
        public ICommand ApplyMercurialeCommand => applyMercurialeCommand ?? (applyMercurialeCommand = new RelayCommand(_ =>
        {
            int articles = 0, materials = 0;
            foreach (MercurialeReviewRow r in MercurialeRows.Where(r => r.Apply && r.NewPrice.HasValue))
            {
                MercurialeCandidate c = r.Selected.Candidate;
                string source = Mercuriale.SourceText(mercuriale, mercurialeColumn, c);
                if (r.Target.Kind == MercurialeTargetKind.Article)
                {
                    PriceRow p = Settings.Prices.FirstOrDefault(x => x.IsArticle && x.Code == r.Target.Key);
                    if (p == null) continue;
                    p.UnitPrice = NumberInput.Format(Math.Round(r.NewPrice.Value, 2));
                    p.Currency = MercurialeCurrency;
                    p.Date = DateTime.Today;
                    p.Source = source;
                    articles++;
                }
                else
                {
                    MaterialPriceRow m = SubDetailMaterials.FirstOrDefault(x => x.Material == r.Target.Key);
                    if (m == null) continue;
                    m.PriceInput = NumberInput.Format(Math.Round(r.NewPrice.Value, 2));
                    materials++;
                }
            }
            Status = articles + " prix d'article(s) et " + materials + " prix de matériau(x) recopiés depuis la mercuriale. " +
                     (articles > 0 ? "Cliquez « Enregistrer les paramètres du projet » pour les garder. " : string.Empty) +
                     (materials > 0 ? "Pour les matériaux, enregistrez aussi le sous-détail." : string.Empty);
        }, _ => MercurialeRows.Any(r => r.Apply)));

        public ICommand CloseMercurialeCommand => closeMercurialeCommand ?? (closeMercurialeCommand = new RelayCommand(_ =>
        {
            mercuriale = null;
            MercurialeRows.Clear();
            Raise(nameof(HasMercuriale));
            Raise(nameof(MercurialeColumns));
        }));

        /// <summary>BOQ anglais (Excel + PDF) : memes montants que le devis francais, fichiers separes.</summary>
        public ICommand ExportEnglishCommand => exportEnglishCommand ?? (exportEnglishCommand = new RelayCommand(_ => host.RequestExportEnglish(),
            _ => !IsBusy && outcome?.Boq != null));

        /// <summary>Ouvre le glossaire anglais de l'utilisateur, avec les textes encore en francais a traduire.</summary>
        public ICommand EnglishGlossaryCommand => englishGlossaryCommand ?? (englishGlossaryCommand = new RelayCommand(_ => host.RequestEnglishGlossary()));
    }
}

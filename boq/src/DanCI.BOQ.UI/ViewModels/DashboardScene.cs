using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Globalization;
using System.Linq;
using System.Net.Http;
using System.Windows.Input;
using DanCI.BOQ.Core.Dashboard;
using DanCI.BOQ.Core.Planning;
using DanCI.BOQ.UI.Mvvm;

namespace DanCI.BOQ.UI.ViewModels
{
    /// <summary>
    /// Carte d'un jour de prevision (0.181.0) : valeurs du service seulement (une valeur absente reste « — »),
    /// barre des temperatures placee sur l'ecart min-max de la semaine, etiquette courte du conseil travaux.
    /// </summary>
    public sealed class ForecastCard
    {
        private static readonly CultureInfo Fr = CultureInfo.GetCultureInfo("fr-FR");

        public ForecastCard(DayForecast f, double weekMin, double weekMax)
        {
            Day = f;
            double span = weekMax - weekMin;
            if (f.MinC.HasValue && f.MaxC.HasValue && span > 0.01)
            {
                double a = (f.MinC.Value - weekMin) / span, b = (f.MaxC.Value - weekMin) / span;
                BarBefore = new System.Windows.GridLength(Math.Max(0, a), System.Windows.GridUnitType.Star);
                BarFill = new System.Windows.GridLength(Math.Max(0.06, b - a), System.Windows.GridUnitType.Star);
                BarAfter = new System.Windows.GridLength(Math.Max(0, 1 - b), System.Windows.GridUnitType.Star);
                HasBar = true;
            }
            else if (f.MinC.HasValue && f.MaxC.HasValue)
            {
                HasBar = true;   // toute la semaine a la meme temperature : barre pleine
            }
            if (f.RainChancePct.HasValue)
            {
                double r = Math.Max(0, Math.Min(100, f.RainChancePct.Value)) / 100.0;
                RainFill = new System.Windows.GridLength(r, System.Windows.GridUnitType.Star);
                RainRest = new System.Windows.GridLength(1 - r, System.Windows.GridUnitType.Star);
            }
        }

        public DayForecast Day { get; }
        public WeatherKind Kind => Day.Kind;
        public string DayText => Day.DayText;
        public bool IsToday => Day.Date.Date == DateTime.Today;
        public string Name => Day.Name;
        public string MaxText => Day.MaxC.HasValue ? Day.MaxC.Value.ToString("0", Fr) + "°" : "—";
        public string MinText => Day.MinC.HasValue ? Day.MinC.Value.ToString("0", Fr) + "°" : "—";
        public bool HasBar { get; }
        public System.Windows.GridLength BarBefore { get; } = new System.Windows.GridLength(0, System.Windows.GridUnitType.Star);
        public System.Windows.GridLength BarFill { get; } = new System.Windows.GridLength(1, System.Windows.GridUnitType.Star);
        public System.Windows.GridLength BarAfter { get; } = new System.Windows.GridLength(0, System.Windows.GridUnitType.Star);
        public bool HasRainChance => Day.RainChancePct.HasValue;
        public System.Windows.GridLength RainFill { get; } = new System.Windows.GridLength(0, System.Windows.GridUnitType.Star);
        public System.Windows.GridLength RainRest { get; } = new System.Windows.GridLength(1, System.Windows.GridUnitType.Star);
        public string RainChanceText => Day.RainChancePct.HasValue ? Day.RainChancePct.Value.ToString("0", Fr) + " %" : "—";
        public string RainMmText => Day.RainMm.HasValue && Day.RainMm.Value > 0 ? Day.RainMm.Value.ToString("0.#", Fr) + " mm" : string.Empty;
        public string WindText => Day.WindMaxKmh.HasValue ? Day.WindMaxKmh.Value.ToString("0", Fr) + " km/h" : "—";
        public bool Favorable => Day.Favorable;
        public string Advice => Day.Advice;
        public string AdviceColor => Day.AdviceColor;

        /// <summary>Etiquette courte : « Favorable », sinon les causes (« Pluie · Vent fort »), lues dans le conseil complet.</summary>
        public string Badge
        {
            get
            {
                if (Day.Favorable) return "Favorable";
                if (string.IsNullOrEmpty(Day.Advice)) return "—";
                if (Day.Advice.StartsWith("Prévision incomplète", StringComparison.Ordinal)) return "Incomplet";
                var causes = Day.Advice.Split(new[] { " ; " }, StringSplitOptions.RemoveEmptyEntries)
                                       .Select(p => p.Split(':')[0].Trim())
                                       .Where(p => p.Length > 0)
                                       .Select(p => char.ToUpper(p[0], Fr) + p.Substring(1))
                                       .ToList();
                return causes.Count == 0 ? "Prudence" : string.Join(" · ", causes);
            }
        }

        public string BadgeGlyph => Day.Favorable ? "M4,12.5 L9.5,18 L20,6.5" : "M12,4 L12,14 M12,19 L12,19.5";
    }

    /// <summary>Carte chiffre du tableau de bord (beton, armatures, coffrage, elements lus).</summary>
    public sealed class KpiCard
    {
        public string Label { get; set; }
        public string ValueText { get; set; }
        public string Unit { get; set; }
        public string Origin { get; set; }
        public bool HasOrigin => !string.IsNullOrEmpty(Origin);
        public string OriginColor { get; set; }
        public string Color { get; set; }
        /// <summary>Materiaux Revit de la maquette pour cette carte (vide pour un comptage).</summary>
        public string Materials { get; set; }
        /// <summary>Discipline (Structure, Architecture, Plomberie, Électricité, CVC) ; vide : toujours affichee.</summary>
        public string Discipline { get; set; }
        public bool HasMaterials => !string.IsNullOrEmpty(Materials);
        /// <summary>Une barre par niveau (hauteur en pixels, 2..34).</summary>
        public List<KpiBar> Bars { get; } = new List<KpiBar>();
    }

    /// <summary>Bouton du filtre des cartes par discipline (0.200.0).</summary>
    public sealed class DisciplineChip : INotifyPropertyChanged
    {
        private bool isOn;
        public string Name { get; set; }
        public int Count { get; set; }
        public string Text => Name + "  " + Count;
        public bool IsOn
        {
            get => isOn;
            set
            {
                if (isOn == value) return;
                isOn = value;
                PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(IsOn)));
            }
        }
        public event PropertyChangedEventHandler PropertyChanged;
    }

    public sealed class KpiBar : INotifyPropertyChanged
    {
        private bool isFocus;
        public double Height { get; set; }
        public string Tip { get; set; }
        /// <summary>Niveau Revit de la barre (0.188.0 : la barre du niveau choisi ressort).</summary>
        public string Level { get; set; }
        public bool IsFocus
        {
            get => isFocus;
            set
            {
                if (value == isFocus) return;
                isFocus = value;
                PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(IsFocus)));
                PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(Opacity)));
            }
        }
        public double Opacity => isFocus ? 1.0 : 0.45;
        public event PropertyChangedEventHandler PropertyChanged;
    }

    /// <summary>Etape de la visite guidee (0.190.0) : un niveau, deja vu, en cours ou a venir.</summary>
    public sealed class TourDot
    {
        public string Label { get; set; }
        public bool IsCurrent { get; set; }
        public bool IsDone { get; set; }
        public double Opacity => IsCurrent || IsDone ? 1.0 : 0.0;
        /// <summary>Non nul seulement pour l'etape en cours pendant la visite : sa barre se remplit en 4,5 s.</summary>
        public object GrowKey { get; set; }
        public string Color => IsCurrent ? "#FF22E4FF" : "#998FA6C8";
    }

    /// <summary>Un ouvrage de la fiche du niveau selectionne.</summary>
    public sealed class LevelCardItem
    {
        public string Designation { get; set; }
        public string QuantityText { get; set; }
        public string Origin { get; set; }
        public string OriginColor { get; set; }
        public double BarWidth { get; set; }
    }

    /// <summary>Ligne de l'extrait du BOQ.</summary>
    public sealed class ExtractRow
    {
        public string Code { get; set; }
        public string Designation { get; set; }
        public string Origin { get; set; }
        public string OriginColor { get; set; }
        public string Unit { get; set; }
        public string QuantityText { get; set; }
    }

    /// <summary>
    /// Partie vivante du tableau de bord (0.123.0) : cartes chiffres, fiche du niveau survole, simulation
    /// 4D semaine par semaine, extrait du BOQ. Tout vient de <see cref="DashboardVisuals"/> (l'analyse) :
    /// rien n'est invente ; une donnee absente est ecrite.
    /// </summary>
    public sealed class DashboardScene : INotifyPropertyChanged
    {
        private static readonly CultureInfo Fr = CultureInfo.GetCultureInfo("fr-FR");
        private static readonly string[] KpiColors = { "#FF22E4FF", "#FFFF8A00", "#FFFFC233", "#FF8B6CFF" };
        public const double CardBarMax = 34.0;
        public const double ItemBarMax = 220.0;

        public static DashboardScene Empty { get; } = new DashboardScene(null);

        private readonly DashboardVisuals visuals;
        private string selectedLevel;
        private int week;
        private System.Windows.Threading.DispatcherTimer player;

        public event PropertyChangedEventHandler PropertyChanged;

        public DashboardScene(DashboardVisuals v)
        {
            visuals = v;
            if (v == null) return;
            for (int k = 0; k < v.Kpis.Count; k++)
            {
                DanCI.BOQ.Core.Dashboard.KpiTile t = v.Kpis[k];
                var card = new KpiCard
                {
                    Label = t.Label,
                    ValueText = t.Value.ToString(t.Unit == "t" ? "N1" : t.Unit == "m³" ? "N1" : "N0", Fr),
                    Unit = t.Unit,
                    Origin = t.Origin,
                    OriginColor = OriginColorOf(t.Origin),
                    Color = string.IsNullOrEmpty(t.Color) ? KpiColors[k % KpiColors.Length] : t.Color,
                    Materials = t.Materials ?? string.Empty,
                    Discipline = t.Discipline ?? string.Empty
                };
                decimal max = t.PerLevel.Count == 0 ? 0m : t.PerLevel.Max();
                for (int i = 0; i < t.PerLevel.Count; i++)
                {
                    string level = i < v.Levels.Count ? v.Levels[i].Label : string.Empty;
                    card.Bars.Add(new KpiBar
                    {
                        Height = max <= 0m ? 2 : Math.Max(2, (double)(t.PerLevel[i] / max) * CardBarMax),
                        Tip = level + " : " + t.PerLevel[i].ToString("N1", Fr) + " " + t.Unit,
                        Level = i < v.Levels.Count ? v.Levels[i].Level : null
                    });
                }
                AllKpis.Add(card);
            }
            // Filtre par discipline (0.200.0) : seulement les disciplines presentes dans la maquette.
            var present = DanCI.BOQ.Core.Dashboard.DashboardVisuals.Disciplines
                .Where(d => AllKpis.Any(c => c.Discipline == d)).ToList();
            int materialCards = AllKpis.Count(c => !string.IsNullOrEmpty(c.Discipline));
            if (present.Count > 1) Disciplines.Add(new DisciplineChip { Name = AllDisciplines, Count = materialCards });
            foreach (string d in present) Disciplines.Add(new DisciplineChip { Name = d, Count = AllKpis.Count(c => c.Discipline == d) });
            // Peu de cartes : tout montrer ; beaucoup : la premiere discipline presente (le filtre montre les autres).
            discipline = present.Count <= 1 || materialCards <= MaxCardsAtOnce ? AllDisciplines : present[0];
            ApplyDiscipline();
            foreach (ExtractLine e in v.Extract)
            {
                Extract.Add(new ExtractRow
                {
                    Code = e.Code,
                    Designation = e.Designation,
                    Origin = e.Origin,
                    OriginColor = OriginColorOf(e.Origin),
                    Unit = e.Unit,
                    QuantityText = e.Quantity.ToString(e.Unit == "kg" || e.Unit == "U" ? "N0" : "N1", Fr)
                });
            }
            LevelSlab largest = v.Levels.OrderByDescending(l => l.Amount).FirstOrDefault();
            selectedLevel = largest?.Level;
            FocusBars();
            week = v.HasWeeks ? v.Weeks.Count - 1 : 0;
        }

        public bool HasData => visuals != null;
        /// <summary>Toutes les cartes de la maquette (toutes disciplines).</summary>
        public List<KpiCard> AllKpis { get; } = new List<KpiCard>();
        /// <summary>Cartes affichees : celles de la discipline choisie, puis les elements lus.</summary>
        public List<KpiCard> Kpis { get; private set; } = new List<KpiCard>();
        public bool HasKpis => AllKpis.Count > 0;
        public const string AllDisciplines = "Tout";
        /// <summary>Au-dela de ce nombre de cartes materiaux, le tableau de bord s'ouvre sur une seule discipline.</summary>
        public const int MaxCardsAtOnce = 6;
        private string discipline = AllDisciplines;
        /// <summary>Boutons du filtre : « Tout » puis chaque discipline presente, avec son nombre de cartes.</summary>
        public List<DisciplineChip> Disciplines { get; } = new List<DisciplineChip>();
        public bool HasDisciplines => Disciplines.Count > 1;
        public string Discipline => discipline;
        private RelayCommand disciplineCommand;
        public ICommand DisciplineCommand => disciplineCommand ?? (disciplineCommand = new RelayCommand(p =>
        {
            string d = p as string;
            if (string.IsNullOrEmpty(d) || d == discipline) return;
            discipline = d;
            ApplyDiscipline();
        }));

        private void ApplyDiscipline()
        {
            Kpis = AllKpis.Where(c => string.IsNullOrEmpty(c.Discipline) || discipline == AllDisciplines || c.Discipline == discipline).ToList();
            foreach (DisciplineChip c in Disciplines) c.IsOn = c.Name == discipline;
            Raise(nameof(Kpis));
            Raise(nameof(Discipline));
        }
        public List<ExtractRow> Extract { get; } = new List<ExtractRow>();
        public bool HasExtract => Extract.Count > 0;
        public bool NoExtract => Extract.Count == 0;
        public string ExtractChip => visuals == null ? string.Empty : visuals.ExtractTotal + " article(s)";
        public string LevelsChip => visuals == null ? "—" : visuals.Levels.Count + " niveau(x)";
        public string HealthText => visuals?.HealthScore.HasValue == true ? visuals.HealthScore.Value.ToString(Fr) : "—";
        public double HealthAngle => visuals?.HealthScore.HasValue == true ? visuals.HealthScore.Value * 3.6 : 0;

        public static string OriginColorOf(string origin)
        {
            if (string.IsNullOrEmpty(origin)) return Neon.Muted;
            if (origin == OriginText.Model) return Neon.Green;
            if (origin == OriginText.Estimated) return Neon.Orange;
            if (origin == OriginText.Manual) return "#FF8B6CFF";
            if (origin.EndsWith(OriginText.Model, StringComparison.Ordinal)) return Neon.Yellow;
            return Neon.Red;
        }

        // ---- Fiche du niveau (survol du batiment)

        /// <summary>Niveau affiche dans la fiche (nom Revit). Le batiment le met a jour au survol.</summary>
        public string SelectedLevel
        {
            get => selectedLevel;
            set
            {
                if (value == null || value == selectedLevel) return;
                selectedLevel = value;
                Raise(nameof(SelectedLevel));
                Raise(nameof(LevelName));
                Raise(nameof(LevelSubtitle));
                Raise(nameof(LevelItems));
                Raise(nameof(HasLevelItems));
                FocusBars();
                Raise(nameof(LevelBrief));
                Raise(nameof(TourDots));
                Raise(nameof(TourStepText));
                Raise(nameof(LevelShareText));
                Raise(nameof(LevelAmountText));
                Raise(nameof(LevelShareWidth));
                Raise(nameof(LevelShareStar));
                Raise(nameof(LevelShareRest));
                Raise(nameof(ChartLevel));
                Raise(nameof(ChartScopeText));
            }
        }

        // ---- Graphiques en direct lies au niveau (0.188.0, affichage seulement)

        private bool chartsFollowLevel = true;

        private void FocusBars()
        {
            foreach (KpiCard c in AllKpis)
                foreach (KpiBar b in c.Bars) b.IsFocus = selectedLevel == null || string.Equals(b.Level, selectedLevel, StringComparison.Ordinal);
        }

        /// <summary>Vrai : les 4 graphiques en direct suivent le niveau choisi ; faux : tout le batiment.</summary>
        public bool ChartsFollowLevel
        {
            get => chartsFollowLevel;
            set
            {
                if (value == chartsFollowLevel) return;
                chartsFollowLevel = value;
                Raise(nameof(ChartsFollowLevel));
                Raise(nameof(ChartsWholeBuilding));
                Raise(nameof(ChartLevel));
                Raise(nameof(ChartScopeText));
            }
        }

        public bool ChartsWholeBuilding
        {
            get => !chartsFollowLevel;
            set => ChartsFollowLevel = !value;
        }

        /// <summary>Niveau donne aux graphiques (null = tout le batiment). Un clic dans un graphique choisit le niveau partout.</summary>
        public string ChartLevel
        {
            get => chartsFollowLevel ? selectedLevel : null;
            set
            {
                if (string.IsNullOrEmpty(value)) return;
                SelectedLevel = value;
                ChartsFollowLevel = true;
            }
        }

        public string ChartScopeText => visuals == null ? "—" : chartsFollowLevel && Slab != null ? "Niveau suivi : " + Slab.Label : "Tout le bâtiment";

        /// <summary>Fiche du niveau : part du devis (texte, et largeur de la jauge sur 100).</summary>
        public string LevelShareText => Slab == null ? "—" : (Slab.Share * 100m).ToString("0", Fr) + " %";
        public string LevelAmountText => Slab == null ? string.Empty : Slab.Amount.ToString("N2", Fr) + " " + visuals.Currency;
        public double LevelShareWidth => Slab == null ? 0 : Math.Max(0, Math.Min(100, (double)Slab.Share * 100));
        public System.Windows.GridLength LevelShareStar => new System.Windows.GridLength(Math.Max(0.0001, LevelShareWidth), System.Windows.GridUnitType.Star);
        public System.Windows.GridLength LevelShareRest => new System.Windows.GridLength(Math.Max(0.0001, 100 - LevelShareWidth), System.Windows.GridUnitType.Star);

        private LevelSlab Slab => visuals?.Levels.FirstOrDefault(l => l.Level == selectedLevel);

        public string LevelName => Slab?.Label ?? "Aucun niveau";
        public string LevelSubtitle
        {
            get
            {
                LevelSlab s = Slab;
                if (s == null) return "Lancez l'analyse : la fiche montre les ouvrages du niveau survolé.";
                return s.ItemCount + " ouvrage(s) sur ce niveau · " + s.Amount.ToString("N2", Fr) + " " + visuals.Currency +
                       " · " + (s.Share * 100m).ToString("0", Fr) + " % du devis";
            }
        }

        public List<LevelCardItem> LevelItems
        {
            get
            {
                LevelSlab s = Slab;
                if (s == null) return new List<LevelCardItem>();
                return s.Items.Select(i => new LevelCardItem
                {
                    Designation = i.Designation,
                    QuantityText = i.Quantity.ToString(i.Unit == "kg" || i.Unit == "U" ? "N0" : "N1", Fr) + " " + i.Unit,
                    Origin = i.Origin,
                    OriginColor = OriginColorOf(i.Origin),
                    BarWidth = Math.Max(4, i.Bar * ItemBarMax)
                }).ToList();
            }
        }

        public bool HasLevelItems => LevelItems.Count > 0;

        // ---- Simulation 4D

        public bool HasWeeks => visuals?.HasWeeks == true;
        public bool NoWeeks => !HasWeeks;
        public int WeekMax => HasWeeks ? visuals.Weeks.Count - 1 : 0;

        public int Week
        {
            get => week;
            set
            {
                int v = Math.Max(0, Math.Min(WeekMax, value));
                if (v == week) return;
                week = v;
                Raise(nameof(Week));
                Raise(nameof(BuildProgress));
                Raise(nameof(WeekText));
                Raise(nameof(WeekDetail));
                RaiseWeather();
            }
        }

        // ---- Meteo du site (0.142.0) : journal de chantier pendant la simulation, meteo en direct a la demande

        private static readonly HttpClient Http = new HttpClient { Timeout = TimeSpan.FromSeconds(10) };
        private SiteDiary diary;
        private SiteLocationInfo siteLocation;
        private WeatherInfo live;
        private bool fetching;
        private string liveStatus;
        private RelayCommand liveCommand;

        /// <summary>Sources de la meteo : journal relu (lecture seule) et emplacement Revit du projet.</summary>
        public void SetWeatherSources(SiteDiary d, SiteLocationInfo site)
        {
            diary = d;
            siteLocation = site;
            RaiseWeather();
        }

        /// <summary>Meteo affichee : semaine simulee (journal) ; batiment complet = meteo en direct si demandee, sinon les 7 derniers jours du journal.</summary>
        public WeatherInfo CurrentWeather
        {
            get
            {
                if (visuals == null) return WeatherInfo.NotRecorded(string.Empty);
                DateTime today = DateTime.Today;
                if (!HasWeeks || week >= WeekMax)
                {
                    if (live != null) return live;
                    WeatherInfo recent = SiteWeather.FromDiary(diary, today.AddDays(-6), today);
                    if (recent.IsKnown) recent.Detail = "7 derniers jours. " + recent.Detail;
                    return recent;
                }
                BuildWeek w = visuals.Weeks[week];
                if (w.Date.Date > today)
                    return new WeatherInfo { Kind = WeatherKind.Unknown, Text = "Semaine à venir", Detail = "La météo d'une semaine future n'est pas connue : rien n'est inventé." };
                return SiteWeather.FromDiary(diary, w.Date, w.Date.AddDays(6));
            }
        }

        public WeatherKind WeatherKind => CurrentWeather.Kind;
        public string WeatherIcon => CurrentWeather.IsKnown ? CurrentWeather.Icon : "?";
        public string WeatherTitle => CurrentWeather.Text;
        public string WeatherSource
        {
            get
            {
                WeatherInfo w = CurrentWeather;
                if (ReferenceEquals(w, live)) return "en direct";
                if (!HasWeeks || week >= WeekMax) return w.IsKnown ? "journal · 7 derniers jours" : "journal de chantier";
                return "journal · semaine " + (week + 1);
            }
        }

        public string WeatherDetail => CurrentWeather.Detail + Environment.NewLine + SiteText + (string.IsNullOrEmpty(liveStatus) ? string.Empty : Environment.NewLine + liveStatus);

        public string SiteText => siteLocation == null
            ? "Emplacement du projet non renseigné dans Revit (Gérer > Emplacement) : météo en direct impossible."
            : "Emplacement Revit : " + siteLocation.Text + ". Vérifiez-le dans Gérer > Emplacement.";

        public string LiveTip => "Demande la météo actuelle au service gratuit Open-Meteo (internet) pour l'emplacement du projet dans Revit" +
                                 (siteLocation == null ? " — emplacement non renseigné." : " : " + siteLocation.Text + ". Seules ces coordonnées sont envoyées.");

        public ICommand LiveCommand => liveCommand ?? (liveCommand = new RelayCommand(_ => FetchLive(), _ => !fetching && siteLocation != null));

        private async void FetchLive()
        {
            if (fetching || siteLocation == null) return;
            fetching = true;
            liveStatus = "Demande de la météo en direct…";
            RaiseWeather();
            try
            {
                string json = await Http.GetStringAsync(SiteWeather.OpenMeteoUrl(siteLocation));
                WeatherInfo w = SiteWeather.ParseOpenMeteo(json, siteLocation);
                if (w == null) liveStatus = "Réponse météo incompréhensible : rien n'est affiché.";
                else
                {
                    live = w;
                    Forecast = SiteWeather.ParseOpenMeteoDaily(json);   // 0.167.0
                    liveAt = DateTime.Now;
                    liveStatus = null;
                    Stop();
                    Week = WeekMax;   // la meteo en direct se lit sur le batiment d'aujourd'hui
                }
            }
            catch (Exception ex)
            {
                liveStatus = "Météo en direct indisponible (pas d'internet ou service injoignable) : " + ex.Message;
                DanCI.BOQ.Core.Diagnostics.BoqLog.Warn("Météo en direct : " + ex.Message);
            }
            finally
            {
                fetching = false;
                RaiseWeather();
                CommandManager.InvalidateRequerySuggested();
            }
        }

        private void RaiseWeather()
        {
            foreach (string n in new[] { nameof(WeatherKind), nameof(WeatherIcon), nameof(WeatherTitle), nameof(WeatherSource), nameof(WeatherDetail), nameof(SiteText), nameof(LiveTip),
                                         nameof(Forecast), nameof(HasForecast), nameof(NoForecast), nameof(LiveFacts), nameof(LiveStatusText), nameof(WeatherHeadline),
                                         nameof(DiaryWeatherText), nameof(FavorableDaysText), nameof(LiveButtonText),
                                         nameof(NowKind), nameof(NowTempText), nameof(HasNowTemp), nameof(NowName), nameof(NowSourceText), nameof(HasLiveFacts),
                                         nameof(NowWindText), nameof(NowHumidityText), nameof(NowRainText), nameof(NowHint), nameof(HasNowHint), nameof(ForecastCards) })
                Raise(n);
        }

        // ---- 0.167.0 : cadre « Meteo du chantier » du tableau de bord (previsions a 7 jours, conseils travaux)
        private DateTime? liveAt;

        /// <summary>Previsions des prochains jours (Open-Meteo), vides tant que la meteo en direct n'a pas ete demandee.</summary>
        public List<DayForecast> Forecast { get; private set; } = new List<DayForecast>();
        public bool HasForecast => Forecast.Count > 0;
        public bool NoForecast => !HasForecast;

        /// <summary>Temps actuel en grand : en direct si demande, sinon la derniere semaine du journal.</summary>
        public string WeatherHeadline
        {
            get
            {
                if (live != null) return live.Icon + "  " + live.Text;
                WeatherInfo recent = SiteWeather.FromDiary(diary, DateTime.Today.AddDays(-6), DateTime.Today);
                return recent.IsKnown ? recent.Icon + "  " + recent.Text : "Météo non connue";
            }
        }

        /// <summary>Releves du temps actuel (seulement ceux donnes par le service).</summary>
        public string LiveFacts
        {
            get
            {
                if (live == null) return "Cliquez « Météo en direct » pour le temps actuel et les prévisions des 7 prochains jours à l'emplacement du projet.";
                var fr = System.Globalization.CultureInfo.GetCultureInfo("fr-FR");
                var parts = new List<string>();
                if (live.WindKmh.HasValue) parts.Add("Vent " + live.WindKmh.Value.ToString("0", fr) + " km/h");
                if (live.HumidityPct.HasValue) parts.Add("Humidité " + live.HumidityPct.Value.ToString("0", fr) + " %");
                if (live.RainMm.HasValue) parts.Add("Pluie " + live.RainMm.Value.ToString("0.#", fr) + " mm");
                return (parts.Count > 0 ? string.Join("   ·   ", parts) : "Relevés non fournis") +
                       (liveAt.HasValue ? "   —   demandé à " + liveAt.Value.ToString("HH:mm", fr) : string.Empty);
            }
        }

        public string LiveStatusText => liveStatus ?? string.Empty;
        public string LiveButtonText => live == null ? "Météo en direct" : "Actualiser";

        /// <summary>Ce que le journal de chantier dit des 7 derniers jours.</summary>
        public string DiaryWeatherText
        {
            get
            {
                WeatherInfo recent = SiteWeather.FromDiary(diary, DateTime.Today.AddDays(-6), DateTime.Today);
                return recent.IsKnown ? "Journal, 7 derniers jours : " + recent.Text + ". " + recent.Detail
                                      : "Journal de chantier : " + (string.IsNullOrEmpty(recent.Detail) ? "météo non notée." : recent.Detail);
            }
        }

        public string FavorableDaysText
        {
            get
            {
                if (!HasForecast) return string.Empty;
                int ok = Forecast.Count(f => f.Favorable);
                return ok + " jour" + (ok > 1 ? "s" : string.Empty) + " favorable" + (ok > 1 ? "s" : string.Empty) + " sur " + Forecast.Count + " aux travaux extérieurs";
            }
        }

        // ---- 0.181.0 : nouvel habillage du cadre meteo (icones dessinees, temperature en grand, cartes des 7 jours)

        private WeatherInfo NowWeather => live ?? SiteWeather.FromDiary(diary, DateTime.Today.AddDays(-6), DateTime.Today);

        /// <summary>Genre de temps du moment (en direct, sinon journal des 7 derniers jours) pour l'icone dessinee.</summary>
        public WeatherKind NowKind => NowWeather.Kind;

        /// <summary>Temperature en grand, seulement si le service l'a donnee (le journal n'en note pas).</summary>
        public string NowTempText => live?.TemperatureC is double t ? t.ToString("0", Fr) + "°" : string.Empty;
        public bool HasNowTemp => NowTempText.Length > 0;

        public string NowName
        {
            get
            {
                WeatherInfo w = NowWeather;
                if (live != null) return SiteWeather.NameOf(live.Kind);
                return w.IsKnown ? w.Text : "Météo non connue";
            }
        }

        public string NowSourceText => live != null
            ? "En direct" + (liveAt.HasValue ? " · demandé à " + liveAt.Value.ToString("HH:mm", Fr) : string.Empty)
            : (NowWeather.IsKnown ? "Journal de chantier · 7 derniers jours" : "Ni journal ni météo en direct pour l'instant");

        public bool HasLiveFacts => live != null && (live.WindKmh.HasValue || live.HumidityPct.HasValue || live.RainMm.HasValue);
        public string NowWindText => live?.WindKmh is double v ? v.ToString("0", Fr) : "—";
        public string NowHumidityText => live?.HumidityPct is double v ? v.ToString("0", Fr) : "—";
        public string NowRainText => live?.RainMm is double v ? v.ToString("0.#", Fr) : "—";

        /// <summary>Phrase d'invitation tant que la meteo en direct n'a pas ete demandee.</summary>
        public string NowHint => live == null ? "Cliquez « Météo en direct » pour la température, le vent, l'humidité et les 7 prochains jours." : string.Empty;
        public bool HasNowHint => live == null;

        /// <summary>Cartes des prochains jours, avec la barre des temperatures placee sur l'ecart de toute la semaine.</summary>
        public List<ForecastCard> ForecastCards
        {
            get
            {
                var all = Forecast.SelectMany(f => new[] { f.MinC, f.MaxC }).Where(v => v.HasValue).Select(v => v.Value).ToList();
                double lo = all.Count > 0 ? all.Min() : 0, hi = all.Count > 0 ? all.Max() : 0;
                return Forecast.Select(f => new ForecastCard(f, lo, hi)).ToList();
            }
        }

        /// <summary>Avancement de chaque niveau a la semaine choisie (null = batiment complet / pas de planning).</summary>
        public double[] BuildProgress => HasWeeks && week < WeekMax ? visuals.Weeks[week].LevelProgress : null;

        public string WeekText
        {
            get
            {
                if (!HasWeeks) return "Pas de planning";
                if (week >= WeekMax) return "Bâtiment complet";
                return "Semaine " + (week + 1) + " / " + (WeekMax + 1);
            }
        }

        public string WeekDetail
        {
            get
            {
                if (!HasWeeks) return "Le planning n'est pas encore calculé : la simulation apparaîtra avec lui.";
                BuildWeek w = visuals.Weeks[Math.Min(week, WeekMax)];
                return "Semaine du " + w.Date.ToString("dd/MM/yyyy", Fr) + " · chantier prévu à " + (w.Planned * 100).ToString("0", Fr) + " %";
            }
        }

        public bool IsPlaying => player != null;
        public string PlayGlyph => IsPlaying ? "M6,4 H10 V20 H6 Z M14,4 H18 V20 H14 Z" : "M7,4 L19,12 L7,20 Z";

        /// <summary>Lecture / pause de la simulation : une semaine toutes les 0,35 s, puis arret sur le batiment complet.</summary>
        public void TogglePlay()
        {
            if (!HasWeeks) return;
            if (player != null)
            {
                Stop();
                return;
            }
            if (week >= WeekMax) Week = 0;
            player = new System.Windows.Threading.DispatcherTimer { Interval = TimeSpan.FromMilliseconds(350) };
            player.Tick += (s, e) =>
            {
                try
                {
                    if (week >= WeekMax) Stop();
                    else Week = week + 1;
                }
                catch (Exception ex)
                {
                    DanCI.BOQ.Core.Diagnostics.BoqLog.Error("Simulation 4D du tableau de bord arrêtée.", ex);
                    Stop();
                }
            };
            player.Start();
            Raise(nameof(IsPlaying));
            Raise(nameof(PlayGlyph));
        }

        // ---- Visite guidee des niveaux (0.190.0, affichage seulement)
        // Un clic : le tableau de bord presente chaque niveau a tour de role, du bas vers le haut, comme un
        // diaporama pour une reunion. Le batiment, la fiche et les 4 graphiques suivent. La phrase de chaque
        // niveau est ecrite avec les chiffres de l'analyse seulement (rien n'est invente).

        public const double TourSeconds = 4.5;
        private System.Windows.Threading.DispatcherTimer tour;
        private int tourIndex = -1;

        public bool HasTour => visuals != null && visuals.Levels.Count > 1;
        public bool IsTouring => tour != null;
        public string TourButtonText => IsTouring ? "Arrêter la visite" : "Visite guidée";
        public string TourGlyph => IsTouring ? "M6,6 H18 V18 H6 Z" : "M7,4 L19,12 L7,20 Z";

        public string TourStepText
        {
            get
            {
                if (visuals == null || visuals.Levels.Count == 0) return string.Empty;
                int i = visuals.Levels.FindIndex(l => l.Level == selectedLevel);
                return IsTouring ? "Niveau " + (i + 1) + " sur " + visuals.Levels.Count : visuals.Levels.Count + " niveau(x) à présenter";
            }
        }

        public List<TourDot> TourDots
        {
            get
            {
                var dots = new List<TourDot>();
                if (visuals == null) return dots;
                int cur = visuals.Levels.FindIndex(l => l.Level == selectedLevel);
                for (int i = 0; i < visuals.Levels.Count; i++)
                    dots.Add(new TourDot { Label = visuals.Levels[i].Label, IsCurrent = i == cur, IsDone = IsTouring && i < cur, GrowKey = IsTouring && i == cur ? (object)selectedLevel : null });
                return dots;
            }
        }

        /// <summary>Le niveau choisi en une phrase, avec les chiffres de l'analyse seulement.</summary>
        public string LevelBrief
        {
            get
            {
                LevelSlab s = Slab;
                if (s == null) return "Lancez l'analyse : chaque niveau sera résumé ici en une phrase.";
                var parts = new List<string>();
                parts.Add(s.Amount > 0m
                    ? (s.Share * 100m).ToString("0", Fr) + " % du devis, soit " + s.Amount.ToString("N2", Fr) + " " + visuals.Currency
                    : "pas encore de prix sur ce niveau");
                if (s.Amount > 0m && s.TopLots.Count > 0)
                {
                    var top = s.TopLots[0];
                    string name = string.IsNullOrWhiteSpace(top.Designation) ? top.Code : top.Designation;
                    parts.Add("poste principal : " + name + " (" + (top.Amount / s.Amount * 100m).ToString("0", Fr) + " % du niveau)");
                }
                if (s.ConcreteM3 > 0m) parts.Add(s.ConcreteM3.ToString("N1", Fr) + " m³ de béton");
                parts.Add(s.ItemCount + " ouvrage(s)");
                return string.Join(" · ", parts);
            }
        }

        public void ToggleTour()
        {
            if (!HasTour) return;
            if (tour != null)
            {
                StopTour();
                return;
            }
            Stop();
            tourIndex = 0;
            ChartsFollowLevel = true;
            tour = new System.Windows.Threading.DispatcherTimer { Interval = TimeSpan.FromSeconds(TourSeconds) };
            tour.Tick += (s, e) =>
            {
                try
                {
                    // Repart du niveau affiche : un clic de l'utilisateur pendant la visite est respecte.
                    tourIndex = visuals == null ? -1 : visuals.Levels.FindIndex(l => l.Level == selectedLevel);
                    if (visuals == null || tourIndex >= visuals.Levels.Count - 1) StopTour();
                    else SelectedLevel = visuals.Levels[tourIndex + 1].Level;
                }
                catch (Exception ex)
                {
                    DanCI.BOQ.Core.Diagnostics.BoqLog.Error("Visite guidée du tableau de bord arrêtée.", ex);
                    StopTour();
                }
            };
            RaiseTour();
            if (selectedLevel == visuals.Levels[0].Level)
            {
                Raise(nameof(TourDots));
                Raise(nameof(TourStepText));
            }
            else SelectedLevel = visuals.Levels[0].Level;
            tour.Start();
        }

        public void StopTour()
        {
            if (tour == null) return;
            tour.Stop();
            tour = null;
            RaiseTour();
            Raise(nameof(TourDots));
            Raise(nameof(TourStepText));
        }

        private void RaiseTour()
        {
            Raise(nameof(IsTouring));
            Raise(nameof(TourButtonText));
            Raise(nameof(TourGlyph));
        }

        public void Stop()
        {
            player?.Stop();
            player = null;
            Raise(nameof(IsPlaying));
            Raise(nameof(PlayGlyph));
        }

        private void Raise(string name) => PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));
    }
}

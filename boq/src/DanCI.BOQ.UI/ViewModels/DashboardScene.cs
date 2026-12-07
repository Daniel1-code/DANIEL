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
        /// <summary>Une barre par niveau (hauteur en pixels, 2..34).</summary>
        public List<KpiBar> Bars { get; } = new List<KpiBar>();
    }

    public sealed class KpiBar
    {
        public double Height { get; set; }
        public string Tip { get; set; }
        public double Opacity { get; set; } = 1.0;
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
                    Color = KpiColors[k % KpiColors.Length]
                };
                decimal max = t.PerLevel.Count == 0 ? 0m : t.PerLevel.Max();
                for (int i = 0; i < t.PerLevel.Count; i++)
                {
                    string level = i < v.Levels.Count ? v.Levels[i].Label : string.Empty;
                    card.Bars.Add(new KpiBar
                    {
                        Height = max <= 0m ? 2 : Math.Max(2, (double)(t.PerLevel[i] / max) * CardBarMax),
                        Tip = level + " : " + t.PerLevel[i].ToString("N1", Fr) + " " + t.Unit
                    });
                }
                Kpis.Add(card);
            }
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
            week = v.HasWeeks ? v.Weeks.Count - 1 : 0;
        }

        public bool HasData => visuals != null;
        public List<KpiCard> Kpis { get; } = new List<KpiCard>();
        public bool HasKpis => Kpis.Count > 0;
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
            }
        }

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
                                         nameof(DiaryWeatherText), nameof(FavorableDaysText), nameof(LiveButtonText) })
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

using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text.Json;

namespace DanCI.BOQ.Core.Planning
{
    /// <summary>Temps qu'il fait (0.142.0), pour l'affichage du tableau de bord.</summary>
    public enum WeatherKind
    {
        /// <summary>Rien de saisi / rien de connu : aucun effet, la vue reste neutre.</summary>
        Unknown,
        Sun,
        Cloud,
        Rain,
        HeavyRain,
        Storm,
        Wind,
        Dust,
        Heat,
        Fog
    }

    /// <summary>Emplacement du projet lu dans Revit (Gerer > Emplacement), en degres.</summary>
    public sealed class SiteLocationInfo
    {
        public double Latitude { get; set; }
        public double Longitude { get; set; }
        public string PlaceName { get; set; }
        public string Text => (string.IsNullOrWhiteSpace(PlaceName) ? "Lieu sans nom" : PlaceName.Trim()) + " (" +
                              Latitude.ToString("0.###", CultureInfo.InvariantCulture) + ", " + Longitude.ToString("0.###", CultureInfo.InvariantCulture) + ")";
        public bool IsValid => !double.IsNaN(Latitude) && !double.IsNaN(Longitude) && Math.Abs(Latitude) <= 90 && Math.Abs(Longitude) <= 180 &&
                               !(Math.Abs(Latitude) < 1e-6 && Math.Abs(Longitude) < 1e-6);
    }

    /// <summary>Une meteo a afficher : genre, texte, origine (journal du ..., Open-Meteo a hh:mm, non saisie).</summary>
    public sealed class WeatherInfo
    {
        public WeatherKind Kind { get; set; }
        public string Text { get; set; }
        public string Detail { get; set; }
        public double? TemperatureC { get; set; }
        public double? WindKmh { get; set; }
        public double? HumidityPct { get; set; }
        public double? RainMm { get; set; }
        public bool IsKnown => Kind != WeatherKind.Unknown;
        public string Icon => SiteWeather.IconOf(Kind);

        public static WeatherInfo NotRecorded(string detail) => new WeatherInfo { Kind = WeatherKind.Unknown, Text = "Météo non saisie", Detail = detail };
    }

    /// <summary>
    /// Prevision d'un jour (0.167.0), lue dans la reponse d'Open-Meteo, avec un conseil travaux tire de reperes
    /// indicatifs (pluie, vent, chaleur, froid). Une valeur absente de la reponse reste absente : rien n'est suppose.
    /// </summary>
    public sealed class DayForecast
    {
        private static readonly CultureInfo Fr = CultureInfo.GetCultureInfo("fr-FR");
        public DateTime Date { get; set; }
        public WeatherKind Kind { get; set; }
        public double? MinC { get; set; }
        public double? MaxC { get; set; }
        public double? RainMm { get; set; }
        public double? RainChancePct { get; set; }
        public double? WindMaxKmh { get; set; }
        /// <summary>Conseil travaux du jour (reperes indicatifs).</summary>
        public string Advice { get; set; }
        /// <summary>Jour favorable aux travaux exterieurs d'apres ces reperes.</summary>
        public bool Favorable { get; set; }

        public string Icon => SiteWeather.IconOf(Kind);
        public string Name => SiteWeather.NameOf(Kind);
        public string DayText => Date.Date == DateTime.Today ? "Aujourd'hui" : Date.Date == DateTime.Today.AddDays(1) ? "Demain" : Fr.TextInfo.ToTitleCase(Date.ToString("ddd dd/MM", Fr));
        public string TempText => (MinC.HasValue || MaxC.HasValue)
            ? (MinC.HasValue ? MinC.Value.ToString("0", Fr) + "°" : "—") + " / " + (MaxC.HasValue ? MaxC.Value.ToString("0", Fr) + "°" : "—")
            : "—";
        public string RainText => RainChancePct.HasValue || RainMm.HasValue
            ? "Pluie " + (RainChancePct.HasValue ? RainChancePct.Value.ToString("0", Fr) + " %" : string.Empty) +
              (RainMm.HasValue && RainMm.Value > 0 ? (RainChancePct.HasValue ? " · " : string.Empty) + RainMm.Value.ToString("0.#", Fr) + " mm" : string.Empty)
            : "Pluie —";
        public string WindText => WindMaxKmh.HasValue ? "Vent " + WindMaxKmh.Value.ToString("0", Fr) + " km/h" : "Vent —";
        public string AdviceColor => Favorable ? "#FF21E6A1" : "#FFFFC233";
    }

    /// <summary>
    /// Meteo du site (0.142.0). Pendant la simulation : la meteo NOTEE dans le journal de chantier (rien n'est invente ;
    /// une semaine sans page est « non saisie »). En direct : lecture de la reponse du service Open-Meteo pour
    /// l'emplacement du projet (demandee seulement par un clic de l'utilisateur).
    /// </summary>
    public static class SiteWeather
    {
        private static readonly CultureInfo Fr = CultureInfo.GetCultureInfo("fr-FR");

        /// <summary>Genre de temps d'apres le texte du journal (choix proposes ou texte libre).</summary>
        public static WeatherKind FromText(string text)
        {
            if (string.IsNullOrWhiteSpace(text)) return WeatherKind.Unknown;
            string t = text.Trim().ToLower(Fr);
            if (t.Contains("orage")) return WeatherKind.Storm;
            if (t.Contains("forte pluie") || t.Contains("averse") || t.Contains("déluge")) return WeatherKind.HeavyRain;
            if (t.Contains("pluie") || t.Contains("pluv") || t.Contains("bruine")) return WeatherKind.Rain;
            if (t.Contains("harmattan") || t.Contains("poussi") || t.Contains("sable")) return WeatherKind.Dust;
            if (t.Contains("vent")) return WeatherKind.Wind;
            if (t.Contains("brouillard") || t.Contains("brume")) return WeatherKind.Fog;
            if (t.Contains("chaleur") || t.Contains("canicule")) return WeatherKind.Heat;
            if (t.Contains("nuage") || t.Contains("couvert")) return WeatherKind.Cloud;
            if (t.Contains("soleil") || t.Contains("ensoleill") || t.Contains("beau")) return WeatherKind.Sun;
            return WeatherKind.Unknown;
        }

        public static string NameOf(WeatherKind k)
        {
            switch (k)
            {
                case WeatherKind.Sun: return "Ensoleillé";
                case WeatherKind.Cloud: return "Nuageux";
                case WeatherKind.Rain: return "Pluie";
                case WeatherKind.HeavyRain: return "Forte pluie";
                case WeatherKind.Storm: return "Orage";
                case WeatherKind.Wind: return "Vent fort";
                case WeatherKind.Dust: return "Harmattan / poussière";
                case WeatherKind.Heat: return "Chaleur forte";
                case WeatherKind.Fog: return "Brouillard";
                default: return "Météo non saisie";
            }
        }

        public static string IconOf(WeatherKind k)
        {
            switch (k)
            {
                case WeatherKind.Sun: return "☀";
                case WeatherKind.Cloud: return "☁";
                case WeatherKind.Rain: return "🌦";
                case WeatherKind.HeavyRain: return "🌧";
                case WeatherKind.Storm: return "⛈";
                case WeatherKind.Wind: return "🌬";
                case WeatherKind.Dust: return "🌫";
                case WeatherKind.Heat: return "🌡";
                case WeatherKind.Fog: return "🌫";
                default: return "·";
            }
        }

        /// <summary>Gene pour le chantier, pour choisir la meteo « marquante » d'une semaine a egalite de jours.</summary>
        private static int Severity(WeatherKind k)
        {
            switch (k)
            {
                case WeatherKind.Storm: return 9;
                case WeatherKind.HeavyRain: return 8;
                case WeatherKind.Rain: return 6;
                case WeatherKind.Dust: return 5;
                case WeatherKind.Wind: return 5;
                case WeatherKind.Heat: return 4;
                case WeatherKind.Fog: return 3;
                case WeatherKind.Cloud: return 2;
                case WeatherKind.Sun: return 1;
                default: return 0;
            }
        }

        /// <summary>
        /// Meteo d'une periode d'apres les pages du journal : le temps le plus frequent (a egalite, le plus genant),
        /// avec le detail des jours. Aucune page avec meteo : « non saisie ».
        /// </summary>
        public static WeatherInfo FromDiary(SiteDiary diary, DateTime from, DateTime to)
        {
            if (to < from) { DateTime x = from; from = to; to = x; }
            var pages = (diary?.Entries ?? new List<DiaryEntry>()).Where(e => e.Date.Date >= from.Date && e.Date.Date <= to.Date).ToList();
            var known = pages.Select(e => (Page: e, Kind: FromText(e.Weather))).Where(x => x.Kind != WeatherKind.Unknown).ToList();
            if (known.Count == 0)
                return WeatherInfo.NotRecorded(pages.Count == 0 ? "Aucune page du journal du " + from.ToString("dd/MM", Fr) + " au " + to.ToString("dd/MM/yyyy", Fr) + "."
                                                                : "Météo non notée dans le journal sur cette période.");
            var groups = known.GroupBy(x => x.Kind).Select(g => (Kind: g.Key, Days: g.Count())).ToList();
            var main = groups.OrderByDescending(g => g.Days).ThenByDescending(g => Severity(g.Kind)).First();
            double lost = (double)pages.Sum(p => p.LostHours ?? 0m);
            string detail = "Journal : " + string.Join(", ", groups.OrderByDescending(g => g.Days).Select(g => g.Days + " j " + NameOf(g.Kind).ToLower(Fr))) +
                            (lost > 0 ? " — " + lost.ToString("0.#", Fr) + " h perdues" : string.Empty) + ".";
            string temp = known.Select(x => x.Page.Temperature).LastOrDefault(s => !string.IsNullOrWhiteSpace(s));
            return new WeatherInfo
            {
                Kind = main.Kind,
                Text = NameOf(main.Kind) + (string.IsNullOrWhiteSpace(temp) ? string.Empty : " · " + temp.Trim()),
                Detail = detail
            };
        }

        // ------------------------------------------------------------------ Open-Meteo (meteo en direct)
        /// <summary>Adresse de la demande au service gratuit Open-Meteo (sans cle) : temps actuel a l'emplacement du projet.</summary>
        public static string OpenMeteoUrl(SiteLocationInfo site)
        {
            if (site == null || !site.IsValid) throw new ArgumentException("Emplacement du projet inconnu.");
            var inv = CultureInfo.InvariantCulture;
            return "https://api.open-meteo.com/v1/forecast?latitude=" + site.Latitude.ToString("0.####", inv) + "&longitude=" + site.Longitude.ToString("0.####", inv) +
                   "&current=temperature_2m,relative_humidity_2m,weather_code,wind_speed_10m,precipitation" +
                   "&daily=weather_code,temperature_2m_max,temperature_2m_min,precipitation_sum,precipitation_probability_max,wind_speed_10m_max" +
                   "&forecast_days=7&timezone=auto";
        }

        /// <summary>Code meteo OMM (WMO) d'Open-Meteo vers le genre de temps.</summary>
        public static WeatherKind FromWmo(int code)
        {
            if (code == 0 || code == 1) return WeatherKind.Sun;
            if (code == 2 || code == 3) return WeatherKind.Cloud;
            if (code == 45 || code == 48) return WeatherKind.Fog;
            if (code >= 95) return WeatherKind.Storm;
            if (code == 65 || code == 67 || code == 82) return WeatherKind.HeavyRain;
            if ((code >= 51 && code <= 67) || (code >= 80 && code <= 82)) return WeatherKind.Rain;
            if (code >= 71 && code <= 86) return WeatherKind.Cloud;   // neige : rare sur nos chantiers, ciel couvert
            return WeatherKind.Unknown;
        }

        /// <summary>Lit la reponse d'Open-Meteo ; null si elle est incomprehensible (rien n'est suppose).</summary>
        public static WeatherInfo ParseOpenMeteo(string json, SiteLocationInfo site)
        {
            try
            {
                using (JsonDocument doc = JsonDocument.Parse(json ?? string.Empty))
                {
                    if (!doc.RootElement.TryGetProperty("current", out JsonElement cur)) return null;
                    double? Num(string name) => cur.TryGetProperty(name, out JsonElement v) && v.ValueKind == JsonValueKind.Number ? v.GetDouble() : (double?)null;
                    double? code = Num("weather_code");
                    if (!code.HasValue) return null;
                    WeatherKind kind = FromWmo((int)code.Value);
                    double? temp = Num("temperature_2m"), wind = Num("wind_speed_10m"), hum = Num("relative_humidity_2m"), rain = Num("precipitation");
                    if (kind == WeatherKind.Sun && temp >= 38) kind = WeatherKind.Heat;
                    if ((kind == WeatherKind.Sun || kind == WeatherKind.Cloud) && wind >= 50) kind = WeatherKind.Wind;
                    string time = cur.TryGetProperty("time", out JsonElement tv) && tv.ValueKind == JsonValueKind.String ? tv.GetString() : null;
                    string when = DateTime.TryParse(time, CultureInfo.InvariantCulture, DateTimeStyles.None, out DateTime t) ? t.ToString("dd/MM HH:mm", Fr) : "maintenant";
                    var parts = new List<string>();
                    if (temp.HasValue) parts.Add(temp.Value.ToString("0", Fr) + " °C");
                    if (wind.HasValue) parts.Add("vent " + wind.Value.ToString("0", Fr) + " km/h");
                    if (hum.HasValue) parts.Add("humidité " + hum.Value.ToString("0", Fr) + " %");
                    if (rain.HasValue && rain.Value > 0) parts.Add("pluie " + rain.Value.ToString("0.#", Fr) + " mm");
                    return new WeatherInfo
                    {
                        Kind = kind,
                        TemperatureC = temp,
                        WindKmh = wind,
                        HumidityPct = hum,
                        RainMm = rain,
                        Text = NameOf(kind) + (temp.HasValue ? " · " + temp.Value.ToString("0", Fr) + " °C" : string.Empty),
                        Detail = "En direct (Open-Meteo, " + when + ") à " + (site?.Text ?? "l'emplacement du projet") + (parts.Count > 0 ? " : " + string.Join(", ", parts) : string.Empty) + "."
                    };
                }
            }
            catch (JsonException)
            {
                return null;
            }
        }

        // ------------------------------------------------------------------ Previsions (0.167.0)
        /// <summary>Reperes indicatifs du conseil travaux (a confirmer par le conducteur de travaux).</summary>
        public const double RainChanceLimitPct = 60, RainMmLimit = 5, WindLimitKmh = 50, HeatLimitC = 35, ColdLimitC = 5;

        /// <summary>Conseil travaux d'un jour, d'apres les reperes ci-dessus ; « favorable » seulement si rien ne gene.</summary>
        public static (string Advice, bool Favorable) AdviceFor(WeatherKind kind, double? minC, double? maxC, double? rainMm, double? rainChance, double? windMax)
        {
            var notes = new List<string>();
            bool rainy = kind == WeatherKind.Storm || kind == WeatherKind.HeavyRain || rainChance >= RainChanceLimitPct || rainMm >= RainMmLimit;
            if (kind == WeatherKind.Storm) notes.Add("orage : travaux en hauteur et grue à arrêter");
            if (rainy) notes.Add("pluie : coulage du béton et enduits extérieurs déconseillés");
            if (windMax >= WindLimitKmh || kind == WeatherKind.Wind) notes.Add("vent fort : levage et travaux en hauteur à éviter");
            if (maxC >= HeatLimitC || kind == WeatherKind.Heat) notes.Add("forte chaleur : arroser le béton (cure), pauses à l'ombre");
            if (minC <= ColdLimitC) notes.Add("froid : protéger le béton frais");
            if (kind == WeatherKind.Dust) notes.Add("poussière : protéger les yeux, bâcher les matériaux");
            if (kind == WeatherKind.Fog) notes.Add("brouillard : prudence pour les engins");
            if (notes.Count == 0)
            {
                bool anyValue = kind != WeatherKind.Unknown || minC.HasValue || maxC.HasValue || rainMm.HasValue || rainChance.HasValue || windMax.HasValue;
                return anyValue ? ("Favorable aux travaux extérieurs", true) : ("Prévision incomplète", false);
            }
            string s = string.Join(" ; ", notes);
            return (char.ToUpper(s[0], Fr) + s.Substring(1), false);
        }

        /// <summary>Previsions jour par jour de la reponse d'Open-Meteo (bloc « daily ») ; liste vide si absent ou illisible.</summary>
        public static List<DayForecast> ParseOpenMeteoDaily(string json)
        {
            var days = new List<DayForecast>();
            try
            {
                using (JsonDocument doc = JsonDocument.Parse(json ?? string.Empty))
                {
                    if (!doc.RootElement.TryGetProperty("daily", out JsonElement d) || !d.TryGetProperty("time", out JsonElement times) || times.ValueKind != JsonValueKind.Array)
                        return days;
                    double? At(string name, int i)
                    {
                        if (!d.TryGetProperty(name, out JsonElement arr) || arr.ValueKind != JsonValueKind.Array || i >= arr.GetArrayLength()) return null;
                        JsonElement v = arr[i];
                        return v.ValueKind == JsonValueKind.Number ? v.GetDouble() : (double?)null;
                    }
                    for (int i = 0; i < times.GetArrayLength(); i++)
                    {
                        if (times[i].ValueKind != JsonValueKind.String ||
                            !DateTime.TryParse(times[i].GetString(), CultureInfo.InvariantCulture, DateTimeStyles.None, out DateTime date)) continue;
                        double? code = At("weather_code", i);
                        var f = new DayForecast
                        {
                            Date = date.Date,
                            Kind = code.HasValue ? FromWmo((int)code.Value) : WeatherKind.Unknown,
                            MinC = At("temperature_2m_min", i),
                            MaxC = At("temperature_2m_max", i),
                            RainMm = At("precipitation_sum", i),
                            RainChancePct = At("precipitation_probability_max", i),
                            WindMaxKmh = At("wind_speed_10m_max", i)
                        };
                        if (f.Kind == WeatherKind.Sun && f.MaxC >= 38) f.Kind = WeatherKind.Heat;
                        if ((f.Kind == WeatherKind.Sun || f.Kind == WeatherKind.Cloud) && f.WindMaxKmh >= WindLimitKmh) f.Kind = WeatherKind.Wind;
                        (f.Advice, f.Favorable) = AdviceFor(f.Kind, f.MinC, f.MaxC, f.RainMm, f.RainChancePct, f.WindMaxKmh);
                        days.Add(f);
                    }
                }
            }
            catch (JsonException)
            {
                days.Clear();
            }
            return days;
        }
    }
}

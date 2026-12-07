using System;
using DanCI.BOQ.Core.Planning;
using Xunit;

namespace DanCI.BOQ.Tests
{
    /// <summary>Meteo du site (0.142.0) : journal de chantier et reponse d'Open-Meteo ; rien n'est suppose.</summary>
    public class SiteWeatherTests
    {
        [Fact]
        public void Meteo_de_la_semaine_d_apres_le_journal()
        {
            var d = new SiteDiary();
            d.Entries.Add(new DiaryEntry { Date = new DateTime(2027, 3, 1), Weather = "Ensoleillé", Temperature = "31 °C" });
            d.Entries.Add(new DiaryEntry { Date = new DateTime(2027, 3, 2), Weather = "Forte pluie", LostHours = 3m });
            d.Entries.Add(new DiaryEntry { Date = new DateTime(2027, 3, 3), Weather = "Forte pluie" });
            d.Entries.Add(new DiaryEntry { Date = new DateTime(2027, 3, 4) });                  // meteo non notee
            WeatherInfo w = SiteWeather.FromDiary(d, new DateTime(2027, 3, 1), new DateTime(2027, 3, 7));
            Assert.Equal(WeatherKind.HeavyRain, w.Kind);
            Assert.Contains("2 j forte pluie", w.Detail);
            Assert.Contains("3 h perdues", w.Detail);

            // a egalite de jours : le temps le plus genant
            WeatherInfo tie = SiteWeather.FromDiary(d, new DateTime(2027, 3, 1), new DateTime(2027, 3, 2));
            Assert.Equal(WeatherKind.HeavyRain, tie.Kind);

            WeatherInfo none = SiteWeather.FromDiary(d, new DateTime(2027, 4, 1), new DateTime(2027, 4, 7));
            Assert.False(none.IsKnown);
            Assert.Equal("Météo non saisie", none.Text);
            Assert.False(SiteWeather.FromDiary(d, new DateTime(2027, 3, 4), new DateTime(2027, 3, 4)).IsKnown);
            Assert.False(SiteWeather.FromDiary(null, DateTime.Today, DateTime.Today).IsKnown);

            Assert.Equal(WeatherKind.Dust, SiteWeather.FromText("Harmattan / poussière"));
            Assert.Equal(WeatherKind.Storm, SiteWeather.FromText("Orage"));
            Assert.Equal(WeatherKind.Unknown, SiteWeather.FromText("bof"));
        }

        [Fact]
        public void Meteo_en_direct_Open_Meteo()
        {
            var site = new SiteLocationInfo { Latitude = 5.3599, Longitude = -4.0083, PlaceName = "Abidjan" };
            Assert.True(site.IsValid);
            Assert.False(new SiteLocationInfo().IsValid);                                       // 0,0 : emplacement non renseigne
            string url = SiteWeather.OpenMeteoUrl(site);
            Assert.Contains("latitude=5.3599", url);
            Assert.Contains("longitude=-4.0083", url);

            string json = "{\"current\":{\"time\":\"2027-03-02T14:00\",\"temperature_2m\":29.4,\"relative_humidity_2m\":82,\"weather_code\":63,\"wind_speed_10m\":12.5,\"precipitation\":2.1}}";
            WeatherInfo w = SiteWeather.ParseOpenMeteo(json, site);
            Assert.Equal(WeatherKind.Rain, w.Kind);
            Assert.Equal(29.4, w.TemperatureC);
            Assert.Contains("Abidjan", w.Detail);
            Assert.Contains("pluie 2,1 mm", w.Detail);

            Assert.Null(SiteWeather.ParseOpenMeteo("{ pas du json", site));
            Assert.Null(SiteWeather.ParseOpenMeteo("{\"current\":{}}", site));
            Assert.Equal(WeatherKind.Storm, SiteWeather.FromWmo(95));
            Assert.Equal(WeatherKind.Sun, SiteWeather.FromWmo(0));
        }

        [Fact]
        public void Previsions_sur_7_jours_et_conseils_travaux()
        {
            var site = new SiteLocationInfo { Latitude = 5.3599, Longitude = -4.0083, PlaceName = "Abidjan" };
            string url = SiteWeather.OpenMeteoUrl(site);
            Assert.Contains("daily=weather_code", url);
            Assert.Contains("forecast_days=7", url);

            string json = "{\"daily\":{\"time\":[\"2027-03-02\",\"2027-03-03\",\"2027-03-04\",\"2027-03-05\"]," +
                          "\"weather_code\":[1,63,3,null]," +
                          "\"temperature_2m_max\":[31.2,28.0,36.5,null],\"temperature_2m_min\":[24.1,23.0,26.0,null]," +
                          "\"precipitation_sum\":[0,12.4,0,null],\"precipitation_probability_max\":[10,90,5,null]," +
                          "\"wind_speed_10m_max\":[14,22,55,null]}}";
            var days = SiteWeather.ParseOpenMeteoDaily(json);
            Assert.Equal(4, days.Count);

            Assert.Equal(WeatherKind.Sun, days[0].Kind);
            Assert.True(days[0].Favorable);
            Assert.Equal("Favorable aux travaux extérieurs", days[0].Advice);
            Assert.Equal("24° / 31°", days[0].TempText);

            Assert.Equal(WeatherKind.Rain, days[1].Kind);
            Assert.False(days[1].Favorable);
            Assert.Contains("coulage du béton", days[1].Advice);
            Assert.Equal("Pluie 90 % · 12,4 mm", days[1].RainText);

            Assert.Equal(WeatherKind.Wind, days[2].Kind);                                    // nuageux + 55 km/h
            Assert.Contains("Vent fort", days[2].Advice);
            Assert.Contains("forte chaleur", days[2].Advice);

            Assert.Equal(WeatherKind.Unknown, days[3].Kind);                                 // rien dans la reponse : rien d'invente
            Assert.False(days[3].Favorable);
            Assert.Equal("Prévision incomplète", days[3].Advice);
            Assert.Equal("—", days[3].TempText);

            Assert.Empty(SiteWeather.ParseOpenMeteoDaily("{ pas du json"));
            Assert.Empty(SiteWeather.ParseOpenMeteoDaily("{\"current\":{}}"));
            Assert.Contains("Froid", SiteWeather.AdviceFor(WeatherKind.Cloud, 2, 9, 0, 0, 10).Advice);
        }
    }
}

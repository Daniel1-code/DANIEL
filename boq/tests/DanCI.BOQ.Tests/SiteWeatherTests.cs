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
    }
}

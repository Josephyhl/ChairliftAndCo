using System;
using System.Collections.Generic;
using System.Linq;
using ChairliftCo.Core.Lifts;
using ChairliftCo.Core.Seasons;
using ChairliftCo.Core.Weather;
using NUnit.Framework;

namespace ChairliftCo.Tests.EditMode
{
    /// <summary>The seven-day forecast (Step 9.9): always the same, never certain, and the surer the nearer the day.</summary>
    public sealed class WeatherForecastTests
    {
        static readonly SeasonCalendar Calendar = new SeasonCalendar(new SeasonSettings { Opens = DemoResortFixture.Thanksgiving });
        static readonly WeatherEffects Effects = new WeatherEffects();

        static WeatherForecast Of(int seed, Func<int, DayWeather> on, ForecastSettings settings = null) => new WeatherForecast(settings ?? new ForecastSettings(), new ClimateSettings(), Effects, Calendar, seed, on);

        static WeatherSequence Weather(int seed) => new WeatherSequence(new ClimateSettings(), seed, Calendar);

        /// <summary>Every forecast of thirty winters with the weather that came.</summary>
        static readonly List<(DayForecast Said, DayWeather Came)> Sample = Enumerable.Range(1, 30).SelectMany(seed =>
        {
            var weather = Weather(seed);
            var forecast = Of(seed, weather.On);
            return Enumerable.Range(1, Calendar.DaysIn(1) - 7).SelectMany(today => Enumerable.Range(1, 7).Select(lead => (forecast.Of(today, today + lead), weather.On(today + lead))));
        }).ToList();

        static string Tell(DayForecast f) => string.Join(" | ", f.Members.Select(m => m.ToString())) + " " + f.Factor.ToString("R");

        [Test]
        public void TheSameEvening_TellsTheSame_HoweverOftenAndInWhateverOrder()
        {
            var weather = Weather(5);
            var plain = Enumerable.Range(1, 60).Select(Weather(5).On).ToArray();
            var forecast = Of(5, weather.On);
            string[] Week(int today, IEnumerable<int> leads) => leads.Select(l => Tell(forecast.Of(today, today + l))).ToArray();
            var first = Week(20, Enumerable.Range(1, 7));
            var again = Week(20, Enumerable.Range(1, 7).Reverse()).Reverse().ToArray();
            CollectionAssert.AreEqual(first, again);
            Week(3, new[] { 7, 1, 4 });
            CollectionAssert.AreEqual(first, Week(20, Enumerable.Range(1, 7)), "after looking elsewhere as well");
            CollectionAssert.AreEqual(plain, Enumerable.Range(1, 60).Select(weather.On).ToArray(), "and the weather is what it would have been");
            CollectionAssert.AreNotEqual(first, Enumerable.Range(1, 7).Select(l => Tell(Of(6, weather.On).Of(20, 20 + l))).ToArray(), "another game errs differently");
        }

        [Test]
        public void ItEndsAfterAWeek_AndWithTheWinter()
        {
            var forecast = Of(5, Weather(5).On);
            Assert.IsNull(forecast.Of(10, 10), "today is there to be seen");
            Assert.IsNotNull(forecast.Of(10, 17));
            Assert.IsNull(forecast.Of(10, 18));
            int last = Calendar.LastDayOf(1);
            Assert.IsNotNull(forecast.Of(last - 2, last));
            Assert.IsNull(forecast.Of(last - 2, last + 1), "nobody knows the next winter");
        }

        [Test]
        public void TheFurtherAway_TheLessCertain()
        {
            double Error(int lead, Func<DayWeather, double> of) => Math.Sqrt(Sample.Where(s => s.Said.Lead == lead).Average(s => Math.Pow(of(s.Said.Likely) - of(s.Came), 2.0)));
            double Width(int lead, Func<DayForecast, ForecastRange> of) => Sample.Where(s => s.Said.Lead == lead).Average(s => of(s.Said).High - of(s.Said).Low);
            for (int lead = 2; lead <= 7; lead++)
            {
                Assert.Greater(Error(lead, w => w.MaxC), Error(lead - 1, w => w.MaxC), "highest temperature, day " + lead);
                Assert.Greater(Error(lead, w => w.GustKmh), Error(lead - 1, w => w.GustKmh), "gusts, day " + lead);
                Assert.Greater(Width(lead, f => f.High), Width(lead - 1, f => f.High));
                Assert.Greater(Width(lead, f => f.Gust), Width(lead - 1, f => f.Gust));
            }

            Assert.Less(Error(1, w => w.MaxC), 1.0, "tomorrow is nearly sure");
            Assert.That(Error(7, w => w.MaxC), Is.InRange(2.0, 4.0), "in a week it is not");
        }

        /// <summary>What it says holds as often as it says so.</summary>
        [Test]
        public void ChancesAndRanges_AreHonest()
        {
            foreach (int lead in new[] { 1, 3, 5, 7 })
            {
                var some = Sample.Where(s => s.Said.Lead == lead).ToList();
                double In(Func<DayForecast, ForecastRange> range, Func<DayWeather, double> of) => some.Average(s => of(s.Came) >= range(s.Said).Low && of(s.Came) <= range(s.Said).High ? 1.0 : 0.0);
                Assert.That(In(f => f.High, w => w.MaxC), Is.InRange(0.70, 0.97), "highest temperature, day " + lead);
                Assert.That(In(f => f.Gust, w => w.GustKmh), Is.InRange(0.70, 0.97), "gusts, day " + lead);
                var sure = some.Where(s => s.Said.Chance(m => m.SnowCm + m.RainMm > 0) >= 0.7).ToList();
                var dry = some.Where(s => s.Said.Chance(m => m.SnowCm + m.RainMm > 0) <= 0.2).ToList();
                Assert.Greater(sure.Average(s => s.Came.SnowCm + s.Came.RainMm > 0 ? 1.0 : 0.0), 0.65, "it was to be wet, day " + lead);
                Assert.Less(dry.Average(s => s.Came.SnowCm + s.Came.RainMm > 0 ? 1.0 : 0.0), 0.2, "it was to be dry, day " + lead);
                var windy = some.Where(s => s.Said.Chance(m => m.GustKmh >= 45) >= 0.6).ToList();
                Assert.Greater(windy.Average(s => s.Came.GustKmh >= 45 ? 1.0 : 0.0), 0.55, "it was to be windy, day " + lead);
                double factor = some.Average(s => s.Said.Factor), came = some.Average(s => Effects.Of(s.Came, null).Factor);
                Assert.AreEqual(came, factor, 0.08, "guests, day " + lead);
            }
        }

        [Test]
        public void AStorm_ShowsAsAClosure_ThenAsPowder_WithTheLiftsItStops()
        {
            var storm = new DayWeather(-9, -4, 75, 0, 45, 72, 1.0);
            var forecast = Of(5, day => day == 6 ? storm : DayWeather.Calm);
            var near = forecast.Of(5, 6);
            Assert.Greater(near.CloseChance, 0.7);
            Assert.AreEqual(WeatherKind.Snowstorm, near.Likely.Kind);
            Assert.Less(near.Factor, 0.2);
            Assert.Greater(near.Chance(m => m.GustKmh >= LiftWind(LiftPreset.Double).HoldKmh), near.Chance(m => m.GustKmh >= LiftWind(LiftPreset.ExpressSix).HoldKmh), "a double stops sooner than a six");
            var after = forecast.Of(5, 7);
            Assert.Greater(after.PowderChance, 0.6);
            Assert.Greater(after.Factor, 1.2);
            Assert.AreEqual(1.0, forecast.Of(6, 7).PowderChance, 0.05, "the evening it has fallen, it is sure");

            var far = forecast.Of(1, 6);
            Assert.That(far.CloseChance, Is.InRange(0.05, near.CloseChance), "five days ahead it is a possibility");
            Assert.AreEqual(0.0, forecast.Of(1, 3).CloseChance, 0.05);
        }

        static LiftWindLimits LiftWind(LiftPreset preset) => new LiftWindSettings().Of(preset);

        [Test]
        public void Settings_AreChecked()
        {
            new ForecastSettings().Validate();
            Assert.Throws<ArgumentException>(() => new ForecastSettings { Days = 0 }.Validate());
            Assert.Throws<ArgumentException>(() => new ForecastSettings { Members = 1 }.Validate());
            Assert.Throws<ArgumentException>(() => new ForecastSettings { Tomorrow = 0.0 }.Validate());
            Assert.Throws<ArgumentException>(() => new ForecastSettings { GustSpread = double.NaN }.Validate());
            Assert.AreEqual(1.0, new ForecastSettings().Doubt(7), 1e-12);
            Assert.AreEqual(0.2, new ForecastSettings().Doubt(1), 1e-12);
        }
    }
}

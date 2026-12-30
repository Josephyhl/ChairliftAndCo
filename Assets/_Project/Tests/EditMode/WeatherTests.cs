using System;
using System.Collections.Generic;
using System.Linq;
using ChairliftCo.Core.Seasons;
using ChairliftCo.Core.Weather;
using NUnit.Framework;

namespace ChairliftCo.Tests.EditMode
{
    /// <summary>The weather of a winter (Step 9.7): the same for the same seed, in keeping with the season, and possible.</summary>
    public sealed class WeatherTests
    {
        const int Winters = 60;

        static readonly SeasonCalendar Calendar = new SeasonCalendar(new SeasonSettings { Opens = DemoResortFixture.Thanksgiving });

        static WeatherSequence Of(int seed, ClimateSettings climate = null) => new WeatherSequence(climate ?? new ClimateSettings(), seed, Calendar);

        /// <summary>Every operating day of the first winter with sixty seeds, with its date.</summary>
        static readonly List<(DateTime Date, DayWeather Weather)> Sample = Enumerable.Range(1, Winters).SelectMany(seed =>
        {
            var weather = Of(seed);
            return Enumerable.Range(1, Calendar.DaysIn(1)).Select(day => (Calendar.DateOf(day), weather.On(day)));
        }).ToList();

        [Test]
        public void TheSameSeed_GivesTheSameWinters_WhateverIsAskedFirst()
        {
            var forward = Of(7);
            var backward = Of(7);
            int last = Calendar.LastDayOf(3);
            var there = Enumerable.Range(1, last).Select(forward.On).ToArray();
            var back = Enumerable.Range(1, last).Reverse().Select(backward.On).Reverse().ToArray();
            CollectionAssert.AreEqual(there, back);
            CollectionAssert.AreEqual(there, Enumerable.Range(1, last).Select(forward.On).ToArray(), "asking again changes nothing");
            CollectionAssert.AreNotEqual(there, Enumerable.Range(1, last).Select(Of(8).On).ToArray());
            for (int day = 2; day <= Calendar.LastDayOf(1); day++) Assert.AreEqual(forward.On(day - 1), forward.Before(day));
            Assert.IsNotNull(forward.Before(1), "the evening before the first day has its weather too");
            Assert.AreNotEqual(there[0], there[Calendar.FirstDayOf(2) - 1], "every winter is another one");
        }

        [Test]
        public void EveryDay_IsPossible()
        {
            foreach (var (date, w) in Sample)
            {
                Assert.LessOrEqual(w.MinC, w.MaxC, "{0:MMM d}: {1}", date, w);
                Assert.LessOrEqual(w.WindKmh, w.GustKmh, "{0:MMM d}: {1}", date, w);
                if (w.RainMm > 0) Assert.Greater(w.MaxC, 0, "rain in frost, {0:MMM d}: {1}", date, w);
                if (w.SnowCm > 0) Assert.LessOrEqual(w.MinC, 2, "snow in warm air, {0:MMM d}: {1}", date, w);
                for (double hour = 0.0; hour <= 24.0; hour += 0.5)
                {
                    Assert.That(w.TemperatureAt(hour), Is.InRange(w.MinC - 1e-9, w.MaxC + 1e-9));
                    Assert.That(w.GustAt(hour), Is.InRange(0.0, w.GustKmh + 1e-9));
                }

                Assert.AreEqual(w.MinC, w.TemperatureAt(6.0), 1e-9);
                Assert.AreEqual(w.MaxC, w.TemperatureAt(14.0), 1e-9);
                Assert.AreEqual(w.GustKmh, w.GustAt(w.GustHour), 1e-9);
            }
        }

        [Test]
        public void TheMonths_AreThoseOfNewEngland()
        {
            // The whole of November, from the first day of the game's own winters: its last days alone are those of the first great snowfall (D117).
            var calendar = new SeasonCalendar();
            var months = Enumerable.Range(1, Winters).Select(seed => new WeatherSequence(new ClimateSettings(), seed, calendar)).SelectMany(weather =>
                Enumerable.Range(1, calendar.DaysIn(1)).Select(day => (Date: calendar.DateOf(day), Weather: weather.On(day)))).ToLookup(s => s.Date.Month);
            double Low(int month) => months[month].Average(s => s.Weather.MinC);
            double RainShare(int month) => months[month].Count(s => s.Weather.RainMm > 0) / (double)months[month].Count();
            foreach (int warm in new[] { 11, 3 })
                foreach (int cold in new[] { 1, 2 })
                {
                    Assert.Greater(Low(warm), Low(cold) + 3.0, "month {0} is milder than month {1}", warm, cold);
                    Assert.Greater(RainShare(warm), RainShare(cold));
                }

            Assert.That(Low(1), Is.InRange(-14.5, -10.5));
            Assert.That(Sample.Sum(s => s.Weather.SnowCm) / (double)Winters, Is.InRange(120.0, 280.0), "snow of a winter, cm");
            foreach (var month in months)
                TestContext.WriteLine("month {0}: {1:0.0} to {2:0.0} °C, {3:0.0} cm and {4:0.0} mm a day, rain on {5:0} %, above freezing all day {6:0} %", month.Key, month.Average(s => s.Weather.MinC), month.Average(s => s.Weather.MaxC),
                    month.Average(s => s.Weather.SnowCm), month.Average(s => s.Weather.RainMm), 100.0 * RainShare(month.Key), 100.0 * month.Count(s => s.Weather.MinC > 0) / month.Count());
        }

        /// <summary>The owner's rule of 2026-12-29 (D117): around the end of November it has snowed in earnest, every winter.</summary>
        [Test]
        public void TheFirstGreatSnowfall_ComesBeforeDecember_EveryWinter()
        {
            var calendar = new SeasonCalendar();
            var starts = new HashSet<int>();
            for (int seed = 1; seed <= Winters; seed++)
            {
                WeatherSequence with = new WeatherSequence(new ClimateSettings(), seed, calendar), without = new WeatherSequence(new ClimateSettings { FirstStorm = null }, seed, calendar);
                for (int season = 1; season <= 3; season++)
                {
                    int first = calendar.FirstDayOf(season), november21 = first + 20, january15 = first + 75;
                    var days = Enumerable.Range(november21, 10).Select(with.On).ToList();
                    string winter = "seed " + seed + ", winter " + season;
                    Assert.GreaterOrEqual(days.Sum(d => d.SnowCm), 36, winter);
                    Assert.IsTrue(days.Any(d => d.SnowCm >= DayWeather.HeavySnowCm), winter);
                    if (season == 1) starts.Add(days.FindIndex(d => d.SnowCm >= DayWeather.HeavySnowCm));
                    for (int day = first; day < november21; day++) Assert.AreEqual(without.On(day), with.On(day), winter + ": nothing changes before it");
                    if (seed <= 10) for (int day = january15; day <= calendar.LastDayOf(season); day++) Assert.AreEqual(without.On(day), with.On(day), winter + ": the rest keeps its own chance");
                }
            }

            Assert.Greater(starts.Count, 4, "not the same day every year");
        }

        [Test]
        public void WindIsModerate_AndExtremeOnesRare()
        {
            var gusts = Sample.Select(s => s.Weather.GustKmh).OrderBy(g => g).ToArray();
            double Share(int from) => gusts.Count(g => g >= from) / (double)gusts.Length;
            TestContext.WriteLine("median {0} km/h; from 35: {1:0.0} %, 45: {2:0.0} %, 50: {3:0.0} %, 65: {4:0.0} %, 80: {5:0.00} %, 100: {6:0.00} %", gusts[gusts.Length / 2], 100 * Share(35), 100 * Share(45), 100 * Share(50), 100 * Share(65), 100 * Share(80), 100 * Share(100));
            Assert.That(gusts[gusts.Length / 2], Is.InRange(20, 32));
            Assert.That(Share(DayWeather.ExtremeGustKmh), Is.InRange(0.005, 0.01), "the owner's share of extreme days");
        }

        [Test]
        public void EveryKindOfDay_Comes_AndOneDayLeadsToTheNext()
        {
            var kinds = Sample.GroupBy(s => s.Weather.Kind).ToDictionary(g => g.Key, g => g.Count() / (double)Winters);
            foreach (WeatherKind kind in Enum.GetValues(typeof(WeatherKind)))
            {
                Assert.IsTrue(kinds.ContainsKey(kind), "no day was ever " + kind);
                TestContext.WriteLine("{0}: {1:0.0} days a winter", kind, kinds[kind]);
            }

            TestContext.WriteLine("closing snow {0:0.00}, closing rain {1:0.00} days a winter", Sample.Count(s => s.Weather.SnowCm >= 60) / (double)Winters, Sample.Count(s => s.Weather.RainMm >= 30) / (double)Winters);
            Assert.Greater(kinds[WeatherKind.Clear] + kinds[WeatherKind.Cloudy], 60.0, "most days are dry and calm");
            Assert.Less(kinds[WeatherKind.Snowstorm], 3.0);
            Assert.IsTrue(Sample.Any(s => s.Weather.Spell == WeatherSpell.Cold) && Sample.Any(s => s.Weather.Spell == WeatherSpell.Warm));

            double near = 0.0, far = 0.0;
            int wetAfterWet = 0, wet = 0;
            bool Wet(DayWeather w) => w.SnowCm + w.RainMm > 0;
            for (int i = 1; i < Sample.Count; i++)
            {
                if (Sample[i].Date < Sample[i - 1].Date) continue; // the next seed
                near += Math.Abs(Sample[i].Weather.MaxC - Sample[i - 1].Weather.MaxC);
                far += Math.Abs(Sample[i].Weather.MaxC - Sample[(i + 40 * Calendar.DaysIn(1)) % Sample.Count].Weather.MaxC);
                if (!Wet(Sample[i - 1].Weather)) continue;
                wet++;
                if (Wet(Sample[i].Weather)) wetAfterWet++;
            }

            Assert.Less(near, 0.85 * far, "today is closer to yesterday than to the same date of another winter");
            Assert.Greater(wetAfterWet / (double)wet, Sample.Count(s => Wet(s.Weather)) / (double)Sample.Count + 0.03, "a storm often takes more than a day");
        }

        [Test]
        public void AKind_IsNamedByWhatCountsMost()
        {
            Assert.AreEqual(WeatherKind.Clear, DayWeather.Calm.Kind);
            Assert.AreEqual(WeatherKind.Cloudy, new DayWeather(-5, 0, cloud: 0.8).Kind);
            Assert.AreEqual(WeatherKind.LightSnow, new DayWeather(-5, 0, 7).Kind);
            Assert.AreEqual(WeatherKind.ModerateSnow, new DayWeather(-5, 0, 8).Kind);
            Assert.AreEqual(WeatherKind.HeavySnow, new DayWeather(-5, 0, 15).Kind);
            Assert.AreEqual(WeatherKind.Snowstorm, new DayWeather(-5, 0, 40, windKmh: 40, gustKmh: 90).Kind);
            Assert.AreEqual(WeatherKind.Rain, new DayWeather(1, 5, 2, 6).Kind);
            Assert.AreEqual(WeatherKind.Rainstorm, new DayWeather(1, 5, 0, 15).Kind);
            Assert.AreEqual(WeatherKind.StrongWind, new DayWeather(-5, 0, windKmh: 30, gustKmh: 65).Kind);
            Assert.Throws<ArgumentException>(() => new DayWeather(1, 0));
            Assert.Throws<ArgumentException>(() => new DayWeather(0, 1, windKmh: 20, gustKmh: 19));
            Assert.Throws<ArgumentException>(() => new ClimateSettings { SnowBelowC = 5.0 }.Validate());
            Assert.Throws<ArgumentException>(() => new ClimateSettings { WetShare = 1.5 }.Validate());
            Assert.Throws<ArgumentException>(() => new ClimateSettings { FirstStorm = new FirstStorm { Shares = new[] { 0.5, 0.2 } } }.Validate());
            Assert.Throws<ArgumentException>(() => new ClimateSettings { FirstStorm = new FirstStorm { WithinDays = 0 } }.Validate());
            Assert.DoesNotThrow(() => new ClimateSettings { FirstStorm = null }.Validate());
        }
    }
}

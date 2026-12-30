using System;
using System.Collections.Generic;
using ChairliftCo.Core.Randomness;
using ChairliftCo.Core.Seasons;

namespace ChairliftCo.Core.Weather
{
    /// <summary>
    /// The weather of every operating day of a game (Step 9.7): from the climate of the map, the date, the days before and a random stream of its
    /// own. The same seed gives the same winters, whatever is asked for first and however often; asking changes nothing.
    /// </summary>
    public sealed class WeatherSequence
    {
        /// <summary>Days reckoned ahead of a season, so that its first day already comes out of some weather and finds the snow it has left (Step 10.2).</summary>
        public const int DaysBefore = 21;

        readonly ClimateSettings _climate;
        readonly int _seed;
        readonly SeasonCalendar _calendar;
        readonly Dictionary<int, DayWeather[]> _seasons = new Dictionary<int, DayWeather[]>();

        public WeatherSequence(ClimateSettings climate, int seed, SeasonCalendar calendar)
        {
            _climate = climate ?? throw new ArgumentNullException(nameof(climate));
            _climate.Validate();
            _calendar = calendar ?? throw new ArgumentNullException(nameof(calendar));
            _seed = seed;
        }

        /// <summary>The weather of operating day <paramref name="day"/>, from 1.</summary>
        public DayWeather On(int day) => Of(day, 0);

        /// <summary>The weather of the date <paramref name="days"/> before operating day <paramref name="day"/>: on a season's first day too, up to <see cref="DaysBefore"/>.</summary>
        public DayWeather Before(int day, int days = 1) => Of(day, -days);

        DayWeather Of(int day, int offset)
        {
            int season = _calendar.SeasonOf(day);
            if (!_seasons.TryGetValue(season, out var days)) _seasons.Add(season, days = Winter(season));
            return days[day - _calendar.FirstDayOf(season) + DaysBefore + offset];
        }

        /// <summary>The weeks before the season and all of its days, one coming out of the other.</summary>
        DayWeather[] Winter(int season)
        {
            var days = new DayWeather[DaysBefore + _calendar.DaysIn(season)];
            var opening = _calendar.OpeningOf(season);
            var (storm, stormMm) = StormOf(opening.Year);
            var state = new State();
            for (int i = 0; i < days.Length; i++)
            {
                var date = opening.AddDays(i - DaysBefore);
                int into = (date - storm).Days;
                double falls = stormMm > 0.0 && into >= 0 && into < _climate.FirstStorm.Shares.Length ? stormMm * _climate.FirstStorm.Shares[into] : 0.0;
                days[i] = Next(ref state, date, DeterministicRandom.ForItem(_seed, RandomStreams.Weather, (ulong)(date.Ticks / TimeSpan.TicksPerDay)), falls);
            }

            return days;
        }

        /// <summary>The first day of a year's first great snowfall, and all the water in it, mm; 0 where the climate has none.</summary>
        (DateTime From, double Mm) StormOf(int year)
        {
            var storm = _climate.FirstStorm;
            if (storm == null) return (default, 0.0);
            var random = DeterministicRandom.ForItem(_seed, RandomStreams.FirstStorm, (ulong)year);
            return (storm.From.In(year).AddDays(random.Range(0, storm.WithinDays)), random.Range(storm.LeastMm, storm.MostMm));
        }

        /// <summary>What one day hands on to the next.</summary>
        struct State
        {
            /// <summary>How far from the usual the temperature and the wind are, in standard deviations.</summary>
            public double Warmth, Wind;

            public bool Wet;
        }

        /// <param name="stormMm">What the first great snowfall brings on this day, mm; 0 on every other.</param>
        DayWeather Next(ref State state, DateTime date, DeterministicRandom random, double stormMm)
        {
            var c = _climate;
            state.Warmth = Follow(state.Warmth, c.TemperaturePersistence, Normal(random));
            state.Wind = Follow(state.Wind, c.WindPersistence, Normal(random));
            state.Wet = random.NextDouble() < (state.Wet ? c.WetShare + c.WetPersistence * (1.0 - c.WetShare) : c.WetShare * (1.0 - c.WetPersistence));
            double water = c.WaterMedianMm * Math.Exp(c.WaterSpread * Normal(random)), sky = random.NextDouble(), range = random.Range(0.85, 1.15);
            double steady = random.Range(0.42, 0.62), gustHour = random.Range(7.0, 18.0), gustHours = random.Range(2.0, 5.0);

            if (stormMm > 0.0)
            {
                // Every draw is made as on any other day, so that the rest of the winter keeps its own chance.
                state.Wet = true;
                state.Warmth = Math.Min(state.Warmth, -c.FirstStorm.Cold);
                water = stormMm;
            }

            // Clear nights are cold and clear days warm; clouds keep both closer together.
            var (low, high) = c.UsualOn(date);
            double cloud = state.Wet ? 0.7 + 0.3 * sky : sky, mean = (low + high) / 2.0 + c.SpreadC * state.Warmth;
            double half = (high - low) / 2.0 * range * (1.2 - 0.5 * cloud);
            double snow = 0.0, rain = 0.0;
            if (state.Wet)
            {
                double asSnow = c.SnowShare(mean);
                snow = water * asSnow * c.SnowDepth(mean);
                rain = water * (1.0 - asSnow);
            }

            double gust = c.GustMedianKmh * Math.Exp(c.GustSpread * state.Wind);
            if (state.Wet) gust *= 1.0 + 0.25 * Math.Min(1.0, water / 25.0); // storms bring wind
            int gusts = Whole(Math.Min(gust, c.GustLimitKmh));
            var spell = state.Warmth <= -1.2 ? WeatherSpell.Cold : state.Warmth >= 1.2 ? WeatherSpell.Warm : WeatherSpell.None;
            return new DayWeather(Whole(mean - half), Whole(mean + half), Whole(snow), Whole(rain), Math.Min(gusts, Whole(gust * steady)), gusts, cloud, gustHour, gustHours, spell);
        }

        static double Follow(double yesterday, double persistence, double fresh) => persistence * yesterday + Math.Sqrt(1.0 - persistence * persistence) * fresh;
        static int Whole(double v) => (int)Math.Floor(v + 0.5);

        /// <summary>A normal draw with mean 0 and standard deviation 1.</summary>
        internal static double Normal(DeterministicRandom random)
        {
            double u = 1.0 - random.NextDouble(), v = random.NextDouble();
            return Math.Sqrt(-2.0 * Math.Log(u)) * Math.Cos(2.0 * Math.PI * v);
        }
    }
}

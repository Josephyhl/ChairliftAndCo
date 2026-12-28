using System;
using System.Collections.Generic;
using System.Linq;
using ChairliftCo.Core.Randomness;
using ChairliftCo.Core.Seasons;

namespace ChairliftCo.Core.Weather
{
    /// <summary>How far ahead the forecast looks and how wrong it can be on its last day (Step 9.9); nearer days are proportionally surer.</summary>
    public sealed class ForecastSettings
    {
        public int Days { get; set; } = 7;

        /// <summary>How many ways a day could go are worked out for it.</summary>
        public int Members { get; set; } = 40;

        /// <summary>The share of the last day's uncertainty that tomorrow has.</summary>
        public double Tomorrow { get; set; } = 0.2;

        /// <summary>Standard deviations on the last day: of the temperature, °C, and of the logarithms of the gusts and of what falls.</summary>
        public double TemperatureC { get; set; } = 2.6;

        public double GustSpread { get; set; } = 0.24;
        public double WaterSpread { get; set; } = 0.55;

        /// <summary>How easily a wet day looks dry or a dry one wet on the last day.</summary>
        public double WetDoubt { get; set; } = 0.85;

        public void Validate()
        {
            if (Days < 1 || Days > 14) throw new ArgumentException("A forecast looks 1 to 14 days ahead.");
            if (Members < 10 || Members > 500) throw new ArgumentException("A forecast needs 10 to 500 members.");
            if (!(Tomorrow > 0.0 && Tomorrow <= 1.0)) throw new ArgumentException("Tomorrow's share is in (0, 1].");
            if (!(TemperatureC >= 0.0 && TemperatureC <= 10.0) || !(GustSpread >= 0.0 && GustSpread <= 1.0) || !(WaterSpread >= 0.0 && WaterSpread <= 2.0) || !(WetDoubt >= 0.0 && WetDoubt <= 3.0))
                throw new ArgumentException("The uncertainties are finite and not negative.");
        }

        /// <summary>The uncertainty <paramref name="lead"/> days ahead against that of the last day.</summary>
        public double Doubt(int lead) => Days <= 1 ? 1.0 : Tomorrow + (1.0 - Tomorrow) * Math.Clamp((lead - 1.0) / (Days - 1.0), 0.0, 1.0);
    }

    /// <summary>From the lower to the upper tenth of what could be: four times out of five it lies between.</summary>
    public readonly struct ForecastRange
    {
        public ForecastRange(double low, double high)
        {
            Low = low;
            High = high;
        }

        public double Low { get; }
        public double High { get; }

        internal static ForecastRange Of(IEnumerable<double> values)
        {
            var v = values.OrderBy(x => x).ToArray();
            return v.Length == 0 ? default : new ForecastRange(v[(int)(0.1 * (v.Length - 1) + 0.5)], v[(int)(0.9 * (v.Length - 1) + 0.5)]);
        }
    }

    /// <summary>
    /// What can be known about one day to come (Step 9.9): the ways it could go (<see cref="Members"/>), each with what it would do to the resort.
    /// Chances are shares of them.
    /// </summary>
    public sealed class DayForecast
    {
        internal DayForecast(int day, int lead, DayWeather[] members, WeatherImpact[] impacts)
        {
            Day = day;
            Lead = lead;
            Members = members;
            Impacts = impacts;
            Low = ForecastRange.Of(members.Select(m => (double)m.MinC));
            High = ForecastRange.Of(members.Select(m => (double)m.MaxC));
            Snow = ForecastRange.Of(members.Where(m => m.SnowCm > 0).Select(m => (double)m.SnowCm));
            Rain = ForecastRange.Of(members.Where(m => m.RainMm > 0).Select(m => (double)m.RainMm));
            Wind = ForecastRange.Of(members.Select(m => (double)m.WindKmh));
            Gust = ForecastRange.Of(members.Select(m => (double)m.GustKmh));
            Factor = impacts.Average(i => i.Factor);
            Factors = ForecastRange.Of(impacts.Select(i => i.Factor));
            Likely = Middle(members);
        }

        public int Day { get; }

        /// <summary>How many days ahead it is, from 1.</summary>
        public int Lead { get; }

        public IReadOnlyList<DayWeather> Members { get; }
        public IReadOnlyList<WeatherImpact> Impacts { get; }

        /// <summary>The middle of what could be: what the day is called and drawn as.</summary>
        public DayWeather Likely { get; }

        public ForecastRange Low { get; }
        public ForecastRange High { get; }

        /// <summary>How much falls if any does, cm and mm.</summary>
        public ForecastRange Snow { get; }

        public ForecastRange Rain { get; }
        public ForecastRange Wind { get; }
        public ForecastRange Gust { get; }

        /// <summary>What the weather should do to the day's demand on average, closures counted as nobody.</summary>
        public double Factor { get; }

        public ForecastRange Factors { get; }
        public double SnowChance => Chance(m => m.SnowCm > 0);
        public double RainChance => Chance(m => m.RainMm > 0);
        public double CloseChance => Impacts.Count(i => i.Closed) / (double)Impacts.Count;
        public double PowderChance => Impacts.Count(i => i.PowderDay && !i.Closed) / (double)Impacts.Count;

        public double Chance(Func<DayWeather, bool> of) => Members.Count(of) / (double)Members.Count;

        static DayWeather Middle(DayWeather[] members)
        {
            int Median(IEnumerable<int> values)
            {
                var v = values.OrderBy(x => x).ToArray();
                return v.Length == 0 ? 0 : v[v.Length / 2];
            }

            int half = members.Length / 2, low = Median(members.Select(m => m.MinC)), gust = Median(members.Select(m => m.GustKmh));
            var snow = members.Where(m => m.SnowCm > 0).ToArray();
            var rain = members.Where(m => m.RainMm > 0).ToArray();
            var typical = members[0];
            double cloud = members.Average(m => m.Cloud);
            return new DayWeather(low, Math.Max(low, Median(members.Select(m => m.MaxC))), snow.Length > half ? Median(snow.Select(m => m.SnowCm)) : 0, rain.Length > half ? Median(rain.Select(m => m.RainMm)) : 0,
                Math.Min(gust, Median(members.Select(m => m.WindKmh))), gust, cloud, typical.GustHour, typical.GustHours);
        }
    }

    /// <summary>
    /// The seven days ahead as the player may know them (Step 9.9, D105). Each day to come has errors of its own, drawn once from a random stream that
    /// serves nothing else and scaled by how far away the day is: so the same evening always tells the same, looking changes nothing, and what is said
    /// about a day comes closer to what it will be as it comes nearer. The weather itself is only read.
    /// </summary>
    public sealed class WeatherForecast
    {
        /// <summary>No storm is forecast larger than this, or than it will be, as water, mm.</summary>
        const double MostWaterMm = 70.0;

        readonly ForecastSettings _settings;
        readonly ClimateSettings _climate;
        readonly WeatherEffects _effects;
        readonly SeasonCalendar _calendar;
        readonly Func<int, DayWeather> _on;
        readonly int _seed;
        readonly Dictionary<int, DayForecast> _days = new Dictionary<int, DayForecast>();
        int _today;

        /// <param name="on">The weather of an operating day as it is or will be.</param>
        public WeatherForecast(ForecastSettings settings, ClimateSettings climate, WeatherEffects effects, SeasonCalendar calendar, int seed, Func<int, DayWeather> on)
        {
            _settings = settings ?? throw new ArgumentNullException(nameof(settings));
            _settings.Validate();
            _climate = climate ?? throw new ArgumentNullException(nameof(climate));
            _effects = effects ?? throw new ArgumentNullException(nameof(effects));
            _calendar = calendar ?? throw new ArgumentNullException(nameof(calendar));
            _on = on ?? throw new ArgumentNullException(nameof(on));
            _seed = seed;
        }

        /// <summary>What is known on operating day <paramref name="today"/> about a later one; null beyond the last day of the forecast or of the winter.</summary>
        public DayForecast Of(int today, int day)
        {
            int lead = day - today;
            if (lead < 1 || lead > _settings.Days || day > _calendar.LastDayOf(_calendar.SeasonOf(today))) return null;
            if (today != _today) _days.Clear();
            _today = today;
            if (_days.TryGetValue(day, out var known)) return known;
            var before = lead == 1 ? null : Of(today, day - 1); // each way the day before could go leads on to one of this day's
            var members = Draw(day, _settings.Doubt(lead));
            var impacts = new WeatherImpact[members.Length];
            for (int i = 0; i < members.Length; i++) impacts[i] = _effects.Of(members[i], before != null ? before.Members[i] : _on(today));
            known = new DayForecast(day, lead, members, impacts);
            _days.Add(day, known);
            return known;
        }

        DayWeather[] Draw(int day, double doubt)
        {
            var truth = _on(day);
            var c = _climate;
            var random = DeterministicRandom.ForItem(_seed, RandomStreams.ForecastError, (ulong)(_calendar.DateOf(day).Ticks / TimeSpan.TicksPerDay));
            double mean = (truth.MinC + truth.MaxC) / 2.0, water = truth.SnowCm / c.SnowDepth(mean) + truth.RainMm;
            bool wet = water > 0.0;
            double snowShare = wet ? truth.SnowCm / c.SnowDepth(mean) / water : c.SnowShare(mean);

            // The forecast as a whole is off by this much, and its members lie as far around it.
            double warmth = Normal(random), wind = Normal(random), amount = Normal(random), wetness = Normal(random), cloud = Normal(random);
            var members = new DayWeather[_settings.Members];
            for (int i = 0; i < members.Length; i++)
            {
                double Off(double shared) => doubt * (shared + Normal(random));
                double warmer = _settings.TemperatureC * Off(warmth), gust = truth.GustKmh * Math.Exp(_settings.GustSpread * Off(wind));
                double more = _settings.WaterSpread * Off(amount);
                bool falls = (wet ? 1.0 : -1.0) + _settings.WetDoubt * Off(wetness) > 0.0;
                double sky = Math.Clamp(truth.Cloud + 0.25 * Off(cloud), falls ? 0.7 : 0.0, 1.0), usual = 0.8 * Normal(random);
                double fall = !falls ? 0.0 : Math.Min(Math.Max(water, MostWaterMm), wet ? water * Math.Exp(more) : c.WaterMedianMm * Math.Exp(more + usual)), share = Math.Clamp(snowShare + c.SnowShare(mean + warmer) - c.SnowShare(mean), 0.0, 1.0);
                int gusts = Whole(Math.Min(gust, Math.Max(truth.GustKmh, c.GustLimitKmh)));
                double steady = truth.GustKmh > 0 ? truth.WindKmh / (double)truth.GustKmh : 0.5;
                members[i] = new DayWeather(Whole(truth.MinC + warmer), Whole(truth.MaxC + warmer), Whole(fall * share * c.SnowDepth(mean + warmer)), Whole(fall * (1.0 - share)),
                    Math.Min(gusts, Whole(gusts * steady)), gusts, sky, truth.GustHour, truth.GustHours);
            }

            return members;
        }

        static int Whole(double v) => (int)Math.Floor(v + 0.5);

        static double Normal(DeterministicRandom random) => WeatherSequence.Normal(random);
    }
}

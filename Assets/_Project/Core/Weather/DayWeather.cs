using System;
using System.Globalization;

namespace ChairliftCo.Core.Weather
{
    /// <summary>What a day's weather is called: what falls, else the wind if it is strong, else the sky.</summary>
    public enum WeatherKind
    {
        Clear,
        Cloudy,
        LightSnow,
        ModerateSnow,
        HeavySnow,

        /// <summary>An extreme snowstorm.</summary>
        Snowstorm,
        Rain,

        /// <summary>A severe rainstorm.</summary>
        Rainstorm,
        StrongWind,
    }

    /// <summary>Whether it is colder or warmer than usual for the season.</summary>
    public enum WeatherSpell
    {
        None,
        Cold,
        Warm,
    }

    /// <summary>
    /// The weather of one day (Step 9.7), the same over the whole map. Whole degrees, centimeters, millimeters and km/h, so that what the player
    /// reads is exactly what the rules use. A value: nothing about it changes.
    /// </summary>
    public sealed class DayWeather : IEquatable<DayWeather>
    {
        public const int ModerateSnowCm = 8, HeavySnowCm = 15, SnowstormCm = 40, RainstormMm = 15, StrongGustKmh = 65, ExtremeGustKmh = 80;

        const double ColdestHour = 6.0, WarmestHour = 14.0;

        /// <summary>The gusts are never below this share of the day's strongest.</summary>
        const double CalmShare = 0.55;

        /// <param name="cloud">How much of the sky is covered, 0–1.</param>
        /// <param name="gustHour">The time of day of the strongest gust, 24 hours.</param>
        /// <param name="gustHours">How long before and after it the wind takes to calm down, hours.</param>
        public DayWeather(int minC, int maxC, int snowCm = 0, int rainMm = 0, int windKmh = 8, int gustKmh = 15, double cloud = 0.0, double gustHour = 13.0, double gustHours = 4.0, WeatherSpell spell = WeatherSpell.None)
        {
            if (minC > maxC) throw new ArgumentException("The lowest temperature cannot be above the highest.");
            if (snowCm < 0 || rainMm < 0) throw new ArgumentException("Snow and rain cannot be below 0.");
            if (windKmh < 0 || windKmh > gustKmh) throw new ArgumentException("The average wind is between 0 and the strongest gust.");
            if (!(cloud >= 0.0 && cloud <= 1.0) || !(gustHours > 0.0) || double.IsNaN(gustHour)) throw new ArgumentException("Clouds are in 0–1 and a gust lasts longer than 0.");
            MinC = minC;
            MaxC = maxC;
            SnowCm = snowCm;
            RainMm = rainMm;
            WindKmh = windKmh;
            GustKmh = gustKmh;
            Cloud = cloud;
            GustHour = gustHour;
            GustHours = gustHours;
            Spell = spell;
        }

        /// <summary>A winter day that neither draws guests nor keeps them away.</summary>
        public static DayWeather Calm { get; } = new DayWeather(-4, 3);

        public int MinC { get; }
        public int MaxC { get; }
        public int SnowCm { get; }
        public int RainMm { get; }

        /// <summary>Average wind.</summary>
        public int WindKmh { get; }

        /// <summary>The day's strongest gust.</summary>
        public int GustKmh { get; }

        public double Cloud { get; }
        public double GustHour { get; }
        public double GustHours { get; }
        public WeatherSpell Spell { get; }

        public WeatherKind Kind =>
            SnowCm > 0 && SnowCm >= RainMm ? SnowCm >= SnowstormCm ? WeatherKind.Snowstorm : SnowCm >= HeavySnowCm ? WeatherKind.HeavySnow : SnowCm >= ModerateSnowCm ? WeatherKind.ModerateSnow : WeatherKind.LightSnow
            : RainMm > 0 ? RainMm >= RainstormMm ? WeatherKind.Rainstorm : WeatherKind.Rain
            : GustKmh >= StrongGustKmh ? WeatherKind.StrongWind
            : Cloud >= 0.5 ? WeatherKind.Cloudy : WeatherKind.Clear;

        /// <summary>The temperature at an hour of the day (24 hours): coldest around sunrise, warmest in the early afternoon.</summary>
        public double TemperatureAt(double hour)
        {
            double h = hour < ColdestHour ? hour + 24.0 : hour;
            double share = h <= WarmestHour ? (h - ColdestHour) / (WarmestHour - ColdestHour) : 1.0 - (h - WarmestHour) / (24.0 + ColdestHour - WarmestHour);
            return MinC + (MaxC - MinC) * 0.5 * (1.0 - Math.Cos(Math.PI * Math.Clamp(share, 0.0, 1.0)));
        }

        /// <summary>The gusts at an hour of the day: they rise to the day's strongest and calm down again.</summary>
        public double GustAt(double hour) => GustKmh * WindShare(hour);

        /// <summary>The steady wind at an hour of the day.</summary>
        public double WindAt(double hour) => WindKmh * WindShare(hour) / (0.5 + 0.5 * CalmShare);

        double WindShare(double hour)
        {
            double away = (hour - GustHour) / GustHours;
            return CalmShare + (1.0 - CalmShare) * Math.Exp(-away * away);
        }

        public bool Equals(DayWeather o) => o != null && MinC == o.MinC && MaxC == o.MaxC && SnowCm == o.SnowCm && RainMm == o.RainMm && WindKmh == o.WindKmh && GustKmh == o.GustKmh
            && Cloud == o.Cloud && GustHour == o.GustHour && GustHours == o.GustHours && Spell == o.Spell;

        public override bool Equals(object other) => Equals(other as DayWeather);
        public override int GetHashCode() => (MinC, MaxC, SnowCm, RainMm, WindKmh, GustKmh, GustHour).GetHashCode();

        public override string ToString() => string.Format(CultureInfo.InvariantCulture, "{0}: {1} to {2} °C, snow {3} cm, rain {4} mm, wind {5} km/h, gusts {6} km/h", Kind, MinC, MaxC, SnowCm, RainMm, WindKmh, GustKmh);
    }
}

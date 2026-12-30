using System;
using System.Linq;
using ChairliftCo.Core.Seasons;

namespace ChairliftCo.Core.Weather
{
    /// <summary>
    /// The first great snowfall of a winter (D117): it comes every year within the same few days, so that a resort can count on opening then. Which day it is
    /// and how much falls is each winter's own.
    /// </summary>
    public sealed class FirstStorm
    {
        /// <summary>The first date it can begin on.</summary>
        public DateRule From { get; set; } = DateRule.On(11, 21);

        /// <summary>It begins on one of so many days from then on.</summary>
        public int WithinDays { get; set; } = 7;

        /// <summary>What each of its days brings of the whole, one after the other.</summary>
        public double[] Shares { get; set; } = { 0.25, 0.5, 0.25 };

        /// <summary>All that falls, as water, mm: about as many centimeters of fresh snow and a few more.</summary>
        public double LeastMm { get; set; } = 36.0;

        public double MostMm { get; set; } = 54.0;

        /// <summary>It is at least this much colder than usual while it lasts, in standard deviations; the cold leaves as slowly as any other.</summary>
        public double Cold { get; set; } = 0.7;

        public void Validate()
        {
            if (From == null || WithinDays < 1) throw new ArgumentException("The first storm needs a date and at least one day to begin on.");
            if (Shares == null || Shares.Length == 0 || Shares.Any(s => !(s > 0.0)) || Math.Abs(Shares.Sum() - 1.0) > 1e-9) throw new ArgumentException("The days of the first storm share all of its snow.");
            if (!(LeastMm > 0.0 && MostMm >= LeastMm) || !(Cold >= 0.0)) throw new ArgumentException("The first storm needs snow, and cold that is not below 0.");
        }
    }

    /// <summary>
    /// The climate of a map (Step 9.7): what is usual in each month, and how far and how long the weather strays from it. Defaults for a hill in
    /// southern New Hampshire: frost from the middle of November, the first great snowfall before the month is over (D117), a cold January and February,
    /// thaws and rain in early November and March. Gameplay figures after the region's normals, not a reconstruction.
    /// </summary>
    public sealed class ClimateSettings
    {
        /// <summary>Usual lowest temperature of a day in the middle of each month, January to December, °C.</summary>
        public double[] LowC { get; set; } = { -12.5, -11.5, -6.5, 0.0, 5.5, 11.0, 14.0, 13.0, 8.5, 2.5, -4.0, -9.5 };

        /// <summary>Usual highest temperature of a day in the middle of each month, °C.</summary>
        public double[] HighC { get; set; } = { -2.0, -0.5, 4.5, 11.0, 18.0, 23.0, 26.0, 25.0, 20.0, 13.0, 3.5, -1.0 };

        /// <summary>How far a day's temperature strays from the usual (standard deviation, °C).</summary>
        public double SpreadC { get; set; } = 4.6;

        /// <summary>How much of yesterday's strays into today (0–1): cold spells and thaws last a few days.</summary>
        public double TemperaturePersistence { get; set; } = 0.72;

        /// <summary>The share of days with snow or rain.</summary>
        public double WetShare { get; set; } = 0.38;

        /// <summary>How much likelier a wet day is after a wet one (0–1).</summary>
        public double WetPersistence { get; set; } = 0.15;

        /// <summary>What falls on half of the wet days, as water, mm; the other half brings more, now and then much more.</summary>
        public double WaterMedianMm { get; set; } = 2.7;

        /// <summary>Spread of the logarithm of that: the larger, the rarer and heavier the great storms.</summary>
        public double WaterSpread { get; set; } = 1.2;

        /// <summary>The mean temperature of the day from which all of it falls as rain; and below which all of it is snow, °C.</summary>
        public double RainAboveC { get; set; } = 2.5;

        public double SnowBelowC { get; set; } = -1.0;

        /// <summary>The first great snowfall of every winter; null where none can be counted on.</summary>
        public FirstStorm FirstStorm { get; set; } = new FirstStorm();

        /// <summary>The strongest gust of half of the days, km/h.</summary>
        public double GustMedianKmh { get; set; } = 25.0;

        /// <summary>Spread of the logarithm of the gust: at 0.46 a gust of 80 km/h comes on about one day in 150.</summary>
        public double GustSpread { get; set; } = 0.46;

        /// <summary>How much of yesterday's wind strays into today (0–1).</summary>
        public double WindPersistence { get; set; } = 0.35;

        /// <summary>No gust is stronger, km/h.</summary>
        public double GustLimitKmh { get; set; } = 140.0;

        public void Validate()
        {
            if (LowC == null || HighC == null || LowC.Length != 12 || HighC.Length != 12) throw new ArgumentException("A climate needs temperatures for twelve months.");
            for (int i = 0; i < 12; i++) if (!(LowC[i] < HighC[i])) throw new ArgumentException("Every month's low must be below its high.");
            if (LowC.Concat(HighC).Any(t => t < -60.0 || t > 60.0)) throw new ArgumentException("Temperatures are in °C, from −60 to 60.");
            if (!(SpreadC >= 0.0 && SpreadC <= 15.0)) throw new ArgumentException("The spread of the temperature is in 0–15 °C.");
            if (!Share(TemperaturePersistence) || !Share(WindPersistence) || !Share(WetPersistence) || !(WetShare >= 0.0 && WetShare <= 1.0)) throw new ArgumentException("Shares and persistence are in 0–1, persistence below 1.");
            if (!(WaterMedianMm > 0.0) || !(WaterSpread >= 0.0 && WaterSpread <= 2.0)) throw new ArgumentException("The rain and snow need a median above 0 and a spread in 0–2.");
            FirstStorm?.Validate();
            if (!(SnowBelowC < RainAboveC)) throw new ArgumentException("Snow has to turn to rain as it gets warmer.");
            if (!(GustMedianKmh > 0.0) || !(GustSpread >= 0.0 && GustSpread <= 2.0) || !(GustLimitKmh >= GustMedianKmh)) throw new ArgumentException("The gusts need a median above 0, a spread in 0–2 and a limit above the median.");
        }

        static bool Share(double v) => v >= 0.0 && v < 1.0;

        /// <summary>How much of what falls is snow at this mean temperature of the day, 0–1.</summary>
        public double SnowShare(double meanC) => Math.Clamp((RainAboveC - meanC) / (RainAboveC - SnowBelowC), 0.0, 1.0);

        /// <summary>How deep a millimeter of water lies as snow, cm: the colder, the lighter it is, 7 to 14 cm for 10 mm.</summary>
        public double SnowDepth(double meanC) => Math.Clamp(1.0 - 0.04 * meanC, 0.7, 1.4);

        /// <summary>The usual low and high of a date: between the middles of the months it moves evenly.</summary>
        public (double Low, double High) UsualOn(DateTime date)
        {
            int days = DateTime.DaysInMonth(date.Year, date.Month), month = date.Month - 1;
            double at = (date.Day - 0.5) / days - 0.5;
            int other = (month + (at < 0.0 ? 11 : 1)) % 12;
            double share = Math.Abs(at);
            return (LowC[month] + (LowC[other] - LowC[month]) * share, HighC[month] + (HighC[other] - HighC[month]) * share);
        }
    }
}

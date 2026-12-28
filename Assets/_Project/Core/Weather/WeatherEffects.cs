using System;
using System.Collections.Generic;

namespace ChairliftCo.Core.Weather
{
    /// <summary>One step of a table: from <see cref="From"/> on (or only above it) the factor is <see cref="Factor"/>, until the next step.</summary>
    public readonly struct WeatherStep
    {
        public WeatherStep(double from, double factor, bool above = false)
        {
            From = from;
            Factor = factor;
            Above = above;
        }

        public double From { get; }
        public double Factor { get; }

        /// <summary><see cref="From"/> itself still belongs to the step before.</summary>
        public bool Above { get; }

        public bool Holds(double value) => Above ? value > From : value >= From;
    }

    /// <summary>What keeps the resort closed for a day.</summary>
    public enum WeatherClosure
    {
        None,
        Snow,
        Rain,
    }

    /// <summary>
    /// What the weather does to the demand (Step 9.8, D103). Gameplay figures of the owner's, not safety standards. Every table starts with the
    /// factor of everything below its first step.
    /// </summary>
    public sealed class WeatherEffects
    {
        const double Lowest = double.NegativeInfinity;

        /// <summary>By the day's snow, cm: some draws guests, a lot keeps them off the roads.</summary>
        public WeatherStep[] Snow { get; set; } = { new WeatherStep(Lowest, 1.00), new WeatherStep(0.0, 1.05, true), new WeatherStep(3.0, 1.15), new WeatherStep(8.0, 1.30), new WeatherStep(15.0, 0.95), new WeatherStep(25.0, 0.80), new WeatherStep(40.0, 0.45) };

        /// <summary>From this much snow on the resort stays closed, cm.</summary>
        public double ClosingSnowCm { get; set; } = 60.0;

        /// <summary>By the day's rain, mm.</summary>
        public WeatherStep[] Rain { get; set; } = { new WeatherStep(Lowest, 1.00), new WeatherStep(0.0, 0.85, true), new WeatherStep(2.0, 0.70), new WeatherStep(5.0, 0.45), new WeatherStep(15.0, 0.20) };

        /// <summary>From this much rain on the resort stays closed, mm.</summary>
        public double ClosingRainMm { get; set; } = 30.0;

        /// <summary>By the lowest temperature of the day, °C: bitter cold and thaws both keep guests away.</summary>
        public WeatherStep[] Cold { get; set; } =
        {
            new WeatherStep(Lowest, 0.50), new WeatherStep(-30.0, 0.80), new WeatherStep(-20.0, 0.95), new WeatherStep(-15.0, 1.05), new WeatherStep(-5.0, 1.00),
            new WeatherStep(0.0, 0.90, true), new WeatherStep(2.0, 0.75), new WeatherStep(5.0, 0.55), new WeatherStep(10.0, 0.30),
        };

        /// <summary>By the strongest gust of the day, km/h.</summary>
        public WeatherStep[] Gusts { get; set; } = { new WeatherStep(Lowest, 1.00), new WeatherStep(35.0, 0.95), new WeatherStep(50.0, 0.85), new WeatherStep(65.0, 0.65), new WeatherStep(80.0, 0.40) };

        /// <summary>By the snow of the day before, cm: a powder day. It lasts one day and does not add up; the snow conditions of M10 are to take its place.</summary>
        public WeatherStep[] Powder { get; set; } = { new WeatherStep(Lowest, 1.00), new WeatherStep(5.0, 1.10), new WeatherStep(10.0, 1.20), new WeatherStep(20.0, 1.35), new WeatherStep(30.0, 1.50), new WeatherStep(50.0, 1.60) };

        /// <summary>This much rain, on the day or the day before, spoils the powder, mm.</summary>
        public double PowderRainMm { get; set; } = 5.0;

        /// <summary>So does a day as warm as this, °C.</summary>
        public double PowderMaxC { get; set; } = 6.0;

        public void Validate()
        {
            foreach (var table in new[] { Snow, Rain, Cold, Gusts, Powder })
            {
                if (table == null || table.Length == 0 || !double.IsNegativeInfinity(table[0].From)) throw new ArgumentException("Every table starts with the factor of everything below its first step.");
                for (int i = 0; i < table.Length; i++)
                {
                    if (!(table[i].Factor >= 0.0) || double.IsInfinity(table[i].Factor)) throw new ArgumentException("Factors must be finite and not negative.");
                    if (i > 0 && !(table[i].From > table[i - 1].From)) throw new ArgumentException("The steps of a table go up.");
                }
            }

            if (!(ClosingSnowCm > 0.0) || !(ClosingRainMm > 0.0) || !(PowderRainMm > 0.0) || double.IsNaN(PowderMaxC)) throw new ArgumentException("Closing amounts and the rain that spoils powder must be above 0.");
        }

        public static double FactorOf(IReadOnlyList<WeatherStep> table, double value)
        {
            double factor = table[0].Factor;
            foreach (var step in table)
                if (step.Holds(value)) factor = step.Factor;
            return factor;
        }

        public WeatherClosure ClosureOf(DayWeather day) => day.SnowCm >= ClosingSnowCm ? WeatherClosure.Snow : day.RainMm >= ClosingRainMm ? WeatherClosure.Rain : WeatherClosure.None;

        /// <summary>What <paramref name="day"/> does to the demand, after <paramref name="before"/> (the day before it; null for none).</summary>
        public WeatherImpact Of(DayWeather day, DayWeather before)
        {
            if (day == null) throw new ArgumentNullException(nameof(day));
            var closure = ClosureOf(day);
            bool spoiled = closure != WeatherClosure.None || before == null || day.RainMm >= PowderRainMm || before.RainMm >= PowderRainMm || day.MaxC >= PowderMaxC;
            return new WeatherImpact(closure, FactorOf(Snow, day.SnowCm), FactorOf(Rain, day.RainMm), FactorOf(Cold, day.MinC), FactorOf(Gusts, day.GustKmh), spoiled ? 1.0 : FactorOf(Powder, before.SnowCm), before?.SnowCm ?? 0);
        }
    }

    /// <summary>The weather's say in one day's demand, part by part.</summary>
    public readonly struct WeatherImpact
    {
        public WeatherImpact(WeatherClosure closure, double snow, double rain, double cold, double wind, double powder, int powderCm)
        {
            Closure = closure;
            Snow = snow;
            Rain = rain;
            Cold = cold;
            Wind = wind;
            Powder = powder;
            PowderCm = powderCm;
        }

        public WeatherClosure Closure { get; }
        public double Snow { get; }
        public double Rain { get; }

        /// <summary>That of the lowest temperature, thaws included.</summary>
        public double Cold { get; }

        public double Wind { get; }

        /// <summary>That of yesterday's snow.</summary>
        public double Powder { get; }

        /// <summary>Snow of the day before, cm.</summary>
        public int PowderCm { get; }

        public bool Closed => Closure != WeatherClosure.None;
        public bool PowderDay => Powder > 1.0;

        /// <summary>All of it together; 0 on a day the resort stays closed, whatever else would draw guests.</summary>
        public double Factor => Closed ? 0.0 : Snow * Rain * Cold * Wind * Powder;
    }
}

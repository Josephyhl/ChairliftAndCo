using System.Collections.Generic;
using ChairliftCo.Core.Lifts;
using ChairliftCo.Core.Weather;
using ChairliftCo.Runtime.Simulation;
using static ChairliftCo.Core.Languages.Speech;

namespace ChairliftCo.Runtime.Interface
{
    /// <summary>What the weather lets the lifts and the resort do, in the player's words (Step 9.8).</summary>
    public static class WindWords
    {
        /// <summary>The gusts at which a kind of lift slows down and stops.</summary>
        public static LiftWindLimits LimitsOf(UiContext ui, LiftPreset preset) => ui.Business.Economy.LiftWind.Of(preset);

        /// <summary>"Slows down in gusts of 45 km/h, stops at 65."</summary>
        public static string Limits(UiContext ui, LiftPreset preset)
        {
            var l = LimitsOf(ui, preset);
            return T("Slows down in gusts of {0} km/h, stops at {1}.", Kit.Number(l.ReducedKmh), Kit.Number(l.HoldKmh));
        }

        /// <summary>"all day" or "from 11:00 to 13:30", to ten minutes.</summary>
        public static string Hours(UiContext ui, LiftWindDay wind)
        {
            var day = ui.Traffic.Day;
            if (wind.FromSeconds <= 0.0 && wind.ToSeconds >= day.CloseSeconds - 1.0) return T("all day");
            const double Step = 600.0;
            return T("from {0} to {1}", day.TimeOfDay(System.Math.Floor(wind.FromSeconds / Step) * Step), day.TimeOfDay(System.Math.Min(day.CloseSeconds, System.Math.Ceiling(wind.ToSeconds / Step) * Step)));
        }

        /// <summary>What the wind will do to the lifts that open today, those it does nothing to left out.</summary>
        public static List<(BuiltLift Lift, LiftWindDay Wind)> Ahead(UiContext ui)
        {
            var found = new List<(BuiltLift, LiftWindDay)>();
            foreach (var lift in ui.Lifts.Lifts.Lifts)
            {
                if (!lift.Operation.IsOpen) continue;
                var wind = ui.Business.WindOn(ui.Business.Day, lift);
                if (wind.Worst != LiftWindState.Normal) found.Add((lift, wind));
            }

            return found;
        }

        /// <summary>Why the resort stays closed on the day that is planned, as things are now, or null.</summary>
        public static string Shut(UiContext ui)
        {
            var b = ui.Business;
            if (!ui.Planning || b.SeasonEnded != null) return null;
            return b.ImpactOn(b.Day).Closed ? Closure(b.ImpactOn(b.Day).Closure, b.WeatherOn(b.Day)) : b.NoTrailOpen ? T("no trail is open") : null;
        }

        /// <summary>Whether no trail may open yet, or the winter is still to be opened, and the night lies ahead: morning may change that.</summary>
        public static bool WaitsForMorning(UiContext ui) => ui.Business.IsNight && (ui.Business.Preparing || ui.Business.NoTrailOpen && !ui.Business.ImpactOn(ui.Business.Day).Closed);

        /// <summary>"closed by the weather", of a day that is over.</summary>
        public static string ClosedBy(Core.Economy.BusinessDay day) => day.Closure switch
        {
            Core.Economy.DayClosure.Weather => T("closed by the weather"),
            Core.Economy.DayClosure.ByChoice => T("closed, as you decided"),
            _ => T("closed, no trail was open"),
        };

        /// <summary>"70 cm of snow".</summary>
        public static string Closure(WeatherClosure closure, DayWeather weather) => closure == WeatherClosure.Snow ? T("{0} cm of snow", Kit.Number(weather.SnowCm)) : T("{0} mm of rain", Kit.Number(weather.RainMm));

        /// <summary>"Snow, ×1.15": what the weather does to a day's guests; for a day to come what it is forecast to do.</summary>
        public static string DayLine(ResortBusiness b, int day)
        {
            if (day > b.Day) return b.ExpectedOn(day) is DayForecast said ? T("The weather, as forecast, ×{0:0.00}", said.Factor) : T("The weather");
            var impact = b.ImpactOn(day);
            return impact.Closed ? T("Closed by the weather") : T("{0}, ×{1:0.00}", impact.PowderDay ? T("Powder day") : Words.Weather(b.WeatherOn(day).Kind), impact.Factor);
        }

        /// <summary>The parts of <see cref="WeatherImpact.Factor"/> that count, a line each.</summary>
        public static string Parts(WeatherImpact impact, DayWeather weather)
        {
            if (impact.Closed) return T("Nobody comes: the resort stays closed.");
            var lines = new List<string>();
            void Part(double factor, string why)
            {
                if (factor != 1.0) lines.Add(Kit.Of("×{0:0.00} ", factor) + why);
            }

            Part(impact.Powder, T("yesterday's {0} cm of fresh snow", Kit.Number(impact.PowderCm)));
            Part(impact.Snow, T("{0} cm of snow today", Kit.Number(weather.SnowCm)));
            Part(impact.Rain, T("{0} mm of rain", Kit.Number(weather.RainMm)));
            Part(impact.Cold, T("lowest {0}C", Words.Degrees(weather.MinC)));
            Part(impact.Wind, T("gusts of {0} km/h", Kit.Number(weather.GustKmh)));
            return lines.Count == 0 ? T("The weather keeps nobody away.") : string.Join("\n", lines);
        }

        /// <summary>"+15 %", "−30 %" or "as usual".</summary>
        public static string Effect(WeatherImpact impact)
        {
            double change = impact.Factor - 1.0;
            return impact.Closed ? T("nobody comes") : System.Math.Abs(change) < 0.005 ? T("as usual") : (change > 0.0 ? "+" : "−") + Kit.Percent(System.Math.Abs(change));
        }
    }
}

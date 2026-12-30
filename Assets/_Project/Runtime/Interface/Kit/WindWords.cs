using System.Collections.Generic;
using ChairliftCo.Core.Lifts;
using ChairliftCo.Core.Weather;
using ChairliftCo.Runtime.Simulation;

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
            return "Slows down in gusts of " + Kit.Number(l.ReducedKmh) + " km/h, stops at " + Kit.Number(l.HoldKmh) + ".";
        }

        /// <summary>"all day" or "from 11:00 to 13:30", to ten minutes.</summary>
        public static string Hours(UiContext ui, LiftWindDay wind)
        {
            var day = ui.Traffic.Day;
            if (wind.FromSeconds <= 0.0 && wind.ToSeconds >= day.CloseSeconds - 1.0) return "all day";
            const double Step = 600.0;
            return "from " + day.TimeOfDay(System.Math.Floor(wind.FromSeconds / Step) * Step) + " to " + day.TimeOfDay(System.Math.Min(day.CloseSeconds, System.Math.Ceiling(wind.ToSeconds / Step) * Step));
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
            return b.ImpactOn(b.Day).Closed ? Closure(b.ImpactOn(b.Day).Closure, b.WeatherOn(b.Day)) : b.NoTrailOpen ? "no trail is open" : null;
        }

        /// <summary>Whether no trail may open yet, or the winter is still to be opened, and the night lies ahead: morning may change that.</summary>
        public static bool WaitsForMorning(UiContext ui) => ui.Business.IsNight && (ui.Business.Preparing || ui.Business.NoTrailOpen && !ui.Business.ImpactOn(ui.Business.Day).Closed);

        /// <summary>"closed by the weather", of a day that is over.</summary>
        public static string ClosedBy(Core.Economy.BusinessDay day) => day.Closure switch
        {
            Core.Economy.DayClosure.Weather => "closed by the weather",
            Core.Economy.DayClosure.ByChoice => "closed, as you decided",
            _ => "closed, no trail was open",
        };

        /// <summary>"70 cm of snow".</summary>
        public static string Closure(WeatherClosure closure, DayWeather weather) => closure == WeatherClosure.Snow ? Kit.Number(weather.SnowCm) + " cm of snow" : Kit.Number(weather.RainMm) + " mm of rain";

        /// <summary>"Snow, ×1.15": what the weather does to a day's guests; for a day to come what it is forecast to do.</summary>
        public static string DayLine(ResortBusiness b, int day)
        {
            if (day > b.Day) return b.ExpectedOn(day) is DayForecast said ? "The weather, as forecast" + Kit.Of(", ×{0:0.00}", said.Factor) : "The weather";
            var impact = b.ImpactOn(day);
            return impact.Closed ? "Closed by the weather" : (impact.PowderDay ? "Powder day" : Words.Weather(b.WeatherOn(day).Kind)) + Kit.Of(", ×{0:0.00}", impact.Factor);
        }

        /// <summary>The parts of <see cref="WeatherImpact.Factor"/> that count, a line each.</summary>
        public static string Parts(WeatherImpact impact, DayWeather weather)
        {
            if (impact.Closed) return "Nobody comes: the resort stays closed.";
            var lines = new List<string>();
            void Part(double factor, string why)
            {
                if (factor != 1.0) lines.Add(Kit.Of("×{0:0.00} ", factor) + why);
            }

            Part(impact.Powder, "yesterday's " + Kit.Number(impact.PowderCm) + " cm of fresh snow");
            Part(impact.Snow, Kit.Number(weather.SnowCm) + " cm of snow today");
            Part(impact.Rain, Kit.Number(weather.RainMm) + " mm of rain");
            Part(impact.Cold, "lowest " + Words.Degrees(weather.MinC) + "C");
            Part(impact.Wind, "gusts of " + Kit.Number(weather.GustKmh) + " km/h");
            return lines.Count == 0 ? "The weather keeps nobody away." : string.Join("\n", lines);
        }

        /// <summary>"+15 %", "−30 %" or "as usual".</summary>
        public static string Effect(WeatherImpact impact)
        {
            double change = impact.Factor - 1.0;
            return impact.Closed ? "nobody comes" : System.Math.Abs(change) < 0.005 ? "as usual" : (change > 0.0 ? "+" : "−") + Kit.Percent(System.Math.Abs(change));
        }
    }
}

using ChairliftCo.Core.Economy;
using ChairliftCo.Core.Guests;
using ChairliftCo.Core.Lifts;
using ChairliftCo.Core.Snow;
using ChairliftCo.Core.Spatial;
using ChairliftCo.Core.Weather;

namespace ChairliftCo.Runtime.Interface
{
    /// <summary>Plain words for the simulation's terms.</summary>
    public static class Words
    {
        /// <summary>The part of the mountain a lift is made for.</summary>
        public static string Place(LiftRole role) => role == LiftRole.LowerMountain ? "lower mountain" : role == LiftRole.MidMountain ? "mid-mountain" : "base to summit";

        /// <summary>What a guest would grumble about, as the end of "What bothers them most: …".</summary>
        public static string Complaint(SatisfactionDriver driver) => driver switch
        {
            SatisfactionDriver.Waits => "waiting for lifts",
            SatisfactionDriver.Impatience => "lines longer than their patience",
            SatisfactionDriver.ForcedRuns => "runs too hard for them",
            SatisfactionDriver.Walks => "long walks",
            SatisfactionDriver.Hunger => "being hungry",
            SatisfactionDriver.Fatigue => "being tired with nowhere to rest",
            SatisfactionDriver.OverBudget => "prices",
            SatisfactionDriver.NoWayDown => "a top station with no way down",
            SatisfactionDriver.Closures => "lifts closing on them",
            SatisfactionDriver.Recovery => "being stuck on the mountain",
            SatisfactionDriver.Service => "not being served",
            SatisfactionDriver.Parking => "full parking lots",
            SatisfactionDriver.NewRuns => "too few new runs",
            SatisfactionDriver.Snow => "the snow",
            _ => "too little skiing",
        };

        public static string Driver(SatisfactionDriver driver) => driver switch
        {
            SatisfactionDriver.Runs => "Good runs",
            SatisfactionDriver.NewRuns => "New runs",
            SatisfactionDriver.Waits => "Waiting for lifts",
            SatisfactionDriver.Impatience => "Lost patience",
            SatisfactionDriver.ForcedRuns => "Runs too hard",
            SatisfactionDriver.Walks => "Long walks",
            SatisfactionDriver.Hunger => "Hunger",
            SatisfactionDriver.Fatigue => "Tiredness",
            SatisfactionDriver.OverBudget => "Prices",
            SatisfactionDriver.NoWayDown => "No way down",
            SatisfactionDriver.Closures => "Closed lifts",
            SatisfactionDriver.Recovery => "Stuck up there",
            SatisfactionDriver.Service => "Not served",
            SatisfactionDriver.Snow => "Snow",
            _ => "Full parking lots",
        };

        public static string IconOf(SatisfactionDriver driver) => driver switch
        {
            SatisfactionDriver.Runs => "ski",
            SatisfactionDriver.NewRuns => "trail",
            SatisfactionDriver.Waits => "wait",
            SatisfactionDriver.Impatience => "clock",
            SatisfactionDriver.ForcedRuns => "steep",
            SatisfactionDriver.Walks => "walk",
            SatisfactionDriver.Hunger => "hunger",
            SatisfactionDriver.Fatigue => "energy",
            SatisfactionDriver.OverBudget => "tag",
            SatisfactionDriver.NoWayDown => "question",
            SatisfactionDriver.Closures => "lift",
            SatisfactionDriver.Recovery => "snowboard",
            SatisfactionDriver.Service => "building",
            SatisfactionDriver.Snow => "snow",
            _ => "parking",
        };

        /// <summary>What a driver counts, for the bubble that explains it.</summary>
        public static string About(SatisfactionDriver driver) => driver switch
        {
            SatisfactionDriver.Runs => "Every run that suits them is a joy, the first ones of the day the most.",
            SatisfactionDriver.NewRuns => "A run they have not skied yet today.",
            SatisfactionDriver.Waits => "Every minute in a lift line, beyond the first few.",
            SatisfactionDriver.Impatience => "They stood in line longer than they are willing to.",
            SatisfactionDriver.ForcedRuns => "The only way down was too hard for them.",
            SatisfactionDriver.Walks => "Long ways on foot in ski boots.",
            SatisfactionDriver.Hunger => "They were hungry and found nothing to eat for a while.",
            SatisfactionDriver.Fatigue => "They were tired and found nowhere to sit down.",
            SatisfactionDriver.OverBudget => "Something they wanted cost more than they had left.",
            SatisfactionDriver.NoWayDown => "They stood at a top station without any way down.",
            SatisfactionDriver.Closures => "A lift closed while they were in its line or on their way to it.",
            SatisfactionDriver.Recovery => "Staff had to bring them back to the base.",
            SatisfactionDriver.Service => "Sold out, no gear left, or a line that took too long.",
            SatisfactionDriver.Snow => "Runs on snow better or worse than a groomed trail's. What each likes depends on how well they ski.",
            _ => "No space was left for their car.",
        };

        public static string Condition(SnowCondition condition) => condition switch
        {
            SnowCondition.Powder => "Powder",
            SnowCondition.Groomed => "Groomed",
            SnowCondition.Hardpack => "Hardpack",
            SnowCondition.Icy => "Icy",
            SnowCondition.Slush => "Slush",
            SnowCondition.ThinCover => "Thin cover",
            _ => "Moguls",
        };

        public static string About(SnowCondition condition) => condition switch
        {
            SnowCondition.Powder => "Fresh, loose snow. Good skiers love it, beginners struggle.",
            SnowCondition.Groomed => "Rolled flat by a snowcat. Everybody likes it, beginners most.",
            SnowCondition.Hardpack => "Packed hard by many skiers.",
            SnowCondition.Icy => "It thawed or rained and froze again. Nobody likes it; a snowcat breaks it up.",
            SnowCondition.Slush => "Wet and heavy in the warmth. It wears away quickly.",
            SnowCondition.ThinCover => "Too little snow for a trail of this difficulty.",
            _ => "Bumps the skiers have carved on steep ground. Experts seek them, beginners fear them.",
        };

        public static string Profiles(GuestProfileKind kind) => kind switch
        {
            GuestProfileKind.FirstTimer => "First-timers",
            GuestProfileKind.Passholder => "Passholders",
            GuestProfileKind.Enthusiast => "Enthusiasts",
            _ => "Day visitors",
        };

        public static string Profile(GuestProfileKind kind) => kind switch
        {
            GuestProfileKind.FirstTimer => "First-timer",
            GuestProfileKind.Passholder => "Passholder",
            GuestProfileKind.Enthusiast => "Enthusiast",
            _ => "Day visitor",
        };

        /// <summary>What a guest is doing and where to next: the simulation's words, with the name of the run they are on.</summary>
        public static (string Now, string Next) Doing(UiContext ui, Guest guest)
        {
            var (now, next) = ui.Traffic.Whereabouts(guest);
            if (guest.State == GuestState.Skiing && ui.Traffic.PositionOf(guest.Id) is MapPoint at)
            {
                var trail = ui.Trails.Network.FindAt(at);
                now = trail != null ? "skiing " + trail.Name : "skiing down";
            }

            return (Sentence(now), string.IsNullOrEmpty(next) || next == "—" ? "" : next);
        }

        /// <summary>A sentence without the figures it carries in brackets, for a list.</summary>
        public static string Short(string text)
        {
            int cut = text.IndexOf(" (", System.StringComparison.Ordinal);
            return cut > 0 ? text.Substring(0, cut) : text;
        }

        /// <summary>What a guest remembers, without the station a run ended at: "Skied Ridgeline → Cascade", "First time on Cascade".</summary>
        public static string Memory(string reason)
        {
            const string skied = "skied ", fresh = "new today: ", of = " % of ";
            string Run(string run)
            {
                int to = run.EndsWith(" station", System.StringComparison.Ordinal) ? run.LastIndexOf(" to ", System.StringComparison.Ordinal) : -1;
                return to > 0 ? run.Substring(0, to) : run;
            }

            if (reason.StartsWith(skied, System.StringComparison.Ordinal)) return "Skied " + Run(reason.Substring(skied.Length));
            int share = reason.StartsWith(fresh, System.StringComparison.Ordinal) ? reason.IndexOf(of, System.StringComparison.Ordinal) : -1;
            if (share > 0) return (reason.Substring(fresh.Length, share - fresh.Length) == "100" ? "First time on " : "Partly new: ") + Run(reason.Substring(share + of.Length));
            return Sentence(reason);
        }

        /// <summary>What draws guests, as the name of a row.</summary>
        public static string Appeal(AppealFactor factor) => factor switch
        {
            AppealFactor.Terrain => "Ground to ski",
            AppealFactor.RunLength => "Length of the runs",
            AppealFactor.Vertical => "Height",
            AppealFactor.Variety => "Difficulties",
            AppealFactor.LiftCapacity => "Riders the lifts take",
            AppealFactor.LiftNetwork => "Lifts with own runs",
            AppealFactor.Tickets => "Ticket windows",
            AppealFactor.Food => "Seats to eat and rest",
            AppealFactor.Rental => "Rental gear",
            _ => "Parking",
        };

        public static string IconOf(AppealFactor factor) => factor switch
        {
            AppealFactor.Terrain => "snow",
            AppealFactor.RunLength => "length",
            AppealFactor.Vertical => "drop",
            AppealFactor.Variety => "steep",
            AppealFactor.LiftCapacity => "riders",
            AppealFactor.LiftNetwork => "lift",
            AppealFactor.Tickets => "ticket",
            AppealFactor.Food => "seat",
            AppealFactor.Rental => "rental",
            _ => "parking",
        };

        public static string About(AppealFactor factor) => factor switch
        {
            AppealFactor.Terrain => "The ground the runs cover. Where runs lie on each other it counts once, and very short runs hardly count.",
            AppealFactor.RunLength => "All runs one after the other, as far as they have ground of their own.",
            AppealFactor.Vertical => "From the lowest lift station to the highest top guests can get to.",
            AppealFactor.Variety => "Green, blue, black and double black: each counts once there is a hectare of it.",
            AppealFactor.LiftCapacity => "Riders an hour, as many as the runs have room for. More lifts than that bring nobody.",
            AppealFactor.LiftNetwork => "Each lift counts as far as it leads to runs that no other lift does.",
            AppealFactor.Tickets => "Enough windows and machines for the guests the mountain draws. More than enough brings nobody.",
            AppealFactor.Food => "Enough seats in lodges and restaurants for the guests the mountain draws. More than enough brings nobody.",
            AppealFactor.Rental => "Enough rental sets for the guests the mountain draws. More than enough brings nobody.",
            _ => "Enough parking spaces for the guests the mountain draws. More than enough brings nobody.",
        };

        /// <summary>Why more or fewer people like the resort.</summary>
        public static string Change(AppealFactor factor, bool more) => factor switch
        {
            AppealFactor.Terrain => more ? "More ground to ski" : "Less ground to ski",
            AppealFactor.RunLength => more ? "Longer runs, or more of them" : "Fewer runs",
            AppealFactor.Vertical => more ? "A higher top" : "A lower top",
            AppealFactor.Variety => more ? "Runs for other skiers" : "Fewer difficulties",
            AppealFactor.LiftCapacity => more ? "Lifts that take more riders" : "Lifts that take fewer riders",
            AppealFactor.LiftNetwork => more ? "Lifts to new places" : "Fewer lifts",
            AppealFactor.Tickets => more ? "Ticket windows" : "Too few ticket windows",
            AppealFactor.Food => more ? "Seats to eat and rest" : "Too few seats",
            AppealFactor.Rental => more ? "Rental gear" : "Too little rental gear",
            _ => more ? "Parking" : "Too little parking",
        };

        public static string Weather(WeatherKind kind) => kind switch
        {
            WeatherKind.Clear => "Clear",
            WeatherKind.Cloudy => "Cloudy",
            WeatherKind.LightSnow => "Light snow",
            WeatherKind.ModerateSnow => "Snow",
            WeatherKind.HeavySnow => "Heavy snow",
            WeatherKind.Snowstorm => "Extreme snowstorm",
            WeatherKind.Rain => "Rain",
            WeatherKind.Rainstorm => "Severe rainstorm",
            _ => "Strong wind",
        };

        public static string IconOf(WeatherKind kind) => kind switch
        {
            WeatherKind.Clear => "sun",
            WeatherKind.Cloudy => "cloud",
            WeatherKind.LightSnow => "snow-light",
            WeatherKind.ModerateSnow => "snow-moderate",
            WeatherKind.HeavySnow => "snow-heavy",
            WeatherKind.Snowstorm => "snowstorm",
            WeatherKind.Rain => "rain",
            WeatherKind.Rainstorm => "rainstorm",
            _ => "wind",
        };

        /// <summary>"−4°": degrees Celsius.</summary>
        public static string Degrees(double celsius)
        {
            int whole = (int)System.Math.Floor(celsius + 0.5);
            return (whole < 0 ? "−" : "") + System.Math.Abs(whole) + "°";
        }

        /// <summary>First letter large.</summary>
        public static string Sentence(string text) => string.IsNullOrEmpty(text) ? text : char.ToUpperInvariant(text[0]) + text.Substring(1);
    }
}

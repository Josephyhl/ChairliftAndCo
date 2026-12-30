using ChairliftCo.Core.Buildings;
using ChairliftCo.Core.Economy;
using ChairliftCo.Core.Guests;
using ChairliftCo.Core.Lifts;
using ChairliftCo.Core.Snow;
using ChairliftCo.Core.Spatial;
using ChairliftCo.Core.Weather;
using static ChairliftCo.Core.Languages.Speech;

namespace ChairliftCo.Runtime.Interface
{
    /// <summary>Plain words for the simulation's terms.</summary>
    public static class Words
    {
        /// <summary>The part of the mountain a lift is made for.</summary>
        public static string Place(LiftRole role) => role == LiftRole.LowerMountain ? T("lower mountain") : role == LiftRole.MidMountain ? T("mid-mountain") : T("base to summit");

        /// <summary>"Small", "Large": how large a building is.</summary>
        public static string Size(FacilityLevel level) => T(level.Name + "|a building");

        /// <summary>"Medium lodge", "中型雪具大厅".</summary>
        public static string Building(FacilitySite site, FacilityLevel level) => IsChinese ? Size(level) + T(site.Spec.Name) : level.Name + " " + site.Spec.Name.ToLowerInvariant();

        /// <summary>"beginner", "expert": how well a guest skis.</summary>
        public static string Skill(GuestSkill skill) => skill switch
        {
            GuestSkill.Beginner => T("beginner"),
            GuestSkill.Intermediate => T("intermediate"),
            GuestSkill.Advanced => T("advanced"),
            _ => T("expert"),
        };

        /// <summary>"Beginners", "Experts": all guests who ski that well.</summary>
        public static string Skiers(GuestSkill skill) => skill switch
        {
            GuestSkill.Beginner => T("Beginners"),
            GuestSkill.Intermediate => T("Intermediates"),
            GuestSkill.Advanced => T("Advanced skiers"),
            _ => T("Experts"),
        };

        /// <summary>What a guest would grumble about, as the end of "What bothers them most: …".</summary>
        public static string Complaint(SatisfactionDriver driver) => driver switch
        {
            SatisfactionDriver.Waits => T("waiting for lifts"),
            SatisfactionDriver.Impatience => T("lines longer than their patience"),
            SatisfactionDriver.ForcedRuns => T("runs too hard for them"),
            SatisfactionDriver.Walks => T("long walks"),
            SatisfactionDriver.Hunger => T("being hungry"),
            SatisfactionDriver.Fatigue => T("being tired with nowhere to rest"),
            SatisfactionDriver.OverBudget => T("prices"),
            SatisfactionDriver.NoWayDown => T("a top station with no way down"),
            SatisfactionDriver.Closures => T("lifts closing on them"),
            SatisfactionDriver.Recovery => T("being stuck on the mountain"),
            SatisfactionDriver.Service => T("not being served"),
            SatisfactionDriver.Parking => T("full parking lots"),
            SatisfactionDriver.NewRuns => T("too few new runs"),
            SatisfactionDriver.Snow => T("the snow"),
            _ => T("too little skiing"),
        };

        public static string Driver(SatisfactionDriver driver) => driver switch
        {
            SatisfactionDriver.Runs => T("Good runs"),
            SatisfactionDriver.NewRuns => T("New runs"),
            SatisfactionDriver.Waits => T("Waiting for lifts"),
            SatisfactionDriver.Impatience => T("Lost patience"),
            SatisfactionDriver.ForcedRuns => T("Runs too hard"),
            SatisfactionDriver.Walks => T("Long walks"),
            SatisfactionDriver.Hunger => T("Hunger"),
            SatisfactionDriver.Fatigue => T("Tiredness"),
            SatisfactionDriver.OverBudget => T("Prices"),
            SatisfactionDriver.NoWayDown => T("No way down"),
            SatisfactionDriver.Closures => T("Closed lifts"),
            SatisfactionDriver.Recovery => T("Stuck up there"),
            SatisfactionDriver.Service => T("Not served"),
            SatisfactionDriver.Snow => T("Snow|a mood"),
            _ => T("Full parking lots"),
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
            SatisfactionDriver.Runs => T("Every run that suits them is a joy, the first ones of the day the most."),
            SatisfactionDriver.NewRuns => T("A run they have not skied yet today."),
            SatisfactionDriver.Waits => T("Every minute in a lift line, beyond the first few."),
            SatisfactionDriver.Impatience => T("They stood in line longer than they are willing to."),
            SatisfactionDriver.ForcedRuns => T("The only way down was too hard for them."),
            SatisfactionDriver.Walks => T("Long ways on foot in ski boots."),
            SatisfactionDriver.Hunger => T("They were hungry and found nothing to eat for a while."),
            SatisfactionDriver.Fatigue => T("They were tired and found nowhere to sit down."),
            SatisfactionDriver.OverBudget => T("Something they wanted cost more than they had left."),
            SatisfactionDriver.NoWayDown => T("They stood at a top station without any way down."),
            SatisfactionDriver.Closures => T("A lift closed while they were in its line or on their way to it."),
            SatisfactionDriver.Recovery => T("Staff had to bring them back to the base."),
            SatisfactionDriver.Service => T("Sold out, no gear left, or a line that took too long."),
            SatisfactionDriver.Snow => T("Runs on snow better or worse than a groomed trail's. What each likes depends on how well they ski."),
            _ => T("No space was left for their car."),
        };

        public static string Condition(SnowCondition condition) => condition switch
        {
            SnowCondition.Powder => T("Powder"),
            SnowCondition.Groomed => T("Groomed"),
            SnowCondition.Hardpack => T("Hardpack"),
            SnowCondition.Icy => T("Icy"),
            SnowCondition.Slush => T("Slush"),
            SnowCondition.ThinCover => T("Thin cover"),
            _ => T("Moguls"),
        };

        public static string About(SnowCondition condition) => condition switch
        {
            SnowCondition.Powder => T("Fresh, loose snow. Good skiers love it, beginners struggle."),
            SnowCondition.Groomed => T("Rolled flat by a snowcat. Everybody likes it, beginners most."),
            SnowCondition.Hardpack => T("Packed hard by many skiers."),
            SnowCondition.Icy => T("It thawed or rained and froze again. Nobody likes it; a snowcat breaks it up."),
            SnowCondition.Slush => T("Wet and heavy in the warmth. It wears away quickly."),
            SnowCondition.ThinCover => T("Too little snow for a trail of this difficulty."),
            _ => T("Bumps the skiers have carved on steep ground. Experts seek them, beginners fear them."),
        };

        public static string Profiles(GuestProfileKind kind) => kind switch
        {
            GuestProfileKind.FirstTimer => T("First-timers"),
            GuestProfileKind.Passholder => T("Passholders"),
            GuestProfileKind.Enthusiast => T("Enthusiasts"),
            _ => T("Day visitors"),
        };

        public static string Profile(GuestProfileKind kind) => kind switch
        {
            GuestProfileKind.FirstTimer => T("First-timer"),
            GuestProfileKind.Passholder => T("Passholder"),
            GuestProfileKind.Enthusiast => T("Enthusiast"),
            _ => T("Day visitor"),
        };

        /// <summary>What a guest is doing and where to next: the simulation's words, with the name of the run they are on.</summary>
        public static (string Now, string Next) Doing(UiContext ui, Guest guest)
        {
            var (now, next) = ui.Traffic.Whereabouts(guest);
            if (guest.State == GuestState.Skiing && ui.Traffic.PositionOf(guest.Id) is MapPoint at)
            {
                var trail = ui.Trails.Network.FindAt(at);
                now = trail != null ? T("skiing {0}", trail.Name) : T("skiing down");
            }

            return (Sentence(now), string.IsNullOrEmpty(next) || next == "—" ? "" : next);
        }

        /// <summary>A sentence without the figures it carries in brackets, for a list.</summary>
        public static string Short(string text)
        {
            int cut = text.IndexOf(IsChinese ? "（" : " (", System.StringComparison.Ordinal);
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

            if (reason.StartsWith(skied, System.StringComparison.Ordinal)) return T("Skied {0}", Run(reason.Substring(skied.Length)));
            int share = reason.StartsWith(fresh, System.StringComparison.Ordinal) ? reason.IndexOf(of, System.StringComparison.Ordinal) : -1;
            if (share > 0)
            {
                string run = Run(reason.Substring(share + of.Length));
                return reason.Substring(fresh.Length, share - fresh.Length) == "100" ? T("First time on {0}", run) : T("Partly new: {0}", run);
            }

            return Sentence(Retell(reason));
        }

        /// <summary>What draws guests, as the name of a row.</summary>
        public static string Appeal(AppealFactor factor) => factor switch
        {
            AppealFactor.Terrain => T("Ground to ski"),
            AppealFactor.RunLength => T("Length of the runs"),
            AppealFactor.Vertical => T("Height"),
            AppealFactor.Variety => T("Difficulties"),
            AppealFactor.LiftCapacity => T("Riders the lifts take"),
            AppealFactor.LiftNetwork => T("Lifts with own runs"),
            AppealFactor.Tickets => T("Ticket windows"),
            AppealFactor.Food => T("Seats to eat and rest"),
            AppealFactor.Rental => T("Rental gear"),
            _ => T("Parking"),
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
            AppealFactor.Terrain => T("The ground the runs cover. Where runs lie on each other it counts once, and very short runs hardly count."),
            AppealFactor.RunLength => T("All runs one after the other, as far as they have ground of their own."),
            AppealFactor.Vertical => T("From the lowest lift station to the highest top guests can get to."),
            AppealFactor.Variety => T("Green, blue, black and double black: each counts once there is a hectare of it."),
            AppealFactor.LiftCapacity => T("Riders an hour, as many as the runs have room for. More lifts than that bring nobody."),
            AppealFactor.LiftNetwork => T("Each lift counts as far as it leads to runs that no other lift does."),
            AppealFactor.Tickets => T("Enough windows and machines for the guests the mountain draws. More than enough brings nobody."),
            AppealFactor.Food => T("Enough seats in lodges and restaurants for the guests the mountain draws. More than enough brings nobody."),
            AppealFactor.Rental => T("Enough rental sets for the guests the mountain draws. More than enough brings nobody."),
            _ => T("Enough parking spaces for the guests the mountain draws. More than enough brings nobody."),
        };

        /// <summary>Why more or fewer people like the resort.</summary>
        public static string Change(AppealFactor factor, bool more) => factor switch
        {
            AppealFactor.Terrain => more ? T("More ground to ski") : T("Less ground to ski"),
            AppealFactor.RunLength => more ? T("Longer runs, or more of them") : T("Fewer runs"),
            AppealFactor.Vertical => more ? T("A higher top") : T("A lower top"),
            AppealFactor.Variety => more ? T("Runs for other skiers") : T("Fewer difficulties"),
            AppealFactor.LiftCapacity => more ? T("Lifts that take more riders") : T("Lifts that take fewer riders"),
            AppealFactor.LiftNetwork => more ? T("Lifts to new places") : T("Fewer lifts"),
            AppealFactor.Tickets => more ? T("Ticket windows") : T("Too few ticket windows"),
            AppealFactor.Food => more ? T("Seats to eat and rest") : T("Too few seats"),
            AppealFactor.Rental => more ? T("Rental gear") : T("Too little rental gear"),
            _ => more ? T("Parking") : T("Too little parking"),
        };

        public static string Weather(WeatherKind kind) => kind switch
        {
            WeatherKind.Clear => T("Clear"),
            WeatherKind.Cloudy => T("Cloudy"),
            WeatherKind.LightSnow => T("Light snow"),
            WeatherKind.ModerateSnow => T("Snow|the weather"),
            WeatherKind.HeavySnow => T("Heavy snow"),
            WeatherKind.Snowstorm => T("Extreme snowstorm"),
            WeatherKind.Rain => T("Rain|the weather"),
            WeatherKind.Rainstorm => T("Severe rainstorm"),
            _ => T("Strong wind"),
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

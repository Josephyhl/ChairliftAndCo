using System;
using ChairliftCo.Core.Economy;
using static ChairliftCo.Core.Languages.Speech;

namespace ChairliftCo.Core.Lifts
{
    /// <summary>Lift prices (proposed, editable gameplay defaults in whole dollars — not industry figures).</summary>
    public sealed class LiftCostSettings
    {
        /// <summary>Lower (drive) terminal and upper (return) terminal of a fixed-grip lift.</summary>
        public double LowerTerminalDollars { get; set; } = 8_000.0;
        public double UpperTerminalDollars { get; set; } = 5_000.0;

        /// <summary>Detachable terminals (decelerating rails, spacing) cost this many times as much.</summary>
        public double DetachableTerminalFactor { get; set; } = 2.0;

        /// <summary>A gondola's stations — halls with platforms and doors to work — cost this many times as much (D73).</summary>
        public double CabinTerminalFactor { get; set; } = 3.0;

        /// <summary>Each tower: a fixed part plus its height.</summary>
        public double TowerDollars { get; set; } = 1_000.0;
        public double TowerPerMeterDollars { get; set; } = 60.0;

        /// <summary>Towers that carry cabins are heavier and cost this many times as much (D73).</summary>
        public double CabinTowerFactor { get; set; } = 1.25;

        /// <summary>Haul rope per meter of the whole loop.</summary>
        public double RopePerMeterDollars { get; set; } = 6.0;

        /// <summary>Chairs per seat; detachable chairs (with their grips) cost this many times as much.</summary>
        public double ChairPerSeatDollars { get; set; } = 100.0;
        public double DetachableChairFactor { get; set; } = 1.5;

        /// <summary>Closed cabins per seat, grip included (D73).</summary>
        public double CabinPerSeatDollars { get; set; } = 250.0;

        /// <summary>Felling one tree in the lift line (same as for trails).</summary>
        public double ClearingPerTree { get; set; } = 40.0;

        /// <summary>Lift-line clearing width (at least the terminal width so the stations stand clear).</summary>
        public double ClearingWidthMeters { get; set; } = 16.0;

        /// <summary>Daily upkeep once built: rope inspection per meter of loop and service per chair.</summary>
        public double UpkeepPerRopeMeterPerDay { get; set; } = 0.05;
        public double UpkeepPerChairPerDay { get; set; } = 1.0;
        public double UpkeepPerCabinPerDay { get; set; } = 2.0;

        /// <summary>Each hour the rope runs (Step 8.8): the crew, the drive turning, and electricity by the seats on the rope.</summary>
        public double CrewPerHour { get; set; } = 60.0;
        public double DrivePerHour { get; set; } = 10.0;
        public double PowerPerSeatPerHour { get; set; } = 0.25;

        public void Validate()
        {
            foreach (double v in new[]
            {
                LowerTerminalDollars, UpperTerminalDollars, DetachableTerminalFactor, CabinTerminalFactor, TowerDollars, TowerPerMeterDollars, CabinTowerFactor,
                RopePerMeterDollars, ChairPerSeatDollars, DetachableChairFactor, CabinPerSeatDollars, ClearingPerTree, UpkeepPerRopeMeterPerDay, UpkeepPerChairPerDay, UpkeepPerCabinPerDay,
                CrewPerHour, DrivePerHour, PowerPerSeatPerHour,
            })
                if (!(v >= 0.0) || double.IsInfinity(v)) throw new ArgumentException("Lift costs must be finite and not negative.");
            if (!(ClearingWidthMeters > 0.0) || double.IsInfinity(ClearingWidthMeters)) throw new ArgumentException("The lift line needs a width.");
        }
    }

    /// <summary>What a lift costs to build and to keep, in whole dollars, with the counts it was priced on.</summary>
    public readonly partial struct LiftQuote
    {
        public LiftQuote(long terminals, long towers, long rope, long chairs, long clearing, long dailyUpkeep,
            int towerCount, double ropeMeters, int chairCount, int trees, double hourlyRunning = 0.0)
        {
            HourlyRunning = hourlyRunning;
            Terminals = terminals;
            Towers = towers;
            Rope = rope;
            Chairs = chairs;
            Clearing = clearing;
            DailyUpkeep = dailyUpkeep;
            TowerCount = towerCount;
            RopeMeters = ropeMeters;
            ChairCount = chairCount;
            Trees = trees;
        }

        public long Terminals { get; }
        public long Towers { get; }
        public long Rope { get; }
        public long Chairs { get; }
        public long Clearing { get; }
        public long Total => Terminals + Towers + Rope + Chairs + Clearing;
        /// <summary>Inspection and service each day, running or not.</summary>
        public long DailyUpkeep { get; }

        /// <summary>Crew and electricity for each hour the rope runs (Step 8.8).</summary>
        public double HourlyRunning { get; }

        public int TowerCount { get; }
        public double RopeMeters { get; }
        public int ChairCount { get; }
        public int Trees { get; }
    }

    public static class LiftCost
    {
        /// <summary>
        /// Quotes a lift from its checked line (towers and cable) and its chairs, clearing <paramref name="trees"/>
        /// trees. Null without a complete cable loop: there is nothing to price yet.
        /// </summary>
        public static LiftQuote? Quote(LiftPlacementReport report, LiftChairSet chairs, int trees, LiftCostSettings settings = null)
        {
            if (report == null || chairs == null || report.Cable == null || report.Towers == null || !report.Towers.IsComplete) return null;
            if (trees < 0) throw new ArgumentOutOfRangeException(nameof(trees), trees, "Cannot be negative.");
            settings ??= new LiftCostSettings();
            bool detachable = chairs.Preset.Detachable, cabins = chairs.Preset.Carrier == LiftCarrier.Cabin;
            double terminals = (settings.LowerTerminalDollars + settings.UpperTerminalDollars)
                * (cabins ? settings.CabinTerminalFactor : detachable ? settings.DetachableTerminalFactor : 1.0);
            double towers = 0.0;
            foreach (var t in report.Towers.Towers) towers += settings.TowerDollars + settings.TowerPerMeterDollars * t.HeightMeters;
            if (cabins) towers *= settings.CabinTowerFactor;
            double ropeMeters = report.Cable.LengthMeters;
            double perSeat = cabins ? settings.CabinPerSeatDollars : settings.ChairPerSeatDollars * (detachable ? settings.DetachableChairFactor : 1.0);
            double chairCost = chairs.Count * chairs.Preset.Seats * perSeat;
            double upkeep = ropeMeters * settings.UpkeepPerRopeMeterPerDay + chairs.Count * (cabins ? settings.UpkeepPerCabinPerDay : settings.UpkeepPerChairPerDay);
            double running = settings.CrewPerHour + settings.DrivePerHour + settings.PowerPerSeatPerHour * chairs.Count * chairs.Preset.Seats;
            return new LiftQuote(Dollars(terminals), Dollars(towers), Dollars(ropeMeters * settings.RopePerMeterDollars), Dollars(chairCost),
                Dollars(trees * settings.ClearingPerTree), Dollars(upkeep), report.Towers.Towers.Count, ropeMeters, chairs.Count, trees, running);
        }

        static long Dollars(double value) => (long)Math.Round(Math.Max(0.0, value), MidpointRounding.AwayFromZero);
    }

    /// <summary>Why a proposal cannot be built (yet): a stable code and the message shown.</summary>
    public readonly struct LiftBlocker
    {
        public LiftBlocker(string code, string message)
        {
            Code = code;
            Message = message;
        }

        public string Code { get; }
        public string Message { get; }
        public override string ToString() => Code + ": " + Message;
    }

    /// <summary>
    /// Step 4.9: picks the one reason to show when a lift cannot be built. Reasons are ranked by what the
    /// player has to fix first — place both terminals; then the terminals themselves (off the map, at the
    /// edge, on the same spot); then the line between them (reversed, too close, overlapping); then what
    /// they sit on (protected land, reservations, buildings, trails, other lifts); then the stations'
    /// anchors; then the towers; then the price. Within a rank the report's own order decides (lower
    /// terminal before upper, line before towers).
    /// </summary>
    public static class LiftBuildCheck
    {
        public static int Rank(string code)
        {
            switch (code)
            {
                case "place-lower":
                case "place-upper": return 0;
                case "off-map":
                case "edge":
                case "same-spot": return 1;
                case "reversed":
                case "too-close":
                case "overlap": return 2;
                case "protected":
                case "reserved":
                case "lodge":
                case "lot":
                case "blocks-corridor":
                case "trail":
                case "lift":
                case "lift-line": return 3;
                case "anchor-off-map": return 4;
                case "towers-fail": return 5;
                case "funds": return 7;
                default: return 6;
            }
        }

        /// <summary>The first reason the proposal cannot be built, or null when it can.</summary>
        public static LiftBlocker? FirstBlocker(bool lowerPlaced, bool upperPlaced, LiftPlacementReport report, LiftQuote? quote, Funds funds)
        {
            if (!lowerPlaced) return new LiftBlocker("place-lower", T("place the lower terminal"));
            if (!upperPlaced) return new LiftBlocker("place-upper", T("place the upper terminal"));
            if (report == null) return new LiftBlocker("no-terrain", T("no terrain"));
            LiftIssue? best = null;
            int bestRank = int.MaxValue;
            foreach (var issue in report.Issues)
            {
                if (issue.Severity != LiftIssueSeverity.Error) continue;
                int r = Rank(issue.Code);
                if (r < bestRank) { best = issue; bestRank = r; }
            }

            if (best.HasValue) return new LiftBlocker(best.Value.Code, best.Value.Message);
            if (!quote.HasValue) return new LiftBlocker("no-cable", T("the line has no cable loop yet"));
            if (funds != null && !funds.CanAfford(quote.Value.Total))
                return new LiftBlocker("funds", T("needs {0}, have {1}", Funds.Format(quote.Value.Total), Funds.Format(funds.Balance)));
            return null;
        }
    }
}

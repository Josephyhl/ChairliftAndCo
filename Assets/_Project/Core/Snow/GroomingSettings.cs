using System;

namespace ChairliftCo.Core.Snow
{
    /// <summary>One kind of snowcat (Step 10.7).</summary>
    public sealed class SnowcatKind
    {
        public SnowcatKind(string name, long dollars, double squareMetersPerNight, long nightDollars)
        {
            Name = name;
            Dollars = dollars;
            SquareMetersPerNight = squareMetersPerNight;
            NightDollars = nightDollars;
        }

        public string Name { get; set; }
        public long Dollars { get; set; }

        /// <summary>What it grooms in a night; its ways between the trails come on top.</summary>
        public double SquareMetersPerNight { get; set; }

        /// <summary>Fuel, driver and service of a night it goes out; nothing on a night it stays in.</summary>
        public long NightDollars { get; set; }
    }

    /// <summary>What snowcats do and cost (Step 10.7). Gameplay defaults, every one of them here.</summary>
    public sealed class GroomingSettings
    {
        /// <summary>By <see cref="GroomerKind"/>.</summary>
        public SnowcatKind[] Kinds { get; set; } =
        {
            new SnowcatKind("Used", 40_000, 60_000, 300), new SnowcatKind("Standard", 100_000, 120_000, 500), new SnowcatKind("Advanced", 200_000, 200_000, 750),
        };

        /// <summary>What a resort is taken over with.</summary>
        public GroomerKind[] FleetAtStart { get; set; } = { GroomerKind.Used };

        public SnowcatKind Of(GroomerKind kind) => Kinds[(int)kind];

        /// <summary>The fleet drives out at this hour of the evening and has done its work so many hours later.</summary>
        public int StartsAtHour { get; set; } = 19;

        public double HoursANight { get; set; } = 10.0;

        /// <summary>With less snow a snowcat would tear the ground up: the stretch is left out.</summary>
        public double LeastSnowCm { get; set; } = 8.0;

        /// <summary>An automatic trail is due when those who ski it would like it better by this much, groomed (0–1).</summary>
        public double AutomaticFrom { get; set; } = 0.06;

        /// <summary>Width of one pass, and the pace between the trails.</summary>
        public double PassMeters { get; set; } = 5.5;

        public double DrivesMetersPerSecond { get; set; } = 4.0;

        /// <summary>The most snowcats the garage takes.</summary>
        public int MostSnowcats { get; set; } = 8;

        public void Validate()
        {
            if (Kinds == null || Kinds.Length != 3) throw new ArgumentException("Each of the three kinds of snowcats is needed.");
            foreach (var kind in Kinds)
                if (kind == null || kind.Dollars < 0 || !(kind.SquareMetersPerNight > 0.0) || kind.NightDollars < 0) throw new ArgumentException("Each snowcat needs a price, a night's work and a night's cost that are not negative.");
            if (FleetAtStart == null || FleetAtStart.Length > MostSnowcats) throw new ArgumentException("The snowcats at the start need a place in the garage.");
            if (StartsAtHour < 12 || StartsAtHour > 23 || !(HoursANight > 0.0 && HoursANight + StartsAtHour <= 32.0)) throw new ArgumentException("Snowcats drive out in the evening and are back before the resort opens.");
            if (!(LeastSnowCm > 0.0) || !(AutomaticFrom >= 0.0) || !(PassMeters > 0.0) || !(DrivesMetersPerSecond > 0.0) || MostSnowcats < 1) throw new ArgumentException("What a snowcat needs and does must be positive.");
        }
    }
}

using System;
using ChairliftCo.Core.Trails;

namespace ChairliftCo.Core.Snow
{
    /// <summary>How much snow a trail of one difficulty needs, centimeters at its thinnest stretch (Step 10.9).</summary>
    public readonly struct SnowNeed
    {
        public SnowNeed(double minimumCm, double fairCm, double goodCm)
        {
            MinimumCm = minimumCm;
            FairCm = fairCm;
            GoodCm = goodCm;
        }

        /// <summary>Below it the trail has to stay closed.</summary>
        public double MinimumCm { get; }

        /// <summary>Below it the cover is thin and guests mind a lot.</summary>
        public double FairCm { get; }

        /// <summary>From here on nobody minds.</summary>
        public double GoodCm { get; }
    }

    /// <summary>
    /// How snow falls, settles, melts, freezes and wears (M10). Gameplay defaults, every one of them here; the simulation runs in steps of an hour.
    /// Snow is counted in centimeters and weighed in millimeters of water, so nothing is lost but what melts or is skied off.
    /// </summary>
    public sealed class SnowSettings
    {
        /// <summary>About how long a stretch of trail with a snow of its own is.</summary>
        public double SegmentMeters { get; set; } = 50.0;

        /// <summary>It gets colder by this with every meter above the base.</summary>
        public double CoolingPerMeter { get; set; } = 0.0065;

        /// <summary>And more snow falls: 0.001 is a tenth more every 100 m.</summary>
        public double SnowfallPerMeter { get; set; } = 0.001;

        /// <summary>Rain comes down as snow where it is this cold or colder, and so much of it.</summary>
        public double RainFreezesC { get; set; } = 0.0;

        public double SnowCmPerRainMm { get; set; } = 0.8;

        /// <summary>Millimeters of water in a centimeter of fresh, settled and machine-made snow.</summary>
        public double LooseMmPerCm { get; set; } = 1.0;

        public double SettledMmPerCm { get; set; } = 2.2;
        public double MadeMmPerCm { get; set; } = 4.5;

        /// <summary>The share of loose snow that settles in an hour of frost; warmth and wet speed it up.</summary>
        public double SettlesPerHour { get; set; } = 0.02;

        /// <summary>Millimeters of water that melt in an hour for each degree above freezing.</summary>
        public double MeltMmPerDegreeHour { get; set; } = 0.12;

        /// <summary>And in an hour of full sun on level ground; more on slopes to the south, less on those to the north.</summary>
        public double SunMeltMmPerHour { get; set; } = 0.6;

        /// <summary>And for each millimeter of rain.</summary>
        public double MeltMmPerRainMm { get; set; } = 0.15;

        /// <summary>Machine-made snow is dense and melts at this share of the pace.</summary>
        public double MadeMeltShare { get; set; } = 0.8;

        /// <summary>So much melt or rain soaks the surface through, millimeters.</summary>
        public double SoakedMm { get; set; } = 3.0;

        /// <summary>The share of the wet that drains in an hour, and that turns to ice in an hour for each degree of frost.</summary>
        public double DrainsPerHour { get; set; } = 0.06;

        public double FreezesPerDegreeHour { get; set; } = 0.08;

        /// <summary>How much of a soaked surface becomes ice.</summary>
        public double IceFromWet { get; set; } = 0.7;

        /// <summary>So much fresh snow hides the marks of the snowcat, and so much hides ice and fills the bumps, centimeters.</summary>
        public double HidesCorduroyCm { get; set; } = 6.0;

        public double HidesIceCm { get; set; } = 12.0;
        public double FillsBumpsCm { get; set; } = 40.0;

        /// <summary>A trail this wide wears as given here; a narrower one faster.</summary>
        public double UsualWidthMeters { get; set; } = 24.0;

        /// <summary>Snow one run takes with it, and the runs after which most of the loose snow is packed, the corduroy is gone, and bumps are full grown on a steep slope.</summary>
        public double WornCmPerRun { get; set; } = 0.0006;

        public double RunsToPack { get; set; } = 220.0;
        public double RunsToEraseCorduroy { get; set; } = 900.0;
        public double RunsToMoguls { get; set; } = 2600.0;

        /// <summary>No bumps form on slopes gentler than this; on slopes this steep they grow at full pace, degrees.</summary>
        public double MogulsFromDegrees { get; set; } = 6.0;

        public double MogulsFullDegrees { get; set; } = 18.0;

        /// <summary>From here on a surface is called powder (loose centimeters), and slush, icy, moguls and groomed (0–1).</summary>
        public double PowderCm { get; set; } = 7.0;

        public double SlushWet { get; set; } = 0.5;
        public double IcyIce { get; set; } = 0.45;
        public double MogulBumps { get; set; } = 0.55;
        public double GroomedCorduroy { get; set; } = 0.35;

        /// <summary>Natural ground is white from this much snow on.</summary>
        public double CoversGroundCm { get; set; } = 10.0;

        /// <summary>By <see cref="DifficultyLevel"/>: green, blue, black, double black.</summary>
        public SnowNeed[] Needs { get; set; } = { new SnowNeed(10, 20, 30), new SnowNeed(15, 25, 35), new SnowNeed(20, 30, 40), new SnowNeed(25, 35, 45) };

        public SnowNeed NeedOf(DifficultyLevel level) => Needs[Math.Clamp((int)level, 0, Needs.Length - 1)];

        public void Validate()
        {
            if (!(SegmentMeters >= 10.0 && SegmentMeters <= 200.0)) throw new ArgumentException("A stretch of trail is 10–200 m long.");
            foreach (double positive in new[] { LooseMmPerCm, SettledMmPerCm, MadeMmPerCm, SoakedMm, HidesCorduroyCm, HidesIceCm, FillsBumpsCm, UsualWidthMeters, RunsToPack, RunsToEraseCorduroy, RunsToMoguls, CoversGroundCm })
                if (!(positive > 0.0)) throw new ArgumentException("Densities, depths and numbers of runs of the snow must be positive.");
            if (SettledMmPerCm < LooseMmPerCm) throw new ArgumentException("Snow does not get lighter as it settles.");
            foreach (double least in new[] { CoolingPerMeter, SnowfallPerMeter, SnowCmPerRainMm, MeltMmPerDegreeHour, SunMeltMmPerHour, MeltMmPerRainMm, WornCmPerRun })
                if (!(least >= 0.0)) throw new ArgumentException("Rates of the snow must not be negative.");
            foreach (double share in new[] { SettlesPerHour, MadeMeltShare, DrainsPerHour, FreezesPerDegreeHour, IceFromWet })
                if (!(share >= 0.0 && share <= 1.0)) throw new ArgumentException("Shares of the snow are between 0 and 1.");
            if (!(MogulsFullDegrees > MogulsFromDegrees)) throw new ArgumentException("Bumps grow faster on steeper slopes.");
            if (Needs == null || Needs.Length != 4) throw new ArgumentException("Each of the four difficulties needs its depths.");
            foreach (var need in Needs)
                if (!(need.MinimumCm >= 0.0 && need.FairCm >= need.MinimumCm && need.GoodCm >= need.FairCm)) throw new ArgumentException("The depths a trail needs rise from the minimum to fair to good.");
        }
    }
}

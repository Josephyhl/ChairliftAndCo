using System;

namespace ChairliftCo.Core.Snow
{
    /// <summary>One generation of snow guns (Step 10.5).</summary>
    public sealed class SnowGunLevel
    {
        public SnowGunLevel(long dollarsPer100Meters, double output, double unitCost)
        {
            DollarsPer100Meters = dollarsPer100Meters;
            Output = output;
            UnitCost = unitCost;
        }

        /// <summary>To equip 100 m of trail with it from nothing. A stretch that has guns already pays the difference.</summary>
        public long DollarsPer100Meters { get; set; }

        /// <summary>Snow an hour, against the first level.</summary>
        public double Output { get; set; }

        /// <summary>What a cubic meter of snow costs, against the first level.</summary>
        public double UnitCost { get; set; }
    }

    /// <summary>One size of the reservoir (Step 10.6).</summary>
    public sealed class ReservoirSize
    {
        public ReservoirSize(string name, double cubicMeters, double refillPerDay, long upgradeDollars)
        {
            Name = name;
            CubicMeters = cubicMeters;
            RefillPerDay = refillPerDay;
            UpgradeDollars = upgradeDollars;
        }

        public string Name { get; set; }
        public double CubicMeters { get; set; }

        /// <summary>What streams bring in a day, evenly through its hours.</summary>
        public double RefillPerDay { get; set; }

        /// <summary>Paid once to enlarge the reservoir from the size before; 0 for the first, which is inherited.</summary>
        public long UpgradeDollars { get; set; }
    }

    /// <summary>What snow guns and the reservoir do and cost (Steps 10.5 and 10.6). Gameplay defaults, every one of them here.</summary>
    public sealed class SnowmakingSettings
    {
        /// <summary>By level, from 1.</summary>
        public SnowGunLevel[] Levels { get; set; } = { new SnowGunLevel(5_000, 1.0, 1.0), new SnowGunLevel(9_000, 1.6, 0.85), new SnowGunLevel(15_000, 2.3, 0.7) };

        public SnowGunLevel At(int level) => Levels[level - 1];

        /// <summary>Snow the first level makes in an hour of full cold on 100 m of trail, cubic meters.</summary>
        public double CubicMetersPerHour { get; set; } = 10.0;

        /// <summary>The share of it on a day that freezes and thaws; on one that never freezes there is none.</summary>
        public double MarginalOutput { get; set; } = 0.7;

        /// <summary>What a cubic meter of snow from the first level costs, cents.</summary>
        public double ElectricityCents { get; set; } = 34.0;

        public double WaterCents { get; set; } = 8.0;
        public double MaintenanceCents { get; set; } = 10.0;
        public double LabourCents { get; set; } = 18.0;
        public double CentsPerCubicMeter => ElectricityCents + WaterCents + MaintenanceCents + LabourCents;

        /// <summary>The depth each <see cref="SnowTarget"/> stops at, centimeters; the player's own for the last.</summary>
        public double MaintenanceCm { get; set; } = 30.0;

        public double StandardCm { get; set; } = 50.0;
        public double MaximumCm { get; set; } = 80.0;
        public double DeepestCustomCm { get; set; } = 120.0;

        /// <summary>What guns do on a trail nobody has decided about yet, those taken over with the resort as well: nothing. None runs, and costs, unasked (D127).</summary>
        public SnowTarget AtFirst { get; set; } = SnowTarget.Off;

        public double TargetCm(TrailCare care) => care.Target switch
        {
            SnowTarget.Off => 0.0,
            SnowTarget.Maintenance => MaintenanceCm,
            SnowTarget.Standard => StandardCm,
            SnowTarget.Maximum => MaximumCm,
            _ => Math.Clamp(care.CustomCm, 0.0, DeepestCustomCm),
        };

        /// <summary>What a new game spends at most from one evening to the next.</summary>
        public long DailyLimitDollars { get; set; } = 1_500;

        /// <summary>A trail with priority has the water and the money for so many hours of its guns set aside before others get any.</summary>
        public double HoldsHours { get; set; } = 12.0;

        /// <summary>By size, small to large.</summary>
        public ReservoirSize[] Reservoirs { get; set; } =
        {
            new ReservoirSize("Small", 1_000, 300, 0), new ReservoirSize("Medium", 3_000, 800, 60_000), new ReservoirSize("Large", 8_000, 2_000, 150_000),
        };

        /// <summary>How full it is when a winter begins, 0–1.</summary>
        public double FullAtStart { get; set; } = 1.0;

        public void Validate()
        {
            if (Levels == null || Levels.Length == 0) throw new ArgumentException("Snow guns need at least one level.");
            foreach (var level in Levels)
                if (level == null || level.DollarsPer100Meters < 0 || !(level.Output > 0.0) || !(level.UnitCost >= 0.0)) throw new ArgumentException("Each level of snow guns needs a price, an output and a unit cost.");
            for (int i = 1; i < Levels.Length; i++) if (Levels[i].DollarsPer100Meters < Levels[i - 1].DollarsPer100Meters) throw new ArgumentException("Better snow guns do not cost less.");
            if (!(CubicMetersPerHour > 0.0)) throw new ArgumentException("Snow guns must make snow.");
            if (!(MarginalOutput >= 0.0 && MarginalOutput <= 1.0) || !(FullAtStart >= 0.0 && FullAtStart <= 1.0)) throw new ArgumentException("Shares of snowmaking are between 0 and 1.");
            foreach (double cents in new[] { ElectricityCents, WaterCents, MaintenanceCents, LabourCents }) if (!(cents >= 0.0)) throw new ArgumentException("Snowmaking must not cost less than nothing.");
            if (!(MaintenanceCm > 0.0 && StandardCm >= MaintenanceCm && MaximumCm >= StandardCm && DeepestCustomCm >= MaximumCm)) throw new ArgumentException("The target depths rise from maintenance to standard to maximum.");
            if (DailyLimitDollars < 0 || !(HoldsHours >= 0.0)) throw new ArgumentException("The daily limit and what is set aside must not be negative.");
            if (Reservoirs == null || Reservoirs.Length == 0) throw new ArgumentException("A reservoir is needed.");
            foreach (var size in Reservoirs)
                if (size == null || !(size.CubicMeters > 0.0) || !(size.RefillPerDay >= 0.0) || size.UpgradeDollars < 0) throw new ArgumentException("Each reservoir needs a size, a refill and a price that are not negative.");
        }
    }
}

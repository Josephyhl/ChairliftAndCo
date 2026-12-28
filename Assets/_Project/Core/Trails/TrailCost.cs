using System;

namespace ChairliftCo.Core.Trails
{
    /// <summary>Trail prices (proposed, editable defaults in whole dollars).</summary>
    public sealed class TrailCostSettings
    {
        /// <summary>Fixed cost of any trail: survey, signs, boundary rope.</summary>
        public double BaseDollars { get; set; } = 1_000.0;

        /// <summary>Grading per square meter of surface (surface length × width).</summary>
        public double GradingPerSquareMeter { get; set; } = 0.60;

        /// <summary>Felling and hauling one tree.</summary>
        public double ClearingPerTree { get; set; } = 40.0;

        /// <summary>Daily upkeep per square meter (grooming, snow fences) once built.</summary>
        public double MaintenancePerSquareMeterPerDay { get; set; } = 0.02;

        public void Validate()
        {
            foreach (double v in new[] { BaseDollars, GradingPerSquareMeter, ClearingPerTree, MaintenancePerSquareMeterPerDay })
                if (!(v >= 0.0) || double.IsInfinity(v)) throw new ArgumentException("Trail costs must be finite and not negative.");
        }
    }

    /// <summary>What a trail costs to build and to keep, in whole dollars.</summary>
    public readonly struct TrailQuote
    {
        public TrailQuote(long baseCost, long grading, long clearing, long dailyMaintenance, double areaSquareMeters, int trees)
        {
            BaseCost = baseCost;
            Grading = grading;
            Clearing = clearing;
            DailyMaintenance = dailyMaintenance;
            AreaSquareMeters = areaSquareMeters;
            Trees = trees;
        }

        public long BaseCost { get; }
        public long Grading { get; }
        public long Clearing { get; }
        public long Total => BaseCost + Grading + Clearing;
        public long DailyMaintenance { get; }
        public double AreaSquareMeters { get; }
        public int Trees { get; }
    }

    public static class TrailCost
    {
        /// <summary>Quotes a trail of a surface length and width that clears <paramref name="trees"/> trees.</summary>
        public static TrailQuote Quote(double surfaceLengthMeters, double widthMeters, int trees, TrailCostSettings settings = null)
        {
            settings ??= new TrailCostSettings();
            if (!(surfaceLengthMeters >= 0.0)) surfaceLengthMeters = 0.0;
            if (!(widthMeters >= 0.0)) widthMeters = 0.0;
            if (trees < 0) throw new ArgumentOutOfRangeException(nameof(trees), trees, "Cannot be negative.");
            double area = surfaceLengthMeters * widthMeters;
            return new TrailQuote(
                Dollars(settings.BaseDollars),
                Dollars(area * settings.GradingPerSquareMeter),
                Dollars(trees * settings.ClearingPerTree),
                Dollars(area * settings.MaintenancePerSquareMeterPerDay),
                area, trees);
        }

        static long Dollars(double value) => (long)Math.Round(Math.Max(0.0, value), MidpointRounding.AwayFromZero);
    }
}

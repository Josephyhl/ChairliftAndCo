using System;
using ChairliftCo.Core.Spatial;

namespace ChairliftCo.Core.Lifts
{
    /// <summary>
    /// The straight line between a proposed lift's terminal centers (Step 4.1) and its preliminary
    /// metrics. Later steps sample the terrain profile, place towers and lay the cable along it; the
    /// straight-line (inclined) distance is not the cable length.
    /// </summary>
    public readonly struct LiftAlignment
    {
        LiftAlignment(MapPoint lower, double lowerElevation, MapPoint upper, double upperElevation)
        {
            Lower = lower;
            Upper = upper;
            LowerElevationMeters = lowerElevation;
            UpperElevationMeters = upperElevation;
            double de = upper.East - lower.East, dn = upper.North - lower.North;
            HorizontalMeters = Math.Sqrt(de * de + dn * dn);
            RiseMeters = upperElevation - lowerElevation;
            InclinedMeters = Math.Sqrt(HorizontalMeters * HorizontalMeters + RiseMeters * RiseMeters);
            InclinationDegrees = HorizontalMeters > 0.0 || RiseMeters != 0.0 ? Math.Atan2(RiseMeters, HorizontalMeters) * 180.0 / Math.PI : 0.0;
            if (HorizontalMeters > 0.0)
            {
                DirectionEast = de / HorizontalMeters;
                DirectionNorth = dn / HorizontalMeters;
            }
            else
            {
                DirectionEast = 0.0; // degenerate: point the terminals north, like the starter lift
                DirectionNorth = 1.0;
            }
        }

        public MapPoint Lower { get; }
        public MapPoint Upper { get; }
        public double LowerElevationMeters { get; }
        public double UpperElevationMeters { get; }

        /// <summary>sqrt(dEast² + dNorth²).</summary>
        public double HorizontalMeters { get; }

        /// <summary>Upper elevation − lower elevation (negative when reversed).</summary>
        public double RiseMeters { get; }

        /// <summary>sqrt(horizontal² + rise²): preliminary, not the cable length.</summary>
        public double InclinedMeters { get; }

        /// <summary>atan2(rise, horizontal) in degrees; 0 for identical points.</summary>
        public double InclinationDegrees { get; }

        /// <summary>Unit horizontal direction from lower to upper (north when the points coincide).</summary>
        public double DirectionEast { get; }
        public double DirectionNorth { get; }

        public bool IsDegenerate => HorizontalMeters <= 0.0;

        /// <summary>Compass bearing of the line from lower to upper, degrees clockwise from north.</summary>
        public double BearingDegrees
        {
            get
            {
                double b = Math.Atan2(DirectionEast, DirectionNorth) * 180.0 / Math.PI;
                return b < 0.0 ? b + 360.0 : b;
            }
        }

        /// <summary>The point a fraction <paramref name="t"/> (0 lower … 1 upper) along the line.</summary>
        public MapPoint PointAt(double t) => new MapPoint(Lower.East + (Upper.East - Lower.East) * t, Lower.North + (Upper.North - Lower.North) * t);

        public static LiftAlignment Between(MapPoint lower, double lowerElevationMeters, MapPoint upper, double upperElevationMeters)
        {
            if (double.IsNaN(lowerElevationMeters) || double.IsInfinity(lowerElevationMeters)) throw new ArgumentOutOfRangeException(nameof(lowerElevationMeters));
            if (double.IsNaN(upperElevationMeters) || double.IsInfinity(upperElevationMeters)) throw new ArgumentOutOfRangeException(nameof(upperElevationMeters));
            return new LiftAlignment(lower, lowerElevationMeters, upper, upperElevationMeters);
        }
    }
}

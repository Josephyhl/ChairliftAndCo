using ChairliftCo.Core.Spatial;

namespace ChairliftCo.Core.Lifts
{
    /// <summary>
    /// Which built lift station a point is at (M4 gate): trails start at a lift's top station, where riders
    /// unload, and end at a lift's bottom station, where they board. A point counts when it lies within
    /// <see cref="ReachMeters"/> of the terminal's footprint; the nearest such terminal wins.
    /// </summary>
    public static class LiftStationReach
    {
        /// <summary>How far from a terminal's footprint a trail end may be and still reach its station, meters.</summary>
        public const double ReachMeters = 15.0;

        /// <summary>The lift whose top (<paramref name="upper"/>) or bottom station is nearest the point within reach, or null.</summary>
        public static BuiltLift Find(LiftNetwork lifts, MapPoint point, bool upper, double reachMeters = ReachMeters)
        {
            if (lifts == null) return null;
            BuiltLift best = null;
            double bestDistance = double.MaxValue;
            foreach (var lift in lifts.Lifts)
            {
                double d = (upper ? lift.Upper : lift.Lower).DistanceTo(point);
                if (d > reachMeters || d >= bestDistance) continue;
                best = lift;
                bestDistance = d;
            }

            return best;
        }

        /// <summary>"Lift 1 top station", "Lift 1 bottom station".</summary>
        public static string StationName(BuiltLift lift, bool upper) => lift.Name + (upper ? " top station" : " bottom station");
    }
}

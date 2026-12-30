using ChairliftCo.Core.Spatial;
using ChairliftCo.Core.Trails;

namespace ChairliftCo.Core.Lifts
{
    /// <summary>
    /// Which built lift station a point is at (M4 gate): trails start at a lift's top station, where riders
    /// unload, and end at a lift's bottom station, where they board. A point counts when it lies within
    /// <see cref="ReachMeters"/> of the terminal's footprint; the nearest such terminal wins. It makes no difference which of the two
    /// was built first (D121).
    /// </summary>
    public static class LiftStationReach
    {
        /// <summary>How far from a terminal's footprint a trail end may be and still reach its station, meters.</summary>
        public const double ReachMeters = 40.0;

        /// <summary>Packed snow around a station: a trail that comes this near to the footprint has arrived, meters.</summary>
        public const double ApronMeters = 6.0;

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

        /// <summary>
        /// The station a trail end at <paramref name="point"/> joins, or null when none is near: a start joins the top station, else the bottom one
        /// (a connector, Step 6.5a); an end joins the bottom station, else the top one, where other runs go on.
        /// </summary>
        public static TrailEnd? EndAt(LiftNetwork lifts, MapPoint point, bool start, MapPoint end)
        {
            bool upper = start;
            var lift = Find(lifts, point, upper);
            if (lift == null) lift = Find(lifts, point, upper = !upper);
            return lift != null ? TrailEnd.AtLift(lift.Id, upper, StationName(lift, upper), end) : (TrailEnd?)null;
        }

        /// <summary>"Lift 1 top station", "Lift 1 bottom station".</summary>
        public static string StationName(BuiltLift lift, bool upper) => lift.Name + (upper ? " top station" : " bottom station");
    }
}

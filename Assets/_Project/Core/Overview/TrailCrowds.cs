using System;
using System.Collections.Generic;
using ChairliftCo.Core.Spatial;
using ChairliftCo.Core.Trails;

namespace ChairliftCo.Core.Overview
{
    public enum CrowdLevel
    {
        Empty,
        Quiet,
        Busy,
        Crowded,
    }

    /// <summary>
    /// How full the trails are (Step 11.6, D96): guests by the hectare (10,000 m²) of a trail's own snow, so that ten guests on a
    /// boulevard and ten on a path between the trees do not count the same.
    /// </summary>
    public static class TrailCrowds
    {
        /// <summary>From here on guests have to look out for each other, and from here on they get in each other's way.</summary>
        public const double BusyPerHectare = 12.0, CrowdedPerHectare = 30.0;

        public static double Hectares(BuiltTrail trail) => Hectares(trail.Profile.SurfaceLengthMeters, trail.WidthMeters);

        public static double Hectares(double lengthMeters, double widthMeters) => lengthMeters * widthMeters / 10000.0;

        public static double PerHectare(int guests, double hectares) => guests <= 0 ? 0.0 : guests / Math.Max(1e-3, hectares);

        /// <summary>A single guest never crowds a trail, however short it is.</summary>
        public static CrowdLevel Level(int guests, double hectares)
        {
            if (guests <= 0) return CrowdLevel.Empty;
            double dense = PerHectare(guests, hectares);
            return guests < 2 || dense < BusyPerHectare ? CrowdLevel.Quiet : guests < 4 || dense < CrowdedPerHectare ? CrowdLevel.Busy : CrowdLevel.Crowded;
        }

        /// <summary>Counts skiers by the trail they are on, by its id; those between trails count nowhere.</summary>
        public static Dictionary<int, int> Count(TrailNetwork trails, IEnumerable<MapPoint> skiers)
        {
            var counts = new Dictionary<int, int>();
            if (trails == null || skiers == null) return counts;
            foreach (var at in skiers)
            {
                var trail = trails.FindAt(at);
                if (trail == null) continue;
                counts.TryGetValue(trail.Id, out int n);
                counts[trail.Id] = n + 1;
            }

            return counts;
        }
    }
}

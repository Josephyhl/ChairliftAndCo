using System;
using System.Globalization;
using ChairliftCo.Core.Spatial;
using ChairliftCo.Core.Terrain;

namespace ChairliftCo.Core.Buildings
{
    /// <summary>
    /// How guests would reach a facility's entrance (Step 7.1), for the placement preview: the ground at the entrance and at
    /// the far end of its approach, the approach's grade, and the straight way to the access target (the base) — how far,
    /// how much higher or lower, and whether the entrance faces it. Nothing here rejects a placement; that is Step 7.2.
    /// </summary>
    public sealed class FacilityAccessReport
    {
        internal FacilityAccessReport(FacilityFootprint footprint, double entranceElevation, double approachElevation, string targetName, MapPoint? target, double targetElevation)
        {
            Footprint = footprint;
            EntranceElevationMeters = entranceElevation;
            ApproachElevationMeters = approachElevation;
            TargetName = targetName;
            Target = target;
            TargetElevationMeters = targetElevation;
        }

        public FacilityFootprint Footprint { get; }

        public MapPoint Entrance => Footprint.Entrance;
        public MapPoint ApproachPoint => Footprint.ApproachPoint;
        public double EntranceElevationMeters { get; }
        public double ApproachElevationMeters { get; }

        /// <summary>Rise over run from the entrance out to the far end of the approach (positive: the ground rises away from the door).</summary>
        public double ApproachGrade => (ApproachElevationMeters - EntranceElevationMeters) / Footprint.Spec.ApproachMeters;

        /// <summary>Where guests come from ("Base"); null when there is no target.</summary>
        public string TargetName { get; }

        public MapPoint? Target { get; }
        public double TargetElevationMeters { get; }
        public bool HasTarget => Target.HasValue;

        /// <summary>Straight-line meters from the far end of the approach to the target (0 without one).</summary>
        public double WalkMeters => Target.HasValue ? Distance(ApproachPoint, Target.Value) : 0.0;

        /// <summary>How much higher the target is than the entrance (negative: the target is lower).</summary>
        public double TargetRiseMeters => Target.HasValue ? TargetElevationMeters - EntranceElevationMeters : 0.0;

        /// <summary>The angle between the way the entrance faces and the way to the target, 0–180° (0 without one).</summary>
        public double FacingOffDegrees => Target.HasValue && Distance(Entrance, Target.Value) > 0.0
            ? FacilityFootprint.AngleBetween(Footprint.FacingDegrees, FacilityFootprint.Bearing(Entrance, Target.Value))
            : 0.0;

        /// <summary>Whether the entrance looks toward the target (within 90°), or there is no target.</summary>
        public bool FacesTarget => FacingOffDegrees <= 90.0;

        /// <summary>
        /// "entrance 427.4 m · approach 8 m at +1.2 % · Base 140 m away, 3.1 m lower · entrance faces it (12° off)", or
        /// "… · entrance faces away from it (164° off)", or without a target only the entrance and approach.
        /// </summary>
        public string Describe()
        {
            var c = CultureInfo.InvariantCulture;
            string line = string.Format(c, "entrance {0:0.0} m · approach {1:0} m at {2:+0.0;-0.0;0.0} %", EntranceElevationMeters, Footprint.Spec.ApproachMeters, 100.0 * ApproachGrade);
            if (!Target.HasValue) return line + " · no base to walk from";
            double rise = TargetRiseMeters;
            string level = Math.Abs(rise) < 0.5 ? "level" : string.Format(c, "{0:0.0} m {1}", Math.Abs(rise), rise > 0 ? "higher" : "lower");
            return line + string.Format(c, " · {0} {1:0} m away, {2} · entrance {3} ({4:0}° off)", TargetName, WalkMeters, level,
                FacesTarget ? "faces it" : "faces away from it", FacingOffDegrees);
        }

        static double Distance(MapPoint a, MapPoint b)
        {
            double de = b.East - a.East, dn = b.North - a.North;
            return Math.Sqrt(de * de + dn * dn);
        }
    }

    public static class FacilityAccess
    {
        public const string BaseName = "Base";

        /// <summary>
        /// The access report of <paramref name="footprint"/> on <paramref name="query"/>'s ground. Points off the map read the
        /// ground at the nearest map edge. <paramref name="target"/> is where guests come from (the base pad's center), if any.
        /// </summary>
        public static FacilityAccessReport For(FacilityFootprint footprint, TerrainQuery query, MapPoint? target, string targetName = BaseName)
        {
            if (query == null) throw new ArgumentNullException(nameof(query));
            var frame = query.Field.Frame;
            double entrance = query.HeightAt(Clamp(frame, footprint.Entrance));
            double approach = query.HeightAt(Clamp(frame, footprint.ApproachPoint));
            double targetElevation = target.HasValue ? query.HeightAt(Clamp(frame, target.Value)) : 0.0;
            return new FacilityAccessReport(footprint, entrance, approach, target.HasValue ? targetName ?? BaseName : null, target, targetElevation);
        }

        static MapPoint Clamp(MapFrame frame, MapPoint p) =>
            new MapPoint(Math.Max(0.0, Math.Min(frame.SizeMeters, p.East)), Math.Max(0.0, Math.Min(frame.SizeMeters, p.North)));
    }
}

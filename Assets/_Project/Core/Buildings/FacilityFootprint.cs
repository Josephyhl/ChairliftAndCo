using System;
using ChairliftCo.Core.Spatial;

namespace ChairliftCo.Core.Buildings
{
    /// <summary>
    /// A facility placed on the map (Step 7.1): its <see cref="FacilitySpec"/>, center and facing — the compass bearing its
    /// entrance looks along (0° north, 90° east). The body is the building or lot; the entrance sits in the middle of the
    /// front side; the approach is the clear strip in front of it (the entrance plus 1 m each side, the spec's approach deep).
    /// </summary>
    public readonly struct FacilityFootprint
    {
        /// <summary>One press of [ or ] turns the facility by this much.</summary>
        public const double RotationStepDegrees = 15.0;

        /// <summary>The approach is this much wider than the entrance on each side.</summary>
        public const double ApproachSideMeters = 1.0;

        static readonly string[] CompassPoints = { "N", "NE", "E", "SE", "S", "SW", "W", "NW" };

        public FacilityFootprint(FacilitySpec spec, MapPoint center, double facingDegrees)
        {
            if (spec == null) throw new ArgumentNullException(nameof(spec));
            if (double.IsNaN(facingDegrees) || double.IsInfinity(facingDegrees)) throw new ArgumentOutOfRangeException(nameof(facingDegrees), "The facing must be finite.");
            Spec = spec;
            Center = center;
            FacingDegrees = NormalizeDegrees(facingDegrees);
            double r = FacingDegrees * Math.PI / 180.0;
            FacingEast = Math.Sin(r);
            FacingNorth = Math.Cos(r);
        }

        public FacilitySpec Spec { get; }
        public MapPoint Center { get; }

        /// <summary>Compass bearing the entrance faces, in [0, 360).</summary>
        public double FacingDegrees { get; }

        /// <summary>Unit direction the entrance faces on the map.</summary>
        public double FacingEast { get; }
        public double FacingNorth { get; }

        public FacilityKind Kind => Spec.Kind;

        /// <summary>"S", "NE", … for the facing.</summary>
        public string FacingCompass => Compass(FacingDegrees);

        /// <summary>The building or lot: depth along the facing, width across it.</summary>
        public OrientedRect Body => new OrientedRect(Center, FacingEast, FacingNorth, Spec.DepthMeters, Spec.WidthMeters);

        /// <summary>Middle of the entrance, on the front side.</summary>
        public MapPoint Entrance => Body.FrontCenter;

        /// <summary>The entrance's ends on the front side: left (−1) and right (+1) looking out of the facility.</summary>
        public MapPoint EntranceEnd(int side) => Body.At(Spec.DepthMeters / 2, side * Spec.EntranceWidthMeters / 2);

        /// <summary>The clear strip in front of the entrance.</summary>
        public OrientedRect Approach => new OrientedRect(Body.At(Spec.DepthMeters / 2 + Spec.ApproachMeters / 2, 0.0), FacingEast, FacingNorth,
            Spec.ApproachMeters, Spec.EntranceWidthMeters + 2 * ApproachSideMeters);

        /// <summary>Where guests start their way in: the far end of the approach, straight out from the entrance.</summary>
        public MapPoint ApproachPoint => Body.At(Spec.DepthMeters / 2 + Spec.ApproachMeters, 0.0);

        public bool Contains(MapPoint p) => Body.Contains(p);

        /// <summary>Whether the body and the approach both lie on the map.</summary>
        public bool InsideMap(MapFrame frame) => Body.InsideMap(frame) && Approach.InsideMap(frame);

        /// <summary>The same facility turned by <paramref name="steps"/> rotation steps (positive clockwise).</summary>
        public FacilityFootprint Rotated(int steps) => new FacilityFootprint(Spec, Center, FacingDegrees + steps * RotationStepDegrees);

        public FacilityFootprint MovedTo(MapPoint center) => new FacilityFootprint(Spec, center, FacingDegrees);

        /// <summary>An angle in [0, 360).</summary>
        public static double NormalizeDegrees(double degrees)
        {
            double d = degrees % 360.0;
            if (d < 0.0) d += 360.0;
            return d >= 360.0 ? 0.0 : d;
        }

        /// <summary>The nearest of eight compass points.</summary>
        public static string Compass(double degrees) => CompassPoints[(int)Math.Round(NormalizeDegrees(degrees) / 45.0) % 8];

        /// <summary>The compass bearing from one map point to another (0 when they coincide).</summary>
        public static double Bearing(MapPoint from, MapPoint to)
        {
            double de = to.East - from.East, dn = to.North - from.North;
            if (de == 0.0 && dn == 0.0) return 0.0;
            return NormalizeDegrees(Math.Atan2(de, dn) * 180.0 / Math.PI);
        }

        /// <summary>The smaller angle between two bearings, 0–180°.</summary>
        public static double AngleBetween(double a, double b)
        {
            double d = Math.Abs(NormalizeDegrees(a) - NormalizeDegrees(b));
            return d > 180.0 ? 360.0 - d : d;
        }
    }
}

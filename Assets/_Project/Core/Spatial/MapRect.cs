using System;
using System.Globalization;

namespace ChairliftCo.Core.Spatial
{
    /// <summary>An axis-aligned rectangle in map space (meters east and north of the south-west corner).</summary>
    public readonly struct MapRect : IEquatable<MapRect>
    {
        public readonly double MinEast;
        public readonly double MinNorth;
        public readonly double MaxEast;
        public readonly double MaxNorth;

        public MapRect(double minEast, double minNorth, double maxEast, double maxNorth)
        {
            if (!(maxEast >= minEast) || !(maxNorth >= minNorth))
                throw new ArgumentException("Max corner must not lie west or south of the min corner.");
            MinEast = minEast;
            MinNorth = minNorth;
            MaxEast = maxEast;
            MaxNorth = maxNorth;
        }

        /// <summary>Rectangle of <paramref name="widthEast"/> × <paramref name="depthNorth"/> meters centered on <paramref name="center"/>.</summary>
        public static MapRect FromCenter(MapPoint center, double widthEast, double depthNorth) =>
            new MapRect(center.East - widthEast / 2.0, center.North - depthNorth / 2.0,
                center.East + widthEast / 2.0, center.North + depthNorth / 2.0);

        public double WidthEast => MaxEast - MinEast;
        public double DepthNorth => MaxNorth - MinNorth;
        public MapPoint Center => new MapPoint((MinEast + MaxEast) / 2.0, (MinNorth + MaxNorth) / 2.0);

        /// <summary>True when <paramref name="point"/> lies inside or on the edge.</summary>
        public bool Contains(MapPoint point) =>
            point.East >= MinEast && point.East <= MaxEast && point.North >= MinNorth && point.North <= MaxNorth;

        public bool Contains(MapRect other) =>
            other.MinEast >= MinEast && other.MaxEast <= MaxEast && other.MinNorth >= MinNorth && other.MaxNorth <= MaxNorth;

        /// <summary>True when the interiors overlap (touching edges do not count).</summary>
        public bool Overlaps(MapRect other) =>
            other.MinEast < MaxEast && other.MaxEast > MinEast && other.MinNorth < MaxNorth && other.MaxNorth > MinNorth;

        /// <summary>Grown by <paramref name="meters"/> on every side (negative shrinks).</summary>
        public MapRect Inflate(double meters) =>
            new MapRect(MinEast - meters, MinNorth - meters, MaxEast + meters, MaxNorth + meters);

        /// <summary>Horizontal distance from <paramref name="point"/> to the rectangle; 0 inside.</summary>
        public double DistanceTo(MapPoint point)
        {
            double dx = point.East < MinEast ? MinEast - point.East : point.East > MaxEast ? point.East - MaxEast : 0.0;
            double dy = point.North < MinNorth ? MinNorth - point.North : point.North > MaxNorth ? point.North - MaxNorth : 0.0;
            return Math.Sqrt(dx * dx + dy * dy);
        }

        public bool Equals(MapRect other) =>
            MinEast.Equals(other.MinEast) && MinNorth.Equals(other.MinNorth) && MaxEast.Equals(other.MaxEast) && MaxNorth.Equals(other.MaxNorth);

        public override bool Equals(object obj) => obj is MapRect other && Equals(other);
        public override int GetHashCode() => (MinEast, MinNorth, MaxEast, MaxNorth).GetHashCode();
        public static bool operator ==(MapRect a, MapRect b) => a.Equals(b);
        public static bool operator !=(MapRect a, MapRect b) => !a.Equals(b);

        public override string ToString() => string.Format(CultureInfo.InvariantCulture,
            "MapRect(east {0:0.##}–{1:0.##} m, north {2:0.##}–{3:0.##} m)", MinEast, MaxEast, MinNorth, MaxNorth);
    }
}

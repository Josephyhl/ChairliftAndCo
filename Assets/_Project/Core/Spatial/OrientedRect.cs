using System;

namespace ChairliftCo.Core.Spatial
{
    /// <summary>
    /// A rectangle on the map turned to any heading (Step 7.1): centered on a point, <see cref="LengthMeters"/> along a unit
    /// forward direction and <see cref="WidthMeters"/> across it. Touching edges never count as overlap.
    /// </summary>
    public readonly struct OrientedRect
    {
        public OrientedRect(MapPoint center, double forwardEast, double forwardNorth, double lengthMeters, double widthMeters)
        {
            double len = Math.Sqrt(forwardEast * forwardEast + forwardNorth * forwardNorth);
            if (!(len > 0.0)) throw new ArgumentException("The forward direction must not be zero.");
            if (!(lengthMeters > 0.0) || !(widthMeters > 0.0)) throw new ArgumentOutOfRangeException(nameof(lengthMeters), "Rectangle sizes must be positive.");
            Center = center;
            ForwardEast = forwardEast / len;
            ForwardNorth = forwardNorth / len;
            LengthMeters = lengthMeters;
            WidthMeters = widthMeters;
        }

        /// <summary>An axis-aligned map rectangle as an oriented one facing north.</summary>
        public static OrientedRect From(MapRect rect) => new OrientedRect(rect.Center, 0.0, 1.0, rect.DepthNorth, rect.WidthEast);

        public MapPoint Center { get; }

        /// <summary>Unit forward direction on the map.</summary>
        public double ForwardEast { get; }
        public double ForwardNorth { get; }

        /// <summary>Along the forward direction.</summary>
        public double LengthMeters { get; }

        /// <summary>Across the forward direction.</summary>
        public double WidthMeters { get; }

        /// <summary>The point <paramref name="along"/> meters forward and <paramref name="across"/> meters to the right of the center.</summary>
        public MapPoint At(double along, double across) =>
            // Right of forward (e, n) is (n, −e).
            new MapPoint(Center.East + ForwardEast * along + ForwardNorth * across, Center.North + ForwardNorth * along - ForwardEast * across);

        /// <summary>Corner <paramref name="index"/> 0–3, counter-clockwise from above: back-right, front-right, front-left, back-left.</summary>
        public MapPoint Corner(int index)
        {
            double a = index == 0 || index == 3 ? -0.5 : 0.5;
            double c = index == 0 || index == 1 ? 0.5 : -0.5;
            return At(a * LengthMeters, c * WidthMeters);
        }

        public MapPoint[] Corners() => new[] { Corner(0), Corner(1), Corner(2), Corner(3) };

        /// <summary>Middle of the front edge.</summary>
        public MapPoint FrontCenter => At(LengthMeters / 2, 0.0);

        /// <summary>Middle of the back edge.</summary>
        public MapPoint BackCenter => At(-LengthMeters / 2, 0.0);

        public bool Contains(MapPoint p, double marginMeters = 0.0)
        {
            Local(p, out double along, out double across);
            return Math.Abs(along) <= LengthMeters / 2 + marginMeters && Math.Abs(across) <= WidthMeters / 2 + marginMeters;
        }

        /// <summary>Distance from a point to the rectangle (0 inside).</summary>
        public double DistanceTo(MapPoint p)
        {
            Local(p, out double along, out double across);
            double a = Math.Max(0.0, Math.Abs(along) - LengthMeters / 2);
            double c = Math.Max(0.0, Math.Abs(across) - WidthMeters / 2);
            return Math.Sqrt(a * a + c * c);
        }

        public bool InsideMap(MapFrame frame)
        {
            for (int i = 0; i < 4; i++)
                if (!frame.Contains(Corner(i)))
                    return false;
            return true;
        }

        /// <summary>Whether two rectangles overlap (separating axes; touching edges do not count).</summary>
        public bool Overlaps(OrientedRect other) => !Separated(this, other) && !Separated(other, this);

        public bool Overlaps(MapRect rect) => Overlaps(From(rect));

        void Local(MapPoint p, out double along, out double across)
        {
            double de = p.East - Center.East, dn = p.North - Center.North;
            along = de * ForwardEast + dn * ForwardNorth;
            across = de * ForwardNorth - dn * ForwardEast;
        }

        static bool Separated(OrientedRect a, OrientedRect b)
        {
            for (int axis = 0; axis < 2; axis++)
            {
                double ae = axis == 0 ? a.ForwardEast : a.ForwardNorth;
                double an = axis == 0 ? a.ForwardNorth : -a.ForwardEast;
                double minA = double.MaxValue, maxA = double.MinValue, minB = double.MaxValue, maxB = double.MinValue;
                for (int i = 0; i < 4; i++)
                {
                    var p = a.Corner(i);
                    double v = p.East * ae + p.North * an;
                    minA = Math.Min(minA, v);
                    maxA = Math.Max(maxA, v);
                    var q = b.Corner(i);
                    double w = q.East * ae + q.North * an;
                    minB = Math.Min(minB, w);
                    maxB = Math.Max(maxB, w);
                }

                if (maxA <= minB + 1e-9 || maxB <= minA + 1e-9) return true;
            }

            return false;
        }
    }
}

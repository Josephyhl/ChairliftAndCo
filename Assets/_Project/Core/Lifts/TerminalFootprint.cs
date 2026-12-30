using System;
using ChairliftCo.Core.Spatial;

namespace ChairliftCo.Core.Lifts
{
    /// <summary>Which end of a lift a terminal is.</summary>
    public enum TerminalEnd
    {
        Lower,
        Upper,
    }

    /// <summary>
    /// A terminal's rectangular footprint on the map (Step 4.1): centered on the terminal point, its
    /// length along the lift direction and its width across it.
    /// </summary>
    public readonly struct TerminalFootprint
    {
        public TerminalFootprint(MapPoint center, double directionEast, double directionNorth, double widthMeters, double lengthMeters)
        {
            double len = Math.Sqrt(directionEast * directionEast + directionNorth * directionNorth);
            if (!(len > 0.0)) throw new ArgumentException("The lift direction must not be zero.");
            if (!(widthMeters > 0.0) || !(lengthMeters > 0.0)) throw new ArgumentOutOfRangeException(nameof(widthMeters), "Footprint sizes must be positive.");
            Center = center;
            DirectionEast = directionEast / len;
            DirectionNorth = directionNorth / len;
            WidthMeters = widthMeters;
            LengthMeters = lengthMeters;
        }

        public MapPoint Center { get; }

        /// <summary>Unit direction of the lift (lower → upper) on the map.</summary>
        public double DirectionEast { get; }
        public double DirectionNorth { get; }

        /// <summary>Across the lift.</summary>
        public double WidthMeters { get; }

        /// <summary>Along the lift.</summary>
        public double LengthMeters { get; }

        /// <summary>Corner <paramref name="index"/> 0–3, counter-clockwise from above: back-right, front-right, front-left, back-left (the lift runs to the front).</summary>
        public MapPoint Corner(int index)
        {
            double a = index == 0 || index == 3 ? -0.5 : 0.5; // along
            double c = index == 0 || index == 1 ? 0.5 : -0.5; // across: + is to the right of the lift
            double along = a * LengthMeters, across = c * WidthMeters;
            // Right of direction (e, n) is (n, −e).
            return new MapPoint(Center.East + DirectionEast * along + DirectionNorth * across, Center.North + DirectionNorth * along - DirectionEast * across);
        }

        /// <summary>The four corners in order (0–3).</summary>
        public MapPoint[] Corners() => new[] { Corner(0), Corner(1), Corner(2), Corner(3) };

        /// <summary>Middle of the front edge (the side facing along the lift).</summary>
        public MapPoint Front => new MapPoint(Center.East + DirectionEast * LengthMeters / 2, Center.North + DirectionNorth * LengthMeters / 2);

        public bool Contains(MapPoint p, double marginMeters = 0.0)
        {
            double de = p.East - Center.East, dn = p.North - Center.North;
            double along = de * DirectionEast + dn * DirectionNorth;
            double across = de * DirectionNorth - dn * DirectionEast;
            return Math.Abs(along) <= LengthMeters / 2 + marginMeters && Math.Abs(across) <= WidthMeters / 2 + marginMeters;
        }

        /// <summary>Distance from a point to the footprint (0 inside).</summary>
        public double DistanceTo(MapPoint p)
        {
            double de = p.East - Center.East, dn = p.North - Center.North;
            double along = Math.Max(0.0, Math.Abs(de * DirectionEast + dn * DirectionNorth) - LengthMeters / 2);
            double across = Math.Max(0.0, Math.Abs(de * DirectionNorth - dn * DirectionEast) - WidthMeters / 2);
            return Math.Sqrt(along * along + across * across);
        }

        /// <summary>The point of the footprint nearest to <paramref name="p"/> (itself when inside).</summary>
        public MapPoint Nearest(MapPoint p)
        {
            double de = p.East - Center.East, dn = p.North - Center.North;
            double along = Math.Clamp(de * DirectionEast + dn * DirectionNorth, -LengthMeters / 2, LengthMeters / 2);
            double across = Math.Clamp(de * DirectionNorth - dn * DirectionEast, -WidthMeters / 2, WidthMeters / 2);
            return new MapPoint(Center.East + DirectionEast * along + DirectionNorth * across, Center.North + DirectionNorth * along - DirectionEast * across);
        }

        /// <summary>
        /// Where a trail that comes from <paramref name="p"/> meets the station: <paramref name="apronMeters"/> in front of the footprint, on the straight
        /// line to it. A point nearer than that stays where it is.
        /// </summary>
        public MapPoint ApronToward(MapPoint p, double apronMeters)
        {
            var edge = Nearest(p);
            double de = p.East - edge.East, dn = p.North - edge.North, away = Math.Sqrt(de * de + dn * dn);
            return away <= apronMeters ? p : new MapPoint(edge.East + de / away * apronMeters, edge.North + dn / away * apronMeters);
        }

        public bool InsideMap(MapFrame frame)
        {
            for (int i = 0; i < 4; i++) if (!frame.Contains(Corner(i))) return false;
            return true;
        }

        /// <summary>Whether two footprints overlap (separating-axis test; touching edges do not count).</summary>
        public bool Overlaps(TerminalFootprint other) => !Separated(this, other) && !Separated(other, this);

        /// <summary>Whether the footprint overlaps an axis-aligned map rectangle.</summary>
        public bool Overlaps(MapRect rect)
        {
            var r = new TerminalFootprint(rect.Center, 0.0, 1.0, rect.WidthEast, rect.DepthNorth);
            return Overlaps(r);
        }

        static bool Separated(TerminalFootprint a, TerminalFootprint b)
        {
            // Axes of a: along and across.
            foreach (var (ae, an) in new[] { (a.DirectionEast, a.DirectionNorth), (a.DirectionNorth, -a.DirectionEast) })
            {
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

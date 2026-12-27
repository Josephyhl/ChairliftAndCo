using System;
using System.Collections.Generic;
using ChairliftCo.Core.Spatial;
using ChairliftCo.Core.Trails;

namespace ChairliftCo.Core.Guests
{
    /// <summary>A point on a <see cref="GuestRoute"/>: where, which way (unit vector east/north) and on which segment.</summary>
    public readonly struct RouteSample
    {
        public RouteSample(MapPoint point, double directionEast, double directionNorth, int segment)
        {
            Point = point;
            DirectionEast = directionEast;
            DirectionNorth = directionNorth;
            Segment = segment;
        }

        public MapPoint Point { get; }
        public double DirectionEast { get; }
        public double DirectionNorth { get; }
        public int Segment { get; }

        /// <summary>Heading in degrees clockwise from north (0 north, 90 east), in [0, 360).</summary>
        public double HeadingDegrees
        {
            get
            {
                double h = Math.Atan2(DirectionEast, DirectionNorth) * 180.0 / Math.PI;
                return h < 0.0 ? h + 360.0 : h;
            }
        }
    }

    /// <summary>
    /// The line a guest follows (Step 5.3): a polyline on the map with cumulative horizontal distance, so
    /// movement is "distance along the route" and positions follow from it. Built from a trail's centerline
    /// (in its skiing direction, start to end); later steps add lift rides and walks. Immutable.
    /// </summary>
    public sealed class GuestRoute
    {
        readonly MapPoint[] _points;
        readonly double[] _distances;

        /// <param name="points">At least two points with some length between them; repeated points are dropped.</param>
        /// <param name="trailId">The trail it follows (0 for none).</param>
        /// <param name="widthMeters">Width of the trail around the line (0 for none): bounds guests' turns (Step 5.4).</param>
        public GuestRoute(IReadOnlyList<MapPoint> points, int trailId = 0, double widthMeters = 0.0)
        {
            if (points == null) throw new ArgumentNullException(nameof(points));
            if (!(widthMeters >= 0.0) || double.IsInfinity(widthMeters)) throw new ArgumentOutOfRangeException(nameof(widthMeters), widthMeters, "Must be finite and not negative.");
            WidthMeters = widthMeters;
            var kept = new List<MapPoint>(points.Count);
            var distances = new List<double>(points.Count);
            double total = 0.0;
            foreach (var p in points)
            {
                if (double.IsNaN(p.East) || double.IsNaN(p.North) || double.IsInfinity(p.East) || double.IsInfinity(p.North))
                    throw new ArgumentException("Route points must be finite.", nameof(points));
                if (kept.Count > 0)
                {
                    double step = Distance(kept[kept.Count - 1], p);
                    if (step <= 1e-9) continue;
                    total += step;
                }

                kept.Add(p);
                distances.Add(total);
            }

            if (kept.Count < 2) throw new ArgumentException("A route needs two distinct points.", nameof(points));
            _points = kept.ToArray();
            _distances = distances.ToArray();
            TrailId = trailId;
        }

        /// <summary>A route down a built trail, start to end.</summary>
        public static GuestRoute FromTrail(BuiltTrail trail)
        {
            if (trail == null) throw new ArgumentNullException(nameof(trail));
            return new GuestRoute(trail.Centerline, trail.Id, trail.WidthMeters);
        }

        public int TrailId { get; }

        /// <summary>Trail width around the line (0 if none).</summary>
        public double WidthMeters { get; }
        public IReadOnlyList<MapPoint> Points => _points;

        /// <summary>Horizontal distance from the start to each point.</summary>
        public IReadOnlyList<double> Distances => _distances;

        public double LengthMeters => _distances[_distances.Length - 1];
        public MapPoint Start => _points[0];
        public MapPoint End => _points[_points.Length - 1];

        /// <summary>The point <paramref name="distanceMeters"/> along the route (clamped to its ends).</summary>
        public MapPoint PointAt(double distanceMeters) => Sample(distanceMeters).Point;

        /// <summary>Position and direction <paramref name="distanceMeters"/> along the route (clamped to its ends).</summary>
        public RouteSample Sample(double distanceMeters)
        {
            int i = SegmentAt(distanceMeters);
            var a = _points[i];
            var b = _points[i + 1];
            double length = _distances[i + 1] - _distances[i];
            double t = Clamp((distanceMeters - _distances[i]) / length, 0.0, 1.0);
            double de = (b.East - a.East) / length, dn = (b.North - a.North) / length;
            return new RouteSample(new MapPoint(a.East + (b.East - a.East) * t, a.North + (b.North - a.North) * t), de, dn, i);
        }

        /// <summary>
        /// Direction of travel at <paramref name="distanceMeters"/> smoothed over ± <paramref name="halfWindowMeters"/>
        /// (the chord between those points), so it turns gradually through the polyline's corners; used to
        /// offset guests sideways without jumps.
        /// </summary>
        public void SmoothDirection(double distanceMeters, out double directionEast, out double directionNorth, double halfWindowMeters = 1.0)
        {
            double from = Clamp(distanceMeters - halfWindowMeters, 0.0, LengthMeters);
            double to = Clamp(distanceMeters + halfWindowMeters, 0.0, LengthMeters);
            if (to - from < halfWindowMeters)
            {
                // Near an end: keep a full window inside the route.
                from = Clamp(to - 2.0 * halfWindowMeters, 0.0, LengthMeters);
                to = Clamp(from + 2.0 * halfWindowMeters, 0.0, LengthMeters);
            }

            var a = PointAt(from);
            var b = PointAt(to);
            double de = b.East - a.East, dn = b.North - a.North, length = Math.Sqrt(de * de + dn * dn);
            if (length < 1e-9)
            {
                var sample = Sample(distanceMeters);
                directionEast = sample.DirectionEast;
                directionNorth = sample.DirectionNorth;
                return;
            }

            directionEast = de / length;
            directionNorth = dn / length;
        }

        /// <summary>
        /// Signed turn radius around <paramref name="distanceMeters"/>, from the change of heading over
        /// ± <paramref name="windowMeters"/>: positive turning right (clockwise from above), negative left,
        /// infinite on a straight.
        /// </summary>
        public double TurnRadiusAt(double distanceMeters, double windowMeters = 4.0)
        {
            if (!(windowMeters > 0.0)) throw new ArgumentOutOfRangeException(nameof(windowMeters), windowMeters, "Must be positive.");
            double from = Clamp(distanceMeters - windowMeters, 0.0, LengthMeters);
            double to = Clamp(distanceMeters + windowMeters, 0.0, LengthMeters);
            if (to - from <= 1e-9) return double.PositiveInfinity;
            var a = Sample(from);
            var b = Sample(to);
            // Angle from a's direction to b's, positive clockwise seen from above (east = x, north = y).
            double cross = a.DirectionNorth * b.DirectionEast - a.DirectionEast * b.DirectionNorth;
            double dot = a.DirectionEast * b.DirectionEast + a.DirectionNorth * b.DirectionNorth;
            double turn = Math.Atan2(cross, dot);
            if (Math.Abs(turn) < 1e-9) return double.PositiveInfinity;
            return (to - from) / turn;
        }

        int SegmentAt(double distanceMeters)
        {
            if (!(distanceMeters > 0.0)) return 0;
            if (distanceMeters >= LengthMeters) return _points.Length - 2;
            int lo = 0, hi = _distances.Length - 1; // _distances[lo] <= d < _distances[hi]
            while (hi - lo > 1)
            {
                int mid = (lo + hi) >> 1;
                if (_distances[mid] <= distanceMeters) lo = mid;
                else hi = mid;
            }

            return lo;
        }

        static double Distance(MapPoint a, MapPoint b)
        {
            double de = b.East - a.East, dn = b.North - a.North;
            return Math.Sqrt(de * de + dn * dn);
        }

        static double Clamp(double v, double min, double max) => v < min ? min : v > max ? max : v;
    }
}

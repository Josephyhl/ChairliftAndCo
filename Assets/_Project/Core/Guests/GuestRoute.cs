using System;
using System.Collections.Generic;
using ChairliftCo.Core.Spatial;
using ChairliftCo.Core.Terrain;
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
    /// (in its skiing direction, start to end); later steps add lift rides and walks. Optionally carries the
    /// ground elevation at each point (Step 5.5), so movement can read the pitch ahead. Immutable.
    /// </summary>
    public sealed partial class GuestRoute
    {
        readonly MapPoint[] _points;
        readonly double[] _distances;
        readonly double[] _elevations; // null: no elevation (flat)
        readonly double _length;
        /// <summary>
        /// The segment found last, where the next lookup starts: only a hint. Whoever moves along the route keeps its own (Step 13.6), as many
        /// guests on one trail would only spoil a common one for each other, and could not be worked out side by side.
        /// </summary>
        internal int Near;

        /// <param name="points">At least two points with some length between them; repeated points are dropped.</param>
        /// <param name="trailId">The trail it follows (0 for none).</param>
        /// <param name="widthMeters">Width of the trail around the line (0 for none): bounds guests' turns (Step 5.4).</param>
        /// <param name="elevations">Ground elevation at each of <paramref name="points"/> (same count), or null for none.</param>
        public GuestRoute(IReadOnlyList<MapPoint> points, int trailId = 0, double widthMeters = 0.0, IReadOnlyList<double> elevations = null)
        {
            if (points == null) throw new ArgumentNullException(nameof(points));
            if (!(widthMeters >= 0.0) || double.IsInfinity(widthMeters)) throw new ArgumentOutOfRangeException(nameof(widthMeters), widthMeters, "Must be finite and not negative.");
            if (elevations != null && elevations.Count != points.Count) throw new ArgumentException("Need one elevation per point.", nameof(elevations));
            WidthMeters = widthMeters;
            var kept = new List<MapPoint>(points.Count);
            var distances = new List<double>(points.Count);
            var heights = elevations != null ? new List<double>(points.Count) : null;
            double total = 0.0;
            for (int i = 0; i < points.Count; i++)
            {
                var p = points[i];
                if (double.IsNaN(p.East) || double.IsNaN(p.North) || double.IsInfinity(p.East) || double.IsInfinity(p.North))
                    throw new ArgumentException("Route points must be finite.", nameof(points));
                if (elevations != null && (double.IsNaN(elevations[i]) || double.IsInfinity(elevations[i])))
                    throw new ArgumentException("Elevations must be finite.", nameof(elevations));
                if (kept.Count > 0)
                {
                    double step = Distance(kept[kept.Count - 1], p);
                    if (step <= 1e-9) continue;
                    total += step;
                }

                kept.Add(p);
                distances.Add(total);
                heights?.Add(elevations[i]);
            }

            if (kept.Count < 2) throw new ArgumentException("A route needs two distinct points.", nameof(points));
            _points = kept.ToArray();
            _distances = distances.ToArray();
            _elevations = heights?.ToArray();
            _length = total;
            TrailId = trailId;
        }

        /// <summary>A route down a built trail, start to end; with <paramref name="terrain"/>, it knows the ground elevation.</summary>
        public static GuestRoute FromTrail(BuiltTrail trail, TerrainQuery terrain = null)
        {
            if (trail == null) throw new ArgumentNullException(nameof(trail));
            double[] heights = null;
            if (terrain != null)
            {
                heights = new double[trail.Centerline.Count];
                for (int i = 0; i < heights.Length; i++) heights[i] = terrain.HeightAt(trail.Centerline[i]);
            }

            return new GuestRoute(trail.Centerline, trail.Id, trail.WidthMeters, heights);
        }

        /// <summary>Whether the route knows its ground elevation (otherwise it reads as flat).</summary>
        public bool HasElevation => _elevations != null;

        /// <summary>Ground elevation <paramref name="distanceMeters"/> along the route (0 without elevation; clamped to its ends).</summary>
        public double ElevationAt(double distanceMeters) => ElevationAt(distanceMeters, ref Near);

        internal double ElevationAt(double distanceMeters, ref int near)
        {
            if (_elevations == null) return 0.0;
            int i = SegmentAt(distanceMeters, ref near);
            double length = _distances[i + 1] - _distances[i];
            double t = Clamp((distanceMeters - _distances[i]) / length, 0.0, 1.0);
            return _elevations[i] + (_elevations[i + 1] - _elevations[i]) * t;
        }

        /// <summary>
        /// Pitch of the route at <paramref name="distanceMeters"/> in degrees, positive downhill: the drop over the
        /// <paramref name="windowMeters"/> of horizontal distance centered there (a full window kept inside the
        /// route near its ends), so single bumps of the height grid do not jolt speeds. 0 without elevation.
        /// </summary>
        public double PitchAt(double distanceMeters, double windowMeters = 10.0) => PitchAt(distanceMeters, windowMeters, ref Near);

        internal double PitchAt(double distanceMeters, double windowMeters, ref int near)
        {
            if (!(windowMeters > 0.0)) throw new ArgumentOutOfRangeException(nameof(windowMeters), windowMeters, "Must be positive.");
            if (_elevations == null) return 0.0;
            double window = Math.Min(windowMeters, LengthMeters);
            double from = Clamp(distanceMeters - 0.5 * window, 0.0, LengthMeters - window);
            double to = from + window;
            return Math.Atan2(ElevationAt(from, ref near) - ElevationAt(to, ref near), window) * 180.0 / Math.PI;
        }

        public int TrailId { get; }

        /// <summary>Trail width around the line (0 if none).</summary>
        public double WidthMeters { get; }
        public IReadOnlyList<MapPoint> Points => _points;

        /// <summary>Horizontal distance from the start to each point.</summary>
        public IReadOnlyList<double> Distances => _distances;

        public double LengthMeters => _length;
        public MapPoint Start => _points[0];
        public MapPoint End => _points[_points.Length - 1];

        /// <summary>The point <paramref name="distanceMeters"/> along the route (clamped to its ends).</summary>
        public MapPoint PointAt(double distanceMeters)
        {
            Along(distanceMeters, ref Near, out double east, out double north);
            return new MapPoint(east, north);
        }

        /// <summary><see cref="PointAt"/> without the struct: every moving guest asks for this some twenty times a tick, so it is kept lean.</summary>
        internal void Along(double distanceMeters, ref int near, out double east, out double north)
        {
            int i = SegmentAt(distanceMeters, ref near);
            double from = _distances[i];
            double t = (distanceMeters - from) / (_distances[i + 1] - from);
            if (t < 0.0) t = 0.0;
            else if (t > 1.0) t = 1.0;
            double e = _points[i].East, n = _points[i].North;
            east = e + (_points[i + 1].East - e) * t;
            north = n + (_points[i + 1].North - n) * t;
        }

        /// <summary>Position and direction <paramref name="distanceMeters"/> along the route (clamped to its ends).</summary>
        public RouteSample Sample(double distanceMeters)
        {
            int i = SegmentAt(distanceMeters, ref Near);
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
        public void SmoothDirection(double distanceMeters, out double directionEast, out double directionNorth, double halfWindowMeters = 1.0) =>
            SmoothDirection(distanceMeters, ref Near, out directionEast, out directionNorth, halfWindowMeters);

        internal void SmoothDirection(double distanceMeters, ref int near, out double directionEast, out double directionNorth, double halfWindowMeters = 1.0)
        {
            double from = Clamp(distanceMeters - halfWindowMeters, 0.0, LengthMeters);
            double to = Clamp(distanceMeters + halfWindowMeters, 0.0, LengthMeters);
            if (to - from < halfWindowMeters)
            {
                // Near an end: keep a full window inside the route.
                from = Clamp(to - 2.0 * halfWindowMeters, 0.0, LengthMeters);
                to = Clamp(from + 2.0 * halfWindowMeters, 0.0, LengthMeters);
            }

            Along(from, ref near, out double ae, out double an);
            Along(to, ref near, out double be, out double bn);
            double de = be - ae, dn = bn - an, length = Math.Sqrt(de * de + dn * dn);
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

        int SegmentAt(double distanceMeters, ref int hint)
        {
            if (!(distanceMeters > 0.0)) return 0;
            if (distanceMeters >= _length) return _points.Length - 2;
            int near = hint; // the first point lies at 0 and the last at the length, so neither walk leaves the route
            if (_distances[near] <= distanceMeters)
            {
                for (int k = 0; k < 6; k++, near++)
                    if (distanceMeters < _distances[near + 1]) return hint = near;
            }
            else
            {
                for (int k = 0; k < 6; k++)
                    if (_distances[--near] <= distanceMeters) return hint = near;
            }

            int lo = 0, hi = _distances.Length - 1; // _distances[lo] <= d < _distances[hi]
            while (hi - lo > 1)
            {
                int mid = (lo + hi) >> 1;
                if (_distances[mid] <= distanceMeters) lo = mid;
                else hi = mid;
            }

            return hint = lo;
        }

        static double Distance(MapPoint a, MapPoint b)
        {
            double de = b.East - a.East, dn = b.North - a.North;
            return Math.Sqrt(de * de + dn * dn);
        }

        static double Clamp(double v, double min, double max) => v < min ? min : v > max ? max : v;
    }
}

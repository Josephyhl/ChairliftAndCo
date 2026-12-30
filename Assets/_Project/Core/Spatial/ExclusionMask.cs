using System;
using System.Collections.Generic;

namespace ChairliftCo.Core.Spatial
{
    /// <summary>Why an area is kept free.</summary>
    public enum ExclusionKind
    {
        /// <summary>Reserved for a starter asset (base pad, lift line, top station); never planted.</summary>
        Protected,

        /// <summary>Cleared land (a trail, a meadow cut by the player); trees removed.</summary>
        Clearing,
    }

    /// <summary>
    /// One area kept free of trees: an axis-aligned rectangle, a straight corridor (a segment with a
    /// half width, round at the ends) or a path corridor (a polyline with a half width, round at the ends
    /// and joints: a trail, Step 3.6). Distances use only IEEE-exact arithmetic.
    /// </summary>
    public readonly struct ExclusionZone
    {
        readonly bool _isCorridor;
        readonly MapRect _rect;
        readonly MapPoint _start;
        readonly MapPoint _end;
        readonly double _halfWidth;
        readonly MapPoint[] _path;

        ExclusionZone(string name, ExclusionKind kind, bool isCorridor, MapRect rect, MapPoint start, MapPoint end, double halfWidth, double feather, MapPoint[] path = null)
        {
            if (!(feather >= 0.0 && feather <= 200.0)) throw new ArgumentOutOfRangeException(nameof(feather), feather, "Must be 0–200 m.");
            Name = name ?? throw new ArgumentNullException(nameof(name));
            Kind = kind;
            _isCorridor = isCorridor;
            _rect = rect;
            _start = start;
            _end = end;
            _halfWidth = halfWidth;
            _path = path;
            FeatherMeters = feather;
        }

        /// <summary>A rectangle kept free; trees thin out over <paramref name="featherMeters"/> beyond its edge.</summary>
        public static ExclusionZone Rect(string name, ExclusionKind kind, MapRect rect, double featherMeters) =>
            new ExclusionZone(name, kind, false, rect, default, default, 0.0, featherMeters);

        /// <summary>A corridor of total width <paramref name="widthMeters"/> centered on the segment start–end.</summary>
        public static ExclusionZone Corridor(string name, ExclusionKind kind, MapPoint start, MapPoint end, double widthMeters, double featherMeters)
        {
            if (!(widthMeters > 0.0 && widthMeters <= 500.0)) throw new ArgumentOutOfRangeException(nameof(widthMeters), widthMeters, "Must be 0–500 m.");
            return new ExclusionZone(name, kind, true, default, start, end, 0.5 * widthMeters, featherMeters);
        }

        /// <summary>
        /// A corridor of total width <paramref name="widthMeters"/> along a polyline (copied). Its
        /// <see cref="Bounds"/> is the polyline's bounding box grown by half the width.
        /// </summary>
        public static ExclusionZone Path(string name, ExclusionKind kind, IReadOnlyList<MapPoint> points, double widthMeters, double featherMeters)
        {
            if (points == null) throw new ArgumentNullException(nameof(points));
            if (points.Count < 1) throw new ArgumentException("A path needs at least one point.", nameof(points));
            if (!(widthMeters > 0.0 && widthMeters <= 500.0)) throw new ArgumentOutOfRangeException(nameof(widthMeters), widthMeters, "Must be 0–500 m.");
            var copy = new MapPoint[points.Count];
            for (int i = 0; i < copy.Length; i++) copy[i] = points[i];
            double half = 0.5 * widthMeters;
            return new ExclusionZone(name, kind, true, PathBounds(copy, half), copy[0], copy[copy.Length - 1], half, featherMeters, copy);
        }

        /// <summary>Bounding box of a polyline grown by <paramref name="halfWidthMeters"/>.</summary>
        public static MapRect PathBounds(IReadOnlyList<MapPoint> points, double halfWidthMeters)
        {
            double minE = double.MaxValue, minN = double.MaxValue, maxE = double.MinValue, maxN = double.MinValue;
            for (int i = 0; i < points.Count; i++)
            {
                var p = points[i];
                minE = Math.Min(minE, p.East);
                minN = Math.Min(minN, p.North);
                maxE = Math.Max(maxE, p.East);
                maxN = Math.Max(maxN, p.North);
            }

            return new MapRect(minE - halfWidthMeters, minN - halfWidthMeters, maxE + halfWidthMeters, maxN + halfWidthMeters);
        }

        public string Name { get; }

        /// <summary>The name in the player's language.</summary>
        public string Said => Languages.Speech.T(Name + "|a place");

        public ExclusionKind Kind { get; }
        public bool IsCorridor => _isCorridor;
        public bool IsPath => _path != null;

        /// <summary>The rectangle (rectangles), or the bounding box of a path corridor.</summary>
        public MapRect Bounds => _rect;

        /// <summary>Center line of a path corridor (paths only).</summary>
        public IReadOnlyList<MapPoint> PathPoints => _path;

        /// <summary>Corridor center line ends (corridors and paths).</summary>
        public MapPoint Start => _start;
        public MapPoint End => _end;
        public double WidthMeters => 2.0 * _halfWidth;

        /// <summary>Width of the soft edge outside the zone over which trees thin out.</summary>
        public double FeatherMeters { get; }

        /// <summary>Distance from the zone's edge; 0 inside.</summary>
        public double DistanceTo(MapPoint point)
        {
            if (!_isCorridor) return _rect.DistanceTo(point);
            if (_path != null) return PathEdgeDistance(_path, _rect, _halfWidth, point, double.PositiveInfinity);
            return Math.Max(0.0, SegmentDistance(point, _start, _end) - _halfWidth);
        }

        /// <summary>
        /// Distance from the zone's edge (0 inside), exact when it is at most <paramref name="limit"/>; some
        /// value above the limit otherwise (path corridors skip far segments).
        /// </summary>
        public double DistanceTo(MapPoint point, double limit)
        {
            if (_path == null) return DistanceTo(point);
            return PathEdgeDistance(_path, _rect, _halfWidth, point, limit);
        }

        /// <summary>
        /// Distance from the edge of a path corridor (0 inside), exact when at most <paramref name="limit"/>,
        /// some value above the limit otherwise. <paramref name="bounds"/> must be <see cref="PathBounds"/> of the same points
        /// and half width. Shared by path zones and by previews that must not allocate one.
        /// </summary>
        public static double PathEdgeDistance(IReadOnlyList<MapPoint> path, MapRect bounds, double halfWidth, MapPoint point, double limit)
        {
            double box = bounds.DistanceTo(point);
            if (box > limit) return box; // the corridor lies inside its box, so it is farther still
            double reach = limit + halfWidth;
            double best = double.PositiveInfinity;
            if (path.Count == 1) best = SegmentDistance(point, path[0], path[0]);
            for (int i = 1; i < path.Count; i++)
            {
                var a = path[i - 1];
                var b = path[i];
                // Cheap reject: the point is farther than the reach from the segment's box.
                if (point.East < Math.Min(a.East, b.East) - reach || point.East > Math.Max(a.East, b.East) + reach
                    || point.North < Math.Min(a.North, b.North) - reach || point.North > Math.Max(a.North, b.North) + reach) continue;
                double d = SegmentDistance(point, a, b);
                if (d < best) best = d;
            }

            // Every segment was more than limit + half width away along some axis: farther than the limit.
            if (double.IsPositiveInfinity(best)) return double.PositiveInfinity;
            double edge = best - halfWidth;
            return edge > 0.0 ? edge : 0.0;
        }

        static double SegmentDistance(MapPoint point, MapPoint start, MapPoint end)
        {
            double dx = end.East - start.East, dy = end.North - start.North;
            double px = point.East - start.East, py = point.North - start.North;
            double lengthSquared = dx * dx + dy * dy;
            double t = lengthSquared > 0.0 ? (px * dx + py * dy) / lengthSquared : 0.0;
            if (t < 0.0) t = 0.0;
            else if (t > 1.0) t = 1.0;
            double ex = px - t * dx, ey = py - t * dy;
            return Math.Sqrt(ex * ex + ey * ey);
        }

        public bool Contains(MapPoint point) => DistanceTo(point) <= 0.0;
    }

    /// <summary>
    /// Areas kept free of trees. <see cref="TreeFactorAt"/> multiplies tree density: 0 inside a zone and
    /// within a clearance beyond its edge (so no canopy overhangs it), rising smoothly to 1 across the zone's
    /// feather. Adding a zone can only remove trees, never move or add them.
    /// </summary>
    public sealed class ExclusionMask
    {
        readonly List<ExclusionZone> _zones = new List<ExclusionZone>();

        public ExclusionMask() { }

        public ExclusionMask(IEnumerable<ExclusionZone> zones)
        {
            if (zones == null) throw new ArgumentNullException(nameof(zones));
            _zones.AddRange(zones);
        }

        public IReadOnlyList<ExclusionZone> Zones => _zones;

        public void Add(ExclusionZone zone) => _zones.Add(zone);

        /// <summary>Removes every zone with this name; returns how many were removed.</summary>
        public int Remove(string name) => _zones.RemoveAll(z => z.Name == name);

        /// <summary>
        /// Tree density factor in [0, 1]: smoothstep from <paramref name="clearanceMeters"/> to clearance +
        /// feather of the distance to each zone, taking the smallest over all zones.
        /// </summary>
        public double TreeFactorAt(MapPoint point, double clearanceMeters)
        {
            double factor = 1.0;
            foreach (var zone in _zones)
            {
                double d = zone.DistanceTo(point, clearanceMeters + zone.FeatherMeters) - clearanceMeters;
                double f;
                if (d <= 0.0) f = 0.0;
                else if (d >= zone.FeatherMeters) f = 1.0;
                else
                {
                    double t = d / zone.FeatherMeters;
                    f = t * t * (3.0 - 2.0 * t);
                }

                if (f < factor) factor = f;
                if (factor <= 0.0) return 0.0;
            }

            return factor;
        }

        static readonly ExclusionKind[] SearchOrder = { ExclusionKind.Protected, ExclusionKind.Clearing };

        /// <summary>The first zone containing the point, if any (protected zones first).</summary>
        public bool TryFindZone(MapPoint point, out ExclusionZone zone)
        {
            foreach (var kind in SearchOrder)
            foreach (var z in _zones)
            {
                if (z.Kind != kind || !z.Contains(point)) continue;
                zone = z;
                return true;
            }

            zone = default;
            return false;
        }

        public bool IsProtected(MapPoint point) => TryFindZone(point, out var zone) && zone.Kind == ExclusionKind.Protected;
    }
}

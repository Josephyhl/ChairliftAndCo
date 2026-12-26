using System;
using System.Collections.Generic;
using ChairliftCo.Core.Spatial;

namespace ChairliftCo.Core.Trails
{
    /// <summary>Outcome of <see cref="TrailDraft.Add"/>.</summary>
    public enum DraftEditResult
    {
        Added,
        /// <summary>The point lies outside the map.</summary>
        OutsideMap,
        /// <summary>The point is closer than <see cref="TrailDraft.MinSpacingMeters"/> to the last point (e.g. a double click).</summary>
        TooClose,
    }

    /// <summary>
    /// A trail being drawn (Step 3.2): the ordered control points of its centerline, start first, in map
    /// meters. Plain data with no money, trees or graph attached, so cancelling it changes nothing else.
    /// </summary>
    /// <remarks>
    /// Smoothing, resampling, width and validation of the route (uphill stretches, protected land) come in
    /// later steps; the draft only keeps points on the map and ignores accidental duplicates.
    /// </remarks>
    public sealed class TrailDraft
    {
        public const double DefaultMinSpacingMeters = 2.0;

        /// <summary>Proposed width limits and default (meters); a groomed run is typically 20–40 m wide.</summary>
        public const double MinWidthMeters = 8.0;
        public const double MaxWidthMeters = 60.0;
        public const double DefaultWidthMeters = 24.0;

        readonly MapFrame _frame;
        readonly List<MapPoint> _points = new List<MapPoint>();

        public TrailDraft(MapFrame frame, double minSpacingMeters = DefaultMinSpacingMeters)
        {
            _frame = frame ?? throw new ArgumentNullException(nameof(frame));
            if (!(minSpacingMeters >= 0.0)) throw new ArgumentOutOfRangeException(nameof(minSpacingMeters), minSpacingMeters, "Spacing must be zero or more.");
            MinSpacingMeters = minSpacingMeters;
        }

        public MapFrame Frame => _frame;
        public double MinSpacingMeters { get; }

        /// <summary>Full width of the run, edge to edge, meters (Step 3.4). Uniform along the trail.</summary>
        public double WidthMeters { get; private set; } = DefaultWidthMeters;

        /// <summary>Sets the width, clamped to [<see cref="MinWidthMeters"/>, <see cref="MaxWidthMeters"/>]; returns the width set.</summary>
        public double SetWidth(double widthMeters)
        {
            if (double.IsNaN(widthMeters)) throw new ArgumentOutOfRangeException(nameof(widthMeters), widthMeters, "Width must be a number.");
            double clamped = Math.Min(MaxWidthMeters, Math.Max(MinWidthMeters, widthMeters));
            if (clamped != WidthMeters)
            {
                WidthMeters = clamped;
                Version++;
            }

            return clamped;
        }

        /// <summary>Control points, start first.</summary>
        public IReadOnlyList<MapPoint> Points => _points;

        public int Count => _points.Count;
        public bool IsEmpty => _points.Count == 0;

        /// <summary>Increases on every change, so views can rebuild only when needed.</summary>
        public int Version { get; private set; }

        /// <summary>Appends a control point at the downhill end.</summary>
        public DraftEditResult Add(MapPoint point)
        {
            if (!_frame.Contains(point)) return DraftEditResult.OutsideMap;
            if (_points.Count > 0 && Distance(_points[_points.Count - 1], point) < MinSpacingMeters) return DraftEditResult.TooClose;
            _points.Add(point);
            Version++;
            return DraftEditResult.Added;
        }

        /// <summary>Removes the last control point; earlier points are untouched. False when empty.</summary>
        public bool RemoveLast()
        {
            if (_points.Count == 0) return false;
            _points.RemoveAt(_points.Count - 1);
            Version++;
            return true;
        }

        /// <summary>Moves a control point. False (and no change) if the point lies outside the map.</summary>
        /// <exception cref="ArgumentOutOfRangeException"><paramref name="index"/> is not a control point.</exception>
        public bool Move(int index, MapPoint point)
        {
            if (index < 0 || index >= _points.Count) throw new ArgumentOutOfRangeException(nameof(index), index, $"Index must be in [0, {_points.Count}).");
            if (!_frame.Contains(point)) return false;
            if (_points[index].Equals(point)) return true;
            _points[index] = point;
            Version++;
            return true;
        }

        /// <summary>Removes every control point (cancel).</summary>
        public void Clear()
        {
            if (_points.Count == 0) return;
            _points.Clear();
            Version++;
        }

        /// <summary>Horizontal length of the straight segments between control points, meters.</summary>
        public double StraightLengthMeters
        {
            get
            {
                double length = 0.0;
                for (int i = 1; i < _points.Count; i++) length += Distance(_points[i - 1], _points[i]);
                return length;
            }
        }

        static double Distance(MapPoint a, MapPoint b)
        {
            double de = b.East - a.East, dn = b.North - a.North;
            return Math.Sqrt(de * de + dn * dn);
        }
    }
}

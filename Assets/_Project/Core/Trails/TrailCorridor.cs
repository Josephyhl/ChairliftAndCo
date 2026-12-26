using System;
using System.Collections.Generic;
using ChairliftCo.Core.Spatial;

namespace ChairliftCo.Core.Trails
{
    /// <summary>
    /// The two edges of a trail of a given width (Step 3.4): the resampled centerline offset half the
    /// width to each side, and where the corridor intersects itself.
    /// </summary>
    /// <remarks>
    /// Two things make a corridor intersect itself, and both are checked:
    /// <list type="bullet">
    /// <item>a turn tighter than half the width, where the inner edge would run backwards (marked over the
    /// whole stretch of such samples);</item>
    /// <item>an edge folds over (inside a turn tighter than half the width) or crosses the other edge, found
    /// by testing every pair of edge segments that are not neighbours;</item>
    /// <item>the trail comes back within one width of itself (a near pass, or crossing centerlines), found
    /// by comparing centerline samples that are more than a half turn of the corridor apart along the
    /// trail (π × half width).</item>
    /// </list>
    /// Problem samples are reported by centerline index so a view can mark them. Edge points beyond the
    /// map are clamped onto it and <see cref="EdgeLeavesMap"/> is set. Buffers are reused between rebuilds.
    /// Chunks of consecutive segments with bounding boxes keep the pair tests cheap.
    /// </remarks>
    public sealed class TrailCorridor
    {
        const int ChunkSize = 8;

        readonly List<MapPoint> _left = new List<MapPoint>();
        readonly List<MapPoint> _right = new List<MapPoint>();
        readonly List<bool> _problem = new List<bool>();
        readonly List<int> _rangeStarts = new List<int>();
        readonly List<int> _rangeEnds = new List<int>();

        // Segment soup for the crossing test: both edges, segment k from point k to k + 1 of its edge.
        readonly List<Box> _edgeChunks = new List<Box>();
        readonly List<Box> _centerChunks = new List<Box>();

        public IReadOnlyList<MapPoint> Left => _left;
        public IReadOnlyList<MapPoint> Right => _right;

        /// <summary>Full width the corridor was built with, meters.</summary>
        public double WidthMeters { get; private set; }

        /// <summary>Per centerline sample: part of an intersection.</summary>
        public IReadOnlyList<bool> ProblemSamples => _problem;

        /// <summary>Runs of problem samples, as first and last centerline index (inclusive).</summary>
        public int ProblemRangeCount => _rangeStarts.Count;
        public int ProblemRangeStart(int range) => _rangeStarts[range];
        public int ProblemRangeEnd(int range) => _rangeEnds[range];

        /// <summary>An edge folds over or crosses the other edge.</summary>
        public bool EdgesCross { get; private set; }

        /// <summary>The trail passes within one width of itself.</summary>
        public bool Overlaps { get; private set; }

        /// <summary>A turn is tighter than half the width, so the inner edge would fold back.</summary>
        public bool TooTight { get; private set; }

        public bool SelfIntersects => TooTight || EdgesCross || Overlaps;

        /// <summary>An edge would leave the map (its points were clamped onto the edge).</summary>
        public bool EdgeLeavesMap { get; private set; }

        /// <summary>Smallest turn radius along the centerline (from three consecutive samples), meters; infinity if straight.</summary>
        public double MinTurnRadiusMeters { get; private set; }

        public void Rebuild(TrailPath path, double widthMeters, MapFrame frame)
        {
            if (path == null) throw new ArgumentNullException(nameof(path));
            if (frame == null) throw new ArgumentNullException(nameof(frame));
            if (!(widthMeters > 0.0)) throw new ArgumentOutOfRangeException(nameof(widthMeters), widthMeters, "Width must be positive.");
            WidthMeters = widthMeters;
            _left.Clear();
            _right.Clear();
            _problem.Clear();
            _rangeStarts.Clear();
            _rangeEnds.Clear();
            EdgesCross = false;
            Overlaps = false;
            TooTight = false;
            EdgeLeavesMap = false;
            MinTurnRadiusMeters = double.PositiveInfinity;

            var points = path.Points;
            int n = points.Count;
            for (int i = 0; i < n; i++) _problem.Add(false);
            if (n < 2) return;

            double half = 0.5 * widthMeters;
            for (int i = 0; i < n; i++)
            {
                var before = points[i > 0 ? i - 1 : i];
                var after = points[i < n - 1 ? i + 1 : i];
                double te = after.East - before.East, tn = after.North - before.North;
                double length = Math.Sqrt(te * te + tn * tn);
                double ne = length > 0.0 ? -tn / length : 0.0, nn = length > 0.0 ? te / length : 0.0; // left normal
                var p = points[i];
                _left.Add(Clamp(new MapPoint(p.East + ne * half, p.North + nn * half), frame));
                _right.Add(Clamp(new MapPoint(p.East - ne * half, p.North - nn * half), frame));
                if (i > 0 && i < n - 1)
                {
                    double radius = Circumradius(points[i - 1], p, points[i + 1]);
                    MinTurnRadiusMeters = Math.Min(MinTurnRadiusMeters, radius);
                    if (radius < half)
                    {
                        TooTight = true;
                        _problem[i] = true;
                    }
                }
            }

            FindEdgeCrossings(n);
            FindNearPasses(path, half, widthMeters);
            CollectRanges();
        }

        void FindEdgeCrossings(int n)
        {
            // Segment index s in [0, 2(n−1)): s < n−1 is left segment s, otherwise right segment s−(n−1).
            int perEdge = n - 1;
            int total = 2 * perEdge;
            _edgeChunks.Clear();
            for (int start = 0; start < total; start += ChunkSize)
            {
                var box = Box.Empty;
                for (int s = start; s < Math.Min(total, start + ChunkSize); s++)
                {
                    Segment(s, perEdge, out var a, out var b);
                    box = box.Include(a).Include(b);
                }

                _edgeChunks.Add(box);
            }

            for (int ci = 0; ci < _edgeChunks.Count; ci++)
            for (int cj = ci; cj < _edgeChunks.Count; cj++)
            {
                if (!_edgeChunks[ci].Overlaps(_edgeChunks[cj])) continue;
                int iEnd = Math.Min(total, (ci + 1) * ChunkSize);
                int jEnd = Math.Min(total, (cj + 1) * ChunkSize);
                for (int si = ci * ChunkSize; si < iEnd; si++)
                {
                    Segment(si, perEdge, out var a, out var b);
                    for (int sj = Math.Max(si + 1, cj * ChunkSize); sj < jEnd; sj++)
                    {
                        if (Neighbours(si, sj, perEdge)) continue;
                        Segment(sj, perEdge, out var c, out var d);
                        if (!TrailPath.Crosses(a, b, c, d)) continue;
                        EdgesCross = true;
                        MarkSegment(si, perEdge);
                        MarkSegment(sj, perEdge);
                    }
                }
            }
        }

        void FindNearPasses(TrailPath path, double half, double width)
        {
            var points = path.Points;
            var distances = path.Distances;
            int n = points.Count;
            double minArc = Math.PI * half;
            double widthSquared = width * width;
            _centerChunks.Clear();
            for (int start = 0; start < n; start += ChunkSize)
            {
                var box = Box.Empty;
                for (int i = start; i < Math.Min(n, start + ChunkSize); i++) box = box.Include(points[i]);
                _centerChunks.Add(box.Inflate(width));
            }

            for (int ci = 0; ci < _centerChunks.Count; ci++)
            for (int cj = ci; cj < _centerChunks.Count; cj++)
            {
                if (!_centerChunks[ci].Overlaps(_centerChunks[cj])) continue;
                int iEnd = Math.Min(n, (ci + 1) * ChunkSize);
                int jEnd = Math.Min(n, (cj + 1) * ChunkSize);
                for (int i = ci * ChunkSize; i < iEnd; i++)
                for (int j = Math.Max(i + 1, cj * ChunkSize); j < jEnd; j++)
                {
                    if (distances[j] - distances[i] <= minArc) continue;
                    double de = points[j].East - points[i].East, dn = points[j].North - points[i].North;
                    if (de * de + dn * dn >= widthSquared) continue;
                    Overlaps = true;
                    _problem[i] = true;
                    _problem[j] = true;
                }
            }
        }

        void Segment(int s, int perEdge, out MapPoint a, out MapPoint b)
        {
            if (s < perEdge)
            {
                a = _left[s];
                b = _left[s + 1];
            }
            else
            {
                a = _right[s - perEdge];
                b = _right[s - perEdge + 1];
            }
        }

        /// <summary>Segments that share a point (consecutive on one edge) or face each other across the trail.</summary>
        static bool Neighbours(int si, int sj, int perEdge)
        {
            bool leftI = si < perEdge, leftJ = sj < perEdge;
            int ki = leftI ? si : si - perEdge, kj = leftJ ? sj : sj - perEdge;
            if (leftI == leftJ) return Math.Abs(ki - kj) <= 1;
            return false;
        }

        void MarkSegment(int s, int perEdge)
        {
            int k = s < perEdge ? s : s - perEdge;
            _problem[k] = true;
            _problem[k + 1] = true;
        }

        void CollectRanges()
        {
            for (int i = 0; i < _problem.Count; i++)
            {
                if (!_problem[i]) continue;
                int start = i;
                while (i + 1 < _problem.Count && _problem[i + 1]) i++;
                _rangeStarts.Add(start);
                _rangeEnds.Add(i);
            }
        }

        MapPoint Clamp(MapPoint p, MapFrame frame)
        {
            double size = frame.SizeMeters;
            double e = Math.Min(size, Math.Max(0.0, p.East)), n = Math.Min(size, Math.Max(0.0, p.North));
            if (e != p.East || n != p.North) EdgeLeavesMap = true;
            return new MapPoint(e, n);
        }

        static double Circumradius(MapPoint a, MapPoint b, MapPoint c)
        {
            double ab = Dist(a, b), bc = Dist(b, c), ca = Dist(c, a);
            double cross = Math.Abs((b.East - a.East) * (c.North - a.North) - (b.North - a.North) * (c.East - a.East));
            return cross > 1e-12 ? ab * bc * ca / (2.0 * cross) : double.PositiveInfinity;
        }

        static double Dist(MapPoint a, MapPoint b) => Math.Sqrt((b.East - a.East) * (b.East - a.East) + (b.North - a.North) * (b.North - a.North));

        readonly struct Box
        {
            public static readonly Box Empty = new Box(double.MaxValue, double.MaxValue, double.MinValue, double.MinValue);
            readonly double _minE, _minN, _maxE, _maxN;

            Box(double minE, double minN, double maxE, double maxN)
            {
                _minE = minE; _minN = minN; _maxE = maxE; _maxN = maxN;
            }

            public Box Include(MapPoint p) => new Box(Math.Min(_minE, p.East), Math.Min(_minN, p.North), Math.Max(_maxE, p.East), Math.Max(_maxN, p.North));
            public Box Inflate(double d) => new Box(_minE - d, _minN - d, _maxE + d, _maxN + d);
            public bool Overlaps(Box o) => _minE <= o._maxE && o._minE <= _maxE && _minN <= o._maxN && o._minN <= _maxN;
        }
    }
}

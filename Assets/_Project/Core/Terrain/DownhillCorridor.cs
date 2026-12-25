using System;
using System.Collections.Generic;
using ChairliftCo.Core.Spatial;

namespace ChairliftCo.Core.Terrain
{
    /// <summary>A downhill route over terrain samples, with the facts used to judge whether it is skiable.</summary>
    public sealed class CorridorRoute
    {
        internal CorridorRoute(IReadOnlyList<GridCoord> samples, double lengthMeters, double dropMeters,
            double steepestDegrees, double slopeCapDegrees, int[] samplesByBand)
        {
            Samples = samples;
            LengthMeters = lengthMeters;
            DropMeters = dropMeters;
            SteepestDegrees = steepestDegrees;
            SlopeCapDegrees = slopeCapDegrees;
            _samplesByBand = samplesByBand;
        }

        readonly int[] _samplesByBand;

        /// <summary>Samples from start to end, each a grid neighbor (8-connected) of the previous.</summary>
        public IReadOnlyList<GridCoord> Samples { get; }

        public double LengthMeters { get; }
        public double DropMeters { get; }

        /// <summary>Steepest slope (overlay degrees) of any sample on the route.</summary>
        public double SteepestDegrees { get; }

        /// <summary>The slope limit the route was searched with.</summary>
        public double SlopeCapDegrees { get; }

        public double AverageGradePercent => 100.0 * DropMeters / LengthMeters;

        /// <summary>Share (0–1) of the route's samples in <paramref name="band"/>.</summary>
        public double ShareOf(SlopeBand band) => (double)_samplesByBand[(int)band] / Samples.Count;
    }

    /// <summary>
    /// Finds downhill corridors from a start sample (e.g. the summit) to a goal sample (e.g. the lower
    /// station) through samples no steeper than a cap, so the M1 gate ("a plausible downhill corridor")
    /// can be checked repeatably.
    /// </summary>
    /// <remarks>
    /// Moves between 8-connected samples; a move may climb at most <c>maxClimbMeters</c> (skiers can carry
    /// a little momentum, not walk uphill). Slope per sample comes from a <see cref="SlopeOverlayMap"/>,
    /// normally measured over the 30 m window used for trail rating. The shortest route under the cap is
    /// returned (Dijkstra on horizontal length).
    /// </remarks>
    public static class DownhillCorridor
    {
        static readonly int[] StepColumn = { 1, -1, 0, 0, 1, 1, -1, -1 };
        static readonly int[] StepRow = { 0, 0, 1, -1, 1, -1, 1, -1 };

        /// <summary>Shortest downhill route whose samples are all at most <paramref name="capDegrees"/>, or null if none.</summary>
        public static CorridorRoute FindShortest(HeightField field, SlopeOverlayMap slopes, GridCoord start, GridCoord goal,
            double capDegrees, double maxClimbMeters = 0.5)
        {
            if (field == null) throw new ArgumentNullException(nameof(field));
            if (slopes == null) throw new ArgumentNullException(nameof(slopes));
            var frame = field.Frame;
            if (!frame.IsValidSample(start)) throw new ArgumentOutOfRangeException(nameof(start));
            if (!frame.IsValidSample(goal)) throw new ArgumentOutOfRangeException(nameof(goal));
            if (slopes.Frame != frame) throw new ArgumentException("Slope map belongs to a different frame.", nameof(slopes));
            if (slopes.DegreesAt(start) > capDegrees || slopes.DegreesAt(goal) > capDegrees) return null;

            int n = frame.SamplesPerSide;
            double spacing = frame.SampleSpacingMeters;
            double diagonal = spacing * Math.Sqrt(2.0);
            var distance = new double[frame.SampleCount];
            var previous = new int[frame.SampleCount];
            for (int i = 0; i < distance.Length; i++) distance[i] = double.PositiveInfinity;

            int startIndex = frame.ToIndex(start), goalIndex = frame.ToIndex(goal);
            distance[startIndex] = 0.0;
            previous[startIndex] = -1;
            var open = new MinHeap();
            open.Push(startIndex, 0.0);

            while (open.Count > 0)
            {
                open.Pop(out int current, out double d);
                if (d > distance[current]) continue;
                if (current == goalIndex) break;

                int column = current % n, row = current / n;
                float height = field.GetAtIndex(current);
                for (int k = 0; k < 8; k++)
                {
                    int c = column + StepColumn[k], r = row + StepRow[k];
                    if (c < 0 || r < 0 || c >= n || r >= n) continue;
                    int next = r * n + c;
                    if (field.GetAtIndex(next) > height + maxClimbMeters) continue;
                    if (slopes.DegreesAt(new GridCoord(c, r)) > capDegrees) continue;
                    double nd = d + (k < 4 ? spacing : diagonal);
                    if (nd < distance[next])
                    {
                        distance[next] = nd;
                        previous[next] = current;
                        open.Push(next, nd);
                    }
                }
            }

            if (double.IsPositiveInfinity(distance[goalIndex])) return null;

            var samples = new List<GridCoord>();
            for (int i = goalIndex; i != -1; i = previous[i]) samples.Add(frame.FromIndex(i));
            samples.Reverse();

            var byBand = new int[4];
            double steepest = 0.0;
            foreach (var s in samples)
            {
                byBand[(int)slopes.BandAt(s)]++;
                steepest = Math.Max(steepest, slopes.DegreesAt(s));
            }

            return new CorridorRoute(samples, distance[goalIndex], field[start] - field[goal], steepest, capDegrees, byBand);
        }

        /// <summary>
        /// The lowest slope cap (to <paramref name="toleranceDegrees"/>) for which a downhill route exists,
        /// and the shortest route under it; null if no route exists even at 90°.
        /// </summary>
        public static CorridorRoute FindGentlest(HeightField field, SlopeOverlayMap slopes, GridCoord start, GridCoord goal,
            double maxClimbMeters = 0.5, double toleranceDegrees = 0.1)
        {
            var route = FindShortest(field, slopes, start, goal, 90.0, maxClimbMeters);
            if (route == null) return null;

            double low = 0.0, high = route.SteepestDegrees;
            while (high - low > toleranceDegrees)
            {
                double mid = 0.5 * (low + high);
                var candidate = FindShortest(field, slopes, start, goal, mid, maxClimbMeters);
                if (candidate != null)
                {
                    route = candidate;
                    high = candidate.SteepestDegrees;
                }
                else
                {
                    low = mid;
                }
            }

            return route;
        }

        /// <summary>Binary min-heap of (index, priority).</summary>
        sealed class MinHeap
        {
            readonly List<int> _items = new List<int>();
            readonly List<double> _keys = new List<double>();

            public int Count => _items.Count;

            public void Push(int item, double key)
            {
                _items.Add(item);
                _keys.Add(key);
                int i = _items.Count - 1;
                while (i > 0)
                {
                    int parent = (i - 1) / 2;
                    if (_keys[parent] <= _keys[i]) break;
                    Swap(i, parent);
                    i = parent;
                }
            }

            public void Pop(out int item, out double key)
            {
                item = _items[0];
                key = _keys[0];
                int last = _items.Count - 1;
                _items[0] = _items[last];
                _keys[0] = _keys[last];
                _items.RemoveAt(last);
                _keys.RemoveAt(last);

                int i = 0;
                while (true)
                {
                    int left = 2 * i + 1, right = left + 1, smallest = i;
                    if (left < _items.Count && _keys[left] < _keys[smallest]) smallest = left;
                    if (right < _items.Count && _keys[right] < _keys[smallest]) smallest = right;
                    if (smallest == i) break;
                    Swap(i, smallest);
                    i = smallest;
                }
            }

            void Swap(int a, int b)
            {
                (_items[a], _items[b]) = (_items[b], _items[a]);
                (_keys[a], _keys[b]) = (_keys[b], _keys[a]);
            }
        }
    }
}

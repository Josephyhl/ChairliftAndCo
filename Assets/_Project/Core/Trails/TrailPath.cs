using System;
using System.Collections.Generic;
using ChairliftCo.Core.Spatial;

namespace ChairliftCo.Core.Trails
{
    /// <summary>How Catmull-Rom knots are spaced (Yuksel, Schaefer and Keyser 2011).</summary>
    public enum CurveParameterization
    {
        /// <summary>Equal knot spacing; can loop or cusp on tight turns. Kept for comparison.</summary>
        Uniform,
        /// <summary>Knots spaced by the square root of chord length; never loops or cusps within a span.</summary>
        Centripetal,
        /// <summary>Knots spaced by chord length; no loops, but bulges wide on tight turns.</summary>
        Chordal,
    }

    /// <summary>Adjustable inputs of <see cref="TrailPath"/>. Values are proposed defaults.</summary>
    public sealed class TrailPathSettings
    {
        /// <summary>Largest distance between consecutive resampled points, meters (half a terrain sample).</summary>
        public double SpacingMeters { get; set; } = 2.0;

        public CurveParameterization Parameterization { get; set; } = CurveParameterization.Centripetal;

        /// <summary>Straighten spans whose curve crosses another span (on by default; off only for comparison).</summary>
        public bool RemoveCrossings { get; set; } = true;

        /// <summary>Largest chord of the dense evaluation used to measure arc length, meters.</summary>
        public double EvaluationStepMeters { get; set; } = 0.5;

        public void Validate()
        {
            if (!(SpacingMeters > 0.0 && SpacingMeters <= 50.0))
                throw new ArgumentOutOfRangeException(nameof(SpacingMeters), SpacingMeters, "Spacing must be in (0, 50] m.");
            if (!(EvaluationStepMeters > 0.0 && EvaluationStepMeters <= SpacingMeters))
                throw new ArgumentOutOfRangeException(nameof(EvaluationStepMeters), EvaluationStepMeters, "Evaluation step must be in (0, spacing].");
        }
    }

    /// <summary>
    /// The smoothed centerline of a trail (Step 3.3): a Catmull-Rom curve through every control point,
    /// resampled along arc length so consecutive points are at most <see cref="TrailPathSettings.SpacingMeters"/>
    /// apart. Each span between control points is divided evenly, so control points are kept exactly.
    /// </summary>
    /// <remarks>
    /// Centripetal knots (the default) make a span free of loops and cusps however tight the turn; the
    /// ends use mirrored phantom points. Neighbouring spans can still cross each other where short legs
    /// meet at hairpins, so after building, any span whose curve crosses another is straightened step by
    /// step toward its chord (smoothing 1 → ½ → ¼ → 0). A straight span is the control polygon's own edge,
    /// so the curve crosses itself only if the control polygon does (<see cref="CrossesItself"/>). Horizontal only: projection onto the terrain is Step 3.5. Points
    /// that the curve would swing past the map edge are clamped onto it. <see cref="Rebuild"/> reuses its
    /// buffers, so editing a draft every frame allocates nothing once they have grown.
    /// </remarks>
    public sealed class TrailPath
    {
        readonly List<MapPoint> _points = new List<MapPoint>();
        readonly List<double> _distances = new List<double>();
        readonly List<int> _controlIndices = new List<int>();
        readonly List<MapPoint> _dense = new List<MapPoint>();
        readonly List<double> _denseLength = new List<double>();
        readonly List<int> _pointSpan = new List<int>();
        readonly List<double> _smoothing = new List<double>();
        readonly List<bool> _spanCrossed = new List<bool>();
        readonly List<double> _spanMinE = new List<double>(), _spanMinN = new List<double>(), _spanMaxE = new List<double>(), _spanMaxN = new List<double>();

        static readonly double[] SmoothingSteps = { 1.0, 0.5, 0.25, 0.0 };

        public TrailPath(TrailPathSettings settings = null)
        {
            Settings = settings ?? new TrailPathSettings();
            Settings.Validate();
        }

        public TrailPathSettings Settings { get; }

        /// <summary>Resampled centerline, start first.</summary>
        public IReadOnlyList<MapPoint> Points => _points;

        /// <summary>Distance along the centerline (horizontal arc length) of each point, meters.</summary>
        public IReadOnlyList<double> Distances => _distances;

        /// <summary>Index in <see cref="Points"/> of each control point.</summary>
        public IReadOnlyList<int> ControlPointIndices => _controlIndices;

        public double LengthMeters => _distances.Count > 0 ? _distances[_distances.Count - 1] : 0.0;

        /// <summary>Smoothing of each span after loop removal: 1 = full curve, 0 = straight chord.</summary>
        public IReadOnlyList<double> SpanSmoothing => _smoothing;

        /// <summary>Spans straightened (smoothing below 1) to remove a crossing.</summary>
        public int StraightenedSpans
        {
            get
            {
                int count = 0;
                foreach (double s in _smoothing) if (s < 1.0) count++;
                return count;
            }
        }

        /// <summary>The centerline still crosses itself, which happens only when the control points do.</summary>
        public bool CrossesItself { get; private set; }

        /// <summary>Smooths and resamples the curve through <paramref name="controlPoints"/> on <paramref name="frame"/>.</summary>
        public void Rebuild(IReadOnlyList<MapPoint> controlPoints, MapFrame frame)
        {
            if (controlPoints == null) throw new ArgumentNullException(nameof(controlPoints));
            if (frame == null) throw new ArgumentNullException(nameof(frame));
            Settings.Validate();
            int spans = Math.Max(0, controlPoints.Count - 1);
            _smoothing.Clear();
            for (int i = 0; i < spans; i++) _smoothing.Add(1.0);
            CrossesItself = false;

            for (int round = 0; ; round++)
            {
                Build(controlPoints, frame);
                if (!MarkCrossingSpans(spans)) return;
                if (!Settings.RemoveCrossings)
                {
                    CrossesItself = true;
                    return;
                }

                bool changed = false;
                for (int span = 0; span < spans; span++)
                {
                    if (!_spanCrossed[span] || _smoothing[span] <= 0.0) continue;
                    _smoothing[span] = NextStep(_smoothing[span]);
                    changed = true;
                }

                if (!changed)
                {
                    CrossesItself = true; // every crossing span is already straight: the control points cross
                    return;
                }
            }
        }

        static double NextStep(double smoothing)
        {
            for (int i = 0; i < SmoothingSteps.Length; i++)
                if (SmoothingSteps[i] < smoothing) return SmoothingSteps[i];
            return 0.0;
        }

        void Build(IReadOnlyList<MapPoint> controlPoints, MapFrame frame)
        {
            _points.Clear();
            _distances.Clear();
            _controlIndices.Clear();
            _pointSpan.Clear();
            int n = controlPoints.Count;
            if (n == 0) return;

            AddPoint(Clamp(controlPoints[0], frame), 0);
            _controlIndices.Add(0);
            for (int span = 0; span < n - 1; span++)
            {
                var p1 = controlPoints[span];
                var p2 = controlPoints[span + 1];
                var p0 = span > 0 ? controlPoints[span - 1] : Mirror(p1, p2);
                var p3 = span + 2 < n ? controlPoints[span + 2] : Mirror(p2, p1);
                ResampleSpan(p0, p1, p2, p3, _smoothing[span], span, frame);
                _controlIndices.Add(_points.Count - 1);
            }
        }

        void ResampleSpan(MapPoint p0, MapPoint p1, MapPoint p2, MapPoint p3, double smoothing, int span, MapFrame frame)
        {
            // Knots.
            double t0 = 0.0;
            double t1 = t0 + KnotInterval(p0, p1);
            double t2 = t1 + KnotInterval(p1, p2);
            double t3 = t2 + KnotInterval(p2, p3);

            // Dense evaluation of the span to measure its arc length. Below full smoothing the curve is
            // blended toward the straight chord at the same parameter.
            int steps = Math.Max(8, (int)Math.Ceiling(Distance(p1, p2) * 1.5 / Settings.EvaluationStepMeters));
            _dense.Clear();
            _denseLength.Clear();
            var previous = p1;
            double length = 0.0;
            _dense.Add(p1);
            _denseLength.Add(0.0);
            for (int s = 1; s <= steps; s++)
            {
                MapPoint point;
                if (s == steps)
                {
                    point = p2;
                }
                else
                {
                    double f = (double)s / steps;
                    var chord = new MapPoint(p1.East + (p2.East - p1.East) * f, p1.North + (p2.North - p1.North) * f);
                    if (smoothing <= 0.0)
                    {
                        point = chord;
                    }
                    else
                    {
                        var curve = Evaluate(p0, p1, p2, p3, t0, t1, t2, t3, t1 + (t2 - t1) * f);
                        point = smoothing >= 1.0 ? curve : new MapPoint(chord.East + (curve.East - chord.East) * smoothing, chord.North + (curve.North - chord.North) * smoothing);
                    }
                }

                length += Distance(previous, point);
                _dense.Add(point);
                _denseLength.Add(length);
                previous = point;
            }

            // Even division of the span's arc length; the span's end is the next control point exactly.
            int pieces = Math.Max(1, (int)Math.Ceiling(length / Settings.SpacingMeters - 1e-9));
            int k = 1;
            for (int piece = 1; piece < pieces; piece++)
            {
                double target = length * piece / pieces;
                while (_denseLength[k] < target) k++;
                double segment = _denseLength[k] - _denseLength[k - 1];
                double f = segment > 0.0 ? (target - _denseLength[k - 1]) / segment : 0.0;
                var a = _dense[k - 1];
                var b = _dense[k];
                AddPoint(Clamp(new MapPoint(a.East + (b.East - a.East) * f, a.North + (b.North - a.North) * f), frame), span);
            }

            AddPoint(Clamp(p2, frame), span);
        }

        /// <summary>Marks spans whose segments properly cross a segment of any other span; true if any.</summary>
        bool MarkCrossingSpans(int spans)
        {
            _spanCrossed.Clear();
            _spanMinE.Clear(); _spanMinN.Clear(); _spanMaxE.Clear(); _spanMaxN.Clear();
            for (int i = 0; i < spans; i++)
            {
                _spanCrossed.Add(false);
                _spanMinE.Add(double.MaxValue); _spanMinN.Add(double.MaxValue);
                _spanMaxE.Add(double.MinValue); _spanMaxN.Add(double.MinValue);
            }

            // Segment i runs from point i to i + 1 and belongs to the span of point i + 1.
            int segments = _points.Count - 1;
            for (int i = 0; i < segments; i++)
            {
                int span = _pointSpan[i + 1];
                var a = _points[i];
                var b = _points[i + 1];
                _spanMinE[span] = Math.Min(_spanMinE[span], Math.Min(a.East, b.East));
                _spanMaxE[span] = Math.Max(_spanMaxE[span], Math.Max(a.East, b.East));
                _spanMinN[span] = Math.Min(_spanMinN[span], Math.Min(a.North, b.North));
                _spanMaxN[span] = Math.Max(_spanMaxN[span], Math.Max(a.North, b.North));
            }

            bool any = false;
            for (int i = 0; i < segments; i++)
            {
                int si = _pointSpan[i + 1];
                for (int j = i + 2; j < segments; j++)
                {
                    int sj = _pointSpan[j + 1];
                    if (si != sj && !BoxesOverlap(si, sj))
                    {
                        // Skip the rest of span sj: none of its segments can meet span si.
                        while (j + 1 < segments && _pointSpan[j + 2] == sj) j++;
                        continue;
                    }

                    if (!Crosses(_points[i], _points[i + 1], _points[j], _points[j + 1])) continue;
                    _spanCrossed[si] = true;
                    _spanCrossed[sj] = true;
                    any = true;
                }
            }

            return any;
        }

        bool BoxesOverlap(int a, int b) =>
            _spanMinE[a] <= _spanMaxE[b] && _spanMinE[b] <= _spanMaxE[a] &&
            _spanMinN[a] <= _spanMaxN[b] && _spanMinN[b] <= _spanMaxN[a];

        /// <summary>True when segments ab and cd meet: cross, touch, or overlap along a line.</summary>
        public static bool Crosses(MapPoint a, MapPoint b, MapPoint c, MapPoint d)
        {
            double d1 = Orient(a, b, c), d2 = Orient(a, b, d), d3 = Orient(c, d, a), d4 = Orient(c, d, b);
            if (d1 == 0.0 && d2 == 0.0 && d3 == 0.0 && d4 == 0.0)
            {
                // Collinear: they meet if their extents overlap on both axes.
                return Math.Max(Math.Min(a.East, b.East), Math.Min(c.East, d.East)) <= Math.Min(Math.Max(a.East, b.East), Math.Max(c.East, d.East)) &&
                       Math.Max(Math.Min(a.North, b.North), Math.Min(c.North, d.North)) <= Math.Min(Math.Max(a.North, b.North), Math.Max(c.North, d.North));
            }

            return (d1 <= 0.0 && d2 >= 0.0 || d1 >= 0.0 && d2 <= 0.0) && (d3 <= 0.0 && d4 >= 0.0 || d3 >= 0.0 && d4 <= 0.0);
        }

        static double Orient(MapPoint p, MapPoint q, MapPoint r) =>
            (q.East - p.East) * (r.North - p.North) - (q.North - p.North) * (r.East - p.East);

        void AddPoint(MapPoint point, int span)
        {
            _pointSpan.Add(span);
            double distance = _points.Count == 0 ? 0.0 : _distances[_distances.Count - 1] + Distance(_points[_points.Count - 1], point);
            _points.Add(point);
            _distances.Add(distance);
        }

        double KnotInterval(MapPoint a, MapPoint b)
        {
            double d = Distance(a, b);
            switch (Settings.Parameterization)
            {
                case CurveParameterization.Uniform: return 1.0;
                case CurveParameterization.Chordal: return Math.Max(d, 1e-6);
                default: return Math.Max(Math.Sqrt(d), 1e-6);
            }
        }

        /// <summary>Barry–Goldman evaluation of the non-uniform Catmull-Rom span between p1 (t1) and p2 (t2).</summary>
        static MapPoint Evaluate(MapPoint p0, MapPoint p1, MapPoint p2, MapPoint p3, double t0, double t1, double t2, double t3, double t)
        {
            var a1 = Lerp(p0, p1, t0, t1, t);
            var a2 = Lerp(p1, p2, t1, t2, t);
            var a3 = Lerp(p2, p3, t2, t3, t);
            var b1 = Lerp(a1, a2, t0, t2, t);
            var b2 = Lerp(a2, a3, t1, t3, t);
            return Lerp(b1, b2, t1, t2, t);
        }

        static MapPoint Lerp(MapPoint a, MapPoint b, double ta, double tb, double t)
        {
            double wa = (tb - t) / (tb - ta), wb = (t - ta) / (tb - ta);
            return new MapPoint(a.East * wa + b.East * wb, a.North * wa + b.North * wb);
        }

        static MapPoint Mirror(MapPoint end, MapPoint neighbour) =>
            new MapPoint(2.0 * end.East - neighbour.East, 2.0 * end.North - neighbour.North);

        static MapPoint Clamp(MapPoint p, MapFrame frame)
        {
            double size = frame.SizeMeters;
            return new MapPoint(Math.Min(size, Math.Max(0.0, p.East)), Math.Min(size, Math.Max(0.0, p.North)));
        }

        static double Distance(MapPoint a, MapPoint b)
        {
            double de = b.East - a.East, dn = b.North - a.North;
            return Math.Sqrt(de * de + dn * dn);
        }
    }
}

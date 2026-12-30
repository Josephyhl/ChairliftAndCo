using System;
using System.Collections.Generic;
using ChairliftCo.Core.Terrain;

namespace ChairliftCo.Core.Trails
{
    /// <summary>Adjustable inputs of <see cref="TrailMetrics"/>. Values are proposed defaults.</summary>
    public sealed class TrailMetricsSettings
    {
        /// <summary>
        /// Horizontal length of the rolling pitch window, meters (design: rolling 30 m slope estimate), so a
        /// single noisy sample cannot decide the pitch. Runs shorter than this are rated over their length.
        /// </summary>
        public double WindowMeters { get; set; } = 30.0;

        /// <summary>
        /// A window that climbs more steeply than this, degrees, is a sustained uphill stretch (skiers would
        /// have to pole or walk). Proposed: 2° (3.5 %).
        /// </summary>
        public double UphillToleranceDegrees { get; set; } = 2.0;

        public void Validate()
        {
            if (!(WindowMeters >= 2.0 && WindowMeters <= 500.0))
                throw new ArgumentOutOfRangeException(nameof(WindowMeters), WindowMeters, "Window must be 2–500 m.");
            if (!(UphillToleranceDegrees >= 0.0 && UphillToleranceDegrees < 45.0))
                throw new ArgumentOutOfRangeException(nameof(UphillToleranceDegrees), UphillToleranceDegrees, "Tolerance must be 0–45°.");
        }
    }

    /// <summary>A short piece of a trail and how steeply it descends there.</summary>
    public readonly struct TrailPitch
    {
        public TrailPitch(double lengthMeters, double degrees)
        {
            LengthMeters = lengthMeters;
            Degrees = degrees;
        }

        /// <summary>Horizontal length of the piece.</summary>
        public double LengthMeters { get; }

        /// <summary>Descent over the window around the piece, degrees (negative where the trail climbs).</summary>
        public double Degrees { get; }
    }

    /// <summary>The numbers of <see cref="TrailMetrics"/> frozen for a built trail.</summary>
    public readonly struct TrailProfile
    {
        /// <param name="pitches">The trail piece by piece from its start; null for one even slope at the average pitch.</param>
        public TrailProfile(double horizontal, double surface, double drop, double descent, double climb, double average, double steepest, double steepestClimb, double window, bool sustainedUphill, IReadOnlyList<TrailPitch> pitches = null)
        {
            HorizontalLengthMeters = horizontal;
            SurfaceLengthMeters = surface;
            VerticalDropMeters = drop;
            TotalDescentMeters = descent;
            TotalClimbMeters = climb;
            AverageAngleDegrees = average;
            SteepestSustainedDegrees = steepest;
            SteepestClimbDegrees = steepestClimb;
            WindowMeters = window;
            HasSustainedUphill = sustainedUphill;
            Pitches = pitches ?? new[] { new TrailPitch(horizontal, average) };
        }

        public double HorizontalLengthMeters { get; }
        public double SurfaceLengthMeters { get; }
        public double VerticalDropMeters { get; }
        public double TotalDescentMeters { get; }
        public double TotalClimbMeters { get; }
        public double AverageAngleDegrees { get; }
        public double SteepestSustainedDegrees { get; }
        public double SteepestClimbDegrees { get; }
        public double WindowMeters { get; }
        public bool HasSustainedUphill { get; }

        /// <summary>How steep the trail is piece by piece, from its start to its end.</summary>
        public IReadOnlyList<TrailPitch> Pitches { get; }
    }

    /// <summary>
    /// Length, descent and pitch of a trail along its smoothed centerline on the terrain (Step 3.7). The
    /// trail runs from its first point (top) to its last; descent is positive going down.
    /// </summary>
    /// <remarks>
    /// Heights are the terrain under each centerline sample (≤ 2 m apart). Pitch is the angle of descent
    /// over a rolling window of <see cref="TrailMetricsSettings.WindowMeters"/> of horizontal distance along
    /// the centerline, with the window's far end interpolated between samples: atan(drop / window). It is
    /// the slope a skier following the trail meets, so a traverse across a steep face rates gentler than
    /// the fall line. <see cref="Pitches"/> tells it for every piece between two samples, with the window
    /// around the piece (moved inside the trail near its ends). Buffers are reused between computations.
    /// </remarks>
    public sealed class TrailMetrics
    {
        readonly List<double> _heights = new List<double>();
        readonly List<TrailPitch> _pitches = new List<TrailPitch>();
        readonly List<int> _uphillStarts = new List<int>();
        readonly List<int> _uphillEnds = new List<int>();

        public TrailMetrics(TrailMetricsSettings settings = null)
        {
            Settings = settings ?? new TrailMetricsSettings();
            Settings.Validate();
        }

        public TrailMetricsSettings Settings { get; }

        /// <summary>False until computed for a centerline of at least two samples.</summary>
        public bool IsValid { get; private set; }

        public double HorizontalLengthMeters { get; private set; }

        /// <summary>Length over the terrain surface (3D, sample to sample).</summary>
        public double SurfaceLengthMeters { get; private set; }

        public double StartElevationMeters { get; private set; }
        public double EndElevationMeters { get; private set; }

        /// <summary>Start minus end elevation: positive when the trail ends lower.</summary>
        public double VerticalDropMeters => StartElevationMeters - EndElevationMeters;

        /// <summary>Sum of every downhill step (≥ the vertical drop when the trail also climbs).</summary>
        public double TotalDescentMeters { get; private set; }

        /// <summary>Sum of every uphill step.</summary>
        public double TotalClimbMeters { get; private set; }

        /// <summary>atan(vertical drop / horizontal length), degrees; negative for a trail that ends higher.</summary>
        public double AverageAngleDegrees { get; private set; }

        /// <summary>The window actually used: the setting, or the whole horizontal length if shorter.</summary>
        public double WindowMeters { get; private set; }

        /// <summary>Steepest descent over any window, degrees (negative if every window climbs).</summary>
        public double SteepestSustainedDegrees { get; private set; }

        /// <summary>Horizontal distance from the top where the steepest window starts.</summary>
        public double SteepestSustainedStartMeters { get; private set; }

        /// <summary>Steepest climb over any window, degrees (0 if no window climbs).</summary>
        public double SteepestClimbDegrees { get; private set; }

        /// <summary>How steep the trail is between each two centerline samples, in order: one fewer than the samples.</summary>
        public IReadOnlyList<TrailPitch> Pitches => _pitches;

        /// <summary>Stretches (centerline sample ranges, inclusive) whose windows climb beyond the tolerance.</summary>
        public int UphillStretchCount => _uphillStarts.Count;
        public int UphillStretchStart(int stretch) => _uphillStarts[stretch];
        public int UphillStretchEnd(int stretch) => _uphillEnds[stretch];
        public bool HasSustainedUphill => _uphillStarts.Count > 0;

        public void Compute(TrailPath path, TerrainQuery query)
        {
            if (path == null) throw new ArgumentNullException(nameof(path));
            if (query == null) throw new ArgumentNullException(nameof(query));
            Settings.Validate();
            _heights.Clear();
            _pitches.Clear();
            _uphillStarts.Clear();
            _uphillEnds.Clear();
            IsValid = false;
            HorizontalLengthMeters = SurfaceLengthMeters = TotalDescentMeters = TotalClimbMeters = 0.0;
            StartElevationMeters = EndElevationMeters = AverageAngleDegrees = 0.0;
            WindowMeters = SteepestSustainedDegrees = SteepestSustainedStartMeters = SteepestClimbDegrees = 0.0;

            var points = path.Points;
            var distances = path.Distances;
            int n = points.Count;
            if (n < 2 || path.LengthMeters <= 0.0) return;

            for (int i = 0; i < n; i++) _heights.Add(query.HeightAt(points[i]));
            for (int i = 1; i < n; i++)
            {
                double run = distances[i] - distances[i - 1];
                double rise = _heights[i] - _heights[i - 1];
                SurfaceLengthMeters += Math.Sqrt(run * run + rise * rise);
                if (rise < 0.0) TotalDescentMeters -= rise;
                else TotalClimbMeters += rise;
            }

            HorizontalLengthMeters = distances[n - 1];
            StartElevationMeters = _heights[0];
            EndElevationMeters = _heights[n - 1];
            AverageAngleDegrees = Degrees(Math.Atan2(VerticalDropMeters, HorizontalLengthMeters));

            // Rolling window: from each sample, the point one window further along (interpolated).
            double window = Math.Min(Settings.WindowMeters, HorizontalLengthMeters);
            WindowMeters = window;
            double steepest = double.NegativeInfinity, climb = 0.0;
            double tolerance = Settings.UphillToleranceDegrees;
            int far = 1, uphillFrom = -1, uphillTo = -1;
            for (int i = 0; i < n; i++)
            {
                double target = distances[i] + window;
                if (target > HorizontalLengthMeters + 1e-9) break;
                while (far < n - 1 && distances[far] < target) far++;
                double t = distances[far] > distances[far - 1] ? (target - distances[far - 1]) / (distances[far] - distances[far - 1]) : 1.0;
                t = Math.Max(0.0, Math.Min(1.0, t));
                double endHeight = _heights[far - 1] + (_heights[far] - _heights[far - 1]) * t;
                double angle = Degrees(Math.Atan2(_heights[i] - endHeight, window));
                if (angle > steepest)
                {
                    steepest = angle;
                    SteepestSustainedStartMeters = distances[i];
                }

                if (-angle > climb) climb = -angle;

                // A climbing window marks the samples it spans; overlapping or touching windows merge.
                if (-angle > tolerance)
                {
                    int last = far;
                    if (uphillFrom >= 0 && i <= uphillTo) uphillTo = Math.Max(uphillTo, last);
                    else
                    {
                        if (uphillFrom >= 0) AddUphill(uphillFrom, uphillTo);
                        uphillFrom = i;
                        uphillTo = last;
                    }
                }
            }

            if (uphillFrom >= 0) AddUphill(uphillFrom, uphillTo);
            SteepestSustainedDegrees = double.IsNegativeInfinity(steepest) ? AverageAngleDegrees : steepest;
            SteepestClimbDegrees = climb;
            FindPitches(distances, window);
            IsValid = true;
        }

        /// <summary>The descent of every piece over the window around its middle.</summary>
        void FindPitches(IReadOnlyList<double> distances, double window)
        {
            int before = 1, after = 1;
            for (int i = 1; i < distances.Count; i++)
            {
                double from = Math.Max(0.0, Math.Min(HorizontalLengthMeters - window, (distances[i - 1] + distances[i] - window) / 2.0));
                double drop = HeightAlong(distances, from, ref before) - HeightAlong(distances, from + window, ref after);
                _pitches.Add(new TrailPitch(distances[i] - distances[i - 1], Degrees(Math.Atan2(drop, window))));
            }
        }

        /// <summary>The height at a distance along the trail; <paramref name="next"/> only moves on, so ask in order.</summary>
        double HeightAlong(IReadOnlyList<double> distances, double at, ref int next)
        {
            while (next < distances.Count - 1 && distances[next] < at) next++;
            double step = distances[next] - distances[next - 1];
            double t = step > 0.0 ? Math.Max(0.0, Math.Min(1.0, (at - distances[next - 1]) / step)) : 1.0;
            return _heights[next - 1] + (_heights[next] - _heights[next - 1]) * t;
        }

        /// <summary>The current numbers, frozen.</summary>
        public TrailProfile ToProfile() => new TrailProfile(HorizontalLengthMeters, SurfaceLengthMeters, VerticalDropMeters, TotalDescentMeters,
            TotalClimbMeters, AverageAngleDegrees, SteepestSustainedDegrees, SteepestClimbDegrees, WindowMeters, HasSustainedUphill, _pitches.ToArray());

        void AddUphill(int from, int to)
        {
            _uphillStarts.Add(from);
            _uphillEnds.Add(to);
        }

        static double Degrees(double radians) => radians * (180.0 / Math.PI);
    }
}

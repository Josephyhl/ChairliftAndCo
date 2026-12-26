using System;
using ChairliftCo.Core.Spatial;

namespace ChairliftCo.Core.Terrain
{
    /// <summary>Adjustable inputs of <see cref="TerrainQuery"/>. Values are proposed defaults.</summary>
    public sealed class TerrainQuerySettings
    {
        /// <summary>
        /// Default slope window: the horizontal span the gradient is measured over. 8 m (two samples)
        /// follows the local surface; trail rating will use a wider window (30 m) so one noisy sample
        /// cannot decide a difficulty.
        /// </summary>
        public double DefaultWindowMeters { get; set; } = 8.0;

        /// <summary>Below this grade (rise / run, 0.005 = 0.5 %) the ground counts as flat and has no aspect.</summary>
        public double FlatGradeThreshold { get; set; } = 0.005;
    }

    /// <summary>
    /// Slope at a point measured over a window. Gradient components are rise per meter of run east and north.
    /// </summary>
    public readonly struct SlopeSample
    {
        internal SlopeSample(double gradientEast, double gradientNorth, double windowMeters, double flatThreshold)
        {
            GradientEast = gradientEast;
            GradientNorth = gradientNorth;
            WindowMeters = windowMeters;
            Grade = Math.Sqrt(gradientEast * gradientEast + gradientNorth * gradientNorth);
            InclinationDegrees = Math.Atan(Grade) * (180.0 / Math.PI);
            HasAspect = Grade >= flatThreshold;
            if (HasAspect)
            {
                // The slope faces its downhill direction (−gradient); compass bearing, clockwise from north.
                double bearing = Math.Atan2(-gradientEast, -gradientNorth) * (180.0 / Math.PI);
                AspectDegrees = bearing < 0.0 ? bearing + 360.0 : bearing;
            }
            else
            {
                AspectDegrees = double.NaN;
            }
        }

        /// <summary>∂elevation/∂east (meters of rise per meter east).</summary>
        public double GradientEast { get; }

        /// <summary>∂elevation/∂north (meters of rise per meter north).</summary>
        public double GradientNorth { get; }

        public double WindowMeters { get; }

        /// <summary>Steepest rise per meter of run (unsigned; 1.0 = 100 % = 45°).</summary>
        public double Grade { get; }

        public double GradePercent => 100.0 * Grade;

        /// <summary>Local inclination from horizontal, 0–90°.</summary>
        public double InclinationDegrees { get; }

        /// <summary>False on flat ground (grade below <see cref="TerrainQuerySettings.FlatGradeThreshold"/>), where aspect is undefined.</summary>
        public bool HasAspect { get; }

        /// <summary>
        /// Compass direction the slope faces (its downhill direction), in [0, 360): 0 north, 90 east,
        /// 180 south, 270 west. NaN when <see cref="HasAspect"/> is false.
        /// </summary>
        public double AspectDegrees { get; }
    }

    /// <summary>
    /// Height, slope and aspect queries on a <see cref="HeightField"/>, consistent with the display mesh.
    /// </summary>
    /// <remarks>
    /// <para>Height: each grid cell is split along its north-west–south-east diagonal into the same two
    /// triangles <see cref="ChunkMeshBuilder"/> renders, and the height is interpolated on the triangle
    /// containing the point. Objects placed with <see cref="HeightAt"/> therefore sit exactly on the mesh.</para>
    /// <para>Slope: central differences of <see cref="HeightAt"/> over a configurable window, shifted inward
    /// (one-sided) near the map edge. Exact on planar terrain for any window.</para>
    /// <para>Signed grade between two points: 100 × (elevation change) / (horizontal distance), positive
    /// when the end point is higher. Travelling downhill therefore always gives a negative grade.</para>
    /// </remarks>
    public sealed class TerrainQuery
    {
        readonly HeightField _field;
        readonly MapFrame _frame;

        public TerrainQuery(HeightField field, TerrainQuerySettings settings = null)
        {
            _field = field ?? throw new ArgumentNullException(nameof(field));
            _frame = field.Frame;
            Settings = settings ?? new TerrainQuerySettings();
            if (!(Settings.DefaultWindowMeters > 0.0 && Settings.DefaultWindowMeters <= _frame.SizeMeters))
                throw new ArgumentOutOfRangeException(nameof(settings), Settings.DefaultWindowMeters, "Default window must be positive and at most the map size.");
            if (!(Settings.FlatGradeThreshold >= 0.0))
                throw new ArgumentOutOfRangeException(nameof(settings), Settings.FlatGradeThreshold, "Flat threshold must be zero or positive.");
        }

        public TerrainQuerySettings Settings { get; }

        public HeightField Field => _field;

        /// <summary>Elevation of the rendered surface at <paramref name="point"/>.</summary>
        /// <exception cref="ArgumentOutOfRangeException">The point lies outside the map.</exception>
        public double HeightAt(MapPoint point)
        {
            if (!_frame.Contains(point))
                throw new ArgumentOutOfRangeException(nameof(point), point, "Point lies outside the map.");
            return Interpolate(point);
        }

        public bool TryGetHeight(MapPoint point, out double elevationMeters)
        {
            if (!_frame.Contains(point))
            {
                elevationMeters = double.NaN;
                return false;
            }

            elevationMeters = Interpolate(point);
            return true;
        }

        /// <summary>Slope with the default window.</summary>
        public SlopeSample SlopeAt(MapPoint point) => SlopeAt(point, Settings.DefaultWindowMeters);

        /// <summary>Slope measured over a <paramref name="windowMeters"/>-wide span in each axis, centered on the point where possible.</summary>
        public SlopeSample SlopeAt(MapPoint point, double windowMeters)
        {
            if (!_frame.Contains(point))
                throw new ArgumentOutOfRangeException(nameof(point), point, "Point lies outside the map.");
            if (!(windowMeters > 0.0 && windowMeters <= _frame.SizeMeters))
                throw new ArgumentOutOfRangeException(nameof(windowMeters), windowMeters, "Window must be positive and at most the map size.");

            Span(point.East, windowMeters, out double west, out double east);
            Span(point.North, windowMeters, out double south, out double north);

            double gradientEast = (Interpolate(new MapPoint(east, point.North)) - Interpolate(new MapPoint(west, point.North))) / (east - west);
            double gradientNorth = (Interpolate(new MapPoint(point.East, north)) - Interpolate(new MapPoint(point.East, south))) / (north - south);
            return new SlopeSample(gradientEast, gradientNorth, windowMeters, Settings.FlatGradeThreshold);
        }

        /// <summary>
        /// Signed grade in percent from <paramref name="from"/> to <paramref name="to"/>:
        /// 100 × (h(to) − h(from)) / horizontal distance. Positive uphill, negative downhill.
        /// </summary>
        /// <exception cref="ArgumentException">The points are horizontally coincident (zero span).</exception>
        public double GradePercent(MapPoint from, MapPoint to)
        {
            double dx = to.East - from.East;
            double dy = to.North - from.North;
            double distance = Math.Sqrt(dx * dx + dy * dy);
            if (!(distance > 0.0))
                throw new ArgumentException("Grade needs a non-zero horizontal span between the points.", nameof(to));
            return 100.0 * (HeightAt(to) - HeightAt(from)) / distance;
        }

        /// <summary>Window [low, high] of the given width around <paramref name="center"/>, shifted to stay inside the map.</summary>
        void Span(double center, double width, out double low, out double high)
        {
            double size = _frame.SizeMeters;
            low = center - width / 2.0;
            high = center + width / 2.0;
            if (low < 0.0)
            {
                low = 0.0;
                high = Math.Min(width, size);
            }
            else if (high > size)
            {
                high = size;
                low = Math.Max(size - width, 0.0);
            }
        }

        /// <summary>
        /// Upward unit normal of the rendered triangle under <paramref name="point"/> (world axes: X east,
        /// Y up, Z north). On a triangle edge the triangle <see cref="HeightAt"/> uses is chosen.
        /// </summary>
        /// <exception cref="ArgumentOutOfRangeException">The point lies outside the map.</exception>
        public Vector3d SurfaceNormalAt(MapPoint point)
        {
            if (!_frame.Contains(point))
                throw new ArgumentOutOfRangeException(nameof(point), point, "Point lies outside the map.");
            Cell(point, out double a, out double b, out double c, out double d, out double fx, out double fy);
            double spacing = _frame.SampleSpacingMeters;
            double gradientEast, gradientNorth;
            if (fx + fy <= 1.0)
            {
                gradientEast = (b - a) / spacing;
                gradientNorth = (c - a) / spacing;
            }
            else
            {
                gradientEast = (d - c) / spacing;
                gradientNorth = (d - b) / spacing;
            }

            return new Vector3d(-gradientEast, 1.0, -gradientNorth).Normalized();
        }

        void Cell(MapPoint point, out double a, out double b, out double c, out double d, out double fx, out double fy)
        {
            double spacing = _frame.SampleSpacingMeters;
            int last = _frame.IntervalsPerSide;
            double gx = point.East / spacing;
            double gy = point.North / spacing;
            int i = (int)gx;
            int j = (int)gy;
            if (i >= last) i = last - 1;
            if (j >= last) j = last - 1;
            fx = gx - i;
            fy = gy - j;
            a = _field[new GridCoord(i, j)];
            b = _field[new GridCoord(i + 1, j)];
            c = _field[new GridCoord(i, j + 1)];
            d = _field[new GridCoord(i + 1, j + 1)];
        }

        double Interpolate(MapPoint point)
        {
            // Quad corners, named as in ChunkMeshBuilder: a SW, b SE, c NW, d NE; diagonal c–b.
            Cell(point, out double a, out double b, out double c, out double d, out double fx, out double fy);
            if (fx + fy <= 1.0)
                return a + (b - a) * fx + (c - a) * fy;        // triangle (a, c, b)
            return d + (c - d) * (1.0 - fx) + (b - d) * (1.0 - fy); // triangle (c, d, b)
        }
    }
}

using System;
using ChairliftCo.Core.Spatial;

namespace ChairliftCo.Core.Terrain
{
    /// <summary>
    /// The hand-modeled demo mountain: a small New England ski hill modeled relatively 1:1 on Crotched Mountain
    /// (Bennington, New Hampshire) from its public trail map and statistics. Summit 2,066 ft (629.7 m), base
    /// 1,050 ft (320 m), about 1,000 ft of vertical; no elevation data was used. Seeded mountains
    /// (<see cref="MountainGenerator"/>) are unchanged; this map exists for testing and demos.
    /// </summary>
    /// <remarks>
    /// Shape, on the default 2 km map with 4 m samples (north up, base in the south as on every map):
    /// a skyline crest runs from a west shoulder over the summit (upper left of the ski area, as on the trail map)
    /// and down an east ridge that drops toward the map's east edge. The south face below it follows one fall-line
    /// profile: a short summit cap, a steep headwall (about 23–29°, the expert terrain), an upper bench (the upper
    /// traverse), a mid face (about 13–17°, intermediate), a mid bench (the mid-mountain traverse) and a gentle
    /// lower mountain easing into a level base strip. Lateral variety comes from elongated gullies and spurs and a
    /// little surface detail; a valley bounds the ski area on the west and a forested massif fills the north-west
    /// corner. The face height at a point is the crest height there (inverse-distance weighted over the crest
    /// segments) scaled by the profile at t = (distance to crest) / (distance to crest + distance north of the base
    /// line). Finally heights are scaled so the base pad lies at <see cref="BaseElevationMeters"/> and the highest
    /// sample at <see cref="SummitElevationMeters"/>, and the pad is leveled as on seeded maps.
    /// Reproducibility: only +, −, ×, ÷, square root and <see cref="ValueNoise"/>, like <see cref="MountainGenerator"/>.
    /// </remarks>
    public static class DemoMountain
    {
        /// <summary>Change whenever the demo terrain changes.</summary>
        public const int Version = 2;

        /// <summary>Seed the demo map reports (forest and other seeded streams use it).</summary>
        public const int Seed = 1050;

        /// <summary>1,050 ft: the base pad.</summary>
        public const double BaseElevationMeters = 320.0;

        /// <summary>2,066 ft: the highest sample.</summary>
        public const double SummitElevationMeters = 629.7;

        /// <summary>The base line: the pad's north edge, where the mountain begins to rise.</summary>
        public const double BaseNorthMeters = 420.0;

        /// <summary>The starter lower station (and so the starter double) stands here, east of the lodge.</summary>
        public const double StarterStationEastMeters = 1240.0;

        /// <summary>The gentle ground east of the base where the reservoir lies (Step 10.10), clear of the ways of the demo resort.</summary>
        public static readonly MapPoint ReservoirAt = new MapPoint(1390.0, 310.0);

        /// <summary>The default 2 km map with 4 m samples, its elevation range around the real elevations.</summary>
        public static MapFrame Frame { get; } = new MapFrame(2000.0, 4.0, 250.0, 750.0);

        // Crest polyline (east, north, elevation in meters before the final scaling), west to east. The ends lie
        // beyond the map so distances near its edges stay well behaved.
        static readonly double[,] Crest =
        {
            { -300, 1250, 380 }, { 0, 1360, 430 }, { 300, 1470, 505 }, { 560, 1610, 598 }, { 760, 1660, 632 },
            { 960, 1570, 612 }, { 1240, 1262, 545 }, { 1600, 1130, 482 }, { 2000, 1000, 410 }, { 2300, 900, 370 },
        };

        // Relative pitch down the fall line, piecewise linear in t (0 at the crest, 1 at the base line):
        // cap, headwall, upper bench, mid face, mid bench, lower mountain, base.
        static readonly double[,] Pitch =
        {
            { 0.00, 0.20 }, { 0.04, 0.45 }, { 0.08, 1.68 }, { 0.25, 1.68 }, { 0.29, 0.50 }, { 0.35, 0.50 },
            { 0.39, 1.25 }, { 0.58, 1.15 }, { 0.62, 0.38 }, { 0.67, 0.38 }, { 0.71, 0.80 }, { 0.86, 0.55 },
            { 0.96, 0.28 }, { 1.00, 0.25 },
        };

        const double RawBaseElevation = 321.0, ApronGrade = 0.045;
        const double BackGrade = 0.22, BackFloor = 370.0;
        const double WestValleyEast = 170.0, WestValleyGrade = 0.36, WestValleyRound = 40.0, WestFloor = 300.0, WestFloorGrade = 0.085;
        const double BackdropEast = 40.0, BackdropNorth = 1960.0, BackdropRadius = 680.0, BackdropPeak = 565.0, BackdropFoot = 250.0;
        const double Softness = 20.0;
        const double GullyAmplitude = 7.0, GullyWavelengthEast = 150.0, GullyWavelengthNorth = 700.0;
        const double DetailAmplitude = 3.0, DetailWavelength = 96.0;
        const int DetailOctaves = 3;
        const ulong GullyKey = 0xC0A7C4ED, DetailKey = 0x5EED0D37;
        const int CrestBlurSamples = 10, FinalBlurSamples = 3, BlurPasses = 2;

        /// <summary>Builds the demo mountain with its base pad (lodge, starter station and lot at the foot of the east side).</summary>
        public static GeneratedMountain Generate(BaseSiteSettings baseSettings = null)
        {
            baseSettings ??= new BaseSiteSettings();
            BaseSite.Validate(baseSettings);
            var frame = Frame;
            int n = frame.SamplesPerSide;
            int count = frame.SampleCount;
            double spacing = frame.SampleSpacingMeters;

            // Pass 1: distance to the crest and the crest height there, blurred so no crease forms below a bend.
            var distance = new double[count];
            var crestHeight = new double[count];
            int segments = Crest.GetLength(0) - 1;
            for (int r = 0; r < n; r++)
            for (int c = 0; c < n; c++)
            {
                double e = c * spacing, north = r * spacing;
                double best = double.MaxValue, weightSum = 0.0, heightSum = 0.0;
                for (int k = 0; k < segments; k++)
                {
                    double ax = Crest[k, 0], ay = Crest[k, 1], dx = Crest[k + 1, 0] - ax, dy = Crest[k + 1, 1] - ay;
                    double u = ((e - ax) * dx + (north - ay) * dy) / (dx * dx + dy * dy);
                    if (u < 0.0) u = 0.0;
                    if (u > 1.0) u = 1.0;
                    double px = e - ax - u * dx, py = north - ay - u * dy;
                    double squared = px * px + py * py;
                    double d = Math.Sqrt(squared);
                    if (d < best) best = d;
                    double w = 1.0 / ((squared + 400.0) * (squared + 400.0)); // inverse-distance weight: continuous across bends
                    weightSum += w;
                    heightSum += w * (Crest[k, 2] + u * (Crest[k + 1, 2] - Crest[k, 2]));
                }

                int i = r * n + c;
                distance[i] = best;
                crestHeight[i] = heightSum / weightSum;
            }

            BoxBlur(distance, n, CrestBlurSamples, BlurPasses);
            BoxBlur(crestHeight, n, CrestBlurSamples, BlurPasses);

            // Pass 2: landforms.
            var integral = PitchIntegral();
            var gullies = new ValueNoise(GullyKey);
            var detail = new ValueNoise(DetailKey);
            var heights = new double[count];
            for (int r = 0; r < n; r++)
            for (int c = 0; c < n; c++)
            {
                int i = r * n + c;
                double e = c * spacing, north = r * spacing;
                double dc = distance[i], hc = crestHeight[i];
                double db = north > BaseNorthMeters ? north - BaseNorthMeters : 0.0;
                double t = dc / (dc + db + 1e-9);

                double h;
                if (north > CrestNorth(e))
                {
                    // Back side: eases down toward a floor.
                    double depth = hc - BackFloor;
                    if (depth < 1.0) depth = 1.0;
                    double x = dc * BackGrade;
                    h = hc - depth * x / (depth + x);
                }
                else if (north < BaseNorthMeters)
                {
                    h = RawBaseElevation - (BaseNorthMeters - north) * ApronGrade; // gentle apron south of the base line
                }
                else
                {
                    h = RawBaseElevation + (hc - RawBaseElevation) * Profile(t, integral);
                }

                double valley = WestFloor + north * WestFloorGrade +
                    WestValleyGrade * Math.Sqrt((e - WestValleyEast) * (e - WestValleyEast) + WestValleyRound * WestValleyRound);
                h = SoftMin(h, valley, Softness);

                double be = e - BackdropEast, bn = north - BackdropNorth;
                double backdrop = BackdropFoot + (BackdropPeak - BackdropFoot) *
                    MountainGenerator.Bump(Math.Sqrt(be * be + bn * bn) / BackdropRadius);
                h = SoftMax(h, backdrop, Softness);

                double face = MountainGenerator.SmoothStep(0.03, 0.15, t) * (1.0 - MountainGenerator.SmoothStep(0.85, 1.0, t));
                h += GullyAmplitude * face * gullies.Sample(e / GullyWavelengthEast, north / GullyWavelengthNorth);

                double sum = 0.0, wavelength = DetailWavelength, weight = 0.5;
                for (int k = 0; k < DetailOctaves; k++)
                {
                    sum += weight * detail.Sample(e / wavelength + 17.0 * k, north / wavelength + 31.0 * k);
                    wavelength *= 0.5;
                    weight *= 0.5;
                }

                double land = MountainGenerator.SmoothStep(BaseNorthMeters - 60.0, BaseNorthMeters + 80.0, north);
                h += DetailAmplitude * land * sum / 0.875;
                heights[i] = h;
            }

            BoxBlur(heights, n, FinalBlurSamples, BlurPasses);

            // Pass 3: real elevations (pad center → base, highest sample → summit), then level the pad.
            var plan = BaseSite.Plan(baseSettings, StarterStationEastMeters, BaseNorthMeters);
            int padIndex = frame.ToIndex(frame.NearestSample(plan.Pad.Center));
            int peakIndex = 0;
            for (int i = 1; i < count; i++)
            {
                if (heights[i] > heights[peakIndex]) peakIndex = i;
            }

            double h0 = heights[padIndex];
            double scale = (SummitElevationMeters - BaseElevationMeters) / (heights[peakIndex] - h0);
            var field = new HeightField(frame, (float)frame.MinElevationMeters);
            for (int i = 0; i < count; i++)
            {
                double h = BaseElevationMeters + (heights[i] - h0) * scale;
                if (h < frame.MinElevationMeters) h = frame.MinElevationMeters;
                if (h > frame.MaxElevationMeters) h = frame.MaxElevationMeters;
                field.SetAtIndex(i, (float)h);
            }

            var baseSite = MountainGenerator.LevelPad(frame, baseSettings, field, StarterStationEastMeters, BaseNorthMeters, layout => layout.Pad.Center);
            var summit = new MapPoint(peakIndex % n * spacing, peakIndex / n * spacing);
            var ridgeEnds = new[] { new MapPoint(Crest[1, 0], Crest[1, 1]), new MapPoint(Crest[8, 0], Crest[8, 1]) };
            return new GeneratedMountain(field, Seed, summit, field.GetAtIndex(peakIndex), ridgeEnds, Array.Empty<MapPoint>(),
                baseSite, Version, isDemo: true);
        }

        /// <summary>North coordinate of the crest polyline at <paramref name="east"/> (linear between its points).</summary>
        static double CrestNorth(double east)
        {
            int last = Crest.GetLength(0) - 1;
            if (east <= Crest[0, 0]) return Crest[0, 1];
            for (int k = 0; k < last; k++)
            {
                if (east <= Crest[k + 1, 0])
                {
                    double u = (east - Crest[k, 0]) / (Crest[k + 1, 0] - Crest[k, 0]);
                    return Crest[k, 1] + u * (Crest[k + 1, 1] - Crest[k, 1]);
                }
            }

            return Crest[last, 1];
        }

        /// <summary>Integral of the relative pitch from t = 0 to each knot.</summary>
        static double[] PitchIntegral()
        {
            int knots = Pitch.GetLength(0);
            var integral = new double[knots];
            for (int k = 1; k < knots; k++)
            {
                integral[k] = integral[k - 1] + 0.5 * (Pitch[k - 1, 1] + Pitch[k, 1]) * (Pitch[k, 0] - Pitch[k - 1, 0]);
            }

            return integral;
        }

        /// <summary>Share of the crest's height above the base at fall-line position t: 1 at the crest, 0 at the base line.</summary>
        static double Profile(double t, double[] integral)
        {
            int last = Pitch.GetLength(0) - 1;
            if (t <= 0.0) return 1.0;
            if (t >= 1.0) return 0.0;
            int k = 0;
            while (k < last - 1 && t >= Pitch[k + 1, 0]) k++;
            double dt = t - Pitch[k, 0];
            double rate = (Pitch[k + 1, 1] - Pitch[k, 1]) / (Pitch[k + 1, 0] - Pitch[k, 0]);
            double value = integral[k] + Pitch[k, 1] * dt + 0.5 * rate * dt * dt;
            return 1.0 - value / integral[last];
        }

        static double SoftMin(double a, double b, double k) => 0.5 * (a + b) - 0.5 * Math.Sqrt((a - b) * (a - b) + k * k);

        static double SoftMax(double a, double b, double k) => 0.5 * (a + b) + 0.5 * Math.Sqrt((a - b) * (a - b) + k * k);

        /// <summary>Running-mean blur over 2r + 1 samples along rows, then columns, repeated; edges are clamped.</summary>
        static void BoxBlur(double[] values, int n, int radius, int passes)
        {
            var line = new double[n];
            var sums = new double[n + 1];
            double width = 2 * radius + 1;
            for (int pass = 0; pass < passes; pass++)
            for (int axis = 0; axis < 2; axis++)
            for (int a = 0; a < n; a++)
            {
                // axis 0: along a row (east), axis 1: along a column (north).
                for (int b = 0; b < n; b++) line[b] = values[axis == 0 ? a * n + b : b * n + a];
                sums[0] = 0.0;
                double running = 0.0;
                for (int b = 0; b < n; b++)
                {
                    running += line[b];
                    sums[b + 1] = running;
                }

                for (int b = 0; b < n; b++)
                {
                    // Sum over [b − r, b + r] with clamped edges: interior part from the prefix sums, plus the
                    // edge sample repeated for each index beyond the ends.
                    int lo = b - radius, hi = b + radius;
                    double total = 0.0;
                    if (lo < 0)
                    {
                        total += -lo * line[0];
                        lo = 0;
                    }

                    if (hi > n - 1)
                    {
                        total += (hi - (n - 1)) * line[n - 1];
                        hi = n - 1;
                    }

                    total += sums[hi + 1] - sums[lo];
                    values[axis == 0 ? a * n + b : b * n + a] = total / width;
                }
            }
        }
    }
}

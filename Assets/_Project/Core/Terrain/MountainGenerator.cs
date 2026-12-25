using System;
using System.Collections.Generic;
using ChairliftCo.Core.Randomness;
using ChairliftCo.Core.Spatial;

namespace ChairliftCo.Core.Terrain
{
    /// <summary>Adjustable inputs of <see cref="MountainGenerator"/>. All values are proposed gameplay defaults.</summary>
    public sealed class MountainSettings
    {
        public const int DefaultSeed = 20261225;

        public int Seed { get; set; } = DefaultSeed;

        /// <summary>Southern share of the map kept as a gentle base apron (0.25 = the southern 500 m).</summary>
        public double BaseApronFraction { get; set; } = 0.25;

        /// <summary>Rise of the apron from the south edge (at the frame's minimum elevation) to its northern edge.</summary>
        public double BaseRiseMeters { get; set; } = 50.0;

        /// <summary>The summit elevation is drawn from [min, max).</summary>
        public double PeakElevationMinMeters { get; set; } = 1060.0;

        public double PeakElevationMaxMeters { get; set; } = 1090.0;
    }

    /// <summary>A generated mountain and the layout facts later steps rely on.</summary>
    public sealed class GeneratedMountain
    {
        internal GeneratedMountain(HeightField field, int seed, MapPoint summit, double peakElevation,
            IReadOnlyList<MapPoint> ridgeEnds, IReadOnlyList<MapPoint> valleyEnds)
        {
            Field = field;
            Seed = seed;
            Summit = summit;
            PeakElevationMeters = peakElevation;
            RidgeEnds = ridgeEnds;
            ValleyEnds = valleyEnds;
        }

        public HeightField Field { get; }
        public int Seed { get; }
        public int GeneratorVersion => MountainGenerator.Version;

        /// <summary>Planned summit position (the highest sample lies on or next to it).</summary>
        public MapPoint Summit { get; }

        /// <summary>Elevation of the highest sample.</summary>
        public double PeakElevationMeters { get; }

        /// <summary>Southern end of each ridge; ridges run from <see cref="Summit"/> to these points.</summary>
        public IReadOnlyList<MapPoint> RidgeEnds { get; }

        /// <summary>Southern end of each valley between neighboring ridges.</summary>
        public IReadOnlyList<MapPoint> ValleyEnds { get; }

        public int RidgeCount => RidgeEnds.Count;
    }

    /// <summary>
    /// Generates the large landforms of the mountain from a seed: a summit massif in the north,
    /// two or three ridges radiating south with valleys between them, and a gentle base apron
    /// along the southern edge. Surface detail is Step 1.4.
    /// </summary>
    /// <remarks>
    /// Reproducibility: the same seed, settings, frame and <see cref="Version"/> give bit-identical
    /// heights. Randomness comes only from <see cref="DeterministicRandom"/> on the terrain stream, and
    /// the height formula uses only +, −, ×, ÷ and square root, which IEEE 754 defines exactly, so the
    /// result does not depend on the platform's sin/exp implementations. Change <see cref="Version"/>
    /// whenever the output for an existing seed changes.
    /// </remarks>
    public static class MountainGenerator
    {
        public const int Version = 1;

        sealed class Feature
        {
            public double StartU, StartV, EndU, EndV, HalfWidth, Strength, EndFactor;
        }

        public static GeneratedMountain Generate(MapFrame frame, MountainSettings settings)
        {
            if (frame == null) throw new ArgumentNullException(nameof(frame));
            if (settings == null) throw new ArgumentNullException(nameof(settings));
            Validate(frame, settings);

            var random = DeterministicRandom.ForStream(settings.Seed, RandomStreams.Terrain);
            double apron = settings.BaseApronFraction;

            // Layout in unit map coordinates: u east, v north, both 0..1.
            double summitU = 0.5 + random.Range(-0.08, 0.08);
            double summitV = 0.80 + random.Range(-0.04, 0.04);
            double peak = random.Range(settings.PeakElevationMinMeters, settings.PeakElevationMaxMeters);
            int ridgeCount = random.Range(2, 4);

            var ridges = new List<Feature>();
            var ridgeEnds = new List<MapPoint>();
            double endV = apron + 0.08;
            for (int k = 0; k < ridgeCount; k++)
            {
                // Spread ridge ends evenly across the south, then jitter.
                double slot = (k + 0.5) / ridgeCount;
                double endU = 0.12 + 0.76 * slot + random.Range(-0.05, 0.05);
                ridges.Add(new Feature
                {
                    StartU = summitU, StartV = summitV,
                    EndU = endU, EndV = endV + random.Range(-0.03, 0.03),
                    HalfWidth = random.Range(0.10, 0.14),
                    Strength = random.Range(0.25, 0.35),
                    EndFactor = 0.25,
                });
                ridgeEnds.Add(new MapPoint(endU * frame.SizeMeters, ridges[k].EndV * frame.SizeMeters));
            }

            var valleys = new List<Feature>();
            var valleyEnds = new List<MapPoint>();
            for (int k = 0; k + 1 < ridgeCount; k++)
            {
                double endU = 0.5 * (ridges[k].EndU + ridges[k + 1].EndU);
                double valleyEndV = apron + 0.02;
                valleys.Add(new Feature
                {
                    // Start a little below the summit so the peak itself is not carved.
                    StartU = summitU + 0.35 * (endU - summitU), StartV = summitV - 0.12,
                    EndU = endU, EndV = valleyEndV,
                    HalfWidth = random.Range(0.07, 0.10),
                    Strength = random.Range(0.12, 0.18),
                    EndFactor = 0.6,
                });
                valleyEnds.Add(new MapPoint(endU * frame.SizeMeters, valleyEndV * frame.SizeMeters));
            }

            // Pass 1: relief (0..~1.5) masked so mountain forms fade out over the apron.
            int n = frame.SamplesPerSide;
            var relief = new double[frame.SampleCount];
            double maxRelief = 0.0;
            int peakIndex = 0;
            for (int r = 0; r < n; r++)
            {
                double v = (double)r / frame.IntervalsPerSide;
                double mask = SmoothStep(apron - 0.05, apron + 0.10, v);
                for (int c = 0; c < n; c++)
                {
                    double u = (double)c / frame.IntervalsPerSide;
                    double value = 0.0;
                    if (mask > 0.0)
                    {
                        double du = u - summitU;
                        double dv = v - summitV;
                        value += Bump(Math.Sqrt(du * du + dv * dv) / 0.75);             // summit massif
                        value += 0.35 * SmoothStep(apron, summitV, v);                  // regional rise to the north

                        // Ridges meet at the summit; take the strongest instead of summing so they
                        // do not stack into a spike there.
                        double ridgeValue = 0.0;
                        foreach (var ridge in ridges)
                        {
                            double contribution = Segment(ridge, u, v);
                            if (contribution > ridgeValue) ridgeValue = contribution;
                        }

                        value += ridgeValue;
                        foreach (var valley in valleys) value -= Segment(valley, u, v);
                        value = value > 0.0 ? value * mask : 0.0;
                    }

                    int index = r * n + c;
                    relief[index] = value;
                    if (value > maxRelief)
                    {
                        maxRelief = value;
                        peakIndex = index;
                    }
                }
            }

            // Pass 2: elevation = apron base + scaled relief; the highest sample lands exactly on the peak.
            double baseTop = frame.MinElevationMeters + settings.BaseRiseMeters;
            double scale = maxRelief > 0.0 ? (peak - baseTop) / maxRelief : 0.0;
            var field = new HeightField(frame, (float)frame.MinElevationMeters);
            for (int r = 0; r < n; r++)
            {
                double v = (double)r / frame.IntervalsPerSide;
                // Rises smoothly across the apron and levels off beyond it (no grade kink at its edge).
                double baseLevel = frame.MinElevationMeters + settings.BaseRiseMeters * SmoothStep(0.0, apron * 1.4, v);
                for (int c = 0; c < n; c++)
                {
                    int index = r * n + c;
                    double h = baseLevel + scale * relief[index];
                    if (h < frame.MinElevationMeters) h = frame.MinElevationMeters;
                    if (h > frame.MaxElevationMeters) h = frame.MaxElevationMeters;
                    field.SetAtIndex(index, (float)h);
                }
            }

            return new GeneratedMountain(field, settings.Seed,
                new MapPoint(summitU * frame.SizeMeters, summitV * frame.SizeMeters),
                field.GetAtIndex(peakIndex), ridgeEnds, valleyEnds);
        }

        /// <summary>Smooth bump: 1 at t = 0, falling to 0 at |t| ≥ 1 with zero slope at both ends.</summary>
        static double Bump(double t)
        {
            if (t >= 1.0) return 0.0;
            double s = 1.0 - t * t;
            return s * s;
        }

        static double SmoothStep(double edge0, double edge1, double x)
        {
            double t = (x - edge0) / (edge1 - edge0);
            if (t <= 0.0) return 0.0;
            if (t >= 1.0) return 1.0;
            return t * t * (3.0 - 2.0 * t);
        }

        /// <summary>Contribution of a ridge or valley line: a bump across the line, tapering along it.</summary>
        static double Segment(Feature f, double u, double v)
        {
            double ax = f.EndU - f.StartU;
            double ay = f.EndV - f.StartV;
            double lengthSquared = ax * ax + ay * ay;
            double s = ((u - f.StartU) * ax + (v - f.StartV) * ay) / lengthSquared;
            if (s < 0.0) s = 0.0;
            if (s > 1.0) s = 1.0;

            double dx = u - (f.StartU + s * ax);
            double dy = v - (f.StartV + s * ay);
            double across = Bump(Math.Sqrt(dx * dx + dy * dy) / f.HalfWidth);
            double along = 1.0 - (1.0 - f.EndFactor) * s;
            return f.Strength * across * along;
        }

        static void Validate(MapFrame frame, MountainSettings s)
        {
            if (!(s.BaseApronFraction > 0.05 && s.BaseApronFraction < 0.5))
                throw new ArgumentOutOfRangeException(nameof(s.BaseApronFraction), s.BaseApronFraction, "Must be between 0.05 and 0.5.");
            if (!(s.BaseRiseMeters >= 0.0))
                throw new ArgumentOutOfRangeException(nameof(s.BaseRiseMeters), s.BaseRiseMeters, "Must be zero or positive.");
            if (!(s.PeakElevationMinMeters < s.PeakElevationMaxMeters) ||
                s.PeakElevationMaxMeters > frame.MaxElevationMeters ||
                s.PeakElevationMinMeters <= frame.MinElevationMeters + s.BaseRiseMeters)
                throw new ArgumentOutOfRangeException(nameof(s.PeakElevationMaxMeters),
                    "Peak range must lie above the base apron and within the frame's elevation range.");
        }
    }
}
